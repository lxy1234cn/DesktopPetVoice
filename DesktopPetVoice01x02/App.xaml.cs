using System.Threading;
using System.Windows;
using DesktopPetVoice.Core;
using DesktopPetVoice.Models;
using DesktopPetVoice.Services;
using DesktopPetVoice.Views;

namespace DesktopPetVoice;

public partial class App : System.Windows.Application
{
    public static bool IsExiting { get; private set; }

    private Mutex? _mutex;
    private bool _ownsMutex;
    private SettingsStore? _settingsStore;
    private AppSettings? _settings;
    private HotkeyService? _hotkey;
    private KeyboardTriggerService? _keyboardTrigger;
    private SpeechRecognizer? _recognizer;
    private TextInserter? _inserter;
    private DictationController? _controller;
    private TrayIcon? _tray;
    private PetWindow? _pet;
    private ManagementWindow? _management;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _mutex = new Mutex(true, @"Local\DesktopPetVoice01x02", out _ownsMutex);
        if (!_ownsMutex)
        {
            Shutdown();
            return;
        }

        ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown;
        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            try
            {
                _tray?.Notify("发生错误: " + args.Exception.Message, true);
            }
            catch
            {
            }
        };

        _settingsStore = new SettingsStore();
        _settings = _settingsStore.Load();
        _recognizer = new SpeechRecognizer();
        _inserter = new TextInserter();
        _tray = new TrayIcon(OpenManagement, ExitApplication);
        _hotkey = new HotkeyService();
        _keyboardTrigger = new KeyboardTriggerService();
        _controller = new DictationController(
            _settings, _recognizer, _inserter, (message, warning) => _tray?.Notify(message, warning));
        _keyboardTrigger.Triggered += () => Dispatcher.BeginInvoke(() => _controller?.Toggle());
        _keyboardTrigger.Start();
        if (!_keyboardTrigger.IsInstalled)
        {
            _tray.Notify(_keyboardTrigger.LastError ?? "双击右 Ctrl 触发不可用", true);
        }

        _pet = new PetWindow(
            _settings, _settingsStore, () => _controller.CurrentLevel, () => _controller.Toggle(), OpenManagementFromPet);
        _controller.StateChanged += state => _pet.SetState(state);
        _controller.Feedback += success => _pet.ShowFeedback(success);
        _management = new ManagementWindow(
            _settings, _settingsStore, _hotkey, _keyboardTrigger, _recognizer, _controller);
        _hotkey.Pressed += _controller.Toggle;

        if (!_hotkey.TryRegister(_settings.Hotkey, out var error))
        {
            _tray.Notify(error, true);
        }

        _pet.Show();
    }

    private void OpenManagement()
    {
        _management?.ShowAndActivate();
    }

    private void OpenManagementFromPet()
    {
        var previous = FocusTracker.GetForegroundWindow();
        _management?.ShowAndActivate(previous);
    }

    private void ExitApplication()
    {
        if (IsExiting) return;
        IsExiting = true;

        try { _hotkey?.Dispose(); } catch { }
        try { _keyboardTrigger?.Dispose(); } catch { }
        try { _controller?.Dispose(); } catch { }
        try { _recognizer?.Dispose(); } catch { }
        try { _tray?.Dispose(); } catch { }
        try { _management?.Close(); } catch { }
        try { _pet?.Close(); } catch { }

        ReleaseMutex();
        Shutdown();
    }

    private void ReleaseMutex()
    {
        if (_ownsMutex)
        {
            try
            {
                _mutex?.ReleaseMutex();
            }
            catch
            {
            }

            _ownsMutex = false;
        }

        try
        {
            _mutex?.Dispose();
        }
        catch
        {
        }

        _mutex = null;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        ReleaseMutex();
        base.OnExit(e);
    }
}
