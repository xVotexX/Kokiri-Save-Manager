using Avalonia.Media.Imaging;
using Kokiri_Save_Manager.Core.IO;
using Kokiri_Save_Manager.Core.Logging;

namespace Kokiri_Save_Manager.ViewModels;

/// <summary>Loads the icon of an emulator / recompile executable as an image (null if there is none).</summary>
public static class ExeIconLoader
{
    public static Bitmap? Load(string? exePath)
    {
        var ico = ExeIcon.TryExtract(PlatformPaths.ExpandUserPath(exePath));
        if (ico is null)
            return null;
        try
        {
            using var stream = new MemoryStream(ico);
            return new Bitmap(stream);
        }
        catch (Exception e)
        {
            Log.Debug("Instances", $"The icon of {exePath} could not be read, the default symbol is used", e);
            return null; // An unreadable icon falls back to the default symbol.
        }
    }
}
