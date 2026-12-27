using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using DesktopPetVoice.Core;
using DesktopPetVoice.Interop;
using DesktopPetVoice.Models;
using DesktopPetVoice.Services;

namespace DesktopPetVoice.Views;

/// <summary>管理窗口：状态、设置、最近转写；关闭只是隐藏。</summary>
public partial class ManagementWindow : Window
{
    private readonly AppSettings _settings;
    private readonly SettingsStore _store;
    private readonly HotkeyService _hotkey;
    private readonly KeyboardTriggerService _keyboardTrigger;
    private readonly SpeechRecognizer _recognizer;
    private readonly DictationController _controller;
    private IntPtr _returnToWindow;

    public ManagementWindow(
        AppSettings settings,
        SettingsStore store,
        HotkeyService hotkey,
        KeyboardTriggerService keyboardTrigger,
        SpeechRecognizer recognizer,
        DictationController controller)
    {
        InitializeComponent();
        _settings = settings;
        _store = store;
        _hotkey = hotkey;
        _keyboardTrigger = keyboardTrigger;
        _recognizer = recognizer;
        _controller = controller;

        HistoryList.ItemsSource = _controller.History;
        _recognizer.StatusChanged += OnRecognizerStatusChanged;
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) RefreshFromSettings();
        };
        Closing += OnWindowClosing;
        RefreshFromSettings();
    }

    private sealed record MicChoice(string Text, int Number)
    {
        public override string ToString() => Text;
    }

    private sealed record SilenceChoice(string Text, int Ms)
    {
        public override string ToString() => Text;
    }

    private sealed record ModeChoice(string Text, InsertMode Mode)
    {
        public override string ToString() => Text;
    }

    private sealed record AutoEnterChoice(string Text, bool AutoEnter)
    {
        public override string ToString() => Text;
    }

    public void ShowAndActivate()
    {
        ShowAndActivate(IntPtr.Zero);
    }

    public void ShowAndActivate(IntPtr returnToWindow)
    {
        if (!IsVisible)
        {
            _returnToWindow = returnToWindow;
            Show();
        }

        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void RestorePreviousForeground()
    {
        var target = _returnToWindow;
        _returnToWindow = IntPtr.Zero;
        if (target == IntPtr.Zero || !NativeMethods.IsWindow(target) || FocusTracker.IsOwnWindow(target)) return;

        try
        {
            if (NativeMethods.IsIconic(target))
            {
                NativeMethods.ShowWindow(target, NativeMethods.SW_RESTORE);
            }

            NativeMethods.SetForegroundWindow(target);
        }
        catch
        {
            // 焦点恢复是尽力而为；原窗口已关闭或被系统拒绝时忽略。
        }
    }

    private void RefreshFromSettings()
    {
        HotkeyBox.Text = _settings.Hotkey;

        var silenceChoices = new List<SilenceChoice>
        {
            new("1.2 秒", 1200),
            new("1.8 秒", 1800),
            new("2.5 秒", 2500),
        };
        if (silenceChoices.All(choice => choice.Ms != _settings.SilenceMs))
        {
            silenceChoices.Add(new SilenceChoice($"{_settings.SilenceMs / 1000.0:0.#} 秒", _settings.SilenceMs));
        }

        SilenceBox.Items.Clear();
        foreach (var choice in silenceChoices) SilenceBox.Items.Add(choice);
        SilenceBox.SelectedItem = silenceChoices.First(choice => choice.Ms == _settings.SilenceMs);

        InsertModeBox.Items.Clear();
        var clipboard = new ModeChoice("剪贴板粘贴", InsertMode.Clipboard);
        var direct = new ModeChoice("直接输入", InsertMode.Direct);
        InsertModeBox.Items.Add(clipboard);
        InsertModeBox.Items.Add(direct);
        InsertModeBox.SelectedItem = _settings.InsertMode == InsertMode.Direct ? direct : clipboard;

        AutoEnterBox.Items.Clear();
        var manualEnter = new AutoEnterChoice("手动回车（默认）", false);
        var automaticEnter = new AutoEnterChoice("插入后自动回车", true);
        AutoEnterBox.Items.Add(manualEnter);
        AutoEnterBox.Items.Add(automaticEnter);
        AutoEnterBox.SelectedItem = _settings.AutoEnter ? automaticEnter : manualEnter;

        RefreshMicrophones();
        RefreshStatusTexts();
        SaveStatusText.Text = "";
    }

    private void RefreshMicrophones()
    {
        var items = new List<MicChoice> { new("系统默认", -1) };
        var names = AudioRecorder.GetDeviceNames();
        for (var i = 0; i < names.Count; i++)
        {
            items.Add(new MicChoice($"{names[i]} (#{i})", i));
        }

        var selected = items.FirstOrDefault(item => item.Number == _settings.MicrophoneDeviceNumber);
        if (selected == null)
        {
            selected = new MicChoice($"设备不可用 (#{_settings.MicrophoneDeviceNumber})", _settings.MicrophoneDeviceNumber);
            items.Add(selected);
        }

        MicrophoneBox.Items.Clear();
        foreach (var item in items) MicrophoneBox.Items.Add(item);
        MicrophoneBox.SelectedItem = selected;
    }

    private void RefreshStatusTexts()
    {
        ModelStatusText.Text = "模型：" + _recognizer.Status;

        var microphoneName = _settings.MicrophoneDeviceNumber == -1
            ? "系统默认"
            : AudioRecorder.GetDeviceNames().ElementAtOrDefault(_settings.MicrophoneDeviceNumber)
              ?? $"设备 #{_settings.MicrophoneDeviceNumber}";
        MicrophoneStatusText.Text = "麦克风：" + microphoneName;
        HotkeyStatusText.Text = $"触发：{_settings.Hotkey} / 双击右 Ctrl / 桌宠左键";
        var errors = new List<string>();
        if (!string.IsNullOrWhiteSpace(_hotkey.LastError)) errors.Add(_hotkey.LastError!);
        if (!_keyboardTrigger.IsInstalled && !string.IsNullOrWhiteSpace(_keyboardTrigger.LastError))
        {
            errors.Add(_keyboardTrigger.LastError!);
        }

        HotkeyErrorText.Text = string.Join(Environment.NewLine, errors);
    }

    private void OnRecognizerStatusChanged()
    {
        try
        {
            Dispatcher.BeginInvoke(RefreshStatusTexts);
        }
        catch
        {
            // 窗口已关闭或 Dispatcher 正在退出。
        }
    }

    private void OnHotkeyPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        // 保留 Tab 的焦点导航和 Esc 的默认行为。
        if (key is Key.Tab or Key.Escape) return;

        if (HotkeyParser.TryFormat(Keyboard.Modifiers, key, out var text))
        {
            HotkeyBox.Text = text;
            HotkeyErrorText.Text = "";
            SaveStatusText.Text = "";
            e.Handled = true;
            return;
        }

        if (key is Key.LeftCtrl or Key.RightCtrl
            or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin)
        {
            e.Handled = true;
            return;
        }

        HotkeyErrorText.Text = "不支持这个按键：请用 F1–F24、字母、数字或空格，可搭配 Ctrl/Alt/Shift/Win。";
        e.Handled = true;
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        var newHotkey = HotkeyBox.Text.Trim();
        if (newHotkey.Length == 0)
        {
            HotkeyErrorText.Text = "请先录入热键";
            return;
        }

        if (!_hotkey.TryRegister(newHotkey, out var error))
        {
            HotkeyErrorText.Text = error;
            HotkeyBox.Text = _settings.Hotkey;
            return;
        }

        _settings.Hotkey = newHotkey;
        if (SilenceBox.SelectedItem is SilenceChoice silence) _settings.SilenceMs = silence.Ms;
        if (MicrophoneBox.SelectedItem is MicChoice microphone) _settings.MicrophoneDeviceNumber = microphone.Number;
        if (InsertModeBox.SelectedItem is ModeChoice mode) _settings.InsertMode = mode.Mode;
        if (AutoEnterBox.SelectedItem is AutoEnterChoice enter) _settings.AutoEnter = enter.AutoEnter;
        _store.Save(_settings);

        RefreshStatusTexts();
        SaveStatusText.Text = "已保存";
    }

    private void OnCopyTranscriptClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: TranscriptEntry entry }) return;
        try
        {
            System.Windows.Clipboard.SetText(entry.Text);
            SaveStatusText.Text = "已复制";
        }
        catch
        {
            SaveStatusText.Text = "复制失败";
        }
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (DesktopPetVoice.App.IsExiting) return;
        e.Cancel = true;
        Hide();
        RestorePreviousForeground();
    }
}
