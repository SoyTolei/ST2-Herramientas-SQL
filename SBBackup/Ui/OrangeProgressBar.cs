using System.Drawing.Drawing2D;

namespace SBBackup.Ui;

/// <summary>
/// Barra de progreso dibujada a mano en la paleta naranja de la app.
///  - Determinada: el relleno se acerca al valor real con una animación suave (sin saltos).
///  - <see cref="Active"/>: un brillo recorre el relleno; así se nota que el proceso sigue vivo
///    aunque el % real avance a tirones (SQL informa de a 5–10 %).
///  - <see cref="Marquee"/>: modo indeterminado, para fases sin % real (preparar, ajustes finales).
/// </summary>
internal sealed class OrangeProgressBar : Control
{
    private int _value;
    private int _maxBarHeight;
    private bool _marquee;
    private bool _active;
    private bool _completed;
    private double _marqueeOffset;
    private double _shown;      // valor dibujado (se acerca a _value)
    private double _shimmer;    // 0..1.4 posición del brillo
    private System.Windows.Forms.Timer? _timer;

    public int Minimum { get; set; }
    public int Maximum { get; set; } = 100;

    /// <summary>
    /// Modo indeterminado: para fases sin un % real, muestra un segmento animado en loop
    /// en vez de un valor que no sería cierto.
    /// </summary>
    public bool Marquee
    {
        get => _marquee;
        set
        {
            if (_marquee == value)
                return;
            _marquee = value;
            if (!_marquee)
                _marqueeOffset = 0;
            UpdateTimer();
            Invalidate();
        }
    }

    /// <summary>True mientras hay un proceso corriendo: anima un brillo sobre el relleno.</summary>
    public bool Active
    {
        get => _active;
        set
        {
            if (_active == value)
                return;
            _active = value;
            if (_active)
                _completed = false;
            UpdateTimer();
            Invalidate();
        }
    }

    /// <summary>Terminó bien: deja de animar el brillo y queda el relleno pleno.</summary>
    public bool Completed
    {
        get => _completed;
        set
        {
            if (_completed == value)
                return;
            _completed = value;
            Invalidate();
        }
    }

    /// <summary>Limita la altura al dibujar la barra (0 = sin límite).</summary>
    public int MaxBarHeight
    {
        get => _maxBarHeight;
        set
        {
            _maxBarHeight = Math.Max(0, value);
            if (_maxBarHeight > 0 && Height > _maxBarHeight)
                Height = _maxBarHeight;
        }
    }

    public int Value
    {
        get => _value;
        set
        {
            var clamped = Math.Clamp(value, Minimum, Maximum);
            if (clamped == _value)
                return;

            // Al volver a 0 (nueva operación) no animamos el retroceso.
            if (clamped < _value)
                _shown = clamped;

            _value = clamped;
            UpdateTimer();
            Invalidate();
        }
    }

    public OrangeProgressBar()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.UserPaint
            | ControlStyles.ResizeRedraw
            | ControlStyles.SupportsTransparentBackColor,
            true);
        DoubleBuffered = true;
        BackColor = Color.Transparent;
    }

    private bool NeedsAnimation =>
        _marquee || _active || Math.Abs(_shown - _value) > 0.05;

    private void UpdateTimer()
    {
        if (IsDisposed)
            return;

        if (NeedsAnimation)
        {
            _timer ??= new System.Windows.Forms.Timer { Interval = 30 };
            _timer.Tick -= OnTick;
            _timer.Tick += OnTick;
            if (!_timer.Enabled)
                _timer.Start();
        }
        else
        {
            _timer?.Stop();
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (_marquee)
        {
            _marqueeOffset += 0.02;
            if (_marqueeOffset > 1.4)
                _marqueeOffset = -0.4;
        }

        if (_active && !_marquee)
        {
            _shimmer += 0.018;
            if (_shimmer > 1.5)
                _shimmer = -0.3;
        }

        var diff = _value - _shown;
        if (Math.Abs(diff) > 0.05)
            _shown += diff * 0.18; // suavizado: cierra el 18 % de la distancia por cuadro
        else
            _shown = _value;

        Invalidate();
        if (!NeedsAnimation)
            _timer?.Stop();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _timer?.Dispose();
        base.Dispose(disposing);
    }

    protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified)
    {
        if (_maxBarHeight > 0 && (specified & BoundsSpecified.Height) != 0)
            height = Math.Min(height, _maxBarHeight);
        base.SetBoundsCore(x, y, width, height, specified);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        if (rect.Width <= 2 || rect.Height <= 2)
            return;

        var radius = Math.Min(10, rect.Height / 2);

        using var track = UiTheme.RoundedRectangle(rect, radius);
        using (var bg = new SolidBrush(UiTheme.PrimarySoft))
            g.FillPath(bg, track);

        if (_marquee)
        {
            var chunkWidth = Math.Max(24, rect.Width / 3);
            var chunkX = rect.X + (int)Math.Round(_marqueeOffset * rect.Width);
            var chunkRect = new Rectangle(chunkX, rect.Y, chunkWidth, rect.Height);
            using var grad = new LinearGradientBrush(
                new Rectangle(chunkRect.X - 1, chunkRect.Y, chunkRect.Width + 2, chunkRect.Height),
                UiTheme.PrimarySoft, UiTheme.Primary, LinearGradientMode.Horizontal);
            var state = g.Save();
            g.SetClip(track);
            g.FillRectangle(grad, chunkRect);
            g.Restore(state);
        }
        else
        {
            var range = Math.Max(1, Maximum - Minimum);
            var fraction = Math.Clamp((_shown - Minimum) / range, 0, 1);
            var fillWidth = (int)Math.Round(rect.Width * fraction);

            if (fillWidth > 2)
            {
                var fillRect = new Rectangle(rect.X, rect.Y, fillWidth, rect.Height);
                var state = g.Save();
                g.SetClip(track);

                using (var grad = new LinearGradientBrush(
                           fillRect, UiTheme.Primary, UiTheme.PrimaryDark, LinearGradientMode.Horizontal))
                    g.FillRectangle(grad, fillRect);

                // Brillo que recorre SOLO el tramo ya relleno: indica que el proceso sigue trabajando.
                if (_active && !_completed && fillWidth > 24)
                {
                    var bandW = Math.Max(30, fillWidth / 4);
                    var bandX = fillRect.X + (int)Math.Round(_shimmer * fillWidth) - bandW / 2;
                    var band = new Rectangle(bandX, fillRect.Y, bandW, fillRect.Height);
                    using var shine = new LinearGradientBrush(
                        new Rectangle(band.X - 1, band.Y, band.Width + 2, band.Height),
                        Color.FromArgb(0, 255, 255, 255), Color.FromArgb(90, 255, 255, 255),
                        LinearGradientMode.Horizontal)
                    {
                        // sube y baja: transparente → blanco → transparente
                        Blend = new Blend
                        {
                            Positions = [0f, 0.5f, 1f],
                            Factors = [0f, 1f, 0f]
                        }
                    };
                    g.SetClip(fillRect, CombineMode.Intersect);
                    g.FillRectangle(shine, band);
                }

                g.Restore(state);
            }
        }

        using var pen = new Pen(UiTheme.Border, 1f);
        g.DrawPath(pen, track);
    }
}
