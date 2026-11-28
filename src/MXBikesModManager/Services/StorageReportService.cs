using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MXBikesModManager.Services;

public sealed class StorageRow
{
    public required string Key { get; init; }
    public required string Label { get; init; }
    public string Path { get; init; } = string.Empty;
    public long Bytes { get; set; }
    public int Entries { get; set; }
    public string EntryUnit { get; set; } = "files";

    /// <summary>Percentage (0-100) of this row's section total.</summary>
    public double Share { get; set; }

    [JsonIgnore]
    public string SizeText => FormatStorageSize(Bytes);

    [JsonIgnore]
    public string ExactSizeText => $"{Bytes:N0} bytes";

    [JsonIgnore]
    public string EntriesText => Entries == 1
        ? $"1 {Singular(EntryUnit)}"
        : $"{Entries} {EntryUnit}";

    [JsonIgnore]
    public bool IsLarge => Share >= 20;

    [JsonIgnore]
    public bool IsZero => Bytes == 0;

    internal static string FormatStorageSize(long bytes) =>
        bytes <= 0 ? "0 B" : PathUtil.FormatSize(bytes);

    private static string Singular(string unit) =>
        unit.EndsWith('s') ? unit[..^1] : unit;
}

public sealed class StorageSection
{
    public required string Key { get; init; }
    public required string Title { get; init; }
    public string Path { get; init; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public long Bytes { get; set; }
    public List<StorageRow> Rows { get; } = new();

    [JsonIgnore]
    public string TotalText => StorageRow.FormatStorageSize(Bytes);

    [JsonIgnore]
    public string ExactTotalText => $"{Bytes:N0} bytes";
}

public sealed class StorageVolume
{
    public string Label { get; set; } = string.Empty;
    public string Mount { get; init; } = string.Empty;
    public long FreeBytes { get; set; }
    public long TotalBytes { get; set; }

    [JsonIgnore]
    public string FreeText => StorageRow.FormatStorageSize(FreeBytes);

    [JsonIgnore]
    public string TotalText => StorageRow.FormatStorageSize(TotalBytes);

    [JsonIgnore]
    public string Summary => $"{FreeText} free of {TotalText} · {Mount}";
}

public sealed class StorageReport
{
    public DateTime GeneratedAt { get; set; } = DateTime.Now;
    public string ConfigPath { get; set; } = string.Empty;
    public string ModsRoot { get; set; } = string.Empty;
    public string DataRoot { get; set; } = string.Empty;
    public long ModsTotalBytes { get; set; }
    public int ModsCount { get; set; }
    public int EnabledCount { get; set; }
    public int DisabledCount { get; set; }
    public long EnabledBytes { get; set; }
    public long DisabledBytes { get; set; }
    public List<StorageSection> Sections { get; } = new();
    public List<StorageVolume> Volumes { get; } = new();
    public List<string> Warnings { get; } = new();

    [JsonIgnore]
    public string ModsSummary =>
        $"{ModsCount} mods · {EnabledCount} enabled ({StorageRow.FormatStorageSize(EnabledBytes)}) · " +
        $"{DisabledCount} disabled ({StorageRow.FormatStorageSize(DisabledBytes)})";
}

public static class StorageReportFormatter
{
    public static string ToText(StorageReport report)
    {
        var builder = new StringBuilder();
        builder.AppendLine($"Storage report — {report.GeneratedAt:yyyy-MM-dd HH:mm}");
        builder.AppendLine($"Config: {report.ConfigPath}");
        builder.AppendLine($"Mods:   {report.ModsRoot}");
        builder.AppendLine($"Data:   {report.DataRoot}");
        builder.AppendLine();

        foreach (var section in report.Sections)
        {
            builder.AppendLine($"{section.Title} — {section.TotalText}");
            if (!string.IsNullOrWhiteSpace(section.Summary))
            {
                builder.AppendLine($"  {section.Summary}");
            }

            foreach (var row in section.Rows)
            {
                builder.AppendLine(
                    $"  {row.Label,-28} {row.SizeText,10}   {row.EntriesText}");
            }

            builder.AppendLine();
        }

        if (report.Volumes.Count > 0)
        {
            builder.AppendLine("Free space");
            foreach (var volume in report.Volumes)
            {
                builder.AppendLine($"  {volume.Label}: {volume.Summary}");
            }
            builder.AppendLine();
        }

        foreach (var warning in report.Warnings)
        {
            builder.AppendLine($"Warning: {warning}");
        }

        return builder.ToString().TrimEnd() + Environment.NewLine;
    }

    public static string ToJson(StorageReport report) =>
        JsonSerializer.Serialize(report, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true
        });
}

/// <summary>Collects mod sizes and the app's own data-folder usage for the storage report.</summary>
public sealed class StorageReportService
{
    private static readonly (string Folder, string Label, string Unit)[] KnownDataFolders =
    {
        ("cache", "Metadata cache", "items"),
        ("thumbs", "Thumbnail cache (legacy)", "items"),
        ("downloads", "Plugin downloads", "archives"),
        ("backups", "Install/upgrade backups", "snapshots"),
        ("trash", "Removed mods (app trash)", "items"),
        ("logs", "Logs", "files"),
        ("tools", "Build tools", "files"),
        ("sounds", "Bike sound records", "records")
    };

    private readonly ConfigService _config;
    private readonly LogService _log;

    public StorageReportService(ConfigService config)
    {
        _config = config;
        _log = config.Log;
    }

    public async Task<StorageReport> BuildAsync(CancellationToken ct = default)
    {
        var report = new StorageReport
        {
            GeneratedAt = DateTime.Now,
            ConfigPath = _config.ConfigPath,
            ModsRoot = _config.Config.Game.ModsRoot,
            DataRoot = _config.Data.Root
        };

        await Task.Run(() => BuildMods(report, ct), ct);
        await Task.Run(() => BuildData(report, ct), ct);
        BuildVolumes(report);

        return report;
    }

    private void BuildMods(StorageReport report, CancellationToken ct)
    {
        var section = new StorageSection
        {
            Key = "mods",
            Title = "Game mods",
            Path = _config.Config.Game.ModsRoot
        };
        report.Sections.Add(section);

        if (string.IsNullOrWhiteSpace(_config.Config.Game.ModsRoot) ||
            !Directory.Exists(_config.Config.Game.ModsRoot))
        {
            report.Warnings.Add("The mods folder was not found.");
            section.Summary = "Mods folder not set";
            return;
        }

        try
        {
            var cache = new MetadataCache(_config.Data.Cache, _log);
            var scanner = new ModScanner(_config, cache);

            foreach (var type in _config.Config.ModTypes)
            {
                ct.ThrowIfCancellationRequested();
                var result = scanner.ScanTypeAsync(type, ct).GetAwaiter().GetResult();
                var enabled = result.Entries.Count(entry => entry.IsEnabled);
                var disabled = result.Entries.Count - enabled;
                var bytes = result.Entries.Sum(entry => entry.SizeBytes);
                var enabledBytes = result.Entries.Where(entry => entry.IsEnabled).Sum(entry => entry.SizeBytes);

                section.Rows.Add(new StorageRow
                {
                    Key = type.Key,
                    Label = type.DisplayTitle,
                    Path = Path.Combine(_config.Config.Game.ModsRoot, type.Folder),
                    Bytes = bytes,
                    Entries = result.Entries.Count,
                    EntryUnit = "mods"
                });

                report.ModsCount += result.Entries.Count;
                report.EnabledCount += enabled;
                report.DisabledCount += disabled;
                report.ModsTotalBytes += bytes;
                report.EnabledBytes += enabledBytes;
                report.DisabledBytes += bytes - enabledBytes;

                if (result.Problems.Count > 0)
                {
                    report.Warnings.Add(result.Problems[0]);
                }
            }

            cache.SaveIfDirty();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.Error("Could not build the mods part of the storage report", ex);
            report.Warnings.Add($"Could not read the mods folder: {ex.Message}");
        }

        section.Bytes = report.ModsTotalBytes;
        section.Summary = report.ModsSummary;
        ComputeShares(section);
    }

    private void BuildData(StorageReport report, CancellationToken ct)
    {
        var section = new StorageSection
        {
            Key = "data",
            Title = "App data",
            Path = _config.Data.Root
        };
        report.Sections.Add(section);

        if (!Directory.Exists(_config.Data.Root))
        {
            report.Warnings.Add("The app data folder was not found.");
            return;
        }

        var known = KnownDataFolders.ToDictionary(
            entry => entry.Folder, entry => entry, StringComparer.OrdinalIgnoreCase);
        var rows = new List<(StorageRow Row, int Order)>();

        try
        {
            foreach (var directory in PathUtil.EnumerateDirectoriesSafe(_config.Data.Root))
            {
                ct.ThrowIfCancellationRequested();
                var name = Path.GetFileName(directory);
                var bytes = PathUtil.DirectorySize(directory, ct);
                var entries = CountEntries(directory);

                var label = name;
                var unit = "files";
                var order = 100;
                if (known.TryGetValue(name, out var info))
                {
                    label = info.Label;
                    unit = info.Unit;
                    order = Array.FindIndex(
                        KnownDataFolders,
                        candidate => string.Equals(candidate.Folder, name, StringComparison.OrdinalIgnoreCase));
                }

                rows.Add((new StorageRow
                {
                    Key = name,
                    Label = label,
                    Path = directory,
                    Bytes = bytes,
                    Entries = entries,
                    EntryUnit = unit
                }, order));
            }

            // Loose files directly under data/ are unexpected but worth showing.
            var looseFiles = PathUtil.EnumerateFilesSafe(_config.Data.Root, "*").ToList();
            if (looseFiles.Count > 0)
            {
                rows.Add((new StorageRow
                {
                    Key = "files",
                    Label = "Loose files",
                    Path = _config.Data.Root,
                    Bytes = looseFiles.Sum(file => SafeLength(file)),
                    Entries = looseFiles.Count,
                    EntryUnit = "files"
                }, 200));
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.Error("Could not build the app-data part of the storage report", ex);
            report.Warnings.Add($"Could not read the app data folder: {ex.Message}");
        }

        foreach (var (row, _) in rows
                     .OrderBy(item => item.Order)
                     .ThenByDescending(item => item.Row.Bytes)
                     .ThenBy(item => item.Row.Label, StringComparer.OrdinalIgnoreCase))
        {
            section.Rows.Add(row);
            section.Bytes += row.Bytes;
        }

        section.Summary = section.Rows.Count == 0
            ? "Nothing stored yet"
            : "Cache, downloads, backups, logs, tools and leftovers";

        ComputeShares(section);
    }

    private void BuildVolumes(StorageReport report)
    {
        var paths = new (string Label, string Path)[]
        {
            ("Mods volume", report.ModsRoot),
            ("Data volume", report.DataRoot)
        };

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (label, path) in paths)
        {
            var volume = FindVolume(path);
            if (volume is null) continue;
            if (!seen.Add(volume.Mount)) continue;

            volume.Label = label;
            report.Volumes.Add(volume);
        }
    }

    private static StorageVolume? FindVolume(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;

        var full = Path.GetFullPath(path);
        while (!Directory.Exists(full) && Path.GetDirectoryName(full) is { } parent)
        {
            full = parent;
        }

        DriveInfo? best = null;
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    var mount = drive.RootDirectory.FullName;
                    if (!full.StartsWith(mount, StringComparison.Ordinal)) continue;
                    if (best is not null &&
                        mount.Length <= best.RootDirectory.FullName.Length) continue;
                    best = drive;
                }
                catch (Exception)
                {
                    // Some pseudo filesystems throw for size/name access.
                }
            }
        }
        catch (Exception)
        {
            return null;
        }

        if (best is null) return null;

        try
        {
            return new StorageVolume
            {
                Mount = best.RootDirectory.FullName,
                FreeBytes = best.AvailableFreeSpace,
                TotalBytes = best.TotalSize
            };
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void ComputeShares(StorageSection section)
    {
        foreach (var row in section.Rows)
        {
            row.Share = section.Bytes > 0 ? row.Bytes * 100.0 / section.Bytes : 0;
        }
    }

    private static int CountEntries(string directory)
    {
        try
        {
            return Directory.EnumerateFileSystemEntries(directory).Count();
        }
        catch (Exception)
        {
            return 0;
        }
    }

    private static long SafeLength(string path)
    {
        try
        {
            return new FileInfo(path).Length;
        }
        catch (Exception)
        {
            return 0;
        }
    }
}
