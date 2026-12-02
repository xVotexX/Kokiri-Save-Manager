using Kokiri_Save_Manager.Core.IO;
using Kokiri_Save_Manager.Core.Logging;
using Kokiri_Save_Manager.Core.Models;
using Kokiri_Save_Manager.Core.Saves;

namespace Kokiri_Save_Manager.Core.Services;

public enum TransferAction
{
    Create,
    Overwrite,
    /// <summary>The target slot is deleted because the source has no slot with that id (optional).</summary>
    Remove,
}

/// <param name="RelativePath">Path relative to the target's save folder.</param>
/// <param name="SlotId">The slot the file belongs to; <c>null</c> for account.sav / option.sav.</param>
public sealed record TransferItem(TransferAction Action, string RelativePath, string? SlotId, SaveFileEntry Source, string TargetFullPath);

/// <summary>What happens to one target slot.</summary>
/// <param name="TargetIsNewer">The existing target slot was saved later than the source slot that replaces it.</param>
public sealed record TransferSlotChange(string SlotId, TransferAction Action, bool TargetIsNewer);

/// <summary>A target slot that is deleted (all of its files).</summary>
public sealed record TransferRemoval(string SlotId, IReadOnlyList<SaveFileEntry> Files);

public sealed class TransferPlan
{
    public required GameInstance Source { get; init; }
    public required GameInstance Target { get; init; }
    public string? TargetSaveDirectory { get; init; }

    /// <summary>How the source is called in messages: "source" for a transfer, "backup" for a restore.</summary>
    public string SourceLabel { get; init; } = "source";
    public IReadOnlyList<TransferItem> Items { get; init; } = [];
    public IReadOnlyList<TransferRemoval> Removals { get; init; } = [];
    public IReadOnlyList<TransferSlotChange> Slots { get; init; } = [];
    public IReadOnlyList<string> Errors { get; init; } = [];
    public IReadOnlyList<string> Warnings { get; init; } = [];
    public IReadOnlyList<string> Infos { get; init; } = [];

    public bool CanExecute => Errors.Count == 0 && (Items.Count > 0 || Removals.Count > 0);
}

public sealed class TransferException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Transfers selected slots (slot_XX/caption.sav + progress.sav) of one instance into the same slot numbers of another.
/// Flow: plan → (optional backup) → staging copies with checksum → safety copy of affected
/// target files → replace → verification. On failure, everything is rolled back.
/// Slots that are not selected are never touched – except, if requested, target slots the source does not have at all.
/// </summary>
public sealed class TransferService
{
    /// <param name="slotIds">Source slots to transfer; each replaces the target slot with the same id.</param>
    /// <param name="includeGlobalFiles">Also copy account.sav and option.sav (game-wide settings such as the voice language).</param>
    /// <param name="removeSlotsMissingInSource">Delete target slots whose id does not exist in the source, so the target mirrors the source.</param>
    /// <param name="blockWhenTargetRunning">A running target program is an error (blocks the plan) instead of a warning.</param>
    public TransferPlan CreatePlan(InstanceSnapshot source, InstanceSnapshot target,
        IReadOnlyCollection<string> slotIds, bool includeGlobalFiles, bool removeSlotsMissingInSource = false,
        string sourceLabel = "source", bool blockWhenTargetRunning = true)
    {
        var sourceTitle = char.ToUpperInvariant(sourceLabel[0]) + sourceLabel[1..];
        var errors = new List<string>();
        var warnings = new List<string>();
        var infos = new List<string>();

        if (source.Instance.Id == target.Instance.Id)
            errors.Add("Source and target are the same instance.");

        if (!source.Scan.IsOk)
            errors.Add($"{sourceTitle}: " + source.Scan.StatusMessage);

        var targetSaveDir = target.Scan.SaveDirectory;
        if (!target.Scan.IsOk)
            errors.Add("Target: " + target.Scan.StatusMessage);

        if (source.Scan.SaveDirectory is not null && targetSaveDir is not null && PathUtil.PathsEqual(source.Scan.SaveDirectory, targetSaveDir))
            errors.Add("Source and target use the same save folder.");

        var selected = slotIds.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        var sourceSlots = new List<SlotSnapshot>();
        foreach (var id in selected)
        {
            var slot = source.Find(id);
            if (slot is null)
                errors.Add($"{sourceTitle} slot {id} was not found.");
            else if (!slot.Slot.IsComplete)
                errors.Add($"{sourceTitle} slot {id} is incomplete (progress.sav and caption.sav are both required).");
            else
                sourceSlots.Add(slot);
        }

        if (errors.Count > 0)
            return new TransferPlan { Source = source.Instance, Target = target.Instance, Errors = errors, Warnings = warnings, SourceLabel = sourceLabel };

        var targetFiles = target.Scan.Files.ToDictionary(f => f.RelativePath, StringComparer.OrdinalIgnoreCase);
        var items = new List<TransferItem>();
        var changes = new List<TransferSlotChange>();

        foreach (var slot in sourceSlots)
        {
            var existing = target.Find(slot.Slot.Id);
            var newer = existing?.Info?.SavedAt is { } targetTime && slot.Info?.SavedAt is { } sourceTime && targetTime > sourceTime;
            changes.Add(new TransferSlotChange(slot.Slot.Id, existing is null ? TransferAction.Create : TransferAction.Overwrite, newer));
            foreach (var file in slot.Slot.Files)
                items.Add(CreateItem(file, slot.Slot.Id, targetFiles, targetSaveDir!));
        }

        if (includeGlobalFiles)
        {
            foreach (var file in SaveFileLocator.GetRootFiles(source.Scan.Files))
                items.Add(CreateItem(file, null, targetFiles, targetSaveDir!));
        }

        var removals = new List<TransferRemoval>();
        if (removeSlotsMissingInSource)
        {
            foreach (var slot in target.Slots.Where(s => source.Find(s.Slot.Id) is null))
            {
                removals.Add(new TransferRemoval(slot.Slot.Id, slot.Slot.Files));
                changes.Add(new TransferSlotChange(slot.Slot.Id, TransferAction.Remove, false));
            }
            if (removals.Count > 0)
                warnings.Add($"{string.Join(", ", removals.Select(r => r.SlotId))} {(removals.Count == 1 ? "is" : "are")} removed from the target, " +
                             $"because the {sourceLabel} has no such slot.");
        }

        AddHints(target, sourceSlots, changes, warnings, infos, sourceLabel);

        CheckRunningPrograms(source.Instance, target.Instance, sourceLabel, blockWhenTargetRunning, errors, warnings);

        return new TransferPlan
        {
            Source = source.Instance,
            Target = target.Instance,
            TargetSaveDirectory = targetSaveDir,
            SourceLabel = sourceLabel,
            Items = items,
            Removals = removals,
            Slots = changes.OrderBy(c => c.SlotId, StringComparer.OrdinalIgnoreCase).ToList(),
            Errors = errors,
            Warnings = warnings,
            Infos = infos,
        };
    }

    /// <summary>
    /// The target program must not run while its saves are replaced: the game could overwrite them again (or
    /// keep the old ones in memory). With an executable the manager checks it – a running target blocks the plan
    /// (or only warns, if blocking is off). Without one it cannot check and always reminds the user.
    /// A running source only warns: it is only read.
    /// </summary>
    private static void CheckRunningPrograms(GameInstance source, GameInstance target, string sourceLabel,
        bool blockWhenTargetRunning, List<string> errors, List<string> warnings)
    {
        CheckTargetRunning(target, blockWhenTargetRunning, errors, warnings);

        // A backup as source has no program.
        if (sourceLabel == "source" && ProcessGuard.IsRunning(source.ExePath))
            warnings.Add($"\"{source.Name}\" (source) is running ({Path.GetFileName(source.ExePath)}). Its saves may change while they are copied.");
    }

    /// <summary>
    /// Before the live saves of <paramref name="target"/> change: a running program is an error (or only a warning when
    /// blocking is off); without a program the manager cannot check and reminds the user to close the game.
    /// </summary>
    public static void CheckTargetRunning(GameInstance target, bool blockWhenRunning, List<string> errors, List<string> warnings)
    {
        if (string.IsNullOrWhiteSpace(target.ExePath))
            warnings.Add($"\"{target.Name}\" has no program set, so the manager cannot check whether it is running. Make sure the game is closed.");
        else if (ProcessGuard.IsRunning(target.ExePath))
        {
            var text = $"\"{target.Name}\" is running ({Path.GetFileName(target.ExePath)}). Close it first, otherwise the game may overwrite the save again.";
            if (blockWhenRunning) errors.Add(text);
            else warnings.Add(text);
        }
    }

    private static TransferItem CreateItem(SaveFileEntry file, string? slotId,
        Dictionary<string, SaveFileEntry> targetFiles, string targetSaveDir)
    {
        // Prefer an existing target file (may differ in casing on Linux).
        return targetFiles.TryGetValue(file.RelativePath, out var existing)
            ? new TransferItem(TransferAction.Overwrite, existing.RelativePath, slotId, file, existing.FullPath)
            : new TransferItem(TransferAction.Create, file.RelativePath, slotId, file, PathUtil.Combine(targetSaveDir, file.RelativePath));
    }

    /// <summary>Warnings and hints that come from what the slots contain.</summary>
    private static void AddHints(InstanceSnapshot target, List<SlotSnapshot> sourceSlots,
        List<TransferSlotChange> changes, List<string> warnings, List<string> infos, string sourceLabel)
    {
        var newer = changes.Where(c => c.TargetIsNewer).Select(c => c.SlotId).ToList();
        if (newer.Count > 0)
            warnings.Add($"The target's {string.Join(", ", newer)} {(newer.Count == 1 ? "was" : "were")} saved more recently than the {sourceLabel} slot that replaces {(newer.Count == 1 ? "it" : "them")}.");

        // The game builds must match, otherwise the target game may not accept the files.
        var sourceBuilds = sourceSlots.Where(s => s.Info is not null).Select(s => s.Info!.BuildId).ToHashSet();
        var targetBuilds = target.Slots.Where(s => s.Info is not null).Select(s => s.Info!.BuildId).ToHashSet();
        if (targetBuilds.Count > 0 && sourceBuilds.Any(b => !targetBuilds.Contains(b)))
            warnings.Add($"The game build differs: {sourceLabel} {string.Join("/", sourceBuilds)}, target {string.Join("/", targetBuilds)}. " +
                         "The target game may not accept these saves.");
        else if (sourceSlots.Any(s => s.Info is { IsKnownBuild: false }))
            warnings.Add($"Some {sourceLabel} slots come from a game build the manager has not verified. The files are copied unchanged.");

        // After the transfer the game continues with the most recently saved slot.
        var resulting = new Dictionary<string, (SaveSlot Slot, DateTime? Time)>(StringComparer.OrdinalIgnoreCase);
        foreach (var slot in target.Slots)
            resulting[slot.Slot.Id] = (slot.Slot, slot.Info?.SavedAt);
        foreach (var slot in sourceSlots)
            resulting[slot.Slot.Id] = (slot.Slot, slot.Info?.SavedAt);
        foreach (var removed in changes.Where(c => c.Action == TransferAction.Remove))
            resulting.Remove(removed.SlotId);
        if (resulting.Count > 1 && InstanceInspector.FindNewest(resulting.Values.Select(v => (v.Slot, v.Time))) is { } continues)
            infos.Add($"Afterwards the game continues with {continues.Id} (the most recently saved slot).");
    }

    /// <summary>One change to the target that can be undone.</summary>
    private sealed record Committed(string TargetFullPath, string RelativePath, string? RollbackCopy, bool WasRemoved);

    /// <returns>Number of files written or removed.</returns>
    public async Task<int> ExecuteAsync(TransferPlan plan, CancellationToken ct = default)
    {
        if (!plan.CanExecute)
            throw new InvalidOperationException("The transfer plan cannot be executed.");

        var staged = new Dictionary<TransferItem, (string TempPath, string Hash)>();
        var committed = new List<Committed>();
        var rollbackDir = Path.Combine(AppPaths.TempDirectory, $"rollback-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
        var keepRollbackDir = false;
        var removedFiles = plan.Removals.SelectMany(r => r.Files).ToList();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Log.Debug(LogCategory(plan), $"Starting {Describe(plan)}: {plan.Items.Count} file(s) to write, {removedFiles.Count} to remove, " +
                                     $"target folder {plan.TargetSaveDirectory}");

        try
        {
            // 1) Staging: copy source files next to the target files and verify. The target stays untouched.
            foreach (var item in plan.Items)
            {
                ct.ThrowIfCancellationRequested();
                var source = item.Source;
                if (!File.Exists(source.FullPath) || File.GetLastWriteTimeUtc(source.FullPath) != source.LastWriteTimeUtc)
                    throw new TransferException($"The {plan.SourceLabel} file changed since the preview: {source.RelativePath}. Please try again.");

                var temp = item.TargetFullPath + SaveFileLocator.StagingSuffix;
                staged[item] = (temp, "");
                staged[item] = (temp, await PathUtil.CopyVerifiedAsync(source.FullPath, temp, ct));
                Log.Debug(LogCategory(plan), $"  staged {item.RelativePath} ({item.Action.ToString().ToLowerInvariant()}, {ByteSize.Format(source.Size)}) " +
                                             $"sha256 {staged[item].Hash}");
            }
            // Slots to remove must still be exactly what the preview showed.
            foreach (var file in removedFiles)
            {
                if (File.Exists(file.FullPath) && File.GetLastWriteTimeUtc(file.FullPath) != file.LastWriteTimeUtc)
                    throw new TransferException($"The target file changed since the preview: {file.RelativePath}. Please try again.");
            }

            // 2) Commit: keep a copy of affected target files for rollback, then replace / remove.
            Directory.CreateDirectory(rollbackDir);
            var index = 0;
            foreach (var item in plan.Items)
            {
                string? rollbackCopy = null;
                if (File.Exists(item.TargetFullPath))
                {
                    rollbackCopy = Path.Combine(rollbackDir, (index++).ToString());
                    File.Copy(item.TargetFullPath, rollbackCopy);
                    File.SetAttributes(rollbackCopy, FileAttributes.Normal);
                    File.SetAttributes(item.TargetFullPath, FileAttributes.Normal); // a read-only file could not be replaced
                }
                committed.Add(new Committed(item.TargetFullPath, item.RelativePath, rollbackCopy, WasRemoved: false));

                var (temp, hash) = staged[item];
                File.Move(temp, item.TargetFullPath, overwrite: true);
                var finalHash = await PathUtil.ComputeSha256Async(item.TargetFullPath, CancellationToken.None);
                if (finalHash != hash)
                    throw new TransferException($"Checksum mismatch after writing: {item.RelativePath}");
                Log.Debug(LogCategory(plan), $"  wrote {item.TargetFullPath} (verified" + (rollbackCopy is null ? ", new file)" : ", old file kept for rollback)"));
            }

            foreach (var file in removedFiles)
            {
                if (!File.Exists(file.FullPath))
                    continue;
                var rollbackCopy = Path.Combine(rollbackDir, (index++).ToString());
                File.Copy(file.FullPath, rollbackCopy);
                File.SetAttributes(rollbackCopy, FileAttributes.Normal);
                committed.Add(new Committed(file.FullPath, file.RelativePath, rollbackCopy, WasRemoved: true));
                File.SetAttributes(file.FullPath, FileAttributes.Normal);
                File.Delete(file.FullPath);
                // Removes the slot folder once its last file is gone.
                PathUtil.DeleteEmptyParents(file.FullPath, plan.TargetSaveDirectory!);
                Log.Debug(LogCategory(plan), $"  removed {file.FullPath}");
            }

            Log.Success(LogCategory(plan), $"{Describe(plan)}: {plan.Items.Count + removedFiles.Count} file(s) changed and verified.");
            Log.Debug(LogCategory(plan), $"{Describe(plan)} took {watch.ElapsedMilliseconds} ms");
            return plan.Items.Count + removedFiles.Count;
        }
        catch (Exception ex)
        {
            var rollbackErrors = Rollback(committed, plan.TargetSaveDirectory!);
            if (rollbackErrors.Count > 0)
            {
                keepRollbackDir = true;
                Log.Error(LogCategory(plan), $"{Describe(plan)} failed and the rollback is INCOMPLETE ({string.Join(", ", rollbackErrors)}). " +
                                             $"The original files are in {rollbackDir}", ex);
                throw new TransferException(
                    $"Transfer failed ({ex.Message}) and the rollback could not be completed. " +
                    $"The original files are in: {PathText.NoBreak(rollbackDir)}", ex);
            }
            Log.Error(LogCategory(plan), $"{Describe(plan)} failed - all changes were rolled back", ex);
            if (ex is TransferException or OperationCanceledException)
                throw;
            throw new TransferException($"Transfer failed, all changes were rolled back: {ex.Message}", ex);
        }
        finally
        {
            foreach (var (temp, _) in staged.Values)
                TryDelete(temp);
            if (!keepRollbackDir && Directory.Exists(rollbackDir))
                Directory.Delete(rollbackDir, recursive: true);
        }
    }

    /// <summary>
    /// Clears a slot of an instance: deletes the slot's files from the live save folder (and the slot folder once it is
    /// empty). Only files that are in <paramref name="backup"/> with the same checksum are deleted – if the slot changed
    /// after the backup was made, nothing is deleted. On an error every deleted file is put back.
    /// </summary>
    /// <param name="backup">The backup of this slot made right before (it must contain the slot).</param>
    /// <returns>Number of files deleted.</returns>
    public async Task<int> ClearSlotAsync(GameInstance instance, string saveDirectory, string slotId, BackupInfo backup,
        CancellationToken ct = default)
    {
        var prefix = slotId + "/";
        var entries = backup.Manifest.Files
            .Where(f => f.RelativePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (entries.Count == 0)
            throw new TransferException($"The backup does not contain {slotId} – nothing was deleted.");

        // 1) The live files must still be exactly what was backed up.
        var files = new List<(string FullPath, string RelativePath)>();
        foreach (var entry in entries)
        {
            ct.ThrowIfCancellationRequested();
            var full = PathUtil.Combine(saveDirectory, entry.RelativePath);
            if (!File.Exists(full))
                continue;
            if (!string.Equals(await PathUtil.ComputeSha256Async(full, ct), entry.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new TransferException($"{entry.RelativePath} changed after the backup was made – nothing was deleted. Please try again.");
            files.Add((full, entry.RelativePath));
        }

        // 2) Keep a copy of each file, then delete it; on an error put everything back.
        var rollbackDir = Path.Combine(AppPaths.TempDirectory, $"rollback-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
        var committed = new List<Committed>();
        var keepRollbackDir = false;
        Directory.CreateDirectory(rollbackDir);
        try
        {
            var index = 0;
            foreach (var (full, relative) in files)
            {
                var rollbackCopy = Path.Combine(rollbackDir, (index++).ToString());
                File.Copy(full, rollbackCopy);
                File.SetAttributes(rollbackCopy, FileAttributes.Normal);
                committed.Add(new Committed(full, relative, rollbackCopy, WasRemoved: true));
                File.SetAttributes(full, FileAttributes.Normal);
                File.Delete(full);
                PathUtil.DeleteEmptyParents(full, saveDirectory);
                Log.Debug("Saves", $"  deleted {full} (same checksum as in the backup)");
            }
            Log.Success("Saves", $"Cleared {slotId} of \"{instance.Name}\": {files.Count} file(s) deleted. Backup made before: {backup.Path}");
            return files.Count;
        }
        catch (Exception ex)
        {
            var rollbackErrors = Rollback(committed, saveDirectory);
            if (rollbackErrors.Count > 0)
            {
                keepRollbackDir = true;
                Log.Error("Saves", $"Clearing {slotId} of \"{instance.Name}\" failed and the rollback is INCOMPLETE " +
                                   $"({string.Join(", ", rollbackErrors)}). The files are in {rollbackDir} and in the backup {backup.Path}", ex);
                throw new TransferException($"Clearing failed ({ex.Message}) and not every file could be put back. " +
                                            $"Load the slot from the backup made before.", ex);
            }
            Log.Error("Saves", $"Clearing {slotId} of \"{instance.Name}\" failed - the slot was put back", ex);
            throw new TransferException($"Clearing failed, the slot was put back: {ex.Message}", ex);
        }
        finally
        {
            if (!keepRollbackDir && Directory.Exists(rollbackDir))
                Directory.Delete(rollbackDir, recursive: true);
        }
    }

    private static List<string> Rollback(List<Committed> committed, string targetSaveDirectory)
    {
        var errors = new List<string>();
        foreach (var change in Enumerable.Reverse(committed))
        {
            try
            {
                if (change.RollbackCopy is not null)
                {
                    // Overwritten or removed file: put the original back (recreating a removed slot folder).
                    Directory.CreateDirectory(Path.GetDirectoryName(change.TargetFullPath)!);
                    File.Copy(change.RollbackCopy, change.TargetFullPath, overwrite: true);
                    Log.Debug("Rollback", $"  put back {change.TargetFullPath}");
                }
                else if (File.Exists(change.TargetFullPath))
                {
                    // The file did not exist before: remove it, and the slot folder if that leaves it empty.
                    File.Delete(change.TargetFullPath);
                    PathUtil.DeleteEmptyParents(change.TargetFullPath, targetSaveDirectory);
                    Log.Debug("Rollback", $"  removed new file {change.TargetFullPath}");
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                errors.Add(change.RelativePath);
                Log.Debug("Rollback", $"  could not restore {change.TargetFullPath}", e);
            }
        }
        return errors;
    }
    /// <summary>Transfers and restores (a backup as source) share this code; the log keeps them apart.</summary>
    private static string LogCategory(TransferPlan plan) => plan.SourceLabel == "backup" ? "Restore" : "Transfer";

    /// <summary>E.g. "\"Triforce\" -> \"Lichii\": slot_00, slot_02; removed slot_03; account.sav + option.sav".</summary>
    private static string Describe(TransferPlan plan)
    {
        var parts = new List<string>();
        var copied = plan.Slots.Where(s => s.Action != TransferAction.Remove).Select(s => s.SlotId).ToList();
        if (copied.Count > 0) parts.Add(string.Join(", ", copied));
        if (plan.Removals.Count > 0) parts.Add("removed " + string.Join(", ", plan.Removals.Select(r => r.SlotId)));
        if (plan.Items.Any(i => i.SlotId is null)) parts.Add("account.sav + option.sav");
        return $"\"{plan.Source.Name}\" -> \"{plan.Target.Name}\" ({string.Join("; ", parts)})";
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Debug("Transfer", $"Temporary file could not be removed: {path}", e);
        }
    }
}
