namespace NotyStream.Services;

/// <summary>
/// EN: Twitch endpoints used by the app.
/// ES: Direcciones de Twitch que usa la app.
/// </summary>
public static class TwitchUrls
{
    // EN: Public website (channel pages are Site/login).
    // ES: Sitio web público (las páginas de canal son Site/login).
    public const string Site = "https://www.twitch.tv";

    // EN: OAuth server (device code flow, tokens, revocation).
    // ES: Servidor OAuth (flujo de código de dispositivo, tokens, revocación).
    public const string OAuth = "https://id.twitch.tv/oauth2";

    // EN: Helix REST API.
    // ES: API REST Helix.
    public const string Api = "https://api.twitch.tv/helix";
}
