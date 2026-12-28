using Xunit;
using ZzzScanner.App;
using ZzzScanner.Core;
using ZzzScanner.Platform.Windows;
using ZzzScanner.Vision;

namespace ZzzScanner.Tests;

public sealed class MainFormDisposalTests
{
    private static string GoldenPath(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "Golden", fileName);

    private static string TessdataPath =>
        Path.Combine(AppContext.BaseDirectory, "assets", "tessdata");

    [Fact]
    public void MainForm_DoubleDispose_DoesNotThrowObjectDisposedException()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"Ch3rryScanner_DisposeTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string catalogPath = GoldenPath("ArtifactInfo.json");
            DiscCatalog catalog = DiscCatalog.LoadFromFile(catalogPath);
            using var ocr = new TesseractDiscOcr(TessdataPath, catalog);
            var pipeline = new DiscOcrPipeline(ocr);
            var tracker = new GameWindowTracker { Enabled = false };
            var settingsStore = new SettingsStore(Path.Combine(tempDir, "settings.json"));
            SettingsLoadResult settingsResult = settingsStore.Load();
            using var httpClient = new HttpClient();
            var updateChecker = new GitHubUpdateChecker(httpClient);
            var logger = new FileLogger(Path.Combine(tempDir, "logs"));

            var form = new MainForm(
                catalog,
                pipeline,
                tracker,
                settingsStore,
                settingsResult,
                updateChecker,
                logger,
                "1.0.0",
                catalogPath,
                TessdataPath,
                Path.Combine(tempDir, "Scan_Results"),
                Path.Combine(tempDir, "DebugImages"));

            // Simulates WinForms WM_CLOSE calling Dispose(true) followed by Program.cs 'using' calling Dispose() again.
            form.Dispose();
            Exception? secondDisposeEx = Record.Exception(() => form.Dispose());
            Assert.Null(secondDisposeEx);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void MainForm_AllControls_UseExpectedFonts()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"Ch3rryScanner_FontTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string catalogPath = GoldenPath("ArtifactInfo.json");
            DiscCatalog catalog = DiscCatalog.LoadFromFile(catalogPath);
            using var ocr = new TesseractDiscOcr(TessdataPath, catalog);
            var pipeline = new DiscOcrPipeline(ocr);
            var tracker = new GameWindowTracker { Enabled = false };
            var settingsStore = new SettingsStore(Path.Combine(tempDir, "settings.json"));
            SettingsLoadResult settingsResult = settingsStore.Load();
            using var httpClient = new HttpClient();
            var updateChecker = new GitHubUpdateChecker(httpClient);
            var logger = new FileLogger(Path.Combine(tempDir, "logs"));

            using var form = new MainForm(
                catalog,
                pipeline,
                tracker,
                settingsStore,
                settingsResult,
                updateChecker,
                logger,
                "1.1.1",
                catalogPath,
                TessdataPath,
                Path.Combine(tempDir, "Scan_Results"),
                Path.Combine(tempDir, "DebugImages"));

            var mismatches = new List<string>();
            InspectControlFonts(form, mismatches);

            Assert.True(
                mismatches.Count == 0,
                "Controls with unexpected fonts:\n" + string.Join("\n", mismatches));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private static void InspectControlFonts(System.Windows.Forms.Control control, List<string> mismatches)
    {
        string managedFamily = control.Font.FontFamily.Name;
        if (!IsExpectedAppFont(managedFamily))
        {
            mismatches.Add($"{control.GetType().Name} '{control.Text}': '{managedFamily}'");
        }

        foreach (System.Windows.Forms.Control child in control.Controls)
        {
            InspectControlFonts(child, mismatches);
        }
    }

    private static bool IsExpectedAppFont(string faceName) =>
        faceName.StartsWith("Segoe UI", StringComparison.Ordinal) ||
        faceName.StartsWith("Cascadia Mono", StringComparison.Ordinal) ||
        string.Equals(faceName, "Consolas", StringComparison.Ordinal);
}
