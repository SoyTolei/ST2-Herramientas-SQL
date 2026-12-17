using SBBackup.Services;
using Xunit;

namespace SBBackup.Tests;

public class SqlErrorExplainerAmpliadoTests
{
    private static ErrorExplanation Explain(int number, string message = "")
    {
        Assert.True(SqlErrorExplainer.TryExplain([(number, message)], out var e), $"error {number} sin explicación");
        return e;
    }

    [Fact]
    public void Backup_en_ruta_inexistente_explica_que_SQL_lee_desde_el_servidor()
    {
        var e = Explain(3201,
            @"Cannot open backup device 'C:\Users\x\Desktop\VENTAS.bak'. Operating system error 3(The system cannot find the path specified.).");

        Assert.Contains("VENTAS.bak", e.Reason);
        Assert.Contains("EN EL SERVIDOR", e.Reason);
        Assert.Contains(e.Steps, s => s.Contains("no desde tu PC"));
    }

    [Fact]
    public void Backup_sin_permiso_explica_cuenta_del_servicio()
    {
        var e = Explain(3201, @"Cannot open backup device 'D:\b.bak'. Operating system error 5(Access is denied.).");

        Assert.Contains("permiso", e.Reason);
        Assert.Contains(e.Steps, s => s.Contains("cuenta del servicio SQL"));
    }

    [Fact]
    public void Codigo_del_sistema_se_reconoce_tambien_en_espanol()
    {
        var e = Explain(3201, @"No se puede abrir el dispositivo de copia de seguridad 'D:\b.bak'. Error del sistema operativo 3(...).");

        Assert.Contains("EN EL SERVIDOR", e.Reason);
    }

    [Fact]
    public void Restore_a_carpeta_sin_permiso_o_inexistente_distingue_el_caso()
    {
        Assert.Contains("no existe", Explain(5133, "Directory lookup for the file failed with the operating system error 3(...).").Reason);
        Assert.Contains("permiso", Explain(5133, "Directory lookup ... operating system error 5(Access is denied.).").Reason);
        Assert.Contains("espacio", Explain(5120, "Unable to open the physical file. Operating system error 112(...).").Reason);
    }

    [Fact]
    public void Base_inexistente_nombra_la_base()
    {
        var e = Explain(911, "Database 'VENTAS2024' does not exist. Make sure that the name is entered correctly.");

        Assert.Contains("VENTAS2024", e.Reason);
        Assert.Contains("no existe", e.Reason);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(53)]
    [InlineData(10054)]
    [InlineData(10060)]
    [InlineData(233)]
    public void Conexion_perdida_se_explica(int number)
    {
        var e = Explain(number);

        Assert.Contains("conexión", e.Reason);
        Assert.Contains(e.Steps, s => s.Contains("VPN"));
    }

    [Fact]
    public void Clave_duplicada_muestra_el_valor_repetido()
    {
        var e = Explain(2627,
            "Violation of PRIMARY KEY constraint 'PK_CLI'. Cannot insert duplicate key in object 'dbo.CLI'. The duplicate key value is (C0001).");

        Assert.Contains("C0001", e.Reason);
    }

    [Fact]
    public void Relacion_entre_tablas_muestra_la_tabla()
    {
        var e = Explain(547,
            "The DELETE statement conflicted with the REFERENCE constraint \"FK_X\". The conflict occurred in database \"D\", table \"dbo.MOV\", column 'ID'.");

        Assert.Contains("dbo.MOV", e.Reason);
    }

    [Fact]
    public void Texto_truncado_muestra_tabla_y_columna()
    {
        var e = Explain(2628, "String or binary data would be truncated in table 'D.dbo.CLI', column 'NOMBRE'. Truncated value: 'x'.");

        Assert.Contains("NOMBRE", e.Reason);
        Assert.Contains("dbo.CLI", e.Reason);
    }

    [Fact]
    public void Variable_sin_declarar_nombra_la_variable()
    {
        Assert.Contains("@FECHA", Explain(137, "Must declare the scalar variable \"@FECHA\".").Reason);
    }

    [Theory]
    [InlineData(105)]
    [InlineData(213)]
    [InlineData(544)]
    [InlineData(2714)]
    [InlineData(8134)]
    [InlineData(266)]
    [InlineData(226)]
    [InlineData(3154)]
    [InlineData(1801)]
    [InlineData(942)]
    [InlineData(3906)]
    [InlineData(1222)]
    [InlineData(3013)]
    [InlineData(3702)]
    public void Otros_errores_de_scripts_y_bases_tienen_explicacion(int number)
    {
        var e = Explain(number, "mensaje 'X'");

        Assert.False(string.IsNullOrWhiteSpace(e.Reason));
        Assert.NotEmpty(e.Steps);
    }

    [Fact]
    public void Mensaje_propio_del_script_se_muestra()
    {
        Assert.Contains("Falta el período", Explain(50000, "Falta el período contable").Reason);
    }

    [Fact]
    public void Errores_de_windows_se_explican_por_tipo()
    {
        Assert.True(SqlErrorExplainer.TryExplain(new UnauthorizedAccessException("x"), out var a));
        Assert.Contains("permisos", a.Reason);

        Assert.True(SqlErrorExplainer.TryExplain(new DirectoryNotFoundException("x"), out var b));
        Assert.Contains("carpeta", b.Reason);

        Assert.True(SqlErrorExplainer.TryExplain(
            new IOException("The process cannot access the file because it is being used by another process."), out var c));
        Assert.Contains("abierto en otro programa", c.Reason);
    }

    [Fact]
    public void Lo_especifico_de_restore_gana_al_generico_3013()
    {
        Assert.True(SqlErrorExplainer.TryExplain(
            [
                (3013, "RESTORE DATABASE is terminating abnormally."),
                (3201, @"Cannot open backup device 'D:\b.bak'. Operating system error 2(...).")
            ],
            out var e));

        Assert.Contains("EN EL SERVIDOR", e.Reason);
    }
}

public class ContextoDeErrorTests
{
    [Fact]
    public void Restore_cuenta_las_anteriores_y_las_siguientes()
    {
        var t = UserMessageSpanish.RestoreStepContext(2, 5, "VENTAS");

        Assert.Contains("«VENTAS»", t);
        Assert.Contains("base 3 de 5", t);
        Assert.Contains("Las 2 anteriores sí se restauraron", t);
        Assert.Contains("Las 2 siguientes no se intentaron", t);
    }

    [Fact]
    public void Restore_primera_y_ultima_en_singular()
    {
        Assert.DoesNotContain("anterior", UserMessageSpanish.RestoreStepContext(0, 1, "A"));
        Assert.Contains("La siguiente no se intentó", UserMessageSpanish.RestoreStepContext(0, 2, "A"));
        Assert.Contains("La anterior sí se restauró", UserMessageSpanish.RestoreStepContext(1, 2, "B"));
    }

    [Fact]
    public void Cartel_incluye_donde_fallo_si_la_excepcion_lo_trae()
    {
        var ex = new IOException("There is not enough space on the disk.");
        UserMessageSpanish.TagContext(ex, UserMessageSpanish.BackupStepContext(1, 3, "COMPRAS"));
        UserMessageSpanish.TagWhere(ex, "línea 7 del script");

        var text = UserMessageSpanish.FriendlyError("No se pudo.", ex);

        Assert.Contains("Falló al respaldar «COMPRAS» (base 2 de 3)", text);
        Assert.Contains("Dónde: línea 7 del script", text);
    }

    [Fact]
    public void Anotar_dos_veces_conserva_la_primera()
    {
        var ex = new InvalidOperationException("x");
        UserMessageSpanish.TagContext(ex, "primero");
        UserMessageSpanish.TagContext(ex, "segundo");

        var text = UserMessageSpanish.FriendlyError("m", ex);
        Assert.Contains("primero", text);
        Assert.DoesNotContain("segundo", text);
    }

    [Fact]
    public void La_anotacion_de_una_excepcion_interna_tambien_se_encuentra()
    {
        var inner = new IOException("x");
        UserMessageSpanish.TagContext(inner, "dato interno");

        Assert.Contains("dato interno", UserMessageSpanish.FriendlyError("m", new InvalidOperationException("envuelve", inner)));
    }
}

public class ScriptLineTests
{
    [Fact]
    public void Los_bloques_GO_conservan_la_linea_donde_empiezan()
    {
        var script = "SELECT 1\r\nGO\r\n\r\nSELECT 2\r\nSELECT 3\r\nGO\r\nSELECT 4";

        var batches = QueryRunnerCoordinator.SplitBatches(script).ToList();

        Assert.Equal(3, batches.Count);
        Assert.Equal(1, batches[0].StartLine);
        Assert.Equal(3, batches[1].StartLine);   // la línea 3 está vacía y pertenece al bloque
        Assert.Equal(7, batches[2].StartLine);
    }

    [Fact]
    public void Linea_del_error_se_traduce_a_la_del_script_completo()
    {
        var script = "SELECT 1\nGO\n\nSELECT 2\nSELECT * FROM CLI_X\nGO";
        var second = QueryRunnerCoordinator.SplitBatches(script).ToList()[1];

        // El error dice «línea 3 del bloque» (vacía, SELECT 2, SELECT * FROM CLI_X) → línea 5 del script.
        Assert.Equal(5, QueryRunnerCoordinator.AbsoluteLine(second.StartLine, 3));
        var where = QueryRunnerCoordinator.DescribeFailureLocation(script, second.StartLine, 3);
        Assert.Contains("línea 5 del script", where);
        Assert.Contains("SELECT * FROM CLI_X", where);
    }

    [Fact]
    public void Linea_fuera_de_rango_no_rompe()
    {
        Assert.Contains("línea 99", QueryRunnerCoordinator.DescribeFailureLocation("SELECT 1", 1, 99));
    }
}
