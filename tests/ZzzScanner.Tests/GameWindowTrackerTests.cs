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
}
