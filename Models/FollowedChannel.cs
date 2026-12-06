namespace NotyStream.Models;

/// <summary>
/// EN: A channel the user follows on Twitch (login in lower case + display name).
/// ES: Un canal que el usuario sigue en Twitch (login en minúsculas + nombre visible).
/// </summary>
public record FollowedChannel(string Login, string Name);
