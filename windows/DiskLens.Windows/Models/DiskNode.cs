using System.Globalization;
using System.IO;

namespace DiskLens.Models;

public sealed class DiskNode
{
    public Guid Id { get; } = Guid.NewGuid();
    public string FullPath { get; }
    public string Name { get; }
    public bool IsDirectory { get; }
    public long Size { get; set; }
    public int ItemCount { get; set; }
    public List<DiskNode> Children { get; set; } = new();
    public DiskNode? Parent { get; set; }

    public DiskNode(string fullPath, string? name, bool isDirectory, long size = 0, int itemCount = 1, DiskNode? parent = null)
    {
        FullPath = fullPath;
        if (!string.IsNullOrWhiteSpace(name))
        {
            Name = name;
        }
        else
        {
            var trimmed = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var leaf = Path.GetFileName(trimmed);
            Name = string.IsNullOrEmpty(leaf) ? fullPath : leaf;
        }

        IsDirectory = isDirectory;
        Size = size;
        ItemCount = itemCount;
        Parent = parent;
    }

    public List<DiskNode> BreadcrumbPath
    {
        get
        {
            var list = new List<DiskNode>();
            var current = this;
            while (current != null)
            {
                list.Add(current);
                current = current.Parent;
            }
            list.Reverse();
            return list;
        }
    }

    public static string FormatBytes(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB", "TB", "PB" };
        double value = Math.Max(0, bytes);
        int unitIndex = 0;

        while (value >= 1024.0 && unitIndex < units.Length - 1)
        {
            value /= 1024.0;
            unitIndex++;
        }

        string formatted = unitIndex == 0
            ? value.ToString("0", CultureInfo.CurrentCulture)
            : value >= 100
                ? value.ToString("0", CultureInfo.CurrentCulture)
                : value >= 10
                    ? value.ToString("0.0", CultureInfo.CurrentCulture)
                    : value.ToString("0.00", CultureInfo.CurrentCulture);

        return $"{formatted} {units[unitIndex]}";
    }
}

public sealed class DriveInfoItem
{
    public string Name { get; init; } = string.Empty;
    public string RootPath { get; init; } = string.Empty;
    public long TotalCapacity { get; init; }
    public long AvailableCapacity { get; init; }
    public long UsedCapacity => Math.Max(0, TotalCapacity - AvailableCapacity);
    public double UsedFraction => TotalCapacity > 0 ? Math.Clamp((double)UsedCapacity / TotalCapacity, 0.0, 1.0) : 0.0;
    public string UsedSummary => $"{DiskNode.FormatBytes(UsedCapacity)} dolu / {DiskNode.FormatBytes(TotalCapacity)}";
    public string FreeSummary => $"{DiskNode.FormatBytes(AvailableCapacity)} boş";

    public static List<DriveInfoItem> GetReadyDrives()
    {
        var result = new List<DriveInfoItem>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady || drive.TotalSize <= 0)
                    continue;

                var label = string.IsNullOrWhiteSpace(drive.VolumeLabel)
                    ? $"Yerel Disk ({drive.Name.TrimEnd('\\')})"
                    : $"{drive.VolumeLabel} ({drive.Name.TrimEnd('\\')})";

                result.Add(new DriveInfoItem
                {
                    Name = label,
                    RootPath = drive.RootDirectory.FullName,
                    TotalCapacity = drive.TotalSize,
                    AvailableCapacity = drive.AvailableFreeSpace
                });
            }
            catch
            {
                // Skip inaccessible or unmounted drives
            }
        }
        return result;
    }
}

public readonly record struct ScanProgress(
    int ScannedFiles,
    int ScannedFolders,
    long TotalBytes,
    string CurrentPath,
    int SkippedItems
);
