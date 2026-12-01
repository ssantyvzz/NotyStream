using System.Reflection;

namespace NotyStream.Services;

public static class AppInfo
{
    // Repositorio de GitHub donde se publican las versiones (formato "usuario/repositorio").
    // Se usa para buscar actualizaciones.
    public const string GitHubRepo = "ssantyvzz/NotyStream";

    // Client ID de TU aplicación de Twitch de tipo PUBLIC (https://dev.twitch.tv/console).
    // Un Client ID Public no es secreto: identifica a la app, no da acceso por sí solo.
    // NUNCA pongas aquí un Client Secret. Mientras tenga el valor de ejemplo, el programa
    // pedirá el ClientId en settings.json, como antes.
    public const string DefaultClientId = "nxcz1ahfsgj88q18bbrifgdh79il5z";

    public static string EmbeddedClientId =>
        DefaultClientId.StartsWith("PEGA_AQUI", StringComparison.Ordinal) ? "" : DefaultClientId.Trim();

    public static bool UpdatesConfigured =>
        GitHubRepo.Contains('/') && !GitHubRepo.StartsWith("TU_USUARIO", StringComparison.OrdinalIgnoreCase);

    /// <summary>Versión de la app tal como se muestra, por ejemplo "2.0.0".</summary>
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