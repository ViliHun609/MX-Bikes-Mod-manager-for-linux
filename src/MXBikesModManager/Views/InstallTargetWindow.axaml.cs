using Avalonia.Controls;
using Avalonia.Interactivity;
using MXBikesModManager.Models;
using MXBikesModManager.Services;
using MXBikesModManager.ViewModels;

namespace MXBikesModManager.Views;

public partial class InstallTargetWindow : Window
{
    private const string PaintTypeKey = "bike-paint";
    private const string SoundTypeKey = "bike-sound";

    private readonly List<ModTypeConfig> _types = new();
    private readonly IReadOnlyList<string> _bikeFolders = Array.Empty<string>();
    private readonly InstallPlan? _plan;
    private ModTypeConfig? _bikeType;

    public InstallTargetWindow()
    {
        InitializeComponent();
    }

    public InstallTargetWindow(
        InstallPlan plan,
        IEnumerable<ModTypeConfig> types,
        IReadOnlyList<string>? bikeFolders = null,
        bool trashSourceDefault = true) : this()
    {
        _plan = plan;
        _types.AddRange(types);
        _bikeType = _types.FirstOrDefault(t => string.Equals(t.Key, "bikes", StringComparison.OrdinalIgnoreCase));
        _bikeFolders = bikeFolders ?? Array.Empty<string>();

        TrashSourceCheck.IsChecked = trashSourceDefault;

        FileText.Text = Path.GetFileName(plan.SourcePath);
        KindText.Text = plan.IsBikeSound
            ? $"Detected: {plan.DetectedKind} · choose the bike it belongs to"
            : plan.IsBikePaint
                ? $"Detected: {plan.DetectedKind} · choose the bike it belongs to"
                : $"Detected: {plan.DetectedKind} · {DescribeCount(plan)}";

        BikeBox.ItemsSource = _bikeFolders;

        var options = BuildOptions();
        TypeList.ItemsSource = options;

        if (plan.IsBikeSound)
        {
            TypeList.SelectedItem = options.FirstOrDefault(o => o.Key == SoundTypeKey);
        }
        else if (plan.IsBikePaint)
        {
            TypeList.SelectedItem = options.FirstOrDefault(o => o.Key == PaintTypeKey);
        }
        else
        {
            var preferred = options.FirstOrDefault(o =>
                    o.Key == plan.Type?.Key ||
                    o.Key == plan.DetectedTypeKey)
                ?? options.FirstOrDefault();
            TypeList.SelectedItem = preferred;
        }

        ApplySelection(TypeList.SelectedItem as ModTypeConfig);

        BikeBox.PropertyChanged += (_, e) =>
        {
            if (e.Property == AutoCompleteBox.TextProperty &&
                TypeList.SelectedItem is ModTypeConfig selected)
            {
                UpdateTarget(selected);
            }
        };

        SubfolderBox.PropertyChanged += (_, e) =>
        {
            if (e.Property == AutoCompleteBox.TextProperty &&
                TypeList.SelectedItem is ModTypeConfig selected)
            {
                UpdateTarget(selected);
            }
        };

        if (plan.Warnings.Count > 0)
        {
            WarningText.Text = string.Join(Environment.NewLine, plan.Warnings);
            WarningText.IsVisible = true;
        }
        else if ((plan.IsBikePaint || plan.IsBikeSound) && _bikeFolders.Count == 0)
        {
            ShowWarning("No bike folders were found in mods/bikes. Install the bike first, then add paints or sounds.");
        }
    }

    private static string DescribeCount(InstallPlan plan)
    {
        var count = plan.Files.Count > 0
            ? plan.Files.Count
            : plan.IsDirectCopy ? 1 : plan.Entries.Count;
        return count == 1 ? "1 file" : $"{count} files";
    }

    private List<ModTypeConfig> BuildOptions()
    {
        var options = new List<ModTypeConfig>();

        // Put the destinations the app can reason about first, paint/sound right after bikes.
        var order = new[] { "bikes", PaintTypeKey, SoundTypeKey, "rider", "tyres", "tracks", "misc" };
        foreach (var key in order)
        {
            if (key == PaintTypeKey)
            {
                if (_bikeType is not null)
                {
                    options.Add(new ModTypeConfig
                    {
                        Key = PaintTypeKey,
                        Folder = "bikes/<bike>/paints",
                        Title = "Bike paint",
                        Icon = "paint"
                    });
                }
                continue;
            }

            if (key == SoundTypeKey)
            {
                if (_bikeType is not null)
                {
                    options.Add(new ModTypeConfig
                    {
                        Key = SoundTypeKey,
                        Folder = "bikes/<bike>",
                        Title = "Bike sound",
                        Icon = "sound"
                    });
                }
                continue;
            }

            var match = _types.FirstOrDefault(t => string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase));
            if (match is not null) options.Add(match);
        }

        options.AddRange(_types.Where(t => order.All(k =>
            !string.Equals(k, t.Key, StringComparison.OrdinalIgnoreCase))));

        return options;
    }

    private void ApplySelection(ModTypeConfig? type)
    {
        if (type is null) return;

        var isPaint = IsPaint(type);
        var isSound = IsSound(type);
        var usesBike = isPaint || isSound;

        BikePanel.IsVisible = usesBike;
        BikeLabel.Text = isSound
            ? "Which bike is this sound for?"
            : "Which bike is this paint for?";

        if (usesBike && string.IsNullOrWhiteSpace(BikeBox.Text) && _plan is not null)
        {
            var suggested = _plan.PaintBikeFolder
                            ?? _plan.SoundBikeFolder
                            ?? InstallService.SuggestPaintBike(_plan.SourcePath, _bikeFolders);
            if (!string.IsNullOrWhiteSpace(suggested)) BikeBox.Text = suggested;
        }

        var subfolders = usesBike ? new List<string>() : GetSubfolders(type);

        if (!usesBike &&
            _plan is { HasGameLayout: true, LayoutSubfolder: { } layoutSubfolder } &&
            string.Equals(type.Key, _plan.LayoutTypeKey, StringComparison.OrdinalIgnoreCase) &&
            !subfolders.Contains(layoutSubfolder, StringComparer.OrdinalIgnoreCase))
        {
            subfolders.Add(layoutSubfolder);
        }

        SubfolderPanel.IsVisible = subfolders.Count > 0;

        if (!usesBike && subfolders.Count > 0)
        {
            SubfolderBox.ItemsSource = subfolders;

            var sameLayoutType = _plan is { HasGameLayout: true } &&
                                 string.Equals(type.Key, _plan.LayoutTypeKey, StringComparison.OrdinalIgnoreCase);

            if (sameLayoutType)
            {
                // Preserve the packaging exactly unless the user types another subfolder.
                SubfolderBox.Text = _plan!.LayoutSubfolder ?? string.Empty;
            }
            else
            {
                var suggested = _plan is null ? null : InstallService.SuggestSubfolder(_plan.SourcePath, type);
                SubfolderBox.Text = suggested ?? type.InstallSubfolder;
            }
        }
        else if (!usesBike)
        {
            SubfolderBox.Text = string.Empty;
        }

        UpdateTarget(type);
        HideWarning();
    }

    private static List<string> GetSubfolders(ModTypeConfig type)
    {
        var subfolders = new List<string>();

        if (!string.IsNullOrWhiteSpace(type.InstallSubfolder))
        {
            subfolders.Add(type.InstallSubfolder);
        }

        foreach (var subfolder in type.ScanSubfolders)
        {
            if (!string.IsNullOrWhiteSpace(subfolder) &&
                !subfolders.Contains(subfolder, StringComparer.OrdinalIgnoreCase))
            {
                subfolders.Add(subfolder);
            }
        }

        return subfolders
            .OrderBy(subfolder => subfolder, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private void UpdateTarget(ModTypeConfig type)
    {
        if (IsPaint(type) || IsSound(type))
        {
            var bike = BikeBox.Text?.Trim();
            var suffix = IsSound(type) ? string.Empty : "/paints";
            TargetText.Text = string.IsNullOrWhiteSpace(bike)
                ? $"Target: bikes/<bike>{suffix}/"
                : $"Target: bikes/{bike}{suffix}/";
            return;
        }

        var subfolder = SubfolderBox.Text?.Trim();
        var root = string.IsNullOrWhiteSpace(subfolder)
            ? type.Folder
            : $"{type.Folder}/{subfolder}";

        if (_plan is null)
        {
            TargetText.Text = $"Target: {root}/";
        }
        else if (_plan.IsDirectCopy)
        {
            // Direct copies and whole-folder copies share the "source name under the type root" shape.
            var name = Path.GetFileName(_plan.SourcePath.TrimEnd(Path.DirectorySeparatorChar));
            TargetText.Text = $"Target: {root}/{name}";
        }
        else if (_plan.IsLayoutFolder)
        {
            TargetText.Text = $"Target: {root}/  (folder contents)";
        }
        else
        {
            TargetText.Text = $"Target: {root}/  (archive contents)";
        }
    }

    private static bool IsPaint(ModTypeConfig type) =>
        string.Equals(type.Key, PaintTypeKey, StringComparison.OrdinalIgnoreCase);

    private static bool IsSound(ModTypeConfig type) =>
        string.Equals(type.Key, SoundTypeKey, StringComparison.OrdinalIgnoreCase);

    private void OnTypeChanged(object? sender, SelectionChangedEventArgs e)
    {
        ApplySelection(TypeList.SelectedItem as ModTypeConfig);
    }

    private void OnInstall(object? sender, RoutedEventArgs e)
    {
        if (TypeList.SelectedItem is not ModTypeConfig type) return;

        if (IsPaint(type) || IsSound(type))
        {
            if (_bikeType is null)
            {
                ShowWarning("The bikes mod type is not configured.");
                return;
            }

            var typed = BikeBox.Text?.Trim() ?? string.Empty;
            if (typed.Length == 0)
            {
                ShowWarning(IsSound(type)
                    ? "Choose the bike this sound belongs to."
                    : "Choose the bike this paint belongs to.");
                return;
            }

            var bike = _bikeFolders.FirstOrDefault(b =>
                           string.Equals(b, typed, StringComparison.OrdinalIgnoreCase))
                       ?? _bikeFolders.FirstOrDefault(b =>
                           b.Contains(typed, StringComparison.OrdinalIgnoreCase));

            if (bike is null)
            {
                ShowWarning($"“{typed}” is not a bike folder. Pick one from the list.");
                return;
            }

            var sound = IsSound(type);
            Close(new InstallChoice(
                _bikeType,
                null,
                sound ? null : bike,
                TrashSourceCheck.IsChecked == true,
                sound ? bike : null));
            return;
        }

        var subfolder = string.IsNullOrWhiteSpace(SubfolderBox.Text) ? null : SubfolderBox.Text.Trim();
        if (subfolder is not null &&
            (subfolder.Contains('/') || subfolder.Contains('\\') ||
             subfolder is "." or ".."))
        {
            ShowWarning("The subfolder must be a single folder name (for example “boots”).");
            return;
        }

        Close(new InstallChoice(type, subfolder, null, TrashSourceCheck.IsChecked == true));
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);

    private void ShowWarning(string message)
    {
        WarningText.Text = message;
        WarningText.IsVisible = true;
    }

    private void HideWarning()
    {
        WarningText.Text = string.Empty;
        WarningText.IsVisible = false;
    }
}
