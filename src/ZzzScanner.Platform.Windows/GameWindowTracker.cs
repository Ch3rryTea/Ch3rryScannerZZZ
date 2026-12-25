using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;

namespace ZzzScanner.Platform.Windows;

public sealed class GameWindowTracker
{
    public const string DefaultProcessName = "ZenlessZoneZero";
    public const string DefaultWindowTitle = "ZenlessZoneZero";

    private IntPtr _gameHandle = IntPtr.Zero;

    public bool Enabled { get; set; } = true;

    public bool HasGameHandle => _gameHandle != IntPtr.Zero;

    public static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    public bool IsGameWindowValid() => _gameHandle != IntPtr.Zero && NativeMethods.IsWindow(_gameHandle);

    public bool TryAttachGameProcess()
    {
        _gameHandle = IntPtr.Zero;

        if (!Enabled || !IsAdministrator())
        {
            return false;
        }

        Process[] processes = Process.GetProcessesByName(DefaultProcessName);
        try
        {
            foreach (Process proc in processes)
            {
                try
                {
                    if (string.Equals(proc.MainWindowTitle, DefaultWindowTitle, StringComparison.Ordinal) &&
                        proc.MainWindowHandle != IntPtr.Zero)
                    {
                        _gameHandle = proc.MainWindowHandle;
                        return true;
                    }
                }
                catch (InvalidOperationException)
                {
                    // Process exited during enumeration.
                }
                catch (Win32Exception)
                {
                    // Access denied inspecting process window.
                }
            }
        }
        finally
        {
            foreach (Process proc in processes)
            {
                proc.Dispose();
            }
        }

        return false;
    }

    public void BringGameToFront()
    {
        if (!Enabled || !IsGameWindowValid())
        {
            return;
        }

        if (NativeMethods.IsIconic(_gameHandle))
        {
            _ = NativeMethods.ShowWindow(_gameHandle, NativeMethods.SwRestore);
        }

        _ = NativeMethods.SetForegroundWindow(_gameHandle);
        Thread.Sleep(100);
    }

    public static void BringWindowToFront(IntPtr windowHandle)
    {
        if (windowHandle == IntPtr.Zero)
        {
            return;
        }

        _ = NativeMethods.SetForegroundWindow(windowHandle);
    }

    public bool? IsGameFocused()
    {
        if (!Enabled || !IsGameWindowValid())
        {
            return null;
        }

        IntPtr foreground = NativeMethods.GetForegroundWindow();
        return foreground != IntPtr.Zero && foreground == _gameHandle;
    }

    public bool TryGetGameBounds(out Rectangle bounds)
    {
        bounds = Rectangle.Empty;
        if (!Enabled || !IsGameWindowValid())
        {
            return false;
        }

        bool hasWindowRect = NativeMethods.GetWindowRect(_gameHandle, out NativeRect windowRect);
        bool hasClientRect = NativeMethods.GetClientRect(_gameHandle, out NativeRect clientRect);
        if (!hasWindowRect || !hasClientRect)
        {
            return false;
        }

        return TryCalculateClientBounds(windowRect, clientRect, out bounds);
    }

    public static bool TryCalculateClientBounds(
        NativeRect windowRect,
        NativeRect clientRect,
        out Rectangle bounds)
    {
        int gameWidth = clientRect.Right - clientRect.Left;
        int gameHeight = clientRect.Bottom - clientRect.Top;
        int windowWidth = windowRect.Right - windowRect.Left;
        int windowHeight = windowRect.Bottom - windowRect.Top;

        if (gameWidth <= 0 || gameHeight <= 0 || windowWidth < gameWidth || windowHeight < gameHeight)
        {
            bounds = Rectangle.Empty;
            return false;
        }

        int extraWidth = windowWidth - gameWidth;
        int extraHeight = windowHeight - gameHeight;
        int dropShadowWidth = extraWidth / 2;
        int titleBarHeight = extraHeight - dropShadowWidth;

        bounds = new Rectangle(
            windowRect.Left + dropShadowWidth,
            windowRect.Top + titleBarHeight,
            gameWidth,
            gameHeight);
        return true;
    }
}
