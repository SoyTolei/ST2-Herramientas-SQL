using SBBackup.Services;
using Xunit;

namespace SBBackup.Tests;

public class SqlVersionInfoTests
{
    [Theory]
    [InlineData("8.0.0", "SQL Server 2000")]
    [InlineData("10.0.1600", "SQL Server 2008")]
    [InlineData("10.50.1600", "SQL Server 2008 R2")]
    [InlineData("11.0.7001", "SQL Server 2012")]
    [InlineData("13.0.4001", "SQL Server 2016")]
    [InlineData("15.0.2000", "SQL Server 2019")]
    [InlineData("16.0.1000", "SQL Server 2022")]
    public void ProductName(string version, string expected) =>
        Assert.Equal(expected, SqlVersionInfo.ProductName(Version.Parse(version)));

    [Fact]
    public void Describe_incluye_nombre_y_numero() =>
        Assert.Equal("SQL Server 2022 (16.0.1000)", SqlVersionInfo.Describe(new Version(16, 0, 1000)));

    [Theory]
    [InlineData("16.0.1000", "15.0.2000", true)]    // backup 2022 → servidor 2019: NO
    [InlineData("15.0.2000", "16.0.1000", false)]   // backup 2019 → servidor 2022: sí (se actualiza)
    [InlineData("15.0.2000", "15.0.2000", false)]
    [InlineData("15.0.4300", "15.0.2000", false)]   // mismo SQL, distinto CU: se puede
    [InlineData("10.50.1600", "10.0.1600", true)]   // 2008 R2 → 2008: NO
    [InlineData("10.0.1600", "10.50.1600", false)]
    public void Backup_mas_nuevo_que_el_servidor(string backup, string server, bool expected) =>
        Assert.Equal(expected, SqlVersionInfo.IsBackupNewerThanServer(Version.Parse(backup), Version.Parse(server)));

    [Fact]
    public void Parsea_versiones_del_mensaje_3169_en_ingles()
    {
        const string msg = "The database was backed up on a server running version 16.00.1000. " +
                           "That version is incompatible with this server, which is running version 15.00.2000. " +
                           "Either restore the database on a server that supports the backup, or use a backup that is compatible with this server.";

        Assert.True(SqlVersionInfo.TryParseIncompatibleVersions(msg, out var backup, out var server));
        Assert.Equal(new Version(16, 0, 1000), backup);
        Assert.Equal(new Version(15, 0, 2000), server);
    }

    [Fact]
    public void Parsea_versiones_del_mensaje_3169_en_espanol()
    {
        const string msg = "La base de datos se copió en un servidor que ejecuta la versión 16.00.1000. " +
                           "Esa versión no es compatible con este servidor, que ejecuta la versión 15.00.2000.";

        Assert.True(SqlVersionInfo.TryParseIncompatibleVersions(msg, out var backup, out var server));
        Assert.Equal(16, backup.Major);
        Assert.Equal(15, server.Major);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("mensaje sin versiones")]
    [InlineData("solo una 15.00.2000")]
    public void No_parsea_si_faltan_versiones(string? msg) =>
        Assert.False(SqlVersionInfo.TryParseIncompatibleVersions(msg, out _, out _));
}

public class SqlErrorExplainerTests
{
    private static ErrorExplanation Explain(int number, string message = "")
    {
        Assert.True(SqlErrorExplainer.TryExplain([(number, message)], out var e), $"error {number} sin explicación");
        return e;
    }

    [Fact]
    public void Error_3169_explica_version_con_nombres_de_producto()
    {
        var e = Explain(3169,
            "The database was backed up on a server running version 16.00.1000. That version is incompatible " +
            "with this server, which is running version 15.00.2000.");

        Assert.Contains("SQL Server 2022", e.Reason);
        Assert.Contains("SQL Server 2019", e.Reason);
        Assert.Contains("más nueva en una más vieja", e.Reason);
        Assert.Contains(e.Steps, s => s.Contains("SQL Server 2022 o una más nueva"));
        Assert.True(e.Steps.Count >= 2);
    }

    [Fact]
    public void Error_3169_sin_versiones_legibles_igual_explica()
    {
        var e = Explain(3169, "mensaje raro sin números");

        Assert.Contains("más nueva", e.Reason);
        Assert.NotEmpty(e.Steps);
    }

    [Fact]
    public void Lo_especifico_gana_a_lo_generico()
    {
        // RESTORE devuelve 3169 y además 3013 («terminating abnormally»): se explica el 3169.
        Assert.True(SqlErrorExplainer.TryExplain(
            [
                (3013, "RESTORE DATABASE is terminating abnormally."),
                (3169, "backed up on a server running version 16.00.1000 ... running version 15.00.2000.")
            ],
            out var e));

        Assert.Contains("SQL Server 2022", e.Reason);
    }

    [Fact]
    public void Reconoce_la_incompatibilidad_por_el_texto_aunque_el_numero_no_venga()
    {
        Assert.True(SqlErrorExplainer.TryExplain(
            [(0, "That version is incompatible with this server, which is running version 15.00.2000. backed up 16.00.1000")],
            out var e));

        Assert.Contains("más nueva", e.Reason);
    }

    [Theory]
    [InlineData(3143)]
    [InlineData(3241)]
    [InlineData(3201)]
    [InlineData(5133)]
    [InlineData(3101)]
    [InlineData(3110)]
    [InlineData(3257)]
    [InlineData(18456)]
    [InlineData(4060)]
    [InlineData(1205)]
    [InlineData(-2)]
    public void Errores_comunes_tienen_motivo_y_pasos_en_castellano(int number)
    {
        var e = Explain(number);

        Assert.False(string.IsNullOrWhiteSpace(e.Reason));
        Assert.NotEmpty(e.Steps);
        // nada de inglés técnico suelto en lo que ve el usuario
        Assert.DoesNotContain("The ", e.Reason);
    }

    [Fact]
    public void Tabla_inexistente_incluye_el_nombre()
    {
        var e = Explain(208, "Invalid object name 'CLI_CLIENTES'.");

        Assert.Contains("CLI_CLIENTES", e.Reason);
        Assert.Contains(e.Steps, s => s.Contains("base"));
    }

    [Fact]
    public void Sintaxis_incluye_donde_esta_el_problema()
    {
        var e = Explain(102, "Incorrect syntax near 'WHERE'.");

        Assert.Contains("WHERE", e.Reason);
    }

    [Fact]
    public void Error_desconocido_no_inventa_explicacion()
    {
        Assert.False(SqlErrorExplainer.TryExplain([(99999, "algo nunca visto")], out _));
        Assert.False(SqlErrorExplainer.TryExplain([], out _));
        Assert.False(SqlErrorExplainer.TryExplain((Exception?)null, out _));
    }

    [Fact]
    public void Funciona_con_excepciones_comunes_envueltas()
    {
        var wrapped = new InvalidOperationException(
            "no se pudo",
            new IOException("There is not enough space on the disk."));

        Assert.True(SqlErrorExplainer.TryExplain(wrapped, out var e));
        Assert.Contains("espacio", e.Reason);
    }
}

public class UserMessageSpanishTests
{
    [Fact]
    public void Error_reconocido_muestra_motivo_pasos_y_detalle_tecnico()
    {
        var ex = new IOException("There is not enough space on the disk.");

        var text = UserMessageSpanish.FriendlyError("No se pudo completar el backup.", ex, "consejo genérico");

        Assert.StartsWith("No se pudo completar el backup.", text);
        Assert.Contains("Motivo:", text);
        Assert.Contains("Cómo resolverlo:", text);
        Assert.Contains("Detalle técnico", text);
        Assert.DoesNotContain("consejo genérico", text); // lo específico reemplaza al consejo genérico
    }

    [Fact]
    public void Error_desconocido_usa_el_consejo_generico()
    {
        var ex = new InvalidOperationException("algo nunca visto");

        var text = UserMessageSpanish.FriendlyError("No se pudo.", ex, "Probá de nuevo más tarde.");

        Assert.DoesNotContain("Motivo:", text);
        Assert.Contains("Probá de nuevo más tarde.", text);
        Assert.Contains("Detalle técnico", text);
    }

    [Fact]
    public void Sin_excepcion_devuelve_solo_el_mensaje()
    {
        Assert.Equal("Listo.", UserMessageSpanish.FriendlyError("Listo.", null));
    }

    [Fact]
    public void Cartel_de_backups_incompatibles_explica_versiones_y_que_hacer()
    {
        var text = UserMessageSpanish.IncompatibleBackupsMessage(
            [("VENTAS2024", new Version(16, 0, 1000)), ("COMPRAS2024", new Version(16, 0, 1000))],
            new Version(15, 0, 2000));

        Assert.Contains("2 de los backups elegidos", text);
        Assert.Contains("SQL Server 2019", text);   // el del servidor
        Assert.Contains("SQL Server 2022", text);   // el del backup
        Assert.Contains("VENTAS2024", text);
        Assert.Contains("COMPRAS2024", text);
        Assert.Contains("Cómo resolverlo", text);
        Assert.Contains("Quitar seleccionada", text);
    }

    [Fact]
    public void Cartel_de_un_solo_backup_va_en_singular()
    {
        var text = UserMessageSpanish.IncompatibleBackupsMessage(
            [("VENTAS2024", new Version(16, 0, 1000))], new Version(15, 0, 2000));

        Assert.StartsWith("Este backup no se puede restaurar en este servidor.", text);
    }
}
