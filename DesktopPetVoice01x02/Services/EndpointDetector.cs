using SherpaOnnx;

namespace DesktopPetVoice.Services;

/// <summary>基于 Silero VAD 的静音结束检测。喂入采样，语音段在静音达到阈值后完成。</summary>
public sealed class EndpointDetector : IDisposable
{
    private const int WindowSize = 512;

    private readonly VoiceActivityDetector _vad;
    private readonly float[] _window = new float[WindowSize];
    private int _filled;

    public EndpointDetector(string vadModelPath, int silenceMs)
    {
        var config = new VadModelConfig
        {
            SampleRate = 16000,
            NumThreads = 1,
            Provider = "cpu",
        };
        config.SileroVad.Model = vadModelPath;
        config.SileroVad.Threshold = 0.5f;
        config.SileroVad.MinSilenceDuration = Math.Clamp(silenceMs / 1000f, 0.2f, 10f);
        config.SileroVad.MinSpeechDuration = 0.25f;
        config.SileroVad.WindowSize = WindowSize;
        config.SileroVad.MaxSpeechDuration = 120f;
        _vad = new VoiceActivityDetector(config, 150f);
    }

    /// <summary>喂入任意长度的采样；返回 true 表示一个语音段已完成（可结束录音）。</summary>
    public bool Feed(float[] samples)
    {
        foreach (var sample in samples)
        {
            _window[_filled++] = sample;
            if (_filled != WindowSize) continue;

            _vad.AcceptWaveform(_window);
            _filled = 0;
            if (!_vad.IsEmpty())
            {
                _vad.Pop();
                return true;
            }
        }

        return false;
    }

    public void Dispose() => _vad.Dispose();
}
