using System.Globalization;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kokiri_Save_Manager.Core.Saves;

namespace Kokiri_Save_Manager.ViewModels;

/// <summary>What the context menu of a slot tile (main window) can do; implemented by the slot's instance card.</summary>
public interface ISlotActions
{
    Task BackupSlotAsync(SlotItemViewModel slot);

    /// <summary>False while a backup runs and shortly after (spam protection).</summary>
    bool CanBackup { get; }

    /// <summary>" (2s)" while the cooldown of a backup started from this slot's menu runs, otherwise empty.</summary>
    string BackupCountdown(SlotItemViewModel slot);

    /// <summary>Deletes the slot from the live save folder – after two warnings and a backup of the slot.</summary>
    Task ClearSlotAsync(SlotItemViewModel slot);

    /// <summary>False while another action runs.</summary>
    bool CanClear { get; }

    /// <summary>Opens the slot's folder (slot_XX) in the file manager.</summary>
    Task OpenFolderAsync(SlotItemViewModel slot);
}

/// <summary>One save slot as shown in the instance list (tile) and in the transfer window (compact card).</summary>
public partial class SlotItemViewModel : ViewModelBase
{
    private const int ThumbnailWidth = 320;

    public SlotItemViewModel(SlotSnapshot snapshot, ISlotActions? actions = null)
    {
        Snapshot = snapshot;
        _actions = actions;
        Thumbnail = Decode(snapshot.Info?.ThumbnailJpeg);
    }

    // ---- Context menu (main window only; transfer and restore pass no actions) ----
    private readonly ISlotActions? _actions;

    /// <summary>"Back up slot_00", with the countdown " (2s)" after it was used – like the other backup buttons.</summary>
    public string BackupMenuText => $"Back up {Id}" + (_actions?.BackupCountdown(this) ?? "");

    public void RefreshBackupMenu()
    {
        OnPropertyChanged(nameof(BackupMenuText));
        BackupCommand.NotifyCanExecuteChanged();
        ClearCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanBackup))]
    private Task Backup() => _actions?.BackupSlotAsync(this) ?? Task.CompletedTask;

    private bool CanBackup() => _actions?.CanBackup == true;

    /// <summary>The slot's folder in the save folder (slot_XX), taken from its files.</summary>
    public string FolderPath => Snapshot.Slot.Files.Count > 0
        ? Path.GetDirectoryName(Snapshot.Slot.Files[0].FullPath)!
        : Id;

    [RelayCommand]
    private Task OpenFolder() => _actions?.OpenFolderAsync(this) ?? Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanClear))]
    private Task Clear() => _actions?.ClearSlotAsync(this) ?? Task.CompletedTask;

    private bool CanClear() => _actions?.CanClear == true;

    public SlotSnapshot Snapshot { get; }
    private SlotInfo? Info => Snapshot.Info;

    public string Id => Snapshot.Slot.Id;
    public int Index => Snapshot.Slot.Index;
    public bool IsComplete => Snapshot.Slot.IsComplete;
    public DateTime? SavedAt => Info?.SavedAt;

    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    public Bitmap? Thumbnail { get; }
    public bool HasThumbnail => Thumbnail is not null;

    /// <summary>The original screenshot (full size), opened when the preview is clicked.</summary>
    public byte[]? ScreenshotJpeg => HasThumbnail ? Info?.ThumbnailJpeg : null;

    /// <summary>Only autosaves are labelled; a manual save shows no label.</summary>
    public bool IsAutoSave => Info?.IsAutoSave == true;

    /// <summary>The game continues with the most recently saved slot.</summary>
    public bool IsNewest => Snapshot.IsNewest;

    public bool HasInfo => Info is not null;
    public string? EraText => Info?.Era;
    public bool HasEra => EraText is not null;
    public bool IsAdult => EraText == "Adult";
    public bool IsChild => EraText == "Child";
    public string EraTooltip => IsAdult ? "Adult Link" : "Child Link";

    // ---- Hearts (drawn by HeartsMeter) ----
    public double HeartsValue => Info?.Hearts ?? 0;
    public double MaxHeartsValue => Info?.MaxHearts ?? 0;
    public bool HasHearts => Info?.MaxHearts > 0;
    public string HeartsText => Info is null ? ""
        : $"{Format(Info.Hearts)} / {Format(Info.MaxHearts)} hearts"
          + (Info.HeartPieces is > 0 and var pieces ? $"\n{pieces} / 4 pieces of heart towards the next container" : "");

    // ---- Gold Skulltulas ----
    public bool HasSkulltulas => Info?.GoldSkulltulas is not null;
    public string SkulltulasText => Info?.GoldSkulltulas?.ToString(CultureInfo.CurrentCulture) ?? "";
    public string SkulltulasTooltip => $"{Info?.GoldSkulltulas} / 100 Gold Skulltula tokens";

    // ---- Rupees ----
    public bool HasRupees => Info?.Rupees is not null;
    public string RupeesText => Info?.Rupees?.ToString(CultureInfo.CurrentCulture) ?? "";
    public string RupeesTooltip => Info?.Rupees is not { } rupees ? ""
        : Info.RupeeLimit is { } limit ? $"{rupees} rupees (the wallet holds {limit})" : $"{rupees} rupees";

    // ---- Quest status: spiritual stones + medallions (drawn by QuestStatus) ----
    private static readonly string[] StoneNames = ["Kokiri's Emerald", "Goron's Ruby", "Zora's Sapphire"];
    private static readonly string[] MedallionNames = ["Forest", "Fire", "Water", "Shadow", "Spirit", "Light"];

    public IReadOnlyList<bool>? Stones => Info?.SpiritualStonesCollected;
    public IReadOnlyList<bool>? Medallions => Info?.MedallionsCollected;
    public bool HasStones => Stones is not null;
    public bool HasMedallions => Medallions?.Any(m => m) == true;
    public bool HasQuestStatus => HasStones || HasMedallions;

    // Tile layout: without medallions the stones sit beside hearts + rupees and the location spans the full width;
    // the medallion hexagon is taller and stands beside all rows.
    public int QuestRow => HasMedallions ? 0 : 2;
    public int QuestRowSpan => HasMedallions ? 4 : 2;
    public int LocationColumnSpan => HasMedallions ? 1 : 2;

    /// <summary>E.g. "Spiritual Stones 2 / 3: Kokiri's Emerald, Goron's Ruby" + a line for the medallions.</summary>
    public string QuestText
    {
        get
        {
            var lines = new List<string>();
            if (Stones is { } stones)
                lines.Add(Describe("Spiritual Stones", stones, StoneNames));
            if (Medallions is { } medallions)
                lines.Add(Describe("Medallions", medallions, MedallionNames));
            return string.Join("\n", lines);
        }
    }

    private static string Describe(string title, IReadOnlyList<bool> owned, string[] names)
    {
        var have = names.Where((_, i) => i < owned.Count && owned[i]).ToList();
        return $"{title} {have.Count} / {names.Length}" + (have.Count > 0 ? ": " + string.Join(", ", have) : "");
    }
    public string LocationText => Info is null ? "" : Info.LocationName ?? "Unknown location";

    /// <summary>"11.11.2026 23:12:59" (culture format), or a hint when unknown.</summary>
    public string SavedTimeText => Info?.SavedAt is { } t ? DateDisplay.Format(t) : "Save time unknown";
    public string SavedTimeTooltip => Info?.SavedAt is { } t ? $"Saved {DateDisplay.Exact(t)}" : "The save time could not be read";

    /// <summary>App-wide display settings (compact cards, previews) for the views.</summary>
    public DisplaySettings Display => DisplaySettings.Current;

    /// <summary>Relative times ("5 minutes ago") get old – the main window calls this regularly.</summary>
    public void RefreshTimes() => OnPropertyChanged(nameof(SavedTimeText));

    public string BuildText => Info is null ? "" : $"Build {Info.BuildId}";
    public string UnverifiedBuildText => $"Saved by game build {Info?.BuildId}, which the manager has not verified. Backups and transfers still work.";
    public bool IsUnverifiedBuild => Info is { IsKnownBuild: false };

    /// <summary>Why information is missing (unreadable or incomplete slot), otherwise empty.</summary>
    public string ProblemText => Snapshot.Error
        ?? (IsComplete ? "" : "Incomplete slot: progress.sav or caption.sav is missing.");

    public bool HasProblem => ProblemText.Length > 0;

    /// <summary>One line for dialogs, e.g. "11.11.2026 23:12:59 · Kakariko Village · 6 / 6 hearts".</summary>
    public string Summary => HasInfo
        ? string.Join(" · ", new[] { Info?.SavedAt is { } saved ? DateDisplay.Exact(saved) : null, Info?.LocationName, HeartsText.Split('\n')[0],
                Info?.Rupees is { } r ? $"{r} rupees" : null }
            .Where(s => !string.IsNullOrEmpty(s)))
        : "no readable data";

    private static string Format(double? hearts) =>
        hearts is { } h ? h.ToString("0.##", CultureInfo.CurrentCulture) : "?";

    private static Bitmap? Decode(byte[]? jpeg)
    {
        if (jpeg is null)
            return null;
        try
        {
            using var stream = new MemoryStream(jpeg);
            return Bitmap.DecodeToWidth(stream, ThumbnailWidth);
        }
        catch (Exception e)
        {
            Kokiri_Save_Manager.Core.Logging.Log.Debug("Saves", $"A screenshot ({jpeg.Length} bytes) could not be decoded", e);
            return null; // A broken thumbnail must never break the slot list.
        }
    }
}
