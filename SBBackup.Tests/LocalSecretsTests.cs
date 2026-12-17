using SBBackup.Services;
using Xunit;

namespace SBBackup.Tests;

/// <summary>
/// Los secretos NO están en el código: se leen de un JSON incrustado al compilar. Estas pruebas cubren el
/// parseo (puro, sin depender de si esta PC tiene o no el archivo de secretos) y el script de «Crear usuario BEJERMAN».
/// </summary>
public sealed class LocalSecretsTests
{
    [Fact]
    public void Parse_lee_ambos_campos()
    {
        var v = LocalSecrets.Parse("""{ "sqlPassword": "abc123", "aiApiKey": "gsk_demo" }""");

        Assert.Equal("abc123", v.SqlPassword);
        Assert.Equal("gsk_demo", v.AiApiKey);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("esto no es json")]
    [InlineData("[1,2,3]")]
    [InlineData("\"texto suelto\"")]
    [InlineData("{ \"sqlPassword\": ")]
    public void Parse_es_tolerante_y_devuelve_vacio_si_el_contenido_no_sirve(string? json)
    {
        var v = LocalSecrets.Parse(json);

        Assert.Equal("", v.SqlPassword);
        Assert.Equal("", v.AiApiKey);
    }

    [Fact]
    public void Parse_ignora_campos_desconocidos_y_valores_que_no_son_texto()
    {
        var v = LocalSecrets.Parse("""{ "_ayuda": "x", "sqlPassword": 12345, "aiApiKey": "k", "otro": { "a": 1 } }""");

        Assert.Equal("", v.SqlPassword);
        Assert.Equal("k", v.AiApiKey);
    }

    [Fact]
    public void Parse_no_distingue_mayusculas_y_recorta_espacios()
    {
        var v = LocalSecrets.Parse("""{ "SqlPassword": "  clave  ", "AIAPIKEY": " key " }""");

        Assert.Equal("clave", v.SqlPassword);
        Assert.Equal("key", v.AiApiKey);
    }

    [Fact]
    public void Parse_acepta_comentarios_y_comas_finales()
    {
        var v = LocalSecrets.Parse("""
            {
              // la clave estándar
              "sqlPassword": "p",
              "aiApiKey": "k",
            }
            """);

        Assert.Equal("p", v.SqlPassword);
        Assert.Equal("k", v.AiApiKey);
    }

    [Fact]
    public void Script_crear_usuario_bejerman_usa_la_clave_entre_comillas_y_duplica_comillas_simples()
    {
        var sql = FrequentQueries.BuildCreateBejermanUserScript("a'b");

        Assert.Contains("@passwd = 'a''b',", sql);
        Assert.Contains("sp_addsrvrolemember", sql);
    }

    [Fact]
    public void Script_crear_usuario_bejerman_sin_clave_deja_marcador_que_no_se_puede_ejecutar_tal_cual()
    {
        var sql = FrequentQueries.BuildCreateBejermanUserScript("");

        // Sin comillas a propósito: ejecutarlo sin completar da error de sintaxis en vez de crear un
        // login sysadmin con una clave inventada.
        Assert.Contains("@passwd = <INGRESAR CLAVE>,", sql);
        Assert.DoesNotContain("@passwd = '", sql);
    }
}
