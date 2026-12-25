using ZzzScanner.Core;
using ZzzScanner.Platform.Windows;
using ZzzScanner.Vision;

namespace ZzzScanner.App;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        string baseDir = AppContext.BaseDirectory;
        string assetsDir = Path.Combine(baseDir, "assets");
        string catalogPath = Path.Combine(assetsDir, "ArtifactInfo.json");
        string tessdataDir = Path.Combine(assetsDir, "tessdata");
        string settingsPath = Path.Combine(baseDir, "settings.json");
        string resultsDir = Path.Combine(baseDir, "Scan_Results");
        string debugImagesDir = Path.Combine(baseDir, "DebugImages");
        string logsDir = Path.Combine(baseDir, "logs");

        Directory.CreateDirectory(resultsDir);
        Directory.CreateDirectory(logsDir);

        var logger = new FileLogger(logsDir);

        try
        {
            DiscCatalog catalog = DiscCatalog.LoadFromFile(catalogPath);
            var settingsStore = new SettingsStore(settingsPath);
            SettingsLoadResult settingsResult = settingsStore.Load();

            using var ocr = new TesseractDiscOcr(tessdataDir, catalog);
            var pipeline = new DiscOcrPipeline(ocr);
            var tracker = new GameWindowTracker
            {
                Enabled = settingsResult.Settings.ProcessHandleInteractions,
            };

            using var mainForm = new MainForm(
                catalog,
                pipeline,
                tracker,
                settingsStore,
                settingsResult,
                logger,
                tessdataDir,
                resultsDir,
                debugImagesDir);

            Application.Run(mainForm);
        }
        catch (FileNotFoundException ex)
        {
            logger.Error(ex.Message);
            ShowStartupError("Required scanner asset is missing.", ex.Message);
        }
        catch (InvalidDataException ex)
        {
            logger.Error(ex.Message);
            ShowStartupError("Scanner data file is invalid.", ex.Message);
        }
        catch (IOException ex)
        {
            logger.Error(ex.Message);
            ShowStartupError("Failed to read scanner files.", ex.Message);
        }
    }

    private static void ShowStartupError(string heading, string details)
    {
        MessageBox.Show(
            $"{heading}{Environment.NewLine}{Environment.NewLine}{details}",
            "Ch3rryScanner — Startup Error",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }
}
