using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Kokiri_Save_Manager.ViewModels;

namespace Kokiri_Save_Manager.Views;

public partial class SlotTileView : UserControl
{
    public SlotTileView()
    {
        InitializeComponent();
        Tile.Tapped += OnTileTapped;
        ViewButton.Tapped += OnViewTapped;
        CompactThumb.Tapped += OnViewTapped; // the small preview of compact cards opens the screenshot, too
        ViewMenuItem.Click += OnViewMenuClick;
    }

    /// <summary>Context menu "View screenshot": the same as the "View" tag.</summary>
    private void OnViewMenuClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is SlotItemViewModel { HasThumbnail: true } slot)
            _ = SlotImageViewer.OpenAsync(this, slot);
    }

    /// <summary>The "View" tag opens the original screenshot; the slot's selection stays as it is.</summary>
    private void OnViewTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is not SlotItemViewModel { HasThumbnail: true } slot)
            return;
        e.Handled = true;
        _ = SlotImageViewer.OpenAsync(this, slot);
    }

    /// <summary>A click anywhere else on the tile toggles the slot (the checkbox handles its own clicks).</summary>
    private void OnTileTapped(object? sender, TappedEventArgs e)
    {
        if (e.Handled)
            return;
        if (e.Source is Avalonia.Visual source && source.FindAncestorOfType<CheckBox>(includeSelf: true) is not null)
            return;
        if (DataContext is SlotItemViewModel slot)
            slot.IsChecked = !slot.IsChecked;
    }
}
