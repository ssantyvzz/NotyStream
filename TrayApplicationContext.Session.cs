using System.Diagnostics;
using NotyStream.Models;
using NotyStream.Services;

namespace NotyStream;

// EN: Session (sign-in, sign-out, expiry), update checks and the test notification.
// ES: Sesión (inicio, cierre, caducidad), búsqueda de actualizaciones y aviso de prueba.
public partial class TrayApplicationContext
{
    // EN: Channel used by the sample notification when nobody is live (a real, harmless channel).
    // ES: Canal que usa el aviso de ejemplo cuando nadie está en directo (un canal real e inofensivo).
    private const string SampleChannelLogin = "twitch";

    // ===== Session / Sesión =====
    private async Task LoginAndStartAsync()
    {
        try
        {
            if (!_user.IsLoggedIn)
            {
                SetStatus(TrayStatus.WaitingForAuthorization);
                MessageBox.Show(
                    (_sessionExpired ? Loc.T("login.promptExpired") : "") + Loc.T("login.prompt"),
                    AppInfo.Name);

                await _user.LoginAsync();
                LogService.Info("Signed in.");

                if (_sessionExpired)
                {
                    // EN: After an expired session there may be many new streams: they are summarized.
                    // ES: Tras una sesión caducada puede haber muchos directos nuevos: se resumen.
                    _sessionExpired = false;
                    _monitor.TreatNextCheckAsResume();
                }
            }

            SetStatus(TrayStatus.Monitoring);
            _monitor.Start(); // EN: safe to call several times / ES: es seguro llamarlo varias veces
        }
        catch (Exception ex)
        {
            LogService.Error("Sign-in failed", ex);
            SetStatus(TrayStatus.SignedOut, ex.Message);
            MessageBox.Show(ex.Message, AppInfo.Name);
        }
    }

    private void HandleSessionExpired()
    {
        _sessionExpired = true;
        _snapshot = null;
        RefreshLiveUi();

        SetStatus(TrayStatus.SessionExpired);
        _notifier.ShowSessionExpired();
    }

    private async Task LogoutAsync()
    {
        _monitor.Stop();
        await _user.LogoutAsync();

        _snapshot = null; // EN: the list stops showing the previous account's data / ES: la lista deja de mostrar datos de la cuenta anterior
        RefreshLiveUi();

        SetStatus(TrayStatus.SignedOut);
        LogService.Info("Signed out by the user.");
    }

    // ===== Test notification / Aviso de prueba =====
    private async Task SendTestNotificationAsync()
    {
        // EN: If somebody is live, use that channel so the real avatar shows too.
        // ES: Si hay alguien en directo, se usa su canal para ver también el avatar real.
        var live = _snapshot?.Streams.OrderByDescending(s => s.ViewerCount).FirstOrDefault();

        var sample = live != null
            ? new StreamInfo
            {
                UserLogin = live.UserLogin,
                UserName = live.UserName,
                GameName = live.GameName,
                Title = Loc.T("test.prefix") + live.Title
            }
            : new StreamInfo
            {
                UserLogin = SampleChannelLogin,
                UserName = Loc.T("test.title"),
                GameName = "Just Chatting",
                Title = Loc.T("test.body")
            };

        if (live != null)
            await _notifier.PrepareAsync(new[] { sample }); // EN: so the avatar shows / ES: para que salga el avatar

        _notifier.ShowLive(sample);
        _notifier.PlaySelectedSound();
    }

    // ===== Updates / Actualizaciones =====
    private async Task<UpdateOutcome> CheckUpdatesAsync(bool manual)
    {
        if (!AppInfo.UpdatesConfigured)
            return new UpdateOutcome(Loc.T("update.notConfigured"), false);

        try
        {
            var info = await _updates.CheckAsync();

            if (info == null)
            {
                _updateInfo = null;
                _updateItem.Visible = false;
                return new UpdateOutcome(Loc.T("update.upToDate", AppInfo.VersionText), false);
            }

            _updateInfo = info;
            _updateItem.Text = Loc.T("tray.updateVersion", info.Version);
            _updateItem.Visible = true;

            // EN: A toast announces each version only once; the menu entry stays visible.
            // ES: Con toast solo se avisa una vez por versión; en el menú queda visible.
            if (!manual && _settings.LastUpdateNotified != info.Version)
            {
                _settings.LastUpdateNotified = info.Version;
                _storage.SaveSettings(_settings);
                _notifier.ShowUpdate(info);
                LogService.Info($"New version available: {info.Version}");
            }

            return new UpdateOutcome(Loc.T("update.available", info.Version, AppInfo.VersionText), true);
        }
        catch (Exception ex)
        {
            LogService.Error("Could not check for updates", ex);
            return new UpdateOutcome(Loc.T("update.failed", ex.Message), false);
        }
    }

    private void OpenUpdatePage()
    {
        var url = _updateInfo?.Url;
        if (url == null || !url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase)) return;

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            LogService.Error("Could not open the release page", ex);
        }
    }
}
