namespace ScreenTranslate.App.Interop;

/// <summary>Hidden message window that owns the global hotkey registration and raises <see cref="HotkeyPressed"/>.</summary>
internal sealed class HotkeyWindow : NativeWindow, IDisposable
{
    private const int WmHotkey = 0x0312;
    private const int HotkeyId = 0x5354;

    private bool _registered;
    private bool _disposed;

    public HotkeyWindow()
    {
        CreateHandle(new CreateParams { Caption = "ScreenTranslate.HotkeyWindow" });
    }

    public event Action? HotkeyPressed;

    public bool TryRegister(uint modifiers, uint virtualKey)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _registered = NativeMethods.RegisterHotKey(Handle, HotkeyId, modifiers | NativeMethods.ModNoRepeat, virtualKey);
        return _registered;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_registered)
        {
            NativeMethods.UnregisterHotKey(Handle, HotkeyId);
            _registered = false;
        }

        if (Handle != IntPtr.Zero)
        {
            DestroyHandle();
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey && m.WParam.ToInt64() == HotkeyId)
        {
            HotkeyPressed?.Invoke();
            return;
        }

        base.WndProc(ref m);
    }
}
