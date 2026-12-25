using System.Drawing;
using Xunit;
using ZzzScanner.App;
using ZzzScanner.Core;
using ZzzScanner.Platform.Windows;

namespace ZzzScanner.Tests;

public sealed class Win32AutoScanCaptureAdapterTests
{
    private static readonly Rectangle InitialGameBounds = new(100, 80, 1920, 1080);

    [Fact]
    public void InputOperations_WhenGameWindowClosed_ThrowWithoutSendingInput()
    {
        string tempDir = CreateTempDir();
        try
        {
            var tracker = new FakeGameWindowTracker
            {
                WindowValid = false,
                Focused = true,
                Bounds = InitialGameBounds,
            };

            int inputCalls = 0;
            var adapter = new Win32AutoScanCaptureAdapter(
                tracker,
                InitialGameBounds,
                tempDir,
                new FileLogger(tempDir),
                moveCursorAction: (_, _) => inputCalls++,
                leftClickAction: (_, _) => inputCalls++,
                scrollVerticalAction: (_, _, _) => inputCalls++);

            Assert.Throws<InvalidOperationException>(() => adapter.MoveCursor(new GridPoint(200, 200)));
            Assert.Throws<InvalidOperationException>(() => adapter.LeftClick(new GridPoint(200, 200)));
            Assert.Throws<InvalidOperationException>(() => adapter.ScrollVertical(new GridPoint(200, 200), -1));
            Assert.Equal(0, inputCalls);
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    [Fact]
    public void InputOperations_WhenGameLosesFocus_ThrowWithoutSendingInput()
    {
        string tempDir = CreateTempDir();
        try
        {
            var tracker = new FakeGameWindowTracker
            {
                WindowValid = true,
                Focused = false,
                Bounds = InitialGameBounds,
            };

            int inputCalls = 0;
            var adapter = new Win32AutoScanCaptureAdapter(
                tracker,
                InitialGameBounds,
                tempDir,
                new FileLogger(tempDir),
                moveCursorAction: (_, _) => inputCalls++,
                leftClickAction: (_, _) => inputCalls++,
                scrollVerticalAction: (_, _, _) => inputCalls++);

            Assert.Throws<InvalidOperationException>(() => adapter.MoveCursor(new GridPoint(200, 200)));
            Assert.Throws<InvalidOperationException>(() => adapter.LeftClick(new GridPoint(200, 200)));
            Assert.Throws<InvalidOperationException>(() => adapter.ScrollVertical(new GridPoint(200, 200), -1));
            Assert.Equal(0, inputCalls);
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    [Fact]
    public void InputOperationsAndBringToFront_WhenGameMovesOrResizesMidScan_ThrowInvalidOperationException()
    {
        string tempDir = CreateTempDir();
        try
        {
            var tracker = new FakeGameWindowTracker
            {
                WindowValid = true,
                Focused = true,
                BringToFrontResult = true,
                Bounds = new Rectangle(120, 80, 1920, 1080),
            };

            int inputCalls = 0;
            var adapter = new Win32AutoScanCaptureAdapter(
                tracker,
                InitialGameBounds,
                tempDir,
                new FileLogger(tempDir),
                moveCursorAction: (_, _) => inputCalls++,
                leftClickAction: (_, _) => inputCalls++,
                scrollVerticalAction: (_, _, _) => inputCalls++);

            Assert.Throws<InvalidOperationException>(() => adapter.BringGameToFront());
            Assert.Throws<InvalidOperationException>(() => adapter.MoveCursor(new GridPoint(200, 200)));
            Assert.Throws<InvalidOperationException>(() => adapter.LeftClick(new GridPoint(200, 200)));
            Assert.Throws<InvalidOperationException>(() => adapter.ScrollVertical(new GridPoint(200, 200), -1));
            Assert.Equal(0, inputCalls);
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    [Fact]
    public void BringGameToFront_WhenFocusFails_ThrowsInvalidOperationException()
    {
        string tempDir = CreateTempDir();
        try
        {
            var tracker = new FakeGameWindowTracker
            {
                WindowValid = true,
                Focused = false,
                BringToFrontResult = false,
                Bounds = InitialGameBounds,
            };

            var adapter = new Win32AutoScanCaptureAdapter(
                tracker,
                InitialGameBounds,
                tempDir,
                new FileLogger(tempDir));

            Assert.Throws<InvalidOperationException>(() => adapter.BringGameToFront());
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    [Fact]
    public void InputOperations_WhenWindowTrackingDisabled_SkipFocusAndBoundsChecks()
    {
        string tempDir = CreateTempDir();
        try
        {
            var tracker = new FakeGameWindowTracker
            {
                Enabled = false,
                WindowValid = false,
                Focused = false,
                Bounds = Rectangle.Empty,
            };

            int moveCalls = 0;
            int clickCalls = 0;
            int scrollCalls = 0;
            var adapter = new Win32AutoScanCaptureAdapter(
                tracker,
                InitialGameBounds,
                tempDir,
                new FileLogger(tempDir),
                moveCursorAction: (_, _) => moveCalls++,
                leftClickAction: (_, _) => clickCalls++,
                scrollVerticalAction: (_, _, _) => scrollCalls++);

            adapter.BringGameToFront();
            adapter.MoveCursor(new GridPoint(10, 20));
            adapter.LeftClick(new GridPoint(10, 20));
            adapter.ScrollVertical(new GridPoint(10, 20), -1);

            Assert.Equal(1, moveCalls);
            Assert.Equal(1, clickCalls);
            Assert.Equal(1, scrollCalls);
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    [Fact]
    public async Task SaveFailedFrame_ConcurrentCalls_WritesUniqueFilesWithoutCollisions()
    {
        string tempDir = CreateTempDir();
        try
        {
            var tracker = new FakeGameWindowTracker();
            var adapter = new Win32AutoScanCaptureAdapter(
                tracker,
                InitialGameBounds,
                tempDir,
                new FileLogger(tempDir));

            const int workerCount = 12;
            Task[] tasks = Enumerable.Range(0, workerCount)
                .Select(i => Task.Run(() =>
                {
                    using var bitmap = new Bitmap(8, 8);
                    using var frame = new BitmapCapturedFrame(bitmap, $"HASH_{i}");
                    adapter.SaveFailedFrame(frame, $"Simulated failure {i}");
                }))
                .ToArray();

            await Task.WhenAll(tasks);

            string[] savedFiles = Directory.GetFiles(tempDir, "zzz_failed_*.png");
            Assert.Equal(workerCount, savedFiles.Length);
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    private static string CreateTempDir() =>
        Path.Combine(Path.GetTempPath(), $"zzz_adapter_test_{Guid.NewGuid():N}");

    private static void CleanupTempDir(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }

    private sealed class FakeGameWindowTracker : IGameWindowTracker
    {
        public bool Enabled { get; set; } = true;

        public bool WindowValid { get; set; } = true;

        public bool? Focused { get; set; } = true;

        public bool BringToFrontResult { get; set; } = true;

        public Rectangle Bounds { get; set; } = InitialGameBounds;

        public bool IsGameWindowValid() => WindowValid;

        public bool BringGameToFront() => BringToFrontResult;

        public bool? IsGameFocused() => Focused;

        public bool TryGetGameBounds(out Rectangle bounds)
        {
            if (Bounds == Rectangle.Empty)
            {
                bounds = Rectangle.Empty;
                return false;
            }

            bounds = Bounds;
            return true;
        }
    }
}
