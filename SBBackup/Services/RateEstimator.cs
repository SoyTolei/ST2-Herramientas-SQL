namespace SBBackup.Services;

/// <summary>
/// Estima el tiempo restante a partir de la velocidad REAL medida (unidades de trabajo por segundo,
/// p. ej. bytes) en una ventana móvil. Reemplaza la regla de tres «transcurrido × (100−n) / n»,
/// que se equivoca siempre que las etapas duran distinto.
///
/// Es una clase pura (el reloj lo da quien llama), así se puede probar sin UI ni tiempo real.
/// </summary>
internal sealed class RateEstimator
{
    /// <summary>Ventana de muestras usada para medir la velocidad.</summary>
    public const double WindowSeconds = 60;

    /// <summary>Mínimo de tiempo medido antes de mostrar una estimación.</summary>
    public const double MinSpanSeconds = 8;

    /// <summary>Mínimo de avance (fracción del total) antes de mostrar una estimación.</summary>
    public const double MinFraction = 0.02;

    private readonly List<(double T, double Done)> _samples = [];

    /// <summary>Registra el avance acumulado (monótono) en el instante <paramref name="elapsedSeconds"/>.</summary>
    public void Report(double elapsedSeconds, double done)
    {
        if (_samples.Count > 0)
        {
            var last = _samples[^1];
            if (done < last.Done)
                return; // el trabajo hecho nunca retrocede
            if (elapsedSeconds < last.T)
                elapsedSeconds = last.T;
        }

        _samples.Add((elapsedSeconds, done));
        Trim(elapsedSeconds);
    }

    public void Reset() => _samples.Clear();

    /// <summary>
    /// Devuelve el tiempo restante estimado, o false si todavía no hay datos fiables
    /// (poco tiempo medido, poco avance, o sin progreso en la ventana).
    /// </summary>
    /// <param name="nowSeconds">Instante actual (puede ser posterior a la última muestra).</param>
    public bool TryEstimate(double nowSeconds, double total, out TimeSpan remaining)
    {
        remaining = TimeSpan.Zero;
        if (_samples.Count < 2 || total <= 0)
            return false;

        var latest = _samples[^1];
        if (latest.Done / total < MinFraction)
            return false;

        if (latest.Done >= total)
        {
            remaining = TimeSpan.Zero;
            return true;
        }

        Trim(nowSeconds);

        var first = _samples[0];
        var span = nowSeconds - first.T;
        if (span < MinSpanSeconds)
            return false;

        // La ventana termina «ahora»: si el progreso se frena, la velocidad cae y la estimación sube.
        var progressed = latest.Done - first.Done;
        if (progressed <= 0)
            return false;

        var rate = progressed / span;
        var seconds = (total - latest.Done) / rate;
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0)
            return false;

        remaining = TimeSpan.FromSeconds(seconds);
        return true;
    }

    private void Trim(double nowSeconds)
    {
        // Quita las muestras más viejas que la ventana (la velocidad que importa es la RECIENTE),
        // pero deja siempre al menos 2 para poder medir.
        while (_samples.Count > 2 && nowSeconds - _samples[0].T > WindowSeconds)
            _samples.RemoveAt(0);
    }
}

/// <summary>Formato de tiempos para mostrar en la UI.</summary>
internal static class ProgressText
{
    /// <summary>Tiempo transcurrido, p. ej. «1 min 05 seg».</summary>
    public static string FormatElapsed(TimeSpan t)
    {
        if (t.TotalHours >= 1)
            return $"{(int)t.TotalHours} h {t.Minutes:00} min";
        if (t.TotalMinutes >= 1)
            return $"{(int)t.TotalMinutes} min {t.Seconds:00} seg";
        return $"{Math.Max(0, (int)t.TotalSeconds)} seg";
    }

    /// <summary>
    /// Tiempo restante redondeado a algo que no aparente una precisión falsa:
    /// «menos de 10 seg», «~40 seg», «~3 min», «~1 h 20 min».
    /// </summary>
    public static string FormatRemaining(TimeSpan t)
    {
        var s = t.TotalSeconds;
        if (s < 10)
            return "menos de 10 seg";
        if (s < 60)
            return $"~{(int)(Math.Round(s / 5) * 5)} seg";
        if (s < 90 * 60)
        {
            var minutes = (int)Math.Ceiling(s / 60);
            return $"~{minutes} min";
        }

        var totalMin = (int)(Math.Round(s / 60 / 5) * 5);
        return $"~{totalMin / 60} h {totalMin % 60:00} min";
    }

    /// <summary>Tamaño legible: «950 KB», «12,4 MB», «1,3 GB».</summary>
    public static string FormatBytes(double bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var size = Math.Max(0, bytes);
        var u = 0;
        while (size >= 1024 && u < units.Length - 1)
        {
            size /= 1024;
            u++;
        }

        return u <= 1 ? $"{size:0} {units[u]}" : $"{size:0.#} {units[u]}";
    }
}
