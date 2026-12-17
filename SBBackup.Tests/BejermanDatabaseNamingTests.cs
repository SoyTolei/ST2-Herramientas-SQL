using SBBackup.Services;
using Xunit;

namespace SBBackup.Tests;

public class BejermanDatabaseNamingTests
{
    [Theory]
    [InlineData("FACI0031", "FACI", "0031")]      // bug histórico: antes daba FACI003 + 1
    [InlineData("PRUEBA0001", "PRUEBA", "0001")]
    [InlineData("faci0031", "faci", "0031")]
    [InlineData("  FACI0031  ", "FACI", "0031")]
    [InlineData("SBDA2FACI0031", "SBDA2FACI", "0031")] // dígitos dentro del prefijo
    [InlineData("MI_EMP0007", "MI_EMP", "0007")]
    [InlineData("FACI00031", "FACI", "00031")]     // 5 dígitos: sin 4 exactos, cae a "cualquier cantidad"
    [InlineData("FACI31", "FACI", "31")]           // pocos dígitos
    public void TryParse_separa_prefijo_y_ejercicio(string name, string prefix, string digits)
    {
        Assert.True(BejermanDatabaseNaming.TryParse(name, out var p, out var d));
        Assert.Equal(prefix, p);
        Assert.Equal(digits, d);
    }

    [Theory]
    [InlineData("FACI0031_OLD", "FACI", "0031")]
    [InlineData("FACI0031_old", "FACI", "0031")]
    [InlineData("FACI0031-bak", "FACI", "0031")]
    [InlineData("FACI0031 copia", "FACI", "0031")]
    [InlineData("FACI0031_COPIA_2", "FACI", "0031")]
    [InlineData("ABC0031_V2024", "ABC", "0031")]   // se toma la primera corrida de dígitos
    public void TryParse_tolera_sufijo_de_copia(string name, string prefix, string digits)
    {
        Assert.True(BejermanDatabaseNaming.TryParse(name, out var p, out var d));
        Assert.Equal(prefix, p);
        Assert.Equal(digits, d);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("manager")]
    [InlineData("SBDAFACI")]          // gestión: sin dígitos
    [InlineData("0031")]              // sin prefijo
    [InlineData("SBDAMODE01___")]     // DEF. DERECHOS: no es ejercicio
    public void TryParse_rechaza_lo_que_no_es_ejercicio(string name)
    {
        Assert.False(BejermanDatabaseNaming.TryParse(name, out _, out _));
    }

    [Fact]
    public void TryParse_null_no_explota()
    {
        Assert.False(BejermanDatabaseNaming.TryParse(null, out _, out _));
        Assert.False(BejermanDatabaseNaming.LooksLikeExerciseName(null));
        Assert.False(BejermanDatabaseNaming.TryGetFourDigitNumber(null, out _));
    }

    [Theory]
    [InlineData("FACI0031", true)]
    [InlineData("PRUEBA0001", true)]
    [InlineData("FACI00031", true)]       // histórico \d{4}$
    [InlineData("0031", true)]            // histórico \d{4}$
    [InlineData("FACI0031_OLD", true)]    // nuevo: copia
    [InlineData("FACI31", false)]
    [InlineData("manager", false)]
    [InlineData("SBDAFACI", false)]
    [InlineData("SBDAMODE01___", false)]
    [InlineData("base12", false)]         // base\d+ se maneja con su propia regla
    public void LooksLikeExerciseName(string name, bool expected)
    {
        Assert.Equal(expected, BejermanDatabaseNaming.LooksLikeExerciseName(name));
    }

    [Theory]
    [InlineData("FACI0031", 31)]
    [InlineData("PRUEBA0001", 1)]
    [InlineData("FACI0031_OLD", 31)]
    [InlineData("FACI00031", 31)]         // últimos 4 dígitos, como antes
    [InlineData("0031", 31)]
    public void TryGetFourDigitNumber_ok(string name, int expected)
    {
        Assert.True(BejermanDatabaseNaming.TryGetFourDigitNumber(name, out var n));
        Assert.Equal(expected, n);
    }

    [Theory]
    [InlineData("manager")]
    [InlineData("FACI31")]
    [InlineData("SBDAMODE01___")]
    public void TryGetFourDigitNumber_sin_numero(string name)
    {
        Assert.False(BejermanDatabaseNaming.TryGetFourDigitNumber(name, out _));
    }
}
