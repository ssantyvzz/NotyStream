using System.ComponentModel;
using TwitchNotifier.Models;

namespace TwitchNotifier;

public class SettingsForm : Form
{
    private class Row
    {
        public string Login { get; set; } = "";
        public string Canal { get; set; } = "";
        public bool Avisar { get; set; }
    }

    private readonly List<Row> _all;
    private readonly HashSet<string> _unknownMuted; // silenciados que ya no sigues: se conservan
    private readonly TextBox _search = new() { PlaceholderText = "Buscar canal...", Dock = DockStyle.Fill };
    private readonly DataGridView _grid = new();
    private readonly Label _count = new() { AutoSize = true, Padding = new Padding(8, 8, 0, 0) };

    public List<string> MutedChannels { get; private set; } = new();

    public SettingsForm(IEnumerable<FollowedChannel> followed, IEnumerable<string> muted)
    {
        var mutedSet = new HashSet<string>(muted.Select(m => m.Trim().ToLower()));

        _all = followed.Select(f => new Row
        {
            Login = f.Login.ToLower(),
            Canal = f.Name,
            Avisar = !mutedSet.Contains(f.Login.ToLower())
        }).ToList();

        var known = _all.Select(r => r.Login).ToHashSet();
        _unknownMuted = mutedSet.Where(m => !known.Contains(m)).ToHashSet();

        BuildUi();
        ApplyFilter();
    }

    private void BuildUi()
    {
        Text = "Twitch Notifier · Canales";
        Width = 460;
        Height = 600;
        MinimumSize = new Size(380, 420);
        StartPosition = FormStartPosition.CenterScreen;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(10)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // Grid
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
        // Confirma el clic en la casilla al instante
        _grid.CurrentCellDirtyStateChanged += (s, e) =>
        {
            if (_grid.IsCurrentCellDirty)
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _grid.CellValueChanged += (s, e) => UpdateCount();

        // Buscador
        _search.TextChanged += (s, e) => ApplyFilter();

        // Botones masivos
        var bulk = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        var btnOn = new Button { Text = "Avisar a los visibles", AutoSize = true };
        var btnOff = new Button { Text = "Silenciar los visibles", AutoSize = true };
        btnOn.Click += (s, e) => SetVisible(true);
        btnOff.Click += (s, e) => SetVisible(false);
        bulk.Controls.AddRange(new Control[] { btnOn, btnOff, _count });

        // Guardar / Cancelar
        var bottom = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true
        };
        var btnSave = new Button { Text = "Guardar", AutoSize = true };
        var btnCancel = new Button { Text = "Cancelar", AutoSize = true, DialogResult = DialogResult.Cancel };
        btnSave.Click += (s, e) =>
        {
            MutedChannels = _all.Where(r => !r.Avisar).Select(r => r.Login)
                .Concat(_unknownMuted).Distinct().OrderBy(x => x).ToList();
            DialogResult = DialogResult.OK;
        };
        bottom.Controls.AddRange(new Control[] { btnSave, btnCancel });

        layout.Controls.Add(_search, 0, 0);
        layout.Controls.Add(_grid, 0, 1);
        layout.Controls.Add(bulk, 0, 2);
        layout.Controls.Add(bottom, 0, 3);
        Controls.Add(layout);

        AcceptButton = btnSave;
        CancelButton = btnCancel;
        Shown += (s, e) => _search.Focus();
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
        var on = _all.Count(r => r.Avisar);
        _count.Text = $"Avisando: {on} · Silenciados: {_all.Count - on}";
    }
}