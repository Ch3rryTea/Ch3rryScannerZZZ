using System.Globalization;
using System.Text.Json;

namespace ZzzScanner.Core;

public sealed class DiscCatalog
{
    private static readonly CultureInfo FormattingCulture = CultureInfo.GetCultureInfo("en-GB");

    private readonly Dictionary<(string Key, int Slot), DiscSetAndSlot> _setSlotIndex;
    private readonly Dictionary<(int Level, DiscRarity Tier), DiscLevelAndRarity> _levelRarityIndex;
    private readonly Dictionary<(int Slot, string Key), DiscMainStat> _mainStatIndex;
    private readonly Dictionary<(DiscRarity Tier, string Key, int Upgrades), DiscSubStat> _substatIndex;

    private DiscCatalog(
        string dataVersion,
        IReadOnlyList<NormalizedCandidate<DiscSetAndSlot>> discSets,
        IReadOnlyList<NormalizedCandidate<DiscLevelAndRarity>> discLevels,
        IReadOnlyDictionary<int, IReadOnlyList<NormalizedCandidate<DiscMainStat>>> mainStatsBySlot,
        IReadOnlyDictionary<DiscRarity, IReadOnlyList<NormalizedCandidate<DiscSubStat>>> substatsByRarity)
    {
        DataVersion = dataVersion;
        DiscSets = discSets;
        DiscLevels = discLevels;
        MainStatsBySlot = mainStatsBySlot;
        SubstatsByRarity = substatsByRarity;

        _setSlotIndex = discSets.ToDictionary(c => (c.Item.Key, c.Item.Slot), c => c.Item);
        _levelRarityIndex = discLevels.ToDictionary(c => (c.Item.Level, c.Item.Tier), c => c.Item);

        _mainStatIndex = new Dictionary<(int Slot, string Key), DiscMainStat>();
        foreach (KeyValuePair<int, IReadOnlyList<NormalizedCandidate<DiscMainStat>>> entry in mainStatsBySlot)
        {
            foreach (NormalizedCandidate<DiscMainStat> candidate in entry.Value)
            {
                _mainStatIndex[(entry.Key, candidate.Item.Key)] = candidate.Item;
            }
        }

        _substatIndex = new Dictionary<(DiscRarity Tier, string Key, int Upgrades), DiscSubStat>();
        foreach (KeyValuePair<DiscRarity, IReadOnlyList<NormalizedCandidate<DiscSubStat>>> entry in substatsByRarity)
        {
            foreach (NormalizedCandidate<DiscSubStat> candidate in entry.Value)
            {
                _substatIndex[(entry.Key, candidate.Item.Key, candidate.Item.Upgrades)] = candidate.Item;
            }
        }
    }

    public string DataVersion { get; }

    public IReadOnlyList<NormalizedCandidate<DiscSetAndSlot>> DiscSets { get; }

    public IReadOnlyList<NormalizedCandidate<DiscLevelAndRarity>> DiscLevels { get; }

    public IReadOnlyDictionary<int, IReadOnlyList<NormalizedCandidate<DiscMainStat>>> MainStatsBySlot { get; }

    public IReadOnlyDictionary<DiscRarity, IReadOnlyList<NormalizedCandidate<DiscSubStat>>> SubstatsByRarity { get; }

    public static DiscCatalog LoadFromFile(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException($"Disc catalog file not found at '{filePath}'.", filePath);
        }

        string json = File.ReadAllText(filePath);
        return LoadFromJson(json);
    }

    public static DiscCatalog LoadFromJson(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"ArtifactInfo JSON is malformed: {ex.Message}", ex);
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException("ArtifactInfo root JSON element must be an object.");
            }

            string dataVersion = root.TryGetProperty(nameof(DataVersion), out JsonElement versionEl) &&
                                 versionEl.ValueKind == JsonValueKind.String
                ? versionEl.GetString() ?? "X.XX"
                : "X.XX";

            List<NormalizedCandidate<DiscLevelAndRarity>> levels = BuildLevels();
            List<NormalizedCandidate<DiscSetAndSlot>> sets = ParseSets(root);
            Dictionary<int, IReadOnlyList<NormalizedCandidate<DiscMainStat>>> mainStats = ParseMainStats(root);
            Dictionary<DiscRarity, IReadOnlyList<NormalizedCandidate<DiscSubStat>>> substats = ParseSubstats(root);

            return new DiscCatalog(dataVersion, sets, levels, mainStats, substats);
        }
    }

    public bool TryFindSetAndSlot(string setKey, int slot, out DiscSetAndSlot result)
    {
        ArgumentNullException.ThrowIfNull(setKey);
        return _setSlotIndex.TryGetValue((setKey, slot), out result);
    }

    public bool TryFindLevelAndRarity(int level, DiscRarity rarity, out DiscLevelAndRarity result)
    {
        return _levelRarityIndex.TryGetValue((level, rarity), out result);
    }

    public bool TryFindMainStat(int slot, string mainStatKey, out DiscMainStat result)
    {
        ArgumentNullException.ThrowIfNull(mainStatKey);
        return _mainStatIndex.TryGetValue((slot, mainStatKey), out result);
    }

    public bool TryFindSubstat(DiscRarity rarity, string substatKey, int upgrades, out DiscSubStat result)
    {
        ArgumentNullException.ThrowIfNull(substatKey);
        return _substatIndex.TryGetValue((rarity, substatKey, upgrades), out result);
    }

    private static List<NormalizedCandidate<DiscLevelAndRarity>> BuildLevels()
    {
        var levels = new List<NormalizedCandidate<DiscLevelAndRarity>>(10 + 13 + 16);

        AddTierLevels(levels, 9, DiscRarity.B);
        AddTierLevels(levels, 12, DiscRarity.A);
        AddTierLevels(levels, 15, DiscRarity.S);

        return levels;
    }

    private static void AddTierLevels(
        List<NormalizedCandidate<DiscLevelAndRarity>> target,
        int maxLevel,
        DiscRarity tier)
    {
        string maxFormatted = maxLevel.ToString("00", CultureInfo.InvariantCulture);
        for (int level = 0; level <= maxLevel; level++)
        {
            string text = $"Lv. {level.ToString("00", CultureInfo.InvariantCulture)}/{maxFormatted}";
            var item = new DiscLevelAndRarity(text, level, tier);
            target.Add(new NormalizedCandidate<DiscLevelAndRarity>(item, FuzzyMatcher.Normalize(text)));
        }
    }

    private static List<NormalizedCandidate<DiscSetAndSlot>> ParseSets(JsonElement root)
    {
        if (!root.TryGetProperty("Sets", out JsonElement setsEl) || setsEl.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("ArtifactInfo JSON is missing required 'Sets' array.");
        }

        var results = new List<NormalizedCandidate<DiscSetAndSlot>>();
        foreach (JsonElement setEl in setsEl.EnumerateArray())
        {
            if (!setEl.TryGetProperty("name", out JsonElement nameObj) || nameObj.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException("Each entry in 'Sets' must contain a 'name' object.");
            }

            foreach (JsonProperty prop in nameObj.EnumerateObject())
            {
                string displayName = prop.Name;
                string key = prop.Value.GetString()
                    ?? throw new InvalidDataException($"Set '{displayName}' has a null key.");

                for (int slot = 1; slot <= 6; slot++)
                {
                    string text = $"{displayName} [{slot.ToString(CultureInfo.InvariantCulture)}]";
                    var item = new DiscSetAndSlot(text, key, slot);
                    results.Add(new NormalizedCandidate<DiscSetAndSlot>(item, FuzzyMatcher.Normalize(text)));
                }
            }
        }

        return results;
    }

    private static Dictionary<int, IReadOnlyList<NormalizedCandidate<DiscMainStat>>> ParseMainStats(JsonElement root)
    {
        if (!root.TryGetProperty("DiscSlots", out JsonElement slotsEl) || slotsEl.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("ArtifactInfo JSON is missing required 'DiscSlots' array.");
        }

        var results = new Dictionary<int, IReadOnlyList<NormalizedCandidate<DiscMainStat>>>();
        foreach (JsonElement slotEl in slotsEl.EnumerateArray())
        {
            int slotNum = slotEl.GetProperty("slot").GetInt32();
            JsonElement dataEl = slotEl.GetProperty("data");
            JsonElement mainStatsEl = dataEl.GetProperty("MainStats");

            var list = new List<NormalizedCandidate<DiscMainStat>>();
            foreach (JsonElement statEl in mainStatsEl.EnumerateArray())
            {
                JsonElement nameObj = statEl.GetProperty("name");
                foreach (JsonProperty prop in nameObj.EnumerateObject())
                {
                    string displayName = prop.Name;
                    string key = prop.Value.GetString()
                        ?? throw new InvalidDataException($"MainStat '{displayName}' in slot {slotNum} has a null key.");
                    var item = new DiscMainStat(displayName, key);
                    list.Add(new NormalizedCandidate<DiscMainStat>(item, FuzzyMatcher.Normalize(displayName)));
                }
            }

            results[slotNum] = list;
        }

        return results;
    }

    private static Dictionary<DiscRarity, IReadOnlyList<NormalizedCandidate<DiscSubStat>>> ParseSubstats(JsonElement root)
    {
        if (!root.TryGetProperty("DiscTiers", out JsonElement tiersEl) || tiersEl.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("ArtifactInfo JSON is missing required 'DiscTiers' array.");
        }

        var results = new Dictionary<DiscRarity, IReadOnlyList<NormalizedCandidate<DiscSubStat>>>();
        foreach (JsonElement tierEl in tiersEl.EnumerateArray())
        {
            string rarityText = tierEl.GetProperty("rarity").GetString()
                ?? throw new InvalidDataException("DiscTiers entry is missing 'rarity'.");

            if (!Enum.TryParse(rarityText, ignoreCase: false, out DiscRarity rarity))
            {
                throw new InvalidDataException($"Unknown disc rarity '{rarityText}'.");
            }

            JsonElement substatsEl = tierEl.GetProperty("data").GetProperty("Substats");
            var list = new List<NormalizedCandidate<DiscSubStat>>();

            foreach (JsonElement substatEl in substatsEl.EnumerateArray())
            {
                double step = substatEl.GetProperty("step").GetDouble();
                JsonElement nameObj = substatEl.GetProperty("name");

                foreach (JsonProperty prop in nameObj.EnumerateObject())
                {
                    string statName = prop.Name;
                    string statKey = prop.Value.GetString()
                        ?? throw new InvalidDataException($"Substat '{statName}' in tier {rarity} has a null key.");

                    for (int upgrades = 1; upgrades <= 6; upgrades++)
                    {
                        double value = step * upgrades;
                        bool showDecimal = Math.Abs(Math.Round(value) - value) > 0.001;
                        string valueString = showDecimal
                            ? value.ToString("N1", FormattingCulture)
                            : value.ToString("N0", FormattingCulture);

                        string text = statName.Contains('%')
                            ? $"{statName.Replace("%", string.Empty, StringComparison.Ordinal)}{valueString}%"
                            : $"{statName}{valueString}";

                        var item = new DiscSubStat(text, statKey, upgrades);
                        list.Add(new NormalizedCandidate<DiscSubStat>(item, FuzzyMatcher.Normalize(text)));
                    }
                }
            }

            results[rarity] = list;
        }

        return results;
    }
}
