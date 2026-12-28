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
    public void MainForm_AllControls_UseSegoeUiInWin32Gdi()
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
                "Controls with non-Segoe UI fonts:\n" + string.Join("\n", mismatches));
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
        IntPtr handle = control.Handle;
        IntPtr hfont = SendMessage(handle, 0x0031, IntPtr.Zero, IntPtr.Zero); // WM_GETFONT
        string gdiFace = hfont != IntPtr.Zero ? GetGdiTextFace(hfont) : "<null-hfont>";
        string managedFamily = control.Font.FontFamily.Name;

        bool managedOk = IsExpectedAppFont(managedFamily);
        bool gdiOk = gdiFace == "<null-hfont>" || IsExpectedAppFont(gdiFace);
        if (!managedOk || !gdiOk)
        {
            mismatches.Add($"{control.GetType().Name} '{control.Text}': Managed='{managedFamily}', Win32GDI='{gdiFace}'");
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

    private static string GetGdiTextFace(IntPtr hfont)
    {
        IntPtr hdc = CreateCompatibleDC(IntPtr.Zero);
        if (hdc == IntPtr.Zero)
        {
            return "<no-dc>";
        }

        try
        {
            IntPtr prev = SelectObject(hdc, hfont);
            try
            {
                char[] buffer = new char[256];
                int len = GetTextFace(hdc, buffer.Length, buffer);
                return len > 0 ? new string(buffer, 0, len - 1) : string.Empty;
            }
            finally
            {
                SelectObject(hdc, prev);
            }
        }
        finally
        {
            DeleteDC(hdc);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

    [System.Runtime.InteropServices.DllImport("gdi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int GetTextFace(IntPtr hdc, int nCount, [System.Runtime.InteropServices.Out] char[] lpFaceName);
}
