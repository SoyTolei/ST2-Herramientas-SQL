using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text;
using SBBackup.Models;
using SBBackup.Services;

namespace SBBackup.Ui;

/// <summary>
/// Una opción del selector: título legible + subtítulo + etiqueta. Sirve para bases
/// (título = nombre con la empresa, subtítulo = base física, etiqueta = tipo) y para empresas
/// (título = razón social, subtítulo = código, etiqueta = cantidad de bases).
/// </summary>
internal sealed class DatabasePickerItem
{
    /// <summary>Opción que representa una base del servidor.</summary>
    public DatabasePickerItem(ServerDatabaseRow row)
    {
        Row = row;
        Physical = row.PhysicalName.Trim();

        // Los ejercicios llevan la razón social por delante: en una lista con varias empresas
        // «Ejercicio 29» solo no dice de quién es.
        var title = BejermanDatabaseRules.DisplayNameWithCompany(row);
        Title = string.IsNullOrWhiteSpace(title) ? Physical : title.Trim();
        Tag = TypeChip.ShortText(row.GridTipo);
        IsManager = TypeChip.IsManager(row.GridTipo);
        TypeText = row.GridTipo;

        ShowPhysical = Physical.Length > 0 && !Title.Equals(Physical, StringComparison.OrdinalIgnoreCase);
        SearchText = DatabasePicker.Normalize(
            $"{Title} {row.FriendlyName} {row.GridNombre} {Physical} {Tag} {row.GridTipo}");
    }

    /// <summary>Opción genérica (p. ej. una empresa). <paramref name="payload"/> viaja con la opción.</summary>
    public DatabasePickerItem(string title, string subtitle, string tag, object? payload = null)
    {
        Title = title;
        Physical = subtitle;
        Tag = tag;
        Payload = payload;
        TypeText = "";
        ShowPhysical = subtitle.Length > 0 && !title.Equals(subtitle, StringComparison.OrdinalIgnoreCase);
        SearchText = DatabasePicker.Normalize($"{title} {subtitle} {tag}");
    }

    public ServerDatabaseRow? Row { get; }
    public object? Payload { get; }
    public string Title { get; }
    public string Physical { get; }
    public string Tag { get; }
    public string TypeText { get; }
    public bool IsManager { get; }
    public bool ShowPhysical { get; }
    public string SearchText { get; }
}

/// <summary>
/// Selector de base con buscador: se abre un panel donde se escribe parte del nombre, la razón
/// social o el código de la base y la lista se filtra en vivo. Reemplaza al desplegable simple,
/// cuyo texto empezaba con el tipo y no permitía buscar.
/// </summary>
internal sealed class DatabasePicker : Control
{
    private readonly List<DatabasePickerItem> _all = [];
    private readonly List<DatabasePickerItem> _filtered = [];
    private DatabasePickerItem? _selected;
    private bool _hover;
    private bool _open;

    private ToolStripDropDown? _drop;
    private TextBox? _search;
    private ListBox? _list;
    private Label? _count;

    public event EventHandler? SelectionChanged;

    public string PlaceholderText { get; set; } = "Elegí la base donde se va a ejecutar…";

    /// <summary>Cómo se llama lo que se lista, en plural, para el pie del panel («bases», «empresas»).</summary>
    public string ItemNoun { get; set; } = "bases";

    public DatabasePickerItem? Selected => _selected;
    public int ItemCount => _all.Count;

    public DatabasePicker()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable |
            ControlStyles.StandardClick,
            true);
        TabStop = true;
        Cursor = Cursors.Hand;
        Font = UiTheme.UiFont(10f);
        Height = 36;
    }

    /// <summary>
    /// Carga la lista. Si <paramref name="preferredPhysical"/> sigue existiendo se conserva esa
    /// elección; si no, queda SIN selección (hay que elegir a propósito: no se presupone ninguna base).
    /// </summary>
    public void SetItems(IEnumerable<DatabasePickerItem> items, string? preferredPhysical, bool selectFirstIfNone = false)
    {
        _all.Clear();
        _all.AddRange(items);

        var keep = string.IsNullOrWhiteSpace(preferredPhysical)
            ? null
            : _all.FirstOrDefault(i => i.Physical.Equals(preferredPhysical, StringComparison.OrdinalIgnoreCase));
        if (keep is null && selectFirstIfNone && _all.Count > 0)
            keep = _all[0];
        SetSelected(keep, raise: !ReferenceEquals(keep, _selected));
        Invalidate();
    }

    public void ClearSelection() => SetSelected(null, raise: true);

    /// <summary>Elige la primera opción (p. ej. «Todas las empresas»).</summary>
    public void SelectFirst() => SetSelected(_all.Count > 0 ? _all[0] : null, raise: true);

    private void SetSelected(DatabasePickerItem? item, bool raise)
    {
        if (ReferenceEquals(_selected, item))
            return;
        _selected = item;
        Invalidate();
        if (raise)
            SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    // ───────────────────────── pintura del campo cerrado ─────────────────────────

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var parentBg = Parent?.BackColor ?? UiTheme.Surface;
        g.Clear(parentBg.A == 255 ? parentBg : UiTheme.Surface);

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        if (rect.Width < 20 || rect.Height < 12)
            return;

        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = UiTheme.RoundedRectangle(rect, 8))
        {
            var bg = Enabled ? UiTheme.Surface : Color.FromArgb(244, 244, 244);
            using (var fill = new SolidBrush(bg))
                g.FillPath(fill, path);
            var border = !Enabled ? UiTheme.Border
                : (_open || Focused || _hover) ? UiTheme.Primary : UiTheme.Border;
            using var pen = new Pen(border, (_open || Focused) ? 2f : 1f);
            g.DrawPath(pen, path);
        }

        var pad = UiTheme.Scale(this, 12);
        var arrowW = UiTheme.Scale(this, 30);
        var textRight = rect.Right - arrowW;
        var x = rect.Left + pad;

        if (_selected is null)
        {
            TextRenderer.DrawText(g, PlaceholderText, UiTheme.UiFont(10f),
                new Rectangle(x, 0, textRight - x, Height), UiTheme.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
        else
        {
            if (_selected.Tag.Length > 0)
                x += DrawChip(g, _selected, x, Height / 2, Enabled) + UiTheme.Scale(this, 8);

            var titleFont = UiTheme.UiFont(10f, FontStyle.Bold);
            var color = Enabled ? UiTheme.TextPrimary : UiTheme.TextMuted;
            var titleW = TextRenderer.MeasureText(g, _selected.Title, titleFont, Size.Empty,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            var room = textRight - x;
            var drawTitleW = Math.Min(titleW, room);
            TextRenderer.DrawText(g, _selected.Title, titleFont, new Rectangle(x, 0, drawTitleW, Height), color,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

            if (_selected.ShowPhysical && room - drawTitleW > UiTheme.Scale(this, 60))
            {
                var px = x + drawTitleW + UiTheme.Scale(this, 8);
                TextRenderer.DrawText(g, _selected.Physical, UiTheme.UiFont(9f),
                    new Rectangle(px, 0, textRight - px, Height), UiTheme.TextMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }
        }

        // flecha ▾
        var cx = rect.Right - arrowW / 2;
        var cy = Height / 2;
        var s = UiTheme.Scale(this, 4);
        using var arrow = new SolidBrush(Enabled ? UiTheme.TextMuted : UiTheme.Border);
        g.FillPolygon(arrow, new[] { new Point(cx - s, cy - s / 2), new Point(cx + s, cy - s / 2), new Point(cx, cy + s) });
    }

    /// <summary>Dibuja la etiqueta de tipo y devuelve su ancho.</summary>
    private int DrawChip(Graphics g, DatabasePickerItem item, int x, int centerY, bool enabled) =>
        TypeChip.Draw(this, g, item.Tag, x, centerY, item.IsManager, enabled);

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Enabled)
            return;
        Focus();
        if (_open) CloseDropDown(); else OpenDropDown(null);
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Down or Keys.Up or Keys.Enter or Keys.Space || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Enabled)
            return;
        if (e.KeyCode is Keys.Down or Keys.Up or Keys.Enter or Keys.Space or Keys.F4)
        {
            OpenDropDown(null);
            e.Handled = true;
        }
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        if (Enabled && !char.IsControl(e.KeyChar))
        {
            // escribir con el campo enfocado abre el buscador con esa letra
            OpenDropDown(e.KeyChar.ToString());
            e.Handled = true;
        }
    }

    // ───────────────────────── panel desplegable con buscador ─────────────────────────

    private void OpenDropDown(string? initialText)
    {
        if (_open || !Enabled)
            return;

        BuildDropDown();
        _search!.Text = initialText ?? "";
        ApplyFilter(preselect: _selected);

        var width = Math.Max(Width, UiTheme.Scale(this, 560));
        var height = UiTheme.Scale(this, 400);
        var host = (ToolStripControlHost)_drop!.Items[0];
        host.Size = new Size(width, height);
        host.Control.Size = host.Size;
        _drop.Size = new Size(width, height);

        _open = true;
        Invalidate();
        _drop.Show(this, new Point(0, Height));
        _search.Focus();
        _search.SelectionStart = _search.TextLength;
    }

    private void CloseDropDown() => _drop?.Close();

    private void BuildDropDown()
    {
        _drop?.Dispose();

        var outer = new TableLayoutPanel
        {
            ColumnCount = 1,
            RowCount = 3,
            BackColor = UiTheme.Surface,
            Padding = Padding.Empty,
            Margin = Padding.Empty
        };
        outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        outer.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.Scale(this, 46)));
        outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        outer.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.Scale(this, 26)));

        var searchWrap = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            Padding = new Padding(UiTheme.Scale(this, 10), UiTheme.Scale(this, 10), UiTheme.Scale(this, 10), UiTheme.Scale(this, 6))
        };
        _search = new TextBox
        {
            Dock = DockStyle.Fill,
            Font = UiTheme.UiFont(10f),
            PlaceholderText = "Buscar por nombre, empresa o código de base…"
        };
        searchWrap.Controls.Add(_search);

        _list = new ListBox
        {
            Dock = DockStyle.Fill,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = UiTheme.Scale(this, 44),
            IntegralHeight = false,
            BorderStyle = BorderStyle.None,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty
        };
        _list.DrawItem += DrawListItem;
        _list.MouseMove += (_, e) =>
        {
            var idx = _list.IndexFromPoint(e.Location);
            if (idx >= 0 && idx != _list.SelectedIndex)
                _list.SelectedIndex = idx;
        };
        _list.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && _list.IndexFromPoint(e.Location) >= 0)
                Commit();
        };

        _count = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = UiTheme.TextMuted,
            Font = UiTheme.UiFont(8.5f),
            BackColor = Color.FromArgb(247, 247, 247),
            Padding = new Padding(UiTheme.Scale(this, 12), 0, 0, 0)
        };

        outer.Controls.Add(searchWrap, 0, 0);
        outer.Controls.Add(_list, 0, 1);
        outer.Controls.Add(_count, 0, 2);

        _search.TextChanged += (_, _) => ApplyFilter(preselect: null);
        _search.KeyDown += OnSearchKeyDown;

        var host = new ToolStripControlHost(outer)
        {
            AutoSize = false,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        _drop = new ToolStripDropDown
        {
            AutoSize = false,
            Padding = Padding.Empty,
            Margin = Padding.Empty,
            BackColor = UiTheme.Surface,
            DropShadowEnabled = true
        };
        _drop.Items.Add(host);
        _drop.Closed += (_, _) =>
        {
            _open = false;
            Invalidate();
            if (!IsDisposed)
                Focus();
        };
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (_list is null)
            return;

        switch (e.KeyCode)
        {
            case Keys.Escape:
                CloseDropDown();
                e.Handled = e.SuppressKeyPress = true;
                break;
            case Keys.Down:
                MoveSelection(+1);
                e.Handled = e.SuppressKeyPress = true;
                break;
            case Keys.Up:
                MoveSelection(-1);
                e.Handled = e.SuppressKeyPress = true;
                break;
            case Keys.PageDown:
                MoveSelection(+7);
                e.Handled = e.SuppressKeyPress = true;
                break;
            case Keys.PageUp:
                MoveSelection(-7);
                e.Handled = e.SuppressKeyPress = true;
                break;
            case Keys.Enter:
                Commit();
                e.Handled = e.SuppressKeyPress = true;
                break;
        }
    }

    private void MoveSelection(int delta)
    {
        if (_list is null || _list.Items.Count == 0)
            return;
        var last = _list.Items.Count - 1;
        var next = _list.SelectedIndex < 0
            ? (delta > 0 ? 0 : last)
            : Math.Clamp(_list.SelectedIndex + delta, 0, last);
        _list.SelectedIndex = next;
    }

    private void Commit()
    {
        if (_list?.SelectedItem is DatabasePickerItem item)
        {
            SetSelected(item, raise: true);
            CloseDropDown();
        }
    }

    private void ApplyFilter(DatabasePickerItem? preselect)
    {
        if (_list is null || _search is null || _count is null)
            return;

        var terms = Normalize(_search.Text)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        _filtered.Clear();
        foreach (var item in _all)
        {
            if (terms.Length == 0 || terms.All(t => item.SearchText.Contains(t, StringComparison.Ordinal)))
                _filtered.Add(item);
        }

        _list.BeginUpdate();
        try
        {
            _list.Items.Clear();
            foreach (var item in _filtered)
                _list.Items.Add(item);

            if (_list.Items.Count > 0)
            {
                if (preselect is not null)
                {
                    // reabrir: resalta la base ya elegida
                    var idx = _filtered.IndexOf(preselect);
                    if (idx >= 0)
                    {
                        _list.SelectedIndex = idx;
                        _list.TopIndex = Math.Max(0, idx - 2);
                    }
                }
                else if (terms.Length > 0)
                {
                    // al buscar, la primera coincidencia queda lista para Enter
                    _list.SelectedIndex = 0;
                }
                // sin texto y sin elección previa: nada resaltado (un Enter apurado no elige ninguna base)
            }
        }
        finally
        {
            _list.EndUpdate();
        }

        _count.Text = _filtered.Count == 0
            ? $"Ningún resultado para «{_search.Text.Trim()}»"
            : terms.Length == 0
                ? $"{_all.Count} {ItemNoun}  ·  escribí para filtrar  ·  ↑ ↓ y Enter para elegir"
                : $"{_filtered.Count} de {_all.Count} {ItemNoun}  ·  ↑ ↓ y Enter para elegir";
    }

    private void DrawListItem(object? sender, DrawItemEventArgs e)
    {
        if (_list is null || e.Index < 0 || e.Index >= _list.Items.Count)
            return;

        var item = (DatabasePickerItem)_list.Items[e.Index];
        var g = e.Graphics;
        var r = e.Bounds;
        var active = (e.State & DrawItemState.Selected) != 0;

        using (var bg = new SolidBrush(active ? UiTheme.PrimarySoft : UiTheme.Surface))
            g.FillRectangle(bg, r);
        if (active)
        {
            using var stripe = new SolidBrush(UiTheme.Primary);
            g.FillRectangle(stripe, r.X, r.Y, UiTheme.Scale(this, 3), r.Height);
        }

        var padX = UiTheme.Scale(this, 14);
        var chipW = 0;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (item.Tag.Length > 0)
        {
            chipW = TypeChip.Measure(this, g, item.Tag);
        }

        var chipX = r.Right - chipW - UiTheme.Scale(this, 12);
        if (chipW > 0)
            DrawChip(g, item, chipX, r.Y + UiTheme.Scale(this, 14), enabled: true);

        var textRight = (chipW > 0 ? chipX : r.Right) - UiTheme.Scale(this, 10);
        var titleFont = UiTheme.UiFont(10f, FontStyle.Bold);
        var titleRect = new Rectangle(r.X + padX, r.Y + UiTheme.Scale(this, 5), textRight - r.X - padX, UiTheme.Scale(this, 20));
        TextRenderer.DrawText(g, item.Title, titleFont, titleRect, UiTheme.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

        var sub = item.ShowPhysical ? item.Physical : (item.Tag.Length > 0 ? item.TypeText : "");
        if (!string.IsNullOrEmpty(sub))
        {
            var subRect = new Rectangle(r.X + padX, r.Y + UiTheme.Scale(this, 24), r.Width - padX * 2, UiTheme.Scale(this, 16));
            TextRenderer.DrawText(g, sub, UiTheme.UiFont(8.75f), subRect, UiTheme.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        using var sep = new Pen(Color.FromArgb(238, 238, 238));
        g.DrawLine(sep, r.X + padX, r.Bottom - 1, r.Right - padX, r.Bottom - 1);
    }

    /// <summary>Minúsculas y sin tildes, para que «gestion» encuentre «Gestión».</summary>
    internal static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "";
        var formD = text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(formD.Length);
        foreach (var c in formD)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _drop?.Dispose();
        base.Dispose(disposing);
    }
}
