using MXBikesModManager.Models;
using MXBikesModManager.Services;

namespace MXBikesModManager.ViewModels;

/// <summary>Install destination chosen in the dialog. <see cref="PaintBike"/> / <see cref="SoundBike"/> target a bike folder.</summary>
public sealed record InstallChoice(
    ModTypeConfig Type,
    string? Subfolder,
    string? PaintBike = null,
    bool TrashSource = false,
    string? SoundBike = null);

/// <summary>Everything the view model needs from the window: pickers and dialogs.</summary>
public interface IUiInteraction
{
    Task<IReadOnlyList<string>> PickModArchivesAsync();
    Task<InstallChoice?> PickInstallTypeAsync(InstallPlan plan, IReadOnlyList<string> bikeFolders);
    Task<bool> ConfirmAsync(string title, string message, string confirmText = "Continue");
    Task ShowMessageAsync(string title, string message);
    Task<bool> ShowSettingsAsync(ConfigService config);
    Task ShowPluginManagerAsync(ConfigService config);
    Task ShowBikeSoundsAsync(ConfigService config);
    Task ShowStorageReportAsync(ConfigService config);
}
