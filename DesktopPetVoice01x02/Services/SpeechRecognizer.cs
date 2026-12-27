using System.IO;
using SherpaOnnx;

namespace DesktopPetVoice.Services;

/// <summary>本地 SenseVoice 离线识别；模型在后台加载，识别调用串行执行。</summary>
public sealed class SpeechRecognizer : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Task _initializeTask;
    private OfflineRecognizer? _recognizer;
    private string _status = "加载中";

    public string ModelPath { get; }
    public string TokensPath { get; }
    public string VadModelPath { get; }

    public event Action? StatusChanged;

    public string Status => _status;
    public bool IsReady => _recognizer != null;

    public SpeechRecognizer()
    {
        var root = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".dsh", "speech-to-text", "sensevoice", "models");
        ModelPath = Path.Combine(root, "sensevoice-onnx", "model.int8.onnx");
        TokensPath = Path.Combine(root, "sensevoice-onnx", "tokens.txt");
        VadModelPath = Path.Combine(root, "silero", "silero_vad.onnx");

        _initializeTask = Task.Run(Initialize);
    }

    private void Initialize()
    {
        try
        {
            if (!File.Exists(ModelPath) || !File.Exists(TokensPath) || !File.Exists(VadModelPath))
            {
                SetStatus("失败: 未找到本地 SenseVoice 模型文件");
                return;
            }

            var config = new OfflineRecognizerConfig();
            config.FeatConfig.SampleRate = 16000;
            config.FeatConfig.FeatureDim = 80;
            config.ModelConfig.SenseVoice.Model = ModelPath;
            config.ModelConfig.SenseVoice.Language = "auto";
            config.ModelConfig.SenseVoice.UseInverseTextNormalization = 1;
            config.ModelConfig.Tokens = TokensPath;
            config.ModelConfig.NumThreads = Math.Min(4, Math.Max(1, Environment.ProcessorCount / 2));
            config.ModelConfig.Provider = "cpu";
            config.ModelConfig.Debug = 0;

            _recognizer = new OfflineRecognizer(config);
            SetStatus("就绪");
        }
        catch (Exception ex)
        {
            SetStatus("失败: " + ex.Message);
        }
    }

    private void SetStatus(string status)
    {
        _status = status;
        StatusChanged?.Invoke();
    }

    public async Task<string> TranscribeAsync(float[] samples)
    {
        await _initializeTask.ConfigureAwait(true);
        var recognizer = _recognizer;
        if (recognizer == null) throw new InvalidOperationException(_status);

        await _gate.WaitAsync().ConfigureAwait(true);
        try
        {
            using var stream = recognizer.CreateStream();
            stream.AcceptWaveform(16000, samples);
            recognizer.Decode(stream);
            return stream.Result.Text.Trim();
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _recognizer?.Dispose();
        _recognizer = null;
        _gate.Dispose();
    }
}
