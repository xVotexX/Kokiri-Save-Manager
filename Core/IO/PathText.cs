namespace Kokiri_Save_Manager.Core.IO;

/// <summary>Formatting of file system paths inside running text.</summary>
public static class PathText
{
    /// <summary>Invisible WORD JOINER: forbids a line break between its neighbours.</summary>
    public const char WordJoiner = '⁠';

    /// <summary>
    /// Keeps a path together when the text wraps. Without this, the text layout breaks e.g. right after
    /// "C:" and at every "-" or space. With it, the path moves to the next line as a whole.
    /// Text containing this must be cleaned with <see cref="StripJoiners"/> before it is copied.
    /// </summary>
    public static string NoBreak(string? path) =>
        string.IsNullOrEmpty(path) ? path ?? "" : string.Join(WordJoiner, path.EnumerateRunes());

    public static string StripJoiners(string text) => text.Replace(WordJoiner.ToString(), "");

    // Windows drive paths (C:\… or C:/…), UNC paths (\\server\…) and Unix paths (/… or ~/…) inside running text.
    private static readonly System.Text.RegularExpressions.Regex PathPattern = new(
        @"[A-Za-z]:[\\/][^\s""'<>|]*|\\\\[^\s""'<>|]+|(?<![\w:.\\/])~?/[^\s""'<>|]+",
        System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>Applies <see cref="NoBreak"/> to every path found in <paramref name="text"/> (for display only).</summary>
    public static string NoBreakPaths(string text) =>
        PathPattern.Replace(text, m => NoBreak(m.Value));
}
