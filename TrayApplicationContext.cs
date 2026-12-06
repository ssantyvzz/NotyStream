using System.Diagnostics;
using NotyStream.Models;
using NotyStream.Services;

namespace NotyStream;

/// <summary>
/// EN: The heart of the app: owns the tray icon and its menu, wires the services together and keeps the
///     status text. It is split by responsibility: this file (core, menu, status, live list, pause),
///     TrayApplicationContext.Settings.cs (settings window) and TrayApplicationContext.Session.cs
///     (sign-in, updates, test notification).
/// ES: El corazón de la app: posee el ícono de bandeja y su menú, conecta los servicios y mantiene el
///     texto de estado. Se divide por responsabilidad: este archivo (núcleo, menú, estado, lista de
///     directos, pausa), TrayApplicationContext.Settings.cs (ventana de configuración) y
///     TrayApplicationContext.Session.cs (inicio de sesión, actualizaciones, aviso de prueba).
/// </summary>
public partial class TrayApplicationContext : ApplicationContext
{
    // EN: What the status line of the menu reports. / ES: Lo que informa la línea de estado del menú.
    private enum TrayStatus
    {
        Starting,
        WaitingForAuthorization,
        Monitoring,
        SignedOut,
        SessionExpired,
        Error
    }

    private const string ClientIdPlaceholder = "YOUR_CLIENT_ID";
    private const string LegacyClientIdPlaceholder = "TU_CLIENT_ID";

    // ===== Services / Servicios =====
    private readonly StorageService _storage = new();
    private readonly AppSettings _settings;
    private readonly TwitchUserService _user;
    private readonly NotificationService _notifier;
    private readonly AvatarService _avatars;
    private readonly UpdateChecker _updates = new();
    private readonly PauseController _pause = new();
    private readonly StreamMonitor _monitor;

    // ===== Tray UI / Interfaz de bandeja =====
    private readonly NotifyIcon _tray;
    private readonly ContextMenuStrip _menu = new();
    private readonly ToolStripMenuItem _statusItem = new() { Enabled = false };
    private readonly ToolStripMenuItem _liveItem = new();
    private readonly ToolStripMenuItem _updateItem = new() { Visible = false };
    private readonly ToolStripMenuItem _settingsItem = new();
    private readonly ToolStripMenuItem _pauseMenu = new();
    private readonly ToolStripMenuItem _pause30Item = new();
    private readonly ToolStripMenuItem _pause60Item = new();
    private readonly ToolStripMenuItem _pause120Item = new();
    private readonly ToolStripMenuItem _pauseUntilItem = new();
    private readonly ToolStripMenuItem _resumeItem = new() { Enabled = false };
    private readonly ToolStripMenuItem _signInItem = new();
    private readonly ToolStripMenuItem _exitItem = new();
    private readonly System.Windows.Forms.Timer _uiTimer;
    private readonly System.Windows.Forms.Timer _updateTimer;

    // ===== State / Estado =====
    private readonly HashSet<string> _muted;
    private readonly object _mutedLock = new();
    private bool _settingsOpen;
    private bool _wasPaused;
    private bool _sessionExpired;
    private TrayStatus _status = TrayStatus.Starting;
    private string _statusDetail = "";
    private UpdateInfo? _updateInfo;

    // EN: Last snapshot of the followed live streams (written by the monitor, read by the UI).
    // ES: Última foto de los directos de tus seguidos (la escribe el monitor, la lee la interfaz).
    private volatile LiveSnapshot? _snapshot;
    private LiveListForm? _liveForm;

    public TrayApplicationContext()
    {
        // ----- Settings and language / Configuración e idioma -----
        _settings = _storage.LoadSettings();
        Loc.SetLanguage(_settings.Language);

        // EN: Client ID: the one in settings.json (for people with their own Twitch app) or, if none,
        //     the one built into the program. That way new users only have to sign in.
        // ES: Client ID: el de settings.json (para quien usa su propia app de Twitch) o, si no hay,
        //     el incorporado en el programa. Así quien instala la app solo tiene que iniciar sesión.
        var ownClientId = _settings.ClientId?.Trim() ?? "";
        bool useOwnApp = ownClientId.Length > 0
                         && ownClientId != ClientIdPlaceholder
                         && ownClientId != LegacyClientIdPlaceholder;
        string clientId = useOwnApp ? ownClientId : AppInfo.EmbeddedClientId;

        if (string.IsNullOrWhiteSpace(clientId))
            ExitBecauseClientIdIsMissing();

        _muted = new HashSet<string>(_settings.MutedChannels.Select(c => c.Trim().ToLower()));

        // ----- Services / Servicios -----
        // EN: The secret is only used with an own Confidential app; the built-in Client ID has none.
        // ES: El secret solo se usa con una app propia Confidential; con el Client ID incorporado no hay secret.
        _user = new TwitchUserService(clientId, useOwnApp ? _settings.ClientSecret : "", _storage);

        // EN: First run: register the streams already live without notifying.
        // ES: Primer arranque: registra los directos en curso sin notificar.
        bool firstRun = !_storage.NotifiedExists();
        if (firstRun) _storage.SaveNotified(new Dictionary<string, string>());

        var tracker = new StreamTracker(_storage.LoadNotified());
        tracker.OnStateChanged += state => _storage.SaveNotified(state);

        _notifier = new NotificationService();
        ConfigureStartupSound();

        // EN: Avatars are downloaded once into %AppData%\NotyStream\cache\avatars.
        // ES: Los avatares se descargan una vez a %AppData%\NotyStream\cache\avatars.
        _avatars = new AvatarService(AppPaths.AvatarCache, logins => _user.GetProfileImageUrlsAsync(logins));
        _avatars.AvatarsUpdated += () =>
        {
            try { _menu.BeginInvoke(RefreshLiveUi); } // EN: the list redraws with the new avatars / ES: la lista se redibuja con los avatares nuevos
            catch (Exception) { /* EN: the app is closing / ES: la aplicación se está cerrando */ }
        };
        _notifier.Avatars = _avatars;

        var interval = TimeSpan.FromSeconds(Math.Max(15, _settings.IntervalSeconds));

        _monitor = new StreamMonitor(async () =>
        {
            var all = await _user.GetFollowedLiveStreamsAsync();

            // EN: The list shows every live stream, muted ones included.
            // ES: La lista muestra todos los directos, incluidos los silenciados.
            PublishSnapshot(all);

            // EN: Notifications, however, exclude the muted channels.
            // ES: Los avisos, en cambio, excluyen a los silenciados.
            lock (_mutedLock)
                return all.Where(s => !_muted.Contains(s.UserLogin.ToLower())).ToList();
        }, tracker, _notifier, interval, firstRun)
        {
            PauseCheck = () => _pause.IsPaused,
            NotifyAfterPause = () => _settings.NotifyAfterPause
        };

        // ----- Menu and tray icon / Menú e ícono de bandeja -----
        BuildMenu();

        // EN: Force the handle creation so BeginInvoke works from other threads.
        // ES: Fuerza la creación del handle para poder usar BeginInvoke desde otros hilos.
        _ = _menu.Handle;

        _tray = new NotifyIcon
        {
            Icon = GetAppIcon(),
            Text = AppInfo.Name,
            Visible = true,
            ContextMenuStrip = _menu
        };

        // EN: Left click on the icon = live list (right click opens the menu).
        // ES: Clic izquierdo en el ícono = lista de directos (el derecho abre el menú).
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) ShowLiveList();
        };

        ApplyMenuTexts();

        // ----- Monitor events (raised from another thread) / Eventos del monitor (llegan desde otro hilo) -----
        _monitor.OnError += message =>
            _menu.BeginInvoke(() => SetStatus(TrayStatus.Error, message));

        _monitor.OnRecovered += () =>
            _menu.BeginInvoke(() => SetStatus(TrayStatus.Monitoring));

        // EN: The session expired: a toast tells the user, and clicking it signs in again.
        // ES: La sesión caducó: se avisa con un toast y un clic vuelve a iniciar sesión.
        _monitor.OnSessionExpired += () =>
            _menu.BeginInvoke(HandleSessionExpired);

        _notifier.LoginRequested += () =>
            _menu.BeginInvoke(async () => await LoginAndStartAsync());

        // EN: Every 15 s, check whether a pause ended so the menu text stays right.
        // ES: Revisa cada 15 s si terminó una pausa, para actualizar el texto del menú.
        _uiTimer = new System.Windows.Forms.Timer { Interval = 15000 };
        _uiTimer.Tick += (_, _) => RefreshPauseUi();
        _uiTimer.Start();

        // EN: Update checks: the first one a minute after startup, then once a day.
        // ES: Búsqueda de actualizaciones: la primera al minuto de arrancar y luego una vez al día.
        _updateTimer = new System.Windows.Forms.Timer { Interval = 60_000 };
        _updateTimer.Tick += async (_, _) =>
        {
            _updateTimer.Interval = 24 * 60 * 60 * 1000;
            if (_settings.CheckUpdates)
                await CheckUpdatesAsync(manual: false);
        };
        _updateTimer.Start();

        _menu.BeginInvoke(async () => await LoginAndStartAsync());
    }

    // ===== Startup helpers / Ayudas de arranque =====

    /// <summary>
    /// EN: Stops the app when there is no Client ID to use (a build from source without one).
    /// ES: Detiene la app cuando no hay Client ID que usar (compilación desde el código sin uno).
    /// </summary>
    private void ExitBecauseClientIdIsMissing()
    {
        if (!_storage.SettingsExist())
        {
            _settings.ClientId = ClientIdPlaceholder;
            _settings.ClientSecret = "";
            _storage.SaveSettings(_settings);
        }

        MessageBox.Show(Loc.T("setup.missingClientId", _storage.Folder), AppInfo.Name);
        Process.Start(new ProcessStartInfo(_storage.Folder) { UseShellExecute = true });
        Environment.Exit(0);
    }

    /// <summary>
    /// EN: Applies the saved sound at startup. New users start with a bundled sound.
    /// ES: Aplica el sonido guardado al arrancar. Quien instala por primera vez empieza con uno de los incluidos.
    /// </summary>
    private void ConfigureStartupSound()
    {
        if (!_storage.SettingsExist() && string.IsNullOrWhiteSpace(_settings.SoundChoice))
            _settings.SoundChoice = SoundCatalog.DefaultForNewUsers;

        var choice = SoundCatalog.Resolve(_settings);
        if (!_notifier.ConfigureSound(_settings.SoundEnabled, choice, _settings.CustomSoundPath))
        {
            LogService.Info($"Sound '{choice}' could not be loaded; using the Windows sound.");
            _notifier.ConfigureSound(_settings.SoundEnabled, SoundCatalog.Windows, null);
        }
    }

    // ===== Menu / Menú =====
    private void BuildMenu()
    {
        _liveItem.Font = new Font(_liveItem.Font, FontStyle.Bold);
        _liveItem.Click += (_, _) => ShowLiveList();
        _updateItem.Click += (_, _) => OpenUpdatePage();
        _settingsItem.Click += (_, _) => OpenSettings();

        _pause30Item.Click += (_, _) => SetPause(30);
        _pause60Item.Click += (_, _) => SetPause(60);
        _pause120Item.Click += (_, _) => SetPause(120);
        _pauseUntilItem.Click += (_, _) => SetPause(-1);
        _resumeItem.Click += (_, _) => SetPause(0);
        _pauseMenu.DropDownItems.AddRange(new ToolStripItem[]
        {
            _pause30Item, _pause60Item, _pause120Item, _pauseUntilItem,
            new ToolStripSeparator(), _resumeItem
        });

        _signInItem.Click += async (_, _) => await LoginAndStartAsync();
        _exitItem.Click += (_, _) => ExitApp();

        _menu.Items.AddRange(new ToolStripItem[]
        {
            _statusItem, new ToolStripSeparator(),
            _liveItem, _updateItem, _settingsItem, _pauseMenu, _signInItem,
            new ToolStripSeparator(), _exitItem
        });
    }

    /// <summary>
    /// EN: Sets every menu text in the current language. Call it at startup and after a language change.
    /// ES: Pone todos los textos del menú en el idioma actual. Se llama al arrancar y tras cambiar de idioma.
    /// </summary>
    private void ApplyMenuTexts()
    {
        _settingsItem.Text = Loc.T("tray.settings");
        _pauseMenu.Text = Loc.T("tray.pause");
        _pause30Item.Text = Loc.T("tray.pause30");
        _pause60Item.Text = Loc.T("tray.pause60");
        _pause120Item.Text = Loc.T("tray.pause120");
        _pauseUntilItem.Text = Loc.T("tray.pauseUntil");
        _resumeItem.Text = Loc.T("tray.resume");
        _signInItem.Text = Loc.T("tray.signIn");
        _exitItem.Text = Loc.T("tray.exit");
        _updateItem.Text = _updateInfo != null
            ? Loc.T("tray.updateVersion", _updateInfo.Version)
            : Loc.T("tray.update");

        RefreshLiveUi();
        RefreshStatus();
    }

    // ===== Status line / Línea de estado =====
    private void SetStatus(TrayStatus status, string detail = "")
    {
        _status = status;
        _statusDetail = detail;
        RefreshStatus();
    }

    private void RefreshStatus() => _statusItem.Text = ComposeStatusText();

    private string ComposeStatusText()
    {
        // EN: While paused, the pause state takes over the line (when signed in).
        // ES: Mientras hay pausa, el estado de la pausa ocupa la línea (con sesión iniciada).
        bool signedIn = _status is TrayStatus.Monitoring or TrayStatus.Error;
        if (signedIn && _pause.IsPaused) return "⏸ " + _pause.Describe();

        return _status switch
        {
            TrayStatus.Starting => Loc.T("status.starting"),
            TrayStatus.WaitingForAuthorization => Loc.T("status.waitingAuth"),
            TrayStatus.Monitoring => Loc.T("status.monitoring"),
            TrayStatus.SignedOut => string.IsNullOrEmpty(_statusDetail)
                ? Loc.T("status.signedOut")
                : Loc.T("status.signedOutReason", Truncate(_statusDetail, 35)),
            TrayStatus.SessionExpired => Loc.T("status.sessionExpired"),
            TrayStatus.Error => Loc.T("status.error", Truncate(_statusDetail, 40)),
            _ => ""
        };
    }

    // ===== Live list / Lista de directos =====

    /// <summary>
    /// EN: Called from the monitor thread with the latest live streams.
    /// ES: Se llama desde el hilo del monitor con los últimos directos.
    /// </summary>
    private void PublishSnapshot(List<StreamInfo> all)
    {
        _snapshot = new LiveSnapshot(all, DateTime.Now);

        // EN: Download missing avatars in the background (do not wait).
        // ES: Descarga en segundo plano los avatares que falten (sin esperar).
        _ = _avatars.EnsureAsync(all.Select(s => s.UserLogin).ToList());

        try
        {
            _menu.BeginInvoke(RefreshLiveUi);
        }
        catch (Exception)
        {
            // EN: The app is closing. / ES: La aplicación se está cerrando.
        }
    }

    private void RefreshLiveUi()
    {
        var snapshot = _snapshot;
        int count = snapshot?.Streams.Count ?? 0;

        _liveItem.Text = count > 0 ? Loc.T("tray.liveCount", count) : Loc.T("tray.live");
        _tray.Text = count > 0 ? Loc.T("tray.tooltipLive", AppInfo.Name, count) : AppInfo.Name;

        if (_liveForm != null && !_liveForm.IsDisposed)
            _liveForm.UpdateSnapshot(snapshot);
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
        _liveForm.FormClosed += (_, _) => _liveForm = null;
        _liveForm.Show();
    }

    private bool IsMutedLogin(string login)
    {
        lock (_mutedLock) return _muted.Contains(login.ToLower());
    }

    // ===== Pause / Pausa =====

    /// <summary>
    /// EN: 0 = resume, negative = until resumed, positive = minutes.
    /// ES: 0 = reanudar, negativo = hasta reanudar, positivo = minutos.
    /// </summary>
    private void SetPause(int minutes)
    {
        _pause.Set(minutes);
        OnPauseChanged();
    }

    private void OnPauseChanged()
    {
        _wasPaused = _pause.IsPaused;
        _resumeItem.Enabled = _wasPaused;
        RefreshStatus();
    }

    private void RefreshPauseUi()
    {
        if (_pause.IsPaused != _wasPaused) OnPauseChanged();
    }

    // ===== Utilities / Utilidades =====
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
        catch
        {
            // EN: Use the default icon. / ES: Usa el ícono por defecto.
        }

        return SystemIcons.Application;
    }

    private static string Truncate(string text, int max) =>
        text.Length <= max ? text : text[..max] + "...";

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
