namespace TwitchNotifier.Models;

public class AppSettings
{
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";
    public List<string> Channels { get; set; } = new();
    public int IntervalSeconds { get; set; } = 30;
}