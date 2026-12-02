using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Kokiri_Save_Manager.ViewModels;

namespace Kokiri_Save_Manager.Views;

public partial class SlotCompareRowView : UserControl
{
    public SlotCompareRowView()
    {
        InitializeComponent();
    }

    /// <summary>
    /// A click anywhere on a source slot card toggles it, like the tiles in the main window.
    /// The checkbox handles its own clicks; a click on the screenshot opens the image instead.
    /// </summary>
    private void OnSourceTapped(object? sender, TappedEventArgs e)
    {
        if (e.Handled)
            return;
        if (e.Source is Visual source && source.FindAncestorOfType<CheckBox>(includeSelf: true) is not null)
            return;
        if (DataContext is TransferSlotRowViewModel row)
            row.ToggleSource();
    }
}
