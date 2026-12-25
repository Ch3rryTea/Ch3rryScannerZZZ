using Xunit;
using ZzzScanner.Core;

namespace ZzzScanner.Tests;

public sealed class DiscValidatorTests
{
    private static readonly DiscSetAndSlot SampleSlot = new("Woodpecker Electro [1]", "WoodpeckerElectro", 1);
    private static readonly DiscMainStat SampleMain = new("HP", "hp");
    private static readonly string[] SubstatKeys = ["atk", "def", "crit_", "crit_dmg_"];

    [Theory]
    [InlineData(DiscRarity.S, 0, 3, new[] { 1, 1, 1 })]
    [InlineData(DiscRarity.S, 0, 4, new[] { 1, 1, 1, 1 })]
    [InlineData(DiscRarity.S, 15, 4, new[] { 2, 2, 2, 2 })]
    [InlineData(DiscRarity.S, 15, 4, new[] { 3, 2, 2, 2 })]
    [InlineData(DiscRarity.A, 0, 2, new[] { 1, 1 })]
    [InlineData(DiscRarity.A, 12, 4, new[] { 2, 2, 1, 1 })]
    [InlineData(DiscRarity.B, 0, 1, new[] { 1 })]
    [InlineData(DiscRarity.B, 9, 4, new[] { 2, 1, 1, 1 })]
    public void Validate_ValidDiscsAcrossAllRarities_ReturnsValid(
        DiscRarity rarity,
        int level,
        int subCount,
        int[] upgrades)
    {
        var subs = new List<DiscSubStat>(subCount);
        for (int i = 0; i < subCount; i++)
        {
            subs.Add(new DiscSubStat($"Sub{i}", SubstatKeys[i], upgrades[i]));
        }

        var disc = new Disc(
            SampleSlot,
            new DiscLevelAndRarity($"Lv. {level:00}/15", level, rarity),
            SampleMain,
            subs);

        DiscValidationResult result = DiscValidator.Validate(disc);
        Assert.True(result.IsValid, result.Message);
        Assert.Equal(DiscValidationError.None, result.Error);
    }

    [Fact]
    public void Validate_SubstatMatchesMainStat_ReturnsInvalid()
    {
        var disc = new Disc(
            SampleSlot,
            new DiscLevelAndRarity("Lv. 00/15", 0, DiscRarity.S),
            SampleMain,
            [
                new DiscSubStat("HP112", "hp", 1),
                new DiscSubStat("ATK19", "atk", 1),
                new DiscSubStat("DEF15", "def", 1),
            ]);

        DiscValidationResult result = DiscValidator.Validate(disc);
        Assert.False(result.IsValid);
        Assert.Equal(DiscValidationError.SubstatMatchesMainStat, result.Error);
    }

    [Fact]
    public void Validate_DuplicateSubstatKey_ReturnsInvalid()
    {
        var disc = new Disc(
            SampleSlot,
            new DiscLevelAndRarity("Lv. 00/15", 0, DiscRarity.S),
            SampleMain,
            [
                new DiscSubStat("ATK19", "atk", 1),
                new DiscSubStat("ATK19", "atk", 1),
                new DiscSubStat("DEF15", "def", 1),
            ]);

        DiscValidationResult result = DiscValidator.Validate(disc);
        Assert.False(result.IsValid);
        Assert.Equal(DiscValidationError.DuplicateSubstatKey, result.Error);
    }

    [Fact]
    public void Validate_FewerThanFourSubstatsWithUpgradedSubstat_ReturnsInvalid()
    {
        var disc = new Disc(
            SampleSlot,
            new DiscLevelAndRarity("Lv. 03/15", 3, DiscRarity.S),
            SampleMain,
            [
                new DiscSubStat("ATK38", "atk", 2),
                new DiscSubStat("DEF15", "def", 1),
                new DiscSubStat("PEN9", "pen", 1),
            ]);

        DiscValidationResult result = DiscValidator.Validate(disc);
        Assert.False(result.IsValid);
        Assert.Equal(DiscValidationError.InvalidSubstatCountForUpgrades, result.Error);
    }

    [Fact]
    public void Validate_UpgradeSumOutOfRange_ReturnsInvalid()
    {
        var disc = new Disc(
            SampleSlot,
            new DiscLevelAndRarity("Lv. 15/15", 15, DiscRarity.S),
            SampleMain,
            [
                new DiscSubStat("ATK", "atk", 5),
                new DiscSubStat("DEF", "def", 2),
                new DiscSubStat("PEN", "pen", 2),
                new DiscSubStat("CRIT", "crit_", 1),
            ]);

        DiscValidationResult result = DiscValidator.Validate(disc);
        Assert.False(result.IsValid);
        Assert.Equal(DiscValidationError.InvalidUpgradeSum, result.Error);
    }
}
