using System.Runtime.InteropServices;

namespace SBBackup.Ui;

/// <summary>
/// TextBox multilínea que avisa cuando cambia lo visible (scroll, edición, cursor), para poder
/// dibujar al costado la numeración de líneas. Sigue siendo un TextBox común para el resto del código.
/// </summary>
internal sealed class SqlTextBox : TextBox
{
    private const int WM_PAINT = 0x000F;
    private const int WM_VSCROLL = 0x0115;
    private const int WM_MOUSEWHEEL = 0x020A;
    private const int EM_GETFIRSTVISIBLELINE = 0x00CE;

    [DllImport("user32.dll")]
    private static extern int SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

    private int _lastFirstLine = -1;

    /// <summary>Cambió el scroll, el texto o la posición del cursor.</summary>
    public event EventHandler? ViewChanged;

    public int FirstVisibleLine => IsHandleCreated ? SendMessage(Handle, EM_GETFIRSTVISIBLELINE, 0, 0) : 0;

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);

        if (m.Msg is WM_VSCROLL or WM_MOUSEWHEEL)
        {
            ViewChanged?.Invoke(this, EventArgs.Empty);
        }
        else if (m.Msg == WM_PAINT)
        {
            // el scroll por teclado/arrastre no manda mensajes propios: se detecta al pintar
            var first = FirstVisibleLine;
            if (first != _lastFirstLine)
            {
                _lastFirstLine = first;
                ViewChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>Columna con los números de línea, alineada con un <see cref="SqlTextBox"/> (sin ajuste de línea).</summary>
internal sealed class LineNumberGutter : Control
{
    private readonly SqlTextBox _box;

    public LineNumberGutter(SqlTextBox box)
    {
        _box = box;
        SetStyle(
            ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint | ControlStyles.ResizeRedraw,
            true);
        BackColor = Color.FromArgb(247, 247, 247);
        _box.ViewChanged += (_, _) => Invalidate();
        _box.FontChanged += (_, _) => Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        using (var sep = new Pen(Color.FromArgb(225, 225, 225)))
            g.DrawLine(sep, Width - 1, 0, Width - 1, Height);

        if (!_box.IsHandleCreated)
            return;

        var totalLines = _box.TextLength == 0 ? 1 : _box.GetLineFromCharIndex(_box.TextLength) + 1;
        var caretLine = _box.GetLineFromCharIndex(_box.SelectionStart);
        var first = _box.FirstVisibleLine;
        var font = _box.Font;
        var lineH = Math.Max(1, TextRenderer.MeasureText("Ag", font, Size.Empty, TextFormatFlags.NoPadding).Height);

        for (var line = first; line < totalLines; line++)
        {
            int y;
            try
            {
                var idx = _box.GetFirstCharIndexFromLine(line);
                if (idx < 0)
                    break;
                y = _box.GetPositionFromCharIndex(idx).Y;
            }
            catch
            {
                break;
            }

            if (y > Height)
                break;
            if (y + lineH < 0)
                continue;

            var isCaret = line == caretLine;
            TextRenderer.DrawText(
                g,
                (line + 1).ToString(),
                font,
                new Rectangle(0, y, Width - UiTheme.Scale(this, 8), lineH),
                isCaret ? UiTheme.PrimaryDark : Color.FromArgb(160, 160, 160),
                TextFormatFlags.Right | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        }
    }

    /// <summary>Ancho necesario según la cantidad de dígitos de la última línea.</summary>
    public int DesiredWidth()
    {
        var total = _box.TextLength == 0 ? 1 : _box.GetLineFromCharIndex(_box.TextLength) + 1;
        var digits = Math.Max(2, total.ToString().Length);
        var charW = TextRenderer.MeasureText("0", _box.Font, Size.Empty, TextFormatFlags.NoPadding).Width;
        return charW * digits + UiTheme.Scale(this, 20);
    }
}
