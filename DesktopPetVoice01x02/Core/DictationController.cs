using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;
using DesktopPetVoice.Models;
using DesktopPetVoice.Services;

namespace DesktopPetVoice.Core;

public enum DictationState
{
    Idle,
    Recording,
    Recognizing,
}

/// <summary>听写流程编排：热键 -> 录音 -> 静音结束 -> 本地识别 -> 焦点核对 -> 插入。</summary>
public sealed class DictationController : IDisposable
{
    private const int AutoEnterDelayMs = 150;

    private readonly AppSettings _settings;
    private readonly SpeechRecognizer _recognizer;
    private readonly TextInserter _inserter;
    private readonly Action<string, bool> _notify;
    private readonly AudioRecorder _recorder = new();
    private readonly Dispatcher _dispatcher = Application.Current.Dispatcher;
    private readonly List<float> _samples = new();
    private readonly object _sampleLock = new();
    private readonly object _vadLock = new();

    private volatile DictationState _state = DictationState.Idle;
    private IntPtr _targetWindow;
    private EndpointDetector? _detector;
    private int _generation;
    private float _level;
    private bool _vadErrorNotified;
    private bool _disposed;

    public ObservableCollection<TranscriptEntry> History { get; } = new();

    public DictationState State => _state;
    public float CurrentLevel => Volatile.Read(ref _level);

    public event Action<DictationState>? StateChanged;
    public event Action<bool>? Feedback;

    public DictationController(
        AppSettings settings,
        SpeechRecognizer recognizer,
        TextInserter inserter,
        Action<string, bool> notify)
    {
        _settings = settings;
        _recognizer = recognizer;
        _inserter = inserter;
        _notify = notify;
        _recorder.SamplesAvailable += OnSamplesAvailable;
        _recorder.Failed += OnRecorderFailed;
    }

    public void Toggle()
    {
        if (_disposed) return;

        switch (_state)
        {
            case DictationState.Idle:
                StartRecording();
                break;
            case DictationState.Recording:
                StopAndRecognize();
                break;
            case DictationState.Recognizing:
                break;
        }
    }

    private void StartRecording()
    {
        var foreground = FocusTracker.GetForegroundWindow();
        if (foreground == IntPtr.Zero || FocusTracker.IsOwnWindow(foreground))
        {
            _notify("请先点击要输入的输入框", false);
            return;
        }

        if (_recognizer.Status.StartsWith("失败", StringComparison.Ordinal))
        {
            _notify("本地识别模型不可用: " + _recognizer.Status, true);
            return;
        }

        try
        {
            lock (_vadLock)
            {
                _detector?.Dispose();
                _detector = new EndpointDetector(_recognizer.VadModelPath, _settings.SilenceMs);
            }

            lock (_sampleLock)
            {
                _samples.Clear();
            }

            _targetWindow = foreground;
            Volatile.Write(ref _level, 0);
            _vadErrorNotified = false;
            _generation++;
            _recorder.Start(_settings.MicrophoneDeviceNumber);
            SetState(DictationState.Recording);
        }
        catch (Exception ex)
        {
            _recorder.Stop();
            lock (_vadLock)
            {
                _detector?.Dispose();
                _detector = null;
            }

            SetState(DictationState.Idle);
            _notify("无法开始录音: " + ex.Message, true);
        }
    }

    private void OnSamplesAvailable(float[] samples)
    {
        if (_state != DictationState.Recording) return;

        lock (_sampleLock)
        {
            _samples.AddRange(samples);
        }

        double sum = 0;
        foreach (var sample in samples) sum += sample * sample;
        Volatile.Write(ref _level, (float)Math.Sqrt(sum / Math.Max(1, samples.Length)));

        bool completed;
        lock (_vadLock)
        {
            var detector = _detector;
            if (detector == null) return;

            try
            {
                completed = detector.Feed(samples);
            }
            catch
            {
                _detector = null;
                completed = false;
                if (!_vadErrorNotified)
                {
                    _vadErrorNotified = true;
                    PostToUi(() => _notify("自动静音检测失败，再按一次热键手动结束录音", true));
                }
            }
        }

        if (completed)
        {
            PostToUi(() =>
            {
                if (_state == DictationState.Recording && !_disposed) StopAndRecognize();
            });
        }
    }

    private void OnRecorderFailed(Exception ex)
    {
        PostToUi(() =>
        {
            if (_state != DictationState.Recording || _disposed) return;
            _recorder.Stop();
            lock (_vadLock)
            {
                _detector?.Dispose();
                _detector = null;
            }

            FailIdle("麦克风错误: " + ex.Message, true);
        });
    }

    private void StopAndRecognize()
    {
        if (_state != DictationState.Recording) return;

        SetState(DictationState.Recognizing);
        _recorder.Stop();
        lock (_vadLock)
        {
            _detector?.Dispose();
            _detector = null;
        }

        Volatile.Write(ref _level, 0);

        float[] audio;
        lock (_sampleLock)
        {
            audio = _samples.ToArray();
            _samples.Clear();
        }

        var run = _generation;
        _ = RecognizeAndInsertAsync(audio, run);
    }

    private async Task RecognizeAndInsertAsync(float[] audio, int run)
    {
        try
        {
            if (audio.Length == 0)
            {
                FailIdle("没有录到音频", false);
                return;
            }

            var text = (await _recognizer.TranscribeAsync(audio)).Trim();
            if (run != _generation || _disposed) return;

            if (text.Length == 0)
            {
                FailIdle("没有识别到语音", false);
                return;
            }

            AddHistory(text);

            var foreground = FocusTracker.GetForegroundWindow();
            if (foreground != _targetWindow || FocusTracker.IsOwnWindow(foreground))
            {
                var copied = _inserter.TrySetClipboard(text);
                FailIdle(copied ? "焦点已改变，文字已复制到剪贴板" : "焦点已改变，且无法写入剪贴板", true);
                return;
            }

            var inserted = await _inserter.InsertAsync(text, _settings.InsertMode);
            if (run != _generation || _disposed) return;

            if (!inserted)
            {
                var copied = _inserter.TrySetClipboard(text);
                FailIdle(copied ? "插入失败，文字已复制到剪贴板" : "插入失败", true);
                return;
            }

            if (_settings.AutoEnter)
            {
                await Task.Delay(AutoEnterDelayMs);
                if (run != _generation || _disposed) return;

                var afterInsert = FocusTracker.GetForegroundWindow();
                if (afterInsert != _targetWindow || FocusTracker.IsOwnWindow(afterInsert))
                {
                    FailIdle("文字已插入，但焦点已改变，未自动回车，请手动按回车", true);
                    return;
                }

                if (!_inserter.SendEnter())
                {
                    FailIdle("自动回车失败，请手动按回车", true);
                    return;
                }
            }

            SetState(DictationState.Idle);
            Feedback?.Invoke(true);
        }
        catch (Exception ex)
        {
            if (run == _generation && !_disposed) FailIdle("识别失败: " + ex.Message, true);
        }
    }

    private void AddHistory(string text)
    {
        History.Insert(0, new TranscriptEntry { Text = text });
        while (History.Count > 20)
        {
            History.RemoveAt(History.Count - 1);
        }
    }

    private void FailIdle(string message, bool warning)
    {
        if (_disposed) return;
        SetState(DictationState.Idle);
        Feedback?.Invoke(false);
        _notify(message, warning);
    }

    private void SetState(DictationState state)
    {
        if (_state == state) return;
        _state = state;
        StateChanged?.Invoke(state);
    }

    private void PostToUi(Action action)
    {
        try
        {
            _dispatcher.BeginInvoke(action);
        }
        catch
        {
            // 程序正在退出时 Dispatcher 可能已关闭。
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _generation++;
        SetState(DictationState.Idle);
        _recorder.Stop();
        lock (_vadLock)
        {
            _detector?.Dispose();
            _detector = null;
        }

        _recorder.Dispose();
    }
}
