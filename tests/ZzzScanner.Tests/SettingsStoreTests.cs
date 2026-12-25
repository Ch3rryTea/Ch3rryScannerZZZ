using Xunit;
using ZzzScanner.Core;

namespace ZzzScanner.Tests;

public sealed class SettingsStoreTests
{
    [Fact]
    public void Load_MissingFile_ReturnsDefaultsWithNoWarning()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"zzz_settings_missing_{Guid.NewGuid():N}.json");
        var store = new SettingsStore(tempPath);

        SettingsLoadResult result = store.Load();

        Assert.Null(result.WarningMessage);
        Assert.Equal(200, result.Settings.ClickSleepWaitMs);
        Assert.Equal(500, result.Settings.ScrollSleepWaitMs);
        Assert.Equal(300, result.Settings.RecheckWaitMs);
        Assert.True(result.Settings.ProcessHandleInteractions);
        Assert.False(result.Settings.SaveDebugImages);
        Assert.False(result.Settings.CheckDataUpdates);
        Assert.False(result.Settings.CheckVersionUpdates);
    }

    [Fact]
    public void SaveAndLoad_RoundTripsClampsAndLeavesNoTempFile()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"zzz_settings_rt_{Guid.NewGuid():N}.json");
        try
        {
            var store = new SettingsStore(tempPath);
            var raw = new AppSettings(
                SaveDebugImages: true,
                ProcessHandleInteractions: false,
                ClickSleepWaitMs: 1,
                ScrollSleepWaitMs: 99999,
                RecheckWaitMs: 5,
                CheckDataUpdates: true,
                CheckVersionUpdates: true);

            store.Save(raw);
            Assert.False(File.Exists(tempPath + ".tmp"));

            SettingsLoadResult loaded = store.Load();

            Assert.Null(loaded.WarningMessage);
            Assert.True(loaded.Settings.SaveDebugImages);
            Assert.False(loaded.Settings.ProcessHandleInteractions);
            Assert.Equal(20, loaded.Settings.ClickSleepWaitMs);
            Assert.Equal(10000, loaded.Settings.ScrollSleepWaitMs);
            Assert.Equal(50, loaded.Settings.RecheckWaitMs);
            Assert.True(loaded.Settings.CheckDataUpdates);
            Assert.True(loaded.Settings.CheckVersionUpdates);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    [Fact]
    public void Load_LegacyJsonWithRemovedFields_IgnoresUnknownProperties()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"zzz_settings_legacy_{Guid.NewGuid():N}.json");
        try
        {
            const string legacyJson = """
                {
                  "FilterMinLevel": 0,
                  "FilterMaxLevel": 15,
                  "FilterMinRarity": 2,
                  "FilterMaxRarity": 2,
                  "CaptureOnRead": true,
                  "ScrollTestWaitMs": 100,
                  "SaveDebugImages": true,
                  "ClickSleepWaitMs": 250
                }
                """;
            File.WriteAllText(tempPath, legacyJson);
            var store = new SettingsStore(tempPath);

            SettingsLoadResult loaded = store.Load();

            Assert.Null(loaded.WarningMessage);
            Assert.True(loaded.Settings.SaveDebugImages);
            Assert.Equal(250, loaded.Settings.ClickSleepWaitMs);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    [Fact]
    public void Load_CorruptJson_ReturnsDefaultsWithExplicitWarning()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"zzz_settings_corrupt_{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(tempPath, "{ broken json");
            var store = new SettingsStore(tempPath);

            SettingsLoadResult loaded = store.Load();

            Assert.NotNull(loaded.WarningMessage);
            Assert.Contains("Failed to parse", loaded.WarningMessage, StringComparison.Ordinal);
            Assert.Equal(200, loaded.Settings.ClickSleepWaitMs);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }
}
