using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text.RegularExpressions;

namespace TwitchNotifier.Services;

/// <summary>
/// Descarga la foto de perfil de los streamers una sola vez y la guarda en una caché local
/// (los toasts de una app de escritorio solo pueden mostrar imágenes de archivos locales).
/// Nunca lanza excepciones hacia fuera: si algo falla, simplemente no hay avatar.
/// </summary>
public class AvatarService
{
    private const int SavedSize = 96;              // px; sobra para el toast y la lista
    private const long MaxDownloadBytes = 2_000_000;
    private static readonly TimeSpan RefreshAfter = TimeSpan.FromDays(7);
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan DeleteAfter = TimeSpan.FromDays(60);
    private static readonly Regex LoginRegex = new("^[a-z0-9_]{1,25}$", RegexOptions.Compiled);

    private readonly string _folder;
    private readonly Func<IReadOnlyList<string>, Task<Dictionary<string, string>>> _lookupUrls;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };

    private readonly object _lock = new();
    private readonly Dictionary<string, TaskCompletionSource<bool>> _pending = new();
    private readonly Dictionary<string, DateTime> _failedUntil = new();

    /// <summary>Se dispara (desde otro hilo) cuando se guardó algún avatar nuevo.</summary>
    public event Action? AvatarsUpdated;

    public AvatarService(string folder,
        Func<IReadOnlyList<string>, Task<Dictionary<string, string>>> lookupUrls)
    {
        _folder = folder;
        _lookupUrls = lookupUrls;
        Directory.CreateDirectory(_folder);

        _ = Task.Run(Cleanup);
    }

    /// <summary>Ruta del avatar guardado, o null si todavía no hay uno.</summary>
    public string? GetCachedPath(string login)
    {
        login = login.ToLowerInvariant();
        if (!LoginRegex.IsMatch(login)) return null;

        var path = PathFor(login);
        return File.Exists(path) ? path : null;
    }

    /// <summary>
    /// Se asegura de que estos canales tengan avatar guardado y actualizado.
    /// Si otra llamada ya los está descargando, espera a esa en lugar de repetir el trabajo.
    /// </summary>
    public async Task EnsureAsync(IEnumerable<string> logins)
    {
        try
        {
            var mine = new List<string>();
            var mineTcs = new List<TaskCompletionSource<bool>>();
            var waits = new List<Task>();

            lock (_lock)
            {
                foreach (var login in logins.Select(l => l.ToLowerInvariant()).Distinct())
                {
                    if (!LoginRegex.IsMatch(login)) continue;
                    if (IsFresh(login)) continue;
                    if (_failedUntil.TryGetValue(login, out var until) && until > DateTime.UtcNow) continue;

                    if (_pending.TryGetValue(login, out var existing))
                    {
                        waits.Add(existing.Task);
                        continue;
                    }

                    var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    _pending[login] = tcs;
                    mine.Add(login);
                    mineTcs.Add(tcs);
                }
            }

            if (mine.Count > 0)
            {
                try
                {
                    await DownloadAsync(mine);
                }
                finally
                {
                    lock (_lock)
                    {
                        foreach (var login in mine) _pending.Remove(login);
                    }
                    foreach (var tcs in mineTcs) tcs.TrySetResult(true);
                }
            }

            if (waits.Count > 0)
                await Task.WhenAll(waits);
        }
        catch (Exception ex)
        {
            LogService.Error("Error al preparar los avatares", ex);
        }
    }

    // =====================================================================
    //  Descarga
    // =====================================================================
    private async Task DownloadAsync(List<string> logins)
    {
        Dictionary<string, string> urls;
        try
        {
            urls = await _lookupUrls(logins);
        }
        catch (Exception ex)
        {
            LogService.Error("No se pudieron consultar las fotos de perfil", ex);
            foreach (var login in logins) MarkFailed(login);
            return;
        }

        int saved = 0;
        using var gate = new SemaphoreSlim(4); // máximo 4 descargas a la vez

        var tasks = logins.Select(async login =>
        {
            await gate.WaitAsync();
            try
            {
                if (urls.TryGetValue(login, out var url) && await DownloadOneAsync(login, url))
                    Interlocked.Increment(ref saved);
                else
                    MarkFailed(login);
            }
            catch (Exception ex)
            {
                LogService.Error($"No se pudo guardar el avatar de {login}", ex);
                MarkFailed(login);
            }
            finally
            {
                gate.Release();
            }
        });

        await Task.WhenAll(tasks);

        if (saved > 0)
        {
            try { AvatarsUpdated?.Invoke(); }
            catch (Exception ex) { LogService.Error("Error al avisar de avatares nuevos", ex); }
        }
    }

    private async Task<bool> DownloadOneAsync(string login, string url)
    {
        // La dirección viene de Twitch, pero solo se acepta https
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return false;

        using var resp = await _http.GetAsync(uri);
        if (!resp.IsSuccessStatusCode) return false;
        if (resp.Content.Headers.ContentLength > MaxDownloadBytes) return false;

        var bytes = await resp.Content.ReadAsByteArrayAsync();
        if (bytes.Length == 0 || bytes.Length > MaxDownloadBytes) return false;

        using var ms = new MemoryStream(bytes);
        using var source = Image.FromStream(ms);
        using var bmp = new Bitmap(SavedSize, SavedSize);

        using (var g = Graphics.FromImage(bmp))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(source, 0, 0, SavedSize, SavedSize);
        }

        // Se escribe en un archivo temporal y luego se renombra, para no dejar archivos a medias
        var path = PathFor(login);
        var tmp = path + ".tmp";
        bmp.Save(tmp, ImageFormat.Png);
        File.Move(tmp, path, overwrite: true);

        lock (_lock) _failedUntil.Remove(login);
        return true;
    }

    // =====================================================================
    //  Utilidades
    // =====================================================================
    private string PathFor(string login) => Path.Combine(_folder, login + ".png");

    private bool IsFresh(string login)
    {
        var path = PathFor(login);
        return File.Exists(path) && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < RefreshAfter;
    }

    private void MarkFailed(string login)
    {
        lock (_lock) _failedUntil[login] = DateTime.UtcNow.Add(RetryAfter);
    }

    /// <summary>Borra avatares de streamers que ya no aparecen hace mucho, y restos de descargas.</summary>
    private void Cleanup()
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(_folder, "*.png"))
            {
                if (DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > DeleteAfter)
                    File.Delete(file);
            }

            foreach (var file in Directory.EnumerateFiles(_folder, "*.tmp"))
            {
                if (DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > TimeSpan.FromHours(1))
                    File.Delete(file);
            }
        }
        catch
        {
            // La limpieza no es crítica
        }
    }
}