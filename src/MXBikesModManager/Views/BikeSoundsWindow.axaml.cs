using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using MXBikesModManager.Services;

namespace MXBikesModManager.Views;

public partial class BikeSoundsWindow : Window
{
    private readonly ConfigService _config;
    private readonly BikeSoundService _sounds;

    /// <summary>Designer-only constructor; the app always passes the loaded config.</summary>
    public BikeSoundsWindow()
    {
        InitializeComponent();
        _config = null!;
        _sounds = null!;
    }

    public BikeSoundsWindow(ConfigService config, Window owner) : this(config)
    {
        Owner = owner;
    }

    public BikeSoundsWindow(ConfigService config) : this()
    {
        _config = config;
        _sounds = new BikeSoundService(config);
        Opened += (_, _) => Refresh();
    }

    private void Refresh()
    {
        var records = _sounds.ListInstalled();
        SoundList.ItemsSource = records;
        SoundList.IsVisible = records.Count > 0;
        EmptyText.IsVisible = records.Count == 0;

        SummaryText.Text = records.Count == 0
            ? string.Empty
            : records.Count == 1
                ? "1 bike with a tracked sound pack"
                : $"{records.Count} bikes with a tracked sound pack";
    }

    private async void OnRemove(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: SoundInstallRecord record }) return;

        if (PluginInstaller.IsGameRunning())
        {
            await ShowInfoAsync(
                "Close MX Bikes first",
                "MX Bikes is running. Close it before removing a sound pack, then try again.");
            return;
        }

        var confirmed = await ConfirmAsync(
            $"Remove sound pack from {record.Bike}?",
            $"“{record.Pack}” will be removed from:\n{record.Bike}\n\n" +
            "Files the pack added are deleted, files it replaced are restored from their backup. " +
            "Paints, models and physics are left alone.",
            "Remove sound pack");
        if (!confirmed) return;

        SoundRemovalResult result;
        try
        {
            result = await Task.Run(() => _sounds.Remove(record.Bike));
        }
        catch (Exception ex)
        {
            _config.Log.Error("Sound removal failed", ex);
            await ShowInfoAsync("Sound removal failed", ex.Message);
            return;
        }

        Refresh();

        var message = result.Message;
        if (result.Warnings.Count > 0)
        {
            message += Environment.NewLine + Environment.NewLine +
                       string.Join(Environment.NewLine, result.Warnings.Take(12));
        }

        await ShowInfoAsync(
            result.Success ? "Sound pack removed" : "Sound removal incomplete",
            message);
    }

    private void OnRefresh(object? sender, RoutedEventArgs e) => Refresh();

    private void OnClose(object? sender, RoutedEventArgs e) => Close();

    private void OnOpenFolder(object? sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_sounds.SoundsRoot);
        }
        catch (Exception ex)
        {
            _config.Log.Warn($"Could not create {_sounds.SoundsRoot}: {ex.Message}");
        }

        try
        {
            var process = new ProcessStartInfo
            {
                FileName = "xdg-open",
                UseShellExecute = false
            };
            process.ArgumentList.Add(_sounds.SoundsRoot);
            Process.Start(process);
        }
        catch (Exception ex)
        {
            _config.Log.Error($"Could not open {_sounds.SoundsRoot}", ex);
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
}
