using System.Globalization;
using System.Text;

namespace Kokiri_Save_Manager.Core.Logging;

public enum LogLevel
{
    /// <summary>Single steps and details for bug reports – always in the file, hidden in the console by default.</summary>
    Debug,
    Info,
    Success,
    Warning,
    Error,
}

/// <summary>One line of the log.</summary>
public sealed record LogEntry(DateTime Time, LogLevel Level, string Category, string Message)
{
    public string LevelText => Level switch
    {
        LogLevel.Success => "OK",
        LogLevel.Warning => "WARN",
        LogLevel.Error => "ERROR",
        LogLevel.Debug => "DEBUG",
        _ => "INFO",
    };

    /// <summary>E.g. "2026-11-30 14:02:11.123 [OK] [Backup] Backup of "Lichii" created ...".</summary>
    public string Format() =>
        $"{Time.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)} [{LevelText}] [{Category}] {Message}";
}

/// <summary>
/// Application log: important actions and their results. Every entry goes to the session list (shown live in the
/// main window) and – once <see cref="Initialize"/> was called – to a daily file (<c>ksm-YYYY-MM-DD.log</c>, KSM =
/// Kokiri Save Manager). Debug entries record every single step (files, checksums, timings, folders, processes) for
/// bug reports; they are always written, the console only hides them by default.
/// Messages are kept to plain ASCII punctuation (-&gt;, -, |), so they display with any font on every system.
/// Thread-safe; logging never throws.
/// </summary>
public static class Log
{
    /// <summary>The session list keeps the newest entries only; the files keep everything.</summary>
    public const int SessionLimit = 5000;

    /// <summary>Log files are named "ksm-YYYY-MM-DD.log".</summary>
    public const string FilePrefix = "ksm-";

    private static readonly object Gate = new();
    private static readonly List<LogEntry> Session = [];

    /// <summary>Raised for every new entry – on the thread that logged it.</summary>
    public static event Action<LogEntry>? EntryAdded;

    /// <summary>Folder of the log files; <c>null</c> while only the session is logged.</summary>
    public static string? Directory { get; private set; }

    public static string? CurrentFile => Directory is null ? null : FileFor(DateTime.Now);

    public static IReadOnlyList<LogEntry> SessionEntries
    {
        get { lock (Gate) return Session.ToList(); }
    }

    /// <summary>How long log files are kept by default (setting "Keep log files").</summary>
    public const int DefaultKeepDays = 14;

    /// <summary>Enables the log files. Old files are removed separately (<see cref="DeleteOldFiles"/>), once the setting is known.</summary>
    public static void Initialize(string directory)
    {
        try
        {
            System.IO.Directory.CreateDirectory(directory);
            lock (Gate)
                Directory = directory;
            AppendToFile($"{Environment.NewLine}===== {DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)} - new session ====={Environment.NewLine}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Directory = null; // the session log still works
        }
    }

    /// <summary>Removes log files older than <paramref name="keepDays"/> days; 0 keeps them forever. Returns how many were deleted.</summary>
    public static int DeleteOldFiles(int keepDays)
    {
        if (keepDays <= 0 || Directory is not { } directory)
            return 0;
        var deleted = 0;
        var today = FileFor(DateTime.Now);
        try
        {
            foreach (var file in System.IO.Directory.EnumerateFiles(directory, $"{FilePrefix}*.log"))
            {
                if (IO.PathUtil.PathsEqual(file, today)
                    || DateTime.Now - File.GetLastWriteTime(file) <= TimeSpan.FromDays(keepDays))
                    continue;
                try
                {
                    File.Delete(file);
                    deleted++;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // in use or protected – tried again at the next start
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
        if (deleted > 0)
            Debug("Log", $"Deleted {deleted} log file(s) older than {keepDays} days.");
        return deleted;
    }

    public static void Debug(string category, string message, Exception? exception = null) => Write(LogLevel.Debug, category, message, exception);
    public static void Info(string category, string message) => Write(LogLevel.Info, category, message, null);
    public static void Success(string category, string message) => Write(LogLevel.Success, category, message, null);
    public static void Warning(string category, string message, Exception? exception = null) => Write(LogLevel.Warning, category, message, exception);
    public static void Error(string category, string message, Exception? exception = null) => Write(LogLevel.Error, category, message, exception);

    private static void Write(LogLevel level, string category, string message, Exception? exception)
    {
        // The short reason is part of the line; the full details (stack trace) only go to the file.
        if (exception is not null && !message.Contains(exception.Message, StringComparison.Ordinal))
            message = $"{message}: {exception.Message}";
        var entry = new LogEntry(DateTime.Now, level, category, message);

        lock (Gate)
        {
            Session.Add(entry);
            if (Session.Count > SessionLimit)
                Session.RemoveRange(0, Session.Count - SessionLimit);
        }

        var text = new StringBuilder(entry.Format()).AppendLine();
        if (exception is not null)
            text.AppendLine("    " + exception.ToString().Replace(Environment.NewLine, Environment.NewLine + "    "));
        AppendToFile(text.ToString());

        try
        {
            EntryAdded?.Invoke(entry);
        }
        catch (Exception)
        {
            // A broken listener must never break the action that is being logged.
        }
    }

    private static string FileFor(DateTime time) =>
        Path.Combine(Directory!, $"{FilePrefix}{time.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.log");

    private static void AppendToFile(string text)
    {
        lock (Gate)
        {
            if (Directory is null)
                return;
            try
            {
                using var stream = new FileStream(FileFor(DateTime.Now), FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                using var writer = new StreamWriter(stream, new UTF8Encoding(false));
                writer.Write(text);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Logging must never break the app (e.g. disk full) – the session log still has the entry.
            }
        }
    }
}
