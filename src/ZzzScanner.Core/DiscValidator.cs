namespace ZzzScanner.Core;

public enum DiscValidationError
{
    None = 0,
    MissingSetAndSlot,
    MissingLevelAndRarity,
    MissingMainStat,
    MissingSubstats,
    SubstatMatchesMainStat,
    DuplicateSubstatKey,
    InvalidUpgradeSum,
    InvalidSubstatCountForUpgrades,
}

public readonly record struct DiscValidationResult(
    bool IsValid,
    DiscValidationError Error,
    string? Message)
{
    public static DiscValidationResult Valid() => new(true, DiscValidationError.None, null);

    public static DiscValidationResult Invalid(DiscValidationError error, string message) =>
        new(false, error, message);
}

public static class DiscValidator
{
    public static DiscValidationResult Validate(Disc disc)
    {
        ArgumentNullException.ThrowIfNull(disc);

        if (!disc.SetAndSlot.HasValue)
        {
            return DiscValidationResult.Invalid(
                DiscValidationError.MissingSetAndSlot,
                "Disc is missing set and slot.");
        }

        if (!disc.LevelAndRarity.HasValue)
        {
            return DiscValidationResult.Invalid(
                DiscValidationError.MissingLevelAndRarity,
                "Disc is missing level and rarity.");
        }

        if (!disc.MainStat.HasValue)
        {
            return DiscValidationResult.Invalid(
                DiscValidationError.MissingMainStat,
                "Disc is missing main stat.");
        }

        if (disc.Substats.Count == 0)
        {
            return DiscValidationResult.Invalid(
                DiscValidationError.MissingSubstats,
                "Disc has no substats.");
        }

        string mainKey = disc.MainStat.Value.Key;
        var seenKeys = new HashSet<string>(disc.Substats.Count, StringComparer.Ordinal);
        int upgradeSum = 0;

        for (int i = 0; i < disc.Substats.Count; i++)
        {
            DiscSubStat sub = disc.Substats[i];
            if (string.Equals(sub.Key, mainKey, StringComparison.Ordinal))
            {
                return DiscValidationResult.Invalid(
                    DiscValidationError.SubstatMatchesMainStat,
                    $"Substat '{sub.Key}' cannot match main stat '{mainKey}'.");
            }

            if (!seenKeys.Add(sub.Key))
            {
                return DiscValidationResult.Invalid(
                    DiscValidationError.DuplicateSubstatKey,
                    $"Duplicate substat key '{sub.Key}'.");
            }

            upgradeSum += sub.Upgrades;
        }

        DiscLevelAndRarity levelInfo = disc.LevelAndRarity.Value;
        int tierMin = levelInfo.Tier switch
        {
            DiscRarity.S => 3,
            DiscRarity.A => 2,
            DiscRarity.B => 1,
            _ => throw new ArgumentOutOfRangeException(
                nameof(disc),
                levelInfo.Tier,
                "Unsupported disc rarity value."),
        };

        int tierMax = levelInfo.Tier switch
        {
            DiscRarity.S => 4,
            DiscRarity.A => 3,
            DiscRarity.B => 2,
            _ => throw new ArgumentOutOfRangeException(
                nameof(disc),
                levelInfo.Tier,
                "Unsupported disc rarity value."),
        };

        int levelUpgrades = levelInfo.Level / 3;
        int minUpgrades = tierMin + levelUpgrades;
        int maxUpgrades = tierMax + levelUpgrades;

        if (upgradeSum < minUpgrades || upgradeSum > maxUpgrades)
        {
            return DiscValidationResult.Invalid(
                DiscValidationError.InvalidUpgradeSum,
                $"Upgrade sum {upgradeSum} is outside [{minUpgrades}, {maxUpgrades}] for {levelInfo.Tier}-rank Lv.{levelInfo.Level}.");
        }

        if (disc.Substats.Count < 4 && upgradeSum != disc.Substats.Count)
        {
            return DiscValidationResult.Invalid(
                DiscValidationError.InvalidSubstatCountForUpgrades,
                $"Disc with {disc.Substats.Count} substats cannot have upgrade sum {upgradeSum}.");
        }

        return DiscValidationResult.Valid();
    }

    public static bool IsInvalid(Disc disc) => !Validate(disc).IsValid;
}
