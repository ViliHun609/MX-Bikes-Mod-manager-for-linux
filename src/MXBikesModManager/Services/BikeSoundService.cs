using System.Text.Json;
using System.Text.Json.Serialization;
using MXBikesModManager.Models;

namespace MXBikesModManager.Services;

public sealed class SoundFileRecord
{
    /// <summary>File path relative to the bike folder.</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>Backup path (relative to the data folder), or null when the file was new.</summary>
    public string? Backup { get; set; }
}

public sealed class SoundInstallRecord
{
    public string Bike { get; set; } = string.Empty;
    public string Pack { get; set; } = string.Empty;
    public DateTime InstalledAt { get; set; }
    public List<SoundFileRecord> Files { get; set; } = new();

    [JsonIgnore]
    public int FileCount => Files.Count;

    [JsonIgnore]
    public string FileCountText => FileCount == 1 ? "1 file" : $"{FileCount} files";

    [JsonIgnore]
    public string InstalledText => InstalledAt.ToString("yyyy-MM-dd HH:mm");
}

public sealed class SoundRemovalResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;
    public int Removed { get; init; }
    public int Restored { get; init; }
    public List<string> Warnings { get; init; } = new();
    public string? ManifestPath { get; init; }

    public static SoundRemovalResult Fail(string message, string? manifestPath = null) => new()
    {
        Success = false,
        Message = message,
        ManifestPath = manifestPath
    };
}

/// <summary>Sound files found in a bike folder that were not installed through the manager.</summary>
public sealed class DetectedSoundPack
{
    public string Bike { get; init; } = string.Empty;
    public List<string> Files { get; init; } = new();
    public long Bytes { get; init; }

    public int FileCount => Files.Count;
    public string FileCountText => FileCount == 1 ? "1 file" : $"{FileCount} files";
    public string SizeText => PathUtil.FormatSize(Bytes);
}

/// <summary>
/// Tracks sound packs installed into bike folders. A manifest records exactly which files
/// were added or replaced, so removal can delete the added files and restore the previous
/// ones without touching paints, models or physics.
/// </summary>
public sealed class BikeSoundService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly ConfigService _config;
    private readonly LogService _log;

    public BikeSoundService(ConfigService config)
    {
        _config = config;
        _log = config.Log;
    }

    public string SoundsRoot => _config.Data.Sounds;

    public string ManifestPath(string bike) => Path.Combine(SoundsRoot, SafeFileName(bike) + ".json");

    public IReadOnlyList<SoundInstallRecord> ListInstalled()
    {
        if (!Directory.Exists(SoundsRoot)) return Array.Empty<SoundInstallRecord>();

        var records = new List<SoundInstallRecord>();
        foreach (var file in PathUtil.EnumerateFilesSafe(SoundsRoot, "*.json"))
        {
            var record = Read(file);
            if (record is not null && !string.IsNullOrWhiteSpace(record.Bike)) records.Add(record);
        }

        return records
            .OrderBy(record => record.Bike, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public SoundInstallRecord? Load(string bike) => Read(ManifestPath(bike));

    /// <summary>Resolves the current bike folder, including a disabled one.</summary>
    public string? GetBikeFolderPath(string bike) => ResolveBikeRoot(bike);

    /// <summary>
    /// Finds sound files already present in bike folders that were not installed by the
    /// manager (a pack copied by hand, or an upstream installer). Tracked bikes are skipped.
    /// </summary>
    public IReadOnlyList<DetectedSoundPack> DetectUntracked()
    {
        var bikesType = _config.Config.ModTypes.FirstOrDefault(type =>
            string.Equals(type.Key, "bikes", StringComparison.OrdinalIgnoreCase));
        if (bikesType is null) return Array.Empty<DetectedSoundPack>();

        var bikesRoot = Path.Combine(_config.Config.Game.ModsRoot, bikesType.Folder);
        if (!Directory.Exists(bikesRoot)) return Array.Empty<DetectedSoundPack>();

        var suffix = _config.Config.Mods.DisabledSuffix;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var detected = new List<DetectedSoundPack>();

        foreach (var directory in PathUtil.EnumerateDirectoriesSafe(bikesRoot))
        {
            var rawName = Path.GetFileName(directory);
            if (string.IsNullOrWhiteSpace(rawName) || rawName.StartsWith('.')) continue;

            var bike = StripDisabledSuffix(rawName, suffix);
            if (bike.Length == 0 || !seen.Add(bike)) continue;
            if (File.Exists(ManifestPath(bike))) continue;

            var (files, bytes) = ScanSoundFiles(directory);
            if (files.Count == 0) continue;

            detected.Add(new DetectedSoundPack { Bike = bike, Files = files, Bytes = bytes });
        }

        return detected
            .OrderBy(pack => pack.Bike, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Deletes sound files detected on disk. There are no backups for these.</summary>
    public SoundRemovalResult RemoveDetected(string bike)
    {
        if (Load(bike) is not null)
        {
            return SoundRemovalResult.Fail(
                $"{bike} has a tracked sound pack. Remove it from the tracked list instead.");
        }

        var bikesType = _config.Config.ModTypes.FirstOrDefault(type =>
            string.Equals(type.Key, "bikes", StringComparison.OrdinalIgnoreCase));
        if (bikesType is null) return SoundRemovalResult.Fail("The bikes mod type is not configured.");

        var bikeRoot = ResolveBikeRoot(bike, bikesType);
        if (bikeRoot is null) return SoundRemovalResult.Fail($"Bike folder “{bike}” was not found.");

        var (files, _) = ScanSoundFiles(bikeRoot);
        if (files.Count == 0) return SoundRemovalResult.Fail($"No sound files were found in {bike}.");

        var warnings = new List<string>();
        var removed = 0;

        foreach (var relative in files)
        {
            if (!IsSafeRelative(relative))
            {
                warnings.Add($"Skipped unsafe record: {relative}");
                continue;
            }

            var destination = Path.GetFullPath(Path.Combine(
                bikeRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!IsInside(bikeRoot, destination))
            {
                warnings.Add($"Skipped unsafe record: {relative}");
                continue;
            }

            try
            {
                if (File.Exists(destination))
                {
                    File.Delete(destination);
                    removed++;
                }
            }
            catch (Exception ex)
            {
                _log.Warn($"Could not remove detected sound file {relative}: {ex.Message}");
                warnings.Add($"{relative}: {ex.Message}");
            }
        }

        _log.Info($"Removed {removed} detected sound file(s) from {bike} ({warnings.Count} warnings)");

        var message = warnings.Count == 0
            ? $"Removed {removed} detected sound file(s) from {bike}. Paints and models were not touched; there are no backups for these files."
            : $"Removed {removed} detected file(s) from {bike}; {warnings.Count} could not be removed.";

        return new SoundRemovalResult
        {
            Success = warnings.Count == 0,
            Message = message,
            Removed = removed,
            Warnings = warnings
        };
    }

    /// <summary>Called after a successful sound install; replaces any previous record for the bike.</summary>
    public void SaveInstall(InstallPlan plan)
    {
        if (!plan.IsBikeSound || string.IsNullOrWhiteSpace(plan.SoundBikeFolder) ||
            plan.Type is null)
        {
            return;
        }

        var bikeRoot = ResolveBikeRoot(plan.SoundBikeFolder);
        if (bikeRoot is null) return;

        var record = new SoundInstallRecord
        {
            Bike = plan.SoundBikeFolder,
            Pack = plan.SourceName,
            InstalledAt = DateTime.Now
        };

        foreach (var file in plan.Files)
        {
            var relative = Path.GetRelativePath(bikeRoot, file.DestinationPath)
                .Replace(Path.DirectorySeparatorChar, '/');
            if (relative.StartsWith("..", StringComparison.Ordinal)) continue;

            string? backup = null;
            if (plan.BackupsByDestination.TryGetValue(file.DestinationPath, out var backupPath))
            {
                backup = ToDataRelative(backupPath);
            }

            record.Files.Add(new SoundFileRecord { Path = relative, Backup = backup });
        }

        Directory.CreateDirectory(SoundsRoot);
        var manifest = ManifestPath(record.Bike);
        var temp = manifest + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(record, JsonOptions) + Environment.NewLine);
        File.Move(temp, manifest, overwrite: true);
        _log.Info($"Recorded sound pack “{record.Pack}” for {record.Bike} ({record.Files.Count} files)");
    }

    /// <summary>
    /// Removes exactly the files the tracked pack installed: added files are deleted,
    /// replaced files are restored from their backup. Paints and anything unlisted are kept.
    /// </summary>
    public SoundRemovalResult Remove(string bike)
    {
        var manifest = ManifestPath(bike);
        var record = Read(manifest);
        if (record is null)
        {
            return SoundRemovalResult.Fail($"No sound pack is recorded for {bike}.", manifest);
        }

        var bikesType = _config.Config.ModTypes.FirstOrDefault(type =>
            string.Equals(type.Key, "bikes", StringComparison.OrdinalIgnoreCase));
        if (bikesType is null)
        {
            return SoundRemovalResult.Fail("The bikes mod type is not configured.", manifest);
        }

        var bikeRoot = ResolveBikeRoot(record.Bike, bikesType);
        if (bikeRoot is null)
        {
            return SoundRemovalResult.Fail($"Bike folder “{record.Bike}” was not found.", manifest);
        }

        var warnings = new List<string>();
        var removed = 0;
        var restored = 0;

        foreach (var file in record.Files)
        {
            if (!IsSafeRelative(file.Path))
            {
                warnings.Add($"Skipped unsafe record: {file.Path}");
                continue;
            }

            var destination = Path.GetFullPath(Path.Combine(
                bikeRoot, file.Path.Replace('/', Path.DirectorySeparatorChar)));
            if (!IsInside(bikeRoot, destination))
            {
                warnings.Add($"Skipped unsafe record: {file.Path}");
                continue;
            }

            try
            {
                if (file.Backup is null)
                {
                    if (File.Exists(destination))
                    {
                        File.Delete(destination);
                        removed++;
                    }
                }
                else
                {
                    var backup = ResolveBackup(file.Backup);
                    if (backup is null || !File.Exists(backup))
                    {
                        warnings.Add($"Could not restore “{file.Path}”: backup is missing. The file was kept.");
                        continue;
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    File.Copy(backup, destination, overwrite: true);
                    restored++;
                }
            }
            catch (Exception ex)
            {
                _log.Warn($"Could not remove sound file {file.Path}: {ex.Message}");
                warnings.Add($"{file.Path}: {ex.Message}");
            }
        }

        RemoveEmptyFolders(bikeRoot, record.Files.Select(file => file.Path));

        if (warnings.Count == 0)
        {
            TryDeleteFile(manifest);
        }

        _log.Info(
            $"Removed sound pack “{record.Pack}” from {record.Bike}: {removed} deleted, {restored} restored, {warnings.Count} warnings");

        var message = warnings.Count == 0
            ? $"Removed “{record.Pack}” from {record.Bike}: {removed} file(s) deleted, {restored} restored."
            : $"Removed part of “{record.Pack}”: {removed} deleted, {restored} restored, {warnings.Count} warning(s). The record was kept.";

        return new SoundRemovalResult
        {
            Success = warnings.Count == 0,
            Message = message,
            Removed = removed,
            Restored = restored,
            Warnings = warnings,
            ManifestPath = manifest
        };
    }

    private string? ResolveBikeRoot(string bike, ModTypeConfig? bikesType = null)
    {
        bikesType ??= _config.Config.ModTypes.FirstOrDefault(type =>
            string.Equals(type.Key, "bikes", StringComparison.OrdinalIgnoreCase));
        if (bikesType is null) return null;

        var bikesRoot = Path.Combine(_config.Config.Game.ModsRoot, bikesType.Folder);
        var direct = PathUtil.FindChildIgnoreCase(bikesRoot, bike);
        if (direct is not null && Directory.Exists(direct)) return direct;

        var suffix = _config.Config.Mods.DisabledSuffix;
        if (!string.IsNullOrEmpty(suffix))
        {
            var disabled = PathUtil.FindChildIgnoreCase(bikesRoot, bike + suffix);
            if (disabled is not null && Directory.Exists(disabled)) return disabled;
        }

        return null;
    }

    private string? ResolveBackup(string stored)
    {
        if (string.IsNullOrWhiteSpace(stored)) return null;

        var path = Path.IsPathRooted(stored)
            ? stored
            : Path.Combine(_config.Data.Root, stored);

        var full = Path.GetFullPath(path);
        return IsInside(_config.Data.Root, full) ? full : null;
    }

    private string ToDataRelative(string path)
    {
        var relative = Path.GetRelativePath(_config.Data.Root, path);
        return relative.StartsWith("..", StringComparison.Ordinal) ? path : relative;
    }

    private SoundInstallRecord? Read(string path)
    {
        if (!File.Exists(path)) return null;

        try
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<SoundInstallRecord>(json, JsonOptions);
        }
        catch (Exception ex)
        {
            _log.Warn($"Could not read sound record {path}: {ex.Message}");
            return null;
        }
    }

    private static bool IsSafeRelative(string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || relative.StartsWith('/')) return false;
        return !relative.Split('/', '\\').Any(segment => segment is "" or "." or "..");
    }

    private static bool IsInside(string root, string path)
    {
        var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(path);
        return full.StartsWith(fullRoot, StringComparison.Ordinal);
    }

    private static string SafeFileName(string bike)
    {
        var builder = new System.Text.StringBuilder(bike.Length);
        foreach (var ch in bike)
        {
            builder.Append(ch is '/' or '\\' or '\0' ? '_' : ch);
        }
        return builder.Length == 0 ? "bike" : builder.ToString();
    }

    private static string StripDisabledSuffix(string name, string suffix) =>
        !string.IsNullOrEmpty(suffix) && name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
            ? name[..^suffix.Length]
            : name;

    /// <summary>Sound payload directly in the bike root: audio plus sfx.cfg/engine.scl.</summary>
    private static (List<string> Files, long Bytes) ScanSoundFiles(string bikeRoot)
    {
        var files = new List<string>();
        long bytes = 0;
        var hasAudio = false;
        var hasConfig = false;

        foreach (var file in PathUtil.EnumerateFilesSafe(bikeRoot, "*"))
        {
            var name = Path.GetFileName(file).ToLowerInvariant();
            var extension = Path.GetExtension(name);

            if (extension is ".wav" or ".ogg")
            {
                hasAudio = true;
            }
            else if (extension == ".scl" || name == "sfx.cfg")
            {
                hasConfig = true;
            }
            else
            {
                continue;
            }

            files.Add(Path.GetFileName(file));
            bytes += SafeLength(file);
        }

        return hasAudio && hasConfig ? (files, bytes) : (new List<string>(), 0);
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

    private static void RemoveEmptyFolders(string root, IEnumerable<string> installedRelativePaths)
    {
        try
        {
            var candidates = new HashSet<string>(StringComparer.Ordinal);

            foreach (var relative in installedRelativePaths)
            {
                var segments = relative.Split('/');
                if (segments.Any(segment =>
                        string.Equals(segment, "paints", StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                // Every directory between the bike root and the installed file.
                var current = Path.GetDirectoryName(relative.Replace('/', Path.DirectorySeparatorChar));
                while (!string.IsNullOrWhiteSpace(current) && current != "." &&
                       !current.StartsWith("..", StringComparison.Ordinal))
                {
                    candidates.Add(current);
                    current = Path.GetDirectoryName(current);
                }
            }

            foreach (var relative in candidates.OrderByDescending(path => path.Length))
            {
                var directory = Path.Combine(root, relative);
                if (!Directory.Exists(directory)) continue;
                if (!Directory.EnumerateFileSystemEntries(directory).Any())
                {
                    Directory.Delete(directory);
                }
            }
        }
        catch (Exception)
        {
            // Best effort only.
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception)
        {
            // The record can be removed manually later.
        }
    }
}
