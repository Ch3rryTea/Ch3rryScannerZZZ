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

    public bool Register()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_registered)
        {
            return true;
        }

        _registered = NativeMethods.RegisterHotKey(_windowHandle, Id, 0, _virtualKey);
        return _registered;
    }

    public void Unregister()
    {
        if (!_registered)
        {
            return;
        }

        _ = NativeMethods.UnregisterHotKey(_windowHandle, Id);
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
