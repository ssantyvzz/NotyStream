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
    private readonly StreamMonitor _monitor;
    private readonly NotifyIcon _tray;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _statusItem;
    private readonly ToolStripMenuItem _soundOnItem;

    private readonly HashSet<string> _muted;
    private readonly object _mutedLock = new();
    private bool _settingsOpen;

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
                _settings.ClientSecret = "TU_CLIENT_SECRET";
                _storage.SaveSettings(_settings);
            }

            MessageBox.Show(
                $"Edita el archivo de configuración:\n{_storage.Folder}\\settings.json\n\n" +
                "Pon tu Client ID y Client Secret, y vuelve a abrir la app.",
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

        var interval = TimeSpan.FromSeconds(Math.Max(15, _settings.IntervalSeconds));

        _monitor = new StreamMonitor(async () =>
        {
            var all = await _user.GetFollowedLiveStreamsAsync();
            lock (_mutedLock)
                return all.Where(s => !_muted.Contains(s.UserLogin.ToLower())).ToList();
        }, tracker, _notifier, interval, firstRun);

        // ---------- Menú ----------
        _statusItem = new ToolStripMenuItem("Iniciando...") { Enabled = false };

        var startupItem = new ToolStripMenuItem("Iniciar con Windows")
        {
            Checked = StartupService.IsEnabled(),
            CheckOnClick = true
        };
        startupItem.CheckedChanged += (s, e) => StartupService.SetEnabled(startupItem.Checked);

        // Submenú de sonido
        _soundOnItem = new ToolStripMenuItem("Sonido activado")
        {
            Checked = _settings.SoundEnabled,
            CheckOnClick = true
        };
        _soundOnItem.CheckedChanged += (s, e) =>
        {
            _settings.SoundEnabled = _soundOnItem.Checked;
            ApplySoundSettings();
        };

        var soundMenu = new ToolStripMenuItem("Sonido de notificación");
        soundMenu.DropDownItems.Add(_soundOnItem);
        soundMenu.DropDownItems.Add("Elegir sonido (.wav)...", null, (s, e) => ChooseSound());
        soundMenu.DropDownItems.Add("Volver al sonido de Windows", null, (s, e) => ResetSound());
        soundMenu.DropDownItems.Add("Probar sonido", null, (s, e) => _notifier.PreviewSound());

        _menu = new ContextMenuStrip();
        _menu.Items.Add(_statusItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("Canales y avisos...", null, async (s, e) => await OpenSettingsAsync());
        _menu.Items.Add(soundMenu);
        _menu.Items.Add("Iniciar sesión con Twitch", null, async (s, e) => await LoginAndStartAsync());
        _menu.Items.Add("Abrir carpeta de configuración", null, (s, e) =>
            Process.Start(new ProcessStartInfo(_storage.Folder) { UseShellExecute = true }));
        _menu.Items.Add(startupItem);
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

        // ---------- Eventos del monitor (llegan desde otro hilo) ----------
        _monitor.OnError += msg =>
            _menu.BeginInvoke(() => _statusItem.Text = $"Error: {Truncate(msg, 40)}");

        _monitor.OnRecovered += () =>
            _menu.BeginInvoke(() => _statusItem.Text = "Monitoreando...");

        _menu.BeginInvoke(async () => await LoginAndStartAsync());
    }

    // ---------- Sonido ----------
    private void ApplySoundSettings()
    {
        _notifier.ConfigureSound(_settings.SoundEnabled, _settings.CustomSoundPath);
        _storage.SaveSettings(_settings);
    }

    private void ChooseSound()
    {
        using var dlg = new OpenFileDialog
        {
            Title = "Elige un sonido de notificación",
            Filter = "Sonido WAV (*.wav)|*.wav"
        };
        if (dlg.ShowDialog() != DialogResult.OK) return;

        try
        {
            var dest = Path.Combine(_storage.Folder, "notification.wav");

            _notifier.ConfigureSound(false, null); // suelta el archivo anterior
            File.Copy(dlg.FileName, dest, overwrite: true);

            if (!_notifier.ConfigureSound(true, dest))
            {
                File.Delete(dest);
                _settings.CustomSoundPath = "";
                ApplySoundSettings();
                MessageBox.Show(
                    "No se pudo leer ese archivo. Debe ser un WAV sin comprimir (PCM).\n" +
                    "Se volvió al sonido de Windows.",
                    "Twitch Notifier");
                return;
            }

            _settings.CustomSoundPath = dest;
            _settings.SoundEnabled = true;
            _soundOnItem.Checked = true;   // dispara ApplySoundSettings
            ApplySoundSettings();          // por si ya estaba marcado
            _notifier.PreviewSound();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Twitch Notifier");
            ApplySoundSettings();
        }
    }

    private void ResetSound()
    {
        _notifier.ConfigureSound(false, null); // libera el archivo
        try
        {
            if (File.Exists(_settings.CustomSoundPath)) File.Delete(_settings.CustomSoundPath);
        }
        catch { /* no es crítico */ }

        _settings.CustomSoundPath = "";
        _settings.SoundEnabled = true;
        _soundOnItem.Checked = true;
        ApplySoundSettings();
    }

    // ---------- Sesión y monitor ----------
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
            }

            _statusItem.Text = "Monitoreando...";
            _monitor.Start();
        }
        catch (Exception ex)
        {
            _statusItem.Text = $"Sin sesión: {Truncate(ex.Message, 35)}";
            MessageBox.Show(ex.Message, "Twitch Notifier");
        }
    }

    // ---------- Ventana de canales ----------
    private async Task OpenSettingsAsync()
    {
        if (_settingsOpen) return;

        if (!_user.IsLoggedIn)
        {
            MessageBox.Show("Primero inicia sesión con Twitch desde el menú.", "Twitch Notifier");
            return;
        }

        try
        {
            _settingsOpen = true;
            var followed = await _user.GetFollowedChannelsAsync();

            List<string> muted;
            lock (_mutedLock) muted = _muted.ToList();

            using var form = new SettingsForm(followed, muted);
            if (form.ShowDialog() == DialogResult.OK)
            {
                lock (_mutedLock)
                {
                    _muted.Clear();
                    foreach (var m in form.MutedChannels) _muted.Add(m);
                    _settings.MutedChannels = form.MutedChannels;
                    _storage.SaveSettings(_settings);
                }
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Twitch Notifier");
        }
        finally
        {
            _settingsOpen = false;
        }
    }

    // ---------- Utilidades ----------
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
        _monitor.Stop();
        _tray.Visible = false;
        _tray.Dispose();
        Application.Exit();
    }
}