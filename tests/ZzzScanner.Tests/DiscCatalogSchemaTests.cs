using Xunit;
using ZzzScanner.Core;

namespace ZzzScanner.Tests;

public sealed class DiscCatalogSchemaTests
{
    [Theory]
    [InlineData("""{"DataVersion":"3.5","Sets":[{"name":{"A":123}}],"DiscTiers":[],"DiscSlots":[]}""")]
    [InlineData("""{"DataVersion":"3.5","Sets":[],"DiscTiers":[],"DiscSlots":[{"slot":"one","data":{"MainStats":[]}}]}""")]
    [InlineData("""{"DataVersion":"3.5","Sets":[],"DiscTiers":[],"DiscSlots":[{"slot":1,"data":{}}]}""")]
    [InlineData("""{"DataVersion":"3.5","Sets":[],"DiscTiers":[{"rarity":99,"data":{"Substats":[]}}],"DiscSlots":[]}""")]
    [InlineData("""{"DataVersion":"3.5","Sets":[],"DiscTiers":[{"rarity":"S","data":{"Substats":[{"step":"bad","name":{"HP":"hp"}}]}}],"DiscSlots":[]}""")]
    public void LoadFromJson_SchemaInvalidCatalog_ThrowsInvalidDataException(string invalidJson)
    {
        Assert.Throws<InvalidDataException>(() => DiscCatalog.LoadFromJson(invalidJson));
    }

    [Fact]
    public void ZodDeserialize_NonStringFormatField_ThrowsInvalidDataException()
    {
        const string catalogJson = """
            {
              "DataVersion": "3.5",
              "Sets": [ { "name": { "Woodpecker Electro": "WoodpeckerElectro" } } ],
              "DiscTiers": [ { "rarity": "S", "data": { "Substats": [ { "name": { "HP": "hp" }, "step": 112 } ] } } ],
              "DiscSlots": [ { "slot": 1, "data": { "MainStats": [ { "name": { "HP": "hp" } } ] } } ]
            }
            """;

        DiscCatalog catalog = DiscCatalog.LoadFromJson(catalogJson);
        Assert.Throws<InvalidDataException>(() => ZodSerializer.Deserialize("""{"format": 123, "discs": []}""", catalog));
    }
}
