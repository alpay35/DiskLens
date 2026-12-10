using System.Collections.Concurrent;
using System.IO;
using DiskLens.Models;

namespace DiskLens.Scanner;

public sealed class DiskScanner
{
    private static readonly EnumerationOptions SafeEnumOptions = new()
    {
        IgnoreInaccessible = true,
        RecurseSubdirectories = false,
        ReturnSpecialDirectories = false,
        AttributesToSkip = FileAttributes.ReparsePoint
    };

    public async Task<DiskNode> ScanAsync(
        string rootPath,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        return await Task.Run(() => ScanInternal(rootPath, progress, cancellationToken), cancellationToken);
    }

    private static DiskNode ScanInternal(
        string rootPath,
        IProgress<ScanProgress>? progress,
        CancellationToken ct)
    {
        var fullRoot = Path.GetFullPath(rootPath);
        var rootNode = new DiskNode(fullRoot, null, isDirectory: true, size: 0, itemCount: 0);

        int scannedFiles = 0;
        int scannedFolders = 0;
        long totalBytes = 0;
        int skippedItems = 0;
        long lastReportTicks = 0;
        object reportLock = new();

        void MaybeReport(string currentPath, bool force = false)
        {
            if (progress == null) return;
            long now = Environment.TickCount64;
            if (!force && now - Volatile.Read(ref lastReportTicks) < 80) return;

            lock (reportLock)
            {
                if (!force && now - lastReportTicks < 80) return;
                lastReportTicks = now;
                progress.Report(new ScanProgress(
                    Volatile.Read(ref scannedFiles),
                    Volatile.Read(ref scannedFolders),
                    Volatile.Read(ref totalBytes),
                    currentPath,
                    Volatile.Read(ref skippedItems)
                ));
            }
        }

        var topFiles = new List<DiskNode>();
        var topDirs = new List<string>();

        try
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(fullRoot, "*", SafeEnumOptions))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var attrs = File.GetAttributes(entry);
                    if ((attrs & FileAttributes.ReparsePoint) != 0)
                        continue;

                    if ((attrs & FileAttributes.Directory) != 0)
                    {
                        topDirs.Add(entry);
                    }
                    else
                    {
                        var fi = new FileInfo(entry);
                        long len = fi.Length;
                        Interlocked.Increment(ref scannedFiles);
                        Interlocked.Add(ref totalBytes, len);
                        topFiles.Add(new DiskNode(entry, fi.Name, isDirectory: false, size: len, itemCount: 1, parent: rootNode));
                    }
                }
                catch
                {
                    Interlocked.Increment(ref skippedItems);
                }
            }
        }
        catch
        {
            Interlocked.Increment(ref skippedItems);
        }

        var scannedTopDirs = new ConcurrentBag<DiskNode>();
        var parallelOptions = new ParallelOptions
        {
            CancellationToken = ct,
            MaxDegreeOfParallelism = Math.Max(4, Environment.ProcessorCount)
        };

        Parallel.ForEach(topDirs, parallelOptions, dirPath =>
        {
            var dirNode = ScanDirectorySync(dirPath, ct, ref scannedFiles, ref scannedFolders, ref totalBytes, ref skippedItems, MaybeReport);
            dirNode.Parent = rootNode;
            scannedTopDirs.Add(dirNode);
        });

        var allChildren = new List<DiskNode>(topFiles.Count + scannedTopDirs.Count);
        allChildren.AddRange(topFiles);
        allChildren.AddRange(scannedTopDirs);
        allChildren.Sort((a, b) => b.Size.CompareTo(a.Size));

        long rootSize = 0;
        int rootItems = 0;
        foreach (var child in allChildren)
        {
            child.Parent = rootNode;
            rootSize += child.Size;
            rootItems += child.ItemCount;
        }

        rootNode.Children = allChildren;
        rootNode.Size = rootSize;
        rootNode.ItemCount = rootItems;

        MaybeReport(fullRoot, force: true);
        return rootNode;
    }

    private static DiskNode ScanDirectorySync(
        string dirPath,
        CancellationToken ct,
        ref int scannedFiles,
        ref int scannedFolders,
        ref long totalBytes,
        ref int skippedItems,
        Action<string, bool> maybeReport)
    {
        ct.ThrowIfCancellationRequested();
        Interlocked.Increment(ref scannedFolders);
        maybeReport(dirPath, false);

        var children = new List<DiskNode>();
        long dirSize = 0;
        int dirItems = 0;

        IEnumerable<string> entries;
        try
        {
            entries = Directory.EnumerateFileSystemEntries(dirPath, "*", SafeEnumOptions);
        }
        catch
        {
            Interlocked.Increment(ref skippedItems);
            return new DiskNode(dirPath, null, isDirectory: true, size: 0, itemCount: 1);
        }

        foreach (var entry in entries)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var attrs = File.GetAttributes(entry);
                if ((attrs & FileAttributes.ReparsePoint) != 0)
                    continue;

                if ((attrs & FileAttributes.Directory) != 0)
                {
                    var childDir = ScanDirectorySync(entry, ct, ref scannedFiles, ref scannedFolders, ref totalBytes, ref skippedItems, maybeReport);
                    dirSize += childDir.Size;
                    dirItems += childDir.ItemCount;
                    children.Add(childDir);
                }
                else
                {
                    var fi = new FileInfo(entry);
                    long len = fi.Length;
                    Interlocked.Increment(ref scannedFiles);
                    Interlocked.Add(ref totalBytes, len);
                    dirSize += len;
                    dirItems += 1;
                    children.Add(new DiskNode(entry, fi.Name, isDirectory: false, size: len, itemCount: 1));
                }
            }
            catch
            {
                Interlocked.Increment(ref skippedItems);
            }
        }

        children.Sort((a, b) => b.Size.CompareTo(a.Size));
        var node = new DiskNode(dirPath, null, isDirectory: true, size: dirSize, itemCount: Math.Max(1, dirItems))
        {
            Children = children
        };

        foreach (var child in children)
        {
            child.Parent = node;
        }

        return node;
    }
}
