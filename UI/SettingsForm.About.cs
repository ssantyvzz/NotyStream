using System.Diagnostics;
using System.Runtime.InteropServices;
using NotyStream.Services;

namespace NotyStream;

// EN: "About" tab: version, update checks and shortcuts to the data folder and the log.
// ES: Pestaña «Acerca de»: versión, búsqueda de actualizaciones y accesos a la carpeta de datos y al registro.
public partial class SettingsForm
{
    private readonly CheckBox _checkUpdates = new() { AutoSize = true };
    private readonly Button _checkNowButton = new() { AutoSize = true };
    private readonly Button _openUpdateButton = new() { AutoSize = true, Visible = false };
    private readonly Label _updateStatus = new() { AutoSize = true, MaximumSize = new Size(440, 0) };

    private TabPage BuildAboutTab()
    {
        var tab = new TabPage(Loc.T("settings.tab.about"));
        var panel = NewPanel();

        panel.Controls.Add(Lbl(AppInfo.Name, bold: true));
        panel.Controls.Add(Lbl(Loc.T("about.version", AppInfo.VersionText)));
        panel.Controls.Add(Lbl(Loc.T("about.runtime", RuntimeInformation.FrameworkDescription)));
        panel.Controls.Add(Hint(Loc.T("about.disclaimer")));

        panel.Controls.Add(Lbl(Loc.T("about.updatesSection"), bold: true));
        _checkUpdates.Text = Loc.T("about.autoCheck");
        panel.Controls.Add(_checkUpdates);

        _checkNowButton.Text = Loc.T("about.checkNow");
        _openUpdateButton.Text = Loc.T("about.openDownload");
        _checkNowButton.Click += async (_, _) => await CheckUpdatesNowAsync();
        _openUpdateButton.Click += (_, _) => _actions.OpenUpdatePage();
        panel.Controls.Add(HRow(_checkNowButton, _openUpdateButton));
        panel.Controls.Add(_updateStatus);
        panel.Controls.Add(Hint(Loc.T("about.updatesHint")));

        var folderButton = new Button { Text = Loc.T("about.openFolder"), AutoSize = true };
        var logButton = new Button { Text = Loc.T("about.openLog"), AutoSize = true };
        folderButton.Click += (_, _) => OpenPath(AppPaths.DataFolder);
        logButton.Click += (_, _) =>
        {
            if (File.Exists(AppPaths.Log)) OpenPath(AppPaths.Log);
            else MessageBox.Show(this, Loc.T("about.noLog"), AppInfo.Name);
        };
        panel.Controls.Add(HRow(folderButton, logButton));

        tab.Controls.Add(panel);
        return tab;
    }

    private async Task CheckUpdatesNowAsync()
    {
        _checkNowButton.Enabled = false;
        _updateStatus.Text = Loc.T("about.checking");
        try
        {
            var outcome = await _actions.CheckUpdates();
            if (IsDisposed) return;

            _updateStatus.Text = outcome.Message;
            _openUpdateButton.Visible = outcome.UpdateAvailable;
        }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            _updateStatus.Text = Loc.T("update.failed", ex.Message);
        }
        finally
        {
            if (!IsDisposed) _checkNowButton.Enabled = true;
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
            MessageBox.Show(this, ex.Message, AppInfo.Name);
        }
    }
}
