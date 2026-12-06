using System.ComponentModel;
using NotyStream.Services;

namespace NotyStream;

// EN: "Channels" tab: choose which followed channels may notify, with a search box.
// ES: Pestaña «Canales»: elegir de qué canales seguidos se reciben avisos, con buscador.
public partial class SettingsForm
{
    private sealed class ChannelRow
    {
        public string Login { get; set; } = "";
        public string Name { get; set; } = "";
        public bool Notify { get; set; }
    }

    private readonly List<ChannelRow> _all = new();
    private readonly HashSet<string> _mutedInitial;
    private HashSet<string> _unknownMuted;      // EN: muted channels no longer followed are kept / ES: silenciados que ya no sigues: se conservan
    private bool _channelsLoaded;
    private readonly TextBox _search = new() { Dock = DockStyle.Fill };
    private readonly DataGridView _grid = new();
    private readonly Label _channelsInfo = new() { AutoSize = true, Padding = new Padding(0, 0, 0, 6) };
    private readonly Label _count = new() { AutoSize = true, Padding = new Padding(8, 8, 0, 0) };

    private TabPage BuildChannelsTab()
    {
        var tab = new TabPage(Loc.T("settings.tab.channels"));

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

        _channelsInfo.Text = _isLoggedIn ? Loc.T("channels.loading") : Loc.T("channels.signInRequired");

        _grid.Dock = DockStyle.Fill;
        _grid.AutoGenerateColumns = false;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.RowHeadersVisible = false;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.BackgroundColor = SystemColors.Window;
        _grid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            DataPropertyName = nameof(ChannelRow.Notify),
            HeaderText = Loc.T("channels.col.notify"),
            Width = 60
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            DataPropertyName = nameof(ChannelRow.Name),
            HeaderText = Loc.T("channels.col.channel"),
            ReadOnly = true,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill
        });

        // EN: Commit the checkbox click immediately. / ES: Confirma el clic en la casilla al instante.
        _grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_grid.IsCurrentCellDirty)
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _grid.CellValueChanged += (_, _) => UpdateCount();

        _search.PlaceholderText = Loc.T("channels.search");
        _search.TextChanged += (_, _) => ApplyFilter();

        var bulk = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        var notifyAll = new Button { Text = Loc.T("channels.notifyVisible"), AutoSize = true };
        var muteAll = new Button { Text = Loc.T("channels.muteVisible"), AutoSize = true };
        notifyAll.Click += (_, _) => SetVisible(true);
        muteAll.Click += (_, _) => SetVisible(false);
        bulk.Controls.AddRange(new Control[] { notifyAll, muteAll, _count });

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
            foreach (var channel in followed)
            {
                var login = channel.Login.ToLower();
                _all.Add(new ChannelRow
                {
                    Login = login,
                    Name = channel.Name,
                    Notify = !_mutedInitial.Contains(login)
                });
            }

            var known = _all.Select(r => r.Login).ToHashSet();
            _unknownMuted = _mutedInitial.Where(m => !known.Contains(m)).ToHashSet();
            _channelsLoaded = true;

            _channelsInfo.Text = Loc.T("channels.loaded", _all.Count);
            ApplyFilter();
        }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            _channelsInfo.Text = Loc.T("channels.loadFailed", ex.Message);
        }
    }

    private void ApplyFilter()
    {
        var query = _search.Text.Trim();
        var view = _all.Where(r =>
            query.Length == 0 ||
            r.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            r.Login.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

        _grid.DataSource = new BindingList<ChannelRow>(view);
        UpdateCount();
    }

    private void SetVisible(bool notify)
    {
        if (_grid.DataSource is BindingList<ChannelRow> view)
        {
            foreach (var row in view) row.Notify = notify;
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

        var notifying = _all.Count(r => r.Notify);
        _count.Text = Loc.T("channels.count", notifying, _all.Count - notifying);
    }
}
