using System.Collections.Generic;
using System.Text.Json.Serialization;
using Avalonia.Media;
using MXBikesModManager.Services;

namespace MXBikesModManager.Models;

public sealed class AppConfig
{
    public GameConfig Game { get; set; } = new();
    public DataConfig Data { get; set; } = new();
    public ModsConfig Mods { get; set; } = new();
    public List<ModTypeConfig> ModTypes { get; set; } = new();
    public PluginsConfig Plugins { get; set; } = new();
    public UiConfig Ui { get; set; } = new();
}

public sealed class GameConfig
{
    public string AppId { get; set; } = "655500";
    public string Name { get; set; } = "MX Bikes";
    public string ModsRoot { get; set; } = string.Empty;

    /// <summary>Game installation folder (the one containing mxbikes.exe and plugins/).</summary>
    public string InstallRoot { get; set; } = string.Empty;
    public bool AutoDetectInstallRoot { get; set; } = true;

    public string LaunchUri { get; set; } = "steam://rungameid/655500";
    public bool AutoDetect { get; set; } = true;
}

public sealed class DataConfig
{
    public string Root { get; set; } = "data";
    public string Cache { get; set; } = "cache";
    public string Logs { get; set; } = "logs";
    public string Backups { get; set; } = "backups";
    public string Trash { get; set; } = "trash";
    public string Downloads { get; set; } = "downloads";
    public string Sounds { get; set; } = "sounds";
}

/// <summary>Optional overrides for the game plugins offered by the manager.</summary>
public sealed class PluginsConfig
{
    public Mxbmrp3Config Mxbmrp3 { get; set; } = new();
}

public sealed class Mxbmrp3Config
{
    public string DownloadUrl { get; set; } =
        "https://github.com/thomas4f/mxbmrp3/releases/latest/download/mxbmrp3.zip";

    /// <summary>CycloneDX SBOM asset used to read the latest version without the GitHub API.</summary>
    public string VersionUrl { get; set; } =
        "https://github.com/thomas4f/mxbmrp3/releases/latest/download/mxbmrp3.cdx.json";
}

public sealed class ModsConfig
{
    public string DisabledSuffix { get; set; } = ".disabled";
    public bool ComputeSizes { get; set; } = true;
}

public sealed class ModTypeConfig
{
    public string Key { get; set; } = string.Empty;
    public string Folder { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;

    /// <summary>Icon key from <see cref="AppIcons"/> (e.g. "bike", "track", "rider").</summary>
    public string Icon { get; set; } = "misc";
    public bool PairedFolder { get; set; }
    public string InstallSubfolder { get; set; } = string.Empty;
    public List<string> ScanSubfolders { get; set; } = new();
    public bool CategorizeBySubfolder { get; set; }

    /// <summary>Optional name-based categories, checked in order (first match wins).</summary>
    public List<CategoryRule> CategoryRules { get; set; } = new();

    /// <summary>Category for entries no rule matched. Empty means "leave uncategorised".</summary>
    public string DefaultCategory { get; set; } = string.Empty;

    [JsonIgnore]
    public string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? Folder : Title;

    /// <summary>Vector icon for this type. Not serialised; <see cref="Icon"/> stores the key.</summary>
    [JsonIgnore]
    public Geometry IconGeometry => AppIcons.Resolve(Icon);

    [JsonIgnore]
    public IEnumerable<string> SubfoldersToScan =>
        ScanSubfolders.Count > 0 ? ScanSubfolders : new[] { string.Empty };
}

/// <summary>Maps mod names to a category, e.g. "^MX1OEM_" → "MX1 250/450".</summary>
public sealed class CategoryRule
{
    public string Name { get; set; } = string.Empty;
    public string Pattern { get; set; } = string.Empty;
}

public sealed class UiConfig
{
    public bool ShowPreviews { get; set; } = true;
    public bool HideDisabledByDefault { get; set; }

    /// <summary>Eased wheel scrolling in the mod grid.</summary>
    public bool SmoothScrolling { get; set; } = true;

    /// <summary>Default for the install dialog's "move source to Trash" checkbox.</summary>
    public bool TrashSourceAfterInstall { get; set; } = true;

    /// <summary>Dark palette key, see <c>ThemeService.Palettes</c>.</summary>
    public string Theme { get; set; } = "ember";
}
