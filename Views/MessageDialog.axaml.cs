using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Kokiri_Save_Manager.Core.IO;

namespace Kokiri_Save_Manager.Views;

/// <summary>Simple confirmation/info dialog. Result: true = confirmed.</summary>
public partial class MessageDialog : Window
{
    private bool _closed;

    public MessageDialog() : this("", "", "OK", null) { }

    /// <param name="destructive">Red confirm button and warning symbol; Enter does not confirm.</param>
    /// <param name="confirmDelaySeconds">Keeps the confirm button disabled for this many seconds (with a countdown).</param>
    public MessageDialog(string title, string message, string confirmText, string? cancelText,
        bool destructive = false, int confirmDelaySeconds = 0)
    {
        InitializeComponent();
        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;
        MessageText.CopyingToClipboard += OnCopyingToClipboard;

        ConfirmButton.Content = confirmText;
        ConfirmButton.Click += (_, _) => Close(true);

        CancelButton.IsVisible = cancelText is not null;
        CancelButton.Content = cancelText;
        CancelButton.Click += (_, _) => Close(false);

        if (destructive)
        {
            ConfirmButton.Classes.Remove("primary");
            ConfirmButton.Classes.Add("destructive");
            ConfirmButton.IsDefault = false; // a dangerous action must never be confirmed by a stray Enter
            Avatar.Classes.Add("danger");
            if (this.TryFindResource("IconWarning", ActualThemeVariant, out var icon) && icon is Geometry geometry)
                AvatarIcon.Data = geometry;
        }

        if (confirmDelaySeconds > 0)
        {
            ConfirmButton.IsEnabled = false;
            ConfirmButton.Content = $"{confirmText} ({confirmDelaySeconds})";
            // The countdown starts when the dialog is actually visible.
            Opened += async (_, _) => await RunCountdownAsync(confirmText, confirmDelaySeconds);
            Closed += (_, _) => _closed = true;
        }
    }

    /// <summary>Paths in messages contain invisible line-break guards (<see cref="PathText.NoBreak"/>); copy them without.</summary>
    private async void OnCopyingToClipboard(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (Clipboard is not { } clipboard)
            return;
        try
        {
            await clipboard.SetTextAsync(PathText.StripJoiners(MessageText.SelectedText));
        }
        catch (Exception ex)
        {
            Core.Logging.Log.Warning("Dialog", "The text could not be copied to the clipboard", ex);
        }
    }

    /// <summary>Counts down on the confirm button (measured with a stopwatch, so it never runs slow) and then enables it.</summary>
    private async Task RunCountdownAsync(string confirmText, int seconds)
    {
        var watch = Stopwatch.StartNew();
        while (!_closed)
        {
            var remaining = seconds - (int)watch.Elapsed.TotalSeconds;
            if (remaining <= 0)
            {
                ConfirmButton.Content = confirmText;
                ConfirmButton.IsEnabled = true;
                return;
            }
            ConfirmButton.Content = $"{confirmText} ({remaining})";
            await Task.Delay(200);
        }
    }
}
