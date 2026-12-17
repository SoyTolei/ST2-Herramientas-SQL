using SBBackup.Services;
using Xunit;

namespace SBBackup.Tests;

public class EjeExerciseLinkServiceTests
{
    private static EjeExerciseLinkService.EjeRow Row(string emp, string nro, string descrip, string? codigo = null)
    {
        return new EjeExerciseLinkService.EjeRow
        {
            EmpCode = emp,
            EjeNroeje = nro,
            EjeCodigo = codigo,
            Descrip = descrip
        };
    }

    [Fact]
    public void FACI0031_resuelve_ejercicio_31_y_no_el_3()
    {
        // Regresión: se parseaba FACI003 + "1" y no encontraba eje_nroeje.
        var rows = new List<EjeExerciseLinkService.EjeRow>
        {
            Row("FACI", "31", "Ejercicio 2023"),
            Row("FACI", "3", "Ejercicio 2005"),
            Row("FACI", "1", "Ejercicio 2003")
        };

        var link = EjeExerciseLinkService.TryResolveLinkForDatabase("FACI0031", rows);

        Assert.NotNull(link);
        Assert.Equal("Ejercicio 2023", link!.Descrip);
        Assert.Equal("FACI", link.EmpCode);
    }

    [Fact]
    public void Igualdad_numerica_0031_es_31()
    {
        var rows = new List<EjeExerciseLinkService.EjeRow> { Row("FACI", "0031", "Ejercicio X") };

        var link = EjeExerciseLinkService.TryResolveLinkForDatabase("FACI0031", rows);

        Assert.Equal("Ejercicio X", link?.Descrip);
    }

    [Fact]
    public void No_mezcla_empresas_con_prefijo_parecido()
    {
        var rows = new List<EjeExerciseLinkService.EjeRow>
        {
            Row("FA", "31", "De otra empresa"),
            Row("FACI", "31", "La correcta")
        };

        var link = EjeExerciseLinkService.TryResolveLinkForDatabase("FACI0031", rows);

        Assert.Equal("La correcta", link?.Descrip);
    }

    [Fact]
    public void Sin_match_devuelve_null_para_que_la_UI_muestre_Ejercicio_N()
    {
        var rows = new List<EjeExerciseLinkService.EjeRow> { Row("FACI", "5", "Otro") };

        Assert.Null(EjeExerciseLinkService.TryResolveLinkForDatabase("FACI0031", rows));
    }

    [Fact]
    public void Empate_conflictivo_no_asigna_nombre()
    {
        var rows = new List<EjeExerciseLinkService.EjeRow>
        {
            Row("FACI", "31", "Uno"),
            Row("FACI", "31", "Dos")
        };

        Assert.Null(EjeExerciseLinkService.TryResolveLinkForDatabase("FACI0031", rows));
    }

    [Fact]
    public void Base_de_copia_resuelve_igual_que_el_original()
    {
        var rows = new List<EjeExerciseLinkService.EjeRow> { Row("FACI", "31", "Ejercicio 2023") };

        var link = EjeExerciseLinkService.TryResolveLinkForDatabase("FACI0031_OLD", rows);

        Assert.Equal("Ejercicio 2023", link?.Descrip);
    }

    [Theory]
    [InlineData("15", "0015", true)]
    [InlineData("0015", "0015", true)]
    [InlineData("150", "0015", false)]   // sin matches parciales
    [InlineData("", "0015", false)]
    [InlineData(null, "0015", false)]
    public void ExerciseNumberMatches(string? field, string suffix, bool expected)
    {
        Assert.Equal(expected, EjeExerciseLinkService.ExerciseNumberMatches(field, suffix));
    }

    [Theory]
    [InlineData("EJERCICIO ECONOMICO NO. 5", "Ejercicio Economico No. 5")]
    [InlineData("  ejercicio   2023 ", "Ejercicio 2023")]
    [InlineData(null, "")]
    [InlineData("", "")]
    public void NormalizeEjeDescrip(string? raw, string expected)
    {
        Assert.Equal(expected, EjeExerciseLinkService.NormalizeEjeDescrip(raw));
    }
}

public class ExerciseDisplayHelperTests
{
    [Theory]
    [InlineData("Ejercicio Económico Nº 7", "FACI0031", 7)]  // gana el nombre mostrado
    [InlineData("Ejercicio 12", "FACI0031", 12)]
    [InlineData(null, "FACI0031", 31)]                       // sin nombre: sale del nombre de la base
    [InlineData("", "PRUEBA0001", 1)]
    [InlineData(null, "base4", 4)]
    [InlineData(null, "FACI0031_OLD", 31)]
    public void ResolveSortNumber(string? gridNombre, string physicalName, int expected)
    {
        Assert.Equal(expected, ExerciseDisplayHelper.ResolveSortNumber(gridNombre, physicalName));
    }

    [Fact]
    public void ResolveSortNumber_sin_numero_devuelve_null()
    {
        Assert.Null(ExerciseDisplayHelper.ResolveSortNumber(null, "manager"));
    }
}
