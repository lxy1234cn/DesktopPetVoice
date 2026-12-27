using NAudio.Wave;

namespace DesktopPetVoice.Services;

/// <summary>用 NAudio waveIn 采集 16 kHz 单声道 PCM16，并转成 float 采样交给后续处理。</summary>
public sealed class AudioRecorder : IDisposable
{
    private WaveInEvent? _wave;
    private bool _stopping;

    public event Action<float[]>? SamplesAvailable;
    public event Action<Exception>? Failed;

    public bool IsRecording => _wave != null;

    /// <summary>系统默认设备在前，其后为 waveIn 枚举的设备名。</summary>
    public static IReadOnlyList<string> GetDeviceNames()
    {
        var names = new List<string>();
        try
        {
            for (var i = 0; i < WaveInEvent.DeviceCount; i++)
            {
                names.Add(WaveInEvent.GetCapabilities(i).ProductName);
            }
        }
        catch
        {
            // 枚举失败时保留空列表，界面仍有“系统默认”可选。
        }

        return names;
    }

    public void Start(int deviceNumber)
    {
        if (_wave != null) return;

        var wave = new WaveInEvent
        {
            WaveFormat = new WaveFormat(16000, 16, 1),
            DeviceNumber = deviceNumber,
            BufferMilliseconds = 50,
            NumberOfBuffers = 4,
        };
        wave.DataAvailable += OnDataAvailable;
        wave.RecordingStopped += OnRecordingStopped;

        _wave = wave;
        try
        {
            wave.StartRecording();
        }
        catch
        {
            _wave = null;
            wave.DataAvailable -= OnDataAvailable;
            wave.RecordingStopped -= OnRecordingStopped;
            wave.Dispose();
            throw;
        }
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        var count = e.BytesRecorded / 2;
        if (count <= 0) return;

        var samples = new float[count];
        for (var i = 0; i < count; i++)
        {
            var raw = (short)(e.Buffer[i * 2] | (e.Buffer[i * 2 + 1] << 8));
            samples[i] = raw / 32768f;
        }

        SamplesAvailable?.Invoke(samples);
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception != null && !_stopping)
        {
            Failed?.Invoke(e.Exception);
        }
    }

    public void Stop()
    {
        var wave = _wave;
        if (wave == null) return;

        _stopping = true;
        try
        {
            wave.StopRecording();
        }
        catch
        {
            // 设备已被拔掉时 StopRecording 可能抛错，清理照常进行。
        }

        wave.DataAvailable -= OnDataAvailable;
        wave.RecordingStopped -= OnRecordingStopped;
        try
        {
            wave.Dispose();
        }
        catch
        {
        }

        _wave = null;
        _stopping = false;
    }

    public void Dispose() => Stop();
}
