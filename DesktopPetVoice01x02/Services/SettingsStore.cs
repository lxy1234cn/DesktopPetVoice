using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using DesktopPetVoice.Models;

namespace DesktopPetVoice.Services;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public string FilePath { get; }

    public SettingsStore()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopPetVoice");
        FilePath = Path.Combine(dir, "settings.json");
    }

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                using var stream = File.OpenRead(FilePath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(stream, JsonOptions);
                if (loaded != null)
                {
                    if (string.IsNullOrWhiteSpace(loaded.Hotkey)) loaded.Hotkey = "F9";
                    if (loaded.SilenceMs < 300 || loaded.SilenceMs > 10000) loaded.SilenceMs = 1800;
                    return loaded;
                }
            }
        }
        catch
        {
            // 设置损坏时按默认值启动，不阻止程序运行。
        }

        return new AppSettings();
    }

    public void Save(AppSettings settings)
    {
        try
        {
            var dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, JsonOptions));
        }
        catch
        {
            // 保存失败不弹出阻塞对话框；下次启动会用旧设置。
        }
    }
}
