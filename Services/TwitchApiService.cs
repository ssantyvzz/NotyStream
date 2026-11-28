using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Net.Http.Headers;
using TwitchNotifier.Models;

namespace TwitchNotifier.Services;

public class TwitchApiService
{
    private readonly HttpClient _http = new();
    private readonly string _clientId;
    private readonly string _clientSecret;

    public string? AccessToken { get; private set; }
    public DateTime TokenExpiresAt { get; private set; } = DateTime.MinValue;

    public TwitchApiService(string clientId, string clientSecret)
    {
        _clientId = clientId;
        _clientSecret = clientSecret;
    }

    public async Task<bool> EnsureTokenAsync()
    {
        // Reutiliza el token si aún es válido (con 5 min de margen)
        if (AccessToken != null && DateTime.UtcNow < TokenExpiresAt.AddMinutes(-5))
            return true;

        var resp = await _http.PostAsync("https://id.twitch.tv/oauth2/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = _clientId,
                ["client_secret"] = _clientSecret,
                ["grant_type"] = "client_credentials"
            }));

        if (!resp.IsSuccessStatusCode)
        {
            var error = await resp.Content.ReadAsStringAsync();
            throw new Exception($"Error al obtener token ({(int)resp.StatusCode}): {error}");
        }

        var data = await resp.Content.ReadFromJsonAsync<TokenResponse>();
        AccessToken = data!.AccessToken;
        TokenExpiresAt = DateTime.UtcNow.AddSeconds(data.ExpiresIn);
        return true;
    }

    public async Task<List<StreamInfo>> GetLiveStreamsAsync(IEnumerable<string> channels)
    {
        await EnsureTokenAsync();

        var list = channels.Distinct().ToList();
        if (list.Count == 0) return new List<StreamInfo>();

        // Máximo 100 canales por petición
        var query = string.Join("&", list.Take(100)
            .Select(c => $"user_login={Uri.EscapeDataString(c.Trim().ToLower())}"));

        var request = new HttpRequestMessage(HttpMethod.Get,
            $"https://api.twitch.tv/helix/streams?{query}");
        request.Headers.Add("Client-Id", _clientId);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);

        var resp = await _http.SendAsync(request);

        if (!resp.IsSuccessStatusCode)
        {
            var error = await resp.Content.ReadAsStringAsync();
            throw new Exception($"Error en /streams ({(int)resp.StatusCode}): {error}");
        }

        var data = await resp.Content.ReadFromJsonAsync<StreamsResponse>();
        return data?.Data.Where(s => s.Type == "live").ToList() ?? new List<StreamInfo>();
    }

    private record TokenResponse(
        [property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);
}