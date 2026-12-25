using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using System.Threading.Channels;

namespace ZzzScanner.Core;

public sealed class AutoScanCoordinator
{
    private const int MaxFadeRetries = 10;
    private const int MaxScrollNotches = 2;
    private const int ChannelCapacity = 64;

    private readonly IAutoScanCaptureAdapter _captureAdapter;
    private readonly IDiscOcrWorkerFactory _workerFactory;
    private readonly object _stateLock = new();

    private Action? _cancelHardAction;
    private TaskCompletionSource<bool>? _pauseGate;
    private bool _isRunActive;
    private bool _needsRefocusAfterResume;
    private volatile bool _isPaused;
    private volatile bool _softStopRequested;
    private volatile bool _hardStopRequested;
    private AutoScanState _state = AutoScanState.Idle;

    public AutoScanCoordinator(
        IAutoScanCaptureAdapter captureAdapter,
        IDiscOcrWorkerFactory workerFactory)
    {
        ArgumentNullException.ThrowIfNull(captureAdapter);
        ArgumentNullException.ThrowIfNull(workerFactory);

        _captureAdapter = captureAdapter;
        _workerFactory = workerFactory;
    }

    public AutoScanState State
    {
        get
        {
            lock (_stateLock)
            {
                return _state;
            }
        }
    }

    public void Pause()
    {
        lock (_stateLock)
        {
            if (_state != AutoScanState.Running || _isPaused)
            {
                return;
            }

            _isPaused = true;
            _state = AutoScanState.Paused;
            _pauseGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    public void Resume()
    {
        TaskCompletionSource<bool>? gateToRelease;

        lock (_stateLock)
        {
            if (!_isPaused)
            {
                return;
            }

            _isPaused = false;
            _state = AutoScanState.Running;
            _needsRefocusAfterResume = true;
            gateToRelease = _pauseGate;
            _pauseGate = null;
        }

        gateToRelease?.TrySetResult(true);
    }

    public void RequestSoftStop()
    {
        TaskCompletionSource<bool>? gateToRelease;
        lock (_stateLock)
        {
            _softStopRequested = true;
            _isPaused = false;
            _needsRefocusAfterResume = false;
            if (_state is AutoScanState.Running or AutoScanState.Paused)
            {
                _state = AutoScanState.Draining;
            }

            gateToRelease = _pauseGate;
            _pauseGate = null;
        }

        gateToRelease?.TrySetResult(true);
    }

    public void RequestHardStop()
    {
        TaskCompletionSource<bool>? gateToRelease;
        Action? cancelAction;
        lock (_stateLock)
        {
            _hardStopRequested = true;
            _softStopRequested = true;
            _isPaused = false;
            _needsRefocusAfterResume = false;
            _state = AutoScanState.Cancelled;
            gateToRelease = _pauseGate;
            _pauseGate = null;
            cancelAction = _cancelHardAction;
        }

        gateToRelease?.TrySetResult(false);
        cancelAction?.Invoke();
    }

    public async Task<AutoScanResult> RunAsync(
        AutoScanOptions options,
        IProgress<AutoScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        ValidateAreas(options.GameArea, options.DiscArea);

        var gridArea = new GridRect(
            options.GameArea.X,
            options.GameArea.Y,
            options.DiscArea.X - options.GameArea.X,
            options.GameArea.Height);

        if (gridArea.Width <= 0 || gridArea.Height <= 0)
        {
            throw new InvalidOperationException("Detected disc card area leaves no valid grid area to the left.");
        }

        int workerCount = Math.Clamp(options.WorkerCount, 1, 8);
        var discoveredDiscs = new ConcurrentQueue<Disc>();
        int capturedCount = 0;
        int processedCount = 0;
        int succeededCount = 0;
        int failedCount = 0;
        Exception? workerFault = null;

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        void SafeCancelLinkedCts()
        {
            try
            {
                linkedCts.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // RunAsync already exited and disposed linkedCts.
            }
        }

        lock (_stateLock)
        {
            if (_isRunActive)
            {
                throw new InvalidOperationException("An auto-scan is already running on this coordinator.");
            }

            _isRunActive = true;
            _cancelHardAction = SafeCancelLinkedCts;
            _softStopRequested = false;
            _hardStopRequested = false;
            _isPaused = false;
            _needsRefocusAfterResume = false;
            _pauseGate = null;
            _state = AutoScanState.Running;
        }

        CancellationToken hardCt = linkedCts.Token;
        var channel = Channel.CreateBounded<ICapturedFrame>(new BoundedChannelOptions(ChannelCapacity)
        {
            SingleWriter = false,
            SingleReader = false,
            FullMode = BoundedChannelFullMode.Wait,
        });

        void Report(string statusMessage)
        {
            progress?.Report(new AutoScanProgress(
                State,
                Volatile.Read(ref capturedCount),
                Volatile.Read(ref processedCount),
                Volatile.Read(ref succeededCount),
                Volatile.Read(ref failedCount),
                statusMessage));
        }

        Task[] workers = Enumerable.Range(0, workerCount)
            .Select(_ => Task.Run(
                async () =>
                {
                    try
                    {
                        using IDiscOcrWorker worker = _workerFactory.CreateWorker();
                        await foreach (ICapturedFrame frame in channel.Reader.ReadAllAsync(hardCt).ConfigureAwait(false))
                        {
                            using (frame)
                            {
                                DiscOcrWorkerResult result = worker.ProcessFrame(frame, hardCt);
                                Interlocked.Increment(ref processedCount);
                                if (result.IsSuccess && result.Disc is not null)
                                {
                                    discoveredDiscs.Enqueue(result.Disc);
                                    Interlocked.Increment(ref succeededCount);
                                }
                                else
                                {
                                    Interlocked.Increment(ref failedCount);
                                    _captureAdapter.SaveFailedFrame(
                                        frame,
                                        result.ErrorMessage ?? "OCR failed.");
                                }

                                Report("Processing captured discs...");
                            }
                        }
                    }
                    catch (OperationCanceledException) when (hardCt.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        Interlocked.CompareExchange(ref workerFault, ex, null);
                        channel.Writer.TryComplete(ex);
                        SafeCancelLinkedCts();
                        throw;
                    }
                },
                hardCt))
            .ToArray();

        try
        {
            Report("Starting auto-scan...");
            await RunProducerAsync(
                options,
                gridArea,
                channel.Writer,
                () => Interlocked.Increment(ref capturedCount),
                Report,
                hardCt).ConfigureAwait(false);

            channel.Writer.TryComplete();

            if (!_hardStopRequested)
            {
                SetState(AutoScanState.Draining);
                Report("Finishing OCR on queued discs...");
            }

            await Task.WhenAll(workers).ConfigureAwait(false);

            SetState(_hardStopRequested ? AutoScanState.Cancelled : AutoScanState.Completed);
            Report(_softStopRequested ? "Auto-scan stopped after processing." : "Auto-scan complete.");
        }
        catch (OperationCanceledException) when (_hardStopRequested || cancellationToken.IsCancellationRequested)
        {
            channel.Writer.TryComplete();
            DrainAndDisposeRemaining(channel.Reader);

            try
            {
                await Task.WhenAll(workers).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Expected during hard-cancel teardown.
            }

            SetState(AutoScanState.Cancelled);
            Report("Auto-scan stopped immediately.");
        }
        catch (Exception)
        {
            SafeCancelLinkedCts();
            channel.Writer.TryComplete();
            DrainAndDisposeRemaining(channel.Reader);

            try
            {
                await Task.WhenAll(workers).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Expected while stopping remaining workers after a fault.
            }
            catch
            {
                // Prefer rethrowing the captured worker fault or original producer exception below.
            }

            SetState(AutoScanState.Cancelled);
            if (Volatile.Read(ref workerFault) is Exception capturedWorkerFault)
            {
                ExceptionDispatchInfo.Capture(capturedWorkerFault).Throw();
            }

            throw;
        }
        finally
        {
            lock (_stateLock)
            {
                _isRunActive = false;
                _cancelHardAction = null;
                _pauseGate = null;
                _isPaused = false;
                _needsRefocusAfterResume = false;
            }
        }

        return new AutoScanResult(
            Discs: discoveredDiscs.ToList(),
            CapturedCount: Volatile.Read(ref capturedCount),
            FailedCount: Volatile.Read(ref failedCount),
            WasHardCancelled: _hardStopRequested || cancellationToken.IsCancellationRequested,
            WasSoftCancelled: _softStopRequested && !_hardStopRequested && !cancellationToken.IsCancellationRequested);
    }

    private static void ValidateAreas(GridRect gameArea, GridRect discArea)
    {
        if (gameArea.Width <= 0 || gameArea.Height <= 0)
        {
            throw new InvalidOperationException("Game window area must have positive dimensions.");
        }

        if (discArea.Width <= 0 || discArea.Height <= 0 || discArea.Height < discArea.Width * 0.8)
        {
            throw new InvalidOperationException("Disc card area has invalid dimensions.");
        }
    }

    private static void DrainAndDisposeRemaining(ChannelReader<ICapturedFrame> reader)
    {
        while (reader.TryRead(out ICapturedFrame? leftover))
        {
            leftover.Dispose();
        }
    }

    private static int FindClosestRowIndex(IReadOnlyList<IReadOnlyList<GridPoint>> grid, int targetY)
    {
        int bestIndex = 0;
        int bestDistance = int.MaxValue;

        for (int i = 0; i < grid.Count; i++)
        {
            if (grid[i].Count == 0)
            {
                continue;
            }

            int distance = Math.Abs(grid[i][0].Y - targetY);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestIndex = i;
            }
        }

        return bestIndex;
    }

    private static void TrimTrailingDuplicateFrames(List<ICapturedFrame?> rowFrames)
    {
        if (rowFrames.Count <= 1 || rowFrames[^1] is not ICapturedFrame trailingFrame)
        {
            return;
        }

        string trailingHash = trailingFrame.Hash;
        int removeFrom = rowFrames.Count;
        for (int i = rowFrames.Count - 2; i >= 0; i--)
        {
            if (rowFrames[i] is ICapturedFrame frame &&
                string.Equals(frame.Hash, trailingHash, StringComparison.Ordinal))
            {
                removeFrom = i + 1;
            }
            else
            {
                break;
            }
        }

        for (int i = rowFrames.Count - 1; i >= removeFrom; i--)
        {
            rowFrames[i]?.Dispose();
            rowFrames.RemoveAt(i);
        }
    }

    private void SetState(AutoScanState newState)
    {
        lock (_stateLock)
        {
            _state = newState;
        }
    }

    private async Task WaitWhilePausedAsync(Action<string> report, CancellationToken hardCt)
    {
        while (true)
        {
            Task? waitTask;
            lock (_stateLock)
            {
                if (!_isPaused || _softStopRequested || _hardStopRequested)
                {
                    break;
                }

                waitTask = _pauseGate?.Task;
            }

            if (waitTask is null)
            {
                break;
            }

            report("Paused. Click Resume or Stop Now.");
            await waitTask.WaitAsync(hardCt).ConfigureAwait(false);
        }

        bool shouldRefocus = false;
        lock (_stateLock)
        {
            if (_needsRefocusAfterResume && !_softStopRequested && !_hardStopRequested)
            {
                _needsRefocusAfterResume = false;
                shouldRefocus = true;
            }
        }

        hardCt.ThrowIfCancellationRequested();

        if (shouldRefocus)
        {
            _captureAdapter.BringGameToFront();
        }
    }

    private async Task RunProducerAsync(
        AutoScanOptions options,
        GridRect gridArea,
        ChannelWriter<ICapturedFrame> writer,
        Action onCaptured,
        Action<string> report,
        CancellationToken hardCt)
    {
        hardCt.ThrowIfCancellationRequested();
        _captureAdapter.BringGameToFront();
        await DelayIfPositiveAsync(options.InitialCursorDelayMs, hardCt).ConfigureAwait(false);

        var originPoint = new GridPoint(options.GameArea.X, options.GameArea.Y);
        await ExecuteInputWithFocusRecoveryAsync(() => _captureAdapter.MoveCursor(originPoint), report, hardCt).ConfigureAwait(false);
        await DelayIfPositiveAsync(options.InitialCursorDelayMs, hardCt).ConfigureAwait(false);
        await ExecuteInputWithFocusRecoveryAsync(() => _captureAdapter.MoveCursor(originPoint), report, hardCt).ConfigureAwait(false);
        await DelayIfPositiveAsync(options.InitialCursorDelayMs, hardCt).ConfigureAwait(false);

        List<List<GridPoint>> equalizedGrid = _captureAdapter
            .CaptureAndDetectGrid(gridArea)
            .Select(row => row.ToList())
            .ToList();

        if (equalizedGrid.Count == 0)
        {
            report("No disc grid detected.");
            return;
        }

        int rowCount = equalizedGrid.Count;
        int baseScrollRowY = rowCount > 2 && equalizedGrid[rowCount - 2].Count > 0
            ? equalizedGrid[rowCount - 2][0].Y
            : 0;

        var scrollPoint = new GridPoint(
            gridArea.X + (gridArea.Width / 2),
            gridArea.Y + (gridArea.Height / 2));

        List<string> prevRowHashes = [];

        int currRowNum = 0;
        while (currRowNum < rowCount && !_softStopRequested)
        {
            await WaitWhilePausedAsync(report, hardCt).ConfigureAwait(false);
            if (_softStopRequested)
            {
                break;
            }

            List<GridPoint> currentRow = equalizedGrid[currRowNum];
            var rowFrames = new List<ICapturedFrame?>(currentRow.Count);

            try
            {
                foreach (GridPoint pt in currentRow)
                {
                    await WaitWhilePausedAsync(report, hardCt).ConfigureAwait(false);
                    if (_softStopRequested)
                    {
                        break;
                    }

                    ICapturedFrame? frame = await CapturePointAsync(pt, options, report, hardCt).ConfigureAwait(false);
                    if (frame is not null)
                    {
                        rowFrames.Add(frame);
                    }
                }

                if (rowFrames.Count == 0)
                {
                    currRowNum++;
                    continue;
                }

                var thisRowHashes = new List<string>(rowFrames.Count);
                for (int i = 0; i < rowFrames.Count; i++)
                {
                    if (rowFrames[i] is ICapturedFrame capturedFrame)
                    {
                        thisRowHashes.Add(capturedFrame.Hash);
                    }
                }

                bool sameAsPreviousRow = IsSamePhysicalRow(thisRowHashes, prevRowHashes);

                bool enqueue = true;
                bool increment = true;
                bool shouldScroll = false;

                if (currRowNum == rowCount - 2 && rowCount > 2)
                {
                    if (sameAsPreviousRow)
                    {
                        enqueue = false;
                        increment = true;
                    }
                    else
                    {
                        enqueue = true;
                        increment = false;
                        shouldScroll = true;
                    }
                }
                else if (currRowNum == rowCount - 1 && rowCount != 1)
                {
                    if (sameAsPreviousRow)
                    {
                        enqueue = false;
                    }
                    else
                    {
                        TrimTrailingDuplicateFrames(rowFrames);
                    }
                }

                if (enqueue)
                {
                    for (int i = 0; i < rowFrames.Count; i++)
                    {
                        ICapturedFrame? frame = rowFrames[i];
                        if (frame is null)
                        {
                            continue;
                        }

                        rowFrames[i] = null;
                        try
                        {
                            await writer.WriteAsync(frame, hardCt).ConfigureAwait(false);
                            onCaptured();
                            report($"Captured row {currRowNum + 1}/{rowCount}...");
                        }
                        catch
                        {
                            frame.Dispose();
                            throw;
                        }
                    }
                }

                prevRowHashes = thisRowHashes;

                if (shouldScroll && !_softStopRequested)
                {
                    bool scrolled = await TryScrollAndUpdateGridAsync(
                        options,
                        gridArea,
                        scrollPoint,
                        equalizedGrid,
                        currRowNum,
                        rowCount,
                        baseScrollRowY,
                        prevRowHashes,
                        report,
                        hardCt).ConfigureAwait(false);

                    if (!scrolled)
                    {
                        increment = true;
                    }
                }

                if (increment)
                {
                    currRowNum++;
                }
            }
            finally
            {
                foreach (ICapturedFrame? frame in rowFrames)
                {
                    frame?.Dispose();
                }
            }
        }
    }

    private async Task<ICapturedFrame?> CapturePointAsync(
        GridPoint pt,
        AutoScanOptions options,
        Action<string> report,
        CancellationToken hardCt)
    {
        hardCt.ThrowIfCancellationRequested();
        await ExecuteInputWithFocusRecoveryAsync(() => _captureAdapter.LeftClick(pt), report, hardCt).ConfigureAwait(false);
        if (_softStopRequested)
        {
            return null;
        }

        await DelayIfPositiveAsync(options.ClickSleepWaitMs, hardCt).ConfigureAwait(false);

        for (int attempt = 0; attempt <= MaxFadeRetries; attempt++)
        {
            hardCt.ThrowIfCancellationRequested();
            ICapturedFrame? captured = _captureAdapter.TryCaptureDiscCard(options.DiscArea, options.SaveDebugImages);
            if (captured is not null)
            {
                return captured;
            }

            if (attempt < MaxFadeRetries)
            {
                await DelayIfPositiveAsync(options.RecheckWaitMs, hardCt).ConfigureAwait(false);
            }
        }

        return null;
    }

    private async Task<bool> TryScrollAndUpdateGridAsync(
        AutoScanOptions options,
        GridRect gridArea,
        GridPoint scrollPoint,
        List<List<GridPoint>> equalizedGrid,
        int currRowNum,
        int rowCount,
        int baseScrollRowY,
        IReadOnlyList<string> prevRowHashes,
        Action<string> report,
        CancellationToken hardCt)
    {
        IReadOnlyList<IReadOnlyList<GridPoint>>? lastRecheckGrid = null;
        int lastBestRowIdx = -1;

        for (int notch = 0; notch < MaxScrollNotches; notch++)
        {
            await WaitWhilePausedAsync(report, hardCt).ConfigureAwait(false);
            if (_softStopRequested)
            {
                return false;
            }

            await ExecuteInputWithFocusRecoveryAsync(() => _captureAdapter.ScrollVertical(scrollPoint, -1), report, hardCt).ConfigureAwait(false);
            if (_softStopRequested)
            {
                return false;
            }

            await DelayIfPositiveAsync(options.ScrollSleepWaitMs, hardCt).ConfigureAwait(false);

            IReadOnlyList<IReadOnlyList<GridPoint>> recheckGrid = _captureAdapter.CaptureAndDetectGrid(gridArea);
            if (recheckGrid.Count == 0)
            {
                continue;
            }

            lastRecheckGrid = recheckGrid;
            int bestRowIdx = FindClosestRowIndex(recheckGrid, baseScrollRowY);
            lastBestRowIdx = bestRowIdx;
            IReadOnlyList<GridPoint> candidateRow = recheckGrid[bestRowIdx];
            if (candidateRow.Count == 0)
            {
                continue;
            }

            // Probe only candidateRow at baseScrollRowY; never click upper/clipped rows above it,
            // because clicking a partially clipped top row in ZZZ auto-scrolls the inventory upward.
            bool rowChanged = await HasRowChangedAsync(candidateRow, prevRowHashes, options, report, hardCt)
                .ConfigureAwait(false);
            if (_softStopRequested)
            {
                return false;
            }

            if (rowChanged)
            {
                equalizedGrid[currRowNum] = candidateRow.ToList();
                if (bestRowIdx + 1 < recheckGrid.Count)
                {
                    equalizedGrid[rowCount - 1] = recheckGrid[bestRowIdx + 1].ToList();
                }

                return true;
            }
        }

        if (lastRecheckGrid is not null && lastRecheckGrid.Count > 0)
        {
            if (lastBestRowIdx >= 0 && lastBestRowIdx + 1 < lastRecheckGrid.Count)
            {
                equalizedGrid[rowCount - 1] = lastRecheckGrid[lastBestRowIdx + 1].ToList();
            }
            else if (lastBestRowIdx >= lastRecheckGrid.Count - 1)
            {
                // The bottom-most visible row was already scanned at currRowNum; do not re-scan it.
                equalizedGrid[rowCount - 1] = [];
            }
            else
            {
                equalizedGrid[rowCount - 1] = lastRecheckGrid[^1].ToList();
            }
        }

        return false;
    }

    internal static bool IsSamePhysicalRow(IReadOnlyList<string> currentHashes, IReadOnlyList<string> previousHashes)
    {
        if (currentHashes.Count == 0 || previousHashes.Count == 0)
        {
            return false;
        }

        int comparedCols = Math.Min(currentHashes.Count, previousHashes.Count);
        int matchingCols = 0;
        HashSet<string>? distinctMatchingHashes = null;

        for (int col = 0; col < comparedCols; col++)
        {
            if (string.Equals(currentHashes[col], previousHashes[col], StringComparison.Ordinal))
            {
                matchingCols++;
                if (comparedCols >= 4)
                {
                    distinctMatchingHashes ??= new HashSet<string>(StringComparer.Ordinal);
                    distinctMatchingHashes.Add(currentHashes[col]);
                }
            }
        }

        if (currentHashes.Count == previousHashes.Count && matchingCols == currentHashes.Count)
        {
            return true;
        }

        return comparedCols >= 4 &&
               matchingCols > comparedCols / 2 &&
               distinctMatchingHashes is { Count: >= 2 };
    }

    private async Task<bool> HasRowChangedAsync(
        IReadOnlyList<GridPoint> candidateRow,
        IReadOnlyList<string> prevRowHashes,
        AutoScanOptions options,
        Action<string> report,
        CancellationToken hardCt)
    {
        bool useWideRowFlickerGuard = candidateRow.Count >= 4 && prevRowHashes.Count >= 4;
        int changedCols = 0;
        int matchingCols = 0;
        HashSet<string>? distinctMatchingHashes = useWideRowFlickerGuard
            ? new HashSet<string>(StringComparer.Ordinal)
            : null;
        int majorityThreshold = candidateRow.Count / 2;

        for (int col = 0; col < candidateRow.Count; col++)
        {
            if (_softStopRequested)
            {
                return false;
            }

            using ICapturedFrame? probe = await CapturePointAsync(candidateRow[col], options, report, hardCt)
                .ConfigureAwait(false);
            if (probe is null)
            {
                continue;
            }

            string? expectedHash = col < prevRowHashes.Count ? prevRowHashes[col] : null;
            if (!string.Equals(probe.Hash, expectedHash, StringComparison.Ordinal))
            {
                changedCols++;
                if (!useWideRowFlickerGuard)
                {
                    return true;
                }

                if (changedCols >= 2 && matchingCols == 0)
                {
                    return true;
                }
            }
            else
            {
                matchingCols++;
                if (distinctMatchingHashes is not null)
                {
                    distinctMatchingHashes.Add(probe.Hash);
                    if (matchingCols > majorityThreshold && distinctMatchingHashes.Count >= 2)
                    {
                        return false;
                    }
                }
            }
        }

        if (!useWideRowFlickerGuard)
        {
            return false;
        }

        return changedCols > 0 &&
               !(matchingCols > majorityThreshold && distinctMatchingHashes is { Count: >= 2 });
    }

    private async Task ExecuteInputWithFocusRecoveryAsync(
        Action inputAction,
        Action<string> report,
        CancellationToken hardCt)
    {
        while (true)
        {
            await WaitWhilePausedAsync(report, hardCt).ConfigureAwait(false);
            if (_softStopRequested)
            {
                return;
            }

            hardCt.ThrowIfCancellationRequested();
            try
            {
                inputAction();
                return;
            }
            catch (GameFocusLostException)
            {
                if (_softStopRequested || _hardStopRequested || hardCt.IsCancellationRequested)
                {
                    hardCt.ThrowIfCancellationRequested();
                    return;
                }

                Pause();
                report("Paused (game lost focus). Click Resume or Stop Now.");
            }
        }
    }

    private static Task DelayIfPositiveAsync(int delayMs, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return delayMs > 0 ? Task.Delay(delayMs, ct) : Task.CompletedTask;
    }
}
