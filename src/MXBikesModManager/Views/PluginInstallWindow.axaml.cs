using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using MXBikesModManager.Services;

namespace MXBikesModManager.Views;

public partial class PluginInstallWindow : Window
{
    private readonly ConfigService _config;
    private readonly PluginInstaller _installer;
    private readonly CancellationTokenSource _cts = new();
    private PluginStatus _status = new();
    private bool _busy;

    /// <summary>Designer-only constructor; the app always passes the loaded config.</summary>
    public PluginInstallWindow()
    {
        InitializeComponent();
        _config = null!;
        _installer = null!;
    }

    public PluginInstallWindow(ConfigService config, Window owner) : this(config)
    {
        Owner = owner;
    }

    public PluginInstallWindow(ConfigService config) : this()
    {
        _config = config;
        _installer = new PluginInstaller(config);

        Opened += async (_, _) =>
        {
            try
            {
                await RefreshStatusAsync(checkLatest: true);
            }
            catch (OperationCanceledException)
            {
                // Closed while the update check was in flight.
            }
            catch (Exception ex)
            {
                _config.Log.Error("Could not load the plugin status", ex);
                Warn($"Could not load the plugin status: {ex.Message}");
            }
        };

        Closed += (_, _) => _cts.Cancel();
    }

    private async Task RefreshStatusAsync(bool checkLatest)
    {
        _status = checkLatest
            ? await _installer.GetStatusAsync(true, _cts.Token)
            : _installer.GetStatus();

        InstallRootText.Text = string.IsNullOrWhiteSpace(_status.InstallRoot)
            ? "Not found"
            : _status.InstallRoot;
        PluginsRootText.Text = string.IsNullOrWhiteSpace(_status.PluginsRoot)
            ? string.Empty
            : $"Plugins: {_status.PluginsRoot}";
        SettingsPathText.Text = string.IsNullOrWhiteSpace(_status.SettingsPath)
            ? string.Empty
            : $"HUD settings: {_status.SettingsPath}";

        RootHintText.IsVisible = !_status.InstallRootFound;
        BrowseRootButton.IsVisible = !_status.InstallRootFound;
        SourcePanel.IsVisible = _status.InstallRootFound;

        StatusText.Text = _status.InstalledText;
        if (!_status.InstallRootFound)
        {
            LatestText.Text = "The game folder was not found automatically.";
        }
        else if (_status.LatestError is not null)
        {
            LatestText.Text = $"Latest version: could not check ({_status.LatestError})";
        }
        else if (_status.LatestVersion is null)
        {
            LatestText.Text = _status.IsInstalled
                ? "Latest version: not checked yet."
                : "The plugin is not installed.";
        }
        else
        {
            LatestText.Text = _status.LatestText;
        }

        CachedRadio.IsVisible = _status.CachedArchivePath is not null;
        CachedRadio.Content = _status.CachedVersion is null
            ? "Use the cached download"
            : $"Use the cached download (v{_status.CachedVersion})";

        if (_status.CachedArchivePath is null && CachedRadio.IsChecked == true)
        {
            DownloadRadio.IsChecked = true;
        }

        RemoveSettingsCheck.IsVisible = _status.SettingsPresent;
        if (!_status.IsInstalled && _status.SettingsPresent)
        {
            // Nothing else is removable, so default this on rather than fail silently.
            RemoveSettingsCheck.IsChecked = true;
        }

        InstallButton.Content = !_status.IsInstalled
            ? "Install"
            : _status.UpdateAvailable ? "Update" : "Reinstall";
        InstallButton.IsEnabled = _status.InstallRootFound && !_busy;
        UninstallButton.IsEnabled = !_busy && _status.CanUninstall;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        Progress.IsVisible = busy;
        Progress.IsIndeterminate = busy;
        Progress.Value = 0;
        StageText.IsVisible = busy;
        if (busy) StageText.Text = "Working…";

        InstallButton.IsEnabled = !busy && _status.InstallRootFound;
        UninstallButton.IsEnabled = !busy && _status.CanUninstall;
        DownloadRadio.IsEnabled = !busy;
        CachedRadio.IsEnabled = !busy;
        FileRadio.IsEnabled = !busy;
    }

    private async void OnInstall(object? sender, RoutedEventArgs e)
    {
        if (_busy) return;
        HideWarning();

        if (!_status.InstallRootFound)
        {
            Warn("The game folder was not found. Choose it with “Choose game folder…” or set it in Settings.");
            return;
        }

        if (PluginInstaller.IsGameRunning())
        {
            Warn("MX Bikes is running. Close it, then install or update the plugin.");
            return;
        }

        string? archive = null;
        if (FileRadio.IsChecked == true)
        {
            archive = await PickArchiveAsync();
            if (archive is null) return;
        }
        else if (CachedRadio.IsChecked == true)
        {
            archive = _status.CachedArchivePath;
            if (archive is null)
            {
                Warn("The cached download is no longer there. Download the latest release instead.");
                return;
            }
        }

        SetBusy(true);
        try
        {
            var stage = new Progress<string>(text =>
            {
                StageText.IsVisible = true;
                StageText.Text = text;
            });

            var download = new Progress<PluginDownloadProgress>(p =>
            {
                StageText.IsVisible = true;
                StageText.Text = p.TotalBytes is { } total
                    ? $"{p.Message} ({PathUtil.FormatSize(p.BytesReceived)} / {PathUtil.FormatSize(total)})"
                    : $"{p.Message} ({PathUtil.FormatSize(p.BytesReceived)})";

                if (p.TotalBytes is > 0)
                {
                    Progress.IsIndeterminate = false;
                    Progress.Value = p.BytesReceived * 100.0 / p.TotalBytes.Value;
                }
                else
                {
                    Progress.IsIndeterminate = true;
                }
            });

            var result = archive is null
                ? await _installer.InstallLatestAsync(download, stage, _cts.Token)
                : await _installer.InstallFromArchiveAsync(archive, stage, _cts.Token);

            SetBusy(false);
            StageText.IsVisible = true;
            StageText.Text = result.Message;

            if (!result.Success)
            {
                Warn(result.Message);
                return;
            }

            await RefreshStatusAsync(checkLatest: false);

            var message = result.Message;
            if (!string.IsNullOrWhiteSpace(result.BackupPath))
            {
                message += Environment.NewLine + $"Previous files backed up to {result.BackupPath}.";
            }
            message += Environment.NewLine + Environment.NewLine + "Start MX Bikes to load the HUD.";

            await ShowInfoAsync("MXBMRP3 installed", message);
        }
        catch (OperationCanceledException)
        {
            SetBusy(false);
            StageText.IsVisible = false;
        }
        catch (Exception ex)
        {
            SetBusy(false);
            _config.Log.Error("Plugin install failed", ex);
            Warn($"Plugin install failed: {ex.Message}");
        }
    }

    private async void OnUninstall(object? sender, RoutedEventArgs e)
    {
        if (_busy) return;
        HideWarning();

        if (PluginInstaller.IsGameRunning())
        {
            Warn("MX Bikes is running. Close it before removing the plugin.");
            return;
        }

        if (!_status.CanUninstall)
        {
            Warn($"{PluginInstaller.DisplayName} is not installed.");
            return;
        }

        var removeSettings = RemoveSettingsCheck.IsChecked == true;

        var message =
            "Remove mxbmrp3.dlo, mxbmrp3_data and any leftover mxbmrp3_uninstall.exe from the plugins folder?";

        if (removeSettings)
        {
            message += "\n\nAlso remove the plugin's own settings, HUD profiles and logs";
            if (!string.IsNullOrWhiteSpace(_status.SettingsPath))
            {
                message += $":\n{_status.SettingsPath}";
            }
            message += "\n\nThis only affects MXBMRP3 — MX Bikes mods, saves and bike/gear profiles are not touched.";
        }
        else
        {
            message += "\n\nYour MXBMRP3 settings in PiBoSo/MX Bikes/mxbmrp3 are kept.";
        }

        message += "\n\nEverything removed is backed up under data/backups first.";

        var confirmed = await ConfirmAsync("Uninstall MXBMRP3?", message, "Uninstall");
        if (!confirmed) return;

        SetBusy(true);
        try
        {
            var result = await Task.Run(() => _installer.Uninstall(removeSettings));
            SetBusy(false);
            StageText.IsVisible = true;
            StageText.Text = result.Message;

            if (!result.Success)
            {
                Warn(result.Message);
                return;
            }

            await RefreshStatusAsync(checkLatest: false);

            var done = result.Message;
            if (!string.IsNullOrWhiteSpace(result.BackupPath))
            {
                done += Environment.NewLine + $"Backup: {result.BackupPath}";
            }
            await ShowInfoAsync("MXBMRP3 removed", done);
        }
        catch (Exception ex)
        {
            SetBusy(false);
            _config.Log.Error("Plugin uninstall failed", ex);
            Warn($"Plugin uninstall failed: {ex.Message}");
        }
    }

    private async void OnCheckUpdates(object? sender, RoutedEventArgs e)
    {
        if (_busy) return;
        HideWarning();

        try
        {
            await RefreshStatusAsync(checkLatest: true);
        }
        catch (OperationCanceledException)
        {
            // Window closed.
        }
        catch (Exception ex)
        {
            _config.Log.Warn($"Update check failed: {ex.Message}");
            Warn($"Could not check for updates: {ex.Message}");
        }
    }

    private async void OnBrowseGameFolder(object? sender, RoutedEventArgs e)
    {
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Select the MX Bikes install folder (contains mxbikes.exe)",
                AllowMultiple = false
            });

            var path = folders.Select(f => f.TryGetLocalPath())
                .FirstOrDefault(p => !string.IsNullOrWhiteSpace(p));

            if (string.IsNullOrWhiteSpace(path)) return;

            if (!SteamLocator.IsGameFolder(path))
            {
                Warn("That folder does not look like the MX Bikes install folder (mxbikes.exe was not found).");
                return;
            }

            _config.Config.Game.InstallRoot = path;
            _config.Config.Game.AutoDetectInstallRoot = false;
            if (!_config.Save())
            {
                Warn($"Could not write {_config.ConfigPath}.");
                return;
            }

            _config.Log.Info($"Game install folder set to {path}");
            HideWarning();
            await RefreshStatusAsync(checkLatest: true);
        }
        catch (Exception ex)
        {
            _config.Log.Error("Folder picker failed", ex);
            Warn($"Could not open the folder picker: {ex.Message}");
        }
    }

    private async Task<string?> PickArchiveAsync()
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Select mxbmrp3.zip",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("MXBMRP3 release archive") { Patterns = new[] { "*.zip" } },
                    new FilePickerFileType("All files") { Patterns = new[] { "*" } }
                }
            });

            return files.Select(f => f.TryGetLocalPath())
                .FirstOrDefault(p => !string.IsNullOrWhiteSpace(p));
        }
        catch (Exception ex)
        {
            _config.Log.Error("File picker failed", ex);
            Warn($"Could not open the file picker: {ex.Message}");
            return null;
        }
    }

    private void OnOpenPlugins(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_status.PluginsRoot))
        {
            Warn("The plugins folder was not found. Choose the game folder first.");
            return;
        }

        OpenPath(_status.PluginsRoot);
    }

    private void OnOpenHomepage(object? sender, RoutedEventArgs e) => OpenPath(PluginInstaller.Homepage);

    private void OnClose(object? sender, RoutedEventArgs e) => Close();

    private void OpenPath(string path)
    {
        try
        {
            var process = new ProcessStartInfo
            {
                FileName = "xdg-open",
                UseShellExecute = false
            };
            process.ArgumentList.Add(path);
            Process.Start(process);
        }
        catch (Exception ex)
        {
            _config.Log.Error($"Could not open {path}", ex);
            Warn($"Could not open {path}: {ex.Message}");
        }
    }

    private async Task<bool> ConfirmAsync(string title, string message, string confirmText)
    {
        var window = MessageWindow.CreateConfirm(title, message, confirmText);
        return await window.ShowDialog<bool>(this);
    }

    private async Task ShowInfoAsync(string title, string message)
    {
        var window = MessageWindow.CreateInfo(title, message);
        await window.ShowDialog<bool>(this);
    }

    private void Warn(string message)
    {
        WarningText.Text = message;
        WarningText.IsVisible = true;
    }

    private void HideWarning() => WarningText.IsVisible = false;
}
