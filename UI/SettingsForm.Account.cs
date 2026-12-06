using NotyStream.Services;

namespace NotyStream;

// EN: "Account" tab: shows the connected Twitch account and lets the user sign out.
// ES: Pestaña «Cuenta»: muestra la cuenta de Twitch conectada y permite cerrar sesión.
public partial class SettingsForm
{
    private readonly Label _account = new() { AutoSize = true, MaximumSize = new Size(440, 0) };
    private readonly Button _logoutButton = new() { AutoSize = true, Enabled = false };

    private TabPage BuildAccountTab()
    {
        var tab = new TabPage(Loc.T("settings.tab.account"));
        var panel = NewPanel();

        panel.Controls.Add(Lbl(Loc.T("account.section"), bold: true));
        _account.Text = _isLoggedIn ? Loc.T("account.loading") : Loc.T("account.signedOut");
        panel.Controls.Add(_account);

        _logoutButton.Text = Loc.T("account.logout");
        _logoutButton.Click += async (_, _) => await LogoutAsync();
        panel.Controls.Add(_logoutButton);

        panel.Controls.Add(Hint(Loc.T("account.hint")));

        tab.Controls.Add(panel);
        return tab;
    }

    private async Task LoadAccountAsync()
    {
        try
        {
            var name = await _actions.GetAccountName();
            if (IsDisposed) return;

            _account.Text = Loc.T("account.connectedAs", name);
            _logoutButton.Enabled = true;
        }
        catch (Exception ex)
        {
            if (IsDisposed) return;

            _account.Text = Loc.T("account.loadFailed", ex.Message);
            _logoutButton.Enabled = true; // EN: allow signing out even if the query fails / ES: permite cerrar sesión aunque falle la consulta
        }
    }

    private async Task LogoutAsync()
    {
        var answer = MessageBox.Show(this, Loc.T("account.logoutConfirm"), AppInfo.Name,
            MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return;

        _logoutButton.Enabled = false;
        try
        {
            await _actions.Logout();
            if (IsDisposed) return;

            _account.Text = Loc.T("account.loggedOut");
        }
        catch (Exception ex)
        {
            if (IsDisposed) return;

            _account.Text = Loc.T("account.logoutFailed", ex.Message);
            _logoutButton.Enabled = true;
        }
    }
}
