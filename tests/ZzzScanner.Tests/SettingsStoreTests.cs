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
        Assert.Equal(0, result.Settings.FilterMinLevel);
        Assert.Equal(15, result.Settings.FilterMaxLevel);
        Assert.Equal(DiscRarity.S, result.Settings.FilterMinRarity);
        Assert.Equal(DiscRarity.S, result.Settings.FilterMaxRarity);
        Assert.False(result.Settings.CheckDataUpdates);
        Assert.False(result.Settings.CheckVersionUpdates);
    }

    [Fact]
    public void SaveAndLoad_RoundTripsAndClampsOutOfRangeValues()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"zzz_settings_rt_{Guid.NewGuid():N}.json");
        try
        {
            var store = new SettingsStore(tempPath);
            var raw = new AppSettings(
                FilterMinLevel: -5,
                FilterMaxLevel: 99,
                FilterMinRarity: DiscRarity.A,
                FilterMaxRarity: DiscRarity.B,
                CaptureOnRead: false,
                SaveDebugImages: true);

            store.Save(raw);
            SettingsLoadResult loaded = store.Load();

            Assert.Null(loaded.WarningMessage);
            Assert.Equal(0, loaded.Settings.FilterMinLevel);
            Assert.Equal(15, loaded.Settings.FilterMaxLevel);
            Assert.Equal(DiscRarity.A, loaded.Settings.FilterMinRarity);
            Assert.Equal(DiscRarity.A, loaded.Settings.FilterMaxRarity);
            Assert.False(loaded.Settings.CaptureOnRead);
            Assert.True(loaded.Settings.SaveDebugImages);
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
            Assert.Equal(15, loaded.Settings.FilterMaxLevel);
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
