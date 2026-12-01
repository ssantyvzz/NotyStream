using System.Diagnostics;
using NotyStream.Models;
using NotyStream.Services;

namespace NotyStream;

public class TrayApplicationContext : ApplicationContext
{
    private readonly StorageService _storage = new();
    private readonly AppSettings _settings;
    private readonly TwitchUserService _user;
    private readonly NotificationService _notifier;
    private readonly AvatarService _avatars;
    private readonly UpdateChecker _updates = new();
    private bool _sessionExpired;
    private readonly ToolStripMenuItem _updateItem;
    private readonly System.Windows.Forms.Timer _updateTimer;
    private UpdateInfo? _updateInfo;
    private readonly StreamMonitor _monitor;
    private readonly NotifyIcon _tray;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _statusItem;
    private readonly ToolStripMenuItem _liveItem;
    private readonly ToolStripMenuItem _resumeItem;
    private readonly System.Windows.Forms.Timer _uiTimer;

    private readonly HashSet<string> _muted;
    private readonly object _mutedLock = new();
    private bool _settingsOpen;

    // Pausa de avisos: 0 = sin pausa; si no, momento (en ticks) hasta el que dura
    private long _pausedUntilTicks;
    private bool _wasPaused;

    // Última foto de los directos de tus seguidos (la escribe el monitor, la lee la interfaz)
    private volatile LiveSnapshot? _snapshot;
    private LiveListForm? _liveForm;

    public TrayApplicationContext()
    {
        // ---------- Configuración ----------
        _settings = _storage.LoadSettings();

        // Client ID: el de settings.json (para quien usa su propia app de Twitch) o, si no hay,
        // el incorporado en el programa. Así quien instala la app solo tiene que iniciar sesión.
        var ownClientId = _settings.ClientId?.Trim() ?? "";
        bool useOwnApp = ownClientId.Length > 0 && ownClientId != "TU_CLIENT_ID";
        string clientId = useOwnApp ? ownClientId : AppInfo.EmbeddedClientId;

        if (string.IsNullOrWhiteSpace(clientId))
        {
            // Compilación sin Client ID incorporado (por ejemplo, desde el código fuente)
            if (!_storage.SettingsExist())
            {
                _settings.ClientId = "TU_CLIENT_ID";
                _settings.ClientSecret = "";
                _storage.SaveSettings(_settings);
            }

            MessageBox.Show(
                $"Edita el archivo de configuración:\n{_storage.Folder}\\settings.json\n\n" +
                "Pon tu Client ID (y tu Client Secret si tu aplicación de Twitch es Confidential) " +
                "y vuelve a abrir la app.",
                "NotyStream");

            Process.Start(new ProcessStartInfo(_storage.Folder) { UseShellExecute = true });
            Environment.Exit(0);
        }

        _muted = new HashSet<string>(_settings.MutedChannels.Select(c => c.Trim().ToLower()));

        // ---------- Servicios ----------
        // El secret solo se usa con una app propia de tipo Confidential; con el Client ID incorporado no hay secret
        _user = new TwitchUserService(clientId, useOwnApp ? _settings.ClientSecret : "", _storage);

        // Primer arranque: registra los directos en curso sin notificar
        bool firstRun = !_storage.NotifiedExists();
        if (firstRun) _storage.SaveNotified(new Dictionary<string, string>());

        var tracker = new StreamTracker(_storage.LoadNotified());
        tracker.OnStateChanged += state => _storage.SaveNotified(state);

        _notifier = new NotificationService();

        // Sonido: quien instala la app por primera vez empieza con uno de los incluidos
        if (!_storage.SettingsExist() && string.IsNullOrWhiteSpace(_settings.SoundChoice))
            _settings.SoundChoice = SoundCatalog.DefaultForNewUsers;

        var soundChoice = SoundCatalog.Resolve(_settings);
        if (!_notifier.ConfigureSound(_settings.SoundEnabled, soundChoice, _settings.CustomSoundPath))
        {
            LogService.Info($"No se pudo cargar el sonido '{soundChoice}'; se usa el de Windows.");
            _notifier.ConfigureSound(_settings.SoundEnabled, SoundCatalog.Windows, null);
        }

        // Avatares: se descargan una vez a %AppData%\NotyStream\cache\avatars
        _avatars = new AvatarService(
            Path.Combine(_storage.Folder, "cache", "avatars"),
            logins => _user.GetProfileImageUrlsAsync(logins));
        _avatars.AvatarsUpdated += () =>
        {
            try { _menu.BeginInvoke(RefreshLiveUi); } // la lista se redibuja con los avatares nuevos
            catch (Exception) { /* la aplicación se está cerrando */ }
        };
        _notifier.Avatars = _avatars;

        var interval = TimeSpan.FromSeconds(Math.Max(15, _settings.IntervalSeconds));

        _monitor = new StreamMonitor(async () =>
        {
            var all = await _user.GetFollowedLiveStreamsAsync();

            // La lista muestra todos los directos, incluidos los silenciados
            PublishSnapshot(all);

            // Los avisos, en cambio, excluyen a los silenciados
            lock (_mutedLock)
                return all.Where(s => !_muted.Contains(s.UserLogin.ToLower())).ToList();
        }, tracker, _notifier, interval, firstRun)
        {
            PauseCheck = IsPaused,
            NotifyAfterPause = () => _settings.NotifyAfterPause
        };

        // ---------- Menú de la bandeja ----------
        _statusItem = new ToolStripMenuItem("Iniciando...") { Enabled = false };

        _liveItem = new ToolStripMenuItem("En directo ahora");
        _liveItem.Font = new Font(_liveItem.Font, FontStyle.Bold);
        _liveItem.Click += (s, e) => ShowLiveList();

        _updateItem = new ToolStripMenuItem("⬆ Nueva versión disponible") { Visible = false };
        _updateItem.Click += (s, e) => OpenUpdatePage();

        var pauseMenu = new ToolStripMenuItem("Pausar avisos");
        pauseMenu.DropDownItems.Add("30 minutos", null, (s, e) => SetPause(30));
        pauseMenu.DropDownItems.Add("1 hora", null, (s, e) => SetPause(60));
        pauseMenu.DropDownItems.Add("2 horas", null, (s, e) => SetPause(120));
        pauseMenu.DropDownItems.Add("Hasta que los reanude", null, (s, e) => SetPause(-1));
        pauseMenu.DropDownItems.Add(new ToolStripSeparator());
        _resumeItem = new ToolStripMenuItem("Reanudar avisos") { Enabled = false };
        _resumeItem.Click += (s, e) => SetPause(0);
        pauseMenu.DropDownItems.Add(_resumeItem);

        _menu = new ContextMenuStrip();
        _menu.Items.Add(_statusItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(_liveItem);
        _menu.Items.Add(_updateItem);
        _menu.Items.Add("Configuración...", null, (s, e) => OpenSettings());
        _menu.Items.Add(pauseMenu);
        _menu.Items.Add("Iniciar sesión con Twitch", null, async (s, e) => await LoginAndStartAsync());
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("Salir", null, (s, e) => ExitApp());

        // Fuerza la creación del handle para poder usar BeginInvoke desde otros hilos
        _ = _menu.Handle;

        // ---------- Ícono de bandeja ----------
        _tray = new NotifyIcon
        {
            Icon = GetAppIcon(),
            Text = "NotyStream",
            Visible = true,
            ContextMenuStrip = _menu
        };

        // Clic izquierdo en el ícono = lista de directos (el derecho abre el menú)
        _tray.MouseClick += (s, e) =>
        {
            if (e.Button == MouseButtons.Left) ShowLiveList();
        };

        // ---------- Eventos del monitor (llegan desde otro hilo) ----------
        _monitor.OnError += msg =>
            _menu.BeginInvoke(() => _statusItem.Text = $"Error: {Truncate(msg, 40)}");

        _monitor.OnRecovered += () =>
            _menu.BeginInvoke(SetRunningStatus);

        // La sesión caducó: se avisa con un toast y un clic vuelve a iniciar sesión
        _monitor.OnSessionExpired += () =>
            _menu.BeginInvoke(HandleSessionExpired);

        _notifier.LoginRequested += () =>
            _menu.BeginInvoke(async () => await LoginAndStartAsync());

        // Revisa cada 15 s si terminó una pausa, para actualizar el texto del menú
        _uiTimer = new System.Windows.Forms.Timer { Interval = 15000 };
        _uiTimer.Tick += (s, e) => RefreshPauseUi();
        _uiTimer.Start();

        // Búsqueda de actualizaciones: la primera al minuto de arrancar y luego una vez al día
        _updateTimer = new System.Windows.Forms.Timer { Interval = 60_000 };
        _updateTimer.Tick += async (s, e) =>
        {
            _updateTimer.Interval = 24 * 60 * 60 * 1000;
            if (_settings.CheckUpdates)
                await CheckUpdatesAsync(manual: false);
        };
        _updateTimer.Start();

        _menu.BeginInvoke(async () => await LoginAndStartAsync());
    }

    // =====================================================================
    //  Lista de directos
    // =====================================================================
    /// <summary>Se llama desde el hilo del monitor.</summary>
    private void PublishSnapshot(List<StreamInfo> all)
    {
        _snapshot = new LiveSnapshot(all, DateTime.Now);

        // Descarga en segundo plano los avatares que falten (sin esperar)
        _ = _avatars.EnsureAsync(all.Select(s => s.UserLogin).ToList());

        try
        {
            _menu.BeginInvoke(RefreshLiveUi);
        }
        catch (Exception)
        {
            // La aplicación se está cerrando
        }
    }

    private void RefreshLiveUi()
    {
        var snap = _snapshot;
        int n = snap?.Streams.Count ?? 0;

        _liveItem.Text = n > 0 ? $"En directo ahora ({n})" : "En directo ahora";
        _tray.Text = n > 0 ? $"NotyStream · {n} en directo" : "NotyStream";

        if (_liveForm != null && !_liveForm.IsDisposed)
            _liveForm.UpdateSnapshot(snap);
    }

    private void ShowLiveList()
    {
        if (_liveForm != null && !_liveForm.IsDisposed)
        {
            if (_liveForm.WindowState == FormWindowState.Minimized)
                _liveForm.WindowState = FormWindowState.Normal;
            _liveForm.Activate();
            return;
        }

        _liveForm = new LiveListForm(_snapshot, IsMutedLogin, _avatars.GetCachedPath);
        _liveForm.FormClosed += (s, e) => _liveForm = null;
        _liveForm.Show();
    }

    private bool IsMutedLogin(string login)
    {
        lock (_mutedLock) return _muted.Contains(login.ToLower());
    }

    // =====================================================================
    //  Pausa de avisos
    // =====================================================================
    private bool IsPaused()
    {
        var t = Interlocked.Read(ref _pausedUntilTicks);
        return t != 0 && DateTime.Now.Ticks < t;
    }

    private string GetPauseStatus()
    {
        if (!IsPaused()) return "Avisos activos.";

        var t = Interlocked.Read(ref _pausedUntilTicks);
        return t == DateTime.MaxValue.Ticks
            ? "Avisos pausados hasta que los reanudes."
            : $"Avisos pausados hasta las {new DateTime(t):HH:mm}.";
    }

    /// <summary>0 = reanudar, -1 = hasta reanudar, &gt;0 = minutos.</summary>
    private void SetPause(int minutes)
    {
        long ticks = minutes switch
        {
            0 => 0L,
            < 0 => DateTime.MaxValue.Ticks,
            _ => DateTime.Now.AddMinutes(minutes).Ticks
        };
        Interlocked.Exchange(ref _pausedUntilTicks, ticks);

        LogService.Info(minutes == 0 ? "Avisos reanudados."
            : minutes < 0 ? "Avisos pausados hasta que se reanuden."
            : $"Avisos pausados {minutes} minutos.");

        RefreshPauseUi();
    }

    private void RefreshPauseUi()
    {
        bool paused = IsPaused();

        if (paused)
            _statusItem.Text = "⏸ " + GetPauseStatus();
        else if (_wasPaused)
            _statusItem.Text = _user.IsLoggedIn ? "Monitoreando..." : "Sin sesión";

        _wasPaused = paused;
        _resumeItem.Enabled = paused;
    }

    private void SetRunningStatus()
    {
        _statusItem.Text = IsPaused() ? "⏸ " + GetPauseStatus() : "Monitoreando...";
    }

    // =====================================================================
    //  Ventana de configuración
    // =====================================================================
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
                GetPauseStatus: GetPauseStatus,
                SendTestNotification: SendTestNotificationAsync,
                CheckUpdates: () => CheckUpdatesAsync(manual: true),
                OpenUpdatePage: OpenUpdatePage);

            List<string> muted;
            lock (_mutedLock) muted = _muted.ToList();

            // La ventana trabaja con una copia: si cancelas, nada cambia
            var working = new AppSettings
            {
                IntervalSeconds = _settings.IntervalSeconds,
                SoundEnabled = _settings.SoundEnabled,
                CustomSoundPath = _settings.CustomSoundPath,
                SoundChoice = _settings.SoundChoice,
                MutedChannels = muted,
                NotifyAfterPause = _settings.NotifyAfterPause,
                CheckUpdates = _settings.CheckUpdates
            };

            using var form = new SettingsForm(working, StartupService.IsEnabled(),
                _storage.Folder, LogService.FilePath, _user.IsLoggedIn, actions);

            if (form.ShowDialog() == DialogResult.OK)
                ApplySettings(form);
        }
        catch (Exception ex)
        {
            LogService.Error("Error en la ventana de configuración", ex);
            MessageBox.Show(ex.Message, "NotyStream");
        }
        finally
        {
            _settingsOpen = false;
        }
    }

    private void ApplySettings(SettingsForm form)
    {
        // Intervalo (se aplica sin reiniciar)
        if (form.IntervalSeconds != _settings.IntervalSeconds)
        {
            _settings.IntervalSeconds = form.IntervalSeconds;
            _monitor.SetInterval(TimeSpan.FromSeconds(Math.Max(15, form.IntervalSeconds)));
            LogService.Info($"Intervalo cambiado a {form.IntervalSeconds} s.");
        }

        // Inicio con Windows
        try
        {
            if (form.StartWithWindows != StartupService.IsEnabled())
                StartupService.SetEnabled(form.StartWithWindows);
        }
        catch (Exception ex)
        {
            LogService.Error("No se pudo cambiar el inicio con Windows", ex);
            MessageBox.Show("No se pudo cambiar el inicio con Windows: " + ex.Message, "NotyStream");
        }

        // Pausa y actualizaciones
        _settings.NotifyAfterPause = form.NotifyAfterPause;
        _settings.CheckUpdates = form.CheckUpdates;

        // Sonido
        ApplySound(form);

        // Canales silenciados
        lock (_mutedLock)
        {
            _muted.Clear();
            foreach (var m in form.MutedChannels) _muted.Add(m);
            _settings.MutedChannels = form.MutedChannels;
        }

        _storage.SaveSettings(_settings);

        // La lista de directos marca los silenciados, así que se refresca
        RefreshLiveUi();
    }

    private void ApplySound(SettingsForm form)
    {
        _settings.SoundEnabled = form.SoundEnabled;
        _settings.SoundChoice = form.SoundChoice;

        // Si elegiste un archivo nuevo, se copia a la carpeta de datos (reemplaza al anterior).
        // El archivo propio se conserva aunque cambies a otro sonido, para poder volver a él.
        if (form.NewSoundSource != null)
        {
            var dest = Path.Combine(_storage.Folder, "notification.wav");
            try
            {
                _notifier.ConfigureSound(false, SoundCatalog.Windows, null); // suelta el archivo anterior
                File.Copy(form.NewSoundSource, dest, overwrite: true);
                _settings.CustomSoundPath = dest;
            }
            catch (Exception ex)
            {
                LogService.Error("No se pudo copiar el sonido elegido", ex);
                MessageBox.Show("No se pudo guardar el sonido elegido: " + ex.Message, "NotyStream");

                if (_settings.SoundChoice == SoundCatalog.Custom)
                    _settings.SoundChoice = SoundCatalog.Windows;
            }
        }

        if (!_settings.SoundEnabled)
        {
            _notifier.ConfigureSound(false, _settings.SoundChoice ?? SoundCatalog.Windows, _settings.CustomSoundPath);
        }
        else if (!_notifier.ConfigureSound(true, _settings.SoundChoice ?? SoundCatalog.Windows, _settings.CustomSoundPath))
        {
            // Si el sonido no carga, se vuelve al de Windows para no quedarse sin aviso sonoro
            LogService.Info($"No se pudo cargar el sonido '{_settings.SoundChoice}'; se usa el de Windows.");
            _settings.SoundChoice = SoundCatalog.Windows;
            _notifier.ConfigureSound(true, SoundCatalog.Windows, null);
        }
    }

    // =====================================================================
    //  Sesión
    // =====================================================================
    private async Task LoginAndStartAsync()
    {
        try
        {
            if (!_user.IsLoggedIn)
            {
                _statusItem.Text = "Esperando autorización...";
                MessageBox.Show(
                    (_sessionExpired ? "Tu sesión de Twitch expiró.\n\n" : "") +
                    "Se abrirá Twitch en tu navegador para que inicies sesión y autorices la app.\n" +
                    "Solo pide permiso para leer los canales que sigues.",
                    "NotyStream");
                await _user.LoginAsync();
                LogService.Info("Sesión iniciada.");

                if (_sessionExpired)
                {
                    // Tras una sesión caducada puede haber muchos directos nuevos: se resumen
                    _sessionExpired = false;
                    _monitor.TreatNextCheckAsResume();
                }
            }

            SetRunningStatus();
            _monitor.Start(); // es seguro llamarlo varias veces
        }
        catch (Exception ex)
        {
            LogService.Error("Fallo de inicio de sesión", ex);
            _statusItem.Text = $"Sin sesión: {Truncate(ex.Message, 35)}";
            MessageBox.Show(ex.Message, "NotyStream");
        }
    }

    private void HandleSessionExpired()
    {
        _sessionExpired = true;
        _snapshot = null;
        RefreshLiveUi();

        _statusItem.Text = "Sesión caducada: inicia sesión";
        _notifier.ShowSessionExpired();
    }

    private async Task LogoutAsync()
    {
        _monitor.Stop();
        await _user.LogoutAsync();

        _snapshot = null; // la lista deja de mostrar datos de la cuenta anterior
        RefreshLiveUi();

        _statusItem.Text = "Sin sesión";
        LogService.Info("Sesión cerrada por el usuario.");
    }

    // =====================================================================
    //  Aviso de prueba y actualizaciones
    // =====================================================================
    private async Task SendTestNotificationAsync()
    {
        // Si hay alguien en directo, se usa su canal para ver también el avatar real
        var live = _snapshot?.Streams.OrderByDescending(s => s.ViewerCount).FirstOrDefault();

        var sample = live != null
            ? new StreamInfo
            {
                UserLogin = live.UserLogin,
                UserName = live.UserName,
                GameName = live.GameName,
                Title = "[Prueba] " + live.Title
            }
            : new StreamInfo
            {
                UserLogin = "twitch",
                UserName = "Aviso de prueba",
                GameName = "Just Chatting",
                Title = "Así se verá un aviso cuando alguien inicie directo"
            };

        if (live != null)
            await _notifier.PrepareAsync(new[] { sample }); // para que salga el avatar

        _notifier.ShowLive(sample);
        _notifier.PlaySelectedSound();
    }

    private async Task<UpdateOutcome> CheckUpdatesAsync(bool manual)
    {
        if (!AppInfo.UpdatesConfigured)
            return new UpdateOutcome("La búsqueda de actualizaciones no está configurada en esta compilación.", false);

        try
        {
            var info = await _updates.CheckAsync();

            if (info == null)
            {
                _updateInfo = null;
                _updateItem.Visible = false;
                return new UpdateOutcome($"Estás al día (versión {AppInfo.VersionText}).", false);
            }

            _updateInfo = info;
            _updateItem.Text = $"⬆ Nueva versión disponible: {info.Version}";
            _updateItem.Visible = true;

            // Con toast solo se avisa una vez por versión; en el menú queda visible
            if (!manual && _settings.LastUpdateNotified != info.Version)
            {
                _settings.LastUpdateNotified = info.Version;
                _storage.SaveSettings(_settings);
                _notifier.ShowUpdate(info);
                LogService.Info($"Versión nueva disponible: {info.Version}");
            }

            return new UpdateOutcome(
                $"Hay una versión nueva: {info.Version} (tienes la {AppInfo.VersionText}).", true);
        }
        catch (Exception ex)
        {
            LogService.Error("No se pudo buscar actualizaciones", ex);
            return new UpdateOutcome("No se pudo comprobar: " + ex.Message, false);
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
            LogService.Error("No se pudo abrir la página de la versión", ex);
        }
    }

    // =====================================================================
    //  Utilidades
    // =====================================================================
    private static Icon GetAppIcon()
    {
        try
        {
            var path = Environment.ProcessPath;
            if (path != null)
            {
                var icon = Icon.ExtractAssociatedIcon(path);
                if (icon != null) return icon;
            }
        }
        catch { /* usa el ícono por defecto */ }

        return SystemIcons.Application;
    }

    private static string Truncate(string s, int max) =>
        s.Length <= max ? s : s[..max] + "...";

    private void ExitApp()
    {
        _uiTimer.Stop();
        _uiTimer.Dispose();
        _updateTimer.Stop();
        _updateTimer.Dispose();
        _monitor.Stop();
        _tray.Visible = false;
        _tray.Dispose();
        Application.Exit();
    }
}