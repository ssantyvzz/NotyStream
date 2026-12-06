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
    Action OpenUpdatePage);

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

    public SettingsForm(AppSettings settings, bool startWithWindows, bool isLoggedIn, SettingsActions actions)
    {
        _settings = settings;
        _isLoggedIn = isLoggedIn;
        _actions = actions;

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

        DialogResult = DialogResult.OK;
    }
}
