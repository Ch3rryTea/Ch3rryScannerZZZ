using Xunit;
using ZzzScanner.Core;

namespace ZzzScanner.Tests;

public sealed class DiscCatalogTests
{
    private static string GoldenPath(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "Golden", fileName);

    [Fact]
    public void LoadFromFile_GoldenArtifactInfo_LoadsAllSetsLevelsMainStatsAndSubstats()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));

        Assert.Equal("3.4", catalog.DataVersion);
        Assert.Equal(32 * 6, catalog.DiscSets.Count);
        Assert.Equal(10 + 13 + 16, catalog.DiscLevels.Count);
        Assert.Equal(6, catalog.MainStatsBySlot.Count);
        Assert.Equal(3, catalog.SubstatsByRarity.Count);
        Assert.Equal(10 * 6, catalog.SubstatsByRarity[DiscRarity.S].Count);
        Assert.Equal(10 * 6, catalog.SubstatsByRarity[DiscRarity.A].Count);
        Assert.Equal(10 * 6, catalog.SubstatsByRarity[DiscRarity.B].Count);
    }

    [Fact]
    public void LoadFromFile_FormatsSetLevelAndSubstatTextWithLegacyParity()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));

        Assert.True(catalog.TryFindSetAndSlot("WoodpeckerElectro", 1, out DiscSetAndSlot setSlot));
        Assert.Equal("Woodpecker Electro [1]", setSlot.PlainText);

        Assert.True(catalog.TryFindLevelAndRarity(0, DiscRarity.B, out DiscLevelAndRarity bZero));
        Assert.Equal("Lv. 00/09", bZero.PlainText);

        Assert.True(catalog.TryFindLevelAndRarity(15, DiscRarity.S, out DiscLevelAndRarity sMax));
        Assert.Equal("Lv. 15/15", sMax.PlainText);

        Assert.True(catalog.TryFindSubstat(DiscRarity.S, "hp", 1, out DiscSubStat flatHp));
        Assert.Equal("HP112", flatHp.PlainText);

        Assert.True(catalog.TryFindSubstat(DiscRarity.S, "hp_", 1, out DiscSubStat pctHp));
        Assert.Equal("HP3%", pctHp.PlainText);

        Assert.True(catalog.TryFindSubstat(DiscRarity.S, "crit_", 1, out DiscSubStat critRate));
        Assert.Equal("CRIT Rate2.4%", critRate.PlainText);

        Assert.True(catalog.TryFindSubstat(DiscRarity.S, "crit_dmg_", 5, out DiscSubStat critDmg5));
        Assert.Equal("CRIT DMG24%", critDmg5.PlainText);
    }

    [Fact]
    public void LoadFromFile_MissingFile_ThrowsFileNotFoundException()
    {
        Assert.Throws<FileNotFoundException>(() => DiscCatalog.LoadFromFile(GoldenPath("DoesNotExist.json")));
    }

    [Fact]
    public void LoadFromJson_MalformedJson_ThrowsInvalidDataException()
    {
        Assert.Throws<InvalidDataException>(() => DiscCatalog.LoadFromJson("{ invalid json"));
    }
}
