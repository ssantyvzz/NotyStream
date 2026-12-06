using System.Diagnostics;
using System.Media;
using CommunityToolkit.WinUI.Notifications;
using NotyStream.Models;

namespace NotyStream.Services;

/// <summary>
/// EN: Shows Windows toast notifications and plays the notification sound.
/// ES: Muestra las notificaciones (toast) de Windows y reproduce el sonido de los avisos.
/// </summary>
public class NotificationService
{
    private readonly object _soundLock = new();
    private SoundPlayer? _player;
    private Stream? _playerStream;
    private bool _soundEnabled = true;

    // EN: When set, notifications show the streamer's avatar.
    // ES: Si está asignado, los avisos muestran el avatar del streamer.
    public AvatarService? Avatars { get; set; }

    // EN: Raised when the user clicks the "session expired" notification.
    // ES: Se dispara cuando el usuario hace clic en el aviso de sesión caducada.
    public event Action? LoginRequested;

    public NotificationService()
    {
        ToastNotificationManagerCompat.OnActivated += toastArgs =>
        {
            var args = ToastArguments.Parse(toastArgs.Argument);

            if (args.TryGetValue("action", out var action) && action == "login")
            {
                LoginRequested?.Invoke();
                return;
            }

            if (args.TryGetValue("url", out var url))
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        };
    }

    // ===== Sound / Sonido =====

    /// <summary>
    /// EN: Configures the sound. <paramref name="choice"/> is "windows" (the toast plays it itself),
    ///     "custom" (file at <paramref name="customPath"/>) or the id of a bundled sound.
    ///     Returns false if the requested sound could not be loaded; then no own sound stays active.
    /// ES: Configura el sonido. <paramref name="choice"/> es "windows" (lo reproduce el propio toast),
    ///     "custom" (archivo de <paramref name="customPath"/>) o el id de un sonido incluido.
    ///     Devuelve false si el sonido pedido no se pudo cargar; en ese caso no queda ningún sonido propio activo.
    /// </summary>
    public bool ConfigureSound(bool enabled, string choice, string? customPath)
    {
        lock (_soundLock)
        {
            _soundEnabled = enabled;

            _player?.Dispose();
            _player = null;
            _playerStream?.Dispose();
            _playerStream = null;

            if (!enabled || choice == SoundCatalog.Windows) return true;

            try
            {
                if (choice == SoundCatalog.Custom)
                {
                    if (string.IsNullOrWhiteSpace(customPath) || !File.Exists(customPath)) return false;

                    var file = new SoundPlayer(customPath);
                    file.Load(); // EN: throws if it is not a valid WAV / ES: lanza excepción si no es un WAV válido
                    _player = file;
                    return true;
                }

                var stream = SoundCatalog.OpenBundled(choice);
                if (stream == null) return false;

                var bundled = new SoundPlayer(stream);
                bundled.Load();
                _player = bundled;
                _playerStream = stream; // EN: must stay open while the player exists / ES: debe seguir abierto mientras exista el reproductor
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>
    /// EN: Plays the selected sound (bundled or custom); call it once per batch of notifications.
    /// ES: Reproduce el sonido elegido (incluido o propio); se llama una vez por tanda de avisos.
    /// </summary>
    public void PlaySelectedSound()
    {
        lock (_soundLock) _player?.Play();
    }

    // ===== Notifications / Avisos =====

    /// <summary>
    /// EN: Called before showing notifications: waits (a few seconds at most) for the avatars to be
    ///     downloaded so they appear in the toast. If it takes longer, the toast is shown without one.
    /// ES: Se llama antes de mostrar los avisos: espera (como máximo unos segundos) a que los avatares
    ///     estén descargados para que salgan en el toast. Si tarda, se muestra sin avatar.
    /// </summary>
    public async Task PrepareAsync(IEnumerable<StreamInfo> streams)
    {
        var avatars = Avatars;
        if (avatars == null) return;

        try
        {
            var task = avatars.EnsureAsync(streams.Select(s => s.UserLogin));
            await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(4)));
        }
        catch
        {
            // EN: No avatar is not a problem. / ES: Sin avatar no pasa nada.
        }
    }

    public void ShowLive(StreamInfo stream)
    {
        // EN: The toast stays silent when sound is off or when we play the sound ourselves.
        // ES: El toast va en silencio si el sonido está apagado o si lo reproducimos nosotros.
        bool silent;
        lock (_soundLock) silent = !_soundEnabled || _player != null;

        var builder = new ToastContentBuilder()
            .AddArgument("url", $"{TwitchUrls.Site}/{stream.UserLogin}")
            .AddText(Loc.T("toast.live.title", stream.UserName))
            .AddText(stream.Title)
            .AddText(string.IsNullOrWhiteSpace(stream.GameName) ? Loc.T("toast.noCategory") : stream.GameName);

        // EN: Round avatar. It must be a local file: desktop apps cannot show web images in toasts.
        // ES: Avatar circular. Debe ser un archivo local: las apps de escritorio no admiten imágenes web.
        var avatarPath = Avatars?.GetCachedPath(stream.UserLogin);
        if (avatarPath != null)
            builder.AddAppLogoOverride(new Uri(avatarPath), ToastGenericAppLogoCrop.Circle);

        if (silent)
            builder.AddAudio(new ToastAudio { Silent = true });

        builder.Show();
    }

    /// <summary>
    /// EN: Summary shown when, after a pause, there are more streams than worth announcing one by one.
    /// ES: Resumen cuando, tras una pausa, hay más directos de los que conviene avisar uno a uno.
    /// </summary>
    public void ShowMore(int count)
    {
        new ToastContentBuilder()
            .AddArgument("action", "none")
            .AddText(Loc.T("toast.more.title", count))
            .AddText(Loc.T("toast.more.body"))
            .Show();
    }

    /// <summary>
    /// EN: New-version notification; clicking it opens the release page.
    /// ES: Aviso de versión nueva; al hacer clic abre la página de la release.
    /// </summary>
    public void ShowUpdate(UpdateInfo info)
    {
        new ToastContentBuilder()
            .AddArgument("url", info.Url)
            .AddText(Loc.T("toast.update.title", AppInfo.Name))
            .AddText(Loc.T("toast.update.body", info.Version))
            .Show();
    }

    /// <summary>
    /// EN: The Twitch session expired; clicking the notification starts the sign-in again.
    /// ES: La sesión de Twitch caducó; al hacer clic en el aviso se vuelve a iniciar sesión.
    /// </summary>
    public void ShowSessionExpired()
    {
        new ToastContentBuilder()
            .AddArgument("action", "login")
            .AddText(Loc.T("toast.session.title"))
            .AddText(Loc.T("toast.session.body"))
            .Show();
    }
}
