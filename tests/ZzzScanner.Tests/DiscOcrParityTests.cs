using System.Drawing;
using System.Text.Json.Nodes;
using Xunit;
using ZzzScanner.Core;
using ZzzScanner.Vision;

namespace ZzzScanner.Tests;

public sealed class DiscOcrParityTests
{
    private static string GoldenPath(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "Golden", fileName);

    private static string ScreenshotPath(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "Golden", "screenshots", fileName);

    private static string TessdataPath =>
        Path.Combine(AppContext.BaseDirectory, "assets", "tessdata");

    [Fact]
    public void ScanDiscCard_BloodwingNocturneSlot1_MatchesGoldenZodEntry0()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));
        using var ocr = new TesseractDiscOcr(TessdataPath, catalog);
        var pipeline = new DiscOcrPipeline(ocr);

        using var bitmap = new Bitmap(ScreenshotPath("bloodwing_nocturne_s15_slot1.png"));
        DiscScanResult result = pipeline.ScanDiscCard(bitmap);

        Assert.True(result.IsSuccess, string.Join(" | ", result.Diagnostics));
        Assert.NotNull(result.Disc);
        Assert.Equal("BloodwingNocturne", result.Disc.SetAndSlot!.Value.Key);
        Assert.Equal(1, result.Disc.SetAndSlot.Value.Slot);
        Assert.Equal(15, result.Disc.LevelAndRarity!.Value.Level);
        Assert.Equal(DiscRarity.S, result.Disc.LevelAndRarity.Value.Tier);
        Assert.Equal("hp", result.Disc.MainStat!.Value.Key);
        Assert.Equal(
            [("crit_dmg_", 1), ("crit_", 2), ("anomProf", 3), ("atk", 2)],
            result.Disc.Substats.Select(s => (s.Key, s.Upgrades)).ToArray());

        JsonNode? legacyRoot = JsonNode.Parse(File.ReadAllText(GoldenPath("legacy_zod_sample.json")));
        JsonNode? expectedDiscNode = legacyRoot!["discs"]![0];

        ZodExportResult exported = ZodSerializer.Serialize([result.Disc]);
        JsonNode? actualDiscNode = JsonNode.Parse(exported.Json)!["discs"]![0];
        Assert.True(JsonNode.DeepEquals(expectedDiscNode, actualDiscNode));
    }

    [Fact]
    public void ScanDiscCard_WutheringSalonSlot1_MatchesGoldenZodLastEntry()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));
        using var ocr = new TesseractDiscOcr(TessdataPath, catalog);
        var pipeline = new DiscOcrPipeline(ocr);

        using var bitmap = new Bitmap(ScreenshotPath("wuthering_salon_s00_slot1.png"));
        DiscScanResult result = pipeline.ScanDiscCard(bitmap);

        Assert.True(result.IsSuccess, string.Join(" | ", result.Diagnostics));
        Assert.NotNull(result.Disc);
        Assert.Equal("WutheringSalon", result.Disc.SetAndSlot!.Value.Key);
        Assert.Equal(1, result.Disc.SetAndSlot.Value.Slot);
        Assert.Equal(0, result.Disc.LevelAndRarity!.Value.Level);
        Assert.Equal(DiscRarity.S, result.Disc.LevelAndRarity.Value.Tier);
        Assert.Equal("hp", result.Disc.MainStat!.Value.Key);
        Assert.Equal(
            [("anomProf", 1), ("def_", 1), ("def", 1), ("atk_", 1)],
            result.Disc.Substats.Select(s => (s.Key, s.Upgrades)).ToArray());

        JsonNode? legacyRoot = JsonNode.Parse(File.ReadAllText(GoldenPath("legacy_zod_sample.json")));
        JsonArray legacyDiscs = legacyRoot!["discs"]!.AsArray();
        JsonNode? expectedDiscNode = legacyDiscs[^1];

        ZodExportResult exported = ZodSerializer.Serialize([result.Disc]);
        JsonNode? actualDiscNode = JsonNode.Parse(exported.Json)!["discs"]![0];
        Assert.True(JsonNode.DeepEquals(expectedDiscNode, actualDiscNode));
    }

    [Fact]
    public void ScanDiscCard_ChaoticMetalSlot3_MatchesExpectedStats()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));
        using var ocr = new TesseractDiscOcr(TessdataPath, catalog);
        var pipeline = new DiscOcrPipeline(ocr);

        using var bitmap = new Bitmap(ScreenshotPath("chaotic_metal_s06_slot3.png"));
        DiscScanResult result = pipeline.ScanDiscCard(bitmap);

        Assert.True(result.IsSuccess, string.Join(" | ", result.Diagnostics));
        Assert.NotNull(result.Disc);
        Assert.Equal("ChaoticMetal", result.Disc.SetAndSlot!.Value.Key);
        Assert.Equal(3, result.Disc.SetAndSlot.Value.Slot);
        Assert.Equal(6, result.Disc.LevelAndRarity!.Value.Level);
        Assert.Equal(DiscRarity.S, result.Disc.LevelAndRarity.Value.Tier);
        Assert.Equal("def", result.Disc.MainStat!.Value.Key);
        Assert.Equal(
            [("atk_", 1), ("pen", 1), ("crit_", 2), ("crit_dmg_", 1)],
            result.Disc.Substats.Select(s => (s.Key, s.Upgrades)).ToArray());
    }

    [Fact]
    public void ScanDiscCard_NegativeDiscardBar_FailsCleanlyWithoutValidDisc()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));
        using var ocr = new TesseractDiscOcr(TessdataPath, catalog);
        var pipeline = new DiscOcrPipeline(ocr);

        using var bitmap = new Bitmap(ScreenshotPath("negative_discard_bar.png"));
        DiscScanResult result = pipeline.ScanDiscCard(bitmap);

        Assert.False(result.IsSuccess);
        Assert.Null(result.Disc);
        Assert.NotEmpty(result.Diagnostics);
    }

    [Fact]
    public void ScanDiscCard_KingOfTheSummitSlot5PenRatio_MatchesExpectedStats()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));
        using var ocr = new TesseractDiscOcr(TessdataPath, catalog);
        var pipeline = new DiscOcrPipeline(ocr);

        using var bitmap = new Bitmap(ScreenshotPath("king_of_the_summit_s15_slot5_pen_ratio.png"));
        DiscScanResult result = pipeline.ScanDiscCard(bitmap);

        Assert.True(result.IsSuccess, string.Join(" | ", result.Diagnostics));
        Assert.NotNull(result.Disc);
        Assert.Equal("KingOfTheSummit", result.Disc.SetAndSlot!.Value.Key);
        Assert.Equal(5, result.Disc.SetAndSlot.Value.Slot);
        Assert.Equal(15, result.Disc.LevelAndRarity!.Value.Level);
        Assert.Equal(DiscRarity.S, result.Disc.LevelAndRarity.Value.Tier);
        Assert.Equal("pen_", result.Disc.MainStat!.Value.Key);
        Assert.Equal(
            [("atk_", 1), ("crit_dmg_", 3), ("crit_", 3), ("anomProf", 2)],
            result.Disc.Substats.Select(s => (s.Key, s.Upgrades)).ToArray());
    }

    [Fact]
    public void ScanDiscCard_ChaoticMetalSlot5WrappedPenRatio_MatchesExpectedStats()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));
        using var ocr = new TesseractDiscOcr(TessdataPath, catalog);
        var pipeline = new DiscOcrPipeline(ocr);

        using var bitmap = new Bitmap(ScreenshotPath("chaotic_metal_s15_slot5_pen_ratio.png"));
        DiscScanResult result = pipeline.ScanDiscCard(bitmap);

        Assert.True(result.IsSuccess, string.Join(" | ", result.Diagnostics));
        Assert.NotNull(result.Disc);
        Assert.Equal("ChaoticMetal", result.Disc.SetAndSlot!.Value.Key);
        Assert.Equal(5, result.Disc.SetAndSlot.Value.Slot);
        Assert.Equal(15, result.Disc.LevelAndRarity!.Value.Level);
        Assert.Equal(DiscRarity.S, result.Disc.LevelAndRarity.Value.Tier);
        Assert.Equal("pen_", result.Disc.MainStat!.Value.Key);
        Assert.Equal(
            [("crit_dmg_", 1), ("atk_", 1), ("crit_", 5), ("anomProf", 1)],
            result.Disc.Substats.Select(s => (s.Key, s.Upgrades)).ToArray());
    }
}
