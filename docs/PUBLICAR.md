# Publicar el código en GitHub (guía para quien mantiene la herramienta)

Esta carpeta está preparada para subirse a GitHub **sin datos sensibles**. Esta guía explica cómo hacerlo con prolijidad y qué revisar antes y después.

---

## 1. Recomendación: repositorio privado

El código describe herramientas internas (nombres de bases, consultas del catálogo, flujos de soporte). Crealo como **Private**, salvo que la empresa autorice lo contrario. Si más adelante se hace público, repetí antes la revisión de la sección 4.

## 2. Qué debe y qué no debe viajar

| Sí | No |
|----|----|
| Código (`SBBackup\`, `SBBackup.Tests\`), `SBBackup.sln`, scripts `.ps1`, `docs\`, `README.md`, `CHANGELOG.md`, `secrets.example.json`, `.github\`, `.vscode\tasks.json` y `extensions.json`, `.gitignore`, `.gitattributes`, `.editorconfig` | `publish\` y cualquier `.exe` (pesan ~70 MB y **contienen las claves incrustadas**), `*.7z` / `*.zip`, `bin\`, `obj\`, `.vs\`, `secrets.json`, `appsettings.local.json`, `.env` |

- Si subís con **git** (`git add .`), el `.gitignore` ya deja afuera todo lo de la columna «No».
- Si subís **arrastrando archivos en la web de GitHub**, el `.gitignore` **no se aplica**: asegurate de que la carpeta que arrastres no tenga las cosas de la columna «No». (Esta carpeta ya se entregó sin ellas; si compilaste de nuevo, borrá `bin\`, `obj\` y `publish\` antes de arrastrar.)
- Los secretos nunca están dentro de la carpeta: viven en `%USERPROFILE%\.st2\secrets.json`, en tu perfil de Windows.
- Puede haber una carpeta oculta `.git` **vacía** (sin commits ni remoto). No molesta: `git init` la reutiliza. Si preferís empezar de cero, borrala antes.

## 3. Subirlo con git

Desde la carpeta raíz (la que tiene `SBBackup.sln`), en la PC desde la que publicás:

```powershell
git init -b main
git add .
git status          # revisá la lista: NO tienen que aparecer publish\, bin\, obj\, *.exe, secrets.json
git commit -m "ST2 · Herramientas SQL 1.1.0"
git remote add origin https://github.com/<cuenta-o-organización>/<repositorio>.git
git push -u origin main
```

Si es la primera vez que usás git en esa PC, antes configurá `git config --global user.name "…"` y `git config --global user.email "…"`.

## 4. Revisión antes de subir

- [ ] `dotnet test SBBackup.Tests\SBBackup.Tests.csproj` termina en verde. Incluye `RepositoryHygieneTests`, que falla si en algún archivo de texto del repo aparece una API key conocida (Groq, OpenAI, AWS, GitHub, llaves privadas) o los secretos con los que se compiló.
- [ ] `git status` / la vista previa de la subida no muestra `publish\`, `bin\`, `obj\`, `*.exe`, `*.7z`, `secrets.json`.
- [ ] En el texto de `README.md` y `docs\` no hay nada que no quieras mostrar (nombres de clientes, rutas internas, claves).

## 5. Después de subir

- Activá en el repositorio *Settings → Code security* las alertas de secretos (*secret scanning* y *push protection*), si tu plan las incluye.
- Si alguna vez una clave estuvo escrita en un archivo de código, un documento o un `.exe` que se compartió, **considerala expuesta**: generá una nueva en el panel del proveedor, actualizá `%USERPROFILE%\.st2\secrets.json`, recompilá y redistribuí el `.exe`.
- No uses *Releases* públicos para el `.exe`: lleva las claves adentro. Distribuilo por el canal interno de siempre.

## 6. Compilar en la otra PC

1. Instalá el [SDK de .NET 8](https://dotnet.microsoft.com/download/dotnet/8.0) y clonás (o descomprimís) el repositorio.
2. Creá `%USERPROFILE%\.st2\secrets.json` copiando [`secrets.example.json`](../secrets.example.json) y completando `sqlPassword` y `aiApiKey` (o dejalos vacíos si no los necesitás: la app compila igual, ver el README).
3. `.\publicar.ps1` → `publish\ST2 - Herramientas SQL.exe`.

## 7. Actualizar versiones

1. Cambiá `<Version>` en `SBBackup\SBBackup.csproj` y agregá la entrada en `CHANGELOG.md` (deben coincidir).
2. Corré las pruebas y `.\publicar.ps1`.
3. Commit + push (o un *tag* `v1.x.y` si querés marcar la versión).
