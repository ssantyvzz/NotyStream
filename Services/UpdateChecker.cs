using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace NotyStream.Services;

/// <summary>
/// EN: A newer release found on GitHub.
/// ES: Una versión más nueva encontrada en GitHub.
/// </summary>
public record UpdateInfo(string Version, string Url);

/// <summary>
/// EN: Result shown in the settings window after a manual update check.
/// ES: Resultado que se muestra en la ventana de configuración tras buscar actualizaciones a mano.
/// </summary>
public record UpdateOutcome(string Message, bool UpdateAvailable);

/// <summary>
/// EN: Queries the latest GitHub release. It never downloads or installs anything: it only reports
///     that a newer version exists and where to get it.
/// ES: Consulta la última release publicada en GitHub. Nunca descarga ni instala nada:
///     solo informa de que hay una versión nueva y dónde bajarla.
/// </summary>
public class UpdateChecker
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };

    public UpdateChecker()
    {
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(AppInfo.Name); // EN: required by GitHub / ES: GitHub lo exige
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    /// <summary>
    /// EN: Returns the newer version, or null when up to date or when it cannot be known.
    /// ES: Devuelve la versión nueva, o null si estás al día o no se puede saber.
    /// </summary>
    public async Task<UpdateInfo?> CheckAsync()
    {
        if (!AppInfo.UpdatesConfigured) return null;

        var current = AppInfo.CurrentVersion;
        if (current == null) return null;

        using var response = await _http.GetAsync(
            $"https://api.github.com/repos/{AppInfo.GitHubRepo}/releases/latest");

        if (response.StatusCode == HttpStatusCode.NotFound) return null; // EN: no releases yet / ES: todavía no hay releases
        response.EnsureSuccessStatusCode();

        var release = await response.Content.ReadFromJsonAsync<ReleaseDto>();
        if (release == null || string.IsNullOrWhiteSpace(release.TagName)) return null;

        var text = release.TagName.Trim().TrimStart('v', 'V');
        if (!Version.TryParse(text, out var parsed)) return null;
        if (AppInfo.Normalize(parsed) <= current) return null;

        // EN: Only GitHub links are accepted.
        // ES: Solo se aceptan enlaces a GitHub.
        var url = release.HtmlUrl;
        if (url == null || !url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
            return null;

        return new UpdateInfo(text, url);
    }

    private record ReleaseDto(
        [property: JsonPropertyName("tag_name")] string? TagName,
        [property: JsonPropertyName("html_url")] string? HtmlUrl);
}
