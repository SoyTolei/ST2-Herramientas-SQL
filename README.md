# ST2 · Herramientas SQL

Aplicación de escritorio para Windows (WinForms · .NET 8) que permite a las mesas de ayuda **respaldar, restaurar y consultar bases Bejerman en SQL Server** sin usar SQL Server Management Studio.

Está pensada para personas sin conocimientos técnicos de SQL: los pasos son guiados y, cuando algo falla, los carteles explican **qué pasó y cómo seguir** en castellano, en vez de mostrar el error crudo del servidor.

> **Uso interno** de las mesas SaaS, Sueldos y Técnica (Argentina y Chile).
> Versión actual: **1.1.0** · ver [CHANGELOG](CHANGELOG.md).

<p align="center">
  <img src="docs/img/inicio.png" alt="Pantalla de inicio: conexión al servidor SQL y menú" width="360">
</p>

*Las capturas de este documento usan datos de ejemplo.*

---

## Qué hace

### Backup de bases
- Se elige la **empresa** con un selector con buscador (por nombre, razón social, código de base o tipo) y se marcan las bases a respaldar: Manager, Gestión, Sueldos, Contabilidad General…
- La lista tiene filtro de texto, «Marcar visibles / Quitar visibles», **tamaño** de cada base y un resumen antes de empezar («Se van a respaldar 3 bases · 4,2 GB»), que también avisa si hay bases marcadas que el filtro actual oculta.
- Genera los `.bak` y los comprime en un ZIP en la carpeta elegida, que se abre al terminar. Funciona con servidores locales y remotos: si el servidor no comparte carpetas, el archivo se trae por la propia conexión SQL.
- Barra de progreso **fiable**: avanza según los bytes reales y el tiempo restante sale de la velocidad medida, no de una regla de tres.

<p align="center">
  <img src="docs/img/backup.png" alt="Backup de bases" width="760">
</p>

### Restaurar bases
- Se pueden **sumar archivos `.bak` de distintas carpetas**; la app los lee y muestra para cada uno: nombre de la base, tamaño, fecha del backup, si el idioma (collation) coincide con el del servidor y si la base **ya existe** (se reemplaza) o es **nueva**.
- Si un backup viene de un SQL Server **más nuevo** que el del servidor, se marca en rojo como «No compatible» y se bloquea la restauración antes de tocar nada (SQL Server no puede restaurar «hacia atrás»).
- Las diferencias de idioma se ajustan solas al restaurar; antes de reemplazar una base se pide confirmación.
- Si falla una base, el cartel dice cuál era, cuántas se restauraron antes y cuántas quedaron sin intentar.

<p align="center">
  <img src="docs/img/restaurar.png" alt="Restaurar bases" width="700">
</p>

### Aplicar script / query
- Selector de base de destino con buscador. **Nunca arranca con una base elegida**: hay que elegirla a propósito.
- Editor con numeración de líneas, menú de scripts **Frecuentes**, botón para adjuntar un `.sql` y una **franja de análisis en vivo**: líneas, sentencias, operaciones, tablas y avisos como «DELETE sin WHERE: borra TODAS las filas».
- Si el script modifica datos, ofrece un **backup previo** de la base.
- Si un bloque falla, el cartel explica el motivo y marca la **línea** del script donde ocurrió.
- Opcional: «¿Qué hace este script?» pide una explicación a una IA (ver [Claves y configuración](#claves-y-configuración)).

<p align="center">
  <img src="docs/img/aplicar-script.png" alt="Aplicar script o query" width="700">
</p>

### Traza SQL
- Muestra en vivo errores y avisos, sentencias T-SQL, auditoría de seguridad y sesiones, con filtro por nombre de equipo, pausa y exportación.
- Usa una sesión de Extended Events (`ST2_SqlTrace`, en memoria) que la app crea al iniciar y elimina al detener. Requiere permiso `ALTER ANY EVENT SESSION` (lo tiene `sysadmin`).
- Para los errores, el panel **Análisis IA** explica qué significan (opcional).

<p align="center">
  <img src="docs/img/traza.png" alt="Traza SQL" width="760">
</p>

### Carteles de error en castellano
`SqlErrorExplainer` traduce unos 80 errores de SQL Server (backup, restore, permisos, disco, conexión, scripts…) a **Motivo** y **Cómo resolverlo**, y todos los carteles agregan **Dónde falló** y un **Detalle técnico** para pasarle a soporte. Funciona por número de error, así que sirve con el servidor en español o en inglés.

### Acceso
Antes del menú se pide una clave de acceso (`LoginForm`). Es una traba disuasoria, no seguridad fuerte: ver [Notas](#notas).

<p align="center">
  <img src="docs/img/login.png" alt="Pantalla de acceso" width="300">
</p>

---

## Requisitos

| Para… | Hace falta |
|-------|------------|
| **Usar** la herramienta | Windows 10/11 y el archivo `ST2 - Herramientas SQL.exe` (un solo archivo, trae .NET incluido), con acceso de red al SQL Server. |
| **Compilar / desarrollar** | Windows, [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) y, opcionalmente, VS Code con *C# Dev Kit* (`.vscode\extensions.json` lo recomienda) o Visual Studio 2022. |

En el servidor SQL, la herramienta espera un usuario con permisos amplios (`sysadmin`, como el usuario estándar de Bejerman): hace `BACKUP`/`RESTORE`, lee archivos por `OPENROWSET BULK` y, en la traza, maneja sesiones de Extended Events.

## Compilar, probar y publicar

```powershell
dotnet build SBBackup.sln -c Release                 # compilar
dotnet test  SBBackup.Tests\SBBackup.Tests.csproj    # pruebas (xunit)
dotnet run --project SBBackup\SBBackup.csproj        # correr en modo desarrollo

.\publicar.ps1          # genera publish\ST2 - Herramientas SQL.exe (win-x64, un solo archivo)
.\publicar.ps1 -x86     # variante de 32 bits, para PCs muy viejas
```

- **No** uses `dotnet publish` «pelado»: sin las opciones de `publicar.ps1` llena `publish\` de DLLs. El script **borra y recrea** `publish\` en cada corrida.
- En VS Code las mismas acciones están en *Terminal → Ejecutar tarea…* (`.vscode\tasks.json`).
- `.github\workflows\ci.yml` compila y corre las pruebas en GitHub Actions; no usa secretos y no genera el `.exe`.

## Claves y configuración

### Claves: no están en el repositorio

Hay dos datos sensibles que **no** forman parte del código:

| Clave del JSON | Para qué sirve |
|----------------|----------------|
| `sqlPassword` | Clave del usuario SQL estándar de Bejerman (`bejerman`): la usa la conexión y el script «Crear usuario BEJERMAN». |
| `aiApiKey` | API key del proveedor de IA (Groq, compatible con OpenAI) para «¿Qué hace este script?» y el análisis de la traza. |

Cómo configurarlas en la PC donde se compila:

1. Copiá [`secrets.example.json`](secrets.example.json) a `%USERPROFILE%\.st2\secrets.json` (en tu perfil de Windows, **fuera de esta carpeta**).
2. Completá los valores.
3. Compilá (`dotnet build` o `.\publicar.ps1`): se **incrustan en el .exe** al compilar. Para usar otra ruta: `dotnet build -p:St2SecretsFile=C:\ruta\secrets.json`.

Si el archivo no existe, todo compila y funciona igual, pero: no se prueba el usuario estándar de Bejerman (solo autenticación de Windows), la explicación por IA avisa que no está configurada y el script «Crear usuario BEJERMAN» trae el marcador `<INGRESAR CLAVE>` (si se ejecuta sin editar da error de sintaxis a propósito).

La API key también se puede cambiar **sin recompilar** con un `appsettings.local.json` (junto al `.exe` o en `%LocalAppData%\ST2\`):

```json
{ "RedaccionIa": { "ApiKey": "…", "Model": "…" } }
```

> ⚠️ **El `.exe` generado contiene esas claves.** Distribuilo solo al personal interno y no lo adjuntes a *releases* públicos ni lo subas al repositorio (`.gitignore` ya excluye `*.exe`, `publish\` y los archivos de claves). Una prueba (`RepositoryHygieneTests`) recorre los archivos del repo y falla si encuentra una API key conocida o los secretos reales con los que se compiló.

**Qué se envía a la IA:** al pedir una explicación, el texto del script o del evento (puede incluir valores escritos en el propio script) y los nombres y tipos de columnas de las tablas mencionadas. No se leen filas de las tablas.

### `appsettings.json`

| Clave | Qué hace | Por defecto |
|-------|----------|-------------|
| `DatabaseNameIncludeRegex` | Expresión regular de las bases a listar. Vacío = todas las bases en línea que no sean de sistema. | vacío |
| `ExcludeSystemDatabases` | Oculta `master`, `model`, `msdb`, `tempdb`. | `true` |
| `ManagerDatabaseName` | Nombre de la base de Manager. | `manager` |
| `CompanyFriendlyNameQueries` | Consultas (dentro de cada base) para obtener la razón social. | las del archivo |

El archivo se copia a la carpeta de compilación (`bin\…`) pero **no** al `.exe` publicado: el `.exe` usa los valores por defecto del código (`AppConfig`) salvo que se deje un `appsettings.json` junto a él. Ojo: el archivo del repo trae una expresión regular (`manager`, `SBDA*`, `SJ*`, `base#`) que solo aplica a las corridas de desarrollo.

## Estructura del repositorio

```
.
├── SBBackup/                  Aplicación (WinForms, net8.0-windows)
│   ├── Services/              Lógica: conexión SQL, backup / restore, catálogo Bejerman,
│   │                          carteles de error, IA, traza, claves locales
│   ├── Ui/                    Controles propios: selector de bases, barra de progreso,
│   │                          editor con números de línea, chips de tipo…
│   ├── Models/                Tipos de datos
│   ├── Assets/app.ico         Icono (se regenera con convertir-icono.ps1)
│   ├── appsettings.json       Configuración de bases y consultas del catálogo
│   ├── UiTheme.cs             Colores, fuentes, DPI, grillas y diálogos compartidos
│   └── *Form.cs, Form1.cs     Pantallas: Login, Home, Backup (Form1), Restore, Query, Trace
├── SBBackup.Tests/            Pruebas unitarias (xunit)
├── docs/                      Handoff técnico, prompt inicial, guía de publicación y capturas
├── .github/workflows/ci.yml   Compila y corre las pruebas en GitHub Actions
├── .vscode/                   Tareas y extensiones recomendadas para VS Code
├── publicar.ps1               Genera el .exe único en publish\
├── convertir-icono.ps1        Regenera Assets\app.ico en varios tamaños
├── secrets.example.json       Plantilla de claves (sin valores)
├── SBBackup.sln
├── CHANGELOG.md
└── README.md
```

## Pruebas

`dotnet test SBBackup.Tests\SBBackup.Tests.csproj` corre las pruebas unitarias (más de 200): clasificación y nombres de bases Bejerman, `SqlErrorExplainer` y carteles de error, compatibilidad de versiones de backup, armado de cadenas de conexión, estimación de progreso, análisis de scripts, claves locales y la prueba de higiene del repositorio.

## Notas

- **Backup programado (legacy).** `ScheduleBackupForm`, `WindowsTaskSchedulerService` y el argumento `--run-scheduled-backup` siguen en el código, aunque ya no hay un botón que los abra: pueden existir tareas de Windows creadas con versiones anteriores que llamen al `.exe` con ese argumento.
- **Clave de acceso.** Solo existe su hash PBKDF2 dentro del código; sirve para evitar usos accidentales, no como seguridad: quien tenga el `.exe` puede intentar atacar ese hash sin conexión.
- **Varios monitores y zoom de pantalla.** La interfaz es PerMonitorV2: las ventanas se dimensionan con el DPI del monitor donde se abren y se reajustan al arrastrarlas entre monitores.

## Documentación

- [`CHANGELOG.md`](CHANGELOG.md): qué cambió en cada versión.
- [`docs/HANDOFF-CLAUDE-VSCODE.md`](docs/HANDOFF-CLAUDE-VSCODE.md): contexto técnico completo (arquitectura, archivos clave, problemas ya resueltos).
- [`docs/PROMPT-INICIAL-CLAUDE.md`](docs/PROMPT-INICIAL-CLAUDE.md): texto para arrancar una sesión de trabajo con Claude en este proyecto.
- [`docs/PUBLICAR.md`](docs/PUBLICAR.md): cómo subir el código a GitHub de forma segura.

## Licencia

Herramienta de uso interno. El repositorio no incluye una licencia de uso abierto: todos los derechos quedan reservados.
