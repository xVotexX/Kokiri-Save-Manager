using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Kokiri_Save_Manager.Core.IO;
using Kokiri_Save_Manager.Core.Logging;
using Kokiri_Save_Manager.ViewModels;

namespace Kokiri_Save_Manager.Views;

public partial class LogView : UserControl
{
    private LogViewModel? _viewModel;

    public LogView()
    {
        InitializeComponent();
        CopyButton.Click += OnCopyClick;
        // Selected text is copied without the invisible line-break guards inside paths.
        AddHandler(SelectableTextBlock.CopyingToClipboardEvent, OnCopyingSelection);
    }

    private async void OnCopyingSelection(object? sender, RoutedEventArgs e)
    {
        if (e.Source is not SelectableTextBlock block || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
            return;
        e.Handled = true;
        await CopyAsync(clipboard, PathText.StripJoiners(block.SelectedText));
    }

    /// <summary>Some desktops (e.g. Linux without a clipboard service) refuse – that must never end the app.</summary>
    private static async Task CopyAsync(IClipboard clipboard, string text)
    {
        try
        {
            await clipboard.SetTextAsync(text);
        }
        catch (Exception ex)
        {
            Log.Warning("Log", "The text could not be copied to the clipboard", ex);
        }
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null)
            _viewModel.Entries.CollectionChanged -= OnEntriesChanged;
        _viewModel = DataContext as LogViewModel;
        if (_viewModel is not null)
            _viewModel.Entries.CollectionChanged += OnEntriesChanged;
    }

    /// <summary>Opening the log shows the newest lines.</summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Dispatcher.UIThread.Post(Scroller.ScrollToEnd, DispatcherPriority.Background);
    }

    /// <summary>Follows new lines live – unless the user scrolled up to read older ones.</summary>
    private void OnEntriesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add)
            return;
        var atEnd = Scroller.Offset.Y >= Scroller.Extent.Height - Scroller.Viewport.Height - 24;
        if (atEnd)
            Dispatcher.UIThread.Post(Scroller.ScrollToEnd, DispatcherPriority.Background);
    }

    private async void OnCopyClick(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is not null && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            await CopyAsync(clipboard, _viewModel.AllText());
    }
}
