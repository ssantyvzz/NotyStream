using Microsoft.Toolkit.Uwp.Notifications;
using System.Diagnostics;
using TwitchNotifier.Models;

namespace TwitchNotifier.Services;

public class NotificationService
{
    public NotificationService()
    {
        // Se ejecuta cuando el usuario hace clic en el toast
        ToastNotificationManagerCompat.OnActivated += toastArgs =>
        {
            var args = ToastArguments.Parse(toastArgs.Argument);
            if (args.TryGetValue("url", out var url))
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
        };
    }

    public void ShowLive(StreamInfo stream)
    {
        new ToastContentBuilder()
            .AddArgument("url", $"https://www.twitch.tv/{stream.UserLogin}")
            .AddText($"🔴 {stream.UserName} está en vivo")
            .AddText(stream.Title)
            .AddText(string.IsNullOrWhiteSpace(stream.GameName) ? "Sin categoría" : stream.GameName)
            .Show();
    }
}