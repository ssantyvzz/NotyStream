using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace TwitchNotifier.Services;

public record UpdateInfo(string Version, string Url);

/// <summary>Resultado que se muestra en la ventana de configuración.</summary>
public record UpdateOutcome(string Message, bool UpdateAvailable);

/// <summary>
/// Consulta la última release publicada en GitHub. Nunca descarga ni instala nada:
/// solo informa de que hay una versión nueva y dónde bajarla.
/// </summary>
public class UpdateChecker
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };

    public UpdateChecker()
    {
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("TwitchNotifier"); // GitHub lo exige
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    /// <summary>Devuelve la versión nueva, o null si estás al día o no se puede saber.</summary>
    public async Task<UpdateInfo?> CheckAsync()
    {
        if (!AppInfo.UpdatesConfigured) return null;

        var current = AppInfo.CurrentVersion;
        if (current == null) return null;

        using var resp = await _http.GetAsync(
            $"https://api.github.com/repos/{AppInfo.GitHubRepo}/releases/latest");

        if (resp.StatusCode == HttpStatusCode.NotFound) return null; // todavía no hay releases
        resp.EnsureSuccessStatusCode();

        var release = await resp.Content.ReadFromJsonAsync<ReleaseDto>();
        if (release == null || string.IsNullOrWhiteSpace(release.TagName)) return null;

        var text = release.TagName.Trim().TrimStart('v', 'V');
        if (!Version.TryParse(text, out var parsed)) return null;
        if (AppInfo.Normalize(parsed) <= current) return null;

        // Solo se aceptan enlaces a GitHub
        var url = release.HtmlUrl;
        if (url == null || !url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
            return null;

        return new UpdateInfo(text, url);
    }

    private record ReleaseDto(
        [property: JsonPropertyName("tag_name")] string? TagName,
        [property: JsonPropertyName("html_url")] string? HtmlUrl);
}
