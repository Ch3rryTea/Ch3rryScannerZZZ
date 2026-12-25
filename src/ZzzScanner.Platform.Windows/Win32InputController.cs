using System.ComponentModel;
using System.Runtime.InteropServices;

namespace ZzzScanner.Platform.Windows;

public static class Win32InputController
{
    public static int GetNativeInputStructSize() => Marshal.SizeOf<NativeInput>();

    public static void MoveCursor(int x, int y)
    {
        SetCursorPositionOrThrow(x, y);
    }

    public static void LeftClickAt(int x, int y)
    {
        SetCursorPositionOrThrow(x, y);
        int cbSize = Marshal.SizeOf<NativeInput>();

        var down = new NativeInput
        {
            Type = NativeMethods.InputMouse,
            MouseInput = new NativeMouseInput
            {
                DwFlags = NativeMethods.MouseEventfLeftDown,
            },
        };
        SendSingleInputOrThrow(ref down, cbSize, "left-button down");

        var up = new NativeInput
        {
            Type = NativeMethods.InputMouse,
            MouseInput = new NativeMouseInput
            {
                DwFlags = NativeMethods.MouseEventfLeftUp,
            },
        };
        SendSingleInputOrThrow(ref up, cbSize, "left-button up");
    }

    public static void ScrollVerticalAt(int x, int y, int notches)
    {
        SetCursorPositionOrThrow(x, y);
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
        SendSingleInputOrThrow(ref scroll, cbSize, "mouse wheel scroll");
    }

    private static void SetCursorPositionOrThrow(int x, int y)
    {
        if (!NativeMethods.SetCursorPos(x, y))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"SetCursorPos({x}, {y}) failed.");
        }
    }

    private static void SendSingleInputOrThrow(ref NativeInput input, int cbSize, string operation)
    {
        uint sent = NativeMethods.SendInput(1, ref input, cbSize);
        if (sent != 1)
        {
            throw new Win32Exception(
                Marshal.GetLastWin32Error(),
                $"SendInput failed during {operation} (sent {sent}/1 events; input may be blocked by UIPI or desktop state).");
        }
    }
}
