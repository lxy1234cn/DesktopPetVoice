using System.Windows.Interop;
using DesktopPetVoice.Interop;

namespace DesktopPetVoice.Services;

/// <summary>在独立的消息窗口中注册全局热键，不依赖任何可见窗口。</summary>
public sealed class HotkeyService : IDisposable
{
    private const int HotkeyId = 0x1001;

    private readonly HwndSource _source;
    private bool _registered;
    private string? _current;

    public event Action? Pressed;

    public string? LastError { get; private set; }

    public HotkeyService()
    {
        var parameters = new HwndSourceParameters("DesktopPetVoiceHotkeyWindow")
        {
            Width = 0,
            Height = 0,
            ParentWindow = new IntPtr(-3), // HWND_MESSAGE
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
    }

    /// <summary>尝试注册新热键。失败时保留并恢复原来的注册，返回 false。</summary>
    public bool TryRegister(string hotkey, out string error)
    {
        error = "";
        if (!HotkeyParser.TryParse(hotkey, out var modifiers, out var vk))
        {
            error = "热键格式无效";
            LastError = error;
            return false;
        }

        var previous = _registered ? _current : null;
        if (_registered)
        {
            NativeMethods.UnregisterHotKey(_source.Handle, HotkeyId);
            _registered = false;
        }

        if (NativeMethods.RegisterHotKey(_source.Handle, HotkeyId, modifiers, vk))
        {
            _registered = true;
            _current = hotkey;
            LastError = null;
            return true;
        }

        error = $"热键 {hotkey} 注册失败（可能被其他程序占用）";
        LastError = error;

        if (previous != null && HotkeyParser.TryParse(previous, out var oldModifiers, out var oldVk)
            && NativeMethods.RegisterHotKey(_source.Handle, HotkeyId, oldModifiers, oldVk))
        {
            _registered = true;
            _current = previous;
        }

        return false;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY)
        {
            handled = true;
            Pressed?.Invoke();
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_registered)
        {
            NativeMethods.UnregisterHotKey(_source.Handle, HotkeyId);
            _registered = false;
        }

        _source.RemoveHook(WndProc);
        _source.Dispose();
    }
}
