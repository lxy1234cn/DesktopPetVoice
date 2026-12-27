namespace DesktopPetVoice.Models;

public sealed class TranscriptEntry
{
    public DateTime Time { get; init; } = DateTime.Now;
    public string Text { get; init; } = "";
    public string TimeText => Time.ToString("HH:mm:ss");
}
