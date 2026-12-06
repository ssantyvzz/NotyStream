using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;
using NotyStream.Models;
using NotyStream.Services;

namespace NotyStream;

/// <summary>
/// EN: Window listing the followed channels that are live right now. One click on a row opens the channel.
///     It is non-modal: it can stay open and refreshes itself.
/// ES: Ventana con los canales que sigues y están en directo. Un clic en una fila abre el canal.
///     No es modal: puede quedar abierta y se actualiza sola.
/// </summary>
public class LiveListForm : Form
{
    private sealed class LiveRow
    {
        public Image? Avatar { get; set; }
        public string Login { get; set; } = "";
        public string Channel { get; set; } = "";
        public string Category { get; set; } = "";
        public string Title { get; set; } = "";
        public int Viewers { get; set; }
        public string Elapsed { get; set; } = "";
        public bool Muted { get; set; }
        public DateTime StartedAt { get; set; }
    }

    private const int AvatarPx = 40;
    private const int RowHeight = 48;

    private static readonly Regex LoginRegex = new("^[A-Za-z0-9_]{1,25}$", RegexOptions.Compiled);

    private readonly Func<string, bool> _isMuted;
    private readonly Func<string, string?> _getAvatarPath;
    private readonly Dictionary<string, Image> _avatarImages = new();
    private LiveSnapshot? _snapshot;

    private readonly Label _header = new() { AutoSize = true, Padding = new Padding(0, 6, 0, 6) };
    private readonly ComboBox _sort = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
    private readonly CheckBox _hideMuted = new() { AutoSize = true };
    private readonly DataGridView _grid = new();
    private readonly Label _empty = new()
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter,
        ForeColor = SystemColors.GrayText,
        Visible = false
    };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 30000 };

    public LiveListForm(LiveSnapshot? snapshot, Func<string, bool> isMuted, Func<string, string?> getAvatarPath)
    {
        _snapshot = snapshot;
        _isMuted = isMuted;
        _getAvatarPath = getAvatarPath;

        BuildUi();
        Rebuild();
    }

    /// <summary>
    /// EN: The application calls this when there is new data.
    /// ES: La aplicación llama a este método cuando hay datos nuevos.
    /// </summary>
    public void UpdateSnapshot(LiveSnapshot? snapshot)
    {
        _snapshot = snapshot;
        Rebuild();
    }

    // ===== UI / Interfaz =====
    private void BuildUi()
    {
        Text = Loc.T("live.title");
        AutoScaleMode = AutoScaleMode.Dpi;
        Width = 780;
        Height = 520;
        MinimumSize = new Size(560, 300);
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

        // EN: Top bar: sort order and filter. / ES: Barra superior: orden y filtro.
        _sort.Items.AddRange(new object[]
        {
            Loc.T("live.sort.viewers"), Loc.T("live.sort.recent"), Loc.T("live.sort.name")
        });
        _sort.SelectedIndex = 0;
        _sort.SelectedIndexChanged += (_, _) => Rebuild();
        _hideMuted.Text = Loc.T("live.hideMuted");
        _hideMuted.CheckedChanged += (_, _) => Rebuild();

        var top = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
        top.Controls.Add(new Label { Text = Loc.T("live.sortBy"), AutoSize = true, Margin = new Padding(0, 6, 6, 0) });
        top.Controls.Add(_sort);
        top.Controls.Add(new Label { AutoSize = true, Width = 12 });
        top.Controls.Add(_hideMuted);

        BuildGrid();

        var body = new Panel { Dock = DockStyle.Fill };
        body.Controls.Add(_grid);
        body.Controls.Add(_empty);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(10)
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(top, 0, 0);
        root.Controls.Add(_header, 0, 1);
        root.Controls.Add(body, 0, 2);
        Controls.Add(root);

        // EN: Refresh the elapsed times and the "updated ... ago" text even without new data.
        // ES: Refresca los tiempos y el «actualizado hace...» aunque no lleguen datos nuevos.
        _timer.Tick += (_, _) => Rebuild();
        _timer.Start();

        FormClosed += (_, _) =>
        {
            _timer.Stop();
            _timer.Dispose();

            foreach (var image in _avatarImages.Values) image.Dispose();
            _avatarImages.Clear();
        };

        Shown += (_, _) => Activate();
    }

    private void BuildGrid()
    {
        _grid.Dock = DockStyle.Fill;
        _grid.AutoGenerateColumns = false;
        _grid.ReadOnly = true;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.AllowUserToResizeRows = false;
        _grid.RowHeadersVisible = false;
        _grid.MultiSelect = false;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.BackgroundColor = SystemColors.Window;
        _grid.BorderStyle = BorderStyle.None;
        _grid.RowTemplate.Height = RowHeight;
        _grid.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;

        var avatarColumn = new DataGridViewImageColumn
        {
            DataPropertyName = nameof(LiveRow.Avatar),
            HeaderText = "",
            Width = 56,
            ImageLayout = DataGridViewImageCellLayout.Zoom,
            SortMode = DataGridViewColumnSortMode.NotSortable
        };
        avatarColumn.DefaultCellStyle.NullValue = null; // EN: no avatar: empty cell, not the red X / ES: sin avatar: celda vacía, no la X roja
        _grid.Columns.Add(avatarColumn);

        _grid.Columns.Add(TextColumn(nameof(LiveRow.Channel), Loc.T("live.col.channel"), 170));
        _grid.Columns.Add(TextColumn(nameof(LiveRow.Category), Loc.T("live.col.category"), 140));
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            DataPropertyName = nameof(LiveRow.Title),
            HeaderText = Loc.T("live.col.title"),
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });

        var viewers = TextColumn(nameof(LiveRow.Viewers), Loc.T("live.col.viewers"), 95);
        viewers.DefaultCellStyle.Format = "N0";
        viewers.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns.Add(viewers);
        _grid.Columns.Add(TextColumn(nameof(LiveRow.Elapsed), Loc.T("live.col.live"), 90));

        // EN: One click opens the channel. / ES: Un clic abre el canal.
        _grid.CellClick += (_, e) =>
        {
            if (e.RowIndex >= 0) OpenRow(e.RowIndex);
        };
        _grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && _grid.CurrentRow != null)
            {
                OpenRow(_grid.CurrentRow.Index);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        };
        _grid.CellMouseEnter += (_, e) =>
        {
            if (e.RowIndex >= 0) _grid.Cursor = Cursors.Hand;
        };
        _grid.CellMouseLeave += (_, _) => _grid.Cursor = Cursors.Default;
        _grid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.RowIndex < _grid.RowCount
                && _grid.Rows[e.RowIndex].DataBoundItem is LiveRow { Muted: true })
            {
                e.CellStyle!.ForeColor = SystemColors.GrayText;
            }
        };
    }

    private static DataGridViewTextBoxColumn TextColumn(string property, string header, int width) => new()
    {
        DataPropertyName = property,
        HeaderText = header,
        Width = width,
        SortMode = DataGridViewColumnSortMode.NotSortable
    };

    // ===== Content / Contenido =====
    private void Rebuild()
    {
        if (IsDisposed) return;

        var snapshot = _snapshot;
        if (snapshot == null)
        {
            _header.Text = Loc.T("live.noData");
            ShowEmpty(Loc.T("live.noDataHint"));
            return;
        }

        var nowUtc = DateTime.UtcNow;
        var rows = snapshot.Streams.Select(s =>
        {
            var elapsed = nowUtc - s.StartedAt.ToUniversalTime();
            if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
            bool muted = _isMuted(s.UserLogin);

            return new LiveRow
            {
                Avatar = GetAvatar(s.UserLogin),
                Login = s.UserLogin,
                Channel = muted ? Loc.T("live.mutedSuffix", s.UserName) : s.UserName,
                Category = string.IsNullOrWhiteSpace(s.GameName) ? Loc.T("toast.noCategory") : s.GameName,
                Title = s.Title,
                Viewers = s.ViewerCount,
                Elapsed = FormatDuration(elapsed),
                Muted = muted,
                StartedAt = s.StartedAt
            };
        }).ToList();

        int total = rows.Count;
        int mutedCount = rows.Count(r => r.Muted);

        if (_hideMuted.Checked)
            rows = rows.Where(r => !r.Muted).ToList();

        rows = _sort.SelectedIndex switch
        {
            1 => rows.OrderByDescending(r => r.StartedAt).ToList(),
            2 => rows.OrderBy(r => r.Channel, StringComparer.OrdinalIgnoreCase).ToList(),
            _ => rows.OrderByDescending(r => r.Viewers).ToList()
        };

        _header.Text = Loc.T("live.header", total, FormatAgo(snapshot.UpdatedAt))
                       + (mutedCount > 0 ? Loc.T("live.headerMuted", mutedCount) : "");

        if (rows.Count == 0)
        {
            ShowEmpty(total == 0 ? Loc.T("live.nobody") : Loc.T("live.allMuted"));
            return;
        }

        _empty.Visible = false;
        _grid.Visible = true;

        // EN: Keep the scroll position across refreshes. / ES: Conserva la posición del scroll entre refrescos.
        int first = -1;
        try { first = _grid.FirstDisplayedScrollingRowIndex; } catch { /* no rows yet / aún sin filas */ }

        _grid.DataSource = new BindingList<LiveRow>(rows);
        _grid.ClearSelection();

        if (first > 0 && first < _grid.RowCount)
        {
            try { _grid.FirstDisplayedScrollingRowIndex = first; } catch { /* not critical / no es crítico */ }
        }
    }

    /// <summary>
    /// EN: Loads the saved avatar (cropped to a circle) and remembers it while the window is open.
    /// ES: Carga el avatar guardado (recortado en círculo) y lo recuerda mientras la ventana esté abierta.
    /// </summary>
    private Image? GetAvatar(string login)
    {
        var key = login.ToLowerInvariant();
        if (_avatarImages.TryGetValue(key, out var cached)) return cached;

        var path = _getAvatarPath(key);
        if (path == null) return null; // EN: not downloaded yet; retried on the next refresh / ES: aún no se descargó; se reintenta en el próximo refresco

        try
        {
            using var stream = File.OpenRead(path);
            using var source = Image.FromStream(stream);

            var bitmap = new Bitmap(AvatarPx, AvatarPx);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                using var clip = new GraphicsPath();
                clip.AddEllipse(0, 0, AvatarPx - 1, AvatarPx - 1);
                g.SetClip(clip);
                g.DrawImage(source, 0, 0, AvatarPx, AvatarPx);
            }

            _avatarImages[key] = bitmap;
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    private void ShowEmpty(string message)
    {
        _grid.DataSource = null;
        _grid.Visible = false;
        _empty.Text = message;
        _empty.Visible = true;
    }

    private static string FormatDuration(TimeSpan elapsed)
    {
        if (elapsed.TotalHours < 1)
            return Loc.T("time.minutes", Math.Max(1, (int)elapsed.TotalMinutes));

        return Loc.T("time.hoursMinutes", (int)elapsed.TotalHours, elapsed.Minutes);
    }

    private static string FormatAgo(DateTime updatedAt)
    {
        var seconds = (int)(DateTime.Now - updatedAt).TotalSeconds;
        if (seconds < 10) return Loc.T("time.justNow");
        if (seconds < 60) return Loc.T("time.secondsAgo", seconds);
        if (seconds < 3600) return Loc.T("time.minutesAgo", seconds / 60);
        return Loc.T("time.hoursAgo", seconds / 3600);
    }

    // ===== Open the channel / Abrir el canal =====
    private void OpenRow(int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= _grid.RowCount) return;
        if (_grid.Rows[rowIndex].DataBoundItem is LiveRow row)
            OpenChannel(row.Login);
    }

    private static void OpenChannel(string login)
    {
        // EN: The login comes from Twitch, but it is validated before building the address.
        // ES: El login viene de Twitch, pero se valida antes de armar la dirección.
        if (!LoginRegex.IsMatch(login)) return;

        try
        {
            Process.Start(new ProcessStartInfo($"{TwitchUrls.Site}/{login}") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            LogService.Error("Could not open the channel in the browser", ex);
        }
    }
}
