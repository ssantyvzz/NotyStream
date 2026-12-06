namespace NotyStream.Models;

/// <summary>
/// EN: OAuth token of the signed-in user. Persisted encrypted (see StorageService).
/// ES: Token OAuth del usuario con sesión iniciada. Se guarda cifrado (ver StorageService).
/// </summary>
public class UserToken
{
    public string AccessToken { get; set; } = "";
    public string RefreshToken { get; set; } = "";

    // EN: Expiry of the access token (UTC).
    // ES: Caducidad del token de acceso (UTC).
    public DateTime ExpiresAt { get; set; }

    // EN: Twitch user id of the account.
    // ES: Id de usuario de Twitch de la cuenta.
    public string UserId { get; set; } = "";
}
