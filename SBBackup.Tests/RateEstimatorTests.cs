using SBBackup.Services;
using Xunit;

namespace SBBackup.Tests;

public class RateEstimatorTests
{
    [Fact]
    public void Sin_datos_no_estima()
    {
        var e = new RateEstimator();
        Assert.False(e.TryEstimate(10, 100, out _));
    }

    [Fact]
    public void No_estima_con_poco_tiempo_medido()
    {
        var e = new RateEstimator();
        e.Report(0, 0);
        e.Report(3, 30); // 30 %, pero sólo 3 s de medición: todavía no es fiable
        Assert.False(e.TryEstimate(3, 100, out _));
    }

    [Fact]
    public void No_estima_con_muy_poco_avance()
    {
        var e = new RateEstimator();
        e.Report(0, 0);
        e.Report(20, 1); // 1 % < 2 %
        Assert.False(e.TryEstimate(20, 100, out _));
    }

    [Fact]
    public void Velocidad_constante_da_estimacion_exacta()
    {
        var e = new RateEstimator();
        for (var t = 0; t <= 30; t += 5)
            e.Report(t, t * 2); // 2 unidades por segundo

        // 60 de 200 hechas a t=30 → faltan 140 → 70 s
        Assert.True(e.TryEstimate(30, 200, out var remaining));
        Assert.Equal(70, remaining.TotalSeconds, 1);
    }

    [Fact]
    public void Si_el_progreso_se_frena_la_estimacion_sube()
    {
        var e = new RateEstimator();
        for (var t = 0; t <= 20; t += 5)
            e.Report(t, t * 2);

        Assert.True(e.TryEstimate(20, 200, out var antes));

        // pasan 40 s sin ningún avance nuevo: el ritmo medido cae y el tiempo restante crece
        Assert.True(e.TryEstimate(60, 200, out var despues));
        Assert.True(despues > antes);
    }

    [Fact]
    public void Etapas_de_distinta_duracion_no_engañan_como_la_regla_de_tres()
    {
        // Etapa lenta al principio y rápida después: la regla de tres «transcurrido×(100-n)/n»
        // sobreestima; con velocidad medida en ventana, la estimación sigue al ritmo actual.
        var e = new RateEstimator();
        e.Report(0, 0);
        e.Report(60, 10);                       // 10 unidades en 60 s (lento)
        for (var t = 65; t <= 100; t += 5)
            e.Report(t, 10 + (t - 60) * 4);     // ahora 4 unidades/s (rápido)

        // a t=100: hecho = 10 + 160 = 170 de 200 → faltan 30 a ~4-ish/s (ventana de 60 s)
        Assert.True(e.TryEstimate(100, 200, out var remaining));
        var reglaDeTres = 100.0 * (200 - 170) / 170; // ≈ 17,6 s con el método viejo
        Assert.InRange(remaining.TotalSeconds, 1, 30);
        Assert.NotEqual(reglaDeTres, remaining.TotalSeconds, 1);
    }

    [Fact]
    public void Trabajo_completo_da_cero()
    {
        var e = new RateEstimator();
        e.Report(0, 0);
        e.Report(10, 100);
        Assert.True(e.TryEstimate(10, 100, out var r));
        Assert.Equal(TimeSpan.Zero, r);
    }

    [Fact]
    public void El_avance_nunca_retrocede()
    {
        var e = new RateEstimator();
        e.Report(0, 0);
        e.Report(10, 50);
        e.Report(12, 20); // valor menor: se ignora
        Assert.True(e.TryEstimate(12, 100, out var r));
        Assert.True(r.TotalSeconds >= 0);
    }

    [Fact]
    public void Reset_borra_el_historial()
    {
        var e = new RateEstimator();
        e.Report(0, 0);
        e.Report(20, 50);
        e.Reset();
        Assert.False(e.TryEstimate(20, 100, out _));
    }
}

public class ProgressTextTests
{
    [Theory]
    [InlineData(5, "menos de 10 seg")]
    [InlineData(37, "~35 seg")]
    [InlineData(59, "~60 seg")]
    [InlineData(61, "~2 min")]
    [InlineData(180, "~3 min")]
    [InlineData(181, "~4 min")]
    [InlineData(3 * 3600 + 120, "~3 h 00 min")]
    public void FormatRemaining(double seconds, string expected)
    {
        Assert.Equal(expected, ProgressText.FormatRemaining(TimeSpan.FromSeconds(seconds)));
    }

    [Theory]
    [InlineData(4, "4 seg")]
    [InlineData(65, "1 min 05 seg")]
    [InlineData(3725, "1 h 02 min")]
    public void FormatElapsed(double seconds, string expected)
    {
        Assert.Equal(expected, ProgressText.FormatElapsed(TimeSpan.FromSeconds(seconds)));
    }

    [Theory]
    [InlineData(512, "512 B")]
    [InlineData(2048, "2 KB")]
    [InlineData(5.5 * 1024 * 1024, "5,5 MB")]
    [InlineData(1.5 * 1024 * 1024 * 1024, "1,5 GB")]
    public void FormatBytes(double bytes, string expected)
    {
        // la cultura de la máquina decide la coma: normalizamos para comparar
        Assert.Equal(expected.Replace(',', '.'), ProgressText.FormatBytes(bytes).Replace(',', '.'));
    }
}
