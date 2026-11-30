using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using TwitchNotifier.Models;

namespace TwitchNotifier.Services;

public class TwitchUserService
{
    private const string Scope = "user:read:follows";

    private readonly HttpClient _http = new();
    private readonly string _clientId;
    private readonly string _clientSecret;
    private readonly StorageService _storage;
    private UserToken? _token;

    public bool IsLoggedIn => _token != null;

    public TwitchUserService(string clientId, string clientSecret, StorageService storage)
    {
        _clientId = clientId;
        _clientSecret = clientSecret;
        _storage = storage;
        _token = storage.LoadToken();
    }

    // ---------- Login (Device Code Flow) ----------
    public async Task LoginAsync(CancellationToken ct = default)
    {
        var resp = await _http.PostAsync("https://id.twitch.tv/oauth2/device",
            Form(("client_id", _clientId), ("scopes", Scope)), ct);
        if (!resp.IsSuccessStatusCode)
            throw new Exception($"Error al iniciar login: {await resp.Content.ReadAsStringAsync(ct)}");

        var device = (await resp.Content.ReadFromJsonAsync<DeviceResponse>(cancellationToken: ct))!;

        // Abre el navegador en la página de autorización de Twitch
        Process.Start(new ProcessStartInfo(device.VerificationUri) { UseShellExecute = true });

        var deadline = DateTime.UtcNow.AddSeconds(device.ExpiresIn);
        var wait = TimeSpan.FromSeconds(Math.Max(device.Interval, 5));

        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(wait, ct);

            var poll = await _http.PostAsync("https://id.twitch.tv/oauth2/token", Form(
                ("client_id", _clientId),
                ("scopes", Scope),
                ("device_code", device.DeviceCode),
                ("grant_type", "urn:ietf:params:oauth:grant-type:device_code")), ct);

            var body = await poll.Content.ReadAsStringAsync(ct);

            if (poll.IsSuccessStatusCode)
            {
                var t = System.Text.Json.JsonSerializer.Deserialize<TokenResponse>(body)!;
                _token = new UserToken
                {
                    AccessToken = t.AccessToken,
                    RefreshToken = t.RefreshToken,
                    ExpiresAt = DateTime.UtcNow.AddSeconds(t.ExpiresIn)
                };
                _token.UserId = await GetMyUserIdAsync(_token.AccessToken);
                _storage.SaveToken(_token);
                return;
            }

            if (body.Contains("authorization_pending")) continue; // aún no autorizas
            throw new Exception($"Login fallido: {body}");
        }

        throw new Exception("Se agotó el tiempo para autorizar. Intenta de nuevo.");
    }

    private async Task<string> GetMyUserIdAsync(string accessToken)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "https://api.twitch.tv/helix/users");
        req.Headers.Add("Client-Id", _clientId);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        var resp = await _http.SendAsync(req);
        resp.EnsureSuccessStatusCode();
        var data = await resp.Content.ReadFromJsonAsync<UsersResponse>();
        return data!.Data[0].Id;
    }

    // ---------- Renovación ----------
    private readonly SemaphoreSlim _tokenLock = new(1, 1);

    private async Task<UserToken> GetValidTokenAsync()
    {
        await _tokenLock.WaitAsync();
        try
        {
            if (_token == null) throw new Exception("No has iniciado sesión.");
            if (DateTime.UtcNow < _token.ExpiresAt.AddMinutes(-5)) return _token;

            var fields = new List<(string, string)>
        {
            ("client_id", _clientId),
            ("grant_type", "refresh_token"),
            ("refresh_token", _token.RefreshToken)
        };
            if (!string.IsNullOrWhiteSpace(_clientSecret))
                fields.Add(("client_secret", _clientSecret));

            var resp = await _http.PostAsync("https://id.twitch.tv/oauth2/token", Form(fields.ToArray()));
            if (!resp.IsSuccessStatusCode)
            {
                _token = null;
                _storage.SaveToken(null);
                throw new Exception("La sesión expiró. Inicia sesión de nuevo desde el menú.");
            }

            var t = (await resp.Content.ReadFromJsonAsync<TokenResponse>())!;
            _token.AccessToken = t.AccessToken;
            _token.RefreshToken = t.RefreshToken; // Twitch puede rotarlo
            _token.ExpiresAt = DateTime.UtcNow.AddSeconds(t.ExpiresIn);
            _storage.SaveToken(_token);
            LogService.Info("Token de usuario renovado.");
            return _token;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    // ---------- Directos de los canales que sigues ----------
    public async Task<List<StreamInfo>> GetFollowedLiveStreamsAsync()
    {
        var token = await GetValidTokenAsync();
        var result = new List<StreamInfo>();
        string? cursor = null;

        do
        {
            var url = $"https://api.twitch.tv/helix/streams/followed?user_id={token.UserId}&first=100"
                      + (cursor != null ? $"&after={cursor}" : "");

            var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Add("Client-Id", _clientId);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

            var resp = await _http.SendAsync(req);
            if (!resp.IsSuccessStatusCode)
                throw new Exception($"Error en /streams/followed ({(int)resp.StatusCode}): " +
                                    await resp.Content.ReadAsStringAsync());

            var page = (await resp.Content.ReadFromJsonAsync<FollowedPage>())!;
            result.AddRange(page.Data.Where(s => s.Type == "live"));
            cursor = page.Pagination?.Cursor;
        }
        while (!string.IsNullOrEmpty(cursor));

        return result;
    }

    public async Task<List<FollowedChannel>> GetFollowedChannelsAsync()
    {
        var token = await GetValidTokenAsync();
        var result = new List<FollowedChannel>();
        string? cursor = null;

        do
        {
            var url = $"https://api.twitch.tv/helix/channels/followed?user_id={token.UserId}&first=100"
                      + (cursor != null ? $"&after={cursor}" : "");

            var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Add("Client-Id", _clientId);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

            var resp = await _http.SendAsync(req);
            if (!resp.IsSuccessStatusCode)
                throw new Exception($"Error en /channels/followed ({(int)resp.StatusCode}): " +
                                    await resp.Content.ReadAsStringAsync());

            var page = (await resp.Content.ReadFromJsonAsync<ChannelsPage>())!;
            result.AddRange(page.Data.Select(c => new FollowedChannel(c.Login, c.Name)));
            cursor = page.Pagination?.Cursor;
        }
        while (!string.IsNullOrEmpty(cursor));

        return result.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<string> GetDisplayNameAsync()
    {
        var token = await GetValidTokenAsync();
        var req = new HttpRequestMessage(HttpMethod.Get, "https://api.twitch.tv/helix/users");
        req.Headers.Add("Client-Id", _clientId);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        var resp = await _http.SendAsync(req);
        resp.EnsureSuccessStatusCode();

        var data = await resp.Content.ReadFromJsonAsync<UsersFullResponse>();
        var u = data!.Data[0];
        return string.IsNullOrWhiteSpace(u.DisplayName) ? u.Login : u.DisplayName;
    }

    public async Task<Dictionary<string, string>> GetProfileImageUrlsAsync(IReadOnlyList<string> logins)
    {
        var result = new Dictionary<string, string>();
        var token = await GetValidTokenAsync();

        // Twitch acepta hasta 100 canales por petición
        foreach (var chunk in logins.Chunk(100))
        {
            var query = string.Join("&", chunk.Select(l => $"login={Uri.EscapeDataString(l)}"));

            var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.twitch.tv/helix/users?{query}");
            req.Headers.Add("Client-Id", _clientId);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

            var resp = await _http.SendAsync(req);
            if (!resp.IsSuccessStatusCode)
                throw new Exception($"Error en /users ({(int)resp.StatusCode}): " +
                                    await resp.Content.ReadAsStringAsync());

            var data = await resp.Content.ReadFromJsonAsync<UsersImagesResponse>();
            foreach (var u in data!.Data)
                result[u.Login.ToLower()] = u.ProfileImageUrl;
        }

        return result;
    }

    public async Task LogoutAsync()
    {
        var token = _token;
        _token = null;
        _storage.SaveToken(null);
        if (token == null) return;

        // Avisa a Twitch para invalidar el token; si falla, no importa
        try
        {
            await _http.PostAsync("https://id.twitch.tv/oauth2/revoke",
                Form(("client_id", _clientId), ("token", token.AccessToken)));
        }
        catch { }
    }

    // ---------- Helpers y DTOs ----------
    private static FormUrlEncodedContent Form(params (string k, string v)[] p) =>
        new(p.ToDictionary(x => x.k, x => x.v));

    private record DeviceResponse(
        [property: JsonPropertyName("device_code")] string DeviceCode,
        [property: JsonPropertyName("verification_uri")] string VerificationUri,
        [property: JsonPropertyName("expires_in")] int ExpiresIn,
        [property: JsonPropertyName("interval")] int Interval);

    private record TokenResponse(
        [property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("refresh_token")] string RefreshToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);

    private record UserItem([property: JsonPropertyName("id")] string Id);
    private record UsersResponse([property: JsonPropertyName("data")] List<UserItem> Data);

    private record PaginationInfo([property: JsonPropertyName("cursor")] string? Cursor);
    private record FollowedPage(
        [property: JsonPropertyName("data")] List<StreamInfo> Data,
        [property: JsonPropertyName("pagination")] PaginationInfo? Pagination);

    private record ChannelItem(
        [property: JsonPropertyName("broadcaster_login")] string Login,
        [property: JsonPropertyName("broadcaster_name")] string Name);

    private record ChannelsPage(
        [property: JsonPropertyName("data")] List<ChannelItem> Data,
        [property: JsonPropertyName("pagination")] PaginationInfo? Pagination);

    private record UserFull(
        [property: JsonPropertyName("login")] string Login,
        [property: JsonPropertyName("display_name")] string DisplayName);

    private record UserImage(
        [property: JsonPropertyName("login")] string Login,
        [property: JsonPropertyName("profile_image_url")] string ProfileImageUrl);

    private record UsersImagesResponse(
        [property: JsonPropertyName("data")] List<UserImage> Data);

    private record UsersFullResponse(
        [property: JsonPropertyName("data")] List<UserFull> Data);
}