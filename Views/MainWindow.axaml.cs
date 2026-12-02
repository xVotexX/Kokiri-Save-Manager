using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Kokiri_Save_Manager.ViewModels;

namespace Kokiri_Save_Manager.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        // The log popup tells the view model when it is open, so new problems are not flagged as "unseen".
        if (LogButton.Flyout is PopupFlyoutBase flyout)
        {
            // The popup keeps the same distance above the button as the button has to the status bar's edges.
            flyout.Opening += (_, _) => flyout.VerticalOffset = -ButtonGap();
            flyout.Opened += (_, _) => SetLogOpen(true);
            flyout.Closed += (_, _) => SetLogOpen(false);
        }
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        LogConsole.DataContext = (DataContext as MainViewModel)?.LogPanel;
    }

    private double ButtonGap() =>
        LogButton.TranslatePoint(new Point(0, 0), StatusBar) is { } p ? Math.Max(0, p.Y - StatusBar.BorderThickness.Top) : 8;

    private void SetLogOpen(bool open)
    {
        if (DataContext is MainViewModel { LogPanel: { } log })
            log.IsOpen = open;
    }
}
