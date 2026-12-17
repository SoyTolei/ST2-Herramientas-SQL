using System.Drawing.Drawing2D;

namespace SBBackup.Ui;

/// <summary>Fila navegable dentro de una tarjeta (título + subtítulo opcional + chevron).</summary>
internal sealed class NavRowControl : Control
{
    private bool _hover;

    public string Title { get; set; } = "";
    public string? Subtitle { get; set; }

    public event EventHandler? RowClick;

    public NavRowControl()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw | ControlStyles.UserPaint,
            true);
        Height = 44;
        MinimumSize = new Size(0, 44);
        Cursor = Cursors.Hand;
        TabStop = true;
        AccessibleRole = AccessibleRole.PushButton;
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        Invalidate();
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        RowClick?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Enter or Keys.Space)
        {
            RowClick?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var parentBg = Parent?.BackColor ?? UiTheme.Surface;
        using (var clear = new SolidBrush(parentBg))
            g.FillRectangle(clear, ClientRectangle);

        var padX = UiTheme.Scale(this, 4);
        var padY = UiTheme.Scale(this, 2);
        var rect = new Rectangle(padX, padY, Width - padX * 2 - 1, Height - padY * 2 - 1);
        if (rect.Width > 8 && rect.Height > 8)
        {
            var sharp = UiTheme.UseSharpRects(this);
            UiTheme.ConfigureCrispGraphics(g, this, curves: !sharp);
            using var fill = new SolidBrush(_hover ? UiTheme.PrimarySoft : Color.FromArgb(250, 251, 252));
            if (sharp)
            {
                g.FillRectangle(fill, rect);
                if (_hover)
                {
                    using var pen = new Pen(UiTheme.Primary, UiTheme.BorderWidth(this));
                    g.DrawRectangle(pen, rect);
                }
            }
            else
            {
                using var path = UiTheme.RoundedRectangle(rect, UiTheme.ScaledCornerRadius(this, 8));
                g.FillPath(fill, path);
                if (_hover)
                {
                    using var pen = new Pen(UiTheme.Primary, UiTheme.BorderWidth(this));
                    g.DrawPath(pen, path);
                }
            }
        }

        var textLeft = UiTheme.Scale(this, 16);
        var textRight = UiTheme.Scale(this, 40);
        var hasSubtitle = !string.IsNullOrWhiteSpace(Subtitle);

        // El bloque título + subtítulo va centrado en vertical: la fila se estira según el alto de la
        // ventana y, pegado arriba, quedaba un hueco vacío debajo.
        var titleH = UiTheme.Scale(this, 22);
        var subH = UiTheme.Scale(this, 18);
        var overlap = UiTheme.Scale(this, 2);
        var blockH = hasSubtitle ? titleH + subH - overlap : titleH;
        var blockTop = Math.Max(0, (Height - blockH) / 2);

        var titleRect = new Rectangle(textLeft, blockTop, Width - textRight, titleH);
        TextRenderer.DrawText(g, Title, UiTheme.UiFont(10.25f, FontStyle.Bold), titleRect,
            UiTheme.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

        if (hasSubtitle)
        {
            var subRect = new Rectangle(textLeft, blockTop + titleH - overlap, Width - textRight, subH);
            TextRenderer.DrawText(g, Subtitle, UiTheme.UiFont(8.75f), subRect,
                UiTheme.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        var chevronRect = new Rectangle(Width - UiTheme.Scale(this, 28), 0, UiTheme.Scale(this, 24), Height);
        TextRenderer.DrawText(g, "›", UiTheme.UiFont(14f, FontStyle.Bold), chevronRect,
            _hover ? UiTheme.PrimaryDark : UiTheme.TextMuted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}
