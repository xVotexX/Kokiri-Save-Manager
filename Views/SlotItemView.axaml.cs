using Avalonia.Controls;
using Avalonia.Input;
using Kokiri_Save_Manager.ViewModels;

namespace Kokiri_Save_Manager.Views;

public partial class SlotItemView : UserControl
{
    public SlotItemView()
    {
        InitializeComponent();
        Shot.Tapped += OnShotTapped;
    }

    /// <summary>A click on the screenshot opens the original image (and does not toggle the slot).</summary>
    private void OnShotTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is not SlotItemViewModel { HasThumbnail: true } slot)
            return;
        e.Handled = true;
        _ = SlotImageViewer.OpenAsync(this, slot);
    }
}
