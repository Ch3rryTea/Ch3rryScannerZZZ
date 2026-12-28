using System.Reflection;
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
        Application.SetDefaultFont(new Font("Segoe UI", 9f, FontStyle.Regular));

        string baseDir = AppContext.BaseDirectory;
        string assetsDir = Path.Combine(baseDir, "assets");
        string catalogPath = Path.Combine(assetsDir, "ArtifactInfo.json");
        string tessdataDir = Path.Combine(assetsDir, "tessdata");
        string settingsPath = Path.Combine(baseDir, "settings.json");
        string resultsDir = Path.Combine(baseDir, "Scan_Results");
        string debugImagesDir = Path.Combine(baseDir, "DebugImages");
        string logsDir = Path.Combine(baseDir, "logs");

        FileLogger? logger = null;
        bool uiStarted = false;

        try
        {
            Directory.CreateDirectory(resultsDir);
            Directory.CreateDirectory(logsDir);
            logger = new FileLogger(logsDir);

            DiscCatalog catalog = DiscCatalog.LoadFromFile(catalogPath);
            var settingsStore = new SettingsStore(settingsPath);
            SettingsLoadResult settingsResult = settingsStore.Load();

            string appVersion = GetAppVersion();

            using var httpClient = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(10),
            };
            httpClient.DefaultRequestHeaders.UserAgent.ParseAdd($"Ch3rryScanner/{appVersion}");
            var updateChecker = new GitHubUpdateChecker(httpClient);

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
                updateChecker,
                logger,
                appVersion,
                catalogPath,
                tessdataDir,
                resultsDir,
                debugImagesDir);

            uiStarted = true;
            Application.Run(mainForm);
        }
        catch (FileNotFoundException ex)
        {
            logger?.Error(ex.Message);
            ShowStartupError("Required scanner asset is missing.", ex.Message);
        }
        catch (InvalidDataException ex)
        {
            logger?.Error(ex.Message);
            ShowStartupError("Scanner data file is invalid.", ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            logger?.Error(ex.Message);
            ShowStartupError(
                "Access denied while initializing scanner files. Move Ch3rryScanner to a writable folder or run as Administrator.",
                ex.Message);
        }
        catch (IOException ex)
        {
            logger?.Error(ex.Message);
            ShowStartupError("Failed to read or create scanner files.", ex.Message);
        }
        catch (Exception ex)
        {
            logger?.Error(ex.ToString());
            if (uiStarted)
            {
                ShowError("Ch3rryScanner — Application Error", "An unexpected error occurred while running Ch3rryScanner.", ex.Message);
            }
            else
            {
                ShowStartupError("An unexpected error occurred during startup.", ex.Message);
            }
        }
    }

    private static string GetAppVersion()
    {
        Version? version = Assembly.GetExecutingAssembly().GetName().Version;
        return version is not null ? $"{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}" : "1.1.0";
    }

    private static void ShowStartupError(string heading, string details) =>
        ShowError("Ch3rryScanner — Startup Error", heading, details);

    private static void ShowError(string title, string heading, string details)
    {
        MessageBox.Show(
            $"{heading}{Environment.NewLine}{Environment.NewLine}{details}",
            title,
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }
}
