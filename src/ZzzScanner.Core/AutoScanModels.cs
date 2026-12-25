namespace ZzzScanner.Core;

public readonly record struct GridPoint(int X, int Y);

public readonly record struct GridRect(int X, int Y, int Width, int Height);

public interface ICapturedFrame : IDisposable
{
    string Hash { get; }
}

public sealed record DiscOcrWorkerResult(bool IsSuccess, Disc? Disc, string? ErrorMessage);

public sealed class GameFocusLostException : Exception
{
    public GameFocusLostException()
        : base("Zenless Zone Zero lost focus during auto-scan.")
    {
    }

    public GameFocusLostException(string message)
        : base(message)
    {
    }

    public GameFocusLostException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public interface IDiscOcrWorker : IDisposable
{
    DiscOcrWorkerResult ProcessFrame(ICapturedFrame frame, CancellationToken cancellationToken = default);
}

public interface IDiscOcrWorkerFactory
{
    IDiscOcrWorker CreateWorker();
}

public interface IAutoScanCaptureAdapter
{
    void BringGameToFront();

    void MoveCursor(GridPoint point);

    void LeftClick(GridPoint point);

    void ScrollVertical(GridPoint point, int notches);

    IReadOnlyList<IReadOnlyList<GridPoint>> CaptureAndDetectGrid(GridRect gridArea);

    ICapturedFrame? TryCaptureDiscCard(GridRect discArea, bool saveDebugImage);

    void SaveFailedFrame(ICapturedFrame frame, string reason);
}

public sealed record AutoScanOptions(
    GridRect GameArea,
    GridRect DiscArea,
    int ClickSleepWaitMs = 200,
    int ScrollSleepWaitMs = 500,
    int RecheckWaitMs = 300,
    int WorkerCount = 4,
    bool SaveDebugImages = false,
    int InitialCursorDelayMs = 50);

public enum AutoScanState
{
    Idle,
    Running,
    Paused,
    Draining,
    Completed,
    Cancelled,
}

public sealed record AutoScanProgress(
    AutoScanState State,
    int CapturedCount,
    int ProcessedCount,
    int SucceededCount,
    int FailedCount,
    string StatusMessage);

public sealed record AutoScanResult(
    IReadOnlyList<Disc> Discs,
    int CapturedCount,
    int FailedCount,
    bool WasHardCancelled,
    bool WasSoftCancelled);
