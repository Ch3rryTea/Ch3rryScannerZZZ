using System.Globalization;
using System.Text;

namespace ZzzScanner.Core;

public interface IParsableData
{
    string PlainText { get; }
}

public enum DiscRarity
{
    B = 0,
    A = 1,
    S = 2,
}

public readonly record struct DiscSetAndSlot(string PlainText, string Key, int Slot) : IParsableData;

public readonly record struct DiscLevelAndRarity(string PlainText, int Level, DiscRarity Tier) : IParsableData;

public readonly record struct DiscMainStat(string PlainText, string Key) : IParsableData;

public readonly record struct DiscSubStat(string PlainText, string Key, int Upgrades) : IParsableData;

public sealed record Disc(
    DiscSetAndSlot? SetAndSlot,
    DiscLevelAndRarity? LevelAndRarity,
    DiscMainStat? MainStat,
    IReadOnlyList<DiscSubStat> Substats)
{
    public override string ToString()
    {
        var sb = new StringBuilder();
        sb.Append("SetAndSlot: ").AppendLine(SetAndSlot?.ToString() ?? "Null-------");
        sb.AppendLine(LevelAndRarity?.ToString() ?? "Null-------");
        sb.Append("Main: ").AppendLine(MainStat?.ToString() ?? "Null-------");
        sb.Append("Subs: ").AppendLine(Substats.Count.ToString(CultureInfo.InvariantCulture));
        foreach (DiscSubStat sub in Substats)
        {
            sb.AppendLine(sub.ToString());
        }

        return sb.ToString();
    }
}
