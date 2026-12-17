using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Text;
using SBBackup.Services;
using SBBackup.Ui;

namespace SBBackup;

/// <summary>Restaurar bases desde archivos .bak (WITH REPLACE).</summary>
public sealed class RestoreForm : Form
{
    private readonly RestoreCoordinator _restore = new();
    private readonly AppConfig _config = AppConfig.Load(AppContext.BaseDirectory);
    private readonly List<string> _files = [];
    private readonly List<RestoreCoordinator.RestoreFilePreview> _filePreviews = [];
    private string? _connectionString;
    private bool _pinningManager;

    private Label _lblConnStatus = null!;
    private DataGridView _gridFiles = null!;
    private Label _lblCount = null!;
    private readonly ToolTip _toolTip = new();
    private string _countTextFull = "";
    private string _countTextCompact = "";
    private Button _btnPick = null!;
    private Button _btnRemove = null!;
    private Button _btnClear = null!;
    private Button _btnRestore = null!;
    private OrangeProgressBar _progress = null!;
    private Label _lblPercent = null!;
    private Label _lblRestoreStatus = null!;
    private ProgressSession _progressSession = null!;
    private bool _running;

    public RestoreForm()
    {
        Text = "ST2 · Restaurar base";
        AppIcon.Apply(this);
        Font = UiTheme.UiFont();
        BackColor = UiTheme.AppBack;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = true;
        MaximizeBox = true;
        MinimumSize = new Size(640, 480);
        BuildUi();

        // Autoescalado por DPI DESPUÉS de crear los controles (ver comentario en HomeForm).
        UiTheme.ApplyDpiAwareScaling(this);

        // El resumen de la lista se reajusta al ancho disponible cuando cambia la ventana. Se escucha
        // el SizeChanged del FORM y no el del label: reasignar Label.Text en pleno layout del
        // TableLayoutPanel deja al label con su tamaño por defecto (100x23) en vez del de la celda.
        SizeChanged += (_, _) => FitCountText();
    }

    private void BuildUi()
    {
        var shell = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.AppBack
        };
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.SubFormHeaderHeight));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        shell.Controls.Add(UiTheme.CreateSubFormHeader("ST2 · Restaurar base", (_, _) => Close()), 0, 0);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = UiTheme.AppBack,
            Padding = new Padding(10, 8, 10, 10)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 72f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 136f));

        _lblConnStatus = UiTheme.CreateConnectionStatusLabel();
        root.Controls.Add(_lblConnStatus, 0, 0);

        var warn = UiTheme.CreateCompactAlertBanner(
            "Importante",
            "Si la base ya está en este servidor, se reemplaza por el contenido del backup." + Environment.NewLine +
            "Mientras restaura, se desconecta a todos los usuarios de esa base.",
            UiTheme.Primary,
            UiTheme.PrimarySoft,
            UiTheme.PrimaryDark);
        root.Controls.Add(warn, 0, 1);

        const int maxVisibleFiles = 7;
        const int restoreGridRowHeight = 24;
        var listHeight = UiTheme.GridHeaderHeight + restoreGridRowHeight * maxVisibleFiles + 16;

        var filesInner = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 4, 0, 0)
        };
        filesInner.RowStyles.Add(new RowStyle(SizeType.Absolute, 48f));
        filesInner.RowStyles.Add(new RowStyle(SizeType.Absolute, 22f));
        filesInner.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        // Barra de herramientas: acción principal (naranja) a la izquierda; las de lista, discretas
        // y a la derecha. Fondo opaco (Surface): con Transparent los botones redondeados dibujaban
        // esquinas negras.
        var toolbar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = UiTheme.Surface,
            Padding = new Padding(6, 4, 6, 4),
            Margin = Padding.Empty
        };
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _btnPick = CreateToolbarButton("Elegir Base/s a restaurar", 38, primary: true, minWidth: 230);
        _btnPick.Click += async (_, _) => await PickFilesAsync().ConfigureAwait(true);
        toolbar.Controls.Add(_btnPick, 0, 0);

        _btnRemove = CreateToolbarButton("Quitar seleccionada", 38, primary: false, minWidth: 150);
        _btnRemove.Margin = new Padding(0, 0, 8, 0);
        _btnRemove.Click += (_, _) => RemoveSelectedFile();
        toolbar.Controls.Add(_btnRemove, 2, 0);

        _btnClear = CreateToolbarButton("Limpiar lista", 38, primary: false, minWidth: 110);
        _btnClear.Margin = Padding.Empty;
        _btnClear.Click += (_, _) => ClearFilesList();
        toolbar.Controls.Add(_btnClear, 3, 0);

        filesInner.Controls.Add(toolbar, 0, 0);

        _lblCount = new Label
        {
            Text = "",
            Dock = DockStyle.Fill,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = UiTheme.TextMuted,
            Font = UiTheme.UiFont(9.25f),
            Margin = new Padding(4, 0, 0, 0)
        };
        filesInner.Controls.Add(_lblCount, 0, 1);

        _gridFiles = CreateRestoreFilesGrid();
        var gridShell = UiTheme.WrapGridFill(_gridFiles);
        gridShell.MinimumSize = new Size(0, listHeight);
        filesInner.Controls.Add(gridShell, 0, 2);
        root.Controls.Add(CardSection.CreateFill("Bases a restaurar", filesInner, new Padding(0, 0, 0, 4)), 0, 2);

        var bottom = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            RowCount = 2,
            ColumnCount = 1,
            BackColor = UiTheme.AppBack,
            Margin = new Padding(0)
        };
        bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, 56f));
        bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, 80f));

        var actionHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.AppBack,
            Padding = new Padding(0, 8, 0, 6)
        };
        _btnRestore = new RoundedActionButton { Text = "Restaurar Bases", Enabled = false, Dock = DockStyle.Left };
        UiTheme.StyleRestoreButton(_btnRestore);
        _btnRestore.Margin = new Padding(0);
        _btnRestore.Click += async (_, _) => await RunRestoreAsync().ConfigureAwait(true);
        actionHost.Controls.Add(_btnRestore);
        bottom.Controls.Add(actionHost, 0, 0);

        // Panel de progreso: estado arriba (etapa, tamaños, tiempo) y barra abajo.
        var progShell = UiTheme.CreateProgressPanel(out _progress, out _lblPercent, out _lblRestoreStatus);
        progShell.Dock = DockStyle.Fill;
        bottom.Controls.Add(progShell, 0, 1);
        _progressSession = new ProgressSession(_progress, _lblPercent, _lblRestoreStatus);
        FormClosed += (_, _) => _progressSession.Dispose();
        root.Controls.Add(bottom, 0, 3);

        shell.Controls.Add(root, 0, 1);
        Controls.Add(shell);
        UiTheme.BindSubFormScreenSizing(this, 780, 600);
        Shown += (_, _) => ApplySessionState();
    }

    private void ApplySessionState()
    {
        _connectionString = AppSession.ConnectionString;
        UiTheme.SetConnectionStatusLabel(_lblConnStatus, AppSession.IsConnected, AppSession.ServerName);
        var enabled = AppSession.IsConnected;
        _btnPick.Enabled = enabled && !_running;
        _gridFiles.Enabled = enabled;
        _btnRestore.Enabled = enabled && !_running && _files.Count > 0;
        UpdateListButtons();
        SetCountText(
            enabled
                ? (_files.Count == 0 ? "Podés sumar archivos de distintas carpetas." : $"{_files.Count} archivo(s) seleccionado(s).")
                : "",
            UiTheme.TextMuted);
    }

    /// <summary>
    /// Resumen de una línea sobre la grilla. Si el texto completo no entra (ventana angosta o varios
    /// avisos a la vez) se muestra la versión compacta y el texto completo queda en el tooltip.
    /// </summary>
    private void SetCountText(string full, Color color, string? compact = null)
    {
        _countTextFull = full;
        _countTextCompact = compact ?? full;
        _lblCount.ForeColor = color;
        FitCountText();
    }

    private void FitCountText()
    {
        var available = _lblCount.ClientSize.Width;
        var fullFits = true;
        if (available > 0 && _countTextFull.Length > 0)
        {
            // Sin NoPadding: el label dibuja con el relleno normal de GDI y, si el texto roza el borde,
            // AutoEllipsis lo corta igual. Más un margen chico para no quedar justo.
            var needed = TextRenderer.MeasureText(
                _countTextFull,
                _lblCount.Font,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.Left | TextFormatFlags.SingleLine).Width;
            fullFits = needed + 8 <= available;
        }

        var text = fullFits ? _countTextFull : _countTextCompact;
        if (_lblCount.Text != text)
            _lblCount.Text = text;
        _toolTip.SetToolTip(_lblCount, fullFits ? string.Empty : _countTextFull);
    }

    private void SetRestoreStatus(string text)
    {
        _lblRestoreStatus.Text = text;
        _lblRestoreStatus.ForeColor = UiTheme.TextMuted;
    }

    /// <summary>Peso de una base en el progreso: tamaño del .bak (lo que se lee/restaura).</summary>
    private static double RestoreWeight(RestoreCoordinator.RestorePlanItem item)
    {
        try
        {
            return Math.Max(1, new FileInfo(item.LocalBakPath).Length);
        }
        catch
        {
            return 1;
        }
    }

    private DataGridView CreateRestoreFilesGrid()
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            Enabled = false,
            Margin = new Padding(0),
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        };
        UiTheme.StyleDataGrid(grid);
        grid.DefaultCellStyle.Font = UiTheme.UiFont(8.25f);
        grid.AlternatingRowsDefaultCellStyle.Font = UiTheme.UiFont(8.25f);

        // Alto de fila según DPI y fuente (24 px fijos recortaban el texto a 125/150 %).
        void ApplyRowHeight()
        {
            var textH = TextRenderer.MeasureText("Ag", UiTheme.UiFont(8.25f, FontStyle.Bold)).Height;
            var h = Math.Max(UiTheme.Scale(grid, 24), textH + UiTheme.Scale(grid, 10));
            grid.RowTemplate.Height = h;
            foreach (DataGridViewRow r in grid.Rows)
                r.Height = h;
        }

        ApplyRowHeight();
        grid.HandleCreated += (_, _) => ApplyRowHeight();
        grid.DpiChangedAfterParent += (_, _) => ApplyRowHeight();
        grid.SortCompare += GridFiles_SortCompare;
        grid.Sorted += (_, _) =>
        {
            PinManagerRowFirst();
            RenumberGridRows();
        };
        grid.CellFormatting += GridFiles_CellFormatting;
        grid.Paint += (_, e) =>
        {
            if (grid.Rows.Count > 0)
                return;

            // Estado vacío: guía en lugar de un hueco en blanco.
            var area = new Rectangle(0, grid.ColumnHeadersHeight, grid.ClientSize.Width,
                Math.Max(0, grid.ClientSize.Height - grid.ColumnHeadersHeight));
            var title = AppSession.IsConnected
                ? "Elegí uno o más archivos .bak para empezar"
                : "Conectá al servidor SQL desde la pantalla principal";
            TextRenderer.DrawText(e.Graphics, title, UiTheme.UiFont(10.5f, FontStyle.Bold), area,
                UiTheme.TextMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        };
        grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete)
            {
                RemoveSelectedFile();
                e.Handled = true;
            }
        };

        var colNum = new DataGridViewTextBoxColumn
        {
            Name = "colNum",
            HeaderText = "#",
            Width = 36,
            MinimumWidth = 36,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            SortMode = DataGridViewColumnSortMode.Automatic,
            DefaultCellStyle = { Alignment = DataGridViewContentAlignment.MiddleCenter }
        };
        grid.Columns.Add(colNum);

        var colNombre = new DataGridViewTextBoxColumn
        {
            Name = "colNombre",
            HeaderText = "Nombre",
            FillWeight = 25,
            MinimumWidth = 120,
            SortMode = DataGridViewColumnSortMode.Automatic
        };
        grid.Columns.Add(colNombre);

        var colTamano = new DataGridViewTextBoxColumn
        {
            Name = "colTamano",
            HeaderText = "Tamaño",
            FillWeight = 12,
            MinimumWidth = 78,
            SortMode = DataGridViewColumnSortMode.Automatic
        };
        grid.Columns.Add(colTamano);

        var colFecha = new DataGridViewTextBoxColumn
        {
            Name = "colFecha",
            HeaderText = "Fecha del backup",
            FillWeight = 22,
            MinimumWidth = 132,
            SortMode = DataGridViewColumnSortMode.Automatic
        };
        grid.Columns.Add(colFecha);

        var colCollation = new DataGridViewTextBoxColumn
        {
            Name = "colCollation",
            HeaderText = "Con el servidor",
            FillWeight = 21,
            MinimumWidth = 114,
            SortMode = DataGridViewColumnSortMode.Automatic
        };
        grid.Columns.Add(colCollation);

        var colAccion = new DataGridViewTextBoxColumn
        {
            Name = "colAccion",
            HeaderText = "Qué hace",
            FillWeight = 20,
            MinimumWidth = 118, // entra «No compatible» en negrita
            SortMode = DataGridViewColumnSortMode.Automatic
        };
        // Rojo solo para "Reemplaza" (ver GridFiles_CellFormatting); "Nueva" no es peligrosa.
        colAccion.DefaultCellStyle.ForeColor = UiTheme.TextMuted;
        grid.Columns.Add(colAccion);

        return grid;
    }

    private string ManagerDbName() =>
        string.IsNullOrWhiteSpace(_config.ManagerDatabaseName) ? "manager" : _config.ManagerDatabaseName.Trim();

    private bool IsManagerPreview(RestoreCoordinator.RestoreFilePreview p) =>
        p.DatabaseName?.Equals(ManagerDbName(), StringComparison.OrdinalIgnoreCase) == true;

    private void GridFiles_SortCompare(object? sender, DataGridViewSortCompareEventArgs e)
    {
        if (sender is not DataGridView grid)
            return;

        var rowA = grid.Rows[e.RowIndex1];
        var rowB = grid.Rows[e.RowIndex2];
        if (rowA.Tag is not RestoreCoordinator.RestoreFilePreview a ||
            rowB.Tag is not RestoreCoordinator.RestoreFilePreview b)
        {
            e.SortResult = 0;
            return;
        }

        var colName = grid.Columns[e.Column.Index].Name;
        e.SortResult = colName switch
        {
            "colNombre" => string.Compare(a.DatabaseName, b.DatabaseName, StringComparison.CurrentCultureIgnoreCase),
            "colTamano" => CompareNullableLong(GetFileLength(a.LocalPath), GetFileLength(b.LocalPath)),
            "colFecha" => Nullable.Compare(a.BackupDate, b.BackupDate),
            "colCollation" => string.Compare(
                FormatCollationCell(a),
                FormatCollationCell(b),
                StringComparison.CurrentCultureIgnoreCase),
            "colAccion" => string.Compare(
                a.DatabaseExists == true ? "Reemplaza" : "Nueva",
                b.DatabaseExists == true ? "Reemplaza" : "Nueva",
                StringComparison.CurrentCultureIgnoreCase),
            _ => 0
        };

        if (e.SortResult == 0)
            e.SortResult = string.Compare(a.DatabaseName, b.DatabaseName, StringComparison.CurrentCultureIgnoreCase);
    }

    private static int CompareNullableLong(long? a, long? b)
    {
        if (a.HasValue && b.HasValue)
            return a.Value.CompareTo(b.Value);
        if (a.HasValue)
            return -1;
        if (b.HasValue)
            return 1;
        return 0;
    }

    private static long? GetFileLength(string path)
    {
        try
        {
            return new FileInfo(path).Length;
        }
        catch
        {
            return null;
        }
    }

    private void GridFiles_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (sender is not DataGridView grid)
            return;
        if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.CellStyle is null)
            return;
        if (grid.Rows[e.RowIndex].Tag is not RestoreCoordinator.RestoreFilePreview)
            return;

        if (grid.Columns[e.ColumnIndex].Name == "colNombre")
            e.CellStyle.Font = UiTheme.UiFont(8.25f, FontStyle.Bold);

        // Backup de un SQL más nuevo que el servidor: toda la fila en rojo suave, para que se vea de entrada.
        if (grid.Rows[e.RowIndex].Tag is RestoreCoordinator.RestoreFilePreview { VersionIncompatible: true })
        {
            e.CellStyle.BackColor = UiTheme.IncludeNoBg;
            e.CellStyle.SelectionBackColor = UiTheme.IncludeNoBg;
            e.CellStyle.SelectionForeColor = UiTheme.Danger;
        }

        if (grid.Columns[e.ColumnIndex].Name == "colAccion"
            && grid.Rows[e.RowIndex].Tag is RestoreCoordinator.RestoreFilePreview accion
            && (accion.DatabaseExists == true || accion.VersionIncompatible))
        {
            e.CellStyle.ForeColor = UiTheme.Danger;
            e.CellStyle.Font = UiTheme.UiFont(8.25f, FontStyle.Bold);
        }

        if (grid.Columns[e.ColumnIndex].Name == "colCollation"
            && grid.Rows[e.RowIndex].Tag is RestoreCoordinator.RestoreFilePreview preview)
        {
            e.CellStyle.ForeColor = preview.CollationMatches switch
            {
                true => UiTheme.IncludeYesFg,
                false => UiTheme.PrimaryDark,
                _ => UiTheme.TextMuted
            };
            if (preview.CollationMatches == false)
                e.CellStyle.Font = UiTheme.UiFont(8.25f, FontStyle.Bold);
        }
    }

    private static string FormatCollationCell(RestoreCoordinator.RestoreFilePreview p)
    {
        if (p.VersionIncompatible)
            return "—";
        if (p.CollationMatches == true)
            return "OK";
        if (p.CollationMatches == false)
            return "Se ajusta";
        if (!string.IsNullOrWhiteSpace(p.BackupCollation))
            return "Sin comparar";
        return "—";
    }

    private static string FormatCollationTooltip(RestoreCoordinator.RestoreFilePreview p)
    {
        var bak = string.IsNullOrWhiteSpace(p.BackupCollation) ? "desconocido" : p.BackupCollation;
        var inst = string.IsNullOrWhiteSpace(p.InstanceCollation) ? "desconocido" : p.InstanceCollation;
        return p.CollationMatches switch
        {
            true => $"El backup y este servidor usan el mismo idioma/orden de texto:\n{bak}",
            false =>
                $"El backup vino con: {bak}\n" +
                $"Este servidor usa: {inst}\n\n" +
                "Al restaurar, ST2 ajusta el idioma/orden de la base al del servidor\n" +
                "(solo para datos nuevos; lo que ya viene en el backup no se reescribe).",
            _ => $"Backup: {bak}\nServidor: {inst}\nNo se pudo comparar todavía."
        };
    }

    private static string FormatVersionTooltip(RestoreCoordinator.RestoreFilePreview p)
    {
        var backup = p.BackupSqlVersion is { } b ? SqlVersionInfo.Describe(b) : "una versión más nueva";
        var server = p.ServerSqlVersion is { } s ? SqlVersionInfo.Describe(s) : "esta versión";
        return $"Este backup se hizo en {backup} y el servidor tiene {server}.\n" +
               "Un backup de una versión más nueva NO se puede restaurar en una más vieja.\n\n" +
               "Quitalo de la lista, o restauralo en un servidor con la misma versión o una más nueva.";
    }

    private static string FormatActionCell(RestoreCoordinator.RestoreFilePreview p) =>
        p.VersionIncompatible ? "No compatible" :
        p.DatabaseExists == true ? "Reemplaza" : "Nueva";

    private void PinManagerRowFirst()
    {
        if (_pinningManager)
            return;

        var mgr = ManagerDbName();
        var mgrIndex = -1;
        var firstIndex = -1;

        for (var i = 0; i < _gridFiles.Rows.Count; i++)
        {
            var gr = _gridFiles.Rows[i];
            if (gr.IsNewRow)
                continue;

            if (firstIndex < 0)
                firstIndex = i;

            if (gr.Tag is RestoreCoordinator.RestoreFilePreview p &&
                p.DatabaseName?.Equals(mgr, StringComparison.OrdinalIgnoreCase) == true)
                mgrIndex = i;
        }

        if (mgrIndex < 0 || firstIndex < 0 || mgrIndex == firstIndex)
            return;

        _pinningManager = true;
        try
        {
            var row = _gridFiles.Rows[mgrIndex];
            _gridFiles.Rows.RemoveAt(mgrIndex);
            if (mgrIndex < firstIndex)
                firstIndex--;

            _gridFiles.Rows.Insert(firstIndex, row);
        }
        finally
        {
            _pinningManager = false;
        }
    }

    private void RenumberGridRows()
    {
        var n = 1;
        foreach (DataGridViewRow gr in _gridFiles.Rows)
        {
            if (gr.IsNewRow)
                continue;
            gr.Cells["colNum"].Value = n++;
        }
    }

    private void PopulateFilesGrid()
    {
        _gridFiles.Rows.Clear();
        var ordered = _filePreviews
            .OrderByDescending(IsManagerPreview)
            .ThenBy(p => p.DatabaseName, StringComparer.CurrentCultureIgnoreCase);

        foreach (var p in ordered)
        {
            var i = _gridFiles.Rows.Add(
                "",
                p.DatabaseName ?? "",
                TryFormatSize(p.LocalPath) ?? "",
                p.BackupDate?.ToString("dd/MM/yyyy HH:mm") ?? "",
                FormatCollationCell(p),
                FormatActionCell(p));
            _gridFiles.Rows[i].Tag = p;
            _gridFiles.Rows[i].Cells["colCollation"].ToolTipText = FormatCollationTooltip(p);
            _gridFiles.Rows[i].Cells["colAccion"].ToolTipText = p.VersionIncompatible
                ? FormatVersionTooltip(p)
                : p.DatabaseExists == true
                ? "La base ya existe: se reemplaza por completo con este backup."
                : "La base no existe: se crea nueva.";
        }

        RenumberGridRows();
    }

    private static void PaintRoundedBorder(Graphics g, Rectangle rect)
    {
        if (rect.Width <= 4 || rect.Height <= 4)
            return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, rect.Width - 1, rect.Height - 1);
        using var path = UiTheme.RoundedRectangle(r, 10);
        using var pen = new Pen(UiTheme.Border, 1f);
        g.DrawPath(pen, path);
    }

    private async Task PickFilesAsync()
    {
        if (string.IsNullOrEmpty(_connectionString))
        {
            MessageBox.Show(this, "Conectá al servidor SQL desde la pantalla principal.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        using var dlg = new OpenFileDialog
        {
            Title = "Seleccioná los archivos .bak a restaurar (se suman a la lista)",
            Filter = "Backups SQL Server (*.bak)|*.bak|Todos los archivos (*.*)|*.*",
            Multiselect = true,
            CheckFileExists = true
        };
        if (dlg.ShowDialog(this) != DialogResult.OK)
            return;

        var toAdd = new List<string>();
        var duplicates = 0;
        foreach (var path in dlg.FileNames)
        {
            if (_files.Any(f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase)))
            {
                duplicates++;
                continue;
            }

            toAdd.Add(path);
        }

        if (toAdd.Count == 0)
        {
            SetCountText(
                duplicates > 0
                    ? "Esos archivos ya estaban en la lista."
                    : "Ningún archivo nuevo para agregar.",
                UiTheme.TextMuted);
            return;
        }

        _files.AddRange(toAdd);
        await AppendFilePreviewsAsync(toAdd).ConfigureAwait(true);
    }

    private async Task AppendFilePreviewsAsync(IReadOnlyList<string> newPaths)
    {
        _btnRestore.Enabled = false;
        SetCountText($"Analizando {newPaths.Count} archivo(s) nuevo(s)…", UiTheme.TextMuted);
        SetRestoreStatus("Leyendo metadatos del backup…");

        foreach (var path in newPaths)
        {
            RestoreCoordinator.RestoreFilePreview preview;
            if (!string.IsNullOrEmpty(_connectionString))
            {
                preview = await _restore.PeekBackupAsync(_connectionString, path, CancellationToken.None)
                    .ConfigureAwait(true);
            }
            else
            {
                preview = new RestoreCoordinator.RestoreFilePreview { LocalPath = path };
                preview.DatabaseName = Path.GetFileNameWithoutExtension(path);
            }

            _filePreviews.Add(preview);
        }

        UpdateFilesListUi();
    }

    private static Button CreateToolbarButton(string text, int height, bool primary, int minWidth) =>
        UiTheme.CreateToolbarButton(text, height, primary, minWidth, enabled: false);

    private void UpdateListButtons()
    {
        var canEdit = !_running && AppSession.IsConnected && _files.Count > 0;
        _btnRemove.Enabled = canEdit;
        _btnClear.Enabled = canEdit;
    }

    private void RemoveSelectedFile()
    {
        if (_running || _gridFiles.SelectedRows.Count == 0)
            return;
        if (_gridFiles.SelectedRows[0].Tag is not RestoreCoordinator.RestoreFilePreview preview)
            return;

        _filePreviews.Remove(preview);
        _files.RemoveAll(f => string.Equals(f, preview.LocalPath, StringComparison.OrdinalIgnoreCase));
        UpdateFilesListUi();
    }

    private void ClearFilesList()
    {
        if (_running || _files.Count == 0)
            return;

        _files.Clear();
        _filePreviews.Clear();
        UpdateFilesListUi();
    }

    private void UpdateFilesListUi()
    {
        // La lista cambió: el resultado de la corrida anterior (barra completa, tiempos) ya no aplica.
        if (!_running)
            _progressSession.Reset();

        PopulateFilesGrid();
        PinManagerRowFirst();
        RenumberGridRows();
        UpdateListButtons();

        if (_files.Count == 0)
        {
            SetCountText("Podés sumar archivos de distintas carpetas.", UiTheme.TextMuted);
            _btnRestore.Enabled = false;
            SetRestoreStatus("");
            return;
        }

        var mismatches = _filePreviews.Count(p => p.CollationMatches == false);
        var instanceCollation = _filePreviews
            .Select(p => p.InstanceCollation)
            .FirstOrDefault(c => !string.IsNullOrWhiteSpace(c));

        var blocked = _filePreviews.Count(p => p.VersionIncompatible);

        // Lo importante primero: si hay backups que no se pueden restaurar, eso va al principio.
        var countText = _files.Count == 1 ? "1 archivo" : $"{_files.Count} archivos";
        if (blocked > 0)
            countText += blocked == 1
                ? "  ·  1 NO se puede restaurar (SQL más nuevo)"
                : $"  ·  {blocked} NO se pueden restaurar (SQL más nuevo)";
        if (mismatches > 0)
            countText += mismatches == 1
                ? "  ·  1 con idioma distinto (se ajusta)"
                : $"  ·  {mismatches} con idioma distinto (se ajustan)";
        // Lo menos importante (idioma del servidor) va al final y es lo primero que se omite si no entra.
        var compactText = countText;
        if (!string.IsNullOrWhiteSpace(instanceCollation))
            countText += $"  ·  Servidor: {instanceCollation}";

        SetCountText(countText, blocked > 0 ? UiTheme.Danger : UiTheme.TextMuted, compactText);
        _btnRestore.Enabled = !_running && _files.Count > 0;
        SetRestoreStatus(blocked > 0
            ? "Un backup de SQL más nuevo no se puede restaurar en uno más viejo (mirá «No compatible»)."
            : mismatches > 0
                ? "El idioma distinto se ajusta solo al restaurar (afecta únicamente datos nuevos)."
                : "");
    }

    private async Task RunRestoreAsync()
    {
        if (_running || _files.Count == 0 || string.IsNullOrEmpty(_connectionString))
            return;

        // Antes de tocar nada: si hay backups de un SQL más nuevo que este servidor, no se puede seguir
        // (fallarían con un error críptico a mitad de camino).
        var incompatible = _filePreviews.Where(p => p.VersionIncompatible).ToList();
        if (incompatible.Count > 0 && incompatible[0].ServerSqlVersion is { } serverVersion)
        {
            MessageBox.Show(
                this,
                UserMessageSpanish.IncompatibleBackupsMessage(
                    incompatible.Select(p => (p.DatabaseName ?? Path.GetFileName(p.LocalPath), p.BackupSqlVersion)).ToList(),
                    serverVersion),
                "Backup de una versión más nueva",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        SetRunning(true);
        _progressSession.Begin("Preparando");
        var log = new Progress<string>(line => Debug.WriteLine("[SBRestore] " + line));

        var plan = new List<RestoreCoordinator.RestorePlanItem>();
        try
        {
            // Fase sin % real (copiar/leer los .bak): barra indeterminada, no un número inventado.
            _progressSession.Update("prep", "Preparando", "analizando los archivos .bak…", 0, 0, indeterminate: true);
            var staging = await SqlBackupStagingResolver.ResolveSqlWritableCandidatesAsync(
                    _connectionString, log, CancellationToken.None)
                .ConfigureAwait(true);

            var analyzed = 0;
            foreach (var file in _files)
            {
                analyzed++;
                _progressSession.Update("prep", "Preparando",
                    $"analizando {analyzed}/{_files.Count} · {Path.GetFileName(file)}", 0, 0, indeterminate: true);
                plan.Add(await _restore.AnalyzeAsync(_connectionString, file, staging, log, CancellationToken.None)
                    .ConfigureAwait(true));
            }

            var mismatches = plan.Count(p => p.CollationMatches == false);
            var confirmText = BuildRestoreConfirmMessage(plan);

            // El tiempo que el usuario tarda en leer la confirmación no es trabajo: se pausa el reloj.
            _progressSession.Pause();
            var confirmed = MessageBox.Show(
                this,
                confirmText,
                mismatches > 0 ? "Confirmar — se ajustará el idioma" : "Confirmar restauración",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes;
            if (!confirmed)
            {
                AppendLog("Restauración cancelada por el usuario.");
                _progressSession.Reset("Cancelado.");
                CleanupStaging(plan);
                return;
            }

            _progressSession.Resume();

            // El avance se pesa por tamaño real del .bak (una base grande no vale lo mismo que la manager)
            // y dentro de cada base sigue el % que informa SQL Server.
            var weights = plan.Select(RestoreWeight).ToArray();
            var totalWork = weights.Sum();
            double doneBefore = 0;

            for (var i = 0; i < plan.Count; i++)
            {
                var item = plan[i];
                var weight = weights[i];
                var before = doneBefore;
                var label = $"{i + 1}/{plan.Count} · «{item.DatabaseName}»";
                _progressSession.Update("restore", "Restaurando", label + " — iniciando", before, totalWork, false);

                var fileProgress = new Progress<RestoreCoordinator.RestoreProgress>(u =>
                {
                    if (u.IsPostProcessing)
                    {
                        // ajustes finales: sin % real → indeterminado
                        _progressSession.Update("restore", "Restaurando", label + " — aplicando ajustes",
                            before + weight, totalWork, true);
                    }
                    else
                    {
                        _progressSession.Update("restore", "Restaurando", label,
                            before + weight * Math.Clamp(u.Percent, 0, 100) / 100.0, totalWork, false);
                    }
                });

                try
                {
                    await _restore.ExecuteAsync(_connectionString, item, log, fileProgress, CancellationToken.None)
                        .ConfigureAwait(true);
                }
                catch (Exception stepEx)
                {
                    // Para el cartel: en qué base falló y qué pasó con las demás.
                    UserMessageSpanish.TagContext(
                        stepEx, UserMessageSpanish.RestoreStepContext(i, plan.Count, item.DatabaseName));
                    throw;
                }

                doneBefore += weight;
            }

            var alignedOk = plan.Count(p => p.CollationAligned == true);
            var alignedFail = plan.Count(p => p.CollationAligned == false);
            var postNotes = BuildPostRestoreNotes(alignedOk, alignedFail);

            _progressSession.Finish($"Listo — {plan.Count} base(s) restaurada(s)");
            MessageBox.Show(this,
                plan.Count == 1
                    ? $"La base «{plan[0].DatabaseName}» se restauró correctamente.\r\n\r\n{postNotes}"
                    : $"Se restauraron {plan.Count} bases correctamente.\r\n\r\n{postNotes}",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (BackupVersionIncompatibleException vex)
        {
            // El mensaje ya viene armado (qué versión es el backup, la del servidor y cómo resolverlo).
            _progressSession.Reset("No se restauró: backup de una versión más nueva.");
            MessageBox.Show(this, vex.Message, "Backup de una versión más nueva",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (Exception ex)
        {
            Debug.WriteLine("[SBRestore] ERROR: " + ex);
            _progressSession.Reset("La restauración falló.");
            MessageBox.Show(this,
                UserMessageSpanish.FriendlyError(
                    "No se pudo completar la restauración.",
                    ex,
                    "Verificá que el archivo .bak esté completo, que el servicio de SQL pueda leerlo y que la base no esté en uso."),
                Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            CleanupStaging(plan);
            SetRunning(false);
        }
    }

    private static string BuildRestoreConfirmMessage(
        IReadOnlyList<RestoreCoordinator.RestorePlanItem> plan)
    {
        var sb = new StringBuilder();
        var mismatches = plan.Count(p => p.CollationMatches == false);

        if (plan.Count == 1)
        {
            var p = plan[0];
            if (p.DatabaseExists)
                sb.AppendLine($"Vas a reemplazar la base «{p.DatabaseName}».");
            else
                sb.AppendLine($"Vas a crear la base «{p.DatabaseName}».");

            sb.AppendLine();
            sb.AppendLine("Mientras restaura se desconecta a los usuarios de esa base.");
        }
        else
        {
            sb.AppendLine($"Vas a restaurar {plan.Count} bases:");
            sb.AppendLine();
            foreach (var p in plan)
            {
                var accion = p.DatabaseExists ? "reemplaza la actual" : "se crea nueva";
                sb.AppendLine($"  • {p.DatabaseName}  ({accion})");
            }

            sb.AppendLine();
            sb.AppendLine("Mientras restaura se desconecta a los usuarios de esas bases.");
        }

        if (mismatches > 0)
        {
            sb.AppendLine();
            sb.AppendLine(mismatches == 1
                ? "El backup no coincide con el idioma del servidor."
                : $"{mismatches} backups no coinciden con el idioma del servidor.");
            sb.AppendLine("ST2 lo ajustará solo (afecta datos nuevos).");
        }

        sb.AppendLine();
        sb.Append("¿Continuar?");
        return sb.ToString();
    }

    private void CleanupStaging(IEnumerable<RestoreCoordinator.RestorePlanItem> plan)
    {
        foreach (var item in plan)
            RestoreCoordinator.TryDelete(item.ClientCleanupPath);
    }

    private static string BuildPostRestoreNotes(int alignedOk, int alignedFail)
    {
        var sb = new StringBuilder();
        sb.AppendLine("También se hizo:");
        sb.AppendLine("• Actualizar el servidor de la base (bas_server)");
        sb.AppendLine("• Dejar sin clave a los usuarios ADMIN y CNV");
        if (alignedOk > 0)
        {
            sb.AppendLine(alignedOk == 1
                ? "• Ajustar el idioma/orden de 1 base al de este servidor (solo datos nuevos)"
                : $"• Ajustar el idioma/orden de {alignedOk} bases al de este servidor (solo datos nuevos)");
        }

        if (alignedFail > 0)
        {
            sb.AppendLine();
            sb.Append(alignedFail == 1
                ? "Aviso: no se pudo ajustar el idioma/orden de 1 base. La restauración igual quedó hecha."
                : $"Aviso: no se pudo ajustar el idioma/orden de {alignedFail} bases. La restauración igual quedó hecha.");
        }

        return sb.ToString().TrimEnd();
    }

    private void SetRunning(bool running)
    {
        _running = running;
        _btnRestore.Enabled = !running && _files.Count > 0 && !string.IsNullOrEmpty(_connectionString);
        _btnPick.Enabled = !running && !string.IsNullOrEmpty(_connectionString);
        UpdateListButtons();
    }

    private static void AppendLog(string line) => Debug.WriteLine("[SBRestore] " + line);

    private static string? TryFormatSize(string path)
    {
        try
        {
            var bytes = new FileInfo(path).Length;
            string[] units = ["B", "KB", "MB", "GB", "TB"];
            double size = bytes;
            var u = 0;
            while (size >= 1024 && u < units.Length - 1) { size /= 1024; u++; }
            return $"{size:0.#} {units[u]}";
        }
        catch { return null; }
    }
}
