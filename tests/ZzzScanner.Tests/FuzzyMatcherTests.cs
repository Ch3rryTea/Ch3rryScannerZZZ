using Xunit;
using ZzzScanner.Core;

namespace ZzzScanner.Tests;

public sealed class FuzzyMatcherTests
{
    private static string GoldenPath(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "Golden", fileName);

    [Theory]
    [InlineData("CRIT Rate: +2.4%", "critrate24%")]
    [InlineData("Lv. 15/15", "lv15/15")]
    [InlineData("Branch & Blade Song [4]", "branch&bladesong[4]")]
    public void Normalize_StripsLegacyPunctuationAndLowercases(string input, string expected)
    {
        Assert.Equal(expected, FuzzyMatcher.Normalize(input));
    }

    [Fact]
    public void LevenshteinDistance_MatchesLegacyPunctuationInsensitivity()
    {
        Assert.Equal(0, FuzzyMatcher.LevenshteinDistance("CRIT Rate2.4%", "CRIT Rate: +2.4%"));
        Assert.Equal(1, FuzzyMatcher.LevenshteinDistance("The Sky Ablaze [2]", "The Sky Ab1aze [2]"));
        Assert.Equal(4, FuzzyMatcher.LevenshteinDistance("", "test"));
    }

    [Fact]
    public void FindClosestMatch_RecoversFromOcrNoiseOnGoldenCatalog()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));

        FuzzyMatchResult<DiscSetAndSlot> setMatch =
            FuzzyMatcher.FindClosestMatch("The Sky Ab1aze [2]", catalog.DiscSets);
        Assert.True(setMatch.Found);
        Assert.Equal("TheSkyAblaze", setMatch.Match!.Value.Key);
        Assert.Equal(2, setMatch.Match.Value.Slot);
        Assert.Equal(1, setMatch.Distance);

        FuzzyMatchResult<DiscSubStat> subMatch =
            FuzzyMatcher.FindClosestMatch("CRIT Rate +4.8%", catalog.SubstatsByRarity[DiscRarity.S]);
        Assert.True(subMatch.Found);
        Assert.Equal("crit_", subMatch.Match!.Value.Key);
        Assert.Equal(2, subMatch.Match.Value.Upgrades);
        Assert.Equal(0, subMatch.Distance);
    }

    [Fact]
    public void FindClosestMatch_EmptyCandidateList_ReturnsNotFound()
    {
        FuzzyMatchResult<DiscMainStat> result =
            FuzzyMatcher.FindClosestMatch("HP", Array.Empty<NormalizedCandidate<DiscMainStat>>());

        Assert.False(result.Found);
        Assert.Null(result.Match);
    }
}
