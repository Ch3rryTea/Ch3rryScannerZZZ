namespace ZzzScanner.Core;

public sealed record AppSettings(
    bool SaveDebugImages = false,
    bool ProcessHandleInteractions = true,
    int ClickSleepWaitMs = 200,
    int ScrollSleepWaitMs = 500,
    int RecheckWaitMs = 300,
    bool CheckDataUpdates = false,
    bool CheckVersionUpdates = false,
    string IgnoredDataVersion = "",
    string IgnoredProgramVersion = "",
    string LastUpdateCheckDate = "")
{
    public AppSettings Normalized()
    {
        return this with
        {
            ClickSleepWaitMs = Math.Clamp(ClickSleepWaitMs, 20, 5000),
            ScrollSleepWaitMs = Math.Clamp(ScrollSleepWaitMs, 50, 10000),
            RecheckWaitMs = Math.Clamp(RecheckWaitMs, 50, 5000),
            IgnoredDataVersion = IgnoredDataVersion ?? string.Empty,
            IgnoredProgramVersion = IgnoredProgramVersion ?? string.Empty,
            LastUpdateCheckDate = LastUpdateCheckDate ?? string.Empty,
        };
    }
}
