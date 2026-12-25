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
    private readonly IReadOnlyDictionary<(DiscRarity Tier, bool IsPercent), IReadOnlyList<NormalizedCandidate<SubstatNameCandidate>>> _substatNamesByRarityAndPercent;
    private readonly IReadOnlyDictionary<(DiscRarity Tier, string Key), IReadOnlyList<(double Value, DiscSubStat Substat)>> _substatRollsByKey;

    private DiscCatalog(
        string dataVersion,
        IReadOnlyList<NormalizedCandidate<DiscSetAndSlot>> discSets,
        IReadOnlyList<NormalizedCandidate<DiscLevelAndRarity>> discLevels,
        IReadOnlyDictionary<int, IReadOnlyList<NormalizedCandidate<DiscMainStat>>> mainStatsBySlot,
        IReadOnlyDictionary<DiscRarity, IReadOnlyList<NormalizedCandidate<DiscSubStat>>> substatsByRarity,
        IReadOnlyDictionary<(DiscRarity Tier, bool IsPercent), IReadOnlyList<NormalizedCandidate<SubstatNameCandidate>>> substatNamesByRarityAndPercent,
        IReadOnlyDictionary<(DiscRarity Tier, string Key), IReadOnlyList<(double Value, DiscSubStat Substat)>> substatRollsByKey)
    {
        DataVersion = dataVersion;
        DiscSets = discSets;
        DiscLevels = discLevels;
        MainStatsBySlot = mainStatsBySlot;
        SubstatsByRarity = substatsByRarity;
        _substatNamesByRarityAndPercent = substatNamesByRarityAndPercent;
        _substatRollsByKey = substatRollsByKey;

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
            (
                Dictionary<DiscRarity, IReadOnlyList<NormalizedCandidate<DiscSubStat>>> substats,
                Dictionary<(DiscRarity Tier, bool IsPercent), IReadOnlyList<NormalizedCandidate<SubstatNameCandidate>>> substatNames,
                Dictionary<(DiscRarity Tier, string Key), IReadOnlyList<(double Value, DiscSubStat Substat)>> substatRolls
            ) = ParseSubstats(root);

            return new DiscCatalog(dataVersion, sets, levels, mainStats, substats, substatNames, substatRolls);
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

    public bool TryMatchSubstat(DiscRarity rarity, string statNameRaw, string valueRaw, out DiscSubStat result)
    {
        result = default;
        if (string.IsNullOrWhiteSpace(statNameRaw) || string.IsNullOrWhiteSpace(valueRaw))
        {
            return false;
        }

        string trimmedValue = valueRaw.Trim();
        bool isPercent = trimmedValue.EndsWith('%');
        string numberPart = isPercent ? trimmedValue[..^1] : trimmedValue;
        if (numberPart.Length == 0 ||
            !double.TryParse(numberPart, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double parsedValue) ||
            !double.IsFinite(parsedValue) ||
            parsedValue <= 0)
        {
            return false;
        }

        string cleanedNameInput = StripTrailingRollBadge(statNameRaw.Trim());
        string normalizedNameInput = FuzzyMatcher.Normalize(cleanedNameInput);
        if (normalizedNameInput.Length == 0)
        {
            return false;
        }

        if (!_substatNamesByRarityAndPercent.TryGetValue(
                (rarity, isPercent),
                out IReadOnlyList<NormalizedCandidate<SubstatNameCandidate>>? nameCandidates))
        {
            return false;
        }

        FuzzyMatchResult<SubstatNameCandidate> nameMatch = FuzzyMatcher.FindClosestMatch(cleanedNameInput, nameCandidates);
        if (!nameMatch.Found)
        {
            return false;
        }

        string normalizedMatched = FuzzyMatcher.Normalize(nameMatch.MatchedText);
        int maxNameDistance = Math.Min(4, Math.Max(1, normalizedMatched.Length / 3));
        if (nameMatch.Distance > maxNameDistance)
        {
            return false;
        }

        if (!_substatRollsByKey.TryGetValue(
                (rarity, nameMatch.Match!.Value.Key),
                out IReadOnlyList<(double Value, DiscSubStat Substat)>? rolls))
        {
            return false;
        }

        for (int i = 0; i < rolls.Count; i++)
        {
            if (Math.Abs(rolls[i].Value - parsedValue) < 0.05d)
            {
                result = rolls[i].Substat;
                return true;
            }
        }

        return false;
    }

    private static string StripTrailingRollBadge(string statName)
    {
        if (statName.Length >= 3 &&
            statName[^2] == '+' &&
            statName[^1] is >= '1' and <= '5')
        {
            return statName[..^2].TrimEnd();
        }

        return statName;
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
        var seenKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonElement setEl in setsEl.EnumerateArray())
        {
            if (setEl.ValueKind != JsonValueKind.Object ||
                !setEl.TryGetProperty("name", out JsonElement nameObj) ||
                nameObj.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException("Each entry in 'Sets' must be an object containing a 'name' object.");
            }

            foreach (JsonProperty prop in nameObj.EnumerateObject())
            {
                string displayName = prop.Name;
                if (prop.Value.ValueKind != JsonValueKind.String)
                {
                    throw new InvalidDataException($"Set '{displayName}' must have a string key.");
                }

                string key = prop.Value.GetString()
                    ?? throw new InvalidDataException($"Set '{displayName}' has a null key.");

                if (!seenKeys.Add(key))
                {
                    throw new InvalidDataException($"Duplicate disc set key '{key}' in ArtifactInfo JSON.");
                }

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
            if (slotEl.ValueKind != JsonValueKind.Object ||
                !slotEl.TryGetProperty("slot", out JsonElement slotNumEl) ||
                slotNumEl.ValueKind != JsonValueKind.Number ||
                !slotNumEl.TryGetInt32(out int slotNum))
            {
                throw new InvalidDataException("Each entry in 'DiscSlots' must contain an integer 'slot'.");
            }

            if (!slotEl.TryGetProperty("data", out JsonElement dataEl) ||
                dataEl.ValueKind != JsonValueKind.Object ||
                !dataEl.TryGetProperty("MainStats", out JsonElement mainStatsEl) ||
                mainStatsEl.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException($"DiscSlots entry for slot {slotNum} is missing 'data.MainStats' array.");
            }

            var list = new List<NormalizedCandidate<DiscMainStat>>();
            foreach (JsonElement statEl in mainStatsEl.EnumerateArray())
            {
                if (statEl.ValueKind != JsonValueKind.Object ||
                    !statEl.TryGetProperty("name", out JsonElement nameObj) ||
                    nameObj.ValueKind != JsonValueKind.Object)
                {
                    throw new InvalidDataException($"Each MainStat entry in slot {slotNum} must contain a 'name' object.");
                }

                foreach (JsonProperty prop in nameObj.EnumerateObject())
                {
                    string displayName = prop.Name;
                    if (prop.Value.ValueKind != JsonValueKind.String)
                    {
                        throw new InvalidDataException($"MainStat '{displayName}' in slot {slotNum} must have a string key.");
                    }

                    string key = prop.Value.GetString()
                        ?? throw new InvalidDataException($"MainStat '{displayName}' in slot {slotNum} has a null key.");
                    var item = new DiscMainStat(displayName, key);
                    list.Add(new NormalizedCandidate<DiscMainStat>(item, FuzzyMatcher.Normalize(displayName)));

                    // In-game Slot 5 displays "PEN Ratio" while ArtifactInfo.json stores the short label "PEN" for key "pen_".
                    if (string.Equals(key, "pen_", StringComparison.OrdinalIgnoreCase) &&
                        !displayName.Contains("Ratio", StringComparison.OrdinalIgnoreCase))
                    {
                        const string fullPenRatioLabel = "PEN Ratio";
                        var penRatioItem = new DiscMainStat(fullPenRatioLabel, key);
                        list.Add(new NormalizedCandidate<DiscMainStat>(penRatioItem, FuzzyMatcher.Normalize(fullPenRatioLabel)));
                    }
                }
            }

            results[slotNum] = list;
        }

        return results;
    }

    private static (
        Dictionary<DiscRarity, IReadOnlyList<NormalizedCandidate<DiscSubStat>>> Substats,
        Dictionary<(DiscRarity Tier, bool IsPercent), IReadOnlyList<NormalizedCandidate<SubstatNameCandidate>>> Names,
        Dictionary<(DiscRarity Tier, string Key), IReadOnlyList<(double Value, DiscSubStat Substat)>> Rolls)
        ParseSubstats(JsonElement root)
    {
        if (!root.TryGetProperty("DiscTiers", out JsonElement tiersEl) || tiersEl.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("ArtifactInfo JSON is missing required 'DiscTiers' array.");
        }

        var results = new Dictionary<DiscRarity, IReadOnlyList<NormalizedCandidate<DiscSubStat>>>();
        var namesByRarityAndPercent = new Dictionary<(DiscRarity Tier, bool IsPercent), IReadOnlyList<NormalizedCandidate<SubstatNameCandidate>>>();
        var rollsByKey = new Dictionary<(DiscRarity Tier, string Key), IReadOnlyList<(double Value, DiscSubStat Substat)>>();
        foreach (JsonElement tierEl in tiersEl.EnumerateArray())
        {
            if (tierEl.ValueKind != JsonValueKind.Object ||
                !tierEl.TryGetProperty("rarity", out JsonElement rarityEl) ||
                rarityEl.ValueKind != JsonValueKind.String)
            {
                throw new InvalidDataException("Each DiscTiers entry must contain a string 'rarity'.");
            }

            string rarityText = rarityEl.GetString()
                ?? throw new InvalidDataException("DiscTiers entry is missing 'rarity'.");

            if (!Enum.TryParse(rarityText, ignoreCase: false, out DiscRarity rarity) || !Enum.IsDefined(rarity))
            {
                throw new InvalidDataException($"Unknown disc rarity '{rarityText}'.");
            }

            if (!tierEl.TryGetProperty("data", out JsonElement dataEl) ||
                dataEl.ValueKind != JsonValueKind.Object ||
                !dataEl.TryGetProperty("Substats", out JsonElement substatsEl) ||
                substatsEl.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException($"DiscTiers entry for rarity '{rarity}' is missing 'data.Substats' array.");
            }

            var list = new List<NormalizedCandidate<DiscSubStat>>();
            var percentNames = new List<NormalizedCandidate<SubstatNameCandidate>>();
            var flatNames = new List<NormalizedCandidate<SubstatNameCandidate>>();

            foreach (JsonElement substatEl in substatsEl.EnumerateArray())
            {
                if (substatEl.ValueKind != JsonValueKind.Object ||
                    !substatEl.TryGetProperty("step", out JsonElement stepEl) ||
                    stepEl.ValueKind != JsonValueKind.Number ||
                    !stepEl.TryGetDouble(out double step))
                {
                    throw new InvalidDataException($"Each Substat entry in tier '{rarity}' must contain a numeric 'step'.");
                }

                if (!substatEl.TryGetProperty("name", out JsonElement nameObj) ||
                    nameObj.ValueKind != JsonValueKind.Object)
                {
                    throw new InvalidDataException($"Each Substat entry in tier '{rarity}' must contain a 'name' object.");
                }

                foreach (JsonProperty prop in nameObj.EnumerateObject())
                {
                    string statName = prop.Name;
                    if (prop.Value.ValueKind != JsonValueKind.String)
                    {
                        throw new InvalidDataException($"Substat '{statName}' in tier {rarity} must have a string key.");
                    }

                    string statKey = prop.Value.GetString()
                        ?? throw new InvalidDataException($"Substat '{statName}' in tier {rarity} has a null key.");

                    bool isPercent = statName.Contains('%');
                    string displayBaseName = statName.Replace("%", string.Empty, StringComparison.Ordinal).Trim();
                    var nameCandidate = new NormalizedCandidate<SubstatNameCandidate>(
                        new SubstatNameCandidate(displayBaseName, statKey),
                        FuzzyMatcher.Normalize(displayBaseName));
                    (isPercent ? percentNames : flatNames).Add(nameCandidate);

                    var rolls = new List<(double Value, DiscSubStat Substat)>(6);
                    for (int upgrades = 1; upgrades <= 6; upgrades++)
                    {
                        double value = step * upgrades;
                        bool showDecimal = Math.Abs(Math.Round(value) - value) > 0.001;
                        string valueString = showDecimal
                            ? value.ToString("N1", FormattingCulture)
                            : value.ToString("N0", FormattingCulture);

                        string text = isPercent
                            ? $"{displayBaseName}{valueString}%"
                            : $"{displayBaseName}{valueString}";

                        var item = new DiscSubStat(text, statKey, upgrades);
                        list.Add(new NormalizedCandidate<DiscSubStat>(item, FuzzyMatcher.Normalize(text)));
                        rolls.Add((value, item));
                    }

                    rollsByKey[(rarity, statKey)] = rolls;
                }
            }

            results[rarity] = list;
            namesByRarityAndPercent[(rarity, true)] = percentNames;
            namesByRarityAndPercent[(rarity, false)] = flatNames;
        }

        return (results, namesByRarityAndPercent, rollsByKey);
    }

    private readonly record struct SubstatNameCandidate(string PlainText, string Key) : IParsableData;
}
