using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ZzzScanner.Core;

public sealed record ZodExportFilter(
    int MinLevel = 0,
    int MaxLevel = 15,
    DiscRarity MinRarity = DiscRarity.B,
    DiscRarity MaxRarity = DiscRarity.S)
{
    public bool Matches(Disc disc)
    {
        ArgumentNullException.ThrowIfNull(disc);

        if (!disc.LevelAndRarity.HasValue)
        {
            return false;
        }

        DiscLevelAndRarity info = disc.LevelAndRarity.Value;
        return info.Level >= MinLevel
            && info.Level <= MaxLevel
            && info.Tier >= MinRarity
            && info.Tier <= MaxRarity;
    }
}

public sealed record ZodExportResult(string Json, int ExportedCount, int SkippedCount);

public sealed record ZodImportResult(IReadOnlyList<Disc> Discs, IReadOnlyList<string> Warnings);

public static class ZodSerializer
{
    public const string FormatName = "ZOD";
    public const int FormatVersion = 1;
    public const string DefaultSource = "AdeptiScanner";

    public static ZodExportResult Serialize(
        IReadOnlyList<Disc> discs,
        ZodExportFilter? filter = null,
        string source = DefaultSource)
    {
        ArgumentNullException.ThrowIfNull(discs);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);

        ZodExportFilter activeFilter = filter ?? new ZodExportFilter();

        using var stream = new MemoryStream();
        var writerOptions = new JsonWriterOptions { Indented = true };

        int exportedCount = 0;
        int skippedCount = 0;

        using (var writer = new Utf8JsonWriter(stream, writerOptions))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("discs");

            for (int i = 0; i < discs.Count; i++)
            {
                Disc? disc = discs[i];
                if (disc is null || !DiscValidator.Validate(disc).IsValid || !activeFilter.Matches(disc))
                {
                    skippedCount++;
                    continue;
                }

                WriteDisc(writer, disc);
                exportedCount++;
            }

            writer.WriteEndArray();
            writer.WriteString("format", FormatName);
            writer.WriteNumber("version", FormatVersion);
            writer.WriteString("source", source);
            writer.WriteEndObject();
        }

        string json = Encoding.UTF8.GetString(stream.ToArray());
        return new ZodExportResult(json, exportedCount, skippedCount);
    }

    public static ZodImportResult Deserialize(string json, DiscCatalog catalog)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        ArgumentNullException.ThrowIfNull(catalog);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"ZOD JSON is malformed: {ex.Message}", ex);
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException("ZOD root JSON element must be an object.");
            }

            if (root.TryGetProperty("format", out JsonElement formatEl))
            {
                if (formatEl.ValueKind != JsonValueKind.String)
                {
                    throw new InvalidDataException(
                        $"Unsupported format value kind '{formatEl.ValueKind}'. Expected '{FormatName}'.");
                }

                string? formatValue = formatEl.GetString();
                if (!string.Equals(formatValue, FormatName, StringComparison.Ordinal))
                {
                    throw new InvalidDataException(
                        $"Unsupported format '{formatValue}'. Expected '{FormatName}'.");
                }
            }

            if (root.TryGetProperty("version", out JsonElement versionEl))
            {
                if (versionEl.ValueKind != JsonValueKind.Number || !versionEl.TryGetInt32(out int version))
                {
                    throw new InvalidDataException(
                        $"Unsupported ZOD version value '{versionEl}'. Expected integer version 1..{FormatVersion}.");
                }

                if (version <= 0 || version > FormatVersion)
                {
                    throw new InvalidDataException(
                        $"Unsupported ZOD format version {version}. Maximum supported version is {FormatVersion}.");
                }
            }

            if (!root.TryGetProperty("discs", out JsonElement discsEl) || discsEl.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException("ZOD JSON is missing required 'discs' array.");
            }

            var discs = new List<Disc>();
            var warnings = new List<string>();
            int index = 0;

            foreach (JsonElement discEl in discsEl.EnumerateArray())
            {
                if (TryParseDisc(discEl, catalog, index, out Disc? disc, out string? error))
                {
                    discs.Add(disc);
                }
                else
                {
                    warnings.Add(error);
                }

                index++;
            }

            return new ZodImportResult(discs, warnings);
        }
    }

    private static void WriteDisc(Utf8JsonWriter writer, Disc disc)
    {
        writer.WriteStartObject();

        if (disc.SetAndSlot.HasValue)
        {
            writer.WriteString("setKey", disc.SetAndSlot.Value.Key);
            writer.WriteString("slotKey", disc.SetAndSlot.Value.Slot.ToString(CultureInfo.InvariantCulture));
        }

        if (disc.LevelAndRarity.HasValue)
        {
            writer.WriteNumber("level", disc.LevelAndRarity.Value.Level);
            writer.WriteString("rarity", disc.LevelAndRarity.Value.Tier.ToString());
        }

        if (disc.MainStat.HasValue)
        {
            writer.WriteString("mainStatKey", disc.MainStat.Value.Key);
        }

        writer.WriteStartArray("substats");
        for (int i = 0; i < disc.Substats.Count; i++)
        {
            DiscSubStat sub = disc.Substats[i];
            writer.WriteStartObject();
            writer.WriteString("key", sub.Key);
            writer.WriteNumber("upgrades", sub.Upgrades);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static bool TryParseDisc(
        JsonElement discEl,
        DiscCatalog catalog,
        int index,
        [NotNullWhen(true)] out Disc? disc,
        [NotNullWhen(false)] out string? error)
    {
        disc = null;
        error = null;

        if (discEl.ValueKind != JsonValueKind.Object)
        {
            error = $"Disc[{index}]: entry is not a JSON object.";
            return false;
        }

        if (!discEl.TryGetProperty("setKey", out JsonElement setKeyEl) ||
            setKeyEl.ValueKind != JsonValueKind.String ||
            !discEl.TryGetProperty("slotKey", out JsonElement slotKeyEl) ||
            slotKeyEl.ValueKind != JsonValueKind.String ||
            !int.TryParse(slotKeyEl.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int slot))
        {
            error = $"Disc[{index}]: missing or invalid 'setKey'/'slotKey'.";
            return false;
        }

        string setKey = setKeyEl.GetString()!;
        if (!catalog.TryFindSetAndSlot(setKey, slot, out DiscSetAndSlot setAndSlot))
        {
            error = $"Disc[{index}]: unknown set '{setKey}' or slot '{slot}'.";
            return false;
        }

        if (!discEl.TryGetProperty("level", out JsonElement levelEl) ||
            !levelEl.TryGetInt32(out int level) ||
            !discEl.TryGetProperty("rarity", out JsonElement rarityEl) ||
            rarityEl.ValueKind != JsonValueKind.String ||
            !Enum.TryParse(rarityEl.GetString(), ignoreCase: false, out DiscRarity rarity) ||
            !Enum.IsDefined(rarity))
        {
            error = $"Disc[{index}]: missing or invalid 'level'/'rarity'.";
            return false;
        }

        if (!catalog.TryFindLevelAndRarity(level, rarity, out DiscLevelAndRarity levelAndRarity))
        {
            error = $"Disc[{index}]: invalid level {level} for rarity {rarity}.";
            return false;
        }

        if (!discEl.TryGetProperty("mainStatKey", out JsonElement mainKeyEl) ||
            mainKeyEl.ValueKind != JsonValueKind.String)
        {
            error = $"Disc[{index}]: missing or invalid 'mainStatKey'.";
            return false;
        }

        string mainStatKey = mainKeyEl.GetString()!;
        if (!catalog.TryFindMainStat(slot, mainStatKey, out DiscMainStat mainStat))
        {
            error = $"Disc[{index}]: main stat '{mainStatKey}' is not valid for slot {slot}.";
            return false;
        }

        if (!discEl.TryGetProperty("substats", out JsonElement substatsEl) ||
            substatsEl.ValueKind != JsonValueKind.Array)
        {
            error = $"Disc[{index}]: missing 'substats' array.";
            return false;
        }

        var substats = new List<DiscSubStat>();
        foreach (JsonElement subEl in substatsEl.EnumerateArray())
        {
            if (subEl.ValueKind != JsonValueKind.Object ||
                !subEl.TryGetProperty("key", out JsonElement subKeyEl) ||
                subKeyEl.ValueKind != JsonValueKind.String ||
                !subEl.TryGetProperty("upgrades", out JsonElement upgradesEl) ||
                !upgradesEl.TryGetInt32(out int upgrades))
            {
                error = $"Disc[{index}]: malformed substat entry.";
                return false;
            }

            string subKey = subKeyEl.GetString()!;
            if (!catalog.TryFindSubstat(rarity, subKey, upgrades, out DiscSubStat substat))
            {
                error = $"Disc[{index}]: invalid substat '{subKey}' with {upgrades} upgrades for {rarity}-rank.";
                return false;
            }

            substats.Add(substat);
        }

        var candidate = new Disc(setAndSlot, levelAndRarity, mainStat, substats);
        DiscValidationResult validation = DiscValidator.Validate(candidate);
        if (!validation.IsValid)
        {
            error = $"Disc[{index}]: failed validation ({validation.Error}): {validation.Message}";
            return false;
        }

        disc = candidate;
        return true;
    }
}
