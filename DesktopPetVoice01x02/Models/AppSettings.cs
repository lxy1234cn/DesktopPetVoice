namespace DesktopPetVoice.Models;

public enum InsertMode
{
    Clipboard,
    Direct,
}

public sealed class AppSettings
{
    /// <summary>全局热键，默认 F9，可修改。</summary>
    public string Hotkey { get; set; } = "F9";

    /// <summary>连续静音多久自动结束录音。</summary>
    public int SilenceMs { get; set; } = 1800;

    /// <summary>识别文字的插入方式。</summary>
    public InsertMode InsertMode { get; set; } = InsertMode.Clipboard;

    /// <summary>插入成功后是否自动按 Enter；默认 false（手动回车）。</summary>
    public bool AutoEnter { get; set; }

    /// <summary>-1 表示系统默认输入设备；否则为 NAudio 的 waveIn 设备编号。</summary>
    public int MicrophoneDeviceNumber { get; set; } = -1;

    /// <summary>桌宠位置（WPF 设备无关像素），为空表示用默认位置。</summary>
    public double? PetLeft { get; set; }

    public double? PetTop { get; set; }
}
