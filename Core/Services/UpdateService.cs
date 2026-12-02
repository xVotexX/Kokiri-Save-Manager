using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Kokiri_Save_Manager.Core.Logging;

namespace Kokiri_Save_Manager.Core.Services;

/// <summary>One published version with its release notes (the README text of the release).</summary>
public sealed record ReleaseInfo(string Version, string Title, DateTimeOffset? PublishedAt, string Notes, string? Url, bool IsPrerelease);

public enum UpdateState
{
    NotChecked,
    UpToDate,
    UpdateAvailable,
    /// <summary>Nothing published yet: no repository set, the repository is private or it has no release.</summary>
    NoReleases,
    Failed,
}

/// <param name="Releases">All published versions, newest first (for the changelog).</param>
/// <param name="Latest">The newest version the user could update to.</param>
public sealed record UpdateCheckResult(UpdateState State, IReadOnlyList<ReleaseInfo> Releases, ReleaseInfo? Latest, string? Error);

/// <summary>
/// Looks for new versions in the releases of the project's GitHub repository. Only reads the public release list;
/// nothing is downloaded or installed. Prereleases (beta) only count while a prerelease is running.
/// </summary>
public sealed class UpdateService(HttpClient? http = null, string? repository = null)
{
    /// <summary>"owner/name" of the GitHub repository with the releases.</summary>
    public const string DefaultRepository = "xVotexX/Kokiri-Save-Manager";

    private static readonly HttpClient SharedClient = CreateClient();
    private readonly HttpClient _http = http ?? SharedClient;
    private readonly string _repository = repository ?? DefaultRepository;

    public bool IsSetUp => !string.IsNullOrWhiteSpace(_repository);

    /// <summary>The project page on GitHub.</summary>
    public string RepositoryUrl => $"https://github.com/{_repository}";

    public async Task<UpdateCheckResult> CheckAsync(string currentVersion, CancellationToken ct = default)
    {
        if (!IsSetUp)
            return new UpdateCheckResult(UpdateState.NoReleases, [], null, null);

        var url = $"https://api.github.com/repos/{_repository}/releases?per_page=30";
        try
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            using var response = await _http.GetAsync(url, ct);
            // 404: the repository is private (or does not exist yet) – nothing is published.
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                Log.Debug("Update", $"GET {url}: 404 - no public releases yet");
                return new UpdateCheckResult(UpdateState.NoReleases, [], null, null);
            }
            // 403 / 429: GitHub allows 60 requests per hour without an account.
            if (response.StatusCode is System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.TooManyRequests)
            {
                Log.Warning("Update", $"GET {url}: {(int)response.StatusCode} - GitHub is limiting requests");
                return new UpdateCheckResult(UpdateState.Failed, [], null, "GitHub is limiting requests right now. Try again in an hour.");
            }
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            var releases = Parse(await JsonDocument.ParseAsync(stream, cancellationToken: ct));
            Log.Debug("Update", $"GET {url}: {(int)response.StatusCode}, {releases.Count} release(s), {watch.ElapsedMilliseconds} ms");
            if (releases.Count == 0)
                return new UpdateCheckResult(UpdateState.NoReleases, [], null, null);

            var allowPrerelease = currentVersion.Contains('-');
            var latest = releases.Where(r => allowPrerelease || !r.IsPrerelease)
                                 .OrderByDescending(r => r.Version, Comparer<string>.Create(CompareVersions))
                                 .FirstOrDefault();
            var state = latest is not null && CompareVersions(latest.Version, currentVersion) > 0 ? UpdateState.UpdateAvailable : UpdateState.UpToDate;
            Log.Info("Update", state == UpdateState.UpdateAvailable
                ? $"Update available: {latest!.Version} (running {currentVersion})"
                : $"Up to date ({currentVersion})");
            return new UpdateCheckResult(state, releases, state == UpdateState.UpdateAvailable ? latest : null, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            var reason = ex is TaskCanceledException && !ct.IsCancellationRequested ? "The server did not answer in time." : ex.Message;
            Log.Warning("Update", $"The update check failed ({url})", ex);
            return new UpdateCheckResult(UpdateState.Failed, [], null, reason);
        }
    }

    /// <summary>GitHub's release list: drafts are skipped, "v1.2.0" becomes "1.2.0"; newest first.</summary>
    public static IReadOnlyList<ReleaseInfo> Parse(JsonDocument json)
    {
        var list = new List<ReleaseInfo>();
        foreach (var r in json.RootElement.EnumerateArray())
        {
            if (Bool(r, "draft"))
                continue;
            var tag = Text(r, "tag_name").Trim();
            if (tag.Length == 0)
                continue;
            var version = tag.TrimStart('v', 'V');
            DateTimeOffset? published = DateTimeOffset.TryParse(Text(r, "published_at"), CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var p) ? p : null;
            var title = Text(r, "name");
            list.Add(new ReleaseInfo(version, title.Length > 0 ? title : tag, published, Text(r, "body").Replace("\r\n", "\n").Trim(),
                Text(r, "html_url") is { Length: > 0 } link ? link : null, Bool(r, "prerelease")));
        }
        return list.OrderByDescending(r => r.Version, Comparer<string>.Create(CompareVersions)).ToList();
    }

    private static string Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static bool Bool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    /// <summary>
    /// Compares "1.2.0", "1.2.0-beta", "1.2.0-beta.2": numbers part by part, then a prerelease is older than the
    /// release itself, prerelease labels part by part (numbers as numbers).
    /// </summary>
    public static int CompareVersions(string a, string b)
    {
        var (coreA, preA) = Split(a);
        var (coreB, preB) = Split(b);
        var numbersA = coreA.Split('.');
        var numbersB = coreB.Split('.');
        for (var i = 0; i < Math.Max(numbersA.Length, numbersB.Length); i++)
        {
            var x = i < numbersA.Length && int.TryParse(numbersA[i], out var na) ? na : 0;
            var y = i < numbersB.Length && int.TryParse(numbersB[i], out var nb) ? nb : 0;
            if (x != y)
                return x.CompareTo(y);
        }
        if (preA is null || preB is null)
            return preA is null ? (preB is null ? 0 : 1) : -1;

        var partsA = preA.Split('.');
        var partsB = preB.Split('.');
        for (var i = 0; i < Math.Max(partsA.Length, partsB.Length); i++)
        {
            if (i >= partsA.Length) return -1;
            if (i >= partsB.Length) return 1;
            var result = int.TryParse(partsA[i], out var x) && int.TryParse(partsB[i], out var y)
                ? x.CompareTo(y)
                : string.Compare(partsA[i], partsB[i], StringComparison.OrdinalIgnoreCase);
            if (result != 0)
                return result;
        }
        return 0;
    }

    private static (string Core, string? Prerelease) Split(string version)
    {
        var v = version.Trim().TrimStart('v', 'V').Split('+')[0];
        var dash = v.IndexOf('-');
        return dash < 0 ? (v, null) : (v[..dash], v[(dash + 1)..]);
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        // GitHub requires a user agent; a generic one, nothing about the user.
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("KokiriSaveManager", AppInfo.Version));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }
}
