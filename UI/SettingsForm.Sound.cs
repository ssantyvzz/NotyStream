using System.Media;
using NotyStream.Services;

namespace NotyStream;

// EN: "Sound" tab: pick Windows' sound, a bundled one or your own .wav, with preview and a test notification.
// ES: Pestaña «Sonido»: elegir el sonido de Windows, uno incluido o un .wav propio, con vista previa y aviso de prueba.
public partial class SettingsForm
{
    private sealed class SoundItem
    {
        public string Id { get; init; } = "";
        public string Name { get; set; } = "";
        public override string ToString() => Name;
    }

    private readonly CheckBox _soundOn = new() { AutoSize = true };
    private readonly ListBox _soundList = new() { Width = 360, Height = 220, IntegralHeight = false };
    private readonly string _currentCustomPath;
    private string? _pendingSource;       // EN: file chosen in this session (copied on save) / ES: archivo elegido en esta sesión (se copia al guardar)
    private int _lastSoundIndex;
    private bool _loadingSound = true;    // EN: ignore changes made by code / ES: evita reaccionar a cambios hechos por código
    private SoundPlayer? _preview;
    private Stream? _previewStream;

    private bool HasCustomSound => _pendingSource != null || _currentCustomPath.Length > 0;

    private TabPage BuildSoundTab()
    {
        var tab = new TabPage(Loc.T("settings.tab.sound"));
        var panel = NewPanel();

        panel.Controls.Add(Lbl(Loc.T("sound.section"), bold: true));
        _soundOn.Text = Loc.T("sound.enabled");
        panel.Controls.Add(_soundOn);
        panel.Controls.Add(Lbl(Loc.T("sound.choose")));

        // EN: Windows' sound, the bundled ones and the user's own file.
        // ES: El de Windows, los que vienen con la app y el propio de cada persona.
        foreach (var option in SoundCatalog.All)
            _soundList.Items.Add(new SoundItem { Id = option.Id, Name = option.DisplayName });

        _soundList.SelectedIndex = Math.Max(0, FindSoundIndex(SoundCatalog.Resolve(_settings)));
        _lastSoundIndex = _soundList.SelectedIndex;
        UpdateCustomItemText();
        _soundList.SelectedIndexChanged += OnSoundSelectionChanged;
        _loadingSound = false;
        panel.Controls.Add(_soundList);

        var playButton = new Button { Text = Loc.T("sound.play"), AutoSize = true };
        var chooseButton = new Button { Text = Loc.T("sound.chooseFile"), AutoSize = true };
        playButton.Click += (_, _) => PreviewSelected();
        chooseButton.Click += (_, _) =>
        {
            if (!ChooseSound()) return;
            SelectSound(SoundCatalog.Custom);
            PreviewSelected();
        };
        panel.Controls.Add(HRow(playButton, chooseButton));

        var testButton = new Button { Text = Loc.T("sound.sendTest"), AutoSize = true };
        testButton.Click += async (_, _) => await SendTestAsync(testButton);
        panel.Controls.Add(HRow(testButton));

        panel.Controls.Add(Hint(Loc.T("sound.hint")));

        tab.Controls.Add(panel);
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
        int index = FindSoundIndex(id);
        if (index < 0) return;

        _loadingSound = true;
        _soundList.SelectedIndex = index;
        _loadingSound = false;
        _lastSoundIndex = index;
    }

    private void OnSoundSelectionChanged(object? sender, EventArgs e)
    {
        if (_loadingSound) return;
        if (_soundList.SelectedItem is not SoundItem item) return;

        // EN: "Custom" without a file yet: ask for one; if cancelled, go back to the previous option.
        // ES: «Personalizado» sin archivo todavía: se pide uno; si se cancela, se vuelve a la opción anterior.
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
        using var dialog = new OpenFileDialog
        {
            Title = Loc.T("sound.dialogTitle"),
            Filter = Loc.T("sound.dialogFilter")
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return false;

        try
        {
            using var test = new SoundPlayer(dialog.FileName);
            test.Load(); // EN: throws if it is not a valid WAV / ES: lanza excepción si no es un WAV válido
        }
        catch
        {
            MessageBox.Show(this, Loc.T("sound.invalidWav"), AppInfo.Name);
            return false;
        }

        _pendingSource = dialog.FileName;
        UpdateCustomItemText();
        return true;
    }

    private void UpdateCustomItemText()
    {
        int index = FindSoundIndex(SoundCatalog.Custom);
        if (index < 0) return;

        var item = (SoundItem)_soundList.Items[index];
        item.Name = _pendingSource != null
            ? Loc.T("sound.customPending", Path.GetFileName(_pendingSource))
            : _currentCustomPath.Length > 0
                ? Loc.T("sound.customFile")
                : Loc.T("sound.customEmpty");

        // EN: Re-assigning the item makes the list redraw it with the new text.
        // ES: Volver a asignar el elemento hace que la lista lo redibuje con el texto nuevo.
        _loadingSound = true;
        _soundList.Items[index] = item;
        _loadingSound = false;
    }

    private void PreviewSelected()
    {
        DisposePreview();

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
        catch
        {
            // EN: A failed preview is not critical. / ES: Si falla la vista previa, no es crítico.
        }
    }

    private void DisposePreview()
    {
        _preview?.Dispose();
        _preview = null;
        _previewStream?.Dispose();
        _previewStream = null;
    }

    private async Task SendTestAsync(Button button)
    {
        button.Enabled = false;
        try
        {
            await _actions.SendTestNotification();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, Loc.T("sound.testFailed", ex.Message), AppInfo.Name);
        }
        finally
        {
            if (!IsDisposed) button.Enabled = true;
        }
    }
}
