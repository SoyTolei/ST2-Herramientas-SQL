using SBBackup.Models;
using SBBackup.Services;
using Xunit;

namespace SBBackup.Tests;

/// <summary>
/// Clasificación Tipo / Nombre de la grilla. Regresión: bases SJ… o SBDA… que terminan en
/// 4 dígitos aparecían como "Contabilidad General".
/// </summary>
public class BejermanDatabaseClassificationTests
{
    private const string Manager = "manager";

    private static ServerDatabaseRow Classify(string name, bool linked = false)
    {
        var row = new ServerDatabaseRow { PhysicalName = name, IsSbdaLinkedExercise = linked };
        var rows = new List<ServerDatabaseRow> { row };
        var eje = new EjeExerciseLinkService.EjeCatalog(
            new Dictionary<string, string>(),
            new List<EjeExerciseLinkService.EjeRow>(),
            null);

        BejermanDatabaseRules.AssignBaseKindLabels(rows, Manager);
        BejermanDatabaseRules.ApplyGridDisplayColumns(rows, Manager, eje);
        return row;
    }

    [Theory]
    [InlineData("FACI0031")]
    [InlineData("PRUEBA0001")]
    [InlineData("FACI0031_OLD")]
    [InlineData("base7")]
    public void Ejercicios_son_Contabilidad_General(string name)
    {
        var row = Classify(name);
        Assert.Equal("Contabilidad General", row.GridTipo);
        Assert.Equal("Ejercicio Contable", row.ProductLine);
    }

    [Theory]
    [InlineData("SJEMPR0001")]
    [InlineData("sj0001")]
    [InlineData("SJ2024")]
    public void Sueldos_terminados_en_4_digitos_NO_son_Contabilidad(string name)
    {
        var row = Classify(name);
        Assert.Equal("Sueldos y Jornales", row.GridTipo);
        Assert.Equal("SJ", row.ProductLine);
        Assert.Null(row.ExerciseSortOrder);
    }

    [Theory]
    [InlineData("SBDAEMPRESA2023", "Gestión")]
    [InlineData("SBDPEMPRESA2023", "Gestión (PRUEBA)")]
    [InlineData("SBDAFACI", "Gestión")]
    [InlineData("SBDAMODE01___", "Gestión (DEF. DERECHOS)")]
    public void Gestion_terminada_en_4_digitos_NO_es_Contabilidad(string name, string tipo)
    {
        var row = Classify(name);
        Assert.Equal(tipo, row.GridTipo);
        Assert.NotEqual("Ejercicio Contable", row.ProductLine);
    }

    [Fact]
    public void Ejercicio_vinculado_a_SBDA_gana_aunque_el_nombre_empiece_con_SJ_o_SBDA()
    {
        // El linker SBDA marca la base de ejercicio explícitamente: esa decisión manda.
        var row = Classify("SJFACI0001", linked: true);
        Assert.Equal("Contabilidad General", row.GridTipo);
    }

    [Fact]
    public void Manager_es_Manager()
    {
        Assert.Equal("Manager", Classify("manager").GridTipo);
    }

    [Fact]
    public void Ejercicio_sin_nombre_en_EJE_muestra_Ejercicio_N()
    {
        Assert.Equal("Ejercicio 31", Classify("FACI0031").GridNombre);
    }

    [Fact]
    public void Gestion_y_Sueldos_no_muestran_Ejercicio_N()
    {
        Assert.DoesNotContain("Ejercicio", Classify("SJEMPR0001").GridNombre);
        Assert.DoesNotContain("Ejercicio", Classify("SBDAEMPRESA2023").GridNombre);
    }
}
