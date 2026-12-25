namespace ZzzScanner.Core;

public sealed record AppSettings(
    int FilterMinLevel = 0,
    int FilterMaxLevel = 15,
    DiscRarity FilterMinRarity = DiscRarity.S,
    DiscRarity FilterMaxRarity = DiscRarity.S,
    bool CaptureOnRead = true,
    bool SaveDebugImages = false,
    bool ProcessHandleInteractions = true,
    int ClickSleepWaitMs = 200,
    int ScrollSleepWaitMs = 500,
    int ScrollTestWaitMs = 100,
    int RecheckWaitMs = 300,
    bool? CheckDataUpdates = null,
    bool? CheckVersionUpdates = null,
    string IgnoredDataVersion = "",
    string IgnoredProgramVersion = "",
    string LastUpdateCheckDate = "")
{
    public AppSettings Normalized()
    {
        int minLevel = Math.Clamp(FilterMinLevel, 0, 15);
        int maxLevel = Math.Clamp(FilterMaxLevel, minLevel, 15);

        DiscRarity minRarity = Enum.IsDefined(FilterMinRarity) ? FilterMinRarity : DiscRarity.B;
        DiscRarity maxRarity = Enum.IsDefined(FilterMaxRarity) ? FilterMaxRarity : DiscRarity.S;
        if (maxRarity < minRarity)
        {
            maxRarity = minRarity;
        }

        return this with
        {
            FilterMinLevel = minLevel,
            FilterMaxLevel = maxLevel,
            FilterMinRarity = minRarity,
            FilterMaxRarity = maxRarity,
            ClickSleepWaitMs = Math.Clamp(ClickSleepWaitMs, 20, 5000),
            ScrollSleepWaitMs = Math.Clamp(ScrollSleepWaitMs, 50, 10000),
            ScrollTestWaitMs = Math.Clamp(ScrollTestWaitMs, 20, 5000),
            RecheckWaitMs = Math.Clamp(RecheckWaitMs, 50, 5000),
            IgnoredDataVersion = IgnoredDataVersion ?? string.Empty,
            IgnoredProgramVersion = IgnoredProgramVersion ?? string.Empty,
            LastUpdateCheckDate = LastUpdateCheckDate ?? string.Empty,
        };
    }

    public ZodExportFilter ToExportFilter() =>
        new(FilterMinLevel, FilterMaxLevel, FilterMinRarity, FilterMaxRarity);
}
