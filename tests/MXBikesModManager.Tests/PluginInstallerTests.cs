using System.IO.Compression;
using MXBikesModManager.Services;
using Xunit;

namespace MXBikesModManager.Tests;

public class PluginInstallerTests
{
    private sealed class FakeDownloader : IPluginDownloader
    {
        public string VersionJson { get; set; } =
            """{"metadata":{"component":{"version":"1.36.0.74"}}}""";

        public string ApiJson { get; set; } = "{}";

        public Action<string>? OnDownload { get; set; }

        public Task DownloadAsync(
            string url, string destinationPath, IProgress<PluginDownloadProgress>? progress, CancellationToken ct)
        {
            OnDownload?.Invoke(destinationPath);
            progress?.Report(new PluginDownloadProgress(10, 10, "Downloading…"));
            return Task.CompletedTask;
        }

        public Task<string> GetStringAsync(string url, CancellationToken ct) =>
            Task.FromResult(url.Contains("cdx", StringComparison.OrdinalIgnoreCase) ? VersionJson : ApiJson);
    }

    private static (TestEnvironment Env, PluginInstaller Installer, string GameRoot, string PluginsRoot) Setup(
        IPluginDownloader? downloader = null)
    {
        var env = new TestEnvironment(config =>
        {
            config.Game.AutoDetectInstallRoot = false;
        });

        var gameRoot = Path.Combine(env.Root, "game", "MX Bikes");
        Directory.CreateDirectory(gameRoot);
        File.WriteAllText(Path.Combine(gameRoot, "mxbikes.exe"), string.Empty);

        var pluginsRoot = Path.Combine(gameRoot, "plugins");
        Directory.CreateDirectory(pluginsRoot);

        env.Config.Config.Game.InstallRoot = gameRoot;
        return (env, new PluginInstaller(env.Config, downloader), gameRoot, pluginsRoot);
    }

    private static string MakeZip(TestDir temp, params (string Name, string Content)[] entries)
    {
        var path = Path.Combine(temp.Path, $"mxbmrp3-{Guid.NewGuid():N}.zip");
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);

        foreach (var (name, content) in entries)
        {
            var entry = archive.CreateEntry(name);
            using var writer = new StreamWriter(entry.Open());
            writer.Write(content);
        }

        return path;
    }

    [Fact]
    public async Task Installs_only_the_mx_bikes_dlo_and_data_folder()
    {
        using var temp = new TestDir();
        var (env, installer, _, plugins) = Setup();
        using var scope = env;

        var zip = MakeZip(temp,
            ("mxbmrp3.dlo", "dlo"),
            ("mxbmrp3_data/README.txt", "# MXBMRP3 v1.36.0.74\n"),
            ("mxbmrp3_data/fonts/a.fnt", "font"),
            ("mxbmrp3_gpb.dlo", "gpb"),
            ("LICENSE", "mit"),
            ("THIRD_PARTY_LICENSES.md", "notices"));

        var result = await installer.InstallFromArchiveAsync(zip, null, CancellationToken.None);

        Assert.True(result.Success, result.Message);
        Assert.Equal("1.36.0.74", result.Version);
        Assert.True(File.Exists(Path.Combine(plugins, "mxbmrp3.dlo")));
        Assert.True(File.Exists(Path.Combine(plugins, "mxbmrp3_data", "fonts", "a.fnt")));
        Assert.False(File.Exists(Path.Combine(plugins, "mxbmrp3_gpb.dlo")));
        Assert.False(File.Exists(Path.Combine(plugins, "LICENSE")));

        // The upstream Setup puts the notices inside mxbmrp3_data; match it.
        Assert.Equal("mit", File.ReadAllText(Path.Combine(plugins, "mxbmrp3_data", "LICENSE")));
        Assert.Equal(
            "notices",
            File.ReadAllText(Path.Combine(plugins, "mxbmrp3_data", "THIRD_PARTY_LICENSES.md")));
    }

    [Fact]
    public async Task Strips_a_wrapper_folder_from_the_archive()
    {
        using var temp = new TestDir();
        var (env, installer, _, plugins) = Setup();
        using var scope = env;

        var zip = MakeZip(temp,
            ("mxbmrp3-1.36.0/mxbmrp3.dlo", "dlo"),
            ("mxbmrp3-1.36.0/mxbmrp3_data/README.txt", "# MXBMRP3 v1.36.0.74\n"),
            ("mxbmrp3-1.36.0/mxbmrp3_data/a.txt", "a"));

        var result = await installer.InstallFromArchiveAsync(zip, null, CancellationToken.None);

        Assert.True(result.Success, result.Message);
        Assert.True(File.Exists(Path.Combine(plugins, "mxbmrp3.dlo")));
        Assert.True(File.Exists(Path.Combine(plugins, "mxbmrp3_data", "a.txt")));
        Assert.False(Directory.Exists(Path.Combine(plugins, "mxbmrp3-1.36.0")));
    }

    [Fact]
    public async Task Upgrade_backs_up_the_old_plugin_and_keeps_native_files()
    {
        using var temp = new TestDir();
        var (env, installer, _, plugins) = Setup();
        using var scope = env;

        File.WriteAllText(Path.Combine(plugins, "proxy64.dlo"), "native");
        File.WriteAllText(Path.Combine(plugins, "mxbmrp3.dlo"), "old-dlo");
        Directory.CreateDirectory(Path.Combine(plugins, "mxbmrp3_data"));
        File.WriteAllText(Path.Combine(plugins, "mxbmrp3_data", "old-bundled.txt"), "old");

        var zip = MakeZip(temp,
            ("mxbmrp3.dlo", "new-dlo"),
            ("mxbmrp3_data/README.txt", "# MXBMRP3 v1.36.0.74\n"));

        var result = await installer.InstallFromArchiveAsync(zip, null, CancellationToken.None);

        Assert.True(result.Success, result.Message);
        Assert.Equal("new-dlo", File.ReadAllText(Path.Combine(plugins, "mxbmrp3.dlo")));
        Assert.Equal("native", File.ReadAllText(Path.Combine(plugins, "proxy64.dlo")));
        Assert.False(File.Exists(Path.Combine(plugins, "mxbmrp3_data", "old-bundled.txt")));

        Assert.False(string.IsNullOrWhiteSpace(result.BackupPath));
        Assert.True(File.Exists(Path.Combine(result.BackupPath!, "mxbmrp3.dlo")));
        Assert.True(File.Exists(Path.Combine(result.BackupPath!, "mxbmrp3_data", "old-bundled.txt")));
        Assert.StartsWith(env.Config.Data.Backups, result.BackupPath!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Traversal_entries_are_skipped()
    {
        using var temp = new TestDir();
        var (env, installer, gameRoot, plugins) = Setup();
        using var scope = env;

        var zip = MakeZip(temp,
            ("mxbmrp3.dlo", "dlo"),
            ("mxbmrp3_data/ok.txt", "ok"),
            ("mxbmrp3_data/../../escape.txt", "escape"),
            ("mxbmrp3_data/../../../../escape2.txt", "escape"));

        var result = await installer.InstallFromArchiveAsync(zip, null, CancellationToken.None);

        Assert.True(result.Success, result.Message);
        Assert.True(File.Exists(Path.Combine(plugins, "mxbmrp3_data", "ok.txt")));
        Assert.False(File.Exists(Path.Combine(gameRoot, "escape.txt")));
        Assert.False(File.Exists(Path.Combine(plugins, "escape.txt")));
        Assert.Empty(Directory.GetFiles(env.Root, "escape*.txt", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task The_windows_installer_is_rejected_with_a_hint()
    {
        using var temp = new TestDir();
        var (env, installer, _, _) = Setup();
        using var scope = env;

        var exe = Path.Combine(temp.Path, "mxbmrp3-Setup.exe");
        File.WriteAllText(exe, "MZ");

        var result = await installer.InstallFromArchiveAsync(exe, null, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("mxbmrp3.zip", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Uninstall_removes_the_plugin_but_keeps_user_settings()
    {
        using var temp = new TestDir();
        var (env, installer, _, plugins) = Setup();
        using var scope = env;

        var zip = MakeZip(temp,
            ("mxbmrp3.dlo", "dlo"),
            ("mxbmrp3_data/README.txt", "# MXBMRP3 v1.36.0.74\n"));
        Assert.True((await installer.InstallFromArchiveAsync(zip, null, CancellationToken.None)).Success);

        var settings = Path.Combine(env.ModsRoot, "..", "mxbmrp3");
        Directory.CreateDirectory(settings);
        File.WriteAllText(Path.Combine(settings, "settings.ini"), "keep-me");
        File.WriteAllText(Path.Combine(plugins, "proxy64.dlo"), "native");

        var result = installer.Uninstall();

        Assert.True(result.Success, result.Message);
        Assert.False(File.Exists(Path.Combine(plugins, "mxbmrp3.dlo")));
        Assert.False(Directory.Exists(Path.Combine(plugins, "mxbmrp3_data")));
        Assert.True(File.Exists(Path.Combine(plugins, "proxy64.dlo")));
        Assert.Equal("keep-me", File.ReadAllText(Path.Combine(settings, "settings.ini")));
        Assert.Contains("settings were kept", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Uninstall_removes_the_upstream_uninstaller_too()
    {
        using var temp = new TestDir();
        var (env, installer, _, plugins) = Setup();
        using var scope = env;

        var zip = MakeZip(temp,
            ("mxbmrp3.dlo", "dlo"),
            ("mxbmrp3_data/README.txt", "# MXBMRP3 v1.36.0.74\n"));
        Assert.True((await installer.InstallFromArchiveAsync(zip, null, CancellationToken.None)).Success);

        // The Windows Setup writes its uninstaller next to the DLO.
        File.WriteAllText(Path.Combine(plugins, "mxbmrp3_uninstall.exe"), "MZ");

        var result = installer.Uninstall();

        Assert.True(result.Success, result.Message);
        Assert.False(File.Exists(Path.Combine(plugins, "mxbmrp3_uninstall.exe")));
        Assert.True(File.Exists(Path.Combine(result.BackupPath!, "mxbmrp3_uninstall.exe")));
        Assert.Empty(Directory.GetFiles(plugins, "mxbmrp3*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Uninstall_can_remove_the_user_settings_after_backing_them_up()
    {
        using var temp = new TestDir();
        var (env, installer, _, _) = Setup();
        using var scope = env;

        var zip = MakeZip(temp,
            ("mxbmrp3.dlo", "dlo"),
            ("mxbmrp3_data/README.txt", "# MXBMRP3 v1.36.0.74\n"));
        Assert.True((await installer.InstallFromArchiveAsync(zip, null, CancellationToken.None)).Success);

        var settings = Path.Combine(env.ModsRoot, "..", "mxbmrp3");
        Directory.CreateDirectory(Path.Combine(settings, "profiles"));
        File.WriteAllText(Path.Combine(settings, "settings.ini"), "remove-me");

        var result = installer.Uninstall(removeUserData: true);

        Assert.True(result.Success, result.Message);
        Assert.False(Directory.Exists(settings));
        Assert.Contains("HUD settings", result.Message, StringComparison.OrdinalIgnoreCase);

        var backup = Path.Combine(result.BackupPath!, "userdata");
        Assert.Equal("remove-me", File.ReadAllText(Path.Combine(backup, "settings.ini")));
        Assert.True(Directory.Exists(Path.Combine(backup, "profiles")));
    }

    [Fact]
    public void Settings_only_installations_can_still_be_cleaned_up()
    {
        var (env, installer, _, _) = Setup();
        using var scope = env;

        var settings = Path.Combine(env.ModsRoot, "..", "mxbmrp3");
        Directory.CreateDirectory(settings);
        File.WriteAllText(Path.Combine(settings, "settings.ini"), "leftover");

        var status = installer.GetStatus();
        Assert.False(status.IsInstalled);
        Assert.True(status.SettingsPresent);
        Assert.True(status.CanUninstall);

        var result = installer.Uninstall(removeUserData: true);

        Assert.True(result.Success, result.Message);
        Assert.False(Directory.Exists(settings));
    }

    [Fact]
    public void A_leftover_upstream_uninstaller_is_detected_and_removed()
    {
        var (env, installer, _, plugins) = Setup();
        using var scope = env;

        File.WriteAllText(Path.Combine(plugins, "mxbmrp3_uninstall.exe"), "MZ");

        var status = installer.GetStatus();
        Assert.True(status.UninstallerPresent);
        Assert.True(status.IsInstalled);
        Assert.Equal(PluginInstaller.UnknownVersion, status.InstalledVersion);

        var result = installer.Uninstall();

        Assert.True(result.Success, result.Message);
        Assert.False(File.Exists(Path.Combine(plugins, "mxbmrp3_uninstall.exe")));
    }

    [Fact]
    public async Task Status_reads_the_installed_version_and_detects_updates()
    {
        using var temp = new TestDir();
        var downloader = new FakeDownloader();
        var (env, installer, _, _) = Setup(downloader);
        using var scope = env;

        var zip = MakeZip(temp,
            ("mxbmrp3.dlo", "dlo"),
            ("mxbmrp3_data/README.txt", "# MXBMRP3 v1.30.0\n"));
        Assert.True((await installer.InstallFromArchiveAsync(zip, null, CancellationToken.None)).Success);

        var status = await installer.GetStatusAsync(checkLatest: true, CancellationToken.None);

        Assert.True(status.InstallRootFound);
        Assert.True(status.IsInstalled);
        Assert.Equal("1.30.0", status.InstalledVersion);
        Assert.Equal("1.36.0.74", status.LatestVersion);
        Assert.True(status.UpdateAvailable);
    }

    [Fact]
    public async Task Status_reports_not_installed_when_the_plugins_folder_is_empty()
    {
        var (env, installer, _, _) = Setup();
        using var scope = env;

        var status = await installer.GetStatusAsync(checkLatest: true, CancellationToken.None);

        Assert.True(status.InstallRootFound);
        Assert.False(status.IsInstalled);
        Assert.Equal("1.36.0.74", status.LatestVersion);
        Assert.False(status.UpdateAvailable);
    }

    [Fact]
    public async Task Latest_version_falls_back_to_an_error_when_the_metadata_is_broken()
    {
        var (env, _, _, _) = Setup(new FakeDownloader { VersionJson = "not json" });
        using var scope = env;

        var installer = new PluginInstaller(env.Config, new FakeDownloader { VersionJson = "not json" });
        var (version, error) = await installer.GetLatestVersionAsync(CancellationToken.None);

        Assert.Null(version);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void Cached_downloads_are_found_with_their_version()
    {
        var (env, installer, _, _) = Setup();
        using var scope = env;

        var dir = env.Config.Data.Downloads;
        Directory.CreateDirectory(dir);
        var zip = Path.Combine(dir, "mxbmrp3-1.36.0.74.zip");
        File.WriteAllText(zip, "zip");

        var (path, version) = installer.FindCachedDownload();

        Assert.Equal(zip, path);
        Assert.Equal("1.36.0.74", version);
    }

    [Theory]
    [InlineData("1.36.0.74", "1.30.0", 1)]
    [InlineData("1.30.0", "1.36.0.74", -1)]
    [InlineData("1.36", "1.36.0.0", 0)]
    [InlineData("1.36.0.74", "1.36.0.74", 0)]
    public void Versions_are_compared_numerically(string a, string b, int expectedSign)
    {
        Assert.Equal(expectedSign, Math.Sign(PluginInstaller.CompareVersions(a, b)));
    }

    [Fact]
    public void Reads_the_version_from_the_dlo_version_resource()
    {
        using var temp = new TestDir();
        var path = Path.Combine(temp.Path, "mxbmrp3.dlo");

        var bytes = new List<byte>();
        bytes.AddRange(System.Text.Encoding.Unicode.GetBytes("FileVersion\0"));
        bytes.AddRange(System.Text.Encoding.Unicode.GetBytes("1.36.0.74\0"));
        bytes.AddRange(System.Text.Encoding.Unicode.GetBytes("ProductName\0"));
        bytes.AddRange(System.Text.Encoding.Unicode.GetBytes("MXBMRP3\0"));
        File.WriteAllBytes(path, bytes.ToArray());

        Assert.Equal("1.36.0.74", PluginInstaller.ReadVersionFromDloFile(path));
    }

    [Fact]
    public void Missing_install_root_is_reported_clearly()
    {
        var env = new TestEnvironment(config =>
        {
            config.Game.AutoDetectInstallRoot = false;
            config.Game.InstallRoot = string.Empty;
        });
        using var scope = env;

        var installer = new PluginInstaller(env.Config);
        var status = installer.GetStatus();

        Assert.False(status.InstallRootFound);
        Assert.Equal("HUD plugin: game folder not found", PluginInstaller.DescribeStatus(status));
    }
}
