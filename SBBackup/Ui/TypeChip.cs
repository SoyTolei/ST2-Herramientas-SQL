using System.Drawing.Drawing2D;

namespace SBBackup.Ui;

/// <summary>Etiqueta de tipo de base (Manager, Gestión, Contabilidad…) compartida por el selector y las grillas.</summary>
internal static class TypeChip
{
    /// <summary>Texto corto para el tipo que arma <c>BejermanDatabaseRules</c>.</summary>
    public static string ShortText(string? tipo) => (tipo ?? "").Trim() switch
    {
        "Manager" => "Manager",
        "Gestión" => "Gestión",
        "Gestión (PRUEBA)" => "Prueba",
        "Gestión (DEF. DERECHOS)" => "Def. derechos",
        "Contabilidad General" => "Contabilidad",
        "Sueldos y Jornales" => "Sueldos",
        "" => "",
        var other => other
    };

    public static bool IsManager(string? tipo) =>
        string.Equals((tipo ?? "").Trim(), "Manager", StringComparison.OrdinalIgnoreCase);

    /// <summary>Ancho que ocupa la etiqueta con ese texto.</summary>
    public static int Measure(Control owner, Graphics g, string text)
    {
        var font = UiTheme.UiFont(8f, FontStyle.Bold);
        var textW = TextRenderer.MeasureText(g, text, font, Size.Empty,
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
        return textW + UiTheme.Scale(owner, 16);
    }

    /// <summary>Dibuja la etiqueta con su borde izquierdo en <paramref name="x"/>, centrada en <paramref name="centerY"/>.</summary>
    public static int Draw(Control owner, Graphics g, string text, int x, int centerY, bool isManager, bool enabled = true)
    {
        var font = UiTheme.UiFont(8f, FontStyle.Bold);
        var w = Measure(owner, g, text);
        var h = UiTheme.Scale(owner, 18);
        var r = new Rectangle(x, centerY - h / 2, w, h);

        var fill = !enabled ? Color.FromArgb(230, 230, 230)
            : isManager ? UiTheme.Charcoal : Color.FromArgb(236, 236, 236);
        var fg = !enabled ? UiTheme.TextMuted
            : isManager ? Color.White : UiTheme.TextMuted;

        var previous = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = UiTheme.RoundedRectangle(r, h / 2))
        using (var brush = new SolidBrush(fill))
            g.FillPath(brush, path);
        g.SmoothingMode = previous;

        TextRenderer.DrawText(g, text, font, r, fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        return w;
    }
}
