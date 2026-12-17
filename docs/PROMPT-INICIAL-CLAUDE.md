# Pegá esto en el chat de Claude (VS Code) al abrir el proyecto

---

Trabajamos sobre el proyecto WinForms .NET 8 de esta carpeta: **ST2 · Herramientas SQL** (`SBBackup\`, pruebas en `SBBackup.Tests\`).

Leé primero el handoff completo: **[`docs\HANDOFF-CLAUDE-VSCODE.md`](HANDOFF-CLAUDE-VSCODE.md)**. Ahí está el contexto del trabajo hecho hasta ahora: arquitectura, archivos clave, bugs ya corregidos, cómo se manejan las claves y cómo publicar. Para una visión general, el `README.md` de la raíz.

### Resumen ultra corto
- App interna para mesas SaaS / Sueldos / Técnica (AR y CL): backup, restore, scripts, consultas, traza SQL Bejerman.
- Publicar **siempre** con `.\publicar.ps1` → un solo exe en `publish\ST2 - Herramientas SQL.exe`.
- Login UI con clave hash PBKDF2 (`AppAccessGate`). La clave **no está escrita en ningún archivo**: pedísela a quien mantiene la herramienta.
- Las claves de trabajo (clave SQL estándar de Bejerman y API key de IA) **no están en el repo**: viven en `%USERPROFILE%\.st2\secrets.json` y se incrustan en el exe al compilar (ver el handoff, sección 6c, y `secrets.example.json`).
- Fixes importantes ya hechos: error SQL 26, MultiSubnetFailover solo con TCP, nombres de ejercicio (`FACI` + 4 dígitos), restore que **suma** .bak de varias carpetas, detección de backups de un SQL más nuevo, carteles de error en castellano, DPI / varios monitores.

### Cómo quiero que trabajes
- Respondé en español.
- Antes de tocar UI / conexión / catálogo Bejerman, mirá los archivos listados en el handoff.
- No uses `dotnet publish` sin single-file (ensucia `publish\`).
- No hagas commit ni subas nada a GitHub salvo que te lo pida explícitamente.
- No escribas claves, contraseñas ni API keys en el código, la documentación ni los mensajes.
- Cambios mínimos y enfocados; no refactors grandes sin necesidad.
- Después de cambiar código, corré `dotnet test SBBackup.Tests\SBBackup.Tests.csproj`.

### Primera tarea (cuando te la indique)
[Completá acá qué querés hacer ahora]

---

## Checklist al abrir en VS Code

1. File → Open Folder → la carpeta raíz del repo (la que tiene `SBBackup.sln`)
2. Extensión C# Dev Kit / .NET 8 SDK instalados
3. Abrí `docs\HANDOFF-CLAUDE-VSCODE.md` + este prompt en Claude
4. Probá build: `dotnet build SBBackup\SBBackup.csproj -c Release`
5. Probá las pruebas: `dotnet test SBBackup.Tests\SBBackup.Tests.csproj`
6. Para distribuir: `.\publicar.ps1`

## Qué pasar además del código

| Ítem | Dónde |
|------|--------|
| Contexto del trabajo / decisiones | `docs\HANDOFF-CLAUDE-VSCODE.md` |
| Este prompt | `docs\PROMPT-INICIAL-CLAUDE.md` |
| Cómo publicar el código en GitHub | `docs\PUBLICAR.md` |
| Código fuente | carpetas `SBBackup\` y `SBBackup.Tests\` |
| Publicar el exe | `publicar.ps1` |
| Exe actual (opcional) | `publish\ST2 - Herramientas SQL.exe` |

No hace falta pasar `bin\`, `obj\`, ni capturas viejas. El handoff reemplaza el historial largo de los chats anteriores.
