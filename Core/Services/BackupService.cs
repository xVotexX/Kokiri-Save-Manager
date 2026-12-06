using System.Text.Json;
using Kokiri_Save_Manager.Core.IO;
using Kokiri_Save_Manager.Core.Logging;
using Kokiri_Save_Manager.Core.Models;

namespace Kokiri_Save_Manager.Core.Services;

public sealed record BackupResult(GameInstance Instance, string? BackupPath, int FileCount, string? Message)
{
    public bool Created => BackupPath is not null;
}

public sealed record BackupInfo(string Path, BackupManifest Manifest);

public sealed record BackupDeleteResult(int Deleted, IReadOnlyList<string> Errors);

/// <summary>Result of checking backups against their checksums.</summary>
public sealed record BackupCheckResult(int Checked, IReadOnlyList<BackupInfo> Damaged)
{
    public bool AllIntact => Damaged.Count == 0;
}

/// <summary>Result of copying all backups into another folder.</summary>
public sealed record BackupCopyResult(int Copied, int Skipped, IReadOnlyList<string> Errors);

/// <summary>
/// Creates verified backups. Every backup goes into its own folder:
/// &lt;BackupRoot&gt;/&lt;InstanceName&gt;_&lt;Id&gt;/&lt;Timestamp&gt;_&lt;Reason&gt;/
/// Content = account.sav, option.sav and the selected slot folders (slot_XX/...) + backup.json.
/// </summary>
public sealed class BackupService(ConfigStore config, SaveFileLocator locator)
{
    private const string PartialSuffix = ".partial";

    public static class Reasons
    {
        public const string Manual = "manual";
        public const string BeforeTransfer = "pre-transfer";
        public const string BeforeRestore = "pre-restore";
        public const string NewInstance = "new-instance";
        public const string BeforeClear = "pre-clear";
        public const string NewSave = "new-save";

        /// <summary>Display text of a reason, e.g. "Before transfer".</summary>
        public static string Describe(string reason) => reason switch
        {
            BeforeTransfer => "Before transfer",
            BeforeRestore => "Before loading a backup",
            NewInstance => "New instance",
            BeforeClear => "Before clearing a slot",
            NewSave => "New save (automatic)",
            _ => "Manual",
        };
    }

    public string BackupRoot => config.BackupDirectory;

    /// <summary>
    /// Returns the backup folder of an instance. Existing folders are located via the Id,
    /// so renaming the instance does not "lose" its history.
    /// </summary>
    public string GetInstanceBackupDirectory(GameInstance instance)
    {
        var idSuffix = "_" + instance.Id.ToString("N")[..8];
        if (Directory.Exists(BackupRoot))
        {
            var existing = Directory.EnumerateDirectories(BackupRoot)
                .FirstOrDefault(d => Path.GetFileName(d).EndsWith(idSuffix, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
                return existing;
        }
        return Path.Combine(BackupRoot, PathUtil.ToSafeFileName(instance.Name) + idSuffix);
    }

    /// <param name="slotIds">Slots to back up (e.g. "slot_00"); <c>null</c> = all slots. account.sav and option.sav are always included.</param>
    public async Task<BackupResult> CreateBackupAsync(GameInstance instance, string reason,
        IReadOnlyCollection<string>? slotIds = null, CancellationToken ct = default)
    {
        var scan = locator.Scan(instance);
        if (!scan.IsOk)
            return Skipped(instance, scan.StatusMessage);
        if (scan.Files.Count == 0)
            return Skipped(instance, "No save files found – nothing to back up.");

        var wanted = slotIds?.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var slots = SaveFileLocator.GroupSlots(scan.Files)
            .Where(s => wanted is null || wanted.Contains(s.Id))
            .ToList();
        if (wanted is not null && slots.Count == 0)
            return Skipped(instance, "None of the selected slots contain save files.");
        var files = SaveFileLocator.GetRootFiles(scan.Files).Concat(slots.SelectMany(s => s.Files)).ToList();

        var watch = System.Diagnostics.Stopwatch.StartNew();
        Log.Debug("Backup", $"Backing up \"{instance.Name}\" ({Reasons.Describe(reason).ToLowerInvariant()}) from {scan.SaveDirectory}: " +
                            $"{files.Count} file(s), slots {(slots.Count > 0 ? string.Join(", ", slots.Select(s => s.Id)) : "none")}");
        var instanceDir = GetInstanceBackupDirectory(instance);
        var finalDir = UniqueDirectory(Path.Combine(instanceDir, $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}_{PathUtil.ToSafeFileName(reason)}"));
        // Write into a ".partial" folder first. Only complete, verified backups get renamed.
        var workDir = finalDir + PartialSuffix;
        Directory.CreateDirectory(workDir);

        try
        {
            var manifest = new BackupManifest
            {
                CreatedAt = DateTimeOffset.Now,
                Reason = reason,
                InstanceId = instance.Id,
                InstanceName = instance.Name,
                Tag = instance.TagLabel,
                SavesPath = scan.SaveDirectory ?? instance.SavesPath,
                Slots = slots.Select(s => s.Id).ToList(),
            };

            foreach (var file in files)
            {
                ct.ThrowIfCancellationRequested();
                var hash = await PathUtil.CopyVerifiedAsync(file.FullPath, PathUtil.Combine(workDir, file.RelativePath), ct);
                Log.Debug("Backup", $"  copied {file.RelativePath} ({ByteSize.Format(file.Size)}, modified {file.LastWriteTimeUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}) sha256 {hash}");
                manifest.Files.Add(new BackupFileEntry
                {
                    RelativePath = file.RelativePath,
                    Size = file.Size,
                    LastWriteTimeUtc = file.LastWriteTimeUtc,
                    Sha256 = hash,
                });
            }

            await using (var stream = File.Create(Path.Combine(workDir, BackupManifest.FileName)))
                await JsonSerializer.SerializeAsync(stream, manifest, KokiriJsonContext.Default.BackupManifest, ct);

            Directory.Move(workDir, finalDir);
            var what = wanted is null ? "all slots" : string.Join(", ", manifest.Slots);
            Log.Success("Backup", $"Backup of \"{instance.Name}\" created ({Reasons.Describe(reason).ToLowerInvariant()}): " +
                                  $"{what}, {manifest.Files.Count} files, {ByteSize.Format(manifest.Files.Sum(f => f.Size))} -> {finalDir}");
            Log.Debug("Backup", $"Backup of \"{instance.Name}\" took {watch.ElapsedMilliseconds} ms");
            return new BackupResult(instance, finalDir, manifest.Files.Count, null);
        }
        catch (Exception ex)
        {
            TryDeleteDirectory(workDir);
            Log.Error("Backup", $"Backup of \"{instance.Name}\" failed - nothing was kept", ex);
            throw;
        }
    }

    private static BackupResult Skipped(GameInstance instance, string reason)
    {
        Log.Warning("Backup", $"\"{instance.Name}\" was not backed up: {reason}");
        return new BackupResult(instance, null, 0, reason);
    }

    public IReadOnlyList<BackupInfo> ListBackups(GameInstance instance) =>
        ReadBackups(GetInstanceBackupDirectory(instance)).OrderByDescending(b => b.Manifest.CreatedAt).ToList();

    /// <summary>
    /// Checks a backup against the checksums in its manifest. Returns the relative paths ('/' separated)
    /// of files that are missing or damaged; empty if the backup is intact.
    /// </summary>
    public async Task<IReadOnlySet<string>> FindDamagedFilesAsync(BackupInfo backup, CancellationToken ct = default)
    {
        var damaged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        foreach (var entry in backup.Manifest.Files)
        {
            ct.ThrowIfCancellationRequested();
            var path = PathUtil.Combine(backup.Path, entry.RelativePath);
            try
            {
                if (!File.Exists(path))
                {
                    damaged.Add(entry.RelativePath);
                    Log.Debug("Backup", $"  {entry.RelativePath}: missing");
                    continue;
                }
                var size = new FileInfo(path).Length;
                if (size != entry.Size)
                {
                    damaged.Add(entry.RelativePath);
                    Log.Debug("Backup", $"  {entry.RelativePath}: size {size} bytes, expected {entry.Size}");
                    continue;
                }
                var hash = await PathUtil.ComputeSha256Async(path, ct);
                if (!string.Equals(hash, entry.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    damaged.Add(entry.RelativePath);
                    Log.Debug("Backup", $"  {entry.RelativePath}: sha256 {hash}, expected {entry.Sha256}");
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                damaged.Add(entry.RelativePath);
                Log.Debug("Backup", $"  {entry.RelativePath}: could not be read", e);
            }
        }
        Log.Debug("Backup", $"Checked {backup.Path}: {backup.Manifest.Files.Count} file(s), {damaged.Count} damaged, {watch.ElapsedMilliseconds} ms");
        if (damaged.Count > 0)
            Log.Warning("Backup", $"Backup is damaged (checksum mismatch or missing): {string.Join(", ", damaged)} in {backup.Path}");
        RecordHealth(backup.Path, damaged.Count > 0);
        return damaged;
    }

    // ---- Health register: which backups failed their last check (shared by all windows) ----

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> _damaged = new(PathUtil.Comparer);

    /// <summary>Raised when a backup turned out damaged or intact again (possibly on a background thread).</summary>
    public event Action? HealthChanged;

    public bool IsDamaged(string backupPath) => _damaged.ContainsKey(PathUtil.Normalize(backupPath));

    /// <summary>Number of backups of an instance that failed their last check.</summary>
    public int CountDamaged(GameInstance instance) =>
        _damaged.IsEmpty ? 0 : ListBackups(instance).Count(b => IsDamaged(b.Path));

    private void RecordHealth(string backupPath, bool damaged)
    {
        var key = PathUtil.Normalize(backupPath);
        var changed = damaged ? _damaged.TryAdd(key, true) : _damaged.TryRemove(key, out _);
        if (changed)
            HealthChanged?.Invoke();
    }


    /// <summary>The newest backup of every instance (also of removed ones).</summary>
    public IReadOnlyList<BackupInfo> NewestPerInstance() =>
        ListAllBackups().GroupBy(b => b.Manifest.InstanceId).Select(g => g.First()).ToList();

    /// <summary>Checks backups against the SHA-256 checksums in their backup.json (see <see cref="FindDamagedFilesAsync"/>).</summary>
    /// <param name="progress">Receives the number of backups checked so far.</param>
    public async Task<BackupCheckResult> VerifyAsync(IReadOnlyCollection<BackupInfo> backups, IProgress<int>? progress = null,
        CancellationToken ct = default)
    {
        var damaged = new List<BackupInfo>();
        var done = 0;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        foreach (var backup in backups)
        {
            if ((await FindDamagedFilesAsync(backup, ct)).Count > 0)
                damaged.Add(backup);
            progress?.Report(++done);
        }
        Log.Debug("Backup", $"Checking {backups.Count} backup(s) took {watch.ElapsedMilliseconds} ms");
        if (damaged.Count == 0)
            Log.Success("Backup", $"Checked {backups.Count} backup(s): all intact.");
        else
            Log.Warning("Backup", $"Checked {backups.Count} backup(s): {damaged.Count} damaged. Create new backups of the affected instances.");
        return new BackupCheckResult(backups.Count, damaged);
    }

    /// <summary>
    /// Copies every backup into <paramref name="newRoot"/>, keeping the folder structure. Each file is copied with a
    /// checksum check into a ".partial" folder that is only renamed when complete; backups that already exist there
    /// are skipped. The backups in the current folder are not changed.
    /// </summary>
    public async Task<BackupCopyResult> CopyAllBackupsToAsync(string newRoot, CancellationToken ct = default)
    {
        var target = PathUtil.Normalize(newRoot);
        if (PathUtil.PathsEqual(target, BackupRoot))
            return new BackupCopyResult(0, 0, []);

        int copied = 0, skipped = 0;
        var errors = new List<string>();
        foreach (var backup in ListAllBackups())
        {
            ct.ThrowIfCancellationRequested();
            var destination = Path.Combine(target, Path.GetFileName(Path.GetDirectoryName(backup.Path)!), Path.GetFileName(backup.Path));
            if (Directory.Exists(destination))
            {
                skipped++;
                Log.Debug("Backup", $"Already there, skipped: {destination}");
                continue;
            }
            var temp = destination + PartialSuffix;
            try
            {
                foreach (var file in Directory.EnumerateFiles(backup.Path, "*", SearchOption.AllDirectories))
                {
                    var relative = Path.GetRelativePath(backup.Path, file);
                    var hash = await PathUtil.CopyVerifiedAsync(file, Path.Combine(temp, relative), ct);
                    Log.Debug("Backup", $"  copied {relative} ({ByteSize.Format(new FileInfo(file).Length)}) sha256 {hash}");
                }
                Directory.Move(temp, destination);
                copied++;
                Log.Debug("Backup", $"Copied {backup.Path} -> {destination}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                TryDeleteDirectory(temp);
                errors.Add($"{Path.GetFileName(backup.Path)}: {e.Message}");
                Log.Warning("Backup", $"Could not copy the backup {backup.Path} to {destination}", e);
            }
        }
        Log.Success("Backup", $"Copied {copied} backup(s) to {target}" + (skipped > 0 ? $", {skipped} already there" : "") +
                              (errors.Count > 0 ? $", {errors.Count} failed." : "."));
        return new BackupCopyResult(copied, skipped, errors);
    }

    /// <summary>Where exported backups go: the desktop, or the home folder if there is none (e.g. some Linux setups).</summary>
    public static string ExportDirectory
    {
        get
        {
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            return !string.IsNullOrEmpty(desktop) && Directory.Exists(desktop)
                ? desktop
                : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }
    }

    /// <summary>
    /// Packs a backup into a ZIP file in <paramref name="directory"/>, e.g. "KSM-Backup_Lichii_2026-11-30_14-05-12.zip".
    /// The archive contains one folder of the same name with the backup's files and its backup.json. The file is
    /// written under a temporary name first, so a failed export never leaves a half-written ZIP behind.
    /// </summary>
    /// <returns>Full path of the ZIP file.</returns>
    public string ExportZip(BackupInfo backup, string directory)
    {
        var name = $"KSM-Backup_{PathUtil.ToSafeFileName(backup.Manifest.InstanceName)}_{backup.Manifest.CreatedAt.LocalDateTime:yyyy-MM-dd_HH-mm-ss}";
        var zipPath = Path.Combine(directory, name + ".zip");
        for (var i = 2; File.Exists(zipPath); i++)
            zipPath = Path.Combine(directory, $"{name}_{i}.zip");
        var temp = zipPath + PartialSuffix;

        try
        {
            using (var archive = System.IO.Compression.ZipFile.Open(temp, System.IO.Compression.ZipArchiveMode.Create))
            {
                foreach (var file in Directory.EnumerateFiles(backup.Path, "*", SearchOption.AllDirectories))
                {
                    var relative = Path.GetRelativePath(backup.Path, file).Replace(Path.DirectorySeparatorChar, '/');
                    System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(archive, file, $"{name}/{relative}",
                        System.IO.Compression.CompressionLevel.Optimal);
                }
            }
            File.Move(temp, zipPath);
            Log.Success("Backup", $"Backup of \"{backup.Manifest.InstanceName}\" ({backup.Manifest.CreatedAt.LocalDateTime:yyyy-MM-dd HH:mm}) exported to {zipPath}");
            return zipPath;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { }
            Log.Error("Backup", $"Export of the backup {backup.Path} failed", ex);
            throw;
        }
    }

    /// <summary>All backups in the backup folder – also those of instances that were removed from the list.</summary>
    public IReadOnlyList<BackupInfo> ListAllBackups()
    {
        if (!Directory.Exists(BackupRoot))
            return [];
        return Directory.EnumerateDirectories(BackupRoot)
            .SelectMany(ReadBackups)
            .OrderByDescending(b => b.Manifest.CreatedAt)
            .ToList();
    }

    /// <summary>
    /// Permanently deletes backups. For safety only real backup folders are touched: a folder with a
    /// backup.json directly inside an instance folder of the backup root. Instance folders that end up
    /// empty are removed as well; nothing else in the backup root is ever deleted.
    /// </summary>
    public BackupDeleteResult DeleteBackups(IEnumerable<string> backupPaths)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(BackupRoot));
        var deleted = 0;
        var errors = new List<string>();
        var touchedParents = new HashSet<string>(PathUtil.Comparer);

        foreach (var path in backupPaths)
        {
            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            var parent = Path.GetDirectoryName(full);
            if (parent is null || !PathUtil.Comparer.Equals(Path.GetDirectoryName(parent), root)
                || !File.Exists(Path.Combine(full, BackupManifest.FileName)))
            {
                errors.Add($"{Path.GetFileName(full)}: not a backup folder of Kokiri Save Manager – skipped.");
                Log.Warning("Backup", $"Not deleted, not a backup folder of Kokiri Save Manager: {full}");
                continue;
            }

            try
            {
                ClearReadOnly(full);
                Directory.Delete(full, recursive: true);
                deleted++;
                touchedParents.Add(parent);
                RecordHealth(full, damaged: false);
                Log.Info("Backup", $"Deleted backup {full}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                errors.Add($"{Path.GetFileName(full)}: {e.Message}");
                Log.Warning("Backup", $"Could not delete backup {full}", e);
            }
        }

        foreach (var parent in touchedParents)
        {
            try
            {
                if (Directory.Exists(parent) && !Directory.EnumerateFileSystemEntries(parent).Any())
                    Directory.Delete(parent);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Debug("Backup", $"Empty instance folder not removed: {parent}", e);
            }
        }
        if (deleted > 0)
            Log.Success("Backup", $"{deleted} backup(s) deleted" + (errors.Count > 0 ? $", {errors.Count} problem(s)." : "."));
        return new BackupDeleteResult(deleted, errors);
    }

    /// <summary>Deletes every backup of every instance (see <see cref="DeleteBackups"/> for what is touched).</summary>
    public BackupDeleteResult DeleteAllBackups() => DeleteBackups(ListAllBackups().Select(b => b.Path));

    /// <summary>Copied save files may keep a read-only flag, which would make deleting fail on Windows.</summary>
    private static void ClearReadOnly(string directory)
    {
        foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
        {
            var attributes = File.GetAttributes(file);
            if (attributes.HasFlag(FileAttributes.ReadOnly))
                File.SetAttributes(file, attributes & ~FileAttributes.ReadOnly);
        }
    }

    private static List<BackupInfo> ReadBackups(string dir)
    {
        if (!Directory.Exists(dir))
            return [];

        var list = new List<BackupInfo>();
        foreach (var backupDir in Directory.EnumerateDirectories(dir))
        {
            if (backupDir.EndsWith(PartialSuffix, StringComparison.Ordinal))
                continue;
            var manifestPath = Path.Combine(backupDir, BackupManifest.FileName);
            if (!File.Exists(manifestPath))
                continue;
            try
            {
                using var stream = File.OpenRead(manifestPath);
                var manifest = JsonSerializer.Deserialize(stream, KokiriJsonContext.Default.BackupManifest);
                if (manifest is not null)
                    list.Add(new BackupInfo(backupDir, manifest));
            }
            catch (Exception e) when (e is JsonException or IOException)
            {
                // Skip corrupted manifest.
                Log.Debug("Backup", $"Unreadable backup.json skipped: {manifestPath}", e);
            }
        }
        return list;
    }

    private static string UniqueDirectory(string path)
    {
        var candidate = path;
        for (var i = 2; Directory.Exists(candidate) || Directory.Exists(candidate + PartialSuffix); i++)
            candidate = $"{path}_{i}";
        return candidate;
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Debug("Backup", $"Temporary folder could not be removed: {path}", e);
        }
    }
}
