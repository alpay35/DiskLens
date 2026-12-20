using System.IO;
using System.Text.Json;

namespace DiskLens.Models;

public enum VisualizationMode
{
    Sunburst,
    Treemap,
    BarList
}

public sealed record DiskVisualizationActions(
    Action<DiskNode> OnDrillDown,
    Action OnStepUp,
    Action<DiskNode> OnRevealInExplorer,
    Action<DiskNode> OnCopyPath,
    Action<DiskNode> OnMoveItem,
    Action<DiskNode> OnTrashItem
);

public interface IDiskVisualization
{
    DiskNode? RootNode { get; set; }
    DiskNode? HoveredNode { get; set; }
    DiskVisualizationActions? Actions { get; set; }
}

public sealed class AppSettings
{
    public VisualizationMode ViewMode { get; set; } = VisualizationMode.Sunburst;
    public bool IsSidebarVisible { get; set; } = true;

    private static string SettingsPath
    {
        get
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DiskLens");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "settings.json");
        }
    }

    public static AppSettings Load()
    {
        try
        {
            var path = SettingsPath;
            if (!File.Exists(path)) return new AppSettings();
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save()
    {
        try
        {
            var json = JsonSerializer.Serialize(this);
            File.WriteAllText(SettingsPath, json);
        }
        catch
        {
            // Non-fatal
        }
    }
}
