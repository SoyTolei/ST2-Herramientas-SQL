using SBBackup.Models;
using SBBackup.Ui;
using Xunit;

namespace SBBackup.Tests;

public class DatabasePickerTests
{
    private static DatabasePickerItem Item(string db, string tipo, string nombre = "") =>
        new(new ServerDatabaseRow { PhysicalName = db, GridTipo = tipo, GridNombre = nombre });

    [Theory]
    [InlineData("Gestión", "gestion")]
    [InlineData("  FACI0031 ", "faci0031")]
    [InlineData("Ejercicio Económico Nº 31", "ejercicio economico nº 31")]
    [InlineData("Año", "ano")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Normalize_quita_tildes_y_mayusculas(string? input, string expected)
    {
        Assert.Equal(expected, DatabasePicker.Normalize(input));
    }

    [Theory]
    [InlineData("Manager", "Manager")]
    [InlineData("Gestión", "Gestión")]
    [InlineData("Gestión (PRUEBA)", "Prueba")]
    [InlineData("Gestión (DEF. DERECHOS)", "Def. derechos")]
    [InlineData("Contabilidad General", "Contabilidad")]
    [InlineData("Sueldos y Jornales", "Sueldos")]
    [InlineData("", "")]
    public void Etiqueta_corta_segun_el_tipo(string tipo, string tag)
    {
        Assert.Equal(tag, Item("X0001", tipo).Tag);
    }

    [Fact]
    public void Solo_el_manager_es_manager()
    {
        Assert.True(Item("manager", "Manager").IsManager);
        Assert.False(Item("SBDAFACI", "Gestión").IsManager);
    }

    [Fact]
    public void Busqueda_por_nombre_razon_social_codigo_y_tipo()
    {
        var it = Item("SBDAFACI", "Gestión", "Facilities SA");

        Assert.Contains("facilities", it.SearchText);   // razón social
        Assert.Contains("sbdafaci", it.SearchText);     // base física
        Assert.Contains("gestion", it.SearchText);      // tipo, sin tilde
    }

    [Fact]
    public void El_titulo_cae_a_la_base_fisica_si_no_hay_nombre()
    {
        var it = Item("FACI0031", "Contabilidad General");

        Assert.Equal("FACI0031", it.Title);
        Assert.False(it.ShowPhysical); // no se repite el mismo texto
    }

    [Fact]
    public void Con_nombre_se_muestra_tambien_la_base_fisica()
    {
        var it = Item("FACI0031", "Contabilidad General", "Ejercicio 31");

        Assert.Equal("Ejercicio 31", it.Title);
        Assert.True(it.ShowPhysical);
        Assert.Equal("FACI0031", it.Physical);
    }
}

public class DisplayNameWithCompanyTests
{
    private static ServerDatabaseRow Row(string nombre, string empresa) =>
        new() { PhysicalName = "X", GridNombre = nombre, FriendlyName = empresa };

    [Fact]
    public void Ejercicio_lleva_la_razon_social_por_delante()
    {
        var r = Row("Ejercicio Económico Nº 29", "Facilities SA");

        Assert.Equal("Facilities SA · Ejercicio Económico Nº 29",
            SBBackup.Services.BejermanDatabaseRules.DisplayNameWithCompany(r));
    }

    [Fact]
    public void Gestion_y_sueldos_ya_son_la_razon_social_y_no_se_duplica()
    {
        var r = Row("Facilities SA", "Facilities SA");

        Assert.Equal("Facilities SA", SBBackup.Services.BejermanDatabaseRules.DisplayNameWithCompany(r));
    }

    [Theory]
    [InlineData("", "Facilities SA", "Facilities SA")]
    [InlineData("Ejercicio 31", "", "Ejercicio 31")]
    [InlineData("", "", "")]
    public void Con_datos_faltantes_usa_lo_que_haya(string nombre, string empresa, string expected)
    {
        Assert.Equal(expected,
            SBBackup.Services.BejermanDatabaseRules.DisplayNameWithCompany(Row(nombre, empresa)));
    }

    [Fact]
    public void El_selector_muestra_la_empresa_en_los_ejercicios_y_permite_buscarla()
    {
        var row = new ServerDatabaseRow
        {
            PhysicalName = "FACI0031",
            GridTipo = "Contabilidad General",
            GridNombre = "Ejercicio Económico Nº 31",
            FriendlyName = "Facilities SA"
        };

        var item = new DatabasePickerItem(row);

        Assert.StartsWith("Facilities SA", item.Title);
        Assert.Contains("facilities", item.SearchText);
        Assert.Contains("faci0031", item.SearchText);
    }

    [Fact]
    public void Opcion_generica_de_empresa()
    {
        var item = new DatabasePickerItem("Facilities SA", "FACI", "3 bases", payload: "FACI");

        Assert.Equal("FACI", item.Payload);
        Assert.True(item.ShowPhysical);
        Assert.Contains("faci", item.SearchText);
        Assert.Contains("facilities", item.SearchText);
    }

    [Fact]
    public void Todas_las_empresas_no_muestra_subtitulo()
    {
        var item = new DatabasePickerItem("Todas las empresas", "", "13 bases", payload: null);

        Assert.False(item.ShowPhysical);
        Assert.Null(item.Payload);
    }
}

public class TypeChipTests
{
    [Theory]
    [InlineData("Contabilidad General", "Contabilidad")]
    [InlineData("Gestión (PRUEBA)", "Prueba")]
    [InlineData("Sueldos y Jornales", "Sueldos")]
    [InlineData("", "")]
    public void ShortText(string tipo, string expected) =>
        Assert.Equal(expected, SBBackup.Ui.TypeChip.ShortText(tipo));

    [Fact]
    public void Solo_Manager_es_manager()
    {
        Assert.True(SBBackup.Ui.TypeChip.IsManager("Manager"));
        Assert.False(SBBackup.Ui.TypeChip.IsManager("Gestión"));
    }
}
