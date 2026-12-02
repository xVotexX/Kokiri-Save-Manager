using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Kokiri_Save_Manager.Core.IO;
using Kokiri_Save_Manager.Core.Logging;
using Kokiri_Save_Manager.ViewModels;

namespace Kokiri_Save_Manager.Views;

/// <summary>Opens the original screenshot of a slot with the system's default image viewer.</summary>
public static class SlotImageViewer
{
    /// <summary>Set by tests to observe what would be opened instead of launching a viewer.</summary>
    public static Action<string>? OpenOverride { get; set; }

    public static async Task OpenAsync(Visual origin, SlotItemViewModel slot)
    {
        if (slot.ScreenshotJpeg is not { } jpeg)
            return;
        try
        {
            var path = await Task.Run(() => ScreenshotFiles.Write(jpeg, slot.Id, slot.SavedAt));
            Log.Debug("Screenshots", $"Opening the screenshot of {slot.Id} ({jpeg.Length} bytes): {path}");
            if (OpenOverride is { } open)
            {
                open(path);
                return;
            }
            if (TopLevel.GetTopLevel(origin) is { } topLevel)
                await topLevel.Launcher.LaunchFileInfoAsync(new FileInfo(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The temp folder is not writable – the image simply doesn't open.
            Log.Warning("Screenshots", $"Could not open the screenshot of {slot.Id}", e);
        }
    }
}
