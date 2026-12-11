using System.Collections.Concurrent;
using System.IO;
using DiskLens.Models;

namespace DiskLens.Scanner;

public sealed class DiskScanner
{
    // Windows cloud placeholder flags (OneDrive Files On-Demand, iCloud, Dropbox Smart Sync)
    private const int FileAttributeRecallOnOpen = 0x00040000;
    private const int FileAttributeRecallOnDataAccess = 0x00400000;

    private static readonly string[] CloudFolderNames =
    {
        "OneDrive",
        "Google Drive",
        "Dropbox",
        "iCloudDrive",
        "Box"
    };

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
        CancellationToken cancellationToken,
        bool excludeCloudStorage = true)
    {
        return await Task.Run(() => ScanInternal(rootPath, progress, cancellationToken, excludeCloudStorage), cancellationToken);
    }

    private static bool IsCloudOnlyPlaceholder(FileAttributes attrs)
    {
        int raw = (int)attrs;
        return (attrs & FileAttributes.Offline) != 0
            || (raw & FileAttributeRecallOnDataAccess) != 0
            || (raw & FileAttributeRecallOnOpen) != 0;
    }

    private static bool IsUserCloudFolder(string fullPath, string userProfilePath)
    {
        if (string.IsNullOrEmpty(userProfilePath)) return false;
        var parent = Path.GetDirectoryName(fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (!string.Equals(parent, userProfilePath, StringComparison.OrdinalIgnoreCase))
            return false;

        var name = Path.GetFileName(fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        foreach (var cloudName in CloudFolderNames)
        {
            if (name.Equals(cloudName, StringComparison.OrdinalIgnoreCase)
                || name.StartsWith(cloudName + " -", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private static DiskNode ScanInternal(
        string rootPath,
        IProgress<ScanProgress>? progress,
        CancellationToken ct,
        bool excludeCloudStorage)
    {
        var fullRoot = Path.GetFullPath(rootPath);
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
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
                        if (excludeCloudStorage && IsUserCloudFolder(entry, userProfile))
                        {
                            Interlocked.Increment(ref skippedItems);
                            continue;
                        }
                        topDirs.Add(entry);
                    }
                    else
                    {
                        long len = IsCloudOnlyPlaceholder(attrs) ? 0 : new FileInfo(entry).Length;
                        Interlocked.Increment(ref scannedFiles);
                        Interlocked.Add(ref totalBytes, len);
                        topFiles.Add(new DiskNode(entry, Path.GetFileName(entry), isDirectory: false, size: len, itemCount: 1, parent: rootNode));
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
            var dirNode = ScanDirectorySync(dirPath, userProfile, excludeCloudStorage, ct, ref scannedFiles, ref scannedFolders, ref totalBytes, ref skippedItems, MaybeReport);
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
        string userProfile,
        bool excludeCloudStorage,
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
                    if (excludeCloudStorage && IsUserCloudFolder(entry, userProfile))
                    {
                        Interlocked.Increment(ref skippedItems);
                        continue;
                    }

                    var childDir = ScanDirectorySync(entry, userProfile, excludeCloudStorage, ct, ref scannedFiles, ref scannedFolders, ref totalBytes, ref skippedItems, maybeReport);
                    dirSize += childDir.Size;
                    dirItems += childDir.ItemCount;
                    children.Add(childDir);
                }
                else
                {
                    long len = IsCloudOnlyPlaceholder(attrs) ? 0 : new FileInfo(entry).Length;
                    Interlocked.Increment(ref scannedFiles);
                    Interlocked.Add(ref totalBytes, len);
                    dirSize += len;
                    dirItems += 1;
                    children.Add(new DiskNode(entry, Path.GetFileName(entry), isDirectory: false, size: len, itemCount: 1));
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
