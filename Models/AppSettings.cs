namespace TwitchNotifier.Models;

public class AppSettings
{
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";
    public int IntervalSeconds { get; set; } = 30;
    public List<string> MutedChannels { get; set; } = new();

    public bool SoundEnabled { get; set; } = true;
    public string CustomSoundPath { get; set; } = ""; // vacío = sonido de Windows
}