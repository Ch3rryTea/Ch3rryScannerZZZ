using System.Globalization;
using System.Text.Json;

namespace ZzzScanner.Core;

public static class VersionComparer
{
    public static bool IsNewerVersion(string? remoteTag, string? localVersion)
    {
        if (string.IsNullOrWhiteSpace(remoteTag))
        {
            return false;
        }

        string remoteClean = remoteTag.Trim().TrimStart('v', 'V');
        string localClean = (localVersion ?? string.Empty).Trim().TrimStart('v', 'V');

        if (Version.TryParse(remoteClean, out Version? remoteVer) &&
            Version.TryParse(localClean, out Version? localVer))
        {
            var normalizedRemote = new Version(
                remoteVer.Major,
                remoteVer.Minor,
                Math.Max(0, remoteVer.Build),
                Math.Max(0, remoteVer.Revision));
            var normalizedLocal = new Version(
                localVer.Major,
                localVer.Minor,
                Math.Max(0, localVer.Build),
                Math.Max(0, localVer.Revision));
            return normalizedRemote > normalizedLocal;
        }

        return !string.Equals(remoteClean, localClean, StringComparison.OrdinalIgnoreCase);
    }
}

public sealed record UpdateCheckOptions(
    string CurrentProgramVersion,
    string CurrentDataVersion,
    bool CheckProgramUpdates,
    bool CheckDataUpdates,
    bool IsManual,
    string IgnoredProgramVersion = "",
    string IgnoredDataVersion = "",
    string LastUpdateCheckDate = "",
    DateOnly? TodayUtc = null,
    Uri? ReleasesApiUri = null,
    Uri? DataFileUri = null);

public sealed record ProgramUpdateInfo(string TagName, string ReleaseNotes, Uri ReleasePageUri);

public sealed record DataUpdateInfo(string DataVersion, string RawJson);

public sealed record UpdateCheckResult(
    bool SkippedByDailyThrottle,
    string CheckedDateUtc,
    ProgramUpdateInfo? ProgramUpdate,
    DataUpdateInfo? DataUpdate,
    IReadOnlyList<string> Warnings)
{
    public bool HasAnyUpdate => ProgramUpdate is not null || DataUpdate is not null;
}

public sealed class GitHubUpdateChecker
{
    private const string TrustedReleaseHost = "github.com";
    private const string TrustedReleasePathPrefix = "/Ch3rryTea/Ch3rryScannerZZZ/releases/";

    public static readonly Uri DefaultReleasesApiUri =
        new("https://api.github.com/repos/Ch3rryTea/Ch3rryScannerZZZ/releases");

    public static readonly Uri DefaultLatestReleasePageUri =
        new("https://github.com/Ch3rryTea/Ch3rryScannerZZZ/releases/latest");

    public static readonly Uri DefaultDataFileUri =
        new("https://raw.githubusercontent.com/Ch3rryTea/Ch3rryScannerZZZ/main/assets/ArtifactInfo.json");

    private readonly HttpClient _httpClient;

    public GitHubUpdateChecker(HttpClient httpClient)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        _httpClient = httpClient;
    }

    public static bool IsTrustedReleasePageUri(Uri? uri) =>
        uri is not null &&
        uri.IsAbsoluteUri &&
        string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(uri.Host, TrustedReleaseHost, StringComparison.OrdinalIgnoreCase) &&
        uri.AbsolutePath.StartsWith(TrustedReleasePathPrefix, StringComparison.OrdinalIgnoreCase);

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(
        UpdateCheckOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        DateOnly today = options.TodayUtc ?? DateOnly.FromDateTime(DateTime.UtcNow);
        string todayString = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        if (!options.IsManual &&
            string.Equals(todayString, options.LastUpdateCheckDate, StringComparison.Ordinal))
        {
            return new UpdateCheckResult(
                SkippedByDailyThrottle: true,
                CheckedDateUtc: todayString,
                ProgramUpdate: null,
                DataUpdate: null,
                Warnings: []);
        }

        var warnings = new List<string>();
        ProgramUpdateInfo? programUpdate = null;
        DataUpdateInfo? dataUpdate = null;

        if (options.IsManual || options.CheckProgramUpdates)
        {
            Uri releasesUri = options.ReleasesApiUri ?? DefaultReleasesApiUri;
            programUpdate = await CheckProgramReleaseAsync(
                releasesUri,
                options,
                warnings,
                cancellationToken).ConfigureAwait(false);
        }

        if (options.IsManual || options.CheckDataUpdates)
        {
            Uri dataUri = options.DataFileUri ?? DefaultDataFileUri;
            dataUpdate = await CheckDataFileAsync(
                dataUri,
                options,
                warnings,
                cancellationToken).ConfigureAwait(false);
        }

        return new UpdateCheckResult(
            SkippedByDailyThrottle: false,
            CheckedDateUtc: todayString,
            ProgramUpdate: programUpdate,
            DataUpdate: dataUpdate,
            Warnings: warnings);
    }

    private async Task<ProgramUpdateInfo?> CheckProgramReleaseAsync(
        Uri releasesUri,
        UpdateCheckOptions options,
        List<string> warnings,
        CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await _httpClient
                .GetAsync(releasesUri, cancellationToken)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                warnings.Add($"Program update check returned HTTP {(int)response.StatusCode}.");
                return null;
            }

            string json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            using JsonDocument doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                warnings.Add("Program update check received unexpected JSON format.");
                return null;
            }

            foreach (JsonElement release in doc.RootElement.EnumerateArray())
            {
                if (release.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                bool isDraft = release.TryGetProperty("draft", out JsonElement draftEl) &&
                               draftEl.ValueKind == JsonValueKind.True;
                bool isPrerelease = release.TryGetProperty("prerelease", out JsonElement preEl) &&
                                    preEl.ValueKind == JsonValueKind.True;

                if (isDraft || isPrerelease)
                {
                    continue;
                }

                string tagName = release.TryGetProperty("tag_name", out JsonElement tagEl) &&
                                 tagEl.ValueKind == JsonValueKind.String
                    ? tagEl.GetString() ?? string.Empty
                    : string.Empty;

                if (string.IsNullOrWhiteSpace(tagName) ||
                    !VersionComparer.IsNewerVersion(tagName, options.CurrentProgramVersion))
                {
                    return null;
                }

                if (!options.IsManual &&
                    string.Equals(tagName, options.IgnoredProgramVersion, StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                string body = release.TryGetProperty("body", out JsonElement bodyEl) &&
                              bodyEl.ValueKind == JsonValueKind.String
                    ? bodyEl.GetString() ?? string.Empty
                    : string.Empty;

                Uri releasePage = DefaultLatestReleasePageUri;
                if (release.TryGetProperty("html_url", out JsonElement urlEl) &&
                    urlEl.ValueKind == JsonValueKind.String &&
                    Uri.TryCreate(urlEl.GetString(), UriKind.Absolute, out Uri? parsedUri) &&
                    IsTrustedReleasePageUri(parsedUri))
                {
                    releasePage = parsedUri;
                }

                return new ProgramUpdateInfo(tagName, body, releasePage);
            }
        }
        catch (HttpRequestException ex)
        {
            warnings.Add($"Program update check network error: {ex.Message}");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            warnings.Add("Program update check timed out.");
        }
        catch (JsonException ex)
        {
            warnings.Add($"Program update check JSON parse error: {ex.Message}");
        }

        return null;
    }

    private async Task<DataUpdateInfo?> CheckDataFileAsync(
        Uri dataUri,
        UpdateCheckOptions options,
        List<string> warnings,
        CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await _httpClient
                .GetAsync(dataUri, cancellationToken)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                warnings.Add($"Game data update check returned HTTP {(int)response.StatusCode}.");
                return null;
            }

            string rawJson = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            DiscCatalog parsedCatalog = DiscCatalog.LoadFromJson(rawJson);
            string remoteDataVersion = parsedCatalog.DataVersion;

            if (string.IsNullOrWhiteSpace(remoteDataVersion) ||
                !VersionComparer.IsNewerVersion(remoteDataVersion, options.CurrentDataVersion))
            {
                return null;
            }

            if (!options.IsManual &&
                string.Equals(remoteDataVersion, options.IgnoredDataVersion, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return new DataUpdateInfo(remoteDataVersion, rawJson);
        }
        catch (HttpRequestException ex)
        {
            warnings.Add($"Game data update check network error: {ex.Message}");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            warnings.Add("Game data update check timed out.");
        }
        catch (InvalidDataException ex)
        {
            warnings.Add($"Remote ArtifactInfo.json failed validation: {ex.Message}");
        }

        return null;
    }
}
