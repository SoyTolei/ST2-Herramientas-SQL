# Handoff — ST2 · Herramientas SQL (para Claude en VS Code)

Documento para continuar el trabajo **fuera de Cursor**. Abrí esta carpeta como workspace en VS Code y pegá a Claude el archivo `PROMPT-INICIAL-CLAUDE.md` (o este handoff completo).

---

## 1. Qué es el proyecto

App **WinForms .NET 8** de uso interno ST2 / Operaciones (Bejerman + SQL Server).

Nombre del exe: **`ST2 - Herramientas SQL.exe`**

Funciones principales:
- Conexión a SQL (usuario `bejerman` + fallback Windows)
- Backup de bases Bejerman
- Restore de `.bak` (WITH REPLACE, ajuste de collation)
- Scripts frecuentes / consultas
- Traza SQL
- Backup programado (Task Scheduler)
- Login con clave de acceso antes del Home

Público: mesas **SaaS**, **Sueldos** y **Técnica** (Argentina y Chile). Objetivo: usuarios sin conocimiento técnico profundo puedan traer bases / correr scripts sin asistencia técnica directa.

---

## 2. Rutas importantes

| Qué | Ruta |
|-----|------|
| Raíz del repo | `…\TEST EXES\ST2 - Herramientas SQL\` |
| Proyecto | `SBBackup\SBBackup.csproj` |
| Publicación canónica | `publish\` → solo el `.exe` |
| Script de publicación | `publicar.ps1` |
| Icono | `SBBackup\Assets\app.ico` |

**No usar** `dotnet publish` “pelado” sin single-file: llena `publish\` de DLLs. Siempre:

```powershell
.\publicar.ps1
```

Si `publicar.ps1` falla porque `publish` está bloqueado (exe abierto), cerrar la app y reintentar.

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
            └─ ScheduleBackupForm → Programar backup
```

Excepción: `--run-scheduled-backup` **no** pide login (tarea programada).

---

## 5. Archivos clave por área

### Acceso / login
- `SBBackup\LoginForm.cs` — UI login (logo + ST2 + tarjeta, sin barra naranja)
- `SBBackup\Services\AppAccessGate.cs` — PBKDF2 (hash embebido, no texto plano)
- Clave actual de acceso UI: **`bejerman**`** (dos asteriscos al final)
- Clave anterior: `banfield` (ya no vale)

Para cambiar la clave: regenerar hash PBKDF2 (SHA256, 100000 iteraciones, mismo salt de `AppAccessGate`) y actualizar `ExpectedHash`.

### Conexión SQL
- `Services\SqlConnectionHelper.cs` — intentos auth/encrypt + variantes locales en error 26
- `Services\ConnectionStringFactory.cs` — `tcp:` en remoto; **sin** forzar TCP en local; `MultiSubnetFailover` **solo si** DataSource usa TCP
- `Services\SqlConnectionProbe.cs` — probe + no reintentar en error 26
- `Services\BejermanSqlDefaults.cs` — user SQL `bejerman` + password (acordado sistemas)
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
- `Services\QueryAiExplainer.cs` — explicación IA (Groq; modelo migrado)
- `Ui\AppIcon.cs` — icono embebido / Assets / exe
- `UiTheme.cs` — colores TR/Bejerman naranja, headers, DPI

---

## 6. Historial de problemas ya resueltos (importante)

1. **Login UI** — botones rotos / “--” / logo cortado / barra naranja. Quedó login simple sin header naranja.
2. **publish lleno de DLLs** — fue por `dotnet publish` sin single-file; no por la clave. Usar `publicar.ps1`.
3. **Clave `bejerman**` “no andaba”** — a veces exe viejo o faltaban los `**`. Hash verificado OK.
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
- Se quitó el botón «Programar backups automáticos» de la pantalla Backup. `ScheduleBackupForm`, `WindowsTaskSchedulerService` y `--run-scheduled-backup` siguen en el código (sin uso desde la UI) por si ya hay tareas creadas.

---

## 7. Cómo build / debug en VS Code

Requisitos: **.NET 8 SDK**.

```powershell
# Build
dotnet build "SBBackup\SBBackup.csproj" -c Release

# Correr (debug)
dotnet run --project "SBBackup\SBBackup.csproj"

# Publicar exe único
.\publicar.ps1
```

Exe de distribución: `publish\ST2 - Herramientas SQL.exe` (~70 MB).

---

## 8. Carpetas que Claude NO necesita “tocar” (salvo limpieza)

- `SBBackup\bin\`, `SBBackup\obj\`
- `_hashcheck\` (temporal de prueba de hash; se puede borrar)
- `publish\` (salida; regenerar con `publicar.ps1`)

Sí importa el código en `SBBackup\` y scripts raíz (`publicar.ps1`, etc.).

---

## 9. Preferencias del usuario (seguirlas)

- Responder en **español**
- Publicar en `publish\` con **un solo exe**
- UI práctica para mesas no técnicas
- No commitear salvo que lo pidan
- Clave de acceso: disuasoria (hash), no seguridad fuerte
- No inventar nombres de ejercicio: preferir `eje_descrip`; fallback `Ejercicio N`

---

## 10. Posibles próximos temas (si preguntan)

- Quitar fila de restore individual (hoy hay acción “Reemplaza/Nueva” pero la lista se limpia al… verificar si hay botón quitar por fila)
- Más patrones de nombres de base fuera de `PREFIJO####`
- Mejorar mensaje/UX si SQL Browser está caído en remoto (`HOST,puerto`)
- Tests unitarios del parseo EJE (`FACI0031`, etc.)

---

## 11. Prompt corto para pegar a Claude

Ver archivo hermano: **`PROMPT-INICIAL-CLAUDE.md`**.
