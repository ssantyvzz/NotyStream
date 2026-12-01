using System.Reflection;

namespace TwitchNotifier.Services;

public static class AppInfo
{
    // CAMBIA ESTO por tu usuario y repositorio de GitHub, por ejemplo "juanperez/twitch-notifier".
    // Mientras tenga el valor de ejemplo, la búsqueda de actualizaciones queda desactivada.
    public const string GitHubRepo = "TU_USUARIO/TU_REPOSITORIO";

    // Client ID de TU aplicación de Twitch de tipo PUBLIC (https://dev.twitch.tv/console).
    // Un Client ID Public no es secreto: identifica a la app, no da acceso por sí solo.
    // NUNCA pongas aquí un Client Secret. Mientras tenga el valor de ejemplo, el programa
    // pedirá el ClientId en settings.json, como antes.
    public const string DefaultClientId = "nxcz1ahfsgj88q18bbrifgdh79il5z";

    public static string EmbeddedClientId =>
        DefaultClientId.StartsWith("PEGA_AQUI", StringComparison.Ordinal) ? "" : DefaultClientId.Trim();

    public static bool UpdatesConfigured =
        GitHubRepo.Contains('/') && !GitHubRepo.StartsWith("TU_USUARIO", StringComparison.OrdinalIgnoreCase);

    /// <summary>Versión de la app tal como se muestra, por ejemplo "1.2.0".</summary>
    public static string VersionText { get; } = ReadVersion();

    public static Version? CurrentVersion =>
        Version.TryParse(VersionText, out var v) ? Normalize(v) : null;

    public static Version Normalize(Version v) =>
        new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));

    private static string ReadVersion()
    {
        var v = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

        if (string.IsNullOrWhiteSpace(v)) return "desconocida";

        var plus = v.IndexOf('+'); // quita el sufijo de commit que añade el SDK
        return plus > 0 ? v[..plus] : v;
    }
}