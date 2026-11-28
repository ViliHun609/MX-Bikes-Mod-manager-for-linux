using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using MXBikesModManager.Services;

namespace MXBikesModManager.Views;

public partial class StorageReportWindow : Window
{
    private readonly ConfigService _config;
    private readonly StorageReportService _service;
    private readonly CancellationTokenSource _cts = new();
    private StorageReport? _report;
    private bool _busy;

    /// <summary>Designer-only constructor; the app always passes the loaded config.</summary>
    public StorageReportWindow()
    {
        InitializeComponent();
        _config = null!;
        _service = null!;
    }

    public StorageReportWindow(ConfigService config, Window owner) : this(config)
    {
        Owner = owner;
    }

    public StorageReportWindow(ConfigService config) : this()
    {
        _config = config;
        _service = new StorageReportService(config);
        Opened += async (_, _) => await RefreshAsync();
        Closed += (_, _) => _cts.Cancel();
    }

    private async Task RefreshAsync()
    {
        if (_busy) return;

        _busy = true;
        BusyBar.IsVisible = true;
        RefreshButton.IsEnabled = false;
        CopyButton.IsEnabled = false;
        StatusText.Text = "Collecting sizes…";

        try
        {
            _report = await _service.BuildAsync(_cts.Token);
            DataContext = _report;
            StatusText.Text = $"Updated {_report.GeneratedAt:HH:mm:ss} · " +
                              $"{_report.ModsCount} mods · " +
                              $"{PathUtil.FormatSize(_report.Sections.Sum(section => section.Bytes))} total";
        }
        catch (OperationCanceledException)
        {
            // Window closed.
        }
        catch (Exception ex)
        {
            _config.Log.Error("Could not build the storage report", ex);
            StatusText.Text = $"Could not collect the report: {ex.Message}";
        }
        finally
        {
            _busy = false;
            BusyBar.IsVisible = false;
            RefreshButton.IsEnabled = true;
            CopyButton.IsEnabled = _report is not null;
        }
    }

    private async void OnRefresh(object? sender, RoutedEventArgs e) => await RefreshAsync();

    private async void OnCopy(object? sender, RoutedEventArgs e)
    {
        if (_report is null) return;

        try
        {
            var text = StorageReportFormatter.ToText(_report);
            if (Clipboard is not null)
            {
                await Clipboard.SetValueAsync(DataFormat.Text, text);
                StatusText.Text = "Report copied to the clipboard.";
            }
        }
        catch (Exception ex)
        {
            _config.Log.Error("Could not copy the storage report", ex);
            StatusText.Text = $"Could not copy the report: {ex.Message}";
        }
    }

    private void OnOpenDataFolder(object? sender, RoutedEventArgs e)
    {
        try
        {
            var process = new ProcessStartInfo
            {
                FileName = "xdg-open",
                UseShellExecute = false
            };
            process.ArgumentList.Add(_config.Data.Root);
            Process.Start(process);
        }
        catch (Exception ex)
        {
            _config.Log.Error($"Could not open {_config.Data.Root}", ex);
            StatusText.Text = $"Could not open the data folder: {ex.Message}";
        }
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
