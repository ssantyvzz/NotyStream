using CommunityToolkit.WinUI.Notifications;
using System.Diagnostics;
using System.Media;
using TwitchNotifier.Models;

namespace TwitchNotifier.Services;

public class NotificationService
{
    private readonly object _soundLock = new();
    private SoundPlayer? _player;
    private bool _soundEnabled = true;

    /// <summary>Si está asignado, los avisos muestran el avatar del streamer.</summary>
    public AvatarService? Avatars { get; set; }

    /// <summary>Se dispara cuando el usuario hace clic en el aviso de sesión caducada.</summary>
    public event Action? LoginRequested;

    public NotificationService()
    {
        ToastNotificationManagerCompat.OnActivated += toastArgs =>
        {
            var args = ToastArguments.Parse(toastArgs.Argument);

            // Clic en el aviso de sesión caducada
            if (args.TryGetValue("action", out var action) && action == "login")
            {
                LoginRequested?.Invoke();
                return;
            }

            if (args.TryGetValue("url", out var url))
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        };
    }

    /// <summary>
    /// Configura el sonido. Devuelve true si el archivo personalizado se cargó bien.
    /// Con path vacío usa el sonido de Windows.
    /// </summary>
    public bool ConfigureSound(bool enabled, string? path)
    {
        lock (_soundLock)
        {
            _soundEnabled = enabled;
            _player?.Dispose();
            _player = null;

            if (!enabled || string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return string.IsNullOrWhiteSpace(path); // sin archivo no es un error

            try
            {
                var player = new SoundPlayer(path);
                player.Load(); // lanza excepción si no es un WAV válido
                _player = player;
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Se llama antes de mostrar los avisos: espera (como máximo unos segundos) a que los
    /// avatares estén descargados, para que salgan en el toast. Si tarda, se muestra sin avatar.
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
            // Sin avatar no pasa nada
        }
    }

    public void ShowLive(StreamInfo stream)
    {
        // El toast va en silencio si el sonido está apagado o si lo reproducimos nosotros
        bool silent;
        lock (_soundLock) silent = !_soundEnabled || _player != null;

        var builder = new ToastContentBuilder()
            .AddArgument("url", $"https://www.twitch.tv/{stream.UserLogin}")
            .AddText($"🔴 {stream.UserName} está en vivo")
            .AddText(stream.Title)
            .AddText(string.IsNullOrWhiteSpace(stream.GameName) ? "Sin categoría" : stream.GameName);

        // Avatar circular (debe ser un archivo local: las apps de escritorio no admiten imágenes web)
        var avatarPath = Avatars?.GetCachedPath(stream.UserLogin);
        if (avatarPath != null)
            builder.AddAppLogoOverride(new Uri(avatarPath), ToastGenericAppLogoCrop.Circle);

        if (silent)
            builder.AddAudio(new ToastAudio { Silent = true });

        builder.Show();
    }

    /// <summary>Resumen cuando, tras una pausa, hay más directos de los que conviene avisar uno a uno.</summary>
    public void ShowMore(int count)
    {
        new ToastContentBuilder()
            .AddArgument("action", "none")
            .AddText($"+{count} canales más en directo")
            .AddText("Haz clic izquierdo en el ícono de la bandeja para ver la lista.")
            .Show();
    }

    /// <summary>Aviso de versión nueva; al hacer clic abre la página de la release.</summary>
    public void ShowUpdate(UpdateInfo info)
    {
        new ToastContentBuilder()
            .AddArgument("url", info.Url)
            .AddText("⬆ Nueva versión de Twitch Notifier")
            .AddText($"La versión {info.Version} ya está disponible. Haz clic para ver las novedades y descargarla.")
            .Show();
    }

    /// <summary>Aviso de que la sesión de Twitch caducó; al hacer clic se vuelve a iniciar sesión.</summary>
    public void ShowSessionExpired()
    {
        new ToastContentBuilder()
            .AddArgument("action", "login")
            .AddText("Tu sesión de Twitch expiró")
            .AddText("Haz clic para iniciar sesión de nuevo y seguir recibiendo avisos.")
            .Show();
    }

    /// <summary>Se llama una vez por tanda de avisos.</summary>
    public void PlayCustomSound()
    {
        lock (_soundLock) _player?.Play();
    }

    /// <summary>Para vistas previas del sonido.</summary>
    public void PreviewSound()
    {
        lock (_soundLock)
        {
            if (_player != null) _player.Play();
            else if (_soundEnabled) SystemSounds.Asterisk.Play();
        }
    }
}