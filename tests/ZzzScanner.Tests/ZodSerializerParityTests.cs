using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;
using ZzzScanner.Core;

namespace ZzzScanner.Tests;

public sealed class ZodSerializerParityTests
{
    private static string GoldenPath(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "Golden", fileName);

    [Fact]
    public void RoundTrip_GoldenLegacyZodExport_PreservesExactParity()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));
        string legacyJson = File.ReadAllText(GoldenPath("legacy_zod_sample.json"));

        ZodImportResult imported = ZodSerializer.Deserialize(legacyJson, catalog);

        Assert.Empty(imported.Warnings);
        Assert.Equal(73, imported.Discs.Count);
        Assert.All(imported.Discs, d => Assert.True(DiscValidator.Validate(d).IsValid));

        ZodExportResult exported = ZodSerializer.Serialize(imported.Discs);
        Assert.Equal(73, exported.ExportedCount);
        Assert.Equal(0, exported.SkippedCount);

        JsonNode? expectedNode = JsonNode.Parse(legacyJson);
        JsonNode? actualNode = JsonNode.Parse(exported.Json);
        Assert.True(JsonNode.DeepEquals(expectedNode, actualNode));
    }

    [Fact]
    public void Serialize_WithLevelFilter_ReportsExactFilteredExportCount()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));
        string legacyJson = File.ReadAllText(GoldenPath("legacy_zod_sample.json"));
        ZodImportResult imported = ZodSerializer.Deserialize(legacyJson, catalog);

        var filter = new ZodExportFilter(MinLevel: 15, MaxLevel: 15, MinRarity: DiscRarity.S, MaxRarity: DiscRarity.S);
        ZodExportResult exported = ZodSerializer.Serialize(imported.Discs, filter);

        Assert.Equal(43, exported.ExportedCount);
        Assert.Equal(30, exported.SkippedCount);

        using JsonDocument doc = JsonDocument.Parse(exported.Json);
        Assert.Equal(43, doc.RootElement.GetProperty("discs").GetArrayLength());
    }

    [Fact]
    public void Deserialize_InvalidDiscEntries_ReportsExplicitWarningsInsteadOfSilentZero()
    {
        DiscCatalog catalog = DiscCatalog.LoadFromFile(GoldenPath("ArtifactInfo.json"));
        const string jsonWithInvalidDisc = """
            {
              "format": "ZOD",
              "version": 1,
              "source": "AdeptiScanner",
              "discs": [
                {
                  "setKey": "NonExistentSet",
                  "slotKey": "1",
                  "level": 15,
                  "rarity": "S",
                  "mainStatKey": "hp",
                  "substats": []
                }
              ]
            }
            """;

        ZodImportResult result = ZodSerializer.Deserialize(jsonWithInvalidDisc, catalog);

        Assert.Empty(result.Discs);
        Assert.Single(result.Warnings);
        Assert.Contains("NonExistentSet", result.Warnings[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Serialize_IncompleteOrInvalidDisc_SkipsAndIncrementsSkippedCount()
    {
        var incompleteDisc = new Disc(
            SetAndSlot: null,
            LevelAndRarity: new DiscLevelAndRarity("Lv. 15/15", 15, DiscRarity.S),
            MainStat: new DiscMainStat("HP", "hp"),
            Substats: Array.Empty<DiscSubStat>());

        ZodExportResult result = ZodSerializer.Serialize([incompleteDisc]);

        Assert.Equal(0, result.ExportedCount);
        Assert.Equal(1, result.SkippedCount);

        using JsonDocument doc = JsonDocument.Parse(result.Json);
        Assert.Equal(0, doc.RootElement.GetProperty("discs").GetArrayLength());
    }
}
