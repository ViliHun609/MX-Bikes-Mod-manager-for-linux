using MXBikesModManager.Services;

namespace MXBikesModManager;

/// <summary>Headless mode used for smoke tests and troubleshooting.</summary>
public static class CliRunner
{
    public static int RunScan(CliOptions options)
    {
        if (options.Mode == CliMode.Help)
        {
            Console.WriteLine(CliOptions.Usage);
            return 0;
        }

        var config = ConfigService.Load(options.ConfigPath);
        if (!string.IsNullOrWhiteSpace(options.ModsRoot))
        {
            config.Config.Game.ModsRoot = options.ModsRoot!;
        }

        Console.WriteLine($"Config:    {config.ConfigPath}");
        Console.WriteLine($"Data:      {config.Data.Root}");
        Console.WriteLine($"Mods root: {config.Config.Game.ModsRoot}");

        if (!Directory.Exists(config.Config.Game.ModsRoot))
        {
            Console.Error.WriteLine("Mods folder does not exist.");
            return 2;
        }

        var cache = new MetadataCache(config.Data.Cache, config.Log);
        var scanner = new ModScanner(config, cache);
        var started = DateTime.UtcNow;
        var failures = 0;

        Console.WriteLine();
        Console.WriteLine($"{"Type",-10} {"Total",6} {"Enabled",8} {"Disabled",9} {"Preview",8} {"Size",10}  Problems");
        Console.WriteLine(new string('-', 78));

        long totalSize = 0;
        var totalMods = 0;

        foreach (var type in config.Config.ModTypes)
        {
            var result = scanner.ScanTypeAsync(type, CancellationToken.None).GetAwaiter().GetResult();
            var enabled = result.Entries.Count(e => e.IsEnabled);
            var disabled = result.Entries.Count - enabled;
            var size = result.Entries.Sum(e => e.SizeBytes);
            totalSize += size;
            totalMods += result.Entries.Count;
            failures += result.Problems.Count;

            Console.WriteLine(
                $"{type.DisplayTitle,-10} {result.Entries.Count,6} {enabled,8} {disabled,9} {result.WithPreview,8} " +
                $"{PathUtil.FormatSize(size),10}  {(result.Problems.Count > 0 ? result.Problems[0] : string.Empty)}");

            var categories = result.Entries
                .Where(e => !string.IsNullOrEmpty(e.Category))
                .GroupBy(e => e.Category)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (categories.Count > 0)
            {
                Console.WriteLine("    categories: " +
                    string.Join(" · ", categories.Select(g => $"{g.Key} {g.Count()}")));
            }

            foreach (var entry in result.Entries.Take(3))
            {
                var name = entry.DisplayName;
                var preview = entry.Preview is null ? "" : " [preview]";
                Console.WriteLine($"    · {name}{preview}  ({PathUtil.FormatSize(entry.SizeBytes)})");
            }
        }

        cache.SaveIfDirty();
        var elapsed = (DateTime.UtcNow - started).TotalSeconds;
        Console.WriteLine(new string('-', 78));
        Console.WriteLine($"{totalMods} mods, {PathUtil.FormatSize(totalSize)} total, scanned in {elapsed:0.00}s");
        Console.WriteLine($"Log: {Path.Combine(config.Data.Logs, "app.log")}");

        return failures == 0 ? 0 : 1;
    }

    public static int RunPlugin(CliOptions options)
    {
        var config = ConfigService.Load(options.ConfigPath);
        if (!string.IsNullOrWhiteSpace(options.InstallRoot))
        {
            config.Config.Game.InstallRoot = options.InstallRoot!;
            config.Config.Game.AutoDetectInstallRoot = false;
        }

        var installer = new PluginInstaller(config);
        var ct = CancellationToken.None;

        if (options.Mode == CliMode.PluginStatus)
        {
            var status = installer.GetStatusAsync(checkLatest: true, ct).GetAwaiter().GetResult();

            Console.WriteLine($"Config:       {config.ConfigPath}");
            Console.WriteLine($"Game folder:  {status.InstallRoot ?? "(not found)"}");
            Console.WriteLine($"Plugins:      {status.PluginsRoot ?? "(none)"}");
            Console.WriteLine($"Installed:    {status.InstalledText}");
            Console.WriteLine(status.LatestError is null
                ? $"Latest:       {(status.LatestVersion is null ? "(unknown)" : "v" + status.LatestVersion)}"
                : $"Latest:       could not check ({status.LatestError})");
            if (status.UpdateAvailable) Console.WriteLine("Update:       available");
            if (status.CachedArchivePath is not null) Console.WriteLine($"Cached zip:   {status.CachedArchivePath}");
            if (!string.IsNullOrWhiteSpace(status.SettingsPath))
            {
                Console.WriteLine(
                    $"HUD settings: {status.SettingsPath}{(status.SettingsPresent ? "" : " (not present)")}");
            }

            return status.InstallRootFound ? 0 : 2;
        }

        if (options.Mode == CliMode.UninstallPlugin)
        {
            var uninstallResult = installer.Uninstall(options.RemoveSettings);
            Console.WriteLine(uninstallResult.Message);
            if (!string.IsNullOrWhiteSpace(uninstallResult.BackupPath))
            {
                Console.WriteLine($"Backup: {uninstallResult.BackupPath}");
            }

            foreach (var error in uninstallResult.Errors) Console.Error.WriteLine(error);
            return uninstallResult.Success ? 0 : 2;
        }

        if (PluginInstaller.IsGameRunning())
        {
            Console.Error.WriteLine("MX Bikes is running. Close it before installing or updating the plugin.");
            return 2;
        }

        var stage = new Progress<string>(text => Console.WriteLine(text));
        var download = new Progress<PluginDownloadProgress>(p => Console.WriteLine(
            p.TotalBytes is { } total
                ? $"{p.Message} ({p.BytesReceived}/{total} bytes)"
                : $"{p.Message} ({p.BytesReceived} bytes)"));

        var result = string.IsNullOrWhiteSpace(options.FromPath)
            ? installer.InstallLatestAsync(download, stage, ct).GetAwaiter().GetResult()
            : installer.InstallFromArchiveAsync(options.FromPath, stage, ct).GetAwaiter().GetResult();

        Console.WriteLine(result.Message);
        if (!string.IsNullOrWhiteSpace(result.BackupPath))
        {
            Console.WriteLine($"Backup: {result.BackupPath}");
        }

        foreach (var error in result.Errors) Console.Error.WriteLine(error);
        return result.Success ? 0 : 2;
    }

    public static int RunStorageReport(CliOptions options)
    {
        var config = ConfigService.Load(options.ConfigPath);
        if (!string.IsNullOrWhiteSpace(options.ModsRoot))
        {
            config.Config.Game.ModsRoot = options.ModsRoot!;
        }

        try
        {
            var report = new StorageReportService(config)
                .BuildAsync(CancellationToken.None)
                .GetAwaiter()
                .GetResult();

            Console.Write(options.Json
                ? StorageReportFormatter.ToJson(report)
                : StorageReportFormatter.ToText(report));
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Could not build the storage report: {ex.Message}");
            return 2;
        }
    }
}
