namespace NotyStream.Services;

/// <summary>
/// EN: Every path the app reads or writes, in one place.
/// ES: Todas las rutas que la app lee o escribe, en un solo sitio.
/// </summary>
public static class AppPaths
{
    // EN: %AppData%\NotyStream
    // ES: %AppData%\NotyStream
    public static string DataFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppInfo.Name);

    public static string Settings => Path.Combine(DataFolder, "settings.json");
    public static string Notified => Path.Combine(DataFolder, "notified.json");
    public static string Token => Path.Combine(DataFolder, "user_token.dat");

    // EN: Token format used by early versions (plain text); migrated on first read.
    // ES: Formato de token de las primeras versiones (texto plano); se migra en la primera lectura.
    public static string LegacyToken => Path.Combine(DataFolder, "user_token.json");

    public static string Log => Path.Combine(DataFolder, "log.txt");
    public static string OldLog => Path.Combine(DataFolder, "log.old.txt");
    public static string CustomSound => Path.Combine(DataFolder, "notification.wav");
    public static string AvatarCache => Path.Combine(DataFolder, "cache", "avatars");
}
