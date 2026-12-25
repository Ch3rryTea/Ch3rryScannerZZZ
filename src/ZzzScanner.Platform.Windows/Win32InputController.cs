using System.Runtime.InteropServices;

namespace ZzzScanner.Platform.Windows;

public static class Win32InputController
{
    public static int GetNativeInputStructSize() => Marshal.SizeOf<NativeInput>();

    public static void MoveCursor(int x, int y)
    {
        _ = NativeMethods.SetCursorPos(x, y);
    }

    public static void LeftClickAt(int x, int y)
    {
        _ = NativeMethods.SetCursorPos(x, y);
        int cbSize = Marshal.SizeOf<NativeInput>();

        var down = new NativeInput
        {
            Type = NativeMethods.InputMouse,
            MouseInput = new NativeMouseInput
            {
                DwFlags = NativeMethods.MouseEventfLeftDown,
            },
        };
        _ = NativeMethods.SendInput(1, ref down, cbSize);

        var up = new NativeInput
        {
            Type = NativeMethods.InputMouse,
            MouseInput = new NativeMouseInput
            {
                DwFlags = NativeMethods.MouseEventfLeftUp,
            },
        };
        _ = NativeMethods.SendInput(1, ref up, cbSize);
    }

    public static void ScrollVerticalAt(int x, int y, int notches)
    {
        _ = NativeMethods.SetCursorPos(x, y);
        int cbSize = Marshal.SizeOf<NativeInput>();

        var scroll = new NativeInput
        {
            Type = NativeMethods.InputMouse,
            MouseInput = new NativeMouseInput
            {
                DwFlags = NativeMethods.MouseEventfWheel,
                MouseData = unchecked((uint)(notches * NativeMethods.WheelDelta)),
            },
        };
        _ = NativeMethods.SendInput(1, ref scroll, cbSize);
    }
}
