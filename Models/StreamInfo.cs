using System.Text.Json.Serialization;

namespace TwitchNotifier.Models;

public class StreamInfo
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("user_login")]
    public string UserLogin { get; set; } = "";

    [JsonPropertyName("user_name")]
    public string UserName { get; set; } = "";

    [JsonPropertyName("game_name")]
    public string GameName { get; set; } = "";

    [JsonPropertyName("title")]
    public string Title { get; set; } = "";

    [JsonPropertyName("type")]
    public string Type { get; set; } = "";

    [JsonPropertyName("started_at")]
    public DateTime StartedAt { get; set; }
}

public class StreamsResponse
{
    [JsonPropertyName("data")]
    public List<StreamInfo> Data { get; set; } = new();
}