using System.ComponentModel;
using System.Text;
using Microsoft.Data.SqlClient;

namespace SBBackup.Services;

/// <summary>
/// Mensajes para el usuario siempre en español, con un detalle técnico breve
/// (el mensaje original del sistema puede venir en inglés).
/// </summary>
internal static class UserMessageSpanish
{
    private const int MaxTechnicalLength = 420;

    /// <summary>
    /// Qué intentábamos hacer + (si se reconoce el error) el MOTIVO en lenguaje llano y CÓMO resolverlo +
    /// bloque «Detalle técnico» para quien soporta. Si el error no se reconoce, se agrega
    /// <paramref name="sugerenciaGenerica"/> (consejos generales) en su lugar.
    /// </summary>
    public static string FriendlyError(string mensajeAmigable, Exception? ex, string? sugerenciaGenerica = null)
    {
        if (ex is null)
            return mensajeAmigable.TrimEnd();

        var sb = new StringBuilder();
        sb.Append(mensajeAmigable.TrimEnd());

        // En qué base / línea falló (lo agrega quien ejecuta el trabajo, ver TagContext / TagWhere).
        if (FindData(ex, ContextKey) is { } context)
            sb.Append("\n\n").Append(context);
        if (FindData(ex, WhereKey) is { } where)
            sb.Append("\n\nDónde: ").Append(where);

        if (SqlErrorExplainer.TryExplain(ex, out var explanation))
        {
            sb.Append("\n\nMotivo:\n").Append(explanation.Reason);
            if (explanation.Steps.Count > 0)
            {
                sb.Append("\n\nCómo resolverlo:");
                foreach (var step in explanation.Steps)
                    sb.Append("\n• ").Append(step);
            }
        }
        else if (!string.IsNullOrWhiteSpace(sugerenciaGenerica))
        {
            sb.Append("\n\n").Append(sugerenciaGenerica.Trim());
        }

        sb.Append("\n\nDetalle técnico (para soporte):\n").Append(ShortTechnical(ex));
        return sb.ToString();
    }

    private const string ContextKey = "ST2.Context";
    private const string WhereKey = "ST2.Where";

    /// <summary>Anota en la excepción (sin cambiar su tipo) en qué paso de un trabajo largo falló.</summary>
    public static void TagContext(Exception ex, string context) => TrySetData(ex, ContextKey, context);

    /// <summary>Anota en la excepción en qué parte del script falló («línea 12: SELECT …»).</summary>
    public static void TagWhere(Exception ex, string where) => TrySetData(ex, WhereKey, where);

    private static void TrySetData(Exception ex, string key, string value)
    {
        try
        {
            if (!ex.Data.Contains(key))
                ex.Data[key] = value;
        }
        catch
        {
            // Exception.Data puede estar en sólo lectura en algunas excepciones: la anotación es opcional.
        }
    }

    private static string? FindData(Exception? ex, string key)
    {
        for (var cur = ex; cur is not null; cur = cur.InnerException)
        {
            if (cur.Data.Contains(key) && cur.Data[key] is string s && !string.IsNullOrWhiteSpace(s))
                return s;
        }

        return null;
    }

    /// <summary>«Falló al respaldar «X» (base 2 de 5). No se llegó a generar el ZIP.»</summary>
    public static string BackupStepContext(int index, int total, string database) =>
        $"Falló al respaldar «{database}» (base {index + 1} de {total}). " +
        (index > 0 ? "Los .bak ya generados quedan en la carpeta de trabajo, pero no se llegó a armar el ZIP." : "No se llegó a armar el ZIP.");

    /// <summary>«Falló al restaurar «X» (base 3 de 5). Las 2 anteriores sí se restauraron; las 2 siguientes no se intentaron.»</summary>
    public static string RestoreStepContext(int index, int total, string database)
    {
        var sb = new StringBuilder($"Falló al restaurar «{database}» (base {index + 1} de {total}).");
        var before = index;
        var after = total - index - 1;
        if (before > 0)
            sb.Append(before == 1 ? " La anterior sí se restauró." : $" Las {before} anteriores sí se restauraron.");
        if (after > 0)
            sb.Append(after == 1 ? " La siguiente no se intentó." : $" Las {after} siguientes no se intentaron.");
        return sb.ToString();
    }

    /// <summary>
    /// Aviso previo a restaurar: estos backups son de un SQL más nuevo que el del servidor y no se pueden restaurar.
    /// </summary>
    public static string IncompatibleBackupsMessage(
        IReadOnlyList<(string Name, Version? BackupVersion)> backups,
        Version serverVersion)
    {
        var sb = new StringBuilder();
        sb.AppendLine(backups.Count == 1
            ? "Este backup no se puede restaurar en este servidor."
            : $"{backups.Count} de los backups elegidos no se pueden restaurar en este servidor.");
        sb.AppendLine();
        sb.AppendLine($"Este servidor tiene {SqlVersionInfo.Describe(serverVersion)}.");
        sb.AppendLine("Los backups que vienen de una versión de SQL Server más nueva no se pueden restaurar en una más vieja");
        sb.AppendLine("(al revés sí funciona).");
        sb.AppendLine();
        sb.AppendLine("Backups afectados:");
        foreach (var (name, v) in backups.Take(8))
            sb.AppendLine("• " + name + (v is null ? "" : "  —  hecho en " + SqlVersionInfo.Describe(v)));
        if (backups.Count > 8)
            sb.AppendLine($"• … y {backups.Count - 8} más");

        var newest = backups.Select(b => b.BackupVersion).Where(v => v is not null).OrderByDescending(v => v).FirstOrDefault();
        sb.AppendLine();
        sb.AppendLine("Cómo resolverlo:");
        foreach (var step in SqlErrorExplainer.VersionSteps(newest))
            sb.AppendLine("• " + step);
        sb.AppendLine();
        sb.Append("Quitá esos archivos de la lista (botón «Quitar seleccionada») para restaurar el resto.");
        return sb.ToString();
    }

    /// <summary>Una sola línea o párrafo corto para logs o subtítulos.</summary>
    public static string ShortTechnical(Exception? ex)
    {
        if (ex is null)
            return "Sin información adicional.";

        var root = ex.GetBaseException();
        var msg = NormalizeMessage(root.Message);

        return root switch
        {
            SqlException sql => $"SQL {sql.Number}: {Truncate(msg)}",
            Win32Exception w32 => $"Sistema {w32.NativeErrorCode}: {Truncate(msg)}",
            UnauthorizedAccessException => $"Acceso denegado: {Truncate(msg)}",
            FileNotFoundException => $"Archivo no encontrado: {Truncate(msg)}",
            DirectoryNotFoundException => $"Carpeta no encontrada: {Truncate(msg)}",
            IOException => $"E/S ({root.GetType().Name}): {Truncate(msg)}",
            _ => $"{root.GetType().Name}: {Truncate(msg)}"
        };
    }

    private static string NormalizeMessage(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return "(sin mensaje)";

        var s = message.Trim().Replace("\r\n", " ").Replace('\n', ' ');
        while (s.Contains("  ", StringComparison.Ordinal))
            s = s.Replace("  ", " ", StringComparison.Ordinal);

        return s;
    }

    private static string Truncate(string text)
    {
        if (text.Length <= MaxTechnicalLength)
            return text;
        return text[..(MaxTechnicalLength - 1)] + "…";
    }

    /// <summary>
    /// El servicio SQL no pudo escribir el .bak ni en el destino ni en su propia carpeta de backup.
    /// </summary>
    public static string SqlServiceCannotWrite(string databaseName, string? serverHost, bool serverIsRemote, Exception? ex)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"El servicio de SQL Server no pudo crear el backup de «{databaseName}».");
        sb.AppendLine();
        sb.AppendLine("El archivo .bak lo escribe la cuenta con la que corre el servicio SQL (no tu usuario de Windows).");
        sb.AppendLine("Esa cuenta no tiene permiso de escritura ni en la carpeta de destino ni en la carpeta de backup del servidor.");
        sb.AppendLine();
        sb.AppendLine("Cómo resolverlo:");
        sb.AppendLine("• Si usás una carpeta de red, dale permiso de escritura a la cuenta del servicio SQL");
        sb.AppendLine($"  (o a la cuenta de equipo del servidor, por ej. DOMINIO\\{(serverHost ?? "SERVIDOR").Split('.')[0].ToUpperInvariant()}$).");
        sb.AppendLine("• O ejecutá el backup desde el propio servidor donde está instalado SQL.");
        sb.AppendLine();
        sb.AppendLine("Detalle técnico:");
        sb.Append(ShortTechnical(ex));
        return sb.ToString();
    }

    /// <summary>
    /// SQL generó el .bak en el servidor pero el cliente no puede leerlo (servidor remoto, sin acceso al recurso administrativo).
    /// </summary>
    public static string SqlBackupUnreachable(string databaseName, string? serverHost, string serverSidePath)
    {
        var host = string.IsNullOrWhiteSpace(serverHost) ? "SERVIDOR" : serverHost;
        var sb = new StringBuilder();
        sb.AppendLine($"El backup de «{databaseName}» se generó en el servidor SQL, pero esta PC no pudo leer el archivo para comprimirlo.");
        sb.AppendLine();
        sb.AppendLine("Pasa cuando SQL Server está en otra máquina: el .bak queda en el disco del servidor y la app no llega a él.");
        sb.AppendLine();
        sb.AppendLine("Cómo resolverlo:");
        sb.AppendLine($"• Que tu usuario de Windows tenga acceso de administrador al servidor (recurso \\\\{host}\\C$), o");
        sb.AppendLine("• Usá una carpeta de red compartida con permiso de escritura para la cuenta del servicio SQL, o");
        sb.AppendLine("• Ejecutá la app desde el propio servidor donde está SQL.");
        sb.AppendLine();
        sb.AppendLine("Archivo en el servidor:");
        sb.Append(serverSidePath);
        return sb.ToString();
    }

    public static string ZipFailurePrompt(string zipPath, string outputDirectory, Exception failure)
    {
        var sb = new StringBuilder();
        sb.AppendLine("No se pudo crear el archivo ZIP en tu carpeta de destino.");
        sb.AppendLine("Puede deberse a permisos, falta de espacio en disco o a que otro programa tenga abierto el archivo.");
        sb.AppendLine();
        sb.AppendLine("Detalle técnico:");
        sb.AppendLine(ShortTechnical(failure));
        sb.AppendLine();
        sb.AppendLine("Ruta del ZIP intentada:");
        sb.AppendLine(zipPath);
        sb.AppendLine();
        sb.AppendLine("Carpeta de trabajo:"); sb.AppendLine(outputDirectory);
        sb.AppendLine();
        sb.Append("¿Deseás guardar igual los archivos .bak generados?");
        return sb.ToString();
    }
}
