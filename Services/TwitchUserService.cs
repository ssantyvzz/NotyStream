using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using TwitchNotifier.Models;

namespace TwitchNotifier.Services;

/// <summary>La sesión de Twitch ya no es válida y hay que iniciar sesión de nuevo.</summary>
public class SessionExpiredException : Exception
{
    public SessionExpiredException(string message) : base(message) { }
}

public class TwitchUserService
{
    private const string Scope = "user:read:follows";

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private readonly string _clientId;
    private readonly string _clientSecret;
    private readonly StorageService _storage;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private UserToken? _token;

    public bool IsLoggedIn => _token != null;

    public TwitchUserService(string clientId, string clientSecret, StorageService storage)
    {
        _clientId = clientId;
        _clientSecret = clientSecret;
        _storage = storage;
        _token = storage.LoadToken();
    }

    // =====================================================================
    //  Inicio de sesión (Device Code Flow)
    // =====================================================================
    public async Task LoginAsync(CancellationToken ct = default)
    {
        var resp = await _http.PostAsync("https://id.twitch.tv/oauth2/device",
            Form(("client_id", _clientId), ("scopes", Scope)), ct);
        if (!resp.IsSuccessStatusCode)
            throw new Exception($"Error al iniciar login: {await resp.Content.ReadAsStringAsync(ct)}");

        var device = (await resp.Content.ReadFromJsonAsync<DeviceResponse>(cancellationToken: ct))!;

        // Solo se abre la página de autorización si es una dirección https
        if (!Uri.TryCreate(device.VerificationUri, UriKind.Absolute, out var verifyUri)
            || verifyUri.Scheme != Uri.UriSchemeHttps)
            throw new Exception("Twitch devolvió una dirección de autorización no válida.");

        Process.Start(new ProcessStartInfo(verifyUri.ToString()) { UseShellExecute = true });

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
        using var resp = await _http.SendAsync(req);
        resp.EnsureSuccessStatusCode();
        var data = await resp.Content.ReadFromJsonAsync<UsersResponse>();
        return data!.Data[0].Id;
    }

    // =====================================================================
    //  Sesión: renovación y cierre
    // =====================================================================
    private void ClearSession()
    {
        _token = null;
        _storage.SaveToken(null);
    }

    private async Task<UserToken> GetValidTokenAsync()
    {
        await _tokenLock.WaitAsync();
        try
        {
            if (_token == null)
                throw new SessionExpiredException("No has iniciado sesión.");

            if (DateTime.UtcNow < _token.ExpiresAt.AddMinutes(-5)) return _token;

            var fields = new List<(string, string)>
            {
                ("client_id", _clientId),
                ("grant_type", "refresh_token"),
                ("refresh_token", _token.RefreshToken)
            };
            if (!string.IsNullOrWhiteSpace(_clientSecret))
                fields.Add(("client_secret", _clientSecret));

            using var resp = await _http.PostAsync("https://id.twitch.tv/oauth2/token", Form(fields.ToArray()));

            if (!resp.IsSuccessStatusCode)
            {
                var errorBody = await resp.Content.ReadAsStringAsync();

                if (resp.StatusCode is HttpStatusCode.BadRequest
                    or HttpStatusCode.Unauthorized
                    or HttpStatusCode.Forbidden)
                {
                    // El refresh token ya no sirve (caducó o fue revocado): hay que iniciar sesión de nuevo
                    LogService.Info($"Twitch rechazó la renovación del token ({(int)resp.StatusCode}): {errorBody}");
                    ClearSession();
                    throw new SessionExpiredException("La sesión de Twitch expiró. Inicia sesión de nuevo.");
                }

                // Fallo temporal de Twitch: se conserva la sesión y se reintenta en el próximo ciclo
                throw new Exception($"No se pudo renovar el token ({(int)resp.StatusCode}): {errorBody}");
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

    public async Task LogoutAsync()
    {
        var token = _token;
        ClearSession();
        if (token == null) return;

        // Avisa a Twitch para invalidar el token; si falla, no importa
        try
        {
            using var resp = await _http.PostAsync("https://id.twitch.tv/oauth2/revoke",
                Form(("client_id", _clientId), ("token", token.AccessToken)));
        }
        catch { }
    }

    // =====================================================================
    //  Consultas a la API
    // =====================================================================
    private async Task<HttpResponseMessage> SendAuthorizedAsync(string url, UserToken token)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Add("Client-Id", _clientId);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        return await _http.SendAsync(req);
    }

    private async Task ThrowIfBadAsync(HttpResponseMessage resp, string what)
    {
        if (resp.IsSuccessStatusCode) return;

        if (resp.StatusCode == HttpStatusCode.Unauthorized)
        {
            // Token revocado o inválido (por ejemplo, desde las conexiones de tu cuenta de Twitch)
            LogService.Info($"Twitch respondió 401 en {what}: se cierra la sesión local.");
            ClearSession();
            throw new SessionExpiredException("Tu sesión de Twitch ya no es válida. Inicia sesión de nuevo.");
        }

        throw new Exception($"Error en {what} ({(int)resp.StatusCode}): " +
                            await resp.Content.ReadAsStringAsync());
    }

    /// <summary>Directos en vivo de los canales que sigues.</summary>
    public async Task<List<StreamInfo>> GetFollowedLiveStreamsAsync()
    {
        var token = await GetValidTokenAsync();
        var result = new List<StreamInfo>();
        string? cursor = null;

        do
        {
            var url = $"https://api.twitch.tv/helix/streams/followed?user_id={token.UserId}&first=100"
                      + (cursor != null ? $"&after={Uri.EscapeDataString(cursor)}" : "");

            using var resp = await SendAuthorizedAsync(url, token);
            await ThrowIfBadAsync(resp, "/streams/followed");

            var page = (await resp.Content.ReadFromJsonAsync<FollowedPage>())!;
            result.AddRange(page.Data.Where(s => s.Type == "live"));
            cursor = page.Pagination?.Cursor;
        }
        while (!string.IsNullOrEmpty(cursor));

        return result;
    }

    /// <summary>Todos los canales que sigues (estén o no en directo).</summary>
    public async Task<List<FollowedChannel>> GetFollowedChannelsAsync()
    {
        var token = await GetValidTokenAsync();
        var result = new List<FollowedChannel>();
        string? cursor = null;

        do
        {
            var url = $"https://api.twitch.tv/helix/channels/followed?user_id={token.UserId}&first=100"
                      + (cursor != null ? $"&after={Uri.EscapeDataString(cursor)}" : "");

            using var resp = await SendAuthorizedAsync(url, token);
            await ThrowIfBadAsync(resp, "/channels/followed");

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

        using var resp = await SendAuthorizedAsync("https://api.twitch.tv/helix/users", token);
        await ThrowIfBadAsync(resp, "/users");

        var data = await resp.Content.ReadFromJsonAsync<UsersFullResponse>();
        var u = data!.Data[0];
        return string.IsNullOrWhiteSpace(u.DisplayName) ? u.Login : u.DisplayName;
    }

    /// <summary>Direcciones de las fotos de perfil de estos canales (clave: login en minúsculas).</summary>
    public async Task<Dictionary<string, string>> GetProfileImageUrlsAsync(IReadOnlyList<string> logins)
    {
        var result = new Dictionary<string, string>();
        var token = await GetValidTokenAsync();

        // Twitch acepta hasta 100 canales por petición
        foreach (var chunk in logins.Chunk(100))
        {
            var query = string.Join("&", chunk.Select(l => $"login={Uri.EscapeDataString(l)}"));

            using var resp = await SendAuthorizedAsync($"https://api.twitch.tv/helix/users?{query}", token);
            await ThrowIfBadAsync(resp, "/users");

            var data = await resp.Content.ReadFromJsonAsync<UsersImagesResponse>();
            foreach (var u in data!.Data)
                result[u.Login.ToLower()] = u.ProfileImageUrl;
        }

        return result;
    }

    // =====================================================================
    //  Utilidades y formatos de respuesta
    // =====================================================================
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

    private record UsersFullResponse(
        [property: JsonPropertyName("data")] List<UserFull> Data);

    private record UserImage(
        [property: JsonPropertyName("login")] string Login,
        [property: JsonPropertyName("profile_image_url")] string ProfileImageUrl);

    private record UsersImagesResponse(
        [property: JsonPropertyName("data")] List<UserImage> Data);
}