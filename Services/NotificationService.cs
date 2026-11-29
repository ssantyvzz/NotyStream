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

    public NotificationService()
    {
        ToastNotificationManagerCompat.OnActivated += toastArgs =>
        {
            var args = ToastArguments.Parse(toastArgs.Argument);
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

        if (silent)
            builder.AddAudio(new ToastAudio { Silent = true });

        builder.Show();
    }

    /// <summary>Se llama una vez por tanda de avisos.</summary>
    public void PlayCustomSound()
    {
        lock (_soundLock) _player?.Play();
    }

    /// <summary>Para el botón "Probar sonido".</summary>
    public void PreviewSound()
    {
        lock (_soundLock)
        {
            if (_player != null) _player.Play();
            else if (_soundEnabled) SystemSounds.Asterisk.Play();
        }
    }
}