using System.Windows.Interop;

namespace PasswordMacro.Services;

public sealed class HotkeyService : IDisposable
{
    private readonly HwndSource _source;
    private bool _registered;

    public event EventHandler? Pressed;

    public HotkeyService()
    {
        _source = new HwndSource(new HwndSourceParameters("PasswordMacro.Hotkey")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0
        });
        _source.AddHook(WndProc);
    }

    public bool Register(Models.AppSettings settings)
    {
        Unregister();
        if (!settings.ShortcutEnabled)
            return true;

        const uint noRepeat = 0x4000;
        uint modifiers = noRepeat;
        if (settings.RequireControl) modifiers |= NativeMethods.ModControl;
        if (settings.RequireAlt) modifiers |= NativeMethods.ModAlt;
        if (settings.RequireShift) modifiers |= NativeMethods.ModShift;
        var virtualKey = (uint)settings.ShortcutKey.ToUpperInvariant()[0];
        _registered = NativeMethods.RegisterHotKey(_source.Handle, NativeMethods.HotkeyId,
            modifiers, virtualKey);
        return _registered;
    }

    public void Unregister()
    {
        if (!_registered)
            return;
        NativeMethods.UnregisterHotKey(_source.Handle, NativeMethods.HotkeyId);
        _registered = false;
    }

    private nint WndProc(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == NativeMethods.WmHotkey && wParam.ToInt32() == NativeMethods.HotkeyId)
        {
            handled = true;
            Pressed?.Invoke(this, EventArgs.Empty);
        }
        return 0;
    }

    public void Dispose()
    {
        Unregister();
        _source.Dispose();
    }
}
