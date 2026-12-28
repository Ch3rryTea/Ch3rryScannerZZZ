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
        Assert.All(factory.CreatedWorkers, w => Assert.True(w.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_PauseAndResume_CompletesCleanlyAndRefocusesOnWakeup()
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

        var pausedSignal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var progress = new Progress<AutoScanProgress>(p =>
        {
            if (p.State == AutoScanState.Paused)
            {
                pausedSignal.TrySetResult(true);
            }
        });

        bool pausedOnce = false;
        adapter.OnBeforeClick = point =>
        {
            if (!pausedOnce)
            {
                pausedOnce = true;
                coordinator.Pause();
            }
        };

        Task<AutoScanResult> runTask = Task.Run(() => coordinator.RunAsync(FastOptions, progress));
        await pausedSignal.Task.WaitAsync(TimeSpan.FromSeconds(5));
        coordinator.Resume();

        AutoScanResult result = await runTask.WaitAsync(TimeSpan.FromSeconds(5));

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
        adapter.OnBeforeClick = point =>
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

        adapter.OnBeforeClick = point => coordinator.RequestHardStop();

        AutoScanResult result = await coordinator.RunAsync(FastOptions);

        Assert.True(result.WasHardCancelled);
        Assert.Equal(AutoScanState.Cancelled, coordinator.State);
        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
        Assert.All(factory.CreatedWorkers, w => Assert.True(w.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_ProducerThrowsNonCancellationException_DisposesFramesAndWorkersAndRethrows()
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

        int clicks = 0;
        adapter.OnBeforeClick = point =>
        {
            clicks++;
            if (clicks == 2)
            {
                throw new InvalidOperationException("Capture failed mid-scan.");
            }
        };

        var factory = new FakeWorkerFactory();
        var coordinator = new AutoScanCoordinator(adapter, factory);

        InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => coordinator.RunAsync(FastOptions));

        Assert.Contains("Capture failed", ex.Message, StringComparison.Ordinal);
        Assert.Equal(AutoScanState.Cancelled, coordinator.State);
        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
        Assert.All(factory.CreatedWorkers, w => Assert.True(w.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_WorkerFaults_DoesNotDeadlockDisposesResourcesAndRethrowsWorkerException()
    {
        var grid = new Dictionary<GridPoint, string>();
        for (int i = 0; i < 80; i++)
        {
            grid[new GridPoint(100 + (i * 10), 100)] = $"D{i}";
        }

        var adapter = new FakeAutoScanAdapter(rowsPerScroll: [grid]);
        var factory = new FakeWorkerFactory(throwOnProcess: () => new InvalidOperationException("Tesseract crashed."));
        var coordinator = new AutoScanCoordinator(adapter, factory);

        Task<AutoScanResult> runTask = coordinator.RunAsync(FastOptions with { WorkerCount = 1 });

        InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => runTask.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Contains("Tesseract crashed", ex.Message, StringComparison.Ordinal);
        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
        Assert.All(factory.CreatedWorkers, w => Assert.True(w.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_OcrFailure_CallsSaveFailedFrameAndTracksFailedCount()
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

        var factory = new FakeWorkerFactory(failHash: "D2");
        var coordinator = new AutoScanCoordinator(adapter, factory);

        AutoScanResult result = await coordinator.RunAsync(FastOptions);

        Assert.Equal(2, result.CapturedCount);
        Assert.Single(result.Discs);
        Assert.Equal(1, result.FailedCount);
        Assert.Single(adapter.SavedFailedReasons);
        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_FadeRetryExhausted_SkipsNullFrameAndContinues()
    {
        var adapter = new FakeAutoScanAdapter(
            rowsPerScroll:
            [
                new Dictionary<GridPoint, string>
                {
                    [new GridPoint(100, 100)] = "D1",
                    [new GridPoint(200, 100)] = "D2",
                },
            ])
        {
            ReturnNullForPoint = new GridPoint(100, 100),
        };

        var factory = new FakeWorkerFactory();
        var coordinator = new AutoScanCoordinator(adapter, factory);

        AutoScanResult result = await coordinator.RunAsync(FastOptions);

        Assert.Equal(1, result.CapturedCount);
        Assert.Single(result.Discs);
        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_EmptyRecheckGridDuringScroll_ExitsCleanlyAfterMaxScrollNotches()
    {
        var adapter = new FakeAutoScanAdapter(
            rowsPerScroll:
            [
                new Dictionary<GridPoint, string>
                {
                    [new GridPoint(100, 100)] = "D1",
                    [new GridPoint(100, 200)] = "D2",
                    [new GridPoint(100, 300)] = "D3",
                },
            ])
        {
            ReturnEmptyGridAfterFirstCall = true,
        };

        var factory = new FakeWorkerFactory();
        var coordinator = new AutoScanCoordinator(adapter, factory);

        AutoScanResult result = await coordinator.RunAsync(FastOptions);

        Assert.False(result.WasHardCancelled);
        Assert.Equal(3, result.Discs.Count);
        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
    }

    [Fact]
    public async Task RequestHardStop_CalledAfterCompletion_DoesNotThrow()
    {
        var adapter = new FakeAutoScanAdapter(
            rowsPerScroll:
            [
                new Dictionary<GridPoint, string>
                {
                    [new GridPoint(100, 100)] = "D1",
                },
            ]);

        var factory = new FakeWorkerFactory();
        var coordinator = new AutoScanCoordinator(adapter, factory);

        _ = await coordinator.RunAsync(FastOptions);

        Exception? ex = Record.Exception(() => coordinator.RequestHardStop());
        Assert.Null(ex);
    }

    [Fact]
    public async Task RunAsync_IdenticalDiscsInInventory_PreservesAllIdenticalDiscs()
    {
        var adapter = new FakeAutoScanAdapter(
            rowsPerScroll:
            [
                new Dictionary<GridPoint, string>
                {
                    [new GridPoint(100, 100)] = "IDENTICAL_LV0",
                    [new GridPoint(200, 100)] = "IDENTICAL_LV0",
                    [new GridPoint(100, 200)] = "OTHER_DISC",
                    [new GridPoint(200, 200)] = "IDENTICAL_LV0",
                },
            ]);

        var factory = new FakeWorkerFactory();
        var coordinator = new AutoScanCoordinator(adapter, factory);

        AutoScanResult result = await coordinator.RunAsync(FastOptions);

        Assert.False(result.WasHardCancelled);
        Assert.Equal(4, result.CapturedCount);
        Assert.Equal(4, result.Discs.Count);
        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_HardStopWhilePaused_CancelsCleanlyAndDisposesResources()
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

        var pausedSignal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var progress = new Progress<AutoScanProgress>(p =>
        {
            if (p.State == AutoScanState.Paused)
            {
                pausedSignal.TrySetResult(true);
            }
        });

        bool pausedOnce = false;
        adapter.OnBeforeClick = point =>
        {
            if (!pausedOnce)
            {
                pausedOnce = true;
                coordinator.Pause();
            }
        };

        Task<AutoScanResult> runTask = Task.Run(() => coordinator.RunAsync(FastOptions, progress));
        await pausedSignal.Task.WaitAsync(TimeSpan.FromSeconds(5));
        coordinator.RequestHardStop();

        AutoScanResult result = await runTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(result.WasHardCancelled);
        Assert.Equal(AutoScanState.Cancelled, coordinator.State);
        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
        Assert.All(factory.CreatedWorkers, w => Assert.True(w.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_ConcurrentInvocationOnSameCoordinator_ThrowsInvalidOperationException()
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

        var enteredFirstRun = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirstRun = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        adapter.OnBeforeClick = point =>
        {
            enteredFirstRun.TrySetResult(true);
            releaseFirstRun.Task.GetAwaiter().GetResult();
        };

        var factory = new FakeWorkerFactory();
        var coordinator = new AutoScanCoordinator(adapter, factory);

        Task<AutoScanResult> firstRun = Task.Run(() => coordinator.RunAsync(FastOptions));
        try
        {
            await enteredFirstRun.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await Assert.ThrowsAsync<InvalidOperationException>(() => coordinator.RunAsync(FastOptions));
        }
        finally
        {
            releaseFirstRun.TrySetResult(true);
        }

        AutoScanResult result = await firstRun.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(2, result.Discs.Count);
    }

    [Fact]
    public async Task RunAsync_ExternalCancellationToken_UnwindsCleanlyAndDisposesResources()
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

        using var cts = new CancellationTokenSource();
        adapter.OnBeforeClick = point => cts.Cancel();

        var factory = new FakeWorkerFactory(perFrameDelayMs: 25);
        var coordinator = new AutoScanCoordinator(adapter, factory);

        AutoScanResult result = await coordinator.RunAsync(FastOptions, cancellationToken: cts.Token)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(result.WasHardCancelled);
        Assert.Equal(AutoScanState.Cancelled, coordinator.State);
        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
        Assert.All(factory.CreatedWorkers, w => Assert.True(w.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_FocusLostDuringInput_AutoPausesAndRetriesAfterResume()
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
        var pausedSignal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        bool threwFocusLostOnce = false;
        adapter.OnBeforeClick = point =>
        {
            if (!threwFocusLostOnce)
            {
                threwFocusLostOnce = true;
                throw new GameFocusLostException("Simulated focus loss from clicking Pause.");
            }
        };

        var progress = new Progress<AutoScanProgress>(p =>
        {
            if (p.State == AutoScanState.Paused)
            {
                pausedSignal.TrySetResult(true);
            }
        });

        Task<AutoScanResult> runTask = Task.Run(() => coordinator.RunAsync(FastOptions, progress));
        await pausedSignal.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(AutoScanState.Paused, coordinator.State);

        coordinator.Resume();
        AutoScanResult result = await runTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.False(result.WasHardCancelled);
        Assert.False(result.WasSoftCancelled);
        Assert.Equal(2, result.Discs.Count);
        Assert.True(adapter.BringToFrontCalls >= 2);
        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_ScrollChangesOnlyThirdColumn_DetectsChangeAndScansAllDiscs()
    {
        var adapter = new FakeAutoScanAdapter(
            rowsPerScroll:
            [
                new Dictionary<GridPoint, string>
                {
                    [new GridPoint(100, 100)] = "R0C0",
                    [new GridPoint(200, 100)] = "R0C1",
                    [new GridPoint(300, 100)] = "R0C2",
                    [new GridPoint(100, 200)] = "SAME_LV0",
                    [new GridPoint(200, 200)] = "SAME_LV0",
                    [new GridPoint(300, 200)] = "R1C2",
                    [new GridPoint(100, 300)] = "SAME_LV0",
                    [new GridPoint(200, 300)] = "SAME_LV0",
                    [new GridPoint(300, 300)] = "R2C2",
                },
                new Dictionary<GridPoint, string>
                {
                    [new GridPoint(100, 100)] = "SAME_LV0",
                    [new GridPoint(200, 100)] = "SAME_LV0",
                    [new GridPoint(300, 100)] = "R1C2",
                    [new GridPoint(100, 200)] = "SAME_LV0",
                    [new GridPoint(200, 200)] = "SAME_LV0",
                    [new GridPoint(300, 200)] = "R2C2",
                    [new GridPoint(100, 300)] = "R3C0",
                    [new GridPoint(200, 300)] = "R3C1",
                    [new GridPoint(300, 300)] = "R3C2",
                },
            ]);

        var factory = new FakeWorkerFactory();
        var coordinator = new AutoScanCoordinator(adapter, factory);

        AutoScanResult result = await coordinator.RunAsync(FastOptions);

        Assert.False(result.WasHardCancelled);
        Assert.False(result.WasSoftCancelled);
        Assert.Equal(12, result.CapturedCount);
        Assert.Equal(12, result.Discs.Count);
        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_AfterScrollWithClippedTopRow_NeverClicksUpperRowsAndAlwaysScrollsDown()
    {
        var adapter = new FakeAutoScanAdapter(
            rowsPerScroll:
            [
                // Initial unclipped 4-row grid (baseScrollRowY = 300).
                new Dictionary<GridPoint, string>
                {
                    [new GridPoint(100, 100)] = "D1",
                    [new GridPoint(200, 100)] = "D2",
                    [new GridPoint(100, 200)] = "D3",
                    [new GridPoint(200, 200)] = "D4",
                    [new GridPoint(100, 300)] = "D5",
                    [new GridPoint(200, 300)] = "D6",
                    [new GridPoint(100, 400)] = "D7",
                    [new GridPoint(200, 400)] = "D8",
                },
                // After 1 scroll down: clipped Lv.15 row appears at Y=40 above the 4 full rows.
                new Dictionary<GridPoint, string>
                {
                    [new GridPoint(100, 40)] = "CLIPPED_TOP_1",
                    [new GridPoint(200, 40)] = "CLIPPED_TOP_2",
                    [new GridPoint(100, 100)] = "D3",
                    [new GridPoint(200, 100)] = "D4",
                    [new GridPoint(100, 200)] = "D5",
                    [new GridPoint(200, 200)] = "D6",
                    [new GridPoint(100, 300)] = "D7",
                    [new GridPoint(200, 300)] = "D8",
                    [new GridPoint(100, 400)] = "D9",
                    [new GridPoint(200, 400)] = "D10",
                },
            ]);

        var clickedAfterFirstScroll = new List<GridPoint>();
        adapter.OnBeforeClick = pt =>
        {
            if (adapter.ScrollNotchesHistory.Count > 0)
            {
                clickedAfterFirstScroll.Add(pt);
            }
        };

        var factory = new FakeWorkerFactory();
        var coordinator = new AutoScanCoordinator(adapter, factory);

        AutoScanResult result = await coordinator.RunAsync(FastOptions);

        Assert.False(result.WasHardCancelled);
        Assert.False(result.WasSoftCancelled);
        Assert.Equal(10, result.CapturedCount);
        Assert.Equal(10, result.Discs.Count);
        Assert.NotEmpty(adapter.ScrollNotchesHistory);
        Assert.All(adapter.ScrollNotchesHistory, notches => Assert.True(notches < 0));
        Assert.DoesNotContain(clickedAfterFirstScroll, pt => pt.Y < 300);
        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
    }

    [Fact]
    public void IsSamePhysicalRow_WideRowWithSingleCellFlicker_DetectsSameRowWhilePreservingIdenticalLv0Rows()
    {
        string[] prev = ["D0", "D1", "D2", "D3", "D4", "D5", "D6", "D7", "D8"];
        string[] flickered = ["D0", "D1", "D2_FLICKER", "D3", "D4", "D5", "D6", "D7", "D8"];
        string[] scrolled = ["E0", "E1", "E2", "E3", "E4", "E5", "E6", "E7", "E8"];
        string[] identicalLv0Prev = ["LV0", "LV0", "LV0", "LV0", "LV0", "LV0", "LV0", "LV0", "A"];
        string[] identicalLv0Next = ["LV0", "LV0", "LV0", "LV0", "LV0", "LV0", "LV0", "LV0", "B"];

        Assert.True(AutoScanCoordinator.IsSamePhysicalRow(flickered, prev));
        Assert.False(AutoScanCoordinator.IsSamePhysicalRow(scrolled, prev));
        Assert.False(AutoScanCoordinator.IsSamePhysicalRow(identicalLv0Next, identicalLv0Prev));
    }

    [Fact]
    public async Task RunAsync_BottomRowWithSingleCellFlicker_DetectsEndOfListAndDoesNotRescanLastRow()
    {
        static Dictionary<GridPoint, string> MakeGrid(int startRow)
        {
            var map = new Dictionary<GridPoint, string>();
            for (int r = 0; r < 4; r++)
            {
                for (int c = 0; c < 9; c++)
                {
                    map[new GridPoint(100 + (c * 50), 100 + (r * 100))] = $"R{startRow + r}C{c}";
                }
            }

            return map;
        }

        int flickerCounter = 0;
        var adapter = new FakeAutoScanAdapter(
            rowsPerScroll:
            [
                MakeGrid(0),
                MakeGrid(1),
            ])
        {
            HashOverride = (pt, baseHash) =>
            {
                // Simulate 1-pixel animation flicker on column 4 of row 3 (R3C4) every time it is captured.
                if (string.Equals(baseHash, "R3C4", StringComparison.Ordinal))
                {
                    return $"R3C4_F{Interlocked.Increment(ref flickerCounter)}";
                }

                return baseHash;
            },
        };

        var factory = new FakeWorkerFactory();
        var coordinator = new AutoScanCoordinator(adapter, factory);

        AutoScanResult result = await coordinator.RunAsync(FastOptions);

        Assert.False(result.WasHardCancelled);
        Assert.False(result.WasSoftCancelled);
        // 5 unique rows * 9 columns = 45 discs; bottom rows must NOT be re-scanned due to R3C4 flicker.
        Assert.Equal(45, result.CapturedCount);
        Assert.Equal(45, result.Discs.Count);
        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_ScrollStopsWhenBestRowIsAlreadyBottomRow_DoesNotRescanBottomRow()
    {
        var adapter = new FakeAutoScanAdapter(
            rowsPerScroll:
            [
                // Initial 4-row grid (baseScrollRowY = 300).
                new Dictionary<GridPoint, string>
                {
                    [new GridPoint(100, 100)] = "D1",
                    [new GridPoint(200, 100)] = "D2",
                    [new GridPoint(100, 200)] = "D3",
                    [new GridPoint(200, 200)] = "D4",
                    [new GridPoint(100, 300)] = "D5",
                    [new GridPoint(200, 300)] = "D6",
                    [new GridPoint(100, 400)] = "D7",
                    [new GridPoint(200, 400)] = "D8",
                },
                // After scroll, the bottom-most visible row lands at Y=300 (bestRowIdx == last row).
                new Dictionary<GridPoint, string>
                {
                    [new GridPoint(100, 100)] = "D3",
                    [new GridPoint(200, 100)] = "D4",
                    [new GridPoint(100, 200)] = "D5",
                    [new GridPoint(200, 200)] = "D6",
                    [new GridPoint(100, 300)] = "D7",
                    [new GridPoint(200, 300)] = "D8",
                },
            ]);

        var factory = new FakeWorkerFactory();
        var coordinator = new AutoScanCoordinator(adapter, factory);

        AutoScanResult result = await coordinator.RunAsync(FastOptions);

        Assert.False(result.WasHardCancelled);
        Assert.Equal(8, result.CapturedCount);
        Assert.Equal(8, result.Discs.Count);
        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_WideGridAcrossScrolls_ClicksEachDiscStrictlyOnceInOrderWithNoCol1ToCol0BounceBack()
    {
        static Dictionary<GridPoint, string> MakeWideGrid(int startRow)
        {
            var map = new Dictionary<GridPoint, string>();
            for (int r = 0; r < 4; r++)
            {
                for (int c = 0; c < 9; c++)
                {
                    map[new GridPoint(100 + (c * 50), 100 + (r * 100))] = $"R{startRow + r}C{c}";
                }
            }

            return map;
        }

        var adapter = new FakeAutoScanAdapter(
            rowsPerScroll:
            [
                MakeWideGrid(0),
                MakeWideGrid(1),
                MakeWideGrid(2),
            ]);

        var clickLog = new List<(int ScrollCount, GridPoint Point)>();
        adapter.OnBeforeClick = pt => clickLog.Add((adapter.ScrollNotchesHistory.Count, pt));

        var factory = new FakeWorkerFactory();
        var coordinator = new AutoScanCoordinator(adapter, factory);

        AutoScanResult result = await coordinator.RunAsync(FastOptions);

        Assert.False(result.WasHardCancelled);
        Assert.False(result.WasSoftCancelled);
        // 6 unique rows * 9 columns = 54 discs.
        Assert.Equal(54, result.CapturedCount);
        Assert.Equal(54, result.Discs.Count);

        GridPoint[] expectedRow0 = Enumerable.Range(0, 9).Select(c => new GridPoint(100 + (c * 50), 100)).ToArray();
        GridPoint[] expectedRow1 = Enumerable.Range(0, 9).Select(c => new GridPoint(100 + (c * 50), 200)).ToArray();
        GridPoint[] expectedRow2 = Enumerable.Range(0, 9).Select(c => new GridPoint(100 + (c * 50), 300)).ToArray();
        GridPoint[] expectedRow3 = Enumerable.Range(0, 9).Select(c => new GridPoint(100 + (c * 50), 400)).ToArray();

        // Scroll 0 scans rows 0, 1, 2 strictly in order.
        GridPoint[] scroll0Clicks = clickLog.Where(e => e.ScrollCount == 0).Select(e => e.Point).ToArray();
        Assert.Equal(expectedRow0.Concat(expectedRow1).Concat(expectedRow2), scroll0Clicks);

        // Scroll 1 scans scrolled row 3 at Y=300 strictly col 0 -> col 8 (no bounce back from col 1 to col 0).
        GridPoint[] scroll1Clicks = clickLog.Where(e => e.ScrollCount == 1).Select(e => e.Point).ToArray();
        Assert.Equal(expectedRow2, scroll1Clicks);

        // Scroll 2 scans scrolled row 4 at Y=300 strictly col 0 -> col 8 (no bounce back from col 1 to col 0).
        GridPoint[] scroll2Clicks = clickLog.Where(e => e.ScrollCount == 2).Select(e => e.Point).ToArray();
        Assert.Equal(expectedRow2, scroll2Clicks);

        // Final bottom row at Y=400 is clicked strictly col 0 -> col 8 once after scroll hits bottom.
        GridPoint[] lastRowClicks = clickLog.Where(e => e.Point.Y == 400).Select(e => e.Point).ToArray();
        Assert.Equal(expectedRow3, lastRowClicks);

        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_FullLastRowAtBottom_TerminatesCleanlyWithoutRescanningOrSkipping()
    {
        static Dictionary<GridPoint, string> MakeWideGrid(int startRow)
        {
            var map = new Dictionary<GridPoint, string>();
            for (int r = 0; r < 4; r++)
            {
                for (int c = 0; c < 9; c++)
                {
                    map[new GridPoint(100 + (c * 50), 100 + (r * 100))] = $"R{startRow + r}C{c}";
                }
            }

            return map;
        }

        var adapter = new FakeAutoScanAdapter(
            rowsPerScroll:
            [
                MakeWideGrid(0),
                MakeWideGrid(1),
            ]);

        var lastRowClicks = new List<GridPoint>();
        adapter.OnBeforeClick = pt =>
        {
            if (pt.Y == 400)
            {
                lastRowClicks.Add(pt);
            }
        };

        var factory = new FakeWorkerFactory();
        var coordinator = new AutoScanCoordinator(adapter, factory);

        AutoScanResult result = await coordinator.RunAsync(FastOptions);

        Assert.False(result.WasHardCancelled);
        Assert.False(result.WasSoftCancelled);
        Assert.Equal(45, result.CapturedCount);
        Assert.Equal(45, result.Discs.Count);

        HashSet<string> actualNames = result.Discs.Select(d => d.SetAndSlot?.PlainText ?? string.Empty).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(45, actualNames.Count);
        for (int r = 0; r < 5; r++)
        {
            for (int c = 0; c < 9; c++)
            {
                Assert.Contains($"TestSet_R{r}C{c} [1]", actualNames);
            }
        }

        GridPoint[] expectedLastRow = Enumerable.Range(0, 9).Select(c => new GridPoint(100 + (c * 50), 400)).ToArray();
        Assert.Equal(expectedLastRow, lastRowClicks);
        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_PartialLastRowAtBottom_TrimsTrailingEmptySlotsAndTerminatesCleanly()
    {
        static Dictionary<GridPoint, string> MakeWideGrid(int startRow, int lastRowDiscCount)
        {
            var map = new Dictionary<GridPoint, string>();
            for (int r = 0; r < 4; r++)
            {
                for (int c = 0; c < 9; c++)
                {
                    string hash = r == 3 && lastRowDiscCount < 9
                        ? $"R{startRow + r}C{Math.Min(c, lastRowDiscCount - 1)}"
                        : $"R{startRow + r}C{c}";
                    map[new GridPoint(100 + (c * 50), 100 + (r * 100))] = hash;
                }
            }

            return map;
        }

        var adapter = new FakeAutoScanAdapter(
            rowsPerScroll:
            [
                MakeWideGrid(0, lastRowDiscCount: 9),
                MakeWideGrid(1, lastRowDiscCount: 2),
            ]);

        var factory = new FakeWorkerFactory();
        var coordinator = new AutoScanCoordinator(adapter, factory);

        AutoScanResult result = await coordinator.RunAsync(FastOptions);

        Assert.False(result.WasHardCancelled);
        Assert.False(result.WasSoftCancelled);
        // 4 full rows (36) + 2 discs on partial last row = 38 discs.
        Assert.Equal(38, result.CapturedCount);
        Assert.Equal(38, result.Discs.Count);
        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_PartialLastRowLandingOnScrollAnchor_TrimsEmptySlotsAndStopsWithoutExtraScroll()
    {
        // Initial 4-row x 9-col grid (baseScrollRowY = 300).
        var initialGrid = new Dictionary<GridPoint, string>();
        for (int r = 0; r < 4; r++)
        {
            for (int c = 0; c < 9; c++)
            {
                initialGrid[new GridPoint(100 + (c * 50), 100 + (r * 100))] = $"R{r}C{c}";
            }
        }

        // After 1 scroll down, only 3 rows are visible and the bottom-most row (Y=300, bestRowIdx == last)
        // is a partial row with 1 disc (R4C0) followed by 8 empty slots that repeat R4C0's hash.
        var scrolledGrid = new Dictionary<GridPoint, string>();
        for (int r = 0; r < 3; r++)
        {
            for (int c = 0; c < 9; c++)
            {
                string hash = r == 2 ? "R4C0" : $"R{r + 2}C{c}";
                scrolledGrid[new GridPoint(100 + (c * 50), 100 + (r * 100))] = hash;
            }
        }

        var adapter = new FakeAutoScanAdapter(rowsPerScroll: [initialGrid, scrolledGrid]);
        var factory = new FakeWorkerFactory();
        var coordinator = new AutoScanCoordinator(adapter, factory);

        AutoScanResult result = await coordinator.RunAsync(FastOptions);

        Assert.False(result.WasHardCancelled);
        Assert.False(result.WasSoftCancelled);
        // 3 full rows (27) + 1 disc on the partial bottom row = 28 discs.
        Assert.Equal(28, result.CapturedCount);
        Assert.Equal(28, result.Discs.Count);
        // Must stop immediately after trimming the partial bottom row without attempting extra scroll notches.
        Assert.Single(adapter.ScrollNotchesHistory);
        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_StartingMidListWithClippedTopRow_NeverScrollsUpAndScansVisibleRowsDownward()
    {
        static Dictionary<GridPoint, string> MakeMidListGrid(int firstFullRow)
        {
            var map = new Dictionary<GridPoint, string>();
            for (int c = 0; c < 9; c++)
            {
                map[new GridPoint(100 + (c * 50), 40)] = $"CLIPPED_R{firstFullRow - 1}C{c}";
            }

            for (int r = 0; r < 4; r++)
            {
                for (int c = 0; c < 9; c++)
                {
                    map[new GridPoint(100 + (c * 50), 100 + (r * 100))] = $"R{firstFullRow + r}C{c}";
                }
            }

            return map;
        }

        var adapter = new FakeAutoScanAdapter(
            rowsPerScroll:
            [
                MakeMidListGrid(firstFullRow: 2),
                MakeMidListGrid(firstFullRow: 3),
            ]);

        var clickedPoints = new List<GridPoint>();
        adapter.OnBeforeClick = pt => clickedPoints.Add(pt);

        var factory = new FakeWorkerFactory();
        var coordinator = new AutoScanCoordinator(adapter, factory);

        AutoScanResult result = await coordinator.RunAsync(FastOptions);

        Assert.False(result.WasHardCancelled);
        Assert.False(result.WasSoftCancelled);
        // 5 full rows from the starting mid-list position downward (R2..R6) = 45 discs.
        Assert.Equal(45, result.CapturedCount);
        Assert.Equal(45, result.Discs.Count);
        Assert.NotEmpty(adapter.ScrollNotchesHistory);
        Assert.All(adapter.ScrollNotchesHistory, notches => Assert.True(notches < 0));
        Assert.DoesNotContain(clickedPoints, pt => pt.Y == 40);

        HashSet<string> actualNames = result.Discs
            .Select(d => d.SetAndSlot?.PlainText ?? string.Empty)
            .ToHashSet(StringComparer.Ordinal);
        Assert.Equal(45, actualNames.Count);
        for (int r = 2; r <= 6; r++)
        {
            for (int c = 0; c < 9; c++)
            {
                Assert.Contains($"TestSet_R{r}C{c} [1]", actualNames);
            }
        }

        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_ReachingBottomWithFullLastRow_FailsScrollOnlyOnceAndNeverDoubleScansBottomRows()
    {
        static Dictionary<GridPoint, string> MakeWideGrid(int startRow)
        {
            var map = new Dictionary<GridPoint, string>();
            for (int r = 0; r < 4; r++)
            {
                for (int c = 0; c < 9; c++)
                {
                    map[new GridPoint(100 + (c * 50), 100 + (r * 100))] = $"R{startRow + r}C{c}";
                }
            }

            return map;
        }

        var adapter = new FakeAutoScanAdapter(
            rowsPerScroll:
            [
                MakeWideGrid(0),
                MakeWideGrid(1),
            ]);

        var clickLog = new List<(int ScrollCount, GridPoint Point)>();
        adapter.OnBeforeClick = pt => clickLog.Add((adapter.ScrollNotchesHistory.Count, pt));

        var factory = new FakeWorkerFactory();
        var coordinator = new AutoScanCoordinator(adapter, factory);

        AutoScanResult result = await coordinator.RunAsync(FastOptions);

        Assert.False(result.WasHardCancelled);
        Assert.False(result.WasSoftCancelled);
        Assert.Equal(45, result.CapturedCount);
        Assert.Equal(45, result.Discs.Count);

        // Exactly 2 scroll calls total: 1 successful scroll (0 -> 1) + 1 failed scroll at bottom (no 2nd failed scroll).
        Assert.Equal(2, adapter.ScrollNotchesHistory.Count);
        Assert.All(adapter.ScrollNotchesHistory, notches => Assert.True(notches < 0));

        // Second-to-last row (R3 at Y=300 on scroll 1) scanned strictly once (9 clicks),
        // followed by only the 2-column bottom-of-list probe on the single failed scroll (scroll 2).
        GridPoint[] expectedRow2 = Enumerable.Range(0, 9).Select(c => new GridPoint(100 + (c * 50), 300)).ToArray();
        GridPoint[] expectedRow3 = Enumerable.Range(0, 9).Select(c => new GridPoint(100 + (c * 50), 400)).ToArray();

        GridPoint[] secondToLastRowScanClicks = clickLog
            .Where(e => e.ScrollCount == 1 && e.Point.Y == 300)
            .Select(e => e.Point)
            .ToArray();
        Assert.Equal(expectedRow2, secondToLastRowScanClicks);

        GridPoint[] failedScrollProbeClicks = clickLog
            .Where(e => e.ScrollCount == 2 && e.Point.Y == 300)
            .Select(e => e.Point)
            .ToArray();
        Assert.Equal(expectedRow2.Take(2), failedScrollProbeClicks);

        // Last row (R4 at Y=400) clicked strictly once col 0 -> col 8.
        GridPoint[] lastRowClicks = clickLog
            .Where(e => e.Point.Y == 400)
            .Select(e => e.Point)
            .ToArray();
        Assert.Equal(expectedRow3, lastRowClicks);

        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_ReachingBottomWithPartialLastRow_FailsScrollOnlyOnceAndNeverDoubleScansBottomRows()
    {
        static Dictionary<GridPoint, string> MakeWideGrid(int startRow, int lastRowDiscCount)
        {
            var map = new Dictionary<GridPoint, string>();
            for (int r = 0; r < 4; r++)
            {
                for (int c = 0; c < 9; c++)
                {
                    string hash = r == 3 && lastRowDiscCount < 9
                        ? $"R{startRow + r}C{Math.Min(c, lastRowDiscCount - 1)}"
                        : $"R{startRow + r}C{c}";
                    map[new GridPoint(100 + (c * 50), 100 + (r * 100))] = hash;
                }
            }

            return map;
        }

        var adapter = new FakeAutoScanAdapter(
            rowsPerScroll:
            [
                MakeWideGrid(0, lastRowDiscCount: 9),
                MakeWideGrid(1, lastRowDiscCount: 3),
            ]);

        var clickLog = new List<(int ScrollCount, GridPoint Point)>();
        adapter.OnBeforeClick = pt => clickLog.Add((adapter.ScrollNotchesHistory.Count, pt));

        var factory = new FakeWorkerFactory();
        var coordinator = new AutoScanCoordinator(adapter, factory);

        AutoScanResult result = await coordinator.RunAsync(FastOptions);

        Assert.False(result.WasHardCancelled);
        Assert.False(result.WasSoftCancelled);
        // 4 full rows (36) + 3 discs on partial last row = 39 discs.
        Assert.Equal(39, result.CapturedCount);
        Assert.Equal(39, result.Discs.Count);

        // Exactly 2 scroll calls total: 1 successful scroll + 1 failed scroll at bottom.
        Assert.Equal(2, adapter.ScrollNotchesHistory.Count);
        Assert.All(adapter.ScrollNotchesHistory, notches => Assert.True(notches < 0));

        // Stops early on the first empty slot (col 3) instead of clicking through cols 4..8.
        GridPoint[] expectedRow3 = Enumerable.Range(0, 4).Select(c => new GridPoint(100 + (c * 50), 400)).ToArray();
        GridPoint[] lastRowClicks = clickLog
            .Where(e => e.Point.Y == 400)
            .Select(e => e.Point)
            .ToArray();
        Assert.Equal(expectedRow3, lastRowClicks);

        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_TrimmedPartialBottomRowLandingOnScrollAnchor_ScansOnlyOccupiedSlotsAndStopsWithoutExtraScroll()
    {
        var initialGrid = new Dictionary<GridPoint, string>();
        for (int r = 0; r < 4; r++)
        {
            for (int c = 0; c < 9; c++)
            {
                initialGrid[new GridPoint(100 + (c * 50), 100 + (r * 100))] = $"R{r}C{c}";
            }
        }

        // After 1 scroll down, bottom-most row (Y=300) is trimmed by grid detection to only its 2 real discs.
        var scrolledGrid = new Dictionary<GridPoint, string>();
        for (int r = 0; r < 2; r++)
        {
            for (int c = 0; c < 9; c++)
            {
                scrolledGrid[new GridPoint(100 + (c * 50), 100 + (r * 100))] = $"R{r + 2}C{c}";
            }
        }

        scrolledGrid[new GridPoint(100, 300)] = "R4C0";
        scrolledGrid[new GridPoint(150, 300)] = "R4C1";

        var adapter = new FakeAutoScanAdapter(rowsPerScroll: [initialGrid, scrolledGrid]);
        var clickLog = new List<GridPoint>();
        adapter.OnBeforeClick = pt => clickLog.Add(pt);

        var factory = new FakeWorkerFactory();
        var coordinator = new AutoScanCoordinator(adapter, factory);

        AutoScanResult result = await coordinator.RunAsync(FastOptions);

        Assert.False(result.WasHardCancelled);
        Assert.False(result.WasSoftCancelled);
        Assert.Equal(0, result.FailedCount);
        // 3 full rows (27) + 2 discs on the trimmed partial bottom row = 29 discs.
        Assert.Equal(29, result.CapturedCount);
        Assert.Equal(29, result.Discs.Count);
        // Must stop immediately after the trimmed partial bottom row without attempting another scroll.
        Assert.Single(adapter.ScrollNotchesHistory);
        // Only the 2 real discs on the partial bottom row were clicked (after the 1 scroll).
        GridPoint[] bottomRowClicksAfterScroll = clickLog.Skip(27).ToArray();
        Assert.Equal([new GridPoint(100, 300), new GridPoint(150, 300)], bottomRowClicksAfterScroll);
        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_EmptySlotReturningNullOnBottomRow_StopsEarlyWithoutFailedScans()
    {
        var grid = new Dictionary<GridPoint, string>();
        for (int r = 0; r < 2; r++)
        {
            for (int c = 0; c < 6; c++)
            {
                grid[new GridPoint(100 + (c * 50), 100 + (r * 100))] = $"R{r}C{c}";
            }
        }

        var adapter = new FakeAutoScanAdapter(rowsPerScroll: [grid])
        {
            ReturnNullForPoint = new GridPoint(200, 200), // col 2 on bottom row returns null (empty space)
        };

        var clickLog = new List<GridPoint>();
        adapter.OnBeforeClick = pt => clickLog.Add(pt);

        var factory = new FakeWorkerFactory();
        var coordinator = new AutoScanCoordinator(adapter, factory);

        AutoScanResult result = await coordinator.RunAsync(FastOptions);

        Assert.False(result.WasHardCancelled);
        Assert.False(result.WasSoftCancelled);
        Assert.Equal(0, result.FailedCount);
        // Row 0 (6 discs) + Row 1 cols 0..1 (2 discs) = 8 discs.
        Assert.Equal(8, result.CapturedCount);
        Assert.Equal(8, result.Discs.Count);
        // Bottom row stops immediately upon hitting the null empty slot at col 2 (never clicks cols 3..5).
        GridPoint[] bottomRowClicks = clickLog.Where(p => p.Y == 200).ToArray();
        Assert.Equal(
            [new GridPoint(100, 200), new GridPoint(150, 200), new GridPoint(200, 200)],
            bottomRowClicks);
        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_MidListWithPartialClippedTopRow_ExcludesClippedRowAndStartsAtLeftmostFullDisc()
    {
        static Dictionary<GridPoint, string> MakeMidListPartialTopGrid(int firstFullRow)
        {
            var map = new Dictionary<GridPoint, string>
            {
                // Partially clipped top row exposing only 3 mid-row rarity badges (missing col 0).
                [new GridPoint(200, 120)] = $"CLIPPED_R{firstFullRow - 1}C2",
                [new GridPoint(350, 120)] = $"CLIPPED_R{firstFullRow - 1}C5",
                [new GridPoint(450, 120)] = $"CLIPPED_R{firstFullRow - 1}C7",
            };

            for (int r = 0; r < 4; r++)
            {
                for (int c = 0; c < 9; c++)
                {
                    map[new GridPoint(100 + (c * 50), 250 + (r * 140))] = $"R{firstFullRow + r}C{c}";
                }
            }

            return map;
        }

        var adapter = new FakeAutoScanAdapter(
            rowsPerScroll:
            [
                MakeMidListPartialTopGrid(firstFullRow: 2),
                MakeMidListPartialTopGrid(firstFullRow: 3),
            ]);

        var clickedPoints = new List<GridPoint>();
        adapter.OnBeforeClick = pt => clickedPoints.Add(pt);

        var factory = new FakeWorkerFactory();
        var coordinator = new AutoScanCoordinator(adapter, factory);

        AutoScanResult result = await coordinator.RunAsync(FastOptions);

        Assert.False(result.WasHardCancelled);
        Assert.False(result.WasSoftCancelled);
        Assert.Equal(45, result.CapturedCount);
        Assert.Equal(45, result.Discs.Count);

        // First click must be strictly (col 0, top full row) = (100, 250), with zero clicks above Y=250.
        Assert.NotEmpty(clickedPoints);
        Assert.Equal(new GridPoint(100, 250), clickedPoints[0]);
        Assert.DoesNotContain(clickedPoints, pt => pt.Y < 250);

        // First row proceeds strictly horizontally left-to-right with no diagonal jumps.
        GridPoint[] expectedFirstRow = Enumerable.Range(0, 9).Select(c => new GridPoint(100 + (c * 50), 250)).ToArray();
        Assert.Equal(expectedFirstRow, clickedPoints.Take(9));

        // Zero upward scroll notches.
        Assert.NotEmpty(adapter.ScrollNotchesHistory);
        Assert.All(adapter.ScrollNotchesHistory, notches => Assert.True(notches < 0));
        Assert.All(adapter.CreatedFrames, f => Assert.True(f.IsDisposed));
    }

    [Fact]
    public async Task RunAsync_MidListCleanFullRows_StartsAtLeftmostRow0WithStrictHorizontalClicksAndZeroUpwardScrolls()
    {
        static Dictionary<GridPoint, string> MakeCleanMidListGrid(int firstVisibleRow)
        {
            var map = new Dictionary<GridPoint, string>();
            for (int r = 0; r < 4; r++)
            {
                for (int c = 0; c < 9; c++)
                {
                    map[new GridPoint(100 + (c * 50), 250 + (r * 140))] = $"R{firstVisibleRow + r}C{c}";
                }
            }

            return map;
        }

        var adapter = new FakeAutoScanAdapter(
            rowsPerScroll:
            [
                MakeCleanMidListGrid(firstVisibleRow: 4),
                MakeCleanMidListGrid(firstVisibleRow: 5),
            ]);

        var clickedPoints = new List<GridPoint>();
        adapter.OnBeforeClick = pt => clickedPoints.Add(pt);

        var factory = new FakeWorkerFactory();
        var coordinator = new AutoScanCoordinator(adapter, factory);

        AutoScanResult result = await coordinator.RunAsync(FastOptions);

        Assert.False(result.WasHardCancelled);
        Assert.False(result.WasSoftCancelled);
        Assert.Equal(45, result.CapturedCount);
        Assert.Equal(45, result.Discs.Count);

        GridPoint[] expectedRow0 = Enumerable.Range(0, 9).Select(c => new GridPoint(100 + (c * 50), 250)).ToArray();
        GridPoint[] expectedRow1 = Enumerable.Range(0, 9).Select(c => new GridPoint(100 + (c * 50), 390)).ToArray();
        GridPoint[] expectedRow2 = Enumerable.Range(0, 9).Select(c => new GridPoint(100 + (c * 50), 530)).ToArray();

        Assert.Equal(expectedRow0.Concat(expectedRow1).Concat(expectedRow2), clickedPoints.Take(27));
        Assert.NotEmpty(adapter.ScrollNotchesHistory);
        Assert.All(adapter.ScrollNotchesHistory, notches => Assert.True(notches < 0));

        HashSet<string> actualNames = result.Discs
            .Select(d => d.SetAndSlot?.PlainText ?? string.Empty)
            .ToHashSet(StringComparer.Ordinal);
        Assert.Equal(45, actualNames.Count);
        for (int r = 4; r <= 8; r++)
        {
            for (int c = 0; c < 9; c++)
            {
                Assert.Contains($"TestSet_R{r}C{c} [1]", actualNames);
            }
        }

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
        private int _gridCallCount;
        private GridPoint _lastClicked;

        public FakeAutoScanAdapter(IReadOnlyList<Dictionary<GridPoint, string>> rowsPerScroll)
        {
            _rowsPerScroll = rowsPerScroll;
        }

        public List<FakeCapturedFrame> CreatedFrames { get; } = [];

        public List<string> SavedFailedReasons { get; } = [];

        public List<int> ScrollNotchesHistory { get; } = [];

        public int BringToFrontCalls { get; private set; }

        public Action<GridPoint>? OnBeforeClick { get; set; }

        public GridPoint? ReturnNullForPoint { get; set; }

        public bool ReturnEmptyGridAfterFirstCall { get; set; }

        public Func<GridPoint, string, string>? HashOverride { get; set; }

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
            ScrollNotchesHistory.Add(notches);
            if (notches < 0 && _scrollIndex + 1 < _rowsPerScroll.Count)
            {
                _scrollIndex++;
            }
        }

        public IReadOnlyList<IReadOnlyList<GridPoint>> CaptureAndDetectGrid(GridRect gridArea)
        {
            _gridCallCount++;
            if (ReturnEmptyGridAfterFirstCall && _gridCallCount > 1)
            {
                return [];
            }

            Dictionary<GridPoint, string> current = _rowsPerScroll[_scrollIndex];
            return current.Keys
                .GroupBy(p => p.Y)
                .OrderBy(g => g.Key)
                .Select(g => (IReadOnlyList<GridPoint>)g.OrderBy(p => p.X).ToList())
                .ToList();
        }

        public ICapturedFrame? TryCaptureDiscCard(GridRect discArea, bool saveDebugImage)
        {
            if (ReturnNullForPoint.HasValue && _lastClicked == ReturnNullForPoint.Value)
            {
                return null;
            }

            Dictionary<GridPoint, string> current = _rowsPerScroll[_scrollIndex];
            string hash = current.TryGetValue(_lastClicked, out string? h) ? h : "UNKNOWN";
            if (HashOverride is not null)
            {
                hash = HashOverride(_lastClicked, hash);
            }

            var frame = new FakeCapturedFrame(hash);
            CreatedFrames.Add(frame);
            return frame;
        }

        public void SaveFailedFrame(ICapturedFrame frame, string reason)
        {
            lock (SavedFailedReasons)
            {
                SavedFailedReasons.Add(reason);
            }
        }
    }

    private sealed class FakeWorkerFactory : IDiscOcrWorkerFactory
    {
        private readonly int _perFrameDelayMs;
        private readonly Func<Exception>? _throwOnProcess;
        private readonly string? _failHash;

        public FakeWorkerFactory(
            int perFrameDelayMs = 0,
            Func<Exception>? throwOnProcess = null,
            string? failHash = null)
        {
            _perFrameDelayMs = perFrameDelayMs;
            _throwOnProcess = throwOnProcess;
            _failHash = failHash;
        }

        public List<FakeWorker> CreatedWorkers { get; } = [];

        public IDiscOcrWorker CreateWorker()
        {
            var worker = new FakeWorker(_perFrameDelayMs, _throwOnProcess, _failHash);
            lock (CreatedWorkers)
            {
                CreatedWorkers.Add(worker);
            }

            return worker;
        }

        public sealed class FakeWorker : IDiscOcrWorker
        {
            private readonly int _delayMs;
            private readonly Func<Exception>? _throwOnProcess;
            private readonly string? _failHash;

            public FakeWorker(int delayMs, Func<Exception>? throwOnProcess, string? failHash)
            {
                _delayMs = delayMs;
                _throwOnProcess = throwOnProcess;
                _failHash = failHash;
            }

            public bool IsDisposed { get; private set; }

            public DiscOcrWorkerResult ProcessFrame(ICapturedFrame frame, CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (_delayMs > 0)
                {
                    Thread.Sleep(_delayMs);
                }

                if (_throwOnProcess is not null)
                {
                    throw _throwOnProcess();
                }

                if (_failHash is not null && string.Equals(frame.Hash, _failHash, StringComparison.Ordinal))
                {
                    return new DiscOcrWorkerResult(false, null, "Simulated OCR failure.");
                }

                var disc = new Disc(
                    SetAndSlot: new DiscSetAndSlot($"TestSet_{frame.Hash} [1]", "TestSet", 1),
                    LevelAndRarity: new DiscLevelAndRarity("Lv. 15/15", 15, DiscRarity.S),
                    MainStat: new DiscMainStat("HP", "hp"),
                    Substats: Array.Empty<DiscSubStat>());
                return new DiscOcrWorkerResult(true, disc, null);
            }

            public void Dispose() => IsDisposed = true;
        }
    }
}
