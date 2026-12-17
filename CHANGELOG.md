# Cambios

Formato basado en [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/). La versión se define en `SBBackup\SBBackup.csproj` (`<Version>`) y es la que muestra el `.exe` en *Propiedades → Detalles*.

## [1.1.0] — 2026-12-16

Rediseño de las pantallas, carteles de error entendibles, progreso confiable, arreglos de ventanas en varios monitores y claves fuera del código.

### Agregado
- **Selector de bases con buscador** (Backup y Aplicar script): busca por nombre, razón social, código de base o tipo, sin distinguir tildes y con varios términos. Muestra una etiqueta de tipo (Manager, Gestión, Sueldos, Contabilidad General…).
- **Backup**: barra de la lista con buscador, contador «N de M marcadas», «Marcar visibles / Quitar visibles», columna **Tamaño** por base y resumen previo («Se van a respaldar N bases · X GB»). El resumen cuenta también las bases marcadas que el filtro actual oculta.
- **Aplicar script**: franja de **análisis en vivo** (líneas, sentencias, operaciones, tablas y avisos como DELETE/UPDATE sin WHERE, TRUNCATE o DROP), **numeración de líneas** en el editor y marca de la **línea que falló**.
- **Restore**: botones «Quitar seleccionada» y «Limpiar lista» (tecla Supr) y detección de backups de un **SQL Server más nuevo** que el del servidor: fila «No compatible» y bloqueo de «Restaurar» antes de tocar nada.
- **Carteles de error en castellano** (`SqlErrorExplainer`): unos 80 errores de SQL Server (backup, restore, permisos, disco, conexión, scripts…) con *Motivo*, *Cómo resolverlo*, *Dónde falló* y *Detalle técnico*. En el restore indica qué base falló y cuántas quedaron hechas o sin intentar.
- **Progreso confiable** (Backup y Restore): el porcentaje sale de los bytes reales de cada etapa y el tiempo restante, de la velocidad medida en el último minuto («calculando…» hasta tener datos suficientes).
- **Claves externas**: `LocalSecrets` y `secrets.example.json` (ver *Seguridad*).
- **Repositorio listo para GitHub**: `README.md`, `CHANGELOG.md`, `docs\` (con guía de publicación y capturas), `.gitignore`, `.gitattributes`, `.editorconfig`, tareas de VS Code y CI de GitHub Actions.
- **Pruebas**: de 212 a **227**, con `LocalSecretsTests` y `RepositoryHygieneTests` (esta última falla si el repo contiene una clave conocida).

### Cambiado
- **Estética** de todas las pantallas en tonos naranjas: Acceso, Inicio, Backup, Restaurar, Aplicar script y Traza, con tarjetas, botones redondeados y filas de menú con título y subtítulo centrados.
- **Backup**: se quitó «Programar backups automáticos» de la pantalla (el código queda como *legacy*, ver *Notas* del README) y la carpeta destino aclara que **se abre al finalizar**.
- **Aplicar script**: la base de destino ya **no arranca elegida** (antes quedaba `manager` por defecto): hay que elegirla a propósito. Los scripts no suelen ir contra la Manager.
- **Restore**: ventana más ancha y columnas con anchos ajustados; la franja de resumen pasa a una versión compacta si no entra completa.
- **Traza**: más alto para la grilla de eventos, columna «Evento» más ancha (para `sql_statement_completed` y similares) y tarjeta de análisis IA sin barra de desplazamiento sobrante.
- **Confirmación de backup** y demás diálogos: textos más cortos y tamaños pensados para cada escala de pantalla.

### Corregido
- **Ventanas mal dimensionadas en equipos con varios monitores** o con zoom distinto al del monitor principal: la pantalla de Inicio salía ≈25 % más grande y el menú «quedaba raro». Ahora Acceso e Inicio calculan su tamaño con el DPI del monitor donde se abren y se reajustan al moverlas.
- **Encabezados cortados** («Tam…», «Fecha del back…», «No com…») y **filas recortadas** (se comían las letras con cola: g, y, p) con zoom de 125 %.
- «Ampliar» se veía «Ampl» en la Traza al abrirla en otro monitor.
- Diálogos propios (confirmación de backup, editor ampliado, resultados, explicación por IA) que abrían con un tamaño no previsto o cortaban la segunda línea.
- Bases con prefijo `SJ`, `SBDA` o `SBDP` que terminan en cuatro dígitos se mostraban como «Contabilidad General»: la clasificación por tipo ahora tiene una única regla, con pruebas.

### Seguridad
- La **clave SQL estándar de Bejerman** y la **API key de la IA** dejaron de estar escritas en el código y en la documentación. Se leen de `%USERPROFILE%\.st2\secrets.json` (fuera del repositorio) y se incrustan en el `.exe` al compilar; sin ese archivo la app compila y degrada con elegancia (ver README). El script «Crear usuario BEJERMAN» ya no inventa una clave: trae el marcador `<INGRESAR CLAVE>`.
- Se quitaron de la documentación las claves de acceso a la interfaz (la actual y la anterior). En el código solo queda su hash.
- **Recomendación**: si una API key estuvo escrita en archivos o `.exe` que se compartieron, rotarla (ver `docs\PUBLICAR.md`). El `.exe` compilado contiene las claves: no publicarlo.

## [1.0.0]

Versión anterior a este historial: conexión a SQL Server, backup y restauración de bases Bejerman, consultas y scripts frecuentes, traza SQL, programación de backups y acceso con clave. El detalle de lo resuelto hasta ese momento está en `docs\HANDOFF-CLAUDE-VSCODE.md`.
