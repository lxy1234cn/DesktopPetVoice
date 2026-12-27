using System.ComponentModel;
using System.Runtime.InteropServices;
using DesktopPetVoice.Interop;

namespace DesktopPetVoice.Services;

/// <summary>低级键盘钩子：观察双击右 Ctrl。不拦截或抑制任何按键，右键 Ctrl 仍可正常使用。</summary>
public sealed class KeyboardTriggerService : IDisposable
{
    private readonly NativeMethods.LowLevelKeyboardProc _hookProc;
    private readonly RightCtrlDoubleTapDetector _detector = new();
    private IntPtr _hook;

    public event Action? Triggered;

    public bool IsInstalled => _hook != IntPtr.Zero;
    public string? LastError { get; private set; }

    public KeyboardTriggerService()
    {
        _hookProc = HookProc;
    }

    public void Start()
    {
        if (_hook != IntPtr.Zero) return;

        LastError = null;
        _hook = NativeMethods.SetWindowsHookExW(
            NativeMethods.WH_KEYBOARD_LL,
            _hookProc,
            NativeMethods.GetModuleHandleW(null),
            0);

        if (_hook == IntPtr.Zero)
        {
            var error = Marshal.GetLastWin32Error();
            LastError = "无法安装键盘监听: " + new Win32Exception(error).Message;
        }
    }

    private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var data = Marshal.PtrToStructure<NativeMethods.KBDLLHOOKSTRUCT>(lParam);

            // 忽略程序模拟出来的按键事件，避免自动化/本程序注入误触发。
            if ((data.flags & NativeMethods.LLKHF_INJECTED) == 0)
            {
                var message = unchecked((int)wParam.ToInt64());
                var isExtended = (data.flags & NativeMethods.LLKHF_EXTENDED) != 0;
                var now = Environment.TickCount64;
                var triggered = false;

                if (message is NativeMethods.WM_KEYDOWN or NativeMethods.WM_SYSKEYDOWN)
                {
                    triggered = _detector.KeyDown(data.vkCode, isExtended, now);
                }
                else if (message is NativeMethods.WM_KEYUP or NativeMethods.WM_SYSKEYUP)
                {
                    triggered = _detector.KeyUp(data.vkCode, isExtended, now);
                }

                if (triggered)
                {
                    try
                    {
                        Triggered?.Invoke();
                    }
                    catch
                    {
                        // 监听回调里不能让单个处理异常破坏钩子。
                    }
                }
            }
        }

        return NativeMethods.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hook == IntPtr.Zero) return;
        NativeMethods.UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }
}
