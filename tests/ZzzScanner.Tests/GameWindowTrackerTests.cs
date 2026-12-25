using System.Drawing;
using Xunit;
using ZzzScanner.Platform.Windows;

namespace ZzzScanner.Tests;

public sealed class GameWindowTrackerTests
{
    [Fact]
    public void TryCalculateClientBounds_WindowedWithDropShadowAndTitleBar_ComputesExactClientArea()
    {
        var windowRect = new NativeRect(Left: 100, Top: 50, Right: 2036, Bottom: 1169);
        var clientRect = new NativeRect(Left: 0, Top: 0, Right: 1920, Bottom: 1080);

        bool ok = GameWindowTracker.TryCalculateClientBounds(windowRect, clientRect, out Rectangle bounds);

        Assert.True(ok);
        Assert.Equal(new Rectangle(108, 81, 1920, 1080), bounds);
    }

    [Fact]
    public void TryCalculateClientBounds_BorderlessFullscreen_ReturnsFullBounds()
    {
        var windowRect = new NativeRect(Left: 0, Top: 0, Right: 1920, Bottom: 1080);
        var clientRect = new NativeRect(Left: 0, Top: 0, Right: 1920, Bottom: 1080);

        bool ok = GameWindowTracker.TryCalculateClientBounds(windowRect, clientRect, out Rectangle bounds);

        Assert.True(ok);
        Assert.Equal(new Rectangle(0, 0, 1920, 1080), bounds);
    }

    [Fact]
    public void TryCalculateClientBounds_ZeroSizeClient_ReturnsFalse()
    {
        var windowRect = new NativeRect(Left: 0, Top: 0, Right: 1920, Bottom: 1080);
        var clientRect = new NativeRect(Left: 0, Top: 0, Right: 0, Bottom: 0);

        bool ok = GameWindowTracker.TryCalculateClientBounds(windowRect, clientRect, out Rectangle bounds);

        Assert.False(ok);
        Assert.Equal(Rectangle.Empty, bounds);
    }

    [Fact]
    public void TryCalculateClientBoundsFromOrigin_MultiMonitorOrigin_ReturnsExactClientArea()
    {
        var clientOrigin = new Point(-1820, 42);
        var clientRect = new NativeRect(Left: 0, Top: 0, Right: 1920, Bottom: 1080);

        bool ok = GameWindowTracker.TryCalculateClientBoundsFromOrigin(clientOrigin, clientRect, out Rectangle bounds);

        Assert.True(ok);
        Assert.Equal(new Rectangle(-1820, 42, 1920, 1080), bounds);
    }

    [Fact]
    public void TryCalculateClientBoundsFromOrigin_ZeroSizeClient_ReturnsFalse()
    {
        var clientOrigin = new Point(100, 100);
        var clientRect = new NativeRect(Left: 0, Top: 0, Right: 0, Bottom: 1080);

        bool ok = GameWindowTracker.TryCalculateClientBoundsFromOrigin(clientOrigin, clientRect, out Rectangle bounds);

        Assert.False(ok);
        Assert.Equal(Rectangle.Empty, bounds);
    }

    [Fact]
    public void SelectBestGameWindowHandle_PrefersExactTitleAndFallsBackToLocalizedTitle()
    {
        IntPtr exact = GameWindowTracker.SelectBestGameWindowHandle(
        [
            (new IntPtr(101), "绝区零"),
            (new IntPtr(202), GameWindowTracker.DefaultWindowTitle),
        ]);
        Assert.Equal(new IntPtr(202), exact);

        IntPtr localized = GameWindowTracker.SelectBestGameWindowHandle(
        [
            (IntPtr.Zero, string.Empty),
            (new IntPtr(303), "ゼンレスゾーンゼロ"),
        ]);
        Assert.Equal(new IntPtr(303), localized);

        IntPtr none = GameWindowTracker.SelectBestGameWindowHandle([]);
        Assert.Equal(IntPtr.Zero, none);
    }

    [Fact]
    public void GlobalHotkey_ValidatesArgumentsAndIsIdempotentOnUnregisterAndDispose()
    {
        Assert.Throws<ArgumentException>(() => new GlobalHotkey(IntPtr.Zero, 1, System.Windows.Forms.Keys.Escape));
        Assert.Throws<ArgumentOutOfRangeException>(() => new GlobalHotkey(new IntPtr(1234), 0, System.Windows.Forms.Keys.Escape));
        Assert.Throws<ArgumentOutOfRangeException>(() => new GlobalHotkey(new IntPtr(1234), -5, System.Windows.Forms.Keys.Escape));

        var hotkey = new GlobalHotkey(new IntPtr(1234), 2, System.Windows.Forms.Keys.Escape);
        hotkey.Unregister();
        hotkey.Dispose();
        hotkey.Dispose();
        Assert.Throws<ObjectDisposedException>(() => hotkey.Register());
    }
}
