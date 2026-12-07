using NotyStream.Models;
using NotyStream.Services;

namespace NotyStream;

/// <summary>
/// EN: Actions the settings window asks the application to perform.
/// ES: Acciones que la ventana de configuración le pide a la aplicación.
/// </summary>
public record SettingsActions(
    Func<Task<List<FollowedChannel>>> LoadChannels,
    Func<Task<string>> GetAccountName,
    Func<Task> Logout,
    Action<int> SetPause,          // EN: 0 = resume, -1 = until resumed, >0 = minutes / ES: 0 = reanudar, -1 = hasta reanudar, >0 = minutos
    Func<string> GetPauseStatus,
    Func<Task> SendTestNotification,
    Func<Task<UpdateOutcome>> CheckUpdates,
    Action OpenUpdatePage,
    Action<string> SetLanguage);   // EN: applies and saves the language right away / ES: aplica y guarda el idioma al instante

/// <summary>
/// EN: Window position, size and active tab, kept so the form can be reopened in the same place.
/// ES: Posición, tamaño y pestaña activa de la ventana, para reabrirla en el mismo sitio.
/// </summary>
public record SettingsViewState(Rectangle Bounds, int TabIndex);

/// <summary>
/// EN: Settings window. It works on a copy of the settings: nothing changes unless the user saves.
///     Each tab lives in its own partial file (SettingsForm.General.cs, .Channels.cs, ...).
/// ES: Ventana de configuración. Trabaja con una copia de los ajustes: nada cambia si no se guarda.
///     Cada pestaña vive en su propio archivo parcial (SettingsForm.General.cs, .Channels.cs, ...).
/// </summary>
public partial class SettingsForm : Form
{
    private readonly AppSettings _settings;
    private readonly bool _isLoggedIn;
    private readonly SettingsActions _actions;
    private TabControl? _tabs;
    private readonly SettingsViewState? _restoreView;

    // ===== Results, read when the dialog returns OK / Resultados, se leen si el diálogo devuelve OK =====
    public int IntervalSeconds { get; private set; }
    public bool StartWithWindows { get; private set; }
    public bool SoundEnabled { get; private set; }
    public string SoundChoice { get; private set; }
    public string? NewSoundSource { get; private set; }
    public List<string> MutedChannels { get; private set; }
    public bool NotifyAfterPause { get; private set; }
    public bool CheckUpdates { get; private set; }
    public string Language { get; private set; }

    // EN: True when the dialog closed only because the language changed (the caller reopens it).
    // ES: True si el diálogo se cerró solo porque cambió el idioma (quien lo abre lo vuelve a abrir).
    public bool LanguageChanged { get; private set; }
    public SettingsViewState? ViewState { get; private set; }

    public SettingsForm(AppSettings settings, bool startWithWindows, bool isLoggedIn, SettingsActions actions, 
        string? pendingSoundSource = null, SettingsViewState? restoreView = null)
    {
        _settings = settings;
        _isLoggedIn = isLoggedIn;
        _actions = actions;
        _restoreView = restoreView;

        // EN: A .wav chosen before the language change and not saved yet.
        // ES: Un .wav elegido antes de cambiar el idioma y aún sin guardar.
        _pendingSource = string.IsNullOrWhiteSpace(pendingSoundSource) ? null : pendingSoundSource;

        _mutedInitial = new HashSet<string>(settings.MutedChannels.Select(m => m.Trim().ToLower()));
        _unknownMuted = new HashSet<string>(_mutedInitial); // EN: until the list loads, all are kept / ES: hasta cargar la lista, se conservan todos

        _currentCustomPath =
            !string.IsNullOrWhiteSpace(settings.CustomSoundPath) && File.Exists(settings.CustomSoundPath)
                ? settings.CustomSoundPath
                : "";

        IntervalSeconds = settings.IntervalSeconds;
        StartWithWindows = startWithWindows;
        SoundEnabled = settings.SoundEnabled;
        SoundChoice = SoundCatalog.Resolve(settings);
        MutedChannels = _mutedInitial.OrderBy(x => x).ToList();
        NotifyAfterPause = settings.NotifyAfterPause;
        CheckUpdates = settings.CheckUpdates;
        Language = settings.Language;

        _startup.Checked = startWithWindows;
        _soundOn.Checked = settings.SoundEnabled;
        _notifyAfterPause.Checked = settings.NotifyAfterPause;
        _checkUpdates.Checked = settings.CheckUpdates;

        BuildUi();
        RefreshPauseStatus();
        UpdateCount();
    }

    // ===== Layout / Construcción de la interfaz =====
    private void BuildUi()
    {
        Text = Loc.T("settings.title", AppInfo.Name);
        AutoScaleMode = AutoScaleMode.Dpi;
        Width = 540;
        Height = 620;
        MinimumSize = new Size(480, 520);
        StartPosition = FormStartPosition.CenterScreen;

        // EN: Reopened after a language change: restore the previous position and size.
        // ES: Reabierta tras cambiar el idioma: se restauran la posición y el tamaño anteriores.
        if (_restoreView != null)
        {
            StartPosition = FormStartPosition.Manual;
            Bounds = _restoreView.Bounds;
        }

        try
        {
            var icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
            if (icon != null) Icon = icon;
        }
        catch
        {
            // EN: Keep the default icon. / ES: Se queda con el ícono por defecto.
        }

        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(BuildGeneralTab());
        tabs.TabPages.Add(BuildChannelsTab());
        tabs.TabPages.Add(BuildSoundTab());
        tabs.TabPages.Add(BuildAccountTab());
        tabs.TabPages.Add(BuildAboutTab());
        _tabs = tabs;

        // EN: Go back to the tab the user was on.
        // ES: Se vuelve a la pestaña en la que estaba el usuario.
        if (_restoreView != null && _restoreView.TabIndex >= 0 && _restoreView.TabIndex < tabs.TabPages.Count)
            tabs.SelectedIndex = _restoreView.TabIndex;

        var bottom = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true
        };
        var saveButton = new Button { Text = Loc.T("common.save"), AutoSize = true };
        var cancelButton = new Button
        {
            Text = Loc.T("common.cancel"),
            AutoSize = true,
            DialogResult = DialogResult.Cancel
        };
        saveButton.Click += (_, _) => SaveAndClose();
        bottom.Controls.AddRange(new Control[] { saveButton, cancelButton });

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

        CancelButton = cancelButton;

        Shown += async (_, _) =>
        {
            Activate();
            if (!_isLoggedIn) return;

            // EN: Sequentially, to avoid requesting a token twice when it is about to expire.
            // ES: En serie, para no pedir dos veces un token a punto de expirar.
            await LoadChannelsAsync();
            await LoadAccountAsync();
        };

        FormClosed += (_, _) => DisposePreview();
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
        var label = new Label { Text = text, AutoSize = true, Margin = new Padding(0, 8, 6, 4) };
        if (bold) label.Font = new Font(label.Font, FontStyle.Bold);
        return label;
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
        var panel = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0)
        };
        panel.Controls.AddRange(controls);
        return panel;
    }

    // ===== Save / Guardar =====
    private void SaveAndClose()
    {
        CaptureResults();
        DialogResult = DialogResult.OK;
    }

    // EN: Copies the state of the controls into the result properties (used by Save and by the language reopen).
    // ES: Copia el estado de los controles a las propiedades de resultado (lo usan Guardar y la reapertura por idioma).
    private void CaptureResults()
    {
        IntervalSeconds = (int)_interval.Value;
        StartWithWindows = _startup.Checked;
        NotifyAfterPause = _notifyAfterPause.Checked;
        CheckUpdates = _checkUpdates.Checked;
        Language = (_language.SelectedItem as LanguageItem)?.Code ?? Loc.Auto;
        SoundEnabled = _soundOn.Checked;
        SoundChoice = (_soundList.SelectedItem as SoundItem)?.Id ?? SoundCatalog.Windows;
        NewSoundSource = _pendingSource;

        MutedChannels = _channelsLoaded
            ? _all.Where(r => !r.Notify).Select(r => r.Login)
                .Concat(_unknownMuted).Distinct().OrderBy(x => x).ToList()
            : _mutedInitial.OrderBy(x => x).ToList();
            
    }
}
