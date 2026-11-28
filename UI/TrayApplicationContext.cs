using TwitchNotifier.Services;
using TwitchNotifier.Models;

namespace TwitchNotifier;

public class TrayApplicationContext : ApplicationContext
{
    private readonly NotifyIcon _tray;
    private readonly StreamMonitor _monitor;
    private readonly ToolStripMenuItem _statusItem;
    private readonly StorageService _storage = new();
    private readonly AppSettings _settings;
    private readonly TwitchUserService _user;

    public TrayApplicationContext()
    {
        _settings = _storage.LoadSettings();

        // Primera ejecución: crea el archivo con valores de ejemplo y avisa
        if (!_storage.SettingsExist() || string.IsNullOrWhiteSpace(_settings.ClientId))
        {
            _settings.ClientId = "TU_CLIENT_ID";
            _settings.ClientSecret = "TU_CLIENT_SECRET";
            _settings.Channels = new List<string> { "ibai", "auronplay", "rubius" };
            _storage.SaveSettings(_settings);

            MessageBox.Show(
                $"Se creó el archivo de configuración en:\n{_storage.Folder}\\settings.json\n\n" +
                "Edítalo con tu Client ID, Client Secret y canales, y vuelve a abrir la app.",
                "Twitch Notifier");

            System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(_storage.Folder) { UseShellExecute = true });

            Environment.Exit(0);
        }

        var userService = new TwitchUserService(_settings.ClientId, _settings.ClientSecret, _storage);
        _user = userService;

        var tracker = new StreamTracker(_storage.LoadNotified());
        tracker.OnStateChanged += state => _storage.SaveNotified(state);
        var notifier = new NotificationService();
        var interval = TimeSpan.FromSeconds(Math.Max(15, _settings.IntervalSeconds));

        _monitor = new StreamMonitor(() => userService.GetFollowedLiveStreamsAsync(),
            tracker, notifier, interval);

        // Menú contextual
        _statusItem = new ToolStripMenuItem("Monitoreando...") { Enabled = false };
        var menu = new ContextMenuStrip();
        menu.Items.Add(_statusItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Iniciar sesión con Twitch", null, async (s, e) => await LoginAndStartAsync());
        var startupItem = new ToolStripMenuItem("Iniciar con Windows")
        {
            Checked = StartupService.IsEnabled(),
            CheckOnClick = true
        };
        startupItem.CheckedChanged += (s, e) => StartupService.SetEnabled(startupItem.Checked);
        menu.Items.Add(startupItem);
        menu.Items.Add("Salir", null, (s, e) => ExitApp());
        menu.Items.Add("Abrir carpeta de configuración", null, (s, e) =>
            System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(_storage.Folder) { UseShellExecute = true }));
        _tray = new NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Application,
            Text = "Twitch Notifier",
            Visible = true,
            ContextMenuStrip = menu
        };

        // Los errores llegan desde otro hilo: actualizamos la UI de forma segura
        _monitor.OnError += msg =>
            menu.BeginInvoke(() => _statusItem.Text = $"Error: {Truncate(msg, 40)}");

        _monitor.OnRecovered += () =>
            menu.BeginInvoke(() => _statusItem.Text = "Monitoreando...");

        _ = LoginAndStartAsync();
    }

    private static string Truncate(string s, int max) =>
        s.Length <= max ? s : s[..max] + "...";

    private async Task LoginAndStartAsync()
    {
        try
        {
            if (!_user.IsLoggedIn)
            {
                MessageBox.Show(
                    "Se abrirá Twitch en tu navegador para que autorices la app.\n" +
                    "Acepta el permiso para leer tus canales seguidos.",
                    "Twitch Notifier");
                await _user.LoginAsync();
            }
            _statusItem.Text = "Monitoreando...";
            _monitor.Start(); // es seguro llamarlo varias veces
        }
        catch (Exception ex)
        {
            _statusItem.Text = $"Sin sesión: {Truncate(ex.Message, 35)}";
            MessageBox.Show(ex.Message, "Twitch Notifier");
        }
    }

    private void ExitApp()
    {
        _monitor.Stop();
        _tray.Visible = false; // evita íconos "fantasma"
        _tray.Dispose();
        Application.Exit();
    }
}