using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MXBikesModManager.Services;

public sealed record PluginDownloadProgress(long BytesReceived, long? TotalBytes, string Message);

/// <summary>Network access used by <see cref="PluginInstaller"/>, replaceable in tests.</summary>
public interface IPluginDownloader
{
    Task DownloadAsync(string url, string destinationPath, IProgress<PluginDownloadProgress>? progress, CancellationToken ct);
    Task<string> GetStringAsync(string url, CancellationToken ct);
}

/// <summary>Downloads plugin archives and release metadata with HttpClient.</summary>
public sealed class HttpPluginDownloader : IPluginDownloader
{
    private static readonly HttpClient Shared = CreateHttpClient();
    private readonly HttpClient _http = Shared;

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(15)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MXBikesModManager/0.2.1");
        return client;
    }

    public async Task DownloadAsync(
        string url, string destinationPath, IProgress<PluginDownloadProgress>? progress, CancellationToken ct)
    {
        var dir = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        var total = response.Content.Headers.ContentLength;
        await using var input = await response.Content.ReadAsStreamAsync(ct);
        await using var output = File.Create(destinationPath);

        var buffer = new byte[81920];
        long received = 0;
        long lastReport = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, ct)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), ct);
            received += read;

            // 18 MB at 80 KB chunks would flood the UI; report about once per MB.
            if (received - lastReport < 1_000_000 && (total is null || received < total)) continue;
            lastReport = received;
            progress?.Report(new PluginDownloadProgress(
                received, total, total is > 0 ? $"Downloading… {received * 100 / total.Value}%" : "Downloading…"));
        }
    }

    public async Task<string> GetStringAsync(string url, CancellationToken ct)
    {
        using var response = await _http.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(ct);
    }
}

/// <summary>Where the plugin is and which versions are installed / available.</summary>
public sealed record PluginStatus
{
    public string? InstallRoot { get; init; }
    public string? PluginsRoot { get; init; }
    public string SettingsPath { get; init; } = string.Empty;
    public bool SettingsPresent { get; init; }
    public bool UninstallerPresent { get; init; }
    public string? InstalledVersion { get; init; }
    public string? LatestVersion { get; init; }
    public string? LatestError { get; init; }
    public string? CachedArchivePath { get; init; }
    public string? CachedVersion { get; init; }

    public bool InstallRootFound => InstallRoot is not null;
    public bool IsInstalled => InstalledVersion is not null;
    public bool CanUninstall => IsInstalled || SettingsPresent;

    public bool UpdateAvailable =>
        IsInstalled && LatestVersion is not null &&
        PluginInstaller.CompareVersions(LatestVersion, InstalledVersion) > 0;

    public string InstalledText => InstalledVersion is null
        ? "Not installed"
        : InstalledVersion == PluginInstaller.UnknownVersion
            ? "Installed (version unknown)"
            : $"Installed v{InstalledVersion}";

    public string LatestText => LatestVersion is null
        ? "Latest version: not checked"
        : !IsInstalled
            ? $"Latest: v{LatestVersion}"
            : UpdateAvailable
                ? $"Latest: v{LatestVersion} — update available"
                : $"Latest: v{LatestVersion} — up to date";
}

public sealed class PluginInstallResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;
    public string? Version { get; init; }
    public string? BackupPath { get; init; }
    public List<string> Errors { get; init; } = new();
}

/// <summary>
/// Installs the MXBMRP3 HUD plugin into the game's plugins/ folder from the official
/// release zip. The previous plugin files are backed up under data/backups before every
/// upgrade. User settings (PiBoSo/&lt;Game&gt;/mxbmrp3) are left alone unless the user
/// explicitly asks to remove them.
/// </summary>
public sealed class PluginInstaller
{
    public const string DisplayName = "MXBMRP3 HUD";
    public const string Author = "thomas4f";
    public const string License = "MIT";
    public const string Homepage = "https://mxb-mods.com/mxbmrp3/";
    public const string DloFileName = "mxbmrp3.dlo";
    public const string DataFolderName = "mxbmrp3_data";
    public const string UnknownVersion = "unknown";

    /// <summary>Written into the plugins folder by the upstream Windows Setup.</summary>
    public const string UninstallerFileName = "mxbmrp3_uninstall.exe";

    /// <summary>Licence notices that the upstream installer places inside mxbmrp3_data.</summary>
    private static readonly string[] NoticeFileNames = { "LICENSE", "THIRD_PARTY_LICENSES.md" };

    private const string GitHubRepo = "thomas4f/mxbmrp3";
    private const string ReleaseAssetName = "mxbmrp3.zip";

    private static readonly Regex VersionRegex = new(@"\bv(?<v>\d+(?:\.\d+)+)", RegexOptions.IgnoreCase);
    private static readonly Regex NumericVersionRegex = new(@"\b(?<v>\d+(?:\.\d+)+)");
    private static readonly Regex CachedNameRegex = new(@"^mxbmrp3-(?<v>.+)\.zip$", RegexOptions.IgnoreCase);

    private readonly ConfigService _config;
    private readonly LogService _log;
    private readonly IPluginDownloader _downloader;

    public PluginInstaller(ConfigService config, IPluginDownloader? downloader = null)
    {
        _config = config;
        _log = config.Log;
        _downloader = downloader ?? new HttpPluginDownloader();
    }

    public static bool IsGameFolder(string? path) => SteamLocator.IsGameFolder(path);

    /// <summary>Short one-line status used in the main window's status bar.</summary>
    public static string DescribeStatus(PluginStatus status)
    {
        if (!status.InstallRootFound) return "HUD plugin: game folder not found";
        if (!status.IsInstalled) return "HUD plugin: not installed";

        var version = status.InstalledVersion == UnknownVersion
            ? "installed"
            : $"v{status.InstalledVersion}";

        return status.UpdateAvailable
            ? $"HUD plugin: {version} → v{status.LatestVersion}"
            : $"HUD plugin: {version}";
    }

    /// <summary>Configured or auto-detected game install folder, without persisting anything.</summary>
    public string? ResolveInstallRoot()
    {
        var configured = _config.Config.Game.InstallRoot;
        if (IsGameFolder(configured)) return configured;

        if (!_config.Config.Game.AutoDetectInstallRoot) return null;

        var result = SteamLocator.FindGameInstallRoot(_config.Config.Game.AppId, _config.Config.Game.Name);
        return result.InstallRoot;
    }

    /// <summary>Where mr p3 keeps its settings: PiBoSo/&lt;Game&gt;/mxbmrp3 next to the mods folder.</summary>
    public string ResolveSettingsPath()
    {
        var modsRoot = _config.Config.Game.ModsRoot;
        if (string.IsNullOrWhiteSpace(modsRoot)) return string.Empty;

        var gameFolder = Path.GetDirectoryName(modsRoot.TrimEnd(Path.DirectorySeparatorChar));
        return string.IsNullOrWhiteSpace(gameFolder) ? string.Empty : Path.Combine(gameFolder, "mxbmrp3");
    }

    public PluginStatus GetStatus()
    {
        var root = ResolveInstallRoot();
        var plugins = root is null ? null : Path.Combine(root, "plugins");
        var cached = FindCachedDownload();
        var settings = ResolveSettingsPath();
        var uninstallerPresent = plugins is not null &&
                                 File.Exists(Path.Combine(plugins, UninstallerFileName));

        string? installed = null;
        if (plugins is not null)
        {
            installed = ReadInstalledVersion(plugins);
            if (installed is null &&
                (File.Exists(Path.Combine(plugins, DloFileName)) || uninstallerPresent))
            {
                installed = UnknownVersion;
            }
        }

        return new PluginStatus
        {
            InstallRoot = root,
            PluginsRoot = plugins,
            SettingsPath = settings,
            SettingsPresent = !string.IsNullOrWhiteSpace(settings) && Directory.Exists(settings),
            UninstallerPresent = uninstallerPresent,
            InstalledVersion = installed,
            CachedArchivePath = cached.Path,
            CachedVersion = cached.Version
        };
    }

    public async Task<PluginStatus> GetStatusAsync(bool checkLatest, CancellationToken ct = default)
    {
        var status = GetStatus();
        if (!checkLatest || !status.InstallRootFound) return status;

        var latest = await GetLatestVersionAsync(ct);
        return status with { LatestVersion = latest.Version, LatestError = latest.Error };
    }

    public async Task<(string? Version, string? Error)> GetLatestVersionAsync(CancellationToken ct = default)
    {
        // The release SBOM is small and not rate-limited, unlike the GitHub API.
        try
        {
            var json = await _downloader.GetStringAsync(_config.Config.Plugins.Mxbmrp3.VersionUrl, ct);
            using var doc = JsonDocument.Parse(json);
            var version = doc.RootElement
                .GetProperty("metadata")
                .GetProperty("component")
                .GetProperty("version")
                .GetString();

            if (!string.IsNullOrWhiteSpace(version)) return (version, null);
            return (null, "The release metadata did not contain a version.");
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _log.Warn($"Could not read the latest MXBMRP3 version: {ex.Message}");
            return (null, ex.Message);
        }
    }

    /// <summary>Most recent mxbmrp3-*.zip in data/downloads, if one was downloaded before.</summary>
    public (string? Path, string? Version) FindCachedDownload()
    {
        var dir = _config.Data.Downloads;
        if (!Directory.Exists(dir)) return (null, null);

        try
        {
            var newest = Directory.EnumerateFiles(dir, "mxbmrp3-*.zip")
                .Select(path => new FileInfo(path))
                .Where(file => file.Length > 0)
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .FirstOrDefault();

            if (newest is null) return (null, null);

            var match = CachedNameRegex.Match(newest.Name);
            return (newest.FullName, match.Success ? match.Groups["v"].Value : null);
        }
        catch (Exception ex)
        {
            _log.Warn($"Could not list cached plugin downloads: {ex.Message}");
            return (null, null);
        }
    }

    /// <summary>Downloads the latest archive into data/downloads and returns its path.</summary>
    public async Task<string> DownloadLatestAsync(
        IProgress<PluginDownloadProgress>? progress,
        IProgress<string>? stage,
        CancellationToken ct)
    {
        var (latest, _) = await GetLatestVersionAsync(ct);
        var label = latest ?? "latest";

        Directory.CreateDirectory(_config.Data.Downloads);
        var target = Path.Combine(_config.Data.Downloads, $"mxbmrp3-{label}.zip");

        if (File.Exists(target) && new FileInfo(target).Length > 0)
        {
            stage?.Report($"Using cached {Path.GetFileName(target)}.");
            return target;
        }

        var temp = target + ".part";
        try
        {
            stage?.Report("Downloading mxbmrp3.zip…");
            await _downloader.DownloadAsync(
                _config.Config.Plugins.Mxbmrp3.DownloadUrl, temp, progress, ct);

            var digest = await TryGetReleaseDigestAsync(ct);
            if (digest is not null && !Sha256Matches(temp, digest))
            {
                throw new InvalidOperationException(
                    "The downloaded archive does not match the published SHA-256 digest.");
            }

            File.Move(temp, target, overwrite: true);
            _log.Info($"Downloaded MXBMRP3 {label} to {target}");
            return target;
        }
        catch
        {
            TryDeleteFile(temp);
            throw;
        }
    }

    /// <summary>Downloads (or reuses) the latest release and installs it.</summary>
    public async Task<PluginInstallResult> InstallLatestAsync(
        IProgress<PluginDownloadProgress>? downloadProgress,
        IProgress<string>? stage,
        CancellationToken ct)
    {
        string archive;
        try
        {
            archive = await DownloadLatestAsync(downloadProgress, stage, ct);
        }
        catch (OperationCanceledException)
        {
            return Fail("Download cancelled.");
        }
        catch (Exception ex)
        {
            _log.Error("Plugin download failed", ex);
            return Fail($"Download failed: {ex.Message}");
        }

        return await InstallFromArchiveAsync(archive, stage, ct);
    }

    /// <summary>Installs from a release zip (or reuses a cached download when the path is empty).</summary>
    public async Task<PluginInstallResult> InstallFromArchiveAsync(
        string? archivePath,
        IProgress<string>? stage,
        CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(archivePath) && IsInstallerPackage(archivePath))
        {
            return Fail(
                "That is the Windows installer (.exe/.msi). Choose the mxbmrp3.zip release archive instead.");
        }

        if (string.IsNullOrWhiteSpace(archivePath))
        {
            archivePath = FindCachedDownload().Path ?? await DownloadLatestAsync(null, stage, ct);
        }

        if (!File.Exists(archivePath))
        {
            return Fail($"Archive not found: {archivePath}");
        }

        if (!archivePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            return Fail("Only the mxbmrp3.zip release archive is supported.");
        }

        return await Task.Run(() => InstallFromArchive(archivePath, stage, ct), ct);
    }

    private PluginInstallResult InstallFromArchive(
        string archivePath, IProgress<string>? stage, CancellationToken ct)
    {
        string? staging = null;
        string? backupPath = null;
        string? pluginsRoot = null;
        var backupItems = new List<BackupItem>();
        var copiedAnything = false;

        try
        {
            var root = ResolveInstallRoot();
            if (root is null)
            {
                return Fail("The MX Bikes install folder was not found. Set it in Settings first.");
            }

            pluginsRoot = Path.Combine(root, "plugins");
            Directory.CreateDirectory(pluginsRoot);

            staging = Path.Combine(_config.Data.Cache, "plugin-staging", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);

            stage?.Report("Extracting the release archive…");
            var staged = ExtractRelease(archivePath, staging, ct);
            if (staged.DloPath is null || !Directory.Exists(staged.DataPath))
            {
                return Fail("The archive does not contain mxbmrp3.dlo and mxbmrp3_data.");
            }

            var version = staged.Version ?? ReadInstalledVersionFromData(staged.DataPath);
            stage?.Report("Backing up the current plugin…");
            backupItems.Add(new BackupItem(Path.Combine(pluginsRoot, DloFileName), DloFileName));
            backupItems.Add(new BackupItem(Path.Combine(pluginsRoot, DataFolderName), DataFolderName));
            backupPath = BackupPaths(backupItems);
            if (backupPath is null && (File.Exists(Path.Combine(pluginsRoot, DloFileName)) ||
                                       Directory.Exists(Path.Combine(pluginsRoot, DataFolderName))))
            {
                return Fail("Could not back up the current plugin files. Nothing was changed.");
            }

            stage?.Report("Copying the plugin into the game folder…");
            copiedAnything = true;
            File.Copy(staged.DloPath, Path.Combine(pluginsRoot, DloFileName), overwrite: true);
            CopyDirectory(staged.DataPath, Path.Combine(pluginsRoot, DataFolderName));

            version ??= ReadInstalledVersion(pluginsRoot);

            _log.Info($"Installed {DisplayName} {version ?? string.Empty} into {pluginsRoot}");
            return new PluginInstallResult
            {
                Success = true,
                Version = version,
                BackupPath = backupPath,
                Message = version is null
                    ? $"Installed {DisplayName}."
                    : $"Installed {DisplayName} v{version}."
            };
        }
        catch (OperationCanceledException)
        {
            if (copiedAnything) RestoreFromBackup(backupItems, backupPath);
            return Fail("Install cancelled.");
        }
        catch (Exception ex)
        {
            _log.Error("Plugin install failed", ex);
            if (copiedAnything) RestoreFromBackup(backupItems, backupPath);
            return Fail($"Plugin install failed: {ex.Message}");
        }
        finally
        {
            if (staging is not null) TryDeleteDirectory(staging);
        }
    }

    /// <summary>
    /// Backs up and removes mxbmrp3.dlo, mxbmrp3_data and any leftover
    /// mxbmrp3_uninstall.exe. Settings are kept unless <paramref name="removeUserData"/>
    /// is true, in which case PiBoSo/&lt;Game&gt;/mxbmrp3 is backed up and removed too.
    /// </summary>
    public PluginInstallResult Uninstall(bool removeUserData = false)
    {
        var root = ResolveInstallRoot();
        if (root is null) return Fail("The MX Bikes install folder was not found.");

        var pluginsRoot = Path.Combine(root, "plugins");
        var items = new List<BackupItem>
        {
            new(Path.Combine(pluginsRoot, DloFileName), DloFileName),
            new(Path.Combine(pluginsRoot, DataFolderName), DataFolderName),
            new(Path.Combine(pluginsRoot, UninstallerFileName), UninstallerFileName)
        };

        if (removeUserData)
        {
            var userData = ResolveSettingsPath();
            if (IsSafeUserDataFolder(userData) && Directory.Exists(userData))
            {
                items.Add(new BackupItem(userData, "userdata"));
            }
        }

        var present = items.Where(item => File.Exists(item.LivePath) || Directory.Exists(item.LivePath)).ToList();
        if (present.Count == 0)
        {
            return Fail(removeUserData
                ? $"{DisplayName} is not installed and there are no settings to remove."
                : $"{DisplayName} is not installed.");
        }

        var backupPath = BackupPaths(items);
        if (backupPath is null)
        {
            return Fail("Could not back up the plugin files. Nothing was removed.");
        }

        var removedSettings = present.Any(item => item.RelativeName == "userdata");

        _log.Info(
            $"Uninstalled {DisplayName} (settings removed: {removedSettings}, backup: {backupPath})");

        return new PluginInstallResult
        {
            Success = true,
            BackupPath = backupPath,
            Message = removedSettings
                ? $"Removed {DisplayName} and its HUD settings, profiles and logs."
                : $"Removed {DisplayName}. Your settings were kept."
        };
    }

    public static string? ReadInstalledVersion(string pluginsRoot)
    {
        var dlo = PathUtil.FindChildIgnoreCase(pluginsRoot, DloFileName);
        if (dlo is not null && File.Exists(dlo))
        {
            var fromDlo = ReadVersionFromDloFile(dlo);
            if (fromDlo is not null) return fromDlo;
        }

        var dataFolder = PathUtil.FindChildIgnoreCase(pluginsRoot, DataFolderName);
        if (dataFolder is null || !Directory.Exists(dataFolder)) return null;
        return ReadInstalledVersionFromData(dataFolder);
    }

    /// <summary>
    /// Reads the PE version resource from the DLO. .NET's FileVersionInfo returns nothing for
    /// Windows DLLs on Linux, so the UTF-16 "FileVersion" string is located directly.
    /// </summary>
    public static string? ReadVersionFromDloFile(string dloPath)
    {
        try
        {
            var bytes = File.ReadAllBytes(dloPath);
            var key = Encoding.Unicode.GetBytes("FileVersion");
            var index = IndexOf(bytes, key);
            if (index < 0) return null;

            var cursor = index + key.Length;
            while (cursor + 1 < bytes.Length && bytes[cursor] == 0 && bytes[cursor + 1] == 0)
            {
                cursor += 2;
            }

            var text = new StringBuilder();
            while (cursor + 1 < bytes.Length)
            {
                var value = (char)(bytes[cursor] | (bytes[cursor + 1] << 8));
                if (value == '\0' || char.IsControl(value)) break;
                text.Append(value);
                cursor += 2;
            }

            var match = NumericVersionRegex.Match(text.ToString());
            return match.Success ? match.Groups["v"].Value : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static int IndexOf(byte[] haystack, byte[] needle)
    {
        for (var i = 0; i <= haystack.Length - needle.Length; i++)
        {
            var match = true;
            for (var j = 0; j < needle.Length; j++)
            {
                if (haystack[i + j] == needle[j]) continue;
                match = false;
                break;
            }

            if (match) return i;
        }

        return -1;
    }

    private static string? ReadInstalledVersionFromData(string dataFolder)
    {
        var readme = PathUtil.FindChildIgnoreCase(dataFolder, "README.txt");
        if (readme is null || !File.Exists(readme)) return null;

        try
        {
            using var reader = new StreamReader(readme);
            var firstLine = reader.ReadLine();
            if (string.IsNullOrWhiteSpace(firstLine)) return null;

            var match = VersionRegex.Match(firstLine);
            return match.Success ? match.Groups["v"].Value : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Compares dotted numeric versions. Returns &gt; 0 when <paramref name="a"/> is newer.</summary>
    public static int CompareVersions(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) && string.IsNullOrWhiteSpace(b)) return 0;
        if (string.IsNullOrWhiteSpace(a) || a == UnknownVersion) return -1;
        if (string.IsNullOrWhiteSpace(b) || b == UnknownVersion) return 1;

        var left = a.Split('.', StringSplitOptions.RemoveEmptyEntries);
        var right = b.Split('.', StringSplitOptions.RemoveEmptyEntries);

        for (var i = 0; i < Math.Max(left.Length, right.Length); i++)
        {
            var l = i < left.Length ? left[i] : "0";
            var r = i < right.Length ? right[i] : "0";

            if (long.TryParse(l, out var ln) && long.TryParse(r, out var rn))
            {
                if (ln != rn) return ln.CompareTo(rn);
                continue;
            }

            var comparison = string.Compare(l, r, StringComparison.OrdinalIgnoreCase);
            if (comparison != 0) return comparison;
        }

        return 0;
    }

    /// <summary>True when MX Bikes is running through Proton (best effort).</summary>
    public static bool IsGameRunning()
    {
        if (!OperatingSystem.IsLinux()) return false;

        try
        {
            foreach (var dir in Directory.EnumerateDirectories("/proc"))
            {
                if (!int.TryParse(Path.GetFileName(dir), out _)) continue;
                try
                {
                    var comm = File.ReadAllText(Path.Combine(dir, "comm")).Trim();
                    if (comm.Equals("mxbikes.exe", StringComparison.OrdinalIgnoreCase)) return true;
                }
                catch (Exception)
                {
                    // Processes come and go; ignore.
                }
            }
        }
        catch (Exception)
        {
            // /proc is best effort only.
        }

        return false;
    }

    public string PluginsFolderHint
    {
        get
        {
            var root = ResolveInstallRoot();
            return root is null
                ? "plugins folder not found"
                : Path.Combine(root, "plugins");
        }
    }

    private sealed record ExtractedRelease(string? DloPath, string DataPath, string? Version);

    /// <summary>Extracts only mxbmrp3.dlo and mxbmrp3_data from the release zip.</summary>
    private static ExtractedRelease ExtractRelease(string archivePath, string staging, CancellationToken ct)
    {
        var dataPath = Path.Combine(staging, DataFolderName);

        using var archive = ZipFile.OpenRead(archivePath);
        var entries = archive.Entries
            .Select(entry => new
            {
                Entry = entry,
                Key = entry.FullName.Replace('\\', '/')
            })
            .Where(item => item.Key.Length > 0 && !item.Key.EndsWith('/'))
            .ToList();

        var dlo = entries.FirstOrDefault(item =>
            !HasTraversal(item.Key) &&
            string.Equals(Path.GetFileName(item.Key), DloFileName, StringComparison.OrdinalIgnoreCase) &&
            item.Key.Count(c => c == '/') <= 1);

        if (dlo is null) return new ExtractedRelease(null, dataPath, null);

        var prefix = dlo.Key.Length > DloFileName.Length
            ? dlo.Key[..(dlo.Key.Length - DloFileName.Length)]
            : string.Empty;

        var dloPath = Path.Combine(staging, DloFileName);
        Directory.CreateDirectory(staging);
        ExtractEntry(dlo.Entry, dloPath);
        ct.ThrowIfCancellationRequested();

        var dataPrefix = prefix + DataFolderName + "/";
        var dataEntries = 0;

        foreach (var item in entries)
        {
            ct.ThrowIfCancellationRequested();
            if (!item.Key.StartsWith(dataPrefix, StringComparison.OrdinalIgnoreCase)) continue;

            var relative = item.Key[dataPrefix.Length..];
            if (relative.Length == 0 || HasTraversal(relative)) continue;

            var destination = Path.GetFullPath(Path.Combine(
                dataPath, relative.Replace('/', Path.DirectorySeparatorChar)));

            if (!IsInside(dataPath, destination)) continue;

            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            ExtractEntry(item.Entry, destination);
            dataEntries++;
        }

        if (dataEntries == 0) return new ExtractedRelease(dloPath, dataPath, null);

        // The upstream Setup ships the licence notices inside mxbmrp3_data. Do the same
        // from the zip so the installed tree matches and uninstall removes them with it.
        foreach (var notice in NoticeFileNames)
        {
            var noticeEntry = entries.FirstOrDefault(item =>
                string.Equals(item.Key, prefix + notice, StringComparison.OrdinalIgnoreCase));
            if (noticeEntry is null) continue;

            var noticePath = Path.GetFullPath(Path.Combine(dataPath, notice));
            if (!IsInside(dataPath, noticePath)) continue;

            ExtractEntry(noticeEntry.Entry, noticePath);
        }

        string? releaseVersion = null;
        var readmeEntry = entries.FirstOrDefault(item =>
            string.Equals(item.Key, prefix + "README.txt", StringComparison.OrdinalIgnoreCase));

        if (readmeEntry is not null)
        {
            using var reader = new StreamReader(readmeEntry.Entry.Open());
            var firstLine = reader.ReadLine();
            var match = firstLine is null ? Match.Empty : VersionRegex.Match(firstLine);
            if (match.Success) releaseVersion = match.Groups["v"].Value;
        }

        return new ExtractedRelease(
            dloPath, dataPath, releaseVersion ?? ReadInstalledVersionFromData(dataPath));
    }

    private static void ExtractEntry(ZipArchiveEntry entry, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        using var input = entry.Open();
        using var output = File.Create(destination);
        input.CopyTo(output);
    }

    private sealed record BackupItem(string LivePath, string RelativeName);

    private static bool IsPresent(BackupItem item) =>
        File.Exists(item.LivePath) || Directory.Exists(item.LivePath);

    /// <summary>
    /// Copies the given live files/folders into a timestamped backup folder, then removes
    /// them. If anything fails, the live files are left untouched (or restored).
    /// </summary>
    private string? BackupPaths(IReadOnlyList<BackupItem> items)
    {
        var present = items.Where(IsPresent).ToList();
        if (present.Count == 0) return null;

        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
        var backupRoot = Path.Combine(_config.Data.Backups, $"mxbmrp3-{stamp}");

        // Copy everything first: if anything fails, the originals are still untouched.
        try
        {
            Directory.CreateDirectory(backupRoot);
            foreach (var item in present)
            {
                var destination = Path.Combine(backupRoot, item.RelativeName);

                if (Directory.Exists(item.LivePath))
                {
                    CopyDirectory(item.LivePath, destination);
                }
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    File.Copy(item.LivePath, destination, overwrite: true);
                }
            }
        }
        catch (Exception ex)
        {
            _log.Error($"Could not back up the MXBMRP3 files to {backupRoot}", ex);
            TryDeleteDirectory(backupRoot);
            return null;
        }

        // Only remove the live files once every copy is safely in place.
        try
        {
            foreach (var item in present)
            {
                if (Directory.Exists(item.LivePath)) Directory.Delete(item.LivePath, recursive: true);
                else if (File.Exists(item.LivePath)) File.Delete(item.LivePath);
            }

            return backupRoot;
        }
        catch (Exception ex)
        {
            _log.Error($"Could not remove the MXBMRP3 files after backing them up to {backupRoot}", ex);
            RestoreFromBackup(present, backupRoot, onlyMissing: true);
            return null;
        }
    }

    private void RestoreFromBackup(
        IReadOnlyList<BackupItem> items, string? backupPath, bool onlyMissing = false)
    {
        if (backupPath is null) return;

        try
        {
            foreach (var item in items)
            {
                var source = Path.Combine(backupPath, item.RelativeName);
                var destination = item.LivePath;

                // When only filling gaps, never overwrite files that were not removed.
                if (onlyMissing && IsPresent(item)) continue;

                if (Directory.Exists(destination)) Directory.Delete(destination, recursive: true);
                else if (File.Exists(destination)) File.Delete(destination);

                if (Directory.Exists(source))
                {
                    CopyDirectory(source, destination);
                }
                else if (File.Exists(source))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    File.Copy(source, destination, overwrite: true);
                }
            }

            _log.Warn($"Restored the previous MXBMRP3 files from {backupPath}");
        }
        catch (Exception ex)
        {
            _log.Error("Could not restore the previous MXBMRP3 files", ex);
        }
    }

    /// <summary>Only ever delete a folder that is actually the plugin's mxbmrp3 settings folder.</summary>
    private static bool IsSafeUserDataFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;

        var trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return string.Equals(Path.GetFileName(trimmed), "mxbmrp3", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<string?> TryGetReleaseDigestAsync(CancellationToken ct)
    {
        try
        {
            var json = await _downloader.GetStringAsync(
                $"https://api.github.com/repos/{GitHubRepo}/releases/latest", ct);

            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("assets", out var assets)) return null;

            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
                if (!string.Equals(name, ReleaseAssetName, StringComparison.OrdinalIgnoreCase)) continue;

                return asset.TryGetProperty("digest", out var digestElement)
                    ? digestElement.GetString()
                    : null;
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _log.Warn($"Could not read the published archive digest: {ex.Message}");
        }

        return null;
    }

    private static bool Sha256Matches(string path, string digest)
    {
        var expected = digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
            ? digest["sha256:".Length..]
            : digest;

        using var stream = File.OpenRead(path);
        var actual = Convert.ToHexString(SHA256.HashData(stream));
        return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsInstallerPackage(string path)
    {
        var extension = Path.GetExtension(path);
        return extension.Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".msi", StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasTraversal(string key)
    {
        if (key.StartsWith('/') || key.StartsWith('\\')) return true;

        return key.Split('/', '\\').Any(segment =>
            segment == ".." || segment.Contains(':', StringComparison.Ordinal));
    }

    private static bool IsInside(string root, string path)
    {
        var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(fullRoot, StringComparison.Ordinal);
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);

        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
        }

        foreach (var dir in Directory.EnumerateDirectories(source))
        {
            CopyDirectory(dir, Path.Combine(target, Path.GetFileName(dir)));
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
            // Best effort.
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
        catch (Exception)
        {
            // Best effort.
        }
    }

    private static PluginInstallResult Fail(string message) => new()
    {
        Success = false,
        Message = message,
        Errors = { message }
    };
}
