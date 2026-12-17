using System.Diagnostics;
using SBBackup.Services;

namespace SBBackup.Ui;

/// <summary>
/// Maneja la barra + texto de progreso de una operación larga (backup, restore) de forma FIABLE:
///  - El % sale del trabajo real hecho / total (bytes), no de «pasos» a partes iguales.
///  - El tiempo restante se mide con la velocidad real reciente y se refresca cada segundo
///    (también cuando SQL no informa nada por un rato); si todavía no hay datos fiables dice
///    «calculando…» en vez de inventar un número.
///  - Las fases sin % real pasan la barra a modo indeterminado.
///  - El tiempo transcurrido se puede pausar (p. ej. mientras el usuario lee una confirmación).
/// Se usa siempre desde el hilo de la UI.
/// </summary>
internal sealed class ProgressSession : IDisposable
{
    private readonly OrangeProgressBar _bar;
    private readonly Label _percentLabel;
    private readonly Label _statusLabel;
    private readonly System.Windows.Forms.Timer _tick = new() { Interval = 1000 };
    private readonly Stopwatch _clock = new();
    private readonly RateEstimator _rate = new();

    private string? _stageKey;
    private string _title = "";
    private string _detail = "";
    private double _done;
    private double _total;
    private bool _indeterminate = true;
    private bool _running;

    public ProgressSession(OrangeProgressBar bar, Label percentLabel, Label statusLabel)
    {
        _bar = bar;
        _percentLabel = percentLabel;
        _statusLabel = statusLabel;
        _tick.Tick += (_, _) => Render();
    }

    public bool IsRunning => _running;
    public TimeSpan Elapsed => _clock.Elapsed;

    /// <summary>Arranca una operación nueva: reloj en cero, barra indeterminada hasta tener datos.</summary>
    public void Begin(string status)
    {
        _rate.Reset();
        _clock.Restart();
        _stageKey = null;
        _title = status;
        _detail = "";
        _done = 0;
        _total = 0;
        _indeterminate = true;
        _running = true;

        _bar.Completed = false;
        _bar.Value = 0;
        _bar.Marquee = true;
        _bar.Active = true;
        _tick.Start();
        Render();
    }

    /// <summary>Pausa el reloj (el tiempo de espera del usuario no cuenta como trabajo).</summary>
    public void Pause()
    {
        _clock.Stop();
        _tick.Stop();
    }

    public void Resume()
    {
        if (!_running)
            return;
        _clock.Start();
        _tick.Start();
        Render();
    }

    /// <param name="stageKey">Identifica la etapa; al cambiar se reinicia la medición de velocidad.</param>
    /// <param name="done">Trabajo hecho de esta etapa (bytes).</param>
    /// <param name="total">Trabajo total de esta etapa (bytes).</param>
    public void Update(string stageKey, string title, string detail, double done, double total, bool indeterminate)
    {
        if (!_running)
            return;

        if (!string.Equals(stageKey, _stageKey, StringComparison.Ordinal))
        {
            _stageKey = stageKey;
            _rate.Reset();
            _bar.Value = 0;
        }

        _title = title;
        _detail = detail;
        _total = Math.Max(0, total);
        _done = Math.Clamp(done, 0, _total <= 0 ? done : _total);
        _indeterminate = indeterminate || _total <= 0;

        if (!_indeterminate)
            _rate.Report(_clock.Elapsed.TotalSeconds, _done);

        ApplyBar();
        Render();
    }

    /// <summary>Terminó bien: barra completa, tiempo total y sin animación.</summary>
    public void Finish(string message)
    {
        _running = false;
        _clock.Stop();
        _tick.Stop();

        _bar.Marquee = false;
        _bar.Active = false;
        _bar.Value = 100;
        _bar.Completed = true;
        _percentLabel.Text = "100 %";
        _statusLabel.Text = $"{message}  ·  ⏱ {ProgressText.FormatElapsed(_clock.Elapsed)}";
    }

    /// <summary>Vuelve al estado de reposo (error, cancelación o nueva pantalla).</summary>
    public void Reset(string idleText = "")
    {
        _running = false;
        _clock.Reset();
        _tick.Stop();
        _rate.Reset();
        _stageKey = null;

        _bar.Marquee = false;
        _bar.Active = false;
        _bar.Completed = false;
        _bar.Value = 0;
        _percentLabel.Text = "0 %";
        _statusLabel.Text = idleText;
    }

    private void ApplyBar()
    {
        if (_indeterminate)
        {
            _bar.Marquee = true;
            _percentLabel.Text = "…";
            return;
        }

        _bar.Marquee = false;
        var pct = Percent();
        _bar.Value = pct;
        _percentLabel.Text = $"{pct} %";
    }

    // Nunca muestra 100 % mientras el trabajo no terminó de verdad.
    private int Percent() =>
        _total <= 0 ? 0 : Math.Min(99, (int)Math.Floor(_done / _total * 100));

    private void Render()
    {
        if (!_running)
            return;

        var text = string.IsNullOrWhiteSpace(_detail) ? _title : $"{_title}  ·  {_detail}";

        if (!_indeterminate && _total > 0)
            text += $"  ·  {ProgressText.FormatBytes(_done)} de {ProgressText.FormatBytes(_total)}";

        text += $"  ·  ⏱ {ProgressText.FormatElapsed(_clock.Elapsed)}";

        if (!_indeterminate && _total > 0 && _done < _total)
        {
            text += _rate.TryEstimate(_clock.Elapsed.TotalSeconds, _total, out var remaining)
                ? $"  ·  quedan {ProgressText.FormatRemaining(remaining)} (estimado)"
                : "  ·  calculando tiempo restante…";
        }

        _statusLabel.Text = text;
    }

    public void Dispose() => _tick.Dispose();
}
