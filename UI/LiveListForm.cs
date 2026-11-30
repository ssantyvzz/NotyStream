using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.Text.RegularExpressions;
using TwitchNotifier.Models;
using TwitchNotifier.Services;

namespace TwitchNotifier;

/// <summary>
/// Lista de los canales que sigues y están en directo. Un clic en una fila abre el canal.
/// Es una ventana no modal: puede quedar abierta y se actualiza sola.
/// </summary>
public class LiveListForm : Form
{
    private class LiveRow
    {
        public Image? Avatar { get; set; }
        public string Login { get; set; } = "";
        public string Canal { get; set; } = "";
        public string Categoria { get; set; } = "";
        public string Titulo { get; set; } = "";
        public int Espectadores { get; set; }
        public string Tiempo { get; set; } = "";
        public bool Silenciado { get; set; }
        public DateTime StartedAt { get; set; }
    }

    private static readonly Regex LoginRegex = new("^[A-Za-z0-9_]{1,25}$", RegexOptions.Compiled);

    private const int AvatarPx = 40;

    private readonly Func<string, bool> _isMuted;
    private readonly Func<string, string?> _getAvatarPath;
    private readonly Dictionary<string, Image> _avatarImages = new();
    private LiveSnapshot? _snapshot;

    private readonly Label _header = new() { AutoSize = true, Padding = new Padding(0, 6, 0, 6) };
    private readonly ComboBox _sort = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
    private readonly CheckBox _hideMuted = new() { Text = "Ocultar silenciados", AutoSize = true };
    private readonly DataGridView _grid = new();
    private readonly Label _empty = new()
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter,
        ForeColor = SystemColors.GrayText,
        Visible = false
    };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 30000 };

    public LiveListForm(LiveSnapshot? snapshot, Func<string, bool> isMuted,
        Func<string, string?> getAvatarPath)
    {
        _snapshot = snapshot;
        _isMuted = isMuted;
        _getAvatarPath = getAvatarPath;

        BuildUi();
        Rebuild();
    }

    /// <summary>La aplicación llama a este método cuando hay datos nuevos.</summary>
    public void UpdateSnapshot(LiveSnapshot? snapshot)
    {
        _snapshot = snapshot;
        Rebuild();
    }

    // =====================================================================
    //  Interfaz
    // =====================================================================
    private void BuildUi()
    {
        Text = "En directo ahora";
        AutoScaleMode = AutoScaleMode.Dpi;
        Width = 780;
        Height = 520;
        MinimumSize = new Size(560, 300);
        StartPosition = FormStartPosition.CenterScreen;

        try
        {
            var ico = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
            if (ico != null) Icon = ico;
        }
        catch { /* se queda con el ícono por defecto */ }

        // Barra superior: orden y filtro
        _sort.Items.AddRange(new object[] { "Más espectadores", "Recién empezados", "Nombre (A-Z)" });
        _sort.SelectedIndex = 0;
        _sort.SelectedIndexChanged += (s, e) => Rebuild();
        _hideMuted.CheckedChanged += (s, e) => Rebuild();

        var top = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
        top.Controls.Add(new Label { Text = "Ordenar por:", AutoSize = true, Margin = new Padding(0, 6, 6, 0) });
        top.Controls.Add(_sort);
        top.Controls.Add(new Label { AutoSize = true, Width = 12 });
        top.Controls.Add(_hideMuted);

        // Tabla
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

        _grid.RowTemplate.Height = 48;
        _grid.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;

        var avatarCol = new DataGridViewImageColumn
        {
            DataPropertyName = nameof(LiveRow.Avatar),
            HeaderText = "",
            Width = 56,
            ImageLayout = DataGridViewImageCellLayout.Zoom,
            SortMode = DataGridViewColumnSortMode.NotSortable
        };
        avatarCol.DefaultCellStyle.NullValue = null; // sin avatar: celda vacía, no la X roja
        _grid.Columns.Add(avatarCol);

        _grid.Columns.Add(Col(nameof(LiveRow.Canal), "Canal", 170));
        _grid.Columns.Add(Col(nameof(LiveRow.Categoria), "Categoría", 140));
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            DataPropertyName = nameof(LiveRow.Titulo),
            HeaderText = "Título",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        var viewers = Col(nameof(LiveRow.Espectadores), "Espectadores", 95);
        viewers.DefaultCellStyle.Format = "N0";
        viewers.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns.Add(viewers);
        _grid.Columns.Add(Col(nameof(LiveRow.Tiempo), "En directo", 90));

        // Un clic abre el canal
        _grid.CellClick += (s, e) =>
        {
            if (e.RowIndex >= 0) OpenRow(e.RowIndex);
        };
        _grid.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter && _grid.CurrentRow != null)
            {
                OpenRow(_grid.CurrentRow.Index);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        };
        _grid.CellMouseEnter += (s, e) =>
        {
            if (e.RowIndex >= 0) _grid.Cursor = Cursors.Hand;
        };
        _grid.CellMouseLeave += (s, e) => _grid.Cursor = Cursors.Default;
        _grid.CellFormatting += (s, e) =>
        {
            if (e.RowIndex >= 0 && e.RowIndex < _grid.RowCount
                && _grid.Rows[e.RowIndex].DataBoundItem is LiveRow row && row.Silenciado)
            {
                e.CellStyle!.ForeColor = SystemColors.GrayText;
            }
        };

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

        // Refresca los tiempos y el "actualizado hace..." aunque no lleguen datos nuevos
        _timer.Tick += (s, e) => Rebuild();
        _timer.Start();
        FormClosed += (s, e) =>
        {
            _timer.Stop();
            _timer.Dispose();

            foreach (var img in _avatarImages.Values) img.Dispose();
            _avatarImages.Clear();
        };

        Shown += (s, e) => Activate();
    }

    private static DataGridViewTextBoxColumn Col(string property, string header, int width) => new()
    {
        DataPropertyName = property,
        HeaderText = header,
        Width = width,
        SortMode = DataGridViewColumnSortMode.NotSortable
    };

    // =====================================================================
    //  Contenido
    // =====================================================================
    private void Rebuild()
    {
        if (IsDisposed) return;

        var snap = _snapshot;
        if (snap == null)
        {
            _header.Text = "Todavía no hay datos de Twitch.";
            ShowEmpty("Aún no se completó la primera consulta.\n" +
                      "Espera unos segundos o, si no has iniciado sesión, hazlo desde el menú de la bandeja.");
            return;
        }

        var nowUtc = DateTime.UtcNow;
        var rows = snap.Streams.Select(s =>
        {
            var elapsed = nowUtc - s.StartedAt.ToUniversalTime();
            if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;

            return new LiveRow
            {
                Avatar = GetAvatar(s.UserLogin),
                Login = s.UserLogin,
                Canal = _isMuted(s.UserLogin) ? $"{s.UserName} (silenciado)" : s.UserName,
                Categoria = string.IsNullOrWhiteSpace(s.GameName) ? "Sin categoría" : s.GameName,
                Titulo = s.Title,
                Espectadores = s.ViewerCount,
                Tiempo = FormatDuration(elapsed),
                Silenciado = _isMuted(s.UserLogin),
                StartedAt = s.StartedAt
            };
        }).ToList();

        int total = rows.Count;
        int mutedCount = rows.Count(r => r.Silenciado);

        if (_hideMuted.Checked)
            rows = rows.Where(r => !r.Silenciado).ToList();

        rows = _sort.SelectedIndex switch
        {
            1 => rows.OrderByDescending(r => r.StartedAt).ToList(),
            2 => rows.OrderBy(r => r.Canal, StringComparer.OrdinalIgnoreCase).ToList(),
            _ => rows.OrderByDescending(r => r.Espectadores).ToList()
        };

        _header.Text = $"{total} en directo · actualizado {FormatAgo(snap.UpdatedAt)}"
                       + (mutedCount > 0 ? $" · {mutedCount} silenciados" : "");

        if (rows.Count == 0)
        {
            ShowEmpty(total == 0
                ? "Ninguno de los canales que sigues está en directo ahora."
                : "Todos los canales en directo están silenciados.\nDesmarca «Ocultar silenciados» para verlos.");
            return;
        }

        _empty.Visible = false;
        _grid.Visible = true;

        int first = -1;
        try { first = _grid.FirstDisplayedScrollingRowIndex; } catch { }

        _grid.DataSource = new BindingList<LiveRow>(rows);
        _grid.ClearSelection();

        if (first > 0 && first < _grid.RowCount)
        {
            try { _grid.FirstDisplayedScrollingRowIndex = first; } catch { }
        }
    }

    /// <summary>Carga el avatar guardado (recortado en círculo) y lo recuerda mientras la ventana esté abierta.</summary>
    private Image? GetAvatar(string login)
    {
        var key = login.ToLowerInvariant();
        if (_avatarImages.TryGetValue(key, out var cached)) return cached;

        var path = _getAvatarPath(key);
        if (path == null) return null; // todavía no se descargó; se reintenta en el próximo refresco

        try
        {
            using var fs = File.OpenRead(path);
            using var source = Image.FromStream(fs);

            var bmp = new Bitmap(AvatarPx, AvatarPx);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                using var clip = new GraphicsPath();
                clip.AddEllipse(0, 0, AvatarPx - 1, AvatarPx - 1);
                g.SetClip(clip);
                g.DrawImage(source, 0, 0, AvatarPx, AvatarPx);
            }

            _avatarImages[key] = bmp;
            return bmp;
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

    private static string FormatDuration(TimeSpan t)
    {
        if (t.TotalHours < 1) return $"{Math.Max(1, (int)t.TotalMinutes)} min";
        return $"{(int)t.TotalHours} h {t.Minutes:D2} min";
    }

    private static string FormatAgo(DateTime updatedAt)
    {
        var s = (int)(DateTime.Now - updatedAt).TotalSeconds;
        if (s < 10) return "ahora mismo";
        if (s < 60) return $"hace {s} s";
        if (s < 3600) return $"hace {s / 60} min";
        return $"hace {s / 3600} h";
    }

    // =====================================================================
    //  Abrir el canal
    // =====================================================================
    private void OpenRow(int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= _grid.RowCount) return;
        if (_grid.Rows[rowIndex].DataBoundItem is LiveRow row)
            OpenChannel(row.Login);
    }

    private static void OpenChannel(string login)
    {
        // El login viene de Twitch, pero se valida antes de armar la dirección
        if (!LoginRegex.IsMatch(login)) return;

        try
        {
            Process.Start(new ProcessStartInfo($"https://www.twitch.tv/{login}") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            LogService.Error("No se pudo abrir el canal en el navegador", ex);
        }
    }
}