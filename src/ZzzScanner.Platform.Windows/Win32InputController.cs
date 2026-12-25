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

        NativeInput[] click =
        [
            new()
            {
                Type = NativeMethods.InputMouse,
                MouseInput = new NativeMouseInput
                {
                    DwFlags = NativeMethods.MouseEventfLeftDown,
                },
            },
            new()
            {
                Type = NativeMethods.InputMouse,
                MouseInput = new NativeMouseInput
                {
                    DwFlags = NativeMethods.MouseEventfLeftUp,
                },
            },
        ];

        uint sent = NativeMethods.SendInput((uint)click.Length, ref click[0], cbSize);
        if (sent != click.Length)
        {
            throw new Win32Exception(
                Marshal.GetLastWin32Error(),
                $"SendInput failed during left click (sent {sent}/2 events; input may be blocked by UIPI or desktop state).");
        }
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

        // Mixed-DPI multi-monitor transitions can land on the wrong pixel on the first SetCursorPos call.
        if (NativeMethods.GetCursorPos(out NativePoint actual) && (actual.X != x || actual.Y != y))
        {
            if (!NativeMethods.SetCursorPos(x, y))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), $"Second SetCursorPos({x}, {y}) failed.");
            }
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
