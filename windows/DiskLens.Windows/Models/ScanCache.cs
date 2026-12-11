using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DiskLens.Models;

public static class ScanCache
{
    private sealed class CachedNode
    {
        [JsonPropertyName("p")] public string Path { get; set; } = string.Empty;
        [JsonPropertyName("n")] public string Name { get; set; } = string.Empty;
        [JsonPropertyName("d")] public bool IsDirectory { get; set; }
        [JsonPropertyName("s")] public long Size { get; set; }
        [JsonPropertyName("c")] public int ItemCount { get; set; }
        [JsonPropertyName("k")] public List<CachedNode>? Children { get; set; }
    }

    private sealed class CachedScan
    {
        public int Version { get; set; } = 1;
        public DateTime ScannedAt { get; set; }
        public int SkippedItems { get; set; }
        public CachedNode? Root { get; set; }
    }

    public sealed record LoadedScan(DiskNode Root, DateTime ScannedAt, int SkippedItems);

    private static string CacheFilePath
    {
        get
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DiskLens");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "last_scan.json.gz");
        }
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static void Save(DiskNode root, DateTime scannedAt, int skippedItems)
    {
        try
        {
            var payload = new CachedScan
            {
                Version = 1,
                ScannedAt = scannedAt,
                SkippedItems = skippedItems,
                Root = Encode(root)
            };

            string path = CacheFilePath;
            string tmpPath = path + ".tmp";
            using (var fs = File.Create(tmpPath))
            using (var gz = new GZipStream(fs, CompressionLevel.Fastest))
            {
                JsonSerializer.Serialize(gz, payload, JsonOptions);
            }
            File.Move(tmpPath, path, overwrite: true);
        }
        catch
        {
            // Non-fatal
        }
    }

    public static LoadedScan? Load()
    {
        try
        {
            string path = CacheFilePath;
            if (!File.Exists(path)) return null;

            using var fs = File.OpenRead(path);
            using var gz = new GZipStream(fs, CompressionMode.Decompress);
            var payload = JsonSerializer.Deserialize<CachedScan>(gz, JsonOptions);
            if (payload?.Root == null) return null;

            var root = Decode(payload.Root, null);
            return new LoadedScan(root, payload.ScannedAt, payload.SkippedItems);
        }
        catch
        {
            return null;
        }
    }

    public static void Clear()
    {
        try
        {
            string path = CacheFilePath;
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // Non-fatal
        }
    }

    private static CachedNode Encode(DiskNode node)
    {
        List<CachedNode>? kids = null;
        if (node.Children.Count > 0)
        {
            kids = new List<CachedNode>(node.Children.Count);
            foreach (var c in node.Children)
                kids.Add(Encode(c));
        }

        return new CachedNode
        {
            Path = node.FullPath,
            Name = node.Name,
            IsDirectory = node.IsDirectory,
            Size = node.Size,
            ItemCount = node.ItemCount,
            Children = kids
        };
    }

    private static DiskNode Decode(CachedNode cached, DiskNode? parent)
    {
        var node = new DiskNode(cached.Path, cached.Name, cached.IsDirectory, cached.Size, cached.ItemCount, parent);
        if (cached.Children != null && cached.Children.Count > 0)
        {
            var list = new List<DiskNode>(cached.Children.Count);
            foreach (var c in cached.Children)
                list.Add(Decode(c, node));
            node.Children = list;
        }
        return node;
    }
}
