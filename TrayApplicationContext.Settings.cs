using NotyStream.Models;
using NotyStream.Services;

namespace NotyStream;

// EN: Settings window: open it with a copy of the settings and apply what the user saved.
// ES: Ventana de configuración: se abre con una copia de los ajustes y se aplica lo que el usuario guardó.
public partial class TrayApplicationContext
{
    private void OpenSettings()
    {
        if (_settingsOpen) return;

        try
        {
            _settingsOpen = true;

            var actions = new SettingsActions(
                LoadChannels: () => _user.GetFollowedChannelsAsync(),
                GetAccountName: () => _user.GetDisplayNameAsync(),
                Logout: LogoutAsync,
                SetPause: SetPause,
                GetPauseStatus: _pause.Describe,
                SendTestNotification: SendTestNotificationAsync,
                CheckUpdates: () => CheckUpdatesAsync(manual: true),
                OpenUpdatePage: OpenUpdatePage);

            List<string> muted;
            lock (_mutedLock) muted = _muted.ToList();

            // EN: The window works on a copy: if the user cancels, nothing changes.
            // ES: La ventana trabaja con una copia: si cancelas, nada cambia.
            var working = new AppSettings
            {
                IntervalSeconds = _settings.IntervalSeconds,
                SoundEnabled = _settings.SoundEnabled,
                CustomSoundPath = _settings.CustomSoundPath,
                SoundChoice = _settings.SoundChoice,
                MutedChannels = muted,
                NotifyAfterPause = _settings.NotifyAfterPause,
                CheckUpdates = _settings.CheckUpdates,
                Language = _settings.Language
            };

            using var form = new SettingsForm(working, StartupService.IsEnabled(), _user.IsLoggedIn, actions);

            if (form.ShowDialog() == DialogResult.OK)
                ApplySettings(form);
        }
        catch (Exception ex)
        {
            LogService.Error("Error in the settings window", ex);
            MessageBox.Show(ex.Message, AppInfo.Name);
        }
        finally
        {
            _settingsOpen = false;
        }
    }

    private void ApplySettings(SettingsForm form)
    {
        // EN: Interval (applied without restarting). / ES: Intervalo (se aplica sin reiniciar).
        if (form.IntervalSeconds != _settings.IntervalSeconds)
        {
            _settings.IntervalSeconds = form.IntervalSeconds;
            _monitor.SetInterval(TimeSpan.FromSeconds(Math.Max(15, form.IntervalSeconds)));
            LogService.Info($"Check interval changed to {form.IntervalSeconds} s.");
        }

        ApplyStartup(form.StartWithWindows);

        _settings.NotifyAfterPause = form.NotifyAfterPause;
        _settings.CheckUpdates = form.CheckUpdates;

        ApplySound(form);

        // EN: Muted channels. / ES: Canales silenciados.
        lock (_mutedLock)
        {
            _muted.Clear();
            foreach (var login in form.MutedChannels) _muted.Add(login);
            _settings.MutedChannels = form.MutedChannels;
        }

        bool languageChanged = form.Language != _settings.Language;
        _settings.Language = form.Language;

        _storage.SaveSettings(_settings);

        if (languageChanged)
        {
            // EN: The open live list keeps the old language, so it is closed; it reopens in the new one.
            // ES: La lista de directos abierta conserva el idioma anterior, así que se cierra; se reabre en el nuevo.
            Loc.SetLanguage(_settings.Language);
            _liveForm?.Close();
            ApplyMenuTexts();
        }
        else
        {
            // EN: The live list marks the muted channels, so it is refreshed.
            // ES: La lista de directos marca los silenciados, así que se refresca.
            RefreshLiveUi();
        }
    }

    private void ApplyStartup(bool enabled)
    {
        try
        {
            if (enabled != StartupService.IsEnabled())
                StartupService.SetEnabled(enabled);
        }
        catch (Exception ex)
        {
            LogService.Error("Could not change the Windows startup setting", ex);
            MessageBox.Show(Loc.T("settings.startupFailed", ex.Message), AppInfo.Name);
        }
    }

    private void ApplySound(SettingsForm form)
    {
        _settings.SoundEnabled = form.SoundEnabled;
        _settings.SoundChoice = form.SoundChoice;

        // EN: A newly chosen file is copied into the data folder (replacing the previous one). The custom
        //     file is kept when the user switches to another sound, so they can go back to it.
        // ES: Si elegiste un archivo nuevo, se copia a la carpeta de datos (reemplaza al anterior).
        //     El archivo propio se conserva aunque cambies a otro sonido, para poder volver a él.
        if (form.NewSoundSource != null)
        {
            try
            {
                _notifier.ConfigureSound(false, SoundCatalog.Windows, null); // EN: release the old file / ES: suelta el archivo anterior
                File.Copy(form.NewSoundSource, AppPaths.CustomSound, overwrite: true);
                _settings.CustomSoundPath = AppPaths.CustomSound;
            }
            catch (Exception ex)
            {
                LogService.Error("Could not copy the chosen sound", ex);
                MessageBox.Show(Loc.T("sound.saveFailed", ex.Message), AppInfo.Name);

                if (_settings.SoundChoice == SoundCatalog.Custom)
                    _settings.SoundChoice = SoundCatalog.Windows;
            }
        }

        var choice = _settings.SoundChoice ?? SoundCatalog.Windows;

        if (!_settings.SoundEnabled)
        {
            _notifier.ConfigureSound(false, choice, _settings.CustomSoundPath);
        }
        else if (!_notifier.ConfigureSound(true, choice, _settings.CustomSoundPath))
        {
            // EN: If the sound does not load, fall back to Windows' so there is still an audible alert.
            // ES: Si el sonido no carga, se vuelve al de Windows para no quedarse sin aviso sonoro.
            LogService.Info($"Sound '{choice}' could not be loaded; using the Windows sound.");
            _settings.SoundChoice = SoundCatalog.Windows;
            _notifier.ConfigureSound(true, SoundCatalog.Windows, null);
        }
    }
}
