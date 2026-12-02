using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Kokiri_Save_Manager.Core.Models;

namespace Kokiri_Save_Manager.ViewModels;

public enum DateFormatMode
{
    Relative,
    System,
    Iso,
}

/// <summary>
/// App-wide display settings that many views follow live (slot cards, dates). There is one instance,
/// <see cref="Current"/>; the settings window updates it when the user saves.
/// </summary>
public sealed partial class DisplaySettings : ObservableObject
{
    public static DisplaySettings Current { get; } = new();

    [ObservableProperty] public partial DateFormatMode DateFormat { get; set; } = DateFormatMode.Relative;

    /// <summary>Slot cards without the large screenshot.</summary>
    [ObservableProperty] public partial bool CompactTiles { get; set; }

    /// <summary>In the compact view: a small screenshot in each card.</summary>
    [ObservableProperty] public partial bool ShowPreviews { get; set; } = true;

    /// <summary>The forest scenery in the main window's header; without it the header is lower and plain.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeaderHeight))]
    public partial bool ShowHeaderScenery { get; set; } = true;

    public double HeaderHeight => ShowHeaderScenery ? 160 : 96;

    public void Load(AppConfig config)
    {
        DateFormat = ParseDateFormat(config.DateFormat);
        CompactTiles = config.CompactTiles;
        ShowPreviews = config.ShowPreviews;
        ShowHeaderScenery = config.ShowHeaderScenery;
    }

    public static DateFormatMode ParseDateFormat(string? value) =>
        Enum.TryParse<DateFormatMode>(value, ignoreCase: true, out var mode) ? mode : DateFormatMode.Relative;
}

/// <summary>Formats dates for display according to <see cref="DisplaySettings.DateFormat"/>.</summary>
public static class DateDisplay
{
    /// <summary>Local time as chosen in the settings: "2 hours ago", "30.11.2026 14:05" or "2026-11-30 14:05".</summary>
    public static string Format(DateTime local) => Format(local, DisplaySettings.Current.DateFormat, DateTime.Now);

    public static string Format(DateTime local, DateFormatMode mode, DateTime now) => mode switch
    {
        DateFormatMode.Iso => local.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
        DateFormatMode.System => local.ToString("g", CultureInfo.CurrentCulture),
        _ => Relative(local, now),
    };

    /// <summary>Always the full regional date and time – for tooltips next to relative times.</summary>
    public static string Exact(DateTime local) => local.ToString("G", CultureInfo.CurrentCulture);

    private static string Relative(DateTime local, DateTime now)
    {
        var age = now - local;
        if (age < TimeSpan.FromMinutes(-1))
            return local.ToString("g", CultureInfo.CurrentCulture); // in the future (clock differs) – no "in 3 hours"
        if (age < TimeSpan.FromMinutes(1))
            return "just now";
        if (age < TimeSpan.FromHours(1))
            return Plural((int)age.TotalMinutes, "minute") + " ago";
        if (local.Date == now.Date)
            return Plural((int)age.TotalHours, "hour") + " ago";
        if (local.Date == now.Date.AddDays(-1))
            return "yesterday, " + local.ToString("t", CultureInfo.CurrentCulture);
        if (age < TimeSpan.FromDays(7))
            return Plural((now.Date - local.Date).Days, "day") + " ago";
        return local.ToString("g", CultureInfo.CurrentCulture);
    }

    private static string Plural(int count, string unit) => count == 1 ? $"1 {unit}" : $"{count} {unit}s";
}
