using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;

namespace ZzzScanner.Platform.Windows;

public interface IGameWindowTracker
{
    bool Enabled { get; set; }

    bool IsGameWindowValid();

    bool BringGameToFront();

    bool? IsGameFocused();

    bool TryGetGameBounds(out Rectangle bounds);
}

public sealed class GameWindowTracker : IGameWindowTracker
{
    public const string DefaultProcessName = "ZenlessZoneZero";
    public const string DefaultWindowTitle = "ZenlessZoneZero";

    private IntPtr _gameHandle = IntPtr.Zero;
    private bool _enabled = true;

    public bool Enabled
    {
        get => Volatile.Read(ref _enabled);
        set => Volatile.Write(ref _enabled, value);
    }

    public bool HasGameHandle => Volatile.Read(ref _gameHandle) != IntPtr.Zero;

    public static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    public bool IsGameWindowValid()
    {
        IntPtr handle = Volatile.Read(ref _gameHandle);
        return handle != IntPtr.Zero && NativeMethods.IsWindow(handle);
    }

    public bool TryAttachGameProcess()
    {
        Volatile.Write(ref _gameHandle, IntPtr.Zero);

        if (!Enabled)
        {
            return false;
        }

        Process[] processes = Process.GetProcessesByName(DefaultProcessName);
        var candidates = new List<(IntPtr Handle, string Title)>();
        try
        {
            foreach (Process proc in processes)
            {
                try
                {
                    if (proc.MainWindowHandle != IntPtr.Zero)
                    {
                        candidates.Add((proc.MainWindowHandle, proc.MainWindowTitle));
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

        IntPtr selected = SelectBestGameWindowHandle(candidates);
        if (selected != IntPtr.Zero)
        {
            Volatile.Write(ref _gameHandle, selected);
            return true;
        }

        return false;
    }

    public static IntPtr SelectBestGameWindowHandle(IEnumerable<(IntPtr Handle, string Title)> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);

        IntPtr fallback = IntPtr.Zero;
        foreach ((IntPtr handle, string title) in candidates)
        {
            if (handle == IntPtr.Zero)
            {
                continue;
            }

            if (string.Equals(title, DefaultWindowTitle, StringComparison.Ordinal))
            {
                return handle;
            }

            if (fallback == IntPtr.Zero)
            {
                fallback = handle;
            }
        }

        return fallback;
    }

    public bool BringGameToFront()
    {
        IntPtr handle = Volatile.Read(ref _gameHandle);
        if (!Enabled || handle == IntPtr.Zero || !NativeMethods.IsWindow(handle))
        {
            return false;
        }

        if (NativeMethods.IsIconic(handle))
        {
            _ = NativeMethods.ShowWindow(handle, NativeMethods.SwRestore);
        }

        _ = NativeMethods.SetForegroundWindow(handle);

        long deadline = Environment.TickCount64 + 250;
        while (NativeMethods.GetForegroundWindow() != handle && Environment.TickCount64 < deadline)
        {
            Thread.Sleep(15);
        }

        return NativeMethods.GetForegroundWindow() == handle;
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
        IntPtr handle = Volatile.Read(ref _gameHandle);
        if (!Enabled || handle == IntPtr.Zero || !NativeMethods.IsWindow(handle))
        {
            return null;
        }

        IntPtr foreground = NativeMethods.GetForegroundWindow();
        return foreground != IntPtr.Zero && foreground == handle;
    }

    public bool TryGetGameBounds(out Rectangle bounds)
    {
        bounds = Rectangle.Empty;
        IntPtr handle = Volatile.Read(ref _gameHandle);
        if (!Enabled || handle == IntPtr.Zero || !NativeMethods.IsWindow(handle))
        {
            return false;
        }

        if (!NativeMethods.GetClientRect(handle, out NativeRect clientRect))
        {
            return false;
        }

        var origin = new NativePoint { X = clientRect.Left, Y = clientRect.Top };
        if (!NativeMethods.ClientToScreen(handle, ref origin))
        {
            return false;
        }

        return TryCalculateClientBoundsFromOrigin(new Point(origin.X, origin.Y), clientRect, out bounds);
    }

    public static bool TryCalculateClientBoundsFromOrigin(
        Point clientOrigin,
        NativeRect clientRect,
        out Rectangle bounds)
    {
        int gameWidth = clientRect.Right - clientRect.Left;
        int gameHeight = clientRect.Bottom - clientRect.Top;

        if (gameWidth <= 0 || gameHeight <= 0)
        {
            bounds = Rectangle.Empty;
            return false;
        }

        bounds = new Rectangle(clientOrigin.X, clientOrigin.Y, gameWidth, gameHeight);
        return true;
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
