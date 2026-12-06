using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using NotyStream.Models;

namespace NotyStream.Services;

/// <summary>
/// EN: The Twitch session is no longer valid and the user must sign in again.
/// ES: La sesión de Twitch ya no es válida y hay que iniciar sesión de nuevo.
/// </summary>
public class SessionExpiredException : Exception
{
    public SessionExpiredException(string message) : base(message) { }
}

/// <summary>
/// EN: Everything that talks to Twitch on behalf of the signed-in user: device-code sign-in, token
///     refresh, and the Helix queries (followed live streams, followed channels, profile pictures).
/// ES: Todo lo que habla con Twitch en nombre del usuario con sesión: inicio de sesión por código de
///     dispositivo, renovación del token y consultas Helix (directos seguidos, canales seguidos, fotos de perfil).
/// </summary>
public class TwitchUserService
{
    private const string Scope = "user:read:follows";
    private const int PageSize = 100;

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

    // ===== Sign-in (device code flow) / Inicio de sesión (flujo de código de dispositivo) =====
    public async Task LoginAsync(CancellationToken ct = default)
    {
        using var response = await _http.PostAsync($"{TwitchUrls.OAuth}/device",
            Form(("client_id", _clientId), ("scopes", Scope)), ct);
        if (!response.IsSuccessStatusCode)
            throw new Exception($"Sign-in could not start: {await response.Content.ReadAsStringAsync(ct)}");

        var device = (await response.Content.ReadFromJsonAsync<DeviceResponse>(cancellationToken: ct))!;

        // EN: The authorization page is opened only if it is an https address.
        // ES: Solo se abre la página de autorización si es una dirección https.
        if (!Uri.TryCreate(device.VerificationUri, UriKind.Absolute, out var verifyUri)
            || verifyUri.Scheme != Uri.UriSchemeHttps)
            throw new Exception(Loc.T("auth.invalidUri"));

        Process.Start(new ProcessStartInfo(verifyUri.ToString()) { UseShellExecute = true });

        var deadline = DateTime.UtcNow.AddSeconds(device.ExpiresIn);
        var wait = TimeSpan.FromSeconds(Math.Max(device.Interval, 5));

        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(wait, ct);

            using var poll = await _http.PostAsync($"{TwitchUrls.OAuth}/token", Form(
                ("client_id", _clientId),
                ("scopes", Scope),
                ("device_code", device.DeviceCode),
                ("grant_type", "urn:ietf:params:oauth:grant-type:device_code")), ct);

            var body = await poll.Content.ReadAsStringAsync(ct);

            if (poll.IsSuccessStatusCode)
            {
                var token = System.Text.Json.JsonSerializer.Deserialize<TokenResponse>(body)!;
                _token = new UserToken
                {
                    AccessToken = token.AccessToken,
                    RefreshToken = token.RefreshToken,
                    ExpiresAt = DateTime.UtcNow.AddSeconds(token.ExpiresIn)
                };
                _token.UserId = await GetMyUserIdAsync(_token.AccessToken);
                _storage.SaveToken(_token);
                return;
            }

            if (body.Contains("authorization_pending")) continue; // EN: not authorized yet / ES: aún no autorizas
            throw new Exception($"Sign-in failed: {body}");
        }

        throw new Exception(Loc.T("auth.timeout"));
    }

    private async Task<string> GetMyUserIdAsync(string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{TwitchUrls.Api}/users");
        request.Headers.Add("Client-Id", _clientId);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await _http.SendAsync(request);
        response.EnsureSuccessStatusCode();

        var data = await response.Content.ReadFromJsonAsync<UsersResponse>();
        return data!.Data[0].Id;
    }

    // ===== Session: refresh and sign-out / Sesión: renovación y cierre =====
    private void ClearSession()
    {
        _token = null;
        _storage.SaveToken(null);
    }

    /// <summary>
    /// EN: Returns a valid access token, refreshing it when it is about to expire. A lock avoids two
    ///     simultaneous refreshes (a refresh token may be single-use).
    /// ES: Devuelve un token de acceso válido, renovándolo si está por caducar. Un candado evita dos
    ///     renovaciones simultáneas (un refresh token puede ser de un solo uso).
    /// </summary>
    private async Task<UserToken> GetValidTokenAsync()
    {
        await _tokenLock.WaitAsync();
        try
        {
            if (_token == null)
                throw new SessionExpiredException(Loc.T("auth.notSignedIn"));

            if (DateTime.UtcNow < _token.ExpiresAt.AddMinutes(-5)) return _token;

            var fields = new List<(string, string)>
            {
                ("client_id", _clientId),
                ("grant_type", "refresh_token"),
                ("refresh_token", _token.RefreshToken)
            };
            if (!string.IsNullOrWhiteSpace(_clientSecret))
                fields.Add(("client_secret", _clientSecret));

            using var response = await _http.PostAsync($"{TwitchUrls.OAuth}/token", Form(fields.ToArray()));

            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync();

                if (response.StatusCode is HttpStatusCode.BadRequest
                    or HttpStatusCode.Unauthorized
                    or HttpStatusCode.Forbidden)
                {
                    // EN: The refresh token is no longer valid (expired or revoked): sign in again.
                    // ES: El refresh token ya no sirve (caducó o fue revocado): hay que iniciar sesión de nuevo.
                    LogService.Info($"Twitch rejected the token refresh ({(int)response.StatusCode}): {errorBody}");
                    ClearSession();
                    throw new SessionExpiredException(Loc.T("auth.sessionExpired"));
                }

                // EN: Temporary Twitch failure: keep the session and retry on the next cycle.
                // ES: Fallo temporal de Twitch: se conserva la sesión y se reintenta en el próximo ciclo.
                throw new Exception($"The token could not be refreshed ({(int)response.StatusCode}): {errorBody}");
            }

            var refreshed = (await response.Content.ReadFromJsonAsync<TokenResponse>())!;
            _token.AccessToken = refreshed.AccessToken;
            _token.RefreshToken = refreshed.RefreshToken; // EN: Twitch may rotate it / ES: Twitch puede rotarlo
            _token.ExpiresAt = DateTime.UtcNow.AddSeconds(refreshed.ExpiresIn);
            _storage.SaveToken(_token);
            LogService.Info("User token refreshed.");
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

        // EN: Tell Twitch to invalidate the token; if it fails, it does not matter.
        // ES: Avisa a Twitch para invalidar el token; si falla, no importa.
        try
        {
            using var response = await _http.PostAsync($"{TwitchUrls.OAuth}/revoke",
                Form(("client_id", _clientId), ("token", token.AccessToken)));
        }
        catch
        {
            // EN: Best effort. / ES: Mejor esfuerzo.
        }
    }

    // ===== API queries / Consultas a la API =====
    private async Task<HttpResponseMessage> SendAuthorizedAsync(string url, UserToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("Client-Id", _clientId);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        return await _http.SendAsync(request);
    }

    private async Task ThrowIfBadAsync(HttpResponseMessage response, string what)
    {
        if (response.IsSuccessStatusCode) return;

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            // EN: Revoked or invalid token (e.g. from the connections page of the Twitch account).
            // ES: Token revocado o inválido (por ejemplo, desde las conexiones de tu cuenta de Twitch).
            LogService.Info($"Twitch answered 401 on {what}: the local session is closed.");
            ClearSession();
            throw new SessionExpiredException(Loc.T("auth.sessionInvalid"));
        }

        throw new Exception($"Error on {what} ({(int)response.StatusCode}): " +
                            await response.Content.ReadAsStringAsync());
    }

    /// <summary>
    /// EN: Live streams of the channels the user follows.
    /// ES: Directos en vivo de los canales que sigues.
    /// </summary>
    public async Task<List<StreamInfo>> GetFollowedLiveStreamsAsync()
    {
        var token = await GetValidTokenAsync();
        var result = new List<StreamInfo>();
        string? cursor = null;

        do
        {
            var url = $"{TwitchUrls.Api}/streams/followed?user_id={token.UserId}&first={PageSize}"
                      + (cursor != null ? $"&after={Uri.EscapeDataString(cursor)}" : "");

            using var response = await SendAuthorizedAsync(url, token);
            await ThrowIfBadAsync(response, "/streams/followed");

            var page = (await response.Content.ReadFromJsonAsync<FollowedPage>())!;
            result.AddRange(page.Data.Where(s => s.Type == "live"));
            cursor = page.Pagination?.Cursor;
        }
        while (!string.IsNullOrEmpty(cursor));

        return result;
    }

    /// <summary>
    /// EN: Every channel the user follows (live or not), sorted by name.
    /// ES: Todos los canales que sigues (estén o no en directo), ordenados por nombre.
    /// </summary>
    public async Task<List<FollowedChannel>> GetFollowedChannelsAsync()
    {
        var token = await GetValidTokenAsync();
        var result = new List<FollowedChannel>();
        string? cursor = null;

        do
        {
            var url = $"{TwitchUrls.Api}/channels/followed?user_id={token.UserId}&first={PageSize}"
                      + (cursor != null ? $"&after={Uri.EscapeDataString(cursor)}" : "");

            using var response = await SendAuthorizedAsync(url, token);
            await ThrowIfBadAsync(response, "/channels/followed");

            var page = (await response.Content.ReadFromJsonAsync<ChannelsPage>())!;
            result.AddRange(page.Data.Select(c => new FollowedChannel(c.Login, c.Name)));
            cursor = page.Pagination?.Cursor;
        }
        while (!string.IsNullOrEmpty(cursor));

        return result.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<string> GetDisplayNameAsync()
    {
        var token = await GetValidTokenAsync();

        using var response = await SendAuthorizedAsync($"{TwitchUrls.Api}/users", token);
        await ThrowIfBadAsync(response, "/users");

        var data = await response.Content.ReadFromJsonAsync<UsersFullResponse>();
        var user = data!.Data[0];
        return string.IsNullOrWhiteSpace(user.DisplayName) ? user.Login : user.DisplayName;
    }

    /// <summary>
    /// EN: Profile picture addresses of these channels (key: lower-case login).
    /// ES: Direcciones de las fotos de perfil de estos canales (clave: login en minúsculas).
    /// </summary>
    public async Task<Dictionary<string, string>> GetProfileImageUrlsAsync(IReadOnlyList<string> logins)
    {
        var result = new Dictionary<string, string>();
        var token = await GetValidTokenAsync();

        // EN: Twitch accepts up to 100 channels per request.
        // ES: Twitch acepta hasta 100 canales por petición.
        foreach (var chunk in logins.Chunk(PageSize))
        {
            var query = string.Join("&", chunk.Select(l => $"login={Uri.EscapeDataString(l)}"));

            using var response = await SendAuthorizedAsync($"{TwitchUrls.Api}/users?{query}", token);
            await ThrowIfBadAsync(response, "/users");

            var data = await response.Content.ReadFromJsonAsync<UsersImagesResponse>();
            foreach (var user in data!.Data)
                result[user.Login.ToLower()] = user.ProfileImageUrl;
        }

        return result;
    }

    // ===== Helpers and response formats / Utilidades y formatos de respuesta =====
    private static FormUrlEncodedContent Form(params (string Key, string Value)[] pairs) =>
        new(pairs.ToDictionary(p => p.Key, p => p.Value));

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

    private record UsersFullResponse([property: JsonPropertyName("data")] List<UserFull> Data);

    private record UserImage(
        [property: JsonPropertyName("login")] string Login,
        [property: JsonPropertyName("profile_image_url")] string ProfileImageUrl);

    private record UsersImagesResponse([property: JsonPropertyName("data")] List<UserImage> Data);
}
