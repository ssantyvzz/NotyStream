using System.Reflection;

namespace NotyStream.Services;

/// <summary>
/// EN: Application identity and build-time constants. Renaming the app starts here (and in the .csproj).
/// ES: Identidad de la aplicación y constantes de compilación. Renombrar la app empieza aquí (y en el .csproj).
/// </summary>
public static class AppInfo
{
    // EN: Display name. Also names the data folder, the Windows startup entry and the single-instance mutex.
    // ES: Nombre visible. También da nombre a la carpeta de datos, la entrada de inicio de Windows y el mutex de instancia única.
    public const string Name = "NotyStream";

    // EN: Previous name of the app; only the data migration uses it.
    // ES: Nombre anterior de la app; solo lo usa la migración de datos.
    public const string LegacyName = "TwitchNotifier";

    // EN: GitHub repository that publishes the releases ("user/repository"); used for update checks.
    // ES: Repositorio de GitHub donde se publican las versiones ("usuario/repositorio"); se usa para buscar actualizaciones.
    public const string GitHubRepo = "ssantyvzz/NotyStream";

    // EN: Client ID of the project's PUBLIC Twitch application (https://dev.twitch.tv/console).
    //     A Public Client ID is not secret: it identifies the app and grants no access by itself.
    //     NEVER put a Client Secret here.
    // ES: Client ID de la aplicación de Twitch PÚBLICA del proyecto (https://dev.twitch.tv/console).
    //     Un Client ID Public no es secreto: identifica a la app y no da acceso por sí solo.
    //     NUNCA pongas aquí un Client Secret.
    public const string DefaultClientId = "nxcz1ahfsgj88q18bbrifgdh79il5z";

    private const string PlaceholderPrefix = "PASTE_HERE";
    private const string PlaceholderRepoPrefix = "YOUR_USER";

    /// <summary>
    /// EN: The built-in Client ID, or "" when the placeholder was left in place (source builds).
    /// ES: El Client ID incorporado, o "" si se dejó el valor de ejemplo (compilaciones desde el código).
    /// </summary>
    public static string EmbeddedClientId =>
        DefaultClientId.StartsWith(PlaceholderPrefix, StringComparison.Ordinal) ? "" : DefaultClientId.Trim();

    /// <summary>
    /// EN: True when a real GitHub repository is configured for update checks.
    /// ES: True cuando hay un repositorio de GitHub real configurado para buscar actualizaciones.
    /// </summary>
    public static bool UpdatesConfigured =>
        GitHubRepo.Contains('/') && !GitHubRepo.StartsWith(PlaceholderRepoPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// EN: Version text as shown to the user, e.g. "2.1.0".
    /// ES: Versión tal como se muestra al usuario, por ejemplo "2.1.0".
    /// </summary>
    public static string VersionText { get; } = ReadVersion();

    /// <summary>
    /// EN: Parsed current version, or null when it cannot be read.
    /// ES: Versión actual ya interpretada, o null si no se puede leer.
    /// </summary>
    public static Version? CurrentVersion =>
        Version.TryParse(VersionText, out var v) ? Normalize(v) : null;

    /// <summary>
    /// EN: Fills missing version parts with 0 so "1.2" and "1.2.0.0" compare as equal.
    /// ES: Rellena con 0 las partes que faltan para que "1.2" y "1.2.0.0" se comparen como iguales.
    /// </summary>
    public static Version Normalize(Version v) =>
        new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));

    private static string ReadVersion()
    {
        var v = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

        if (string.IsNullOrWhiteSpace(v)) return "unknown";

        // EN: Drop the commit suffix the SDK appends ("2.1.0+abc123").
        // ES: Quita el sufijo de commit que añade el SDK ("2.1.0+abc123").
        var plus = v.IndexOf('+');
        return plus > 0 ? v[..plus] : v;
    }
}
