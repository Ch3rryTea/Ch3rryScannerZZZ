using System.Net;
using System.Text;
using Xunit;
using ZzzScanner.Core;

namespace ZzzScanner.Tests;

public sealed class GitHubUpdateCheckerTests
{
    private const string ValidArtifactInfoV35 = """
        {
          "DataVersion": "3.5",
          "Sets": [
            { "name": { "Woodpecker Electro": "WoodpeckerElectro" } }
          ],
          "DiscTiers": [
            {
              "rarity": "S",
              "data": {
                "Substats": [
                  { "name": { "HP": "hp" }, "step": 112 }
                ]
              }
            }
          ],
          "DiscSlots": [
            { "slot": 1, "data": { "MainStats": [ { "name": { "HP": "hp" } } ] } }
          ]
        }
        """;

    [Theory]
    [InlineData("v1.2.0", "1.1.9", true)]
    [InlineData("V2.0", "1.9.9", true)]
    [InlineData("1.0.0", "1.0", false)]
    [InlineData("v1.0.0", "v1.0.0", false)]
    [InlineData("1.0.0", "1.0.1", false)]
    [InlineData("", "1.0.0", false)]
    [InlineData("release-beta", "1.0.0", true)]
    public void IsNewerVersion_EvaluatesTagsCorrectly(string remoteTag, string localVersion, bool expected)
    {
        Assert.Equal(expected, VersionComparer.IsNewerVersion(remoteTag, localVersion));
    }

    [Fact]
    public async Task CheckForUpdatesAsync_SkipsDraftAndPrereleaseAndDetectsBothUpdates()
    {
        const string releasesJson = """
            [
              { "tag_name": "v2.0.0-draft", "draft": true, "prerelease": false, "body": "Draft" },
              { "tag_name": "v1.5.0-rc1", "draft": false, "prerelease": true, "body": "RC" },
              { "tag_name": "v1.4.0", "draft": false, "prerelease": false, "body": "Stable release", "html_url": "https://github.com/Ch3rryTea/Ch3rryScannerZZZ/releases/tag/v1.4.0" }
            ]
            """;

        using var handler = new MockHttpMessageHandler(req =>
            req.RequestUri == GitHubUpdateChecker.DefaultReleasesApiUri
                ? CreateResponse(HttpStatusCode.OK, releasesJson)
                : CreateResponse(HttpStatusCode.OK, ValidArtifactInfoV35));

        using var httpClient = new HttpClient(handler);
        var checker = new GitHubUpdateChecker(httpClient);

        UpdateCheckResult result = await checker.CheckForUpdatesAsync(new UpdateCheckOptions(
            CurrentProgramVersion: "1.0.0",
            CurrentDataVersion: "3.4",
            CheckProgramUpdates: true,
            CheckDataUpdates: true,
            IsManual: false,
            TodayUtc: new DateOnly(2026, 12, 25)));

        Assert.False(result.SkippedByDailyThrottle);
        Assert.True(result.HasAnyUpdate);
        Assert.NotNull(result.ProgramUpdate);
        Assert.Equal("v1.4.0", result.ProgramUpdate.TagName);
        Assert.Equal("Stable release", result.ProgramUpdate.ReleaseNotes);
        Assert.Equal(
            new Uri("https://github.com/Ch3rryTea/Ch3rryScannerZZZ/releases/tag/v1.4.0"),
            result.ProgramUpdate.ReleasePageUri);
        Assert.NotNull(result.DataUpdate);
        Assert.Equal("3.5", result.DataUpdate.DataVersion);
        Assert.Empty(result.Warnings);
    }

    [Theory]
    [InlineData("file:///C:/Windows/System32/cmd.exe")]
    [InlineData("http://github.com/Ch3rryTea/Ch3rryScannerZZZ/releases/tag/v1.4.0")]
    [InlineData("https://evil.example/Ch3rryTea/Ch3rryScannerZZZ/releases/tag/v1.4.0")]
    [InlineData("https://github.com/OtherOrg/OtherRepo/releases/tag/v1.4.0")]
    public async Task CheckForUpdatesAsync_UntrustedHtmlUrl_FallsBackToDefaultLatestReleasePage(string untrustedUrl)
    {
        string releasesJson = $$"""
            [
              { "tag_name": "v1.4.0", "draft": false, "prerelease": false, "body": "Notes", "html_url": "{{untrustedUrl}}" }
            ]
            """;

        using var handler = new MockHttpMessageHandler(_ => CreateResponse(HttpStatusCode.OK, releasesJson));
        using var httpClient = new HttpClient(handler);
        var checker = new GitHubUpdateChecker(httpClient);

        UpdateCheckResult result = await checker.CheckForUpdatesAsync(new UpdateCheckOptions(
            CurrentProgramVersion: "1.0.0",
            CurrentDataVersion: "3.5",
            CheckProgramUpdates: true,
            CheckDataUpdates: false,
            IsManual: false,
            TodayUtc: new DateOnly(2026, 12, 25)));

        Assert.NotNull(result.ProgramUpdate);
        Assert.Equal(GitHubUpdateChecker.DefaultLatestReleasePageUri, result.ProgramUpdate.ReleasePageUri);
    }

    [Fact]
    public async Task CheckForUpdatesAsync_OlderRemoteDataVersion_DoesNotOfferDowngrade()
    {
        using var handler = new MockHttpMessageHandler(_ => CreateResponse(HttpStatusCode.OK, ValidArtifactInfoV35));
        using var httpClient = new HttpClient(handler);
        var checker = new GitHubUpdateChecker(httpClient);

        UpdateCheckResult result = await checker.CheckForUpdatesAsync(new UpdateCheckOptions(
            CurrentProgramVersion: "1.0.0",
            CurrentDataVersion: "3.6",
            CheckProgramUpdates: false,
            CheckDataUpdates: true,
            IsManual: false,
            TodayUtc: new DateOnly(2026, 12, 25)));

        Assert.Null(result.DataUpdate);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public async Task CheckForUpdatesAsync_RespectsDailyThrottleAndIgnoredVersionsOnAutoCheck()
    {
        int calls = 0;
        using var handler = new MockHttpMessageHandler(_ =>
        {
            calls++;
            return CreateResponse(HttpStatusCode.OK, "[]");
        });

        using var httpClient = new HttpClient(handler);
        var checker = new GitHubUpdateChecker(httpClient);

        UpdateCheckResult throttled = await checker.CheckForUpdatesAsync(new UpdateCheckOptions(
            CurrentProgramVersion: "1.0.0",
            CurrentDataVersion: "3.4",
            CheckProgramUpdates: true,
            CheckDataUpdates: true,
            IsManual: false,
            LastUpdateCheckDate: "2026-12-25",
            TodayUtc: new DateOnly(2026, 12, 25)));

        Assert.True(throttled.SkippedByDailyThrottle);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task CheckForUpdatesAsync_FiltersIgnoredVersionsAutomaticallyButShowsManually()
    {
        const string releasesJson = """
            [
              { "tag_name": "v1.4.0", "draft": false, "prerelease": false, "body": "Notes" }
            ]
            """;

        using var handler = new MockHttpMessageHandler(req =>
            req.RequestUri == GitHubUpdateChecker.DefaultReleasesApiUri
                ? CreateResponse(HttpStatusCode.OK, releasesJson)
                : CreateResponse(HttpStatusCode.OK, ValidArtifactInfoV35));

        using var httpClient = new HttpClient(handler);
        var checker = new GitHubUpdateChecker(httpClient);

        UpdateCheckResult autoResult = await checker.CheckForUpdatesAsync(new UpdateCheckOptions(
            CurrentProgramVersion: "1.0.0",
            CurrentDataVersion: "3.4",
            CheckProgramUpdates: true,
            CheckDataUpdates: true,
            IsManual: false,
            IgnoredProgramVersion: "v1.4.0",
            IgnoredDataVersion: "3.5",
            TodayUtc: new DateOnly(2026, 12, 25)));

        Assert.False(autoResult.HasAnyUpdate);

        UpdateCheckResult manualResult = await checker.CheckForUpdatesAsync(new UpdateCheckOptions(
            CurrentProgramVersion: "1.0.0",
            CurrentDataVersion: "3.4",
            CheckProgramUpdates: false,
            CheckDataUpdates: false,
            IsManual: true,
            IgnoredProgramVersion: "v1.4.0",
            IgnoredDataVersion: "3.5",
            TodayUtc: new DateOnly(2026, 12, 25)));

        Assert.NotNull(manualResult.ProgramUpdate);
        Assert.NotNull(manualResult.DataUpdate);
    }

    [Fact]
    public async Task CheckForUpdatesAsync_HandlesHttpErrorsAndInvalidDataJsonGracefully()
    {
        using var handler = new MockHttpMessageHandler(req =>
            req.RequestUri == GitHubUpdateChecker.DefaultReleasesApiUri
                ? CreateResponse(HttpStatusCode.ServiceUnavailable, "unavailable")
                : CreateResponse(HttpStatusCode.OK, "{ not valid json"));

        using var httpClient = new HttpClient(handler);
        var checker = new GitHubUpdateChecker(httpClient);

        UpdateCheckResult result = await checker.CheckForUpdatesAsync(new UpdateCheckOptions(
            CurrentProgramVersion: "1.0.0",
            CurrentDataVersion: "3.4",
            CheckProgramUpdates: true,
            CheckDataUpdates: true,
            IsManual: true,
            TodayUtc: new DateOnly(2026, 12, 25)));

        Assert.False(result.HasAnyUpdate);
        Assert.Equal(2, result.Warnings.Count);
    }

    [Fact]
    public async Task CheckForUpdatesAsync_SchemaInvalidArtifactInfo_RecordsWarningWithoutThrowing()
    {
        const string schemaInvalidJson = """
            {
              "DataVersion": "3.9",
              "Sets": [ { "name": { "Woodpecker Electro": "WoodpeckerElectro" } } ],
              "DiscTiers": [
                { "rarity": "S", "data": { "Substats": [ { "name": { "HP": "hp" }, "step": "not-a-number" } ] } }
              ],
              "DiscSlots": [
                { "slot": "not-an-int", "data": { "MainStats": [ { "name": { "HP": "hp" } } ] } }
              ]
            }
            """;

        using var handler = new MockHttpMessageHandler(_ => CreateResponse(HttpStatusCode.OK, schemaInvalidJson));
        using var httpClient = new HttpClient(handler);
        var checker = new GitHubUpdateChecker(httpClient);

        UpdateCheckResult result = await checker.CheckForUpdatesAsync(new UpdateCheckOptions(
            CurrentProgramVersion: "1.0.0",
            CurrentDataVersion: "3.4",
            CheckProgramUpdates: false,
            CheckDataUpdates: true,
            IsManual: false,
            TodayUtc: new DateOnly(2026, 12, 25)));

        Assert.Null(result.DataUpdate);
        Assert.Single(result.Warnings);
        Assert.Contains("failed validation", result.Warnings[0], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CheckForUpdatesAsync_NetworkExceptionAndTimeout_RecordsWarningsWithoutThrowing()
    {
        using var handler = new MockHttpMessageHandler(req =>
            req.RequestUri == GitHubUpdateChecker.DefaultReleasesApiUri
                ? throw new HttpRequestException("offline")
                : throw new TaskCanceledException("timeout"));

        using var httpClient = new HttpClient(handler);
        var checker = new GitHubUpdateChecker(httpClient);

        UpdateCheckResult result = await checker.CheckForUpdatesAsync(new UpdateCheckOptions(
            CurrentProgramVersion: "1.0.0",
            CurrentDataVersion: "3.4",
            CheckProgramUpdates: true,
            CheckDataUpdates: true,
            IsManual: true,
            TodayUtc: new DateOnly(2026, 12, 25)));

        Assert.False(result.HasAnyUpdate);
        Assert.Equal(2, result.Warnings.Count);
        Assert.Contains(result.Warnings, w => w.Contains("network error", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Warnings, w => w.Contains("timed out", StringComparison.OrdinalIgnoreCase));
    }

    private static HttpResponseMessage CreateResponse(HttpStatusCode statusCode, string body) =>
        new(statusCode)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };

    private sealed class MockHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public MockHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) =>
            _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(_responder(request));
    }
}
