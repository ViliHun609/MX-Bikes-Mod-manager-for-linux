using Avalonia.Controls;
using MXBikesModManager.ViewModels;

namespace MXBikesModManager.Views;

public partial class ModTypeView : UserControl
{
    /// <summary>Below this width the bulk actions move into the Actions menu.</summary>
    private const double CompactWidth = 1000;

    /// <summary>The Bikes tab also carries the Bike sounds… button.</summary>
    private const double CompactWidthBikes = 1080;

    public ModTypeView()
    {
        InitializeComponent();
        SizeChanged += OnSizeChanged;
        DataContextChanged += (_, _) =>
        {
            if (DataContext is ModTypeViewModel vm && Bounds.Width > 0)
            {
                vm.IsCompact = Bounds.Width < Threshold(vm);
            }
        };
    }

    private void OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (DataContext is ModTypeViewModel vm)
        {
            vm.IsCompact = e.NewSize.Width < Threshold(vm);
        }
    }

    private static double Threshold(ModTypeViewModel vm) =>
        vm.IsBikes ? CompactWidthBikes : CompactWidth;
}
