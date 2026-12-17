using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace SBBackup.Services;

/// <summary>Nombres y comparación de versiones de SQL Server (para avisar antes de restaurar).</summary>
internal static class SqlVersionInfo
{
    /// <summary>«SQL Server 2019», «SQL Server 2008 R2»…</summary>
    public static string ProductName(Version v) => (v.Major, v.Minor) switch
    {
        (8, _) => "SQL Server 2000",
        (9, _) => "SQL Server 2005",
        (10, >= 50) => "SQL Server 2008 R2",
        (10, _) => "SQL Server 2008",
        (11, _) => "SQL Server 2012",
        (12, _) => "SQL Server 2014",
        (13, _) => "SQL Server 2016",
        (14, _) => "SQL Server 2017",
        (15, _) => "SQL Server 2019",
        (16, _) => "SQL Server 2022",
        (17, _) => "SQL Server 2025",
        _ => $"SQL Server (versión {v.Major}.{v.Minor})"
    };

    /// <summary>«SQL Server 2022 (16.0.1000)».</summary>
    public static string Describe(Version v) => $"{ProductName(v)} ({v})";

    /// <summary>
    /// Un backup NO se puede restaurar en un SQL más viejo que el que lo generó (al revés sí).
    /// Se compara versión principal y secundaria; el build (CU / parches) no importa.
    /// </summary>
    public static bool IsBackupNewerThanServer(Version backup, Version server) =>
        (backup.Major, backup.Minor).CompareTo((server.Major, server.Minor)) > 0;

    // Mensaje 3169, en inglés o español: «…versión 16.00.1000 … este servidor, que ejecuta la versión 15.00.2000»
    private static readonly Regex VersionNumber = new(@"\b(\d{1,2}\.\d{1,2}\.\d{1,5})\b", RegexOptions.Compiled);

    /// <summary>Saca del mensaje 3169 la versión del backup y la del servidor (en ese orden).</summary>
    public static bool TryParseIncompatibleVersions(string? message, out Version backup, out Version server)
    {
        backup = new Version(0, 0);
        server = new Version(0, 0);
        if (string.IsNullOrWhiteSpace(message))
            return false;

        var found = VersionNumber.Matches(message)
            .Select(m => Version.TryParse(m.Groups[1].Value, out var v) ? v : null)
            .Where(v => v is not null)
            .Cast<Version>()
            .Take(2)
            .ToList();
        if (found.Count < 2)
            return false;

        backup = found[0];
        server = found[1];
        return true;
    }
}

/// <summary>Explicación en lenguaje llano de un error: qué pasó y cómo resolverlo.</summary>
internal sealed record ErrorExplanation(string Reason, IReadOnlyList<string> Steps);

/// <summary>
/// Traduce errores típicos de SQL Server (que llegan en inglés o con texto críptico) a un mensaje
/// que entienda cualquiera de las mesas: qué pasó y qué hacer. Si no reconoce el error devuelve false
/// y se muestra el mensaje genérico + el detalle técnico.
/// </summary>
internal static class SqlErrorExplainer
{
    /// <summary>Recorre la excepción y sus internas, y busca una explicación para alguno de sus errores SQL.</summary>
    public static bool TryExplain(Exception? ex, out ErrorExplanation explanation)
    {
        explanation = new ErrorExplanation("", []);
        if (ex is null)
            return false;

        var errors = new List<(int Number, string Message)>();
        for (var cur = ex; cur is not null; cur = cur.InnerException)
        {
            if (cur is SqlException sql)
            {
                foreach (SqlError e in sql.Errors)
                    errors.Add((e.Number, e.Message ?? ""));
                if (sql.Errors.Count == 0)
                    errors.Add((sql.Number, sql.Message ?? ""));
            }
            else
            {
                errors.Add((0, cur.Message ?? ""));
            }
        }

        return TryExplain(errors, out explanation) || TryExplainByType(ex, out explanation);
    }

    /// <summary>Errores de Windows (no de SQL): permisos, archivo en uso, ruta inexistente…</summary>
    private static bool TryExplainByType(Exception ex, out ErrorExplanation explanation)
    {
        for (var cur = ex; cur is not null; cur = cur.InnerException)
        {
            var found = cur switch
            {
                UnauthorizedAccessException => new ErrorExplanation(
                    "Windows no permitió acceder a un archivo o carpeta (falta de permisos).",
                    [
                        "Probá con otra carpeta donde tengas permiso (Documentos, Escritorio).",
                        "Si es una carpeta de red, pedile a sistemas el permiso de escritura."
                    ]),
                DirectoryNotFoundException => new ErrorExplanation(
                    "No existe la carpeta indicada (o la unidad/red no está disponible).",
                    ["Revisá la ruta, o elegí otra carpeta."]),
                FileNotFoundException => new ErrorExplanation(
                    "No se encontró el archivo indicado: se movió, se borró o la ruta está mal.",
                    ["Volvé a elegir el archivo desde el botón de examinar."]),
                PathTooLongException => new ErrorExplanation(
                    "La ruta del archivo es demasiado larga para Windows.",
                    ["Usá una carpeta más corta (por ejemplo C:\\Backups) o un nombre de archivo más corto."]),
                IOException io when IsFileInUse(io.Message) => new ErrorExplanation(
                    "El archivo está abierto en otro programa (o lo está usando SQL Server).",
                    ["Cerrá el programa que lo tenga abierto y reintentá.", "Si sigue, esperá un minuto: puede estar terminando otra operación."]),
                _ => null
            };

            if (found is not null)
            {
                explanation = found;
                return true;
            }
        }

        explanation = new ErrorExplanation("", []);
        return false;
    }

    private static bool IsFileInUse(string? message) =>
        message is not null
        && (message.Contains("being used by another process", StringComparison.OrdinalIgnoreCase)
            || message.Contains("utilizado por otro proceso", StringComparison.OrdinalIgnoreCase)
            || message.Contains("usado por otro proceso", StringComparison.OrdinalIgnoreCase));

    /// <summary>Versión pura (sin SqlException) para poder probarla.</summary>
    internal static bool TryExplain(IReadOnlyList<(int Number, string Message)> errors, out ErrorExplanation explanation)
    {
        // Orden de prioridad: lo más específico primero (p. ej. 3169 antes que el genérico 3013).
        foreach (var number in PriorityOrder)
        {
            foreach (var (n, message) in errors)
            {
                if (n == number && Explain(n, message) is { } found)
                {
                    explanation = found;
                    return true;
                }
            }
        }

        // Errores que sólo se reconocen por el texto (sin número útil).
        foreach (var (_, message) in errors)
        {
            if (ExplainByText(message) is { } byText)
            {
                explanation = byText;
                return true;
            }
        }

        explanation = new ErrorExplanation("", []);
        return false;
    }

    private static readonly int[] PriorityOrder =
    [
        3169, 3143, 3241, 3242, 3267, 3201, 3154, 1801, 5120, 5133, 5123, 3156, 3202, 3203, 3101, 3102, 3702, 3110,
        3257, 112, 1105, 9002, 3183, 824, 911, 942, 927, 926, 3906,
        262, 229, 230, 15247, 18456, 18452, 4060, 1205, 1222, -2, 258,
        -1, 2, 53, 64, 121, 233, 10053, 10054, 10060, 10061, 11001, 40,
        102, 105, 156, 109, 110, 213, 137, 1087, 207, 208, 1088, 3701, 209, 4104, 2714, 2812, 8134, 8115, 8120,
        2627, 2601, 547, 515, 544, 2628, 8152, 241, 242, 245, 8114, 266, 3902, 3903, 226, 574, 50000, 3013
    ];

    private static ErrorExplanation? Explain(int number, string message)
    {
        switch (number)
        {
            case 3169:
                return ExplainVersion(message);

            case 3143:
                return new ErrorExplanation(
                    "El archivo elegido no es un backup de SQL Server (o no es un .bak válido).",
                    [
                        "Revisá que sea el .bak correcto y no un ZIP: si vino comprimido, descomprimilo primero.",
                        "Si lo copiaste desde otra PC, verificá que se haya copiado completo."
                    ]);

            case 3241:
            case 3242:
            case 3267:
                return new ErrorExplanation(
                    "El archivo .bak está dañado o incompleto, SQL Server no puede leerlo.",
                    [
                        "Volvé a copiarlo o descargarlo: suele pasar cuando la copia se corta a la mitad.",
                        "Si hay otro backup del mismo día, probá con ese."
                    ]);

            case 3201:
                return ExplainBackupDevice(message);

            case 5133:
            case 5123:
            case 5120:
            case 3156:
                return ExplainFileAccess(message, "crear los archivos de la base");

            case 3101:
            case 3102:
                return new ErrorExplanation(
                    "La base está en uso y SQL Server no pudo reemplazarla.",
                    [
                        "Cerrá Bejerman y cualquier programa o consulta (Management Studio) que esté conectado a esa base.",
                        "Esperá un minuto y volvé a intentar."
                    ]);

            case 3110:
            case 262:
            case 229:
            case 230:
            case 15247:
                return new ErrorExplanation(
                    "El usuario con el que te conectaste no tiene permiso para hacer esta operación.",
                    [
                        "Pedile a sistemas que te den permisos sobre esta base o que lo hagan ellos.",
                        "Si tenés otro usuario con más permisos, volvé a conectarte con ese desde la pantalla principal."
                    ]);

            case 3257:
            case 112:
            case 1105:
                return new ErrorExplanation(
                    "No hay espacio libre en el disco del servidor.",
                    [
                        "Liberá espacio en la unidad donde están los datos o donde se guarda el backup.",
                        "Pedile a sistemas que amplíen el disco si el problema se repite."
                    ]);

            case 9002:
                return new ErrorExplanation(
                    "El registro de transacciones de la base está lleno.",
                    ["Pedile a sistemas que haga un backup del log o lo amplíe, y volvé a intentar."]);

            case 3183:
            case 824:
                return new ErrorExplanation(
                    "SQL Server detectó datos dañados (en el backup o en el disco).",
                    [
                        "No sigas usando este archivo: pedí un backup nuevo.",
                        "Si pasa con varios archivos, avisale a sistemas porque puede ser el disco."
                    ]);

            case 18456:
                return new ErrorExplanation(
                    "El usuario o la contraseña de SQL Server no son correctos (o el usuario no tiene acceso).",
                    ["Volvé a conectarte desde la pantalla principal y revisá el servidor y el usuario."]);

            case 4060:
                return new ErrorExplanation(
                    "El usuario no tiene acceso a esa base de datos (o la base no está disponible).",
                    ["Verificá que la base exista y esté en línea; si sigue, pedile acceso a sistemas."]);

            case 1205:
                return new ErrorExplanation(
                    "SQL Server canceló la operación porque otra tarea estaba usando los mismos datos (bloqueo cruzado).",
                    ["No se aplicó ningún cambio. Volvé a ejecutarla en unos segundos."]);

            case -2:
                return new ErrorExplanation(
                    "La operación tardó demasiado y se cortó por tiempo de espera.",
                    [
                        "Puede que el servidor esté ocupado: esperá un poco y reintentá.",
                        "Si es una consulta pesada, pedile a sistemas que la revisen."
                    ]);

            // ── errores típicos al ejecutar scripts ──
            case 102:
                return new ErrorExplanation(
                    "El script tiene un error de sintaxis: SQL Server no entiende alguna parte." + Near(message),
                    ["Revisá el texto cerca de lo marcado: comas, paréntesis y comillas que falten o sobren."]);

            case 207:
                return new ErrorExplanation(
                    "El script nombra una columna que no existe" + Quoted(message, " ") + ".",
                    ["Verificá el nombre de la columna y que estés ejecutando sobre la base correcta."]);

            case 208:
                return new ErrorExplanation(
                    "El script nombra una tabla o vista que no existe en esta base" + Quoted(message, " ") + ".",
                    ["Es muy común equivocarse de base: verificá la base elegida arriba.", "Revisá también que el nombre esté bien escrito."]);

            case 2627:
            case 2601:
                return new ErrorExplanation(
                    "Ya existe un registro con ese mismo código: la tabla no permite duplicados." + DuplicateValue(message),
                    ["No se aplicó ningún cambio. Revisá los valores que intentás insertar."]);

            case 547:
                return new ErrorExplanation(
                    "La operación rompe una relación entre tablas" + ConflictTable(message) +
                    ": el dato que querés borrar o cambiar está en uso, o el que referenciás no existe.",
                    ["No se aplicó ningún cambio. Revisá los datos relacionados antes de reintentar."]);

            case 515:
                return new ErrorExplanation(
                    "Se intentó guardar un campo vacío (NULL) en una columna que es obligatoria.",
                    ["No se aplicó ningún cambio. Completá ese valor en el script."]);

            case 8152:
                return new ErrorExplanation(
                    "Un texto es más largo de lo que entra en la columna" + TableColumn(message) + ".",
                    ["No se aplicó ningún cambio. Acortá el texto o revisá la columna destino."]);

            case 245:
            case 8114:
                return new ErrorExplanation(
                    "Un valor no se puede convertir al tipo que espera la columna (por ejemplo, texto donde va un número o una fecha).",
                    ["No se aplicó ningún cambio. Revisá los valores del script."]);

            case 156:
                return new ErrorExplanation(
                    "El script tiene una palabra mal ubicada o mal escrita." + Near(message),
                    ["Revisá la sintaxis cerca de lo marcado."]);

            // ── backup / restore ──
            case 3154:
                return new ErrorExplanation(
                    "Ya hay una base con ese nombre y es distinta a la del backup, por eso SQL Server no la reemplaza sola.",
                    ["Elegí otro nombre para la base restaurada, o pedile a sistemas que eliminen la existente si ya no se usa."]);

            case 1801:
                return new ErrorExplanation(
                    "Ya existe una base con ese nombre en este servidor.",
                    ["Usá otro nombre, o restaurá encima de la existente si lo que querés es reemplazarla."]);

            case 3202:
            case 3203:
                return new ErrorExplanation(
                    "SQL Server tuvo un problema de lectura o escritura en el disco mientras trabajaba con el archivo.",
                    [
                        "Revisá que haya espacio libre y que la unidad (o la red) no se haya desconectado.",
                        "Si el .bak está en una carpeta de red, copialo primero al propio servidor y reintentá."
                    ]);

            case 3702:
                return new ErrorExplanation(
                    "No se puede eliminar ni reemplazar la base porque está en uso.",
                    ["Cerrá Bejerman y cualquier programa conectado a esa base y reintentá."]);

            case 3013:
                return new ErrorExplanation(
                    "SQL Server cortó la operación de backup o restauración antes de terminar.",
                    ["Pasale a sistemas el detalle técnico de abajo: ahí está el motivo exacto."]);

            // ── la base no está disponible ──
            case 911:
                return new ErrorExplanation(
                    "La base" + Quoted(message, " ", wrap: false) + " no existe en este servidor.",
                    [
                        "Revisá que hayas elegido la base correcta (puede haberse eliminado o tener otro nombre).",
                        "Actualizá la lista de bases desde la pantalla principal."
                    ]);

            case 942:
            case 927:
            case 926:
                return new ErrorExplanation(
                    "La base no está disponible en este momento (está sin conexión, restaurándose o recuperándose).",
                    ["Esperá unos minutos y reintentá.", "Si sigue igual, pedile a sistemas que la pongan en línea."]);

            case 3906:
                return new ErrorExplanation(
                    "La base está en modo «solo lectura»: no se pueden guardar cambios.",
                    ["Pedile a sistemas que la habiliten para escritura."]);

            case 18452:
                return new ErrorExplanation(
                    "El servidor no aceptó el inicio de sesión (el usuario no es de confianza para este servidor).",
                    ["Volvé a conectarte desde la pantalla principal con un usuario y clave de SQL, o consultá a sistemas."]);

            case 1222:
                return new ErrorExplanation(
                    "Otra persona o programa tiene bloqueados esos datos y SQL Server se cansó de esperar.",
                    ["No se aplicó ningún cambio. Esperá un momento (o pedí que cierren Bejerman) y reintentá."]);

            // ── se cortó la conexión ──
            case 258:
                return Explain(-2, message);

            case -1:
            case 2:
            case 53:
            case 64:
            case 121:
            case 233:
            case 10053:
            case 10054:
            case 10060:
            case 10061:
            case 11001:
            case 40:
                return new ErrorExplanation(
                    "Se perdió la conexión con el servidor SQL (o no se pudo establecer).",
                    [
                        "Verificá que estés en la red o en la VPN y que el servidor esté encendido.",
                        "Volvé a conectarte desde la pantalla principal y reintentá.",
                        "Si estabas ejecutando algo, el servidor pudo haber cancelado la operación: revisá antes de repetirla."
                    ]);

            // ── más errores de scripts ──
            case 105:
                return new ErrorExplanation(
                    "Al script le falta cerrar una comilla (').",
                    ["Revisá que cada texto entre comillas simples tenga la de apertura y la de cierre."]);

            case 109:
            case 110:
            case 213:
                return new ErrorExplanation(
                    "La cantidad de valores no coincide con la cantidad de columnas del INSERT.",
                    ["No se aplicó ningún cambio. Contá las columnas y los valores: tienen que ser la misma cantidad."]);

            case 137:
            case 1087:
                return new ErrorExplanation(
                    "El script usa una variable que no está declarada" + Quoted(message, " ") + ".",
                    [
                        "Agregá el DECLARE de esa variable al principio, o revisá que el nombre esté bien escrito.",
                        "Ojo: si hay un GO en el medio, las variables no pasan al bloque siguiente."
                    ]);

            case 1088:
            case 3701:
                return new ErrorExplanation(
                    "El objeto" + Quoted(message, " ") + " no existe en esta base o no hay permiso para modificarlo.",
                    ["Verificá que estés en la base correcta y que el nombre esté bien escrito."]);

            case 209:
            case 4104:
                return new ErrorExplanation(
                    "El script nombra una columna de manera ambigua o con un alias que no existe" + Quoted(message, " ") + ".",
                    ["Poné el alias de la tabla delante de la columna (por ejemplo A.CODIGO) y revisá los alias."]);

            case 2714:
                return new ErrorExplanation(
                    "Ya existe un objeto con ese nombre en la base" + Quoted(message, " ") + ".",
                    ["No se aplicó ningún cambio. Si querés reemplazarlo, eliminalo antes (DROP) o cambiá el nombre."]);

            case 2812:
                return new ErrorExplanation(
                    "El script llama a un procedimiento que no existe en esta base" + Quoted(message, " ") + ".",
                    ["Verificá la base elegida arriba y el nombre del procedimiento."]);

            case 8134:
                return new ErrorExplanation(
                    "El script divide por cero.",
                    ["No se aplicó ningún cambio. Revisá el divisor o protegelo con NULLIF."]);

            case 8115:
                return new ErrorExplanation(
                    "Un número es demasiado grande para el tipo de campo donde se quiere guardar.",
                    ["No se aplicó ningún cambio. Revisá los valores del script y el tipo de la columna."]);

            case 8120:
                return new ErrorExplanation(
                    "La consulta mezcla columnas agrupadas con otras que no lo están (error de GROUP BY)" + Quoted(message, " ") + ".",
                    ["Agregá esa columna al GROUP BY o usá una función de resumen (SUM, MAX...)."]);

            case 544:
                return new ErrorExplanation(
                    "Se intentó insertar un valor a mano en una columna que SQL numera sola (IDENTITY).",
                    ["Sacá esa columna del INSERT, o activá antes SET IDENTITY_INSERT para la tabla."]);

            case 2628:
                return new ErrorExplanation(
                    "Un texto es más largo de lo que entra en la columna" + TableColumn(message) + ".",
                    ["No se aplicó ningún cambio. Acortá el texto o revisá el tamaño de la columna."]);

            case 241:
            case 242:
                return new ErrorExplanation(
                    "Una fecha tiene un formato inválido o está fuera de rango.",
                    ["No se aplicó ningún cambio. Usá el formato AAAAMMDD (por ejemplo 20240131) para evitar confusiones entre día y mes."]);

            case 266:
            case 3902:
            case 3903:
                return new ErrorExplanation(
                    "El script maneja sus propias transacciones (BEGIN / COMMIT / ROLLBACK) y no coincide con la que abre la herramienta.",
                    ["No se aplicó ningún cambio. Sacá del script BEGIN TRAN, COMMIT y ROLLBACK: la herramienta ya protege la ejecución."]);

            case 226:
            case 574:
                return new ErrorExplanation(
                    "SQL Server no permite ejecutar esa instrucción dentro de una transacción (por ejemplo ALTER DATABASE o DBCC).",
                    ["Ejecutala sola, en un script aparte, sin otras instrucciones."]);

            case 50000:
                return new ErrorExplanation(
                    "El propio script (o un proceso de la base) devolvió este mensaje: «" + Clip(message) + "».",
                    ["Es un aviso hecho a propósito: leelo y corregí lo que pide."]);
        }

        return null;
    }

    /// <summary>Error 3169: backup de una versión de SQL más nueva que la del servidor.</summary>
    private static ErrorExplanation ExplainVersion(string message)
    {
        if (SqlVersionInfo.TryParseIncompatibleVersions(message, out var backup, out var server))
        {
            return new ErrorExplanation(
                $"Este backup se hizo en {SqlVersionInfo.Describe(backup)}, pero este servidor tiene {SqlVersionInfo.Describe(server)}. " +
                "SQL Server no permite restaurar un backup de una versión más nueva en una más vieja (al revés sí funciona).",
                VersionSteps(backup));
        }

        return new ErrorExplanation(
            "Este backup se hizo en una versión de SQL Server más nueva que la de este servidor, y no se puede restaurar acá " +
            "(SQL Server solo permite restaurar backups de la misma versión o de una más vieja).",
            VersionSteps(null));
    }

    internal static IReadOnlyList<string> VersionSteps(Version? backup)
    {
        var target = backup is null ? "esa versión o una más nueva" : $"{SqlVersionInfo.ProductName(backup)} o una más nueva";
        return
        [
            $"Restauralo en un servidor que tenga {target}.",
            "O pedí que te generen el backup desde una base con la misma versión que este servidor (o más vieja).",
            "O pedile a sistemas que actualicen este SQL Server."
        ];
    }

    // Errores que llegan sin número útil (p. ej. envueltos): se reconocen por el texto.
    private static ErrorExplanation? ExplainByText(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return null;

        if (message.Contains("incompatible with this server", StringComparison.OrdinalIgnoreCase)
            || message.Contains("no es compatible con este servidor", StringComparison.OrdinalIgnoreCase))
            return ExplainVersion(message);

        if (message.Contains("not enough space on the disk", StringComparison.OrdinalIgnoreCase)
            || message.Contains("No hay suficiente espacio en el disco", StringComparison.OrdinalIgnoreCase))
            return Explain(112, message);

        return null;
    }

    // «Incorrect syntax near 'xyz'» / «Sintaxis incorrecta cerca de 'xyz'»
    private static string Near(string message)
    {
        var m = Regex.Match(message, @"'([^']{1,40})'");
        return m.Success ? $" (cerca de «{m.Groups[1].Value}»)" : "";
    }

    private static string Quoted(string message, string prefix, bool wrap = true)
    {
        var m = Regex.Match(message ?? "", "['\"]([^'\"]{1,80})['\"]");
        if (!m.Success)
            return "";
        return wrap ? $"{prefix}(«{m.Groups[1].Value}»)" : $"{prefix}«{m.Groups[1].Value}»";
    }

    /// <summary>3201: SQL no pudo abrir el .bak. Se aclara según el código del sistema (2/3 no existe, 5 permisos…).</summary>
    private static ErrorExplanation ExplainBackupDevice(string message)
    {
        var path = Regex.Match(message ?? "", "'([^']{3,260})'");
        var where = path.Success ? $" «{path.Groups[1].Value}»" : "";
        var os = OsErrorCode(message);

        if (os is 2 or 3)
        {
            return new ErrorExplanation(
                $"SQL Server no encuentra el archivo{where}: la ruta no existe EN EL SERVIDOR.",
                [
                    "SQL abre el .bak desde el servidor, no desde tu PC: un archivo en tu Escritorio o Descargas no lo ve si el SQL está en otra máquina.",
                    "Copiá el .bak a una carpeta del servidor (o compartida y accesible para el servicio SQL) y volvé a elegirlo."
                ]);
        }

        if (os is 5)
        {
            return new ErrorExplanation(
                $"SQL Server no tiene permiso para usar el archivo{where}.",
                [
                    "El archivo lo abre la cuenta del servicio SQL, no tu usuario de Windows: esa cuenta tiene que poder leer y escribir en la carpeta.",
                    "Copiá el .bak a una carpeta del servidor (por ejemplo C:\\Backups) y volvé a intentar."
                ]);
        }

        return new ErrorExplanation(
            $"El servicio de SQL Server no pudo abrir el archivo de backup{where}.",
            [
                "Pasa cuando el archivo está en una carpeta que la cuenta del servicio SQL no puede leer (otra PC, escritorio, OneDrive).",
                "Copiá el .bak a una carpeta del propio servidor (por ejemplo C:\\Backups) y volvé a intentar.",
                "Verificá que el nombre de la ruta no tenga errores y que el archivo siga existiendo."
            ]);
    }

    private static ErrorExplanation ExplainFileAccess(string message, string action)
    {
        var os = OsErrorCode(message);
        if (os is 2 or 3)
        {
            return new ErrorExplanation(
                $"SQL Server no pudo {action}: la carpeta de destino no existe en el servidor.",
                ["Pedile a sistemas que creen esa carpeta, o restaurá moviendo los archivos a otra carpeta."]);
        }

        if (os is 5)
        {
            return new ErrorExplanation(
                $"SQL Server no pudo {action}: la cuenta del servicio SQL no tiene permiso en esa carpeta.",
                ["Pedile a sistemas que le den permiso de escritura a la cuenta del servicio SQL, o usá otra carpeta."]);
        }

        if (os is 112 or 39)
        {
            return new ErrorExplanation(
                $"SQL Server no pudo {action}: no hay espacio libre en el disco del servidor.",
                ["Liberá espacio en la unidad de datos o pedí que amplíen el disco."]);
        }

        return new ErrorExplanation(
            $"SQL Server no pudo {action} en el disco del servidor.",
            [
                "La carpeta de datos que usa la base no existe o la cuenta del servicio SQL no puede escribir ahí.",
                "Pedile a sistemas que revisen la carpeta de datos del servidor y sus permisos."
            ]);
    }

    // «Operating system error 5(...)» / «error del sistema operativo 5(...)»
    private static int? OsErrorCode(string? message)
    {
        var m = Regex.Match(message ?? "",
            @"(?:operating system error|error del sistema operativo)\D{0,12}(\d{1,5})", RegexOptions.IgnoreCase);
        return m.Success && int.TryParse(m.Groups[1].Value, out var n) ? n : null;
    }

    private static string Clip(string? message)
    {
        var t = (message ?? "").Trim();
        return t.Length <= 200 ? t : t[..199] + "…";
    }

    // «table 'dbo.CLI', column 'NOMBRE'» → « (tabla «dbo.CLI», columna «NOMBRE»)»
    private static string TableColumn(string? message)
    {
        var m = Regex.Match(message ?? "",
            @"(?:table|tabla)\s+'([^']+)',\s*(?:column|columna)\s+'([^']+)'", RegexOptions.IgnoreCase);
        return m.Success ? $" (tabla «{m.Groups[1].Value}», columna «{m.Groups[2].Value}»)" : "";
    }

    // «duplicate key value is (123)» / «valor de clave duplicada es (123)» → « Valor repetido: «123»»
    private static string DuplicateValue(string? message)
    {
        var m = Regex.Match(message ?? "", @"(?:duplicate key value is|valor de clave duplicada es)\s*\(([^)]{1,60})\)", RegexOptions.IgnoreCase);
        return m.Success ? $" Valor repetido: «{m.Groups[1].Value}»." : "";
    }

    // «…in database "X", table "dbo.T"…» → « (tabla «dbo.T»)»
    private static string ConflictTable(string? message)
    {
        var m = Regex.Match(message ?? "", "(?:table|tabla)\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase);
        return m.Success ? $" (tabla «{m.Groups[1].Value}»)" : "";
    }
}
