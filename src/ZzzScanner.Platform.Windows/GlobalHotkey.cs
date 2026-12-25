using System.Runtime.InteropServices;

namespace ZzzScanner.Platform.Windows;

public sealed class GlobalHotkey : IDisposable
{
    public const int HotkeyMessageId = NativeMethods.WmHotkey;

    private readonly IntPtr _windowHandle;
    private readonly int _virtualKey;
    private bool _registered;
    private bool _disposed;

    public GlobalHotkey(IntPtr windowHandle, int id, Keys key)
    {
        if (windowHandle == IntPtr.Zero)
        {
            throw new ArgumentException("Window handle cannot be zero.", nameof(windowHandle));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);

        _windowHandle = windowHandle;
        Id = id;
        _virtualKey = (int)key;
    }

    public int Id { get; }

    public int LastWin32Error { get; private set; }

    public bool Register()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_registered)
        {
            LastWin32Error = 0;
            return true;
        }

        _registered = NativeMethods.RegisterHotKey(_windowHandle, Id, 0, _virtualKey);
        LastWin32Error = _registered ? 0 : Marshal.GetLastWin32Error();
        return _registered;
    }

    public void Unregister()
    {
        if (!_registered)
        {
            return;
        }

        bool unregistered = NativeMethods.UnregisterHotKey(_windowHandle, Id);
        LastWin32Error = unregistered ? 0 : Marshal.GetLastWin32Error();
        _registered = false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Unregister();
        _disposed = true;
    }
}
