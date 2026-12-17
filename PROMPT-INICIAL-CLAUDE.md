# Pegá esto en el chat de Claude (VS Code) al abrir el proyecto

---

Trabajamos sobre el proyecto WinForms .NET 8 en esta carpeta: **ST2 · Herramientas SQL** (`SBBackup\`).

Leé primero el handoff completo: **`HANDOFF-CLAUDE-VSCODE.md`** (está en la raíz del repo). Ahí está el contexto de meses de trabajo en Cursor: arquitectura, archivos clave, bugs ya corregidos y cómo publicar.

### Resumen ultra corto
- App interna para mesas SaaS / Sueldos / Técnica (AR y CL): backup, restore, scripts, consultas, traza SQL Bejerman.
- Publicar **siempre** con `.\publicar.ps1` → un solo exe en `publish\ST2 - Herramientas SQL.exe`.
- Login UI con clave hash PBKDF2 (`AppAccessGate`). Clave actual: `bejerman**`.
- Fixes recientes importantes: error SQL 26, MultiSubnetFailover solo con TCP, nombres de ejercicio (`FACI`+4 dígitos), restore que **suma** .bak de varias carpetas, Form1 sin crash al cerrar mientras carga.

### Cómo quiero que trabajes
- Respondé en español.
- Antes de tocar UI/conexión/catálogo Bejerman, mirá los archivos listados en el handoff.
- No uses `dotnet publish` sin single-file (ensucia `publish\`).
- No hagas commit salvo que te lo pida.
- Cambios mínimos y enfocados; no refactors grandes sin necesidad.

### Primera tarea (cuando te la indique)
[Completá acá qué querés hacer ahora]

---

## Checklist al abrir en VS Code

1. File → Open Folder → `ST2 - Herramientas SQL`
2. Extensión C# / .NET 8 SDK instalados
3. Abrí `HANDOFF-CLAUDE-VSCODE.md` + este prompt en Claude
4. Probá build: `dotnet build SBBackup\SBBackup.csproj -c Release`
5. Para distribuir: `.\publicar.ps1`

## Qué pasar además del código

| Ítem | Dónde |
|------|--------|
| Contexto del chat / decisiones | `HANDOFF-CLAUDE-VSCODE.md` |
| Este prompt | `PROMPT-INICIAL-CLAUDE.md` |
| Código fuente | carpeta `SBBackup\` |
| Publicar | `publicar.ps1` |
| Exe actual (opcional) | `publish\ST2 - Herramientas SQL.exe` |

No hace falta pasar `bin\`, `obj\`, ni capturas viejas. El handoff reemplaza el historial largo del chat de Cursor.
