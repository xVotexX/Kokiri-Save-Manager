using Avalonia;
using Avalonia.Styling;

namespace Kokiri_Save_Manager.Services;

/// <summary>Switches between the light ("Waldlichtung") and dark ("Waldnacht") theme variants.</summary>
public interface IThemeService
{
    /// <param name="mode"><see cref="ThemeModes.System"/>, <see cref="ThemeModes.Light"/> or <see cref="ThemeModes.Dark"/>.</param>
    void Apply(string mode);
}

public static class ThemeModes
{
    public const string System = "System";
    public const string Light = "Light";
    public const string Dark = "Dark";

    public static string Normalize(string? mode) => mode is Light or Dark ? mode : System;
}

public sealed class ThemeService : IThemeService
{
    public void Apply(string mode)
    {
        if (Application.Current is not { } app)
            return;
        app.RequestedThemeVariant = ThemeModes.Normalize(mode) switch
        {
            ThemeModes.Light => ThemeVariant.Light,
            ThemeModes.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default, // follow the operating system
        };
    }
}
