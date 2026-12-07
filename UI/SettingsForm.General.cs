using NotyStream.Services;

namespace NotyStream;

// EN: "General" tab: check interval, Windows startup, language and pause.
// ES: Pestaña «General»: intervalo de consulta, inicio con Windows, idioma y pausa.
public partial class SettingsForm
{
    private sealed class LanguageItem
    {
        public string Code { get; init; } = "";
        public string Text { get; init; } = "";
        public override string ToString() => Text;
    }

    private readonly NumericUpDown _interval = new();
    private readonly CheckBox _startup = new() { AutoSize = true };
    private readonly ComboBox _language = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 240 };
    private readonly Label _pauseStatus = new() { AutoSize = true };
    private readonly CheckBox _notifyAfterPause = new() { AutoSize = true, MaximumSize = new Size(440, 0) };

    private TabPage BuildGeneralTab()
    {
        var tab = new TabPage(Loc.T("settings.tab.general"));
        var panel = NewPanel();

        panel.Controls.Add(Lbl(Loc.T("general.twitchSection"), bold: true));
        _interval.Minimum = 15;
        _interval.Maximum = 600;
        _interval.Increment = 5;
        _interval.Width = 70;
        _interval.Value = Math.Clamp(_settings.IntervalSeconds, 15, 600);
        panel.Controls.Add(HRow(Lbl(Loc.T("general.checkEvery")), _interval, Lbl(Loc.T("general.seconds"))));
        panel.Controls.Add(Hint(Loc.T("general.intervalHint")));

        panel.Controls.Add(Lbl(Loc.T("general.windowsSection"), bold: true));
        _startup.Text = Loc.T("general.startup");
        panel.Controls.Add(_startup);

        panel.Controls.Add(Lbl(Loc.T("general.languageSection"), bold: true));
        BuildLanguageList();
        _language.SelectedIndexChanged += (_, _) => OnLanguageChosen();
        panel.Controls.Add(_language);
        panel.Controls.Add(Hint(Loc.T("general.languageHint")));

        panel.Controls.Add(Lbl(Loc.T("general.pauseSection"), bold: true));
        panel.Controls.Add(_pauseStatus);
        panel.Controls.Add(HRow(
            PauseButton(Loc.T("general.pause30"), 30),
            PauseButton(Loc.T("general.pause60"), 60),
            PauseButton(Loc.T("general.pause120"), 120)));
        panel.Controls.Add(HRow(
            PauseButton(Loc.T("general.pauseUntil"), -1),
            PauseButton(Loc.T("general.resumeNow"), 0)));
        _notifyAfterPause.Text = Loc.T("general.notifyAfterPause");
        panel.Controls.Add(_notifyAfterPause);
        panel.Controls.Add(Hint(Loc.T("general.pauseHint")));

        tab.Controls.Add(panel);
        return tab;
    }

    // EN: Applies and saves the language at once, then closes with Retry so the caller reopens the
    //     window in the new language with the unsaved changes of the other tabs.
    // ES: Aplica y guarda el idioma al instante y cierra con Retry para que quien lo abrió reabra la
    //     ventana en el idioma nuevo con los cambios sin guardar de las otras pestañas.
    private void OnLanguageChosen()
    {
        var code = (_language.SelectedItem as LanguageItem)?.Code ?? Loc.Auto;

        BeginInvoke(() =>
        {
            try
            {
                CaptureResults();
                ViewState = new SettingsViewState(
                    WindowState == FormWindowState.Normal ? Bounds : RestoreBounds,
                    _tabs?.SelectedIndex ?? 0);

                _actions.SetLanguage(code);

                LanguageChanged = true;
                DialogResult = DialogResult.Retry;
            }
            catch (Exception ex)
            {
                LogService.Error("Could not apply the language", ex);
                MessageBox.Show(this, ex.Message, AppInfo.Name);
            }
        });
    }

    private void BuildLanguageList()
    {
        _language.Items.Add(new LanguageItem { Code = Loc.Auto, Text = Loc.T("general.language.auto") });
        foreach (var option in Loc.Languages)
            _language.Items.Add(new LanguageItem { Code = option.Code, Text = option.NativeName });

        var current = string.IsNullOrWhiteSpace(_settings.Language) ? Loc.Auto : _settings.Language;
        var index = _language.Items.Cast<LanguageItem>().ToList().FindIndex(i => i.Code == current);
        _language.SelectedIndex = Math.Max(0, index);
    }

    private Button PauseButton(string text, int minutes)
    {
        var button = new Button { Text = text, AutoSize = true };
        button.Click += (_, _) =>
        {
            _actions.SetPause(minutes);
            RefreshPauseStatus();
        };
        return button;
    }

    private void RefreshPauseStatus() => _pauseStatus.Text = _actions.GetPauseStatus();
}
