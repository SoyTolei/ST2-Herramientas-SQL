# Handoff — ST2 · Herramientas SQL (para Claude en VS Code)

Documento para continuar el trabajo con Claude (VS Code o línea de comandos). Abrí la carpeta raíz del repo como workspace y pegá a Claude el archivo [`PROMPT-INICIAL-CLAUDE.md`](PROMPT-INICIAL-CLAUDE.md) (está en esta misma carpeta `docs\`) o este handoff completo. Para una visión general (qué hace la app, cómo compilarla, cómo configurar las claves) está el [`README.md`](../README.md) de la raíz.

---

## 1. Qué es el proyecto

App **WinForms .NET 8** de uso interno ST2 / Operaciones (Bejerman + SQL Server).

Nombre del exe: **`ST2 - Herramientas SQL.exe`**

Funciones principales:
- Conexión a SQL (usuario `bejerman` + fallback Windows)
- Backup de bases Bejerman
- Restore de `.bak` (WITH REPLACE, ajuste de collation, detección de backups de un SQL más nuevo)
- Scripts frecuentes / consultas (con análisis en vivo y explicación por IA)
- Traza SQL
- Carteles de error en castellano (`SqlErrorExplainer`)
- Login con clave de acceso antes del Home
- (Legacy, sin acceso desde la UI) backup programado con el Programador de tareas de Windows

Público: mesas **SaaS**, **Sueldos** y **Técnica** (Argentina y Chile). Objetivo: usuarios sin conocimiento técnico profundo puedan traer bases / correr scripts sin asistencia técnica directa.

---

## 2. Rutas importantes

Todas relativas a la **raíz del repo** (la carpeta que contiene `SBBackup.sln`).

| Qué | Ruta |
|-----|------|
| Solución | `SBBackup.sln` |
| Proyecto | `SBBackup\SBBackup.csproj` |
| Pruebas (xunit) | `SBBackup.Tests\` |
| Publicación canónica | `publish\` → solo el `.exe` (no se versiona) |
| Script de publicación | `publicar.ps1` |
| Icono | `SBBackup\Assets\app.ico` (se regenera con `convertir-icono.ps1`) |
| Documentación | `README.md`, `CHANGELOG.md`, `docs\` (este archivo, el prompt inicial y `docs\img\` con las capturas) |
| Claves (plantilla) | `secrets.example.json` → ver [sección 6c](#6c-sesión-de-pulido-y-preparación-del-repo-versión-110) |
| Tareas de VS Code | `.vscode\tasks.json` (Compilar / Pruebas / Ejecutar / Publicar) |
| CI (opcional) | `.github\workflows\ci.yml` (compila y corre las pruebas; no usa secretos) |

**No usar** `dotnet publish` “pelado” sin single-file: llena `publish\` de DLLs. Siempre:

```powershell
.\publicar.ps1
```

Si `publicar.ps1` falla porque `publish` está bloqueado (exe abierto), cerrar la app y reintentar. `publicar.ps1` **borra y recrea** `publish\` en cada corrida: no guardar ahí nada que se quiera conservar.

---

## 3. Stack y convenciones

- C# / WinForms / `net8.0-windows`
- `Microsoft.Data.SqlClient`
- UI: `UiTheme.cs`, `Ui\CardSection.cs`, botones propios
- DPI: `UiTheme.ApplyDpiAwareScaling`, `ApplicationHighDpiMode=PerMonitorV2`
- Mensajes al usuario en español: `UserMessageSpanish.cs`
- Idioma de UI: español rioplatense (ingresá, podés, etc.)

---

## 4. Arquitectura UI (flujo)

```
Program.cs
  └─ LoginForm  (clave de acceso)
       └─ HomeForm  (conectar + menú)
            ├─ Form1              → Backup
            ├─ RestoreForm        → Restaurar
            ├─ QueryForm          → Consultas / scripts
            ├─ TraceForm          → Traza
            └─ ScheduleBackupForm → Programar backup (legacy: ya no hay botón que lo abra)
```

Excepción: `--run-scheduled-backup` **no** pide login (tarea programada). Ese camino, `ScheduleBackupForm`, `WindowsTaskSchedulerService` y `ScheduledBackup*` se dejaron en el código a propósito: pueden existir tareas de Windows ya creadas que llamen al exe con ese argumento. No borrarlos sin confirmar que ya no queda ninguna.

---

## 5. Archivos clave por área

### Acceso / login
- `SBBackup\LoginForm.cs` — UI login (logo + ST2 + tarjeta, sin barra naranja)
- `SBBackup\Services\AppAccessGate.cs` — PBKDF2 (hash embebido, no texto plano)
- La clave de acceso a la UI **no se documenta acá**: en el código solo existe su hash. Pedírsela a quien mantiene la herramienta.

Para cambiarla: regenerar hash PBKDF2 (SHA256, 100000 iteraciones, mismo salt de `AppAccessGate`) y actualizar `ExpectedHash`. Ojo: es una traba disuasoria, no seguridad fuerte (el hash está dentro del exe, y con un salt fijo se puede atacar por fuerza bruta sin conexión).

### Conexión SQL
- `Services\SqlConnectionHelper.cs` — intentos auth/encrypt + variantes locales en error 26
- `Services\ConnectionStringFactory.cs` — `tcp:` en remoto; **sin** forzar TCP en local; `MultiSubnetFailover` **solo si** DataSource usa TCP
- `Services\SqlConnectionProbe.cs` — probe + no reintentar en error 26
- `Services\BejermanSqlDefaults.cs` — user SQL `bejerman`; la **clave ya no está en el código**: sale de `Services\LocalSecrets.cs` (ver sección 6c). Sin clave, el intento «usuario bejerman» se saltea y quedan los intentos con autenticación de Windows.
- `Services\BejermanRegistry.cs` — Server ODBC / UNC desde registro Bejerman
- `Services\AppSession.cs` — sesión global de conexión

### Catálogo Bejerman / nombres de ejercicio
- `Services\BejermanDatabaseCatalogBuilder.cs`
- `Services\BejermanDatabaseRules.cs` — tipos (Manager / Gestión / Contabilidad General)
- `Services\EjeExerciseLinkService.cs` — `manager..EJE` → `eje_descrip`
- `Services\SbdaPrefixExerciseLinker.cs` — `SBDAFACI` → `FACI0031`
- `Services\ManagerEmpLookup.cs` — `manager..EMP`
- `Services\ExerciseDisplayHelper.cs`

**Bug corregido:** parseo de `FACI0031` tomaba `FACI003`+`1` en vez de `FACI`+`0031`. Ahora prioriza **4 dígitos** finales. Si EJE no resuelve, muestra `Ejercicio N`.

### Backup / Restore
- `Form1.cs` — grilla backup; cancelación al cerrar form (evita `ObjectDisposedException`)
- `Services\BackupCoordinator.cs`
- `RestoreForm.cs` — **acumula** `.bak` de varias carpetas (ya no reemplaza la lista)
- `Services\RestoreCoordinator.cs` — restore + `AlignDatabaseDefaultCollationAsync`

### Otros
- `Services\FrequentQueries.cs` — scripts (incl. collation)
- `Services\QueryAiExplainer.cs` — explicación IA (Groq; modelo migrado). La API key sale de `LocalSecrets` (o de `appsettings.local.json` / `%LocalAppData%\ST2`); sin clave la función avisa que no está configurada.
- `Services\LocalSecrets.cs` — lee los secretos incrustados en el exe al compilar (ver 6c)
- `Ui\AppIcon.cs` — icono embebido / Assets / exe
- `UiTheme.cs` — paleta naranja, headers, DPI, grillas y diálogos compartidos

---

## 6. Historial de problemas ya resueltos (importante)

1. **Login UI** — botones rotos / “--” / logo cortado / barra naranja. Quedó login simple sin header naranja.
2. **publish lleno de DLLs** — fue por `dotnet publish` sin single-file; no por la clave. Usar `publicar.ps1`.
3. **Clave de acceso “no andaba”** — a veces era un exe viejo o se tipeaba incompleta (símbolos al final). Hash verificado OK.
4. **SQL error 26** — no encuentra instancia (SQL Browser UDP 1434). App saltea reintentos inútiles de auth y prueba `.\INSTANCIA` / `localhost\…` en local.
5. **MultiSubnetFailover + local** — ArgumentException: MSF solo con TCP. MSF desactivado si no hay `tcp:`.
6. **Nombre de ejercicio vacío** en Contabilidad General — fix parseo 4 dígitos + link SBDA/SBDP.
7. **ObjectDisposedException en Form1** — cerrar Backup mientras cargaba bases → MessageBox sobre form disposed. Ahora cancela y no muestra UI si está cerrado.
8. **Restore borra lista** al elegir otra carpeta — ahora **suma** archivos (omite duplicados).

---

## 6b. Cambios posteriores (sesión VS Code)

- `Services\BejermanDatabaseNaming.cs` — **único** lugar que parsea `PREFIJO####` (antes `\d{4}$` repetido en 4 archivos). Tolera sufijo de copia (`FACI0031_OLD`, `-bak`, ` copia`); `SBDAMODE01___` sigue sin ser ejercicio.
- `RestoreForm.cs` — botones **Quitar seleccionada** / **Limpiar lista** y tecla **Supr** sobre la grilla.
- `SqlConnectionHelper.BuildConnectFailure` — error 26 con mensaje distinto para PC local / servidor remoto / `HOST,puerto`.
- `SqlFileTransfer.TryDeleteServerFileAsync` — no usa `xp_cmdshell` si el path trae metacaracteres de cmd.
- Tests: `SBBackup.Tests\` (xunit). Correr con `dotnet test SBBackup.Tests\SBBackup.Tests.csproj`. `publicar.ps1` no los toca.
- **Clasificación Tipo (corregido):** `BejermanDatabaseRules.IsContabilidadRow` es la única regla. Prioridad: ejercicio vinculado SBDA / `base#` → Contabilidad; prefijo `SJ`/`SBDA`/`SBDP` → NO es contabilidad (aunque termine en 4 dígitos); recién después `PREFIJO####`. Antes `FormatTipoCelda`, el nombre y la resolución EJE preguntaban primero por los 4 dígitos. Tests en `BejermanDatabaseClassificationTests`.

- **DPI / tamaño de ventanas (corregido):** `UiTheme.ApplyDpiAwareScaling(this)` debe llamarse al **final** del constructor, después de `BuildUi()`. Antes se llamaba al principio: corría sin controles, se daba por "ya escalado" y los px fijos quedaban chicos frente al texto (login sin botón, Home con header cortado, a 125/150 %). `ApplyDpiAwareScaling` además da `ColumnStyle` 100 % a los `TableLayoutPanel` de 1 columna sin estilo (si no, la columna AutoSize se ensancha y nunca vuelve a achicarse → contenido fuera de la ventana).
- `Min/MaximumSize` de un Form miden la ventana **completa** (con borde y barra de título), no el área útil: no usarlos para fijar el tamaño del login.
- `CardSection.SetTransparentBackground`: `CheckedListBox` no admite `BackColor = Transparent`; eso rompía "Programar backups automáticos" al abrirla.
- Login: botón "Ingresar" naranja (`Primary`), `Dock = Right` (con `Anchor` se achicaba a un cuadrado a 125 %).
- Cómo revisar la UI sin teclear ni capturar pantalla: render con `Control.DrawToBitmap` desde un proyecto aparte que referencia `SBBackup.csproj` (modos PerMonitorV2 y `DpiUnaware` para simular 100 %).
- (Falsa alarma) El "recorte" de los botones de Programar backups era un error del arnés de capturas: `DrawToBitmap` dibuja la ventana COMPLETA, el bitmap debe medir `form.Width x form.Height`, no `ClientSize`.
- **Progreso fiable (Backup / Restore):** `Ui\ProgressSession` + `Services\RateEstimator` + `Ui\OrangeProgressBar`.
  - % = trabajo real (bytes) hecho/total de la etapa, no pasos iguales. Backup: etapa 1 = backup SQL pesado por tamaño de cada base (`sys.master_files`), etapa 2 = ZIP por bytes escritos. Restore: pesado por tamaño del .bak, avance dentro de cada base = % de SQL.
  - Tiempo restante = velocidad real de los últimos 60 s (no regla de tres), se refresca cada 1 s, y dice «calculando…» hasta tener ≥ 8 s y ≥ 2 % medidos. Fases sin % real (preparar, ajustes post-restore, borrar temporales) → barra indeterminada.
  - El reloj se pausa mientras el usuario lee la confirmación del restore.
  - `UiTheme.FormatProgressStatus` (usado por QueryForm) ya no extrapola un tiempo restante.
  - `BackupProgressUpdate.Percent` queda como general aproximado (lo usa el backup previo de QueryForm); la barra del Backup usa los campos de etapa.
- **Aplicar script (QueryForm) rehecho:**
  - `Ui\DatabasePicker`: selector con buscador (nombre, razón social, código de base, tipo; sin tildes; multi-término). **Nunca arranca con una base elegida** (antes quedaba `manager` por defecto): hay que elegirla a propósito; con la lista abierta sin escribir no hay nada resaltado, así un Enter apurado no elige nada. `manager` va primero, con etiqueta gris oscuro discreta.
  - Barra de destino: etiqueta de tipo + nombre + base física.
  - Franja de análisis en vivo (debounce 350 ms) bajo el editor: líneas, sentencias, operaciones, tablas, y avisos de `QueryAnalyzer` (UPDATE/DELETE sin WHERE, TRUNCATE, DROP…), que antes sólo salían en el diálogo de confirmación.
  - `Ui\SqlTextBox` + `LineNumberGutter`: numeración de líneas (el cuadro sigue siendo un `TextBox`).
  - Progreso con `ProgressSession`: backup previo con bytes reales; la ejecución de la query es indeterminada (no se puede saber cuánto tarda) + tiempo transcurrido.
  - Se eliminó código muerto: grilla y combo de empresa ocultos, `PinManagerRowFirst`, `EnsureGridSelection`, etc.
- **Backup (Form1) reordenado:**
  - Empresa: `DatabasePicker` con buscador (`DatabasePickerItem` genérico: título/subtítulo/etiqueta/`Payload`; `ItemNoun` para el pie). La tarjeta de 128 px pasó a una línea → la lista gana filas (≈10 vs 7); la ventana abre más alta (740).
  - Lista: barra con buscador de texto, contador «N de M marcadas», botones «Marcar visibles / Quitar visibles» (antes sólo en el clic derecho); columna **Tamaño** (`BackupCoordinator.ReadDatabaseSizesAsync`, una sola consulta a `sys.master_files`, informativa) con orden propio; columna Tipo como etiqueta (`Ui\TypeChip`, compartida con el selector).
  - **Regla nueva:** `GetSelectedRows()` devuelve TODAS las marcadas (`_rows.Where(Selected)`), aunque el filtro de empresa/texto las oculte (antes las ocultas se salteaban sin aviso). Resumen junto al botón: «Se van a respaldar N bases · X GB · k marcadas fuera del filtro actual (también se respaldan)» + tooltip con la lista.
  - `BejermanDatabaseRules.DisplayNameWithCompany`: los ejercicios muestran «Razón social · Ejercicio N» (en Backup y en el selector de Aplicar script); gestión/sueldos/manager no duplican.
  - `UiTheme.CreateToolbarButton` compartido (Restore y Backup).
  - Ojo: ocultar la fila actual de una `DataGridView` lanza excepción → `_grid.CurrentCell = null` antes de filtrar.
- **Carteles de error entendibles:**
  - `Services\SqlErrorExplainer` traduce errores de SQL Server (por número o por texto) a «Motivo» + «Cómo resolverlo» en castellano: versión incompatible (3169), archivo no es backup / dañado (3143, 3241), servicio SQL no puede abrir el .bak (3201), carpeta de datos (5133/5123), base en uso (3101/3102), permisos (3110, 262, 229…), disco lleno (3257, 112, 1105), log lleno, login (18456), timeout, y errores de scripts (102, 207, 208, 2627, 547, 515…). Pura y testeable (`SqlErrorExplainerTests`).
  - `UserMessageSpanish.FriendlyError(mensaje, ex, sugerenciaGenerica?)`: si el error se reconoce muestra Motivo + Cómo resolverlo (y NO el consejo genérico); si no, el consejo genérico. Siempre agrega «Detalle técnico (para soporte)». Lo usan todos los carteles de la app (~24 llamadas).
  - **Restore, versión de SQL:** `RESTORE HEADERONLY` trae `SoftwareVersionMajor/Minor/Build`; se compara con `SERVERPROPERTY('ProductVersion')` (`SqlVersionInfo.IsBackupNewerThanServer`: un backup de un SQL más nuevo NO se restaura en uno más viejo; el build/CU no importa). Se avisa al elegir el archivo (fila roja «No compatible» + tooltip), se bloquea «Restaurar» con un cartel claro antes de tocar nada, y `AnalyzeAsync` lanza `BackupVersionIncompatibleException` como red de seguridad (servidores remotos).
- **Carteles de error, ampliación (backup / restore / scripts):**
  - `SqlErrorExplainer` ahora cubre ~80 números de error: rutas de backup (3201 distingue por código del SO: 2/3 «no existe EN EL SERVIDOR», 5 «permisos de la cuenta del servicio»), carpetas de datos (5120/5133/3156), base inexistente/offline/solo lectura (911, 942, 3906), conexión perdida (-1, 53, 10054, 10060…), y más errores de scripts (105, 109/110/213, 137, 209, 544, 2628, 241/242, 266/3902/3903, 226/574, 50000 = RAISERROR propio…). Extrae datos del mensaje (tabla/columna, valor duplicado, nombre de variable). Español e inglés (por número, no por idioma del servidor).
  - También explica errores de Windows por tipo (UnauthorizedAccess, DirectoryNotFound, FileNotFound, PathTooLong, archivo en uso).
  - **Dónde falló**: `UserMessageSpanish.TagContext/TagWhere` anotan en `Exception.Data` (NO cambian el tipo de la excepción, para no romper los `catch` por tipo) y `FriendlyError` lo muestra. Backup: «Falló al respaldar «X» (base 2 de 5)»; Restore: «Falló al restaurar «X» (base 3 de 5). Las 2 anteriores sí se restauraron; las 2 siguientes no se intentaron».
  - **Scripts**: `QueryRunnerCoordinator.SplitBatches` ahora devuelve `(Sql, StartLine)`; al fallar un bloque se calcula la línea real del script completo («Dónde: línea 12 del script → SELECT …») y `QueryForm.HighlightFailedLine` la deja seleccionada en el editor (`Data["ST2.ScriptLine"]`). Si el error viene de un procedimiento almacenado no se informa línea (sería la del procedimiento).
  - Se sacaron los `ex.Message` crudos de: abrir archivo .sql, listar bases (Aplicar script), PeekNote del restore y explicación por IA.
  - Tests: `ErrorMessagesAmpliadoTests` (212 en total).
- El arnés de capturas (`DrawToBitmap`) vive fuera del repo y se rehace si hace falta (ver 6c, último punto).
- Se quitó el botón «Programar backups automáticos» de la pantalla Backup. `ScheduleBackupForm`, `WindowsTaskSchedulerService` y `--run-scheduled-backup` siguen en el código (sin uso desde la UI) por si ya hay tareas creadas.

---

## 6c. Sesión de pulido y preparación del repo (versión 1.1.0)

### Pantallas y DPI
- **Home en varios monitores (era el «el menú queda rarísimo»).** Los forms se construyen con el DPI del monitor **principal**; si la ventana se abría en otro monitor con distinto DPI quedaba ≈1,25× más grande (Home) o con una columna mal escalada. Arreglo: `UiTheme.BindFixedFormScreenFit(form, anchoLógico, altoLógico)` fija el tamaño LÓGICO del área útil y lo recalcula en `Load` / `Shown` / `DpiChanged` con el DPI real del monitor donde está. Lo usan Home (520×580) y Login (420×320). Los forms de tamaño fijo **no deben** tener `MinimumSize` / `MaximumSize`: miden la ventana completa y la clavan al tamaño calculado con el monitor principal.
- Una `TableLayoutPanel` cuya **última columna es `Absolute`** y lleva texto se puede achicar de más al cambiar de monitor (en Traza, «Ampliar» se veía «Ampl»). Usar `SizeType.AutoSize` en esa columna y `AutoSize = true` en el control.
- **Diálogos propios** (confirmación de backup, editor ampliado, resultados, explicación por IA, IA ampliada de Traza): `UiTheme.PrepareDialog(dialog, anchoLógico, altoLógico, minAncho, minAlto)` = `ApplyDpiAwareScaling` + `BindDialogSize`. Abren con el tamaño diseñado a 100 % (×1,25 a 125 %), acotados al área de trabajo y centrados sobre su ventana.
- **Grillas** (`UiTheme.StyleDataGrid`): `FitColumnMinimumsToHeaders` evita encabezados cortados («Tam…», «No com…») midiendo el texto real, y `FitGridRowHeight` calcula el alto de fila según fuente y DPI (a 125 % un alto fijo recortaba las letras con cola: g, y, p). Las grillas de resultados de scripts usan lo mismo (`QueryForm.CreateResultGrid`).
- **Restore**: ventana de 780 de ancho lógico. La franja de resumen sobre la grilla pasa a una versión compacta si no entra completa (el tooltip trae el texto entero). Ojo: no reasignar `Label.Text` desde el `SizeChanged` del propio label dentro de un `TableLayoutPanel` (el label queda con su tamaño por defecto de 100×23); por eso el reajuste escucha el `SizeChanged` del form.
- **Traza**: alturas 22 / 132 / 50 % / 50 % / 26 (grilla de eventos más alta) y tarjeta de IA sin barra de scroll espuria. **Backup**: el cartel de confirmación ya no corta la segunda línea.
- `Ui\NavRowControl`: título y subtítulo centrados verticalmente.

### Claves fuera del código (importante)
- Antes la clave SQL estándar de Bejerman y la API key de Groq estaban escritas en el código (y en este handoff). Ahora **no hay ningún secreto en el repo**:
  - `Services\LocalSecrets.cs` lee un JSON incrustado en el exe (recurso `ST2.secrets.json`, claves `sqlPassword` y `aiApiKey`). Si no está, los valores quedan vacíos y la app degrada sin romperse: no se intenta el usuario `bejerman`, la explicación por IA avisa que no está configurada, y el script «Crear usuario BEJERMAN» trae el marcador `<INGRESAR CLAVE>` (da error de sintaxis si se ejecuta sin editar, en vez de crear un sysadmin con una clave inventada).
  - El JSON sale de `%USERPROFILE%\.st2\secrets.json` (**fuera** del repo) y se incrusta al compilar (`SBBackup.csproj`; propiedad `St2SecretsFile` para usar otra ruta). Plantilla: `secrets.example.json` en la raíz.
  - `SBBackup.Tests\RepositoryHygieneTests` recorre los archivos de texto del repo buscando patrones de claves (Groq / OpenAI / AWS / GitHub / llaves privadas) y los secretos reales de la PC donde corre; falla si encuentra alguno. No quitar esa prueba.
  - El exe **contiene** esas claves: no adjuntarlo a releases públicos.
- Pruebas: **227** (`dotnet test SBBackup.Tests\SBBackup.Tests.csproj`), incluidas `LocalSecretsTests` y `RepositoryHygieneTests`.

### Repo y publicación
- Se agregaron `.gitignore`, `.gitattributes`, `.editorconfig`, CI mínima (`.github\workflows\ci.yml`), tareas de VS Code, `README.md`, `CHANGELOG.md` y `docs\` (este handoff, el prompt inicial, `PUBLICAR.md` y las capturas).
- El repositorio se publica **desde otra PC** (zip → GitHub), idealmente **privado**. Pasos en [`PUBLICAR.md`](PUBLICAR.md). La subida por arrastre en la web de GitHub ignora `.gitignore`: por eso los secretos no están dentro de la carpeta en ningún momento.

### Cómo se revisa la UI sin teclear ni capturar pantalla
- Proyecto aparte (fuera del repo) que referencia `SBBackup.csproj` y usa `AssemblyName` = `SBBackup.Tests` para ver los tipos `internal` (`InternalsVisibleTo`). Construye cada form, le inyecta datos de ejemplo por reflexión (campos privados como `_files` / `_filePreviews`), lo muestra con `Opacity = 0` y lo dibuja con `Control.DrawToBitmap` (el bitmap mide `form.Width × form.Height`). Se prueba en PerMonitorV2 y en `DpiUnaware` (simula 100 %).
- Nunca disparar desde ahí acciones que salgan a servicios externos (por ejemplo la explicación por IA, que llama a Groq).
- Las capturas de `docs\img\` se generaron así, con datos de ejemplo (`SRV-DEMO\SQL2019`).

---

## 7. Cómo build / debug en VS Code

Requisitos: **.NET 8 SDK**.

```powershell
# Build
dotnet build "SBBackup\SBBackup.csproj" -c Release

# Pruebas (xunit)
dotnet test "SBBackup.Tests\SBBackup.Tests.csproj"

# Correr (debug)
dotnet run --project "SBBackup\SBBackup.csproj"

# Publicar exe único
.\publicar.ps1
```

Los mismos comandos están como tareas en `.vscode\tasks.json` (Terminal → Ejecutar tarea…).

Exe de distribución: `publish\ST2 - Herramientas SQL.exe` (~70 MB). Se compila con las claves de `%USERPROFILE%\.st2\secrets.json` si ese archivo existe (ver 6c); si no, sale sin claves.

---

## 8. Carpetas que Claude NO necesita “tocar” (salvo limpieza)

- `SBBackup\bin\`, `SBBackup\obj\`, `SBBackup.Tests\bin\`, `SBBackup.Tests\obj\` (compilación; se regeneran solas)
- `publish\` (salida; regenerar con `publicar.ps1`)

Ninguna de esas carpetas se versiona (`.gitignore`). Sí importa el código en `SBBackup\`, `SBBackup.Tests\` y los scripts de la raíz (`publicar.ps1`, `convertir-icono.ps1`).

---

## 9. Preferencias del usuario (seguirlas)

- Responder en **español**
- Publicar en `publish\` con **un solo exe**
- UI práctica para mesas no técnicas
- No commitear ni subir nada a GitHub salvo que lo pidan: quien mantiene la herramienta publica el código por su cuenta, desde otra PC
- Nunca escribir claves, contraseñas ni API keys en el repo, en la documentación ni en mensajes; viven solo en `%USERPROFILE%\.st2\secrets.json`
- Clave de acceso: disuasoria (hash), no seguridad fuerte
- No inventar nombres de ejercicio: preferir `eje_descrip`; fallback `Ejercicio N`

---

## 10. Posibles próximos temas (si preguntan)

- **Backup previo automático al restaurar** cuando ya existe una base con el mismo nombre (sobre todo `manager`): hoy el cartel avisa que se reemplaza; hay que definir y probar el comportamiento con un servidor real.
- Icono nuevo y tono de naranja corporativo oficial (hoy `UiTheme` usa un naranja aproximado): necesita los archivos de marca.
- Renombrar `Form1` → `BackupForm` (solo prolijidad; hoy el nombre no dice qué hace).
- Más patrones de nombres de base fuera de `PREFIJO####`
- Mejorar mensaje/UX si SQL Browser está caído en remoto (`HOST,puerto`)
- Más pruebas sobre el parseo EJE (`FACI0031`, etc.) y sobre `SqlErrorExplainer` con errores reales de usuarios
- Decidir una licencia (hoy el repo es de uso interno y no incluye `LICENSE`)

---

## 11. Prompt corto para pegar a Claude

Ver archivo hermano: **[`PROMPT-INICIAL-CLAUDE.md`](PROMPT-INICIAL-CLAUDE.md)** (en esta misma carpeta `docs\`).
