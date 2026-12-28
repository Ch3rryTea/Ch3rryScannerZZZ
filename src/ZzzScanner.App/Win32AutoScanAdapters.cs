using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using ZzzScanner.Core;
using ZzzScanner.Platform.Windows;
using ZzzScanner.Vision;

namespace ZzzScanner.App;

internal sealed class BitmapCapturedFrame : ICapturedFrame
{
    private bool _disposed;

    public BitmapCapturedFrame(Bitmap bitmap, string hash)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        ArgumentException.ThrowIfNullOrWhiteSpace(hash);

        Bitmap = bitmap;
        Hash = hash;
    }

    public Bitmap Bitmap { get; }

    public string Hash { get; }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Bitmap.Dispose();
    }
}

internal sealed class Win32AutoScanCaptureAdapter : IAutoScanCaptureAdapter
{
    private readonly IGameWindowTracker _windowTracker;
    private readonly Rectangle _expectedGameBounds;
    private readonly string _debugImagesDirectory;
    private readonly FileLogger _logger;
    private readonly Action<int, int> _moveCursorAction;
    private readonly Action<int, int> _leftClickAction;
    private readonly Action<int, int, int> _scrollVerticalAction;
    private int _failedCounter;

    public Win32AutoScanCaptureAdapter(
        IGameWindowTracker windowTracker,
        Rectangle expectedGameBounds,
        string debugImagesDirectory,
        FileLogger logger,
        Action<int, int>? moveCursorAction = null,
        Action<int, int>? leftClickAction = null,
        Action<int, int, int>? scrollVerticalAction = null)
    {
        ArgumentNullException.ThrowIfNull(windowTracker);
        ArgumentException.ThrowIfNullOrWhiteSpace(debugImagesDirectory);
        ArgumentNullException.ThrowIfNull(logger);

        _windowTracker = windowTracker;
        _expectedGameBounds = expectedGameBounds;
        _debugImagesDirectory = debugImagesDirectory;
        _logger = logger;
        _moveCursorAction = moveCursorAction ?? Win32InputController.MoveCursor;
        _leftClickAction = leftClickAction ?? Win32InputController.LeftClickAt;
        _scrollVerticalAction = scrollVerticalAction ?? Win32InputController.ScrollVerticalAt;
    }

    public void BringGameToFront()
    {
        if (!_windowTracker.Enabled)
        {
            return;
        }

        if (!_windowTracker.BringGameToFront())
        {
            throw new InvalidOperationException(
                "Could not focus Zenless Zone Zero window. Auto-scan stopped to avoid clicking other windows.");
        }

        EnsureGameReadyForInput();
    }

    public void MoveCursor(GridPoint point)
    {
        EnsureGameReadyForInput();
        _moveCursorAction(point.X, point.Y);
    }

    public void LeftClick(GridPoint point)
    {
        EnsureGameReadyForInput();
        _leftClickAction(point.X, point.Y);
    }

    public void ScrollVertical(GridPoint point, int notches)
    {
        EnsureGameReadyForInput();
        _scrollVerticalAction(point.X, point.Y, notches);
    }

    public IReadOnlyList<IReadOnlyList<GridPoint>> CaptureAndDetectGrid(GridRect gridArea)
    {
        var rect = new Rectangle(gridArea.X, gridArea.Y, gridArea.Width, gridArea.Height);
        using Bitmap gridBitmap = Win32ScreenCapture.CaptureRegion(rect);
        List<Point> rawPoints = DiscGridDetector.DetectGridPoints(gridBitmap, rect.Location);
        List<List<Point>> equalized = DiscGridDetector.EqualizeGrid(
            rawPoints,
            rowTolerance: gridArea.Height / 20,
            colTolerance: gridArea.Width / 20,
            trimTrailingEmptyBottomRow: true);

        return equalized
            .Select(row => (IReadOnlyList<GridPoint>)row.Select(p => new GridPoint(p.X, p.Y)).ToList())
            .ToList();
    }

    public ICapturedFrame? TryCaptureDiscCard(GridRect discArea, bool saveDebugImage)
    {
        var rect = new Rectangle(discArea.X, discArea.Y, discArea.Width, discArea.Height);
        Bitmap bitmap = Win32ScreenCapture.CaptureRegion(rect);
        try
        {
            if (!DiscFrameHasher.HasFadeCompleted(bitmap))
            {
                bitmap.Dispose();
                return null;
            }

            if (saveDebugImage)
            {
                TrySaveDebugAutoCard(bitmap);
            }

            string hash = DiscFrameHasher.ComputeNormalizedHash(bitmap);
            return new BitmapCapturedFrame(bitmap, hash);
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    public void SaveFailedFrame(ICapturedFrame frame, string reason)
    {
        if (frame is not BitmapCapturedFrame bitmapFrame)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(_debugImagesDirectory);
            int id = Interlocked.Increment(ref _failedCounter);
            string timestamp = DateTime.UtcNow.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
            string path = Path.Combine(_debugImagesDirectory, $"zzz_failed_{id}_{timestamp}.png");
            bitmapFrame.Bitmap.Save(path, ImageFormat.Png);
            _logger.Warn($"Auto-scan OCR failed (#{id}): {reason}. Saved frame to '{path}'.");
        }
        catch (IOException ex)
        {
            _logger.Error($"Failed to save failed OCR image: {ex.Message}");
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.Error($"Access denied saving failed OCR image: {ex.Message}");
        }
        catch (ExternalException ex)
        {
            _logger.Error($"GDI+ error saving failed OCR image: {ex.Message}");
        }
    }

    private void TrySaveDebugAutoCard(Bitmap bitmap)
    {
        try
        {
            Directory.CreateDirectory(_debugImagesDirectory);
            string timestamp = DateTime.UtcNow.ToString("yyyy-MM-dd_HH-mm-ss-fff", CultureInfo.InvariantCulture);
            string path = Path.Combine(_debugImagesDirectory, $"zzz_auto_card_{timestamp}.png");
            bitmap.Save(path, ImageFormat.Png);
        }
        catch (IOException ex)
        {
            _logger.Warn($"Failed to save auto-scan debug image: {ex.Message}");
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.Warn($"Access denied saving auto-scan debug image: {ex.Message}");
        }
        catch (ExternalException ex)
        {
            _logger.Warn($"GDI+ error saving auto-scan debug image: {ex.Message}");
        }
    }

    private void EnsureGameReadyForInput()
    {
        if (!_windowTracker.Enabled)
        {
            return;
        }

        if (!_windowTracker.IsGameWindowValid())
        {
            throw new InvalidOperationException(
                "Zenless Zone Zero window was closed during auto-scan. Auto-scan stopped to avoid clicking other windows.");
        }

        if (_windowTracker.IsGameFocused() != true)
        {
            throw new GameFocusLostException(
                "Zenless Zone Zero lost focus during auto-scan.");
        }

        if (_expectedGameBounds != Rectangle.Empty)
        {
            if (!_windowTracker.TryGetGameBounds(out Rectangle currentBounds))
            {
                throw new InvalidOperationException(
                    "Could not read Zenless Zone Zero window bounds during auto-scan (the game may be minimized). Auto-scan stopped.");
            }

            if (currentBounds != _expectedGameBounds)
            {
                throw new InvalidOperationException(
                    "Zenless Zone Zero window moved or resized during auto-scan. Re-run 'Prepare Auto Scan' before starting again.");
            }
        }
    }
}

internal sealed class TesseractOcrWorkerFactory : IDiscOcrWorkerFactory
{
    private readonly string _tessdataDirectory;
    private readonly DiscCatalog _catalog;

    public TesseractOcrWorkerFactory(string tessdataDirectory, DiscCatalog catalog)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tessdataDirectory);
        ArgumentNullException.ThrowIfNull(catalog);

        _tessdataDirectory = tessdataDirectory;
        _catalog = catalog;
    }

    public IDiscOcrWorker CreateWorker() => new TesseractOcrWorker(_tessdataDirectory, _catalog);

    private sealed class TesseractOcrWorker : IDiscOcrWorker
    {
        private readonly TesseractDiscOcr _ocr;
        private readonly DiscOcrPipeline _pipeline;

        public TesseractOcrWorker(string tessdataDirectory, DiscCatalog catalog)
        {
            _ocr = new TesseractDiscOcr(tessdataDirectory, catalog);
            _pipeline = new DiscOcrPipeline(_ocr);
        }

        public DiscOcrWorkerResult ProcessFrame(ICapturedFrame frame, CancellationToken cancellationToken = default)
        {
            if (frame is not BitmapCapturedFrame bitmapFrame)
            {
                return new DiscOcrWorkerResult(false, null, "Unsupported frame type.");
            }

            DiscScanResult scan = _pipeline.ScanDiscCard(bitmapFrame.Bitmap, cancellationToken: cancellationToken);
            return scan.IsSuccess && scan.Disc is not null
                ? new DiscOcrWorkerResult(true, scan.Disc, null)
                : new DiscOcrWorkerResult(false, null, scan.Validation.Message);
        }

        public void Dispose() => _ocr.Dispose();
    }
}
