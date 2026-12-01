using System.ComponentModel;
using System.Diagnostics;
using System.Media;
using System.Reflection;
using System.Runtime.InteropServices;
using NotyStream.Models;
using NotyStream.Services;

namespace NotyStream;

/// <summary>Acciones que la ventana le pide a la aplicación.</summary>
public record SettingsActions(
    Func<Task<List<FollowedChannel>>> LoadChannels,
    Func<Task<string>> GetAccountName,
    Func<Task> Logout,
    Action<int> SetPause,          // 0 = reanudar, -1 = hasta reanudar, >0 = minutos
    Func<string> GetPauseStatus,
    Func<Task> SendTestNotification,
    Func<Task<UpdateOutcome>> CheckUpdates,
    Action OpenUpdatePage);

public class SettingsForm : Form
{
    private class Row
    {
        public string Login { get; set; } = "";
        public string Canal { get; set; } = "";
        public bool Avisar { get; set; }
    }

    private readonly AppSettings _settings;
    private readonly string _dataFolder;
    private readonly string _logPath;
    private readonly bool _isLoggedIn;
    private readonly SettingsActions _actions;

    // ----- Canales -----
    private readonly List<Row> _all = new();
    private readonly HashSet<string> _mutedInitial;
    private HashSet<string> _unknownMuted;
    private bool _channelsLoaded;
    private readonly TextBox _search = new() { PlaceholderText = "Buscar canal...", Dock = DockStyle.Fill };
    private readonly DataGridView _grid = new();
    private readonly Label _channelsInfo = new() { AutoSize = true, Padding = new Padding(0, 0, 0, 6) };
    private readonly Label _count = new() { AutoSize = true, Padding = new Padding(8, 8, 0, 0) };

    // ----- General -----
    private readonly NumericUpDown _interval = new();
    private readonly CheckBox _startup = new() { Text = "Iniciar con Windows", AutoSize = true };
    private readonly Label _pauseStatus = new() { AutoSize = true };
    private readonly CheckBox _notifyAfterPause = new()
    {
        Text = "Al reanudar, avisar de los directos que empezaron durante la pausa",
        AutoSize = true,
        MaximumSize = new Size(440, 0)
    };

    // ----- Sonido -----
    private readonly CheckBox _soundOn = new() { Text = "Sonido activado", AutoSize = true };
    private readonly ListBox _soundList = new() { Width = 360, Height = 120, IntegralHeight = false };
    private readonly string _currentCustomPath;
    private string? _pendingSource;       // archivo elegido en esta sesión (se copia al guardar)
    private int _lastSoundIndex;
    private bool _loadingSound = true;    // evita reaccionar a cambios hechos por código
    private SoundPlayer? _preview;
    private Stream? _previewStream;

    // ----- Cuenta -----
    private readonly Label _account = new() { AutoSize = true, MaximumSize = new Size(440, 0) };
    private readonly Button _logoutBtn = new() { Text = "Cerrar sesión", AutoSize = true, Enabled = false };

    // ----- Acerca de / actualizaciones -----
    private readonly CheckBox _checkUpdates = new() { Text = "Buscar actualizaciones automáticamente", AutoSize = true };
    private readonly Button _checkNowBtn = new() { Text = "Buscar ahora", AutoSize = true };
    private readonly Button _openUpdateBtn = new() { Text = "Abrir página de descarga", AutoSize = true, Visible = false };
    private readonly Label _updateStatus = new() { AutoSize = true, MaximumSize = new Size(440, 0) };

    // ----- Resultados (se leen si el diálogo devuelve OK) -----
    public int IntervalSeconds { get; private set; }
    public bool StartWithWindows { get; private set; }
    public bool SoundEnabled { get; private set; }
    public string? NewSoundSource { get; private set; }
    public string SoundChoice { get; private set; } = SoundCatalog.Windows;
    public List<string> MutedChannels { get; private set; }
    public bool NotifyAfterPause { get; private set; }
    public bool CheckUpdates { get; private set; }

    public SettingsForm(AppSettings settings, bool startWithWindows, string dataFolder,
        string logPath, bool isLoggedIn, SettingsActions actions)
    {
        _settings = settings;
        _dataFolder = dataFolder;
        _logPath = logPath;
        _isLoggedIn = isLoggedIn;
        _actions = actions;

        _mutedInitial = new HashSet<string>(settings.MutedChannels.Select(m => m.Trim().ToLower()));
        _unknownMuted = new HashSet<string>(_mutedInitial); // hasta cargar la lista, se conservan todos

        _currentCustomPath =
            !string.IsNullOrWhiteSpace(settings.CustomSoundPath) && File.Exists(settings.CustomSoundPath)
                ? settings.CustomSoundPath
                : "";

        IntervalSeconds = settings.IntervalSeconds;
        StartWithWindows = startWithWindows;
        SoundEnabled = settings.SoundEnabled;
        SoundChoice = SoundCatalog.Resolve(settings);
        MutedChannels = _mutedInitial.OrderBy(x => x).ToList();

        _startup.Checked = startWithWindows;
        _soundOn.Checked = settings.SoundEnabled;
        _notifyAfterPause.Checked = settings.NotifyAfterPause;
        _checkUpdates.Checked = settings.CheckUpdates;
        NotifyAfterPause = settings.NotifyAfterPause;
        CheckUpdates = settings.CheckUpdates;

        BuildUi();
        RefreshPauseStatus();
        UpdateCount();
    }

    // =====================================================================
    //  Construcción de la interfaz
    // =====================================================================
    private void BuildUi()
    {
        Text = "NotyStream · Configuración";
        AutoScaleMode = AutoScaleMode.Dpi;
        Width = 540;
        Height = 620;
        MinimumSize = new Size(480, 520);
        StartPosition = FormStartPosition.CenterScreen;

        try
        {
            var ico = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
            if (ico != null) Icon = ico;
        }
        catch { /* se queda con el ícono por defecto */ }

        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(BuildGeneralTab());
        tabs.TabPages.Add(BuildChannelsTab());
        tabs.TabPages.Add(BuildSoundTab());
        tabs.TabPages.Add(BuildAccountTab());
        tabs.TabPages.Add(BuildAboutTab());

        var bottom = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true
        };
        var btnSave = new Button { Text = "Guardar", AutoSize = true };
        var btnCancel = new Button { Text = "Cancelar", AutoSize = true, DialogResult = DialogResult.Cancel };
        btnSave.Click += (s, e) => SaveAndClose();
        bottom.Controls.AddRange(new Control[] { btnSave, btnCancel });

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(8)
        };
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(tabs, 0, 0);
        root.Controls.Add(bottom, 0, 1);
        Controls.Add(root);

        CancelButton = btnCancel;

        Shown += async (s, e) =>
        {
            Activate();
            if (!_isLoggedIn) return;
            await LoadChannelsAsync();
            await LoadAccountAsync(); // en serie para no pedir dos veces un token a punto de expirar
        };

        FormClosed += (s, e) =>
        {
            _preview?.Dispose();
            _preview = null;
            _previewStream?.Dispose();
            _previewStream = null;
        };
    }

    private static FlowLayoutPanel NewPanel() => new()
    {
        Dock = DockStyle.Fill,
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        AutoScroll = true,
        Padding = new Padding(12)
    };

    private static Label Lbl(string text, bool bold = false)
    {
        var l = new Label { Text = text, AutoSize = true, Margin = new Padding(0, 8, 6, 4) };
        if (bold) l.Font = new Font(l.Font, FontStyle.Bold);
        return l;
    }

    private static Label Hint(string text) => new()
    {
        Text = text,
        AutoSize = true,
        MaximumSize = new Size(440, 0),
        ForeColor = SystemColors.GrayText,
        Margin = new Padding(0, 2, 0, 6)
    };

    private static FlowLayoutPanel HRow(params Control[] controls)
    {
        var p = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0)
        };
        p.Controls.AddRange(controls);
        return p;
    }

    // ----- General -----
    private TabPage BuildGeneralTab()
    {
        var tab = new TabPage("General");
        var p = NewPanel();

        p.Controls.Add(Lbl("Consulta a Twitch", bold: true));
        _interval.Minimum = 15;
        _interval.Maximum = 600;
        _interval.Increment = 5;
        _interval.Width = 70;
        _interval.Value = Math.Clamp(_settings.IntervalSeconds, 15, 600);
        p.Controls.Add(HRow(Lbl("Consultar cada"), _interval, Lbl("segundos")));
        p.Controls.Add(Hint("Un intervalo menor avisa antes, pero hace más consultas. Mínimo 15 segundos."));

        p.Controls.Add(Lbl("Windows", bold: true));
        p.Controls.Add(_startup);

        p.Controls.Add(Lbl("Pausar avisos", bold: true));
        p.Controls.Add(_pauseStatus);
        p.Controls.Add(HRow(PauseButton("30 min", 30), PauseButton("1 hora", 60), PauseButton("2 horas", 120)));
        p.Controls.Add(HRow(PauseButton("Hasta reanudar", -1), PauseButton("Reanudar ahora", 0)));
        p.Controls.Add(_notifyAfterPause);
        p.Controls.Add(Hint(
            "La pausa se aplica al instante. Durante la pausa la app sigue vigilando pero no avisa. " +
            "Con la casilla marcada, al reanudar recibirás los avisos de los directos que empezaron " +
            "mientras tanto (hasta 5, más un resumen del resto). La casilla se aplica al guardar."));

        tab.Controls.Add(p);
        return tab;
    }

    private Button PauseButton(string text, int minutes)
    {
        var b = new Button { Text = text, AutoSize = true };
        b.Click += (s, e) =>
        {
            _actions.SetPause(minutes);
            RefreshPauseStatus();
        };
        return b;
    }

    private void RefreshPauseStatus() => _pauseStatus.Text = _actions.GetPauseStatus();

    // ----- Canales -----
    private TabPage BuildChannelsTab()
    {
        var tab = new TabPage("Canales");

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(10)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _channelsInfo.Text = _isLoggedIn
            ? "Cargando canales..."
            : "Inicia sesión con Twitch para ver tus canales.";

        _grid.Dock = DockStyle.Fill;
        _grid.AutoGenerateColumns = false;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.RowHeadersVisible = false;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.BackgroundColor = SystemColors.Window;
        _grid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            DataPropertyName = nameof(Row.Avisar),
            HeaderText = "Avisar",
            Width = 60
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            DataPropertyName = nameof(Row.Canal),
            HeaderText = "Canal",
            ReadOnly = true,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill
        });
        _grid.CurrentCellDirtyStateChanged += (s, e) =>
        {
            if (_grid.IsCurrentCellDirty)
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _grid.CellValueChanged += (s, e) => UpdateCount();

        _search.TextChanged += (s, e) => ApplyFilter();

        var bulk = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        var btnOn = new Button { Text = "Avisar a los visibles", AutoSize = true };
        var btnOff = new Button { Text = "Silenciar los visibles", AutoSize = true };
        btnOn.Click += (s, e) => SetVisible(true);
        btnOff.Click += (s, e) => SetVisible(false);
        bulk.Controls.AddRange(new Control[] { btnOn, btnOff, _count });

        layout.Controls.Add(_channelsInfo, 0, 0);
        layout.Controls.Add(_search, 0, 1);
        layout.Controls.Add(_grid, 0, 2);
        layout.Controls.Add(bulk, 0, 3);
        tab.Controls.Add(layout);
        return tab;
    }

    private async Task LoadChannelsAsync()
    {
        try
        {
            var followed = await _actions.LoadChannels();
            if (IsDisposed) return;

            _all.Clear();
            foreach (var f in followed)
            {
                var login = f.Login.ToLower();
                _all.Add(new Row
                {
                    Login = login,
                    Canal = f.Name,
                    Avisar = !_mutedInitial.Contains(login)
                });
            }

            var known = _all.Select(r => r.Login).ToHashSet();
            _unknownMuted = _mutedInitial.Where(m => !known.Contains(m)).ToHashSet();
            _channelsLoaded = true;

            _channelsInfo.Text = $"Sigues {_all.Count} canales. Desmarca los que no quieras que te avisen.";
            ApplyFilter();
        }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            _channelsInfo.Text = "No se pudo cargar la lista: " + ex.Message;
        }
    }

    private void ApplyFilter()
    {
        var q = _search.Text.Trim();
        var view = _all.Where(r =>
            q.Length == 0 ||
            r.Canal.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            r.Login.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        _grid.DataSource = new BindingList<Row>(view);
        UpdateCount();
    }

    private void SetVisible(bool notify)
    {
        if (_grid.DataSource is BindingList<Row> view)
        {
            foreach (var r in view) r.Avisar = notify;
            view.ResetBindings();
        }
        UpdateCount();
    }

    private void UpdateCount()
    {
        if (!_channelsLoaded)
        {
            _count.Text = "";
            return;
        }
        var on = _all.Count(r => r.Avisar);
        _count.Text = $"Avisando: {on} · Silenciados: {_all.Count - on}";
    }

    // ----- Sonido -----
    private class SoundItem
    {
        public string Id { get; init; } = "";
        public string Name { get; set; } = "";
        public override string ToString() => Name;
    }

    private bool HasCustomSound => _pendingSource != null || _currentCustomPath.Length > 0;

    private TabPage BuildSoundTab()
    {
        var tab = new TabPage("Sonido");
        var p = NewPanel();

        p.Controls.Add(Lbl("Sonido de notificación", bold: true));
        p.Controls.Add(_soundOn);
        p.Controls.Add(Lbl("Elige el sonido (al seleccionarlo se reproduce):"));

        // El de Windows, los que vienen con la app y el propio de cada persona
        foreach (var option in SoundCatalog.All)
            _soundList.Items.Add(new SoundItem { Id = option.Id, Name = option.Name });

        _soundList.SelectedIndex = Math.Max(0, FindSoundIndex(SoundCatalog.Resolve(_settings)));
        _lastSoundIndex = _soundList.SelectedIndex;
        UpdateCustomItemText();
        _soundList.SelectedIndexChanged += OnSoundSelectionChanged;
        _loadingSound = false;
        p.Controls.Add(_soundList);

        var btnPlay = new Button { Text = "Probar", AutoSize = true };
        var btnChoose = new Button { Text = "Elegir archivo .wav...", AutoSize = true };
        btnPlay.Click += (s, e) => PreviewSelected();
        btnChoose.Click += (s, e) =>
        {
            if (!ChooseSound()) return;
            SelectSound(SoundCatalog.Custom);
            PreviewSelected();
        };
        p.Controls.Add(HRow(btnPlay, btnChoose));

        var btnTest = new Button { Text = "Enviar aviso de prueba", AutoSize = true };
        btnTest.Click += async (s, e) => await SendTestAsync(btnTest);
        p.Controls.Add(HRow(btnTest));

        p.Controls.Add(Hint(
            "Tu archivo propio debe ser un .wav sin comprimir (PCM); se copia a la carpeta de datos de la app " +
            "y se conserva aunque cambies a otro sonido. Suena una sola vez por tanda de avisos. " +
            "Los cambios se aplican al guardar; el aviso de prueba usa la configuración que ya tienes guardada."));

        tab.Controls.Add(p);
        return tab;
    }

    private int FindSoundIndex(string id)
    {
        for (int i = 0; i < _soundList.Items.Count; i++)
            if (_soundList.Items[i] is SoundItem item && item.Id == id) return i;
        return -1;
    }

    private void SelectSound(string id)
    {
        int i = FindSoundIndex(id);
        if (i < 0) return;

        _loadingSound = true;
        _soundList.SelectedIndex = i;
        _loadingSound = false;
        _lastSoundIndex = i;
    }

    private void OnSoundSelectionChanged(object? sender, EventArgs e)
    {
        if (_loadingSound) return;
        if (_soundList.SelectedItem is not SoundItem item) return;

        // "Personalizado" sin archivo todavía: se pide uno; si se cancela, se vuelve a la opción anterior
        if (item.Id == SoundCatalog.Custom && !HasCustomSound && !ChooseSound())
        {
            _loadingSound = true;
            _soundList.SelectedIndex = _lastSoundIndex;
            _loadingSound = false;
            return;
        }

        _lastSoundIndex = _soundList.SelectedIndex;
        PreviewSelected();
    }

    private bool ChooseSound()
    {
        using var dlg = new OpenFileDialog
        {
            Title = "Elige un sonido de notificación",
            Filter = "Sonido WAV (*.wav)|*.wav"
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return false;

        try
        {
            using var test = new SoundPlayer(dlg.FileName);
            test.Load(); // lanza excepción si no es un WAV válido
        }
        catch
        {
            MessageBox.Show(this,
                "No se pudo leer ese archivo. Debe ser un WAV sin comprimir (PCM).",
                "NotyStream");
            return false;
        }

        _pendingSource = dlg.FileName;
        UpdateCustomItemText();
        return true;
    }

    private void UpdateCustomItemText()
    {
        int i = FindSoundIndex(SoundCatalog.Custom);
        if (i < 0) return;

        var item = (SoundItem)_soundList.Items[i];
        item.Name = _pendingSource != null
            ? $"Personalizado: {Path.GetFileName(_pendingSource)} (al guardar)"
            : _currentCustomPath.Length > 0
                ? "Personalizado (tu archivo)"
                : "Personalizado... (elige un archivo)";

        // Volver a asignar el elemento hace que la lista lo redibuje con el texto nuevo
        _loadingSound = true;
        _soundList.Items[i] = item;
        _loadingSound = false;
    }

    private void PreviewSelected()
    {
        _preview?.Dispose();
        _preview = null;
        _previewStream?.Dispose();
        _previewStream = null;

        if (_soundList.SelectedItem is not SoundItem item) return;

        try
        {
            if (item.Id == SoundCatalog.Windows)
            {
                SystemSounds.Asterisk.Play();
            }
            else if (item.Id == SoundCatalog.Custom)
            {
                var path = _pendingSource ?? _currentCustomPath;
                if (path.Length == 0) return;

                _preview = new SoundPlayer(path);
                _preview.Play();
            }
            else
            {
                _previewStream = SoundCatalog.OpenBundled(item.Id);
                if (_previewStream == null) return;

                _preview = new SoundPlayer(_previewStream);
                _preview.Play();
            }
        }
        catch { /* si falla la vista previa, no es crítico */ }
    }

    private async Task SendTestAsync(Button btn)
    {
        btn.Enabled = false;
        try
        {
            await _actions.SendTestNotification();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "No se pudo enviar el aviso de prueba: " + ex.Message, "NotyStream");
        }
        finally
        {
            if (!IsDisposed) btn.Enabled = true;
        }
    }

    // ----- Cuenta -----
    private TabPage BuildAccountTab()
    {
        var tab = new TabPage("Cuenta");
        var p = NewPanel();

        p.Controls.Add(Lbl("Sesión de Twitch", bold: true));
        _account.Text = _isLoggedIn
            ? "Cargando cuenta..."
            : "Sin sesión iniciada. Usa «Iniciar sesión con Twitch» en el menú de la bandeja.";
        p.Controls.Add(_account);

        _logoutBtn.Click += async (s, e) => await LogoutAsync();
        p.Controls.Add(_logoutBtn);

        p.Controls.Add(Hint(
            "Al cerrar sesión se borra el permiso guardado y dejas de recibir avisos hasta que vuelvas a " +
            "iniciar sesión. La app solo tiene permiso de lectura de los canales que sigues."));

        tab.Controls.Add(p);
        return tab;
    }

    private async Task LoadAccountAsync()
    {
        try
        {
            var name = await _actions.GetAccountName();
            if (IsDisposed) return;
            _account.Text = $"Conectado como: {name}";
            _logoutBtn.Enabled = true;
        }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            _account.Text = "No se pudo obtener la cuenta: " + ex.Message;
            _logoutBtn.Enabled = true; // permite cerrar sesión aunque falle la consulta
        }
    }

    private async Task LogoutAsync()
    {
        var answer = MessageBox.Show(this,
            "¿Cerrar sesión?\nDejarás de recibir avisos hasta que vuelvas a iniciar sesión.",
            "NotyStream", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return;

        _logoutBtn.Enabled = false;
        try
        {
            await _actions.Logout();
            if (IsDisposed) return;
            _account.Text =
                "Sesión cerrada. Para volver a conectar usa «Iniciar sesión con Twitch» en el menú de la bandeja.";
        }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            _account.Text = "No se pudo cerrar la sesión: " + ex.Message;
            _logoutBtn.Enabled = true;
        }
    }

    // ----- Acerca de -----
    private TabPage BuildAboutTab()
    {
        var tab = new TabPage("Acerca de");
        var p = NewPanel();

        p.Controls.Add(Lbl("NotyStream", bold: true));
        p.Controls.Add(Lbl($"Versión: {AppInfo.VersionText}"));
        p.Controls.Add(Lbl($"Runtime: {RuntimeInformation.FrameworkDescription}"));
        p.Controls.Add(Hint("Proyecto personal, no afiliado a Twitch."));

        p.Controls.Add(Lbl("Actualizaciones", bold: true));
        p.Controls.Add(_checkUpdates);
        _checkNowBtn.Click += async (s, e) => await CheckUpdatesNowAsync();
        _openUpdateBtn.Click += (s, e) => _actions.OpenUpdatePage();
        p.Controls.Add(HRow(_checkNowBtn, _openUpdateBtn));
        p.Controls.Add(_updateStatus);
        p.Controls.Add(Hint(
            "La búsqueda consulta api.github.com una vez al día. La app nunca se actualiza sola: " +
            "solo te avisa y te lleva a la página de descarga."));

        var btnFolder = new Button { Text = "Abrir carpeta de datos", AutoSize = true };
        var btnLog = new Button { Text = "Abrir registro (log)", AutoSize = true };
        btnFolder.Click += (s, e) => OpenPath(_dataFolder);
        btnLog.Click += (s, e) =>
        {
            if (File.Exists(_logPath)) OpenPath(_logPath);
            else MessageBox.Show(this, "Todavía no hay registro.", "NotyStream");
        };
        p.Controls.Add(HRow(btnFolder, btnLog));

        tab.Controls.Add(p);
        return tab;
    }

    private async Task CheckUpdatesNowAsync()
    {
        _checkNowBtn.Enabled = false;
        _updateStatus.Text = "Buscando...";
        try
        {
            var outcome = await _actions.CheckUpdates();
            if (IsDisposed) return;
            _updateStatus.Text = outcome.Message;
            _openUpdateBtn.Visible = outcome.UpdateAvailable;
        }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            _updateStatus.Text = "No se pudo comprobar: " + ex.Message;
        }
        finally
        {
            if (!IsDisposed) _checkNowBtn.Enabled = true;
        }
    }

    private void OpenPath(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "NotyStream");
        }
    }

    // =====================================================================
    //  Guardar
    // =====================================================================
    private void SaveAndClose()
    {
        IntervalSeconds = (int)_interval.Value;
        StartWithWindows = _startup.Checked;
        NotifyAfterPause = _notifyAfterPause.Checked;
        CheckUpdates = _checkUpdates.Checked;
        SoundEnabled = _soundOn.Checked;
        SoundChoice = (_soundList.SelectedItem as SoundItem)?.Id ?? SoundCatalog.Windows;
        NewSoundSource = _pendingSource;

        MutedChannels = _channelsLoaded
            ? _all.Where(r => !r.Avisar).Select(r => r.Login)
                .Concat(_unknownMuted).Distinct().OrderBy(x => x).ToList()
            : _mutedInitial.OrderBy(x => x).ToList();

        DialogResult = DialogResult.OK;
    }
}