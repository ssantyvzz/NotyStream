using System.Diagnostics;
using TwitchNotifier.Models;
using TwitchNotifier.Services;

namespace TwitchNotifier;

public class TrayApplicationContext : ApplicationContext
{
    private readonly StorageService _storage = new();
    private readonly AppSettings _settings;
    private readonly TwitchUserService _user;
    private readonly NotificationService _notifier;
    private readonly AvatarService _avatars;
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

        if (!_storage.SettingsExist() || string.IsNullOrWhiteSpace(_settings.ClientId)
            || _settings.ClientId == "TU_CLIENT_ID")
        {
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
                "Twitch Notifier");

            Process.Start(new ProcessStartInfo(_storage.Folder) { UseShellExecute = true });
            Environment.Exit(0);
        }

        _muted = new HashSet<string>(_settings.MutedChannels.Select(c => c.Trim().ToLower()));

        // ---------- Servicios ----------
        _user = new TwitchUserService(_settings.ClientId, _settings.ClientSecret, _storage);

        // Primer arranque: registra los directos en curso sin notificar
        bool firstRun = !_storage.NotifiedExists();
        if (firstRun) _storage.SaveNotified(new Dictionary<string, string>());

        var tracker = new StreamTracker(_storage.LoadNotified());
        tracker.OnStateChanged += state => _storage.SaveNotified(state);

        _notifier = new NotificationService();
        _notifier.ConfigureSound(_settings.SoundEnabled, _settings.CustomSoundPath);

        // Avatares: se descargan una vez a %AppData%\TwitchNotifier\cache\avatars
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
            PauseCheck = IsPaused
        };

        // ---------- Menú de la bandeja ----------
        _statusItem = new ToolStripMenuItem("Iniciando...") { Enabled = false };

        _liveItem = new ToolStripMenuItem("En directo ahora");
        _liveItem.Font = new Font(_liveItem.Font, FontStyle.Bold);
        _liveItem.Click += (s, e) => ShowLiveList();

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
            Text = "Twitch Notifier",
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

        // Revisa cada 15 s si terminó una pausa, para actualizar el texto del menú
        _uiTimer = new System.Windows.Forms.Timer { Interval = 15000 };
        _uiTimer.Tick += (s, e) => RefreshPauseUi();
        _uiTimer.Start();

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
        _tray.Text = n > 0 ? $"Twitch Notifier · {n} en directo" : "Twitch Notifier";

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
                GetPauseStatus: GetPauseStatus);

            List<string> muted;
            lock (_mutedLock) muted = _muted.ToList();

            // La ventana trabaja con una copia: si cancelas, nada cambia
            var working = new AppSettings
            {
                IntervalSeconds = _settings.IntervalSeconds,
                SoundEnabled = _settings.SoundEnabled,
                CustomSoundPath = _settings.CustomSoundPath,
                MutedChannels = muted
            };

            using var form = new SettingsForm(working, StartupService.IsEnabled(),
                _storage.Folder, LogService.FilePath, _user.IsLoggedIn, actions);

            if (form.ShowDialog() == DialogResult.OK)
                ApplySettings(form);
        }
        catch (Exception ex)
        {
            LogService.Error("Error en la ventana de configuración", ex);
            MessageBox.Show(ex.Message, "Twitch Notifier");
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
            MessageBox.Show("No se pudo cambiar el inicio con Windows: " + ex.Message, "Twitch Notifier");
        }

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
        var dest = Path.Combine(_storage.Folder, "notification.wav");

        if (form.ResetSound)
        {
            _notifier.ConfigureSound(false, null); // suelta el archivo
            try { if (File.Exists(dest)) File.Delete(dest); } catch { /* no es crítico */ }
            _settings.CustomSoundPath = "";
        }
        else if (form.NewSoundSource != null)
        {
            try
            {
                _notifier.ConfigureSound(false, null); // suelta el archivo anterior
                File.Copy(form.NewSoundSource, dest, overwrite: true);
                _settings.CustomSoundPath = dest;
            }
            catch (Exception ex)
            {
                LogService.Error("No se pudo copiar el sonido elegido", ex);
                MessageBox.Show("No se pudo guardar el sonido elegido: " + ex.Message, "Twitch Notifier");
            }
        }

        // Si el sonido está activado y el archivo no carga, vuelve al de Windows
        if (_settings.SoundEnabled && !_notifier.ConfigureSound(true, _settings.CustomSoundPath))
        {
            _settings.CustomSoundPath = "";
            _notifier.ConfigureSound(true, null);
        }
        else if (!_settings.SoundEnabled)
        {
            _notifier.ConfigureSound(false, _settings.CustomSoundPath);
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
                    "Se abrirá Twitch en tu navegador para que autorices la app.\n" +
                    "Acepta el permiso para leer tus canales seguidos.",
                    "Twitch Notifier");
                await _user.LoginAsync();
                LogService.Info("Sesión iniciada.");
            }

            SetRunningStatus();
            _monitor.Start(); // es seguro llamarlo varias veces
        }
        catch (Exception ex)
        {
            LogService.Error("Fallo de inicio de sesión", ex);
            _statusItem.Text = $"Sin sesión: {Truncate(ex.Message, 35)}";
            MessageBox.Show(ex.Message, "Twitch Notifier");
        }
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
        _monitor.Stop();
        _tray.Visible = false;
        _tray.Dispose();
        Application.Exit();
    }
}