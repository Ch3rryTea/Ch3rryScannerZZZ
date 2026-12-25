using Xunit;
using ZzzScanner.Core;

namespace ZzzScanner.Tests;

public sealed class AutoScanCoordinatorTests
{
    private static readonly AutoScanOptions FastOptions = new(
        GameArea: new GridRect(0, 0, 1920, 1080),
        DiscArea: new GridRect(1400, 100, 400, 600),
        ClickSleepWaitMs: 0,
        ScrollSleepWaitMs: 0,
        RecheckWaitMs: 0,
        WorkerCount: 2,
        SaveDebugImages: false,
        InitialCursorDelayMs: 0);

    [Fact]
    public async Task RunAsync_ScansGridScrollsDeduplicatesAndTrimsTrailingDuplicates()
    {
        // 3 visible rows x 2 columns. Scroll shifts row 1..2 down once, then hits bottom.
        // Final row has trailing duplicate hash ("D5", "D5") representing an empty slot.
        var adapter = new FakeAutoScanAdapter(
            rowsPerScroll:
            [
                new Dictionary<GridPoint, string>
                {
                    [new GridPoint(100, 100)] = "D1",
                    [new GridPoint(200, 100)] = "D2",
                    [new GridPoint(100, 200)] = "D3",
                    [new GridPoint(200, 200)] = "D4",
                    [new GridPoint(100, 300)] = "D5",
                    [new GridPoint(200, 300)] = "D5",
                },
                new Dictionary<GridPoint, string>
                {
                    [new GridPoint(100, 100)] = "D3",
                    [new GridPoint(200, 100)] = "D4",
                    [new GridPoint(100, 200)] = "D5",
                    [new GridPoint(200, 200)] = "D6",
                    [new GridPoint(100, 300)] = "D7",
                    [new GridPoint(200, 300)] = "D7",
                },
            ]);

        var factory = new FakeWorkerFactory();
        var coordinator = new AutoScanCoordinator(adapter, factory);

        AutoScanResult result = await coordinator.RunAsync(FastOptions);

        Assert.False(result.WasHardCancelled);
        Assert.False(result.WasSoftCancelled);
        Assert.Equal(0, result.FailedCount);
        Assert.Equal(7, result.CapturedCount);
        Assert.Equal(7, result.Discs.Count);
        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_PauseAndResume_CompletesCleanly()
    {
        var adapter = new FakeAutoScanAdapter(
            rowsPerScroll:
            [
                new Dictionary<GridPoint, string>
                {
                    [new GridPoint(100, 100)] = "D1",
                    [new GridPoint(200, 100)] = "D2",
                },
            ]);

        var factory = new FakeWorkerFactory();
        var coordinator = new AutoScanCoordinator(adapter, factory);

        bool pausedOnce = false;
        adapter.OnBeforeClick = point =>
        {
            if (!pausedOnce)
            {
                pausedOnce = true;
                coordinator.Pause();
                _ = Task.Run(async () =>
                {
                    await Task.Delay(30);
                    coordinator.Resume();
                });
            }
        };

        AutoScanResult result = await coordinator.RunAsync(FastOptions);

        Assert.Equal(2, result.Discs.Count);
        Assert.False(result.WasHardCancelled);
        Assert.False(result.WasSoftCancelled);
        Assert.True(adapter.BringToFrontCalls >= 2);
        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_SoftStop_StopsCapturingAndDrainsQueuedFrames()
    {
        var adapter = new FakeAutoScanAdapter(
            rowsPerScroll:
            [
                new Dictionary<GridPoint, string>
                {
                    [new GridPoint(100, 100)] = "D1",
                    [new GridPoint(200, 100)] = "D2",
                    [new GridPoint(100, 200)] = "D3",
                    [new GridPoint(200, 200)] = "D4",
                },
            ]);

        var factory = new FakeWorkerFactory(perFrameDelayMs: 15);
        var coordinator = new AutoScanCoordinator(adapter, factory);

        int clicks = 0;
        adapter.OnBeforeClick = _ =>
        {
            clicks++;
            if (clicks == 2)
            {
                coordinator.RequestSoftStop();
            }
        };

        AutoScanResult result = await coordinator.RunAsync(FastOptions);

        Assert.True(result.WasSoftCancelled);
        Assert.False(result.WasHardCancelled);
        Assert.Equal(result.CapturedCount, result.Discs.Count);
        Assert.True(result.CapturedCount <= 2);
        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_HardStop_CancelsImmediatelyAndDisposesAllFrames()
    {
        var adapter = new FakeAutoScanAdapter(
            rowsPerScroll:
            [
                new Dictionary<GridPoint, string>
                {
                    [new GridPoint(100, 100)] = "D1",
                    [new GridPoint(200, 100)] = "D2",
                    [new GridPoint(100, 200)] = "D3",
                    [new GridPoint(200, 200)] = "D4",
                },
            ]);

        var factory = new FakeWorkerFactory(perFrameDelayMs: 50);
        var coordinator = new AutoScanCoordinator(adapter, factory);

        adapter.OnBeforeClick = _ => coordinator.RequestHardStop();

        AutoScanResult result = await coordinator.RunAsync(FastOptions);

        Assert.True(result.WasHardCancelled);
        Assert.Equal(AutoScanState.Cancelled, coordinator.State);
        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
    }

    private sealed class FakeCapturedFrame : ICapturedFrame
    {
        public FakeCapturedFrame(string hash) => Hash = hash;

        public string Hash { get; }

        public bool IsDisposed { get; private set; }

        public void Dispose() => IsDisposed = true;
    }

    private sealed class FakeAutoScanAdapter : IAutoScanCaptureAdapter
    {
        private readonly IReadOnlyList<Dictionary<GridPoint, string>> _rowsPerScroll;
        private int _scrollIndex;
        private GridPoint _lastClicked;

        public FakeAutoScanAdapter(IReadOnlyList<Dictionary<GridPoint, string>> rowsPerScroll)
        {
            _rowsPerScroll = rowsPerScroll;
        }

        public List<FakeCapturedFrame> CreatedFrames { get; } = [];

        public int BringToFrontCalls { get; private set; }

        public Action<GridPoint>? OnBeforeClick { get; set; }

        public void BringGameToFront() => BringToFrontCalls++;

        public void MoveCursor(GridPoint point)
        {
        }

        public void LeftClick(GridPoint point)
        {
            OnBeforeClick?.Invoke(point);
            _lastClicked = point;
        }

        public void ScrollVertical(GridPoint point, int notches)
        {
            if (notches < 0 && _scrollIndex + 1 < _rowsPerScroll.Count)
            {
                _scrollIndex++;
            }
        }

        public IReadOnlyList<IReadOnlyList<GridPoint>> CaptureAndDetectGrid(GridRect gridArea)
        {
            Dictionary<GridPoint, string> current = _rowsPerScroll[_scrollIndex];
            return current.Keys
                .GroupBy(p => p.Y)
                .OrderBy(g => g.Key)
                .Select(g => (IReadOnlyList<GridPoint>)g.OrderBy(p => p.X).ToList())
                .ToList();
        }

        public ICapturedFrame? TryCaptureDiscCard(GridRect discArea, bool saveDebugImage)
        {
            Dictionary<GridPoint, string> current = _rowsPerScroll[_scrollIndex];
            string hash = current.TryGetValue(_lastClicked, out string? h) ? h : "UNKNOWN";
            var frame = new FakeCapturedFrame(hash);
            CreatedFrames.Add(frame);
            return frame;
        }

        public void SaveFailedFrame(ICapturedFrame frame, string reason)
        {
        }
    }

    private sealed class FakeWorkerFactory : IDiscOcrWorkerFactory
    {
        private readonly int _perFrameDelayMs;

        public FakeWorkerFactory(int perFrameDelayMs = 0) => _perFrameDelayMs = perFrameDelayMs;

        public IDiscOcrWorker CreateWorker() => new FakeWorker(_perFrameDelayMs);

        private sealed class FakeWorker : IDiscOcrWorker
        {
            private readonly int _delayMs;

            public FakeWorker(int delayMs) => _delayMs = delayMs;

            public DiscOcrWorkerResult ProcessFrame(ICapturedFrame frame)
            {
                if (_delayMs > 0)
                {
                    Thread.Sleep(_delayMs);
                }

                var disc = new Disc(
                    new DiscSetAndSlot($"TestSet_{frame.Hash}", "TestSet", 1),
                    new DiscLevelAndRarity("S Lv. 15/15", 15, DiscRarity.S),
                    new DiscMainStat("HP 2200", "hp"),
                    []);
                return new DiscOcrWorkerResult(true, disc, null);
            }

            public void Dispose()
            {
            }
        }
    }
}
