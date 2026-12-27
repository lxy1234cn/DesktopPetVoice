using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopPetVoice.Core;
using DesktopPetVoice.Interop;
using DesktopPetVoice.Models;
using DesktopPetVoice.Services;

namespace DesktopPetVoice.Views;

/// <summary>非人形几何桌宠：显示状态；左键开始/结束听写；右键打开管理窗口；拖动保存位置。</summary>
public partial class PetWindow : Window
{
    private const int PetClickDebounceMs = 300;
    private const long InitialClickTick = -10000;

    private readonly AppSettings _settings;
    private readonly SettingsStore _store;
    private readonly Func<float> _levelProvider;
    private readonly Action _toggleDictation;
    private readonly Action _openManagement;
    private readonly DispatcherTimer _timer;
    private readonly DateTime _started = DateTime.UtcNow;

    private HwndSource? _hwndSource;
    private DictationState _state = DictationState.Idle;
    private Point _downPoint;
    private bool _dragging;
    private long _lastPetClickTick = InitialClickTick;
    private DateTime _feedbackUntil = DateTime.MinValue;
    private bool _feedbackSuccess;
    private Color _lastBodyColor = Colors.Transparent;

    public PetWindow(
        AppSettings settings,
        SettingsStore store,
        Func<float> levelProvider,
        Action toggleDictation,
        Action openManagement)
    {
        InitializeComponent();
        _settings = settings;
        _store = store;
        _levelProvider = levelProvider;
        _toggleDictation = toggleDictation;
        _openManagement = openManagement;

        ApplySavedPosition();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _timer.Tick += (_, _) => UpdateVisual();
        _timer.Start();
        UpdateVisual();
    }

    public void SetState(DictationState state)
    {
        _state = state;
        if (state != DictationState.Idle)
        {
            _feedbackUntil = DateTime.MinValue;
        }

        UpdateVisual();
    }

    public void ShowFeedback(bool success)
    {
        _feedbackSuccess = success;
        _feedbackUntil = DateTime.UtcNow.AddMilliseconds(800);
        UpdateVisual();
    }

    private void ApplySavedPosition()
    {
        var left = _settings.PetLeft ?? SystemParameters.WorkArea.Right - Width - 24;
        var top = _settings.PetTop ?? SystemParameters.WorkArea.Bottom - Height - 24;
        Left = ClampToVirtualScreen(left, SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenWidth, Width);
        Top = ClampToVirtualScreen(top, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenHeight, Height);
    }

    private static double ClampToVirtualScreen(double value, double screenStart, double screenLength, double size)
    {
        var min = screenStart;
        var max = Math.Max(min, screenStart + screenLength - size);
        return Math.Clamp(value, min, max);
    }

    private void SavePosition()
    {
        _settings.PetLeft = Left;
        _settings.PetTop = Top;
        _store.Save(_settings);
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _downPoint = e.GetPosition(this);
        _dragging = false;
        (sender as UIElement)?.CaptureMouse();
        e.Handled = true;
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        var element = sender as UIElement;
        if (element == null || e.LeftButton != MouseButtonState.Pressed || !element.IsMouseCaptured || _dragging) return;

        var point = e.GetPosition(this);
        if (Math.Abs(point.X - _downPoint.X) < 4 && Math.Abs(point.Y - _downPoint.Y) < 4) return;

        _dragging = true;
        element.ReleaseMouseCapture();
        try
        {
            DragMove();
        }
        catch
        {
            // 拖动被系统取消时忽略。
        }

        Left = ClampToVirtualScreen(Left, SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenWidth, Width);
        Top = ClampToVirtualScreen(Top, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenHeight, Height);
        SavePosition();
    }

    private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is UIElement element && element.IsMouseCaptured) element.ReleaseMouseCapture();

        var clicked = !_dragging;
        _dragging = false;
        if (clicked)
        {
            e.Handled = true;
            var now = Environment.TickCount64;
            if (now - _lastPetClickTick < PetClickDebounceMs) return;
            _lastPetClickTick = now;
            _toggleDictation();
        }
    }

    private void OnMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        _openManagement();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new WindowInteropHelper(this).Handle;
        var exStyle = NativeMethods.GetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE).ToInt64();
        NativeMethods.SetWindowLongPtr(
            handle, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle | NativeMethods.WS_EX_NOACTIVATE));

        _hwndSource = HwndSource.FromHwnd(handle);
        _hwndSource?.AddHook(NoActivateHook);
    }

    private IntPtr NoActivateHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_MOUSEACTIVATE)
        {
            handled = true;
            return new IntPtr(NativeMethods.MA_NOACTIVATE);
        }

        return IntPtr.Zero;
    }

    private void UpdateVisual()
    {
        var now = DateTime.UtcNow;
        var feedback = now < _feedbackUntil;

        Color bodyColor;
        double bodyScale;
        double dotScale;
        var elapsed = (now - _started).TotalMilliseconds;

        if (feedback)
        {
            bodyColor = _feedbackSuccess ? ColorFromHex("#3FCB8E") : ColorFromHex("#F15B5B");
            bodyScale = 1.06;
            dotScale = 1.0;
        }
        else
        {
            switch (_state)
            {
                case DictationState.Recording:
                    bodyColor = ColorFromHex("#FF9F43");
                    var level = Math.Clamp(_levelProvider(), 0f, 0.35f);
                    bodyScale = 1 + Math.Min(0.22, level * 1.4) + 0.025 * Math.Sin(elapsed / 80.0);
                    dotScale = 1 + Math.Min(0.6, level * 3);
                    break;
                case DictationState.Recognizing:
                    bodyColor = ColorFromHex("#F7C948");
                    bodyScale = 1 + 0.04 * Math.Sin(elapsed / 160.0);
                    dotScale = 0.6 + 0.4 * Math.Abs(Math.Sin(elapsed / 180.0));
                    break;
                default:
                    bodyColor = ColorFromHex("#5B8CFF");
                    bodyScale = 1 + 0.02 * Math.Sin(elapsed / 700.0);
                    dotScale = 1;
                    break;
            }
        }

        if (bodyColor != _lastBodyColor)
        {
            _lastBodyColor = bodyColor;
            var bodyBrush = new SolidColorBrush(bodyColor);
            bodyBrush.Freeze();
            Body.Fill = bodyBrush;
            Glow.Fill = bodyBrush;
        }

        BodyScale.ScaleX = bodyScale;
        BodyScale.ScaleY = bodyScale;
        DotScale.ScaleX = dotScale;
        DotScale.ScaleY = dotScale;
    }

    private static Color ColorFromHex(string hex)
    {
        return (Color)ColorConverter.ConvertFromString(hex);
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        _hwndSource?.RemoveHook(NoActivateHook);
        _hwndSource = null;
        base.OnClosed(e);
    }
}
