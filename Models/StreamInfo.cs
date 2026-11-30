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

    // Nuevos: ya vienen en la misma respuesta de Twitch, no cuestan una consulta extra
    [JsonPropertyName("viewer_count")]
    public int ViewerCount { get; set; }

    [JsonPropertyName("thumbnail_url")]
    public string ThumbnailUrl { get; set; } = "";
}

public class StreamsResponse
{
    [JsonPropertyName("data")]
    public List<StreamInfo> Data { get; set; } = new();
}