using System.Diagnostics;
using System.Drawing.Drawing2D;
using SBBackup.Models;
using SBBackup.Services;
using SBBackup.Ui;

namespace SBBackup;

public partial class Form1 : Form
{
    private readonly AppConfig _config;
    private readonly BejermanDatabaseCatalogBuilder _bejermanCatalog;
    private readonly TransactionLogService _logService;
    private readonly BackupCoordinator _backup;

    private string? _connectionString;
    private readonly List<ServerDatabaseRow> _rows = [];

    private TextBox _txtFolder = null!;
    private string _outputFolder = "";
    private Button _btnRun = null!;

    private DataGridView _grid = null!;
    private OrangeProgressBar _progress = null!;
    private Label _lblProgressPct = null!;
    private Label _lblBackupStatus = null!;
    private ProgressSession _progressSession = null!;
    private Label _lblConnStatus = null!;
    private DatabasePicker _empresaPicker = null!;
    private TextBox _txtSearch = null!;
    private Label _lblListCount = null!;
    private Label _lblSelectionSummary = null!;
    private readonly ToolTip _toolTip = new();
    private bool _suspendEmpresaFilter;
    private bool _pinningManager;
    private TableLayoutPanel? _rootLayout;
    private Panel? _gridShell;
    private CancellationTokenSource? _lifetimeCts;

    public Form1()
    {
        _config = AppConfig.Load(AppContext.BaseDirectory);
        _bejermanCatalog = new BejermanDatabaseCatalogBuilder(_config);
        _logService = new TransactionLogService();
        _backup = new BackupCoordinator(_logService);

        InitializeComponent();
        Ui.AppIcon.Apply(this);
        Text = "ST2 · Backup de bases";
        MinimumSize = new Size(880, 420);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        MinimizeBox = true;
        Font = UiTheme.UiFont();
        BackColor = UiTheme.AppBack;
        _lifetimeCts = new CancellationTokenSource();
        FormClosing += (_, _) =>
        {
            try { _lifetimeCts?.Cancel(); } catch { /* ignore */ }
        };
        FormClosed += (_, _) =>
        {
            _lifetimeCts?.Dispose();
            _lifetimeCts = null;
        };
        BuildUi();

        // Autoescalado por DPI DESPUÉS de crear los controles (ver comentario en HomeForm).
        UiTheme.ApplyDpiAwareScaling(this);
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
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.SubFormHeaderHeight));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var header = UiTheme.CreateSubFormHeader("ST2 · Backup de bases", (_, _) => Close());
        shell.Controls.Add(header, 0, 0);

        _rootLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = UiTheme.AppBack,
            Padding = new Padding(10, 6, 10, 12)
        };
        var root = _rootLayout;
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 80f));    // empresa
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));    // lista de bases
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.CardSectionFixedHeight(40)));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 136f));

        // Empresa: estado de conexión + selector con buscador (antes era una tarjeta de 128 px con un desplegable).
        var topBar = new TableLayoutPanel
        {
            AutoSize = false,
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        // Sin ColumnStyle la columna única es AutoSize: se ensancha con el contenido y NO vuelve a
        // achicarse cuando la ventana se reduce (el panel se salía por la derecha).
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        topBar.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
        topBar.RowStyles.Add(new RowStyle(SizeType.Absolute, 48f));

        _lblConnStatus = UiTheme.CreateConnectionStatusLabel();
        topBar.Controls.Add(_lblConnStatus, 0, 0);

        var empresaRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        empresaRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        empresaRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        empresaRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        empresaRow.Controls.Add(new Label
        {
            Text = "Empresa",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(2, 0, 12, 0),
            ForeColor = UiTheme.TextMuted,
            Font = UiTheme.UiFont(9.75f, FontStyle.Bold),
            UseCompatibleTextRendering = false
        }, 0, 0);

        _empresaPicker = new DatabasePicker
        {
            Dock = DockStyle.Fill,
            Enabled = false,
            Margin = new Padding(0, 6, 0, 6),
            PlaceholderText = "Todas las empresas",
            ItemNoun = "empresas"
        };
        _empresaPicker.SelectionChanged += (_, _) =>
        {
            if (!_suspendEmpresaFilter)
                ApplyRowVisibilityFilter();
        };
        empresaRow.Controls.Add(_empresaPicker, 1, 0);
        topBar.Controls.Add(empresaRow, 0, 1);
        root.Controls.Add(topBar, 0, 0);

        // Lista: barra de herramientas (buscar, contador, marcar/quitar visibles) + grilla.
        _grid = CreateDatabaseGrid();
        _gridShell = UiTheme.WrapGridFill(_grid);
        _grid.MouseEnter += (_, _) => _grid.Focus();
        _gridShell.MouseEnter += (_, _) => _grid.Focus();

        var listContent = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        listContent.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        listContent.RowStyles.Add(new RowStyle(SizeType.Absolute, 46f));
        listContent.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        listContent.Controls.Add(BuildListToolbar(), 0, 0);
        listContent.Controls.Add(_gridShell, 0, 1);
        root.Controls.Add(
            CardSection.CreateFill("Bases a respaldar  ·  clic en «Sí / No» para marcarlas", listContent),
            0, 1);

        _outputFolder = OutputPathHelper.GetDefaultOutputDirectory();
        var folderPanel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.EmpresaPanelBg,
            Padding = new Padding(12, 6, 12, 6),
            Margin = Padding.Empty
        };
        _txtFolder = new TextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            Text = _outputFolder,
            ForeColor = UiTheme.TextPrimary,
            Font = UiTheme.UiFont(9.5f),
            BackColor = UiTheme.EmpresaPanelBg,
            Cursor = Cursors.IBeam,
            ShortcutsEnabled = true
        };
        _txtFolder.GotFocus += (_, _) => _txtFolder.SelectAll();
        folderPanel.Controls.Add(_txtFolder);
        root.Controls.Add(
            CardSection.CreateFixed("Carpeta destino de los Backups  ·  se abre automáticamente al finalizar", folderPanel, 40),
            0, 2);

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
        _btnRun = new RoundedActionButton { Text = "Realizar backup", Dock = DockStyle.Left };
        UiTheme.StyleBackupButton(_btnRun);
        _btnRun.Margin = new Padding(0);
        _btnRun.Click += async (_, _) => await RunAsync().ConfigureAwait(true);
        _lblSelectionSummary = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Padding = new Padding(14, 0, 0, 0),
            ForeColor = UiTheme.TextMuted,
            Font = UiTheme.UiFont(9.75f, FontStyle.Bold),
            BackColor = Color.Transparent,
            UseCompatibleTextRendering = false,
            Text = ""
        };
        // el de relleno se agrega primero: el botón (Dock = Left) se acopla antes y el texto ocupa el resto
        actionHost.Controls.Add(_lblSelectionSummary);
        actionHost.Controls.Add(_btnRun);
        bottom.Controls.Add(actionHost, 0, 0);

        // Panel de progreso: estado arriba (etapa, tamaños, tiempo) y barra abajo.
        var progShell = UiTheme.CreateProgressPanel(out _progress, out _lblProgressPct, out _lblBackupStatus);
        progShell.Dock = DockStyle.Fill;
        bottom.Controls.Add(progShell, 0, 1);
        _progressSession = new ProgressSession(_progress, _lblProgressPct, _lblBackupStatus);
        FormClosed += (_, _) => _progressSession.Dispose();
        root.Controls.Add(bottom, 0, 3);

        shell.Controls.Add(root, 0, 1);
        Controls.Add(shell);
        UiTheme.BindSubFormScreenSizing(this, 960, 740);
        Shown += async (_, _) => await LoadDatabasesAsync().ConfigureAwait(true);
    }

    /// <summary>Buscar en la lista + contador + marcar/quitar visibles (antes solo estaban en el clic derecho).</summary>
    private Control BuildListToolbar()
    {
        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = UiTheme.Surface,
            Padding = new Padding(6, 4, 6, 4),
            Margin = Padding.Empty
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var searchHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            Padding = new Padding(0, 6, 10, 6),
            Margin = Padding.Empty
        };
        _txtSearch = new TextBox
        {
            Dock = DockStyle.Fill,
            Font = UiTheme.UiFont(9.75f),
            PlaceholderText = "Buscar en la lista: nombre, empresa o código…"
        };
        _txtSearch.TextChanged += (_, _) => ApplyRowVisibilityFilter();
        searchHost.Controls.Add(_txtSearch);
        bar.Controls.Add(searchHost, 0, 0);

        _lblListCount = new Label
        {
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 12, 0),
            ForeColor = UiTheme.TextMuted,
            Font = UiTheme.UiFont(9.25f),
            Text = "",
            UseCompatibleTextRendering = false
        };
        bar.Controls.Add(_lblListCount, 1, 0);

        var btnMark = UiTheme.CreateToolbarButton("Marcar visibles", 34, primary: false, minWidth: 130);
        btnMark.Margin = new Padding(0, 0, 8, 0);
        btnMark.Click += (_, _) => SetAllVisibleRowsIncluded(_grid, true);
        bar.Controls.Add(btnMark, 2, 0);

        var btnUnmark = UiTheme.CreateToolbarButton("Quitar visibles", 34, primary: false, minWidth: 130);
        btnUnmark.Margin = Padding.Empty;
        btnUnmark.Click += (_, _) => SetAllVisibleRowsIncluded(_grid, false);
        bar.Controls.Add(btnUnmark, 3, 0);

        return bar;
    }

    private DataGridView CreateDatabaseGrid()
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = false,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            MultiSelect = true,
            Margin = new Padding(0)
        };
        UiTheme.StyleDataGrid(grid);
        grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
        grid.RowTemplate.Height = UiTheme.GridRowHeight;
        grid.RowTemplate.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
        grid.CellClick += Grid_CellClick_Incluir;
        grid.CellDoubleClick += Grid_CellDoubleClick_Incluir;
        grid.CellMouseDown += Grid_CellMouseDown_Context;
        grid.CellFormatting += Grid_CellFormatting;
        grid.CellPainting += Grid_CellPainting_Incluir;
        grid.Paint += Grid_Paint_EmptyState;
        grid.SortCompare += Grid_SortCompare;
        grid.Sorted += (_, _) => PinManagerRowFirst();
        grid.ContextMenuStrip = CreateGridContextMenu(grid);
        grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;

        var colSel = new DataGridViewTextBoxColumn
        {
            Name = "colSel",
            HeaderText = "Incluir",
            ReadOnly = true,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            Width = 72,
            MinimumWidth = 72,
            SortMode = DataGridViewColumnSortMode.Automatic
        };
        colSel.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        colSel.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
        colSel.DefaultCellStyle.Font = UiTheme.UiFont(9.75f, FontStyle.Bold);
        colSel.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
        colSel.HeaderCell.Style.Font = UiTheme.UiFont(9.5f, FontStyle.Bold);
        colSel.HeaderCell.Style.ForeColor = UiTheme.TextPrimary;
        grid.Columns.Add(colSel);

        var colTipo = new DataGridViewTextBoxColumn
        {
            Name = "colTipo",
            HeaderText = "Tipo",
            ReadOnly = true,
            FillWeight = 18,
            MinimumWidth = 130,
            SortMode = DataGridViewColumnSortMode.Automatic
        };
        colTipo.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
        colTipo.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
        grid.Columns.Add(colTipo);

        var colNombre = new DataGridViewTextBoxColumn
        {
            Name = "colNombre",
            HeaderText = "Nombre",
            ReadOnly = true,
            FillWeight = 42,
            MinimumWidth = 220,
            SortMode = DataGridViewColumnSortMode.Automatic
        };
        colNombre.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
        colNombre.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
        grid.Columns.Add(colNombre);

        var colDb = new DataGridViewTextBoxColumn
        {
            Name = "colDb",
            HeaderText = "Base en SQL Server",
            ReadOnly = true,
            FillWeight = 26,
            MinimumWidth = 140,
            SortMode = DataGridViewColumnSortMode.Automatic
        };
        colDb.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
        colDb.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
        grid.Columns.Add(colDb);

        // Tamaño de los datos: ayuda a estimar tiempo y espacio del backup.
        var colSize = new DataGridViewTextBoxColumn
        {
            Name = "colSize",
            HeaderText = "Tamaño",
            ReadOnly = true,
            FillWeight = 14,
            MinimumWidth = 96,
            SortMode = DataGridViewColumnSortMode.Automatic
        };
        colSize.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
        colSize.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        colSize.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
        grid.Columns.Add(colSize);

        return grid;
    }

    private void AppendLog(string line) =>
        System.Diagnostics.Debug.WriteLine("[SBBackup] " + line);

    private ContextMenuStrip CreateGridContextMenu(DataGridView grid)
    {
        var menu = new ContextMenuStrip { ShowImageMargin = false };
        var incluir = new ToolStripMenuItem("Incluir en el backup");
        incluir.Click += (_, _) => SetTargetRowsIncluded(grid, true);
        var excluir = new ToolStripMenuItem("Quitar del backup");
        excluir.Click += (_, _) => SetTargetRowsIncluded(grid, false);
        var alternar = new ToolStripMenuItem("Alternar incluir / quitar");
        alternar.Click += (_, _) => ToggleTargetRowsIncluded(grid);
        var incluirVisibles = new ToolStripMenuItem("Incluir todas las visibles");
        incluirVisibles.Click += (_, _) => SetAllVisibleRowsIncluded(grid, true);
        var excluirVisibles = new ToolStripMenuItem("Quitar todas las visibles");
        excluirVisibles.Click += (_, _) => SetAllVisibleRowsIncluded(grid, false);

        menu.Items.Add(incluir);
        menu.Items.Add(excluir);
        menu.Items.Add(alternar);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(incluirVisibles);
        menu.Items.Add(excluirVisibles);

        menu.Opening += (_, _) =>
        {
            var targets = GetContextTargetRows(grid).ToList();
            var hasTargets = targets.Count > 0;
            incluir.Enabled = hasTargets;
            excluir.Enabled = hasTargets;
            alternar.Enabled = hasTargets;
            incluirVisibles.Enabled = grid.Rows.Cast<DataGridViewRow>().Any(r => r.Visible && !r.IsNewRow);
            excluirVisibles.Enabled = incluirVisibles.Enabled;
        };

        return menu;
    }

    private void Grid_CellMouseDown_Context(object? sender, DataGridViewCellMouseEventArgs e)
    {
        if (sender is not DataGridView grid || e.Button != MouseButtons.Right || e.RowIndex < 0)
            return;
        var gr = grid.Rows[e.RowIndex];
        if (gr.IsNewRow || !gr.Visible)
            return;
        grid.ClearSelection();
        gr.Selected = true;
    }

    private void Grid_CellClick_Incluir(object? sender, DataGridViewCellEventArgs e)
    {
        if (sender is not DataGridView grid)
            return;
        if (e.RowIndex < 0 || e.ColumnIndex < 0)
            return;
        if (grid.Columns[e.ColumnIndex].Name != "colSel")
            return;
        ToggleRowInclusion(grid.Rows[e.RowIndex]);
    }

    private void Grid_CellDoubleClick_Incluir(object? sender, DataGridViewCellEventArgs e)
    {
        if (sender is not DataGridView grid || e.RowIndex < 0)
            return;
        if (e.ColumnIndex >= 0 && grid.Columns[e.ColumnIndex].Name == "colSel")
            return;
        var gr = grid.Rows[e.RowIndex];
        if (gr.IsNewRow || !gr.Visible)
            return;
        ToggleRowInclusion(gr);
    }

    private void SetRowInclusion(DataGridViewRow gr, bool selected)
    {
        if (gr.IsNewRow || gr.Tag is not ServerDatabaseRow row)
            return;
        row.Selected = selected;
        gr.Cells["colSel"].Value = selected ? "Sí" : "No";
        gr.DataGridView?.InvalidateCell(gr.Cells["colSel"]);
        UpdateSelectionSummary();
    }

    private void ToggleRowInclusion(DataGridViewRow gr)
    {
        if (gr.IsNewRow || gr.Tag is not ServerDatabaseRow row)
            return;
        SetRowInclusion(gr, !row.Selected);
    }

    private static IEnumerable<DataGridViewRow> GetContextTargetRows(DataGridView grid)
    {
        var selected = grid.SelectedRows
            .Cast<DataGridViewRow>()
            .Where(r => !r.IsNewRow && r.Visible && r.Tag is ServerDatabaseRow)
            .ToList();
        if (selected.Count > 0)
            return selected;

        if (grid.CurrentRow is { IsNewRow: false, Visible: true, Tag: ServerDatabaseRow })
            return [grid.CurrentRow];

        return [];
    }

    private void SetTargetRowsIncluded(DataGridView grid, bool included)
    {
        foreach (var gr in GetContextTargetRows(grid))
            SetRowInclusion(gr, included);
    }

    private void ToggleTargetRowsIncluded(DataGridView grid)
    {
        foreach (var gr in GetContextTargetRows(grid))
            ToggleRowInclusion(gr);
    }

    private void SetAllVisibleRowsIncluded(DataGridView grid, bool included)
    {
        foreach (DataGridViewRow gr in grid.Rows)
        {
            if (gr.IsNewRow || !gr.Visible)
                continue;
            SetRowInclusion(gr, included);
        }
    }

    private void Grid_SortCompare(object? sender, DataGridViewSortCompareEventArgs e)
    {
        if (sender is not DataGridView grid)
            return;

        var rowA = grid.Rows[e.RowIndex1];
        var rowB = grid.Rows[e.RowIndex2];
        if (rowA.Tag is not ServerDatabaseRow a || rowB.Tag is not ServerDatabaseRow b)
        {
            e.SortResult = 0;
            return;
        }

        var colName = grid.Columns[e.Column.Index].Name;
        e.SortResult = colName switch
        {
            "colSel" => a.Selected.CompareTo(b.Selected),
            "colNombre" => CompareNombreSort(a, b),
            "colTipo" => string.Compare(a.GridTipo, b.GridTipo, StringComparison.CurrentCultureIgnoreCase),
            "colDb" => string.Compare(a.PhysicalName, b.PhysicalName, StringComparison.OrdinalIgnoreCase),
            "colSize" => (a.SizeBytes ?? -1).CompareTo(b.SizeBytes ?? -1),
            _ => string.Compare(
                Convert.ToString(e.CellValue1) ?? "",
                Convert.ToString(e.CellValue2) ?? "",
                StringComparison.CurrentCultureIgnoreCase)
        };

        if (e.SortResult == 0)
            e.SortResult = string.Compare(a.PhysicalName, b.PhysicalName, StringComparison.OrdinalIgnoreCase);
    }

    private static int CompareNombreSort(ServerDatabaseRow a, ServerDatabaseRow b)
    {
        var na = a.ExerciseSortOrder ?? ExerciseDisplayHelper.ResolveSortNumber(a.GridNombre, a.PhysicalName);
        var nb = b.ExerciseSortOrder ?? ExerciseDisplayHelper.ResolveSortNumber(b.GridNombre, b.PhysicalName);
        if (na.HasValue && nb.HasValue)
        {
            var c = na.Value.CompareTo(nb.Value);
            if (c != 0)
                return c;
        }
        else if (na.HasValue)
            return -1;
        else if (nb.HasValue)
            return 1;

        return string.Compare(a.GridNombre, b.GridNombre, StringComparison.CurrentCultureIgnoreCase);
    }

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (sender is not DataGridView grid)
            return;
        if (e.RowIndex < 0 || e.ColumnIndex < 0)
            return;
        if (e.CellStyle is null || e.ColumnIndex >= grid.Columns.Count)
            return;
        if (grid.Rows[e.RowIndex].Tag is not ServerDatabaseRow r)
            return;

        var colName = grid.Columns[e.ColumnIndex].Name;
        if (colName == "colSel")
        {
            e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            e.CellStyle.Padding = Padding.Empty;
            return;
        }

        if (colName == "colDb")
            e.CellStyle.Font = UiTheme.UiFont(9.5f, FontStyle.Bold);

        if (colName == "colSize")
        {
            // explícito: las filas alternas tienen su propio estilo y pisaban la alineación de la columna
            e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            e.CellStyle.ForeColor = UiTheme.TextMuted;
            e.CellStyle.Padding = new Padding(0, 0, 10, 0);
        }
    }

    private void PinManagerRowFirst()
    {
        if (_pinningManager)
            return;

        var mgr = ManagerDbName();
        var mgrIndex = -1;
        var firstVisibleIndex = -1;

        for (var i = 0; i < _grid.Rows.Count; i++)
        {
            var gr = _grid.Rows[i];
            if (gr.IsNewRow || !gr.Visible)
                continue;

            if (firstVisibleIndex < 0)
                firstVisibleIndex = i;

            if (gr.Tag is ServerDatabaseRow r && r.PhysicalName.Equals(mgr, StringComparison.OrdinalIgnoreCase))
                mgrIndex = i;
        }

        if (mgrIndex < 0 || firstVisibleIndex < 0 || mgrIndex == firstVisibleIndex)
            return;

        _pinningManager = true;
        try
        {
            var row = _grid.Rows[mgrIndex];
            _grid.Rows.RemoveAt(mgrIndex);
            if (mgrIndex < firstVisibleIndex)
                firstVisibleIndex--;

            _grid.Rows.Insert(firstVisibleIndex, row);
        }
        finally
        {
            _pinningManager = false;
        }
    }

    private void Grid_CellPainting_Incluir(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (sender is not DataGridView grid)
            return;
        if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.ColumnIndex >= grid.Columns.Count)
            return;
        var colName = grid.Columns[e.ColumnIndex].Name;
        if (colName != "colSel" && colName != "colTipo")
            return;
        if (grid.Rows[e.RowIndex].Tag is not ServerDatabaseRow r)
            return;

        // Tipo: etiqueta (igual que en el selector), con «Manager» destacado en oscuro.
        if (colName == "colTipo")
        {
            e.PaintBackground(e.CellBounds, true);
            var chipText = TypeChip.ShortText(r.GridTipo);
            if (chipText.Length > 0)
            {
                e.Graphics!.SmoothingMode = SmoothingMode.AntiAlias;
                TypeChip.Draw(
                    grid, e.Graphics!, chipText,
                    e.CellBounds.X + UiTheme.Scale(grid, 10),
                    e.CellBounds.Y + e.CellBounds.Height / 2,
                    TypeChip.IsManager(r.GridTipo));
            }

            e.Handled = true;
            return;
        }

        e.PaintBackground(e.CellBounds, true);

        var text = r.Selected ? "Sí" : "No";
        var bg = r.Selected ? UiTheme.IncludeYesBg : UiTheme.IncludeNoBg;
        var fg = r.Selected ? UiTheme.IncludeYesFg : UiTheme.IncludeNoFg;

        var g = e.Graphics!;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        const int pillW = 40;
        const int pillH = 22;
        var px = e.CellBounds.X + (e.CellBounds.Width - pillW) / 2;
        var py = e.CellBounds.Y + (e.CellBounds.Height - pillH) / 2;
        var pill = new Rectangle(px, py, pillW, pillH);

        using (var path = UiTheme.RoundedRectangle(pill, pillH / 2))
        using (var brush = new SolidBrush(bg))
            g.FillPath(brush, path);

        TextRenderer.DrawText(
            g, text, UiTheme.UiFont(9.5f, FontStyle.Bold), pill, fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

        e.Handled = true;
    }

    private void Grid_Paint_EmptyState(object? sender, PaintEventArgs e)
    {
        if (sender is not DataGridView grid || grid.Rows.Count > 0)
            return;

        var msg = string.IsNullOrEmpty(_connectionString)
            ? "Conectá para ver las bases"
            : "No se encontraron bases para mostrar";

        TextRenderer.DrawText(
            e.Graphics, msg, UiTheme.UiFont(11.5f), grid.ClientRectangle, UiTheme.TextMuted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    private void PopulateEmpresaPicker()
    {
        _suspendEmpresaFilter = true;
        try
        {
            var items = new List<DatabasePickerItem>
            {
                new("Todas las empresas", "", $"{_rows.Count} bases", payload: null)
            };

            var groups = _rows
                .Where(r => !string.IsNullOrEmpty(r.MatchedEmpCode))
                .GroupBy(r => r.MatchedEmpCode!, StringComparer.OrdinalIgnoreCase)
                .Select(g => (
                    Code: g.Key,
                    Name: g.Select(r => r.FriendlyName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))?.Trim() ?? g.Key,
                    Count: g.Count()))
                .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase);

            foreach (var g in groups)
                items.Add(new DatabasePickerItem(g.Name, g.Code, g.Count == 1 ? "1 base" : $"{g.Count} bases", payload: g.Code));

            _empresaPicker.SetItems(items, preferredPhysical: null, selectFirstIfNone: true);
        }
        finally
        {
            _suspendEmpresaFilter = false;
        }

        ApplyRowVisibilityFilter();
    }

    private static void AddTopBarLabel(TableLayoutPanel bar, string text, int column)
    {
        var lbl = new Label
        {
            Text = text,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoSize = false,
            Margin = new Padding(0, 0, 4, 0)
        };
        UiTheme.StyleLabel(lbl, muted: true);
        bar.Controls.Add(lbl, column, 0);
    }

    private void ApplyRowVisibilityFilter()
    {
        if (_empresaPicker is null || _txtSearch is null)
            return;

        // null = «Todas las empresas»
        var code = _suspendEmpresaFilter ? null : _empresaPicker.Selected?.Payload as string;
        var terms = DatabasePicker.Normalize(_txtSearch.Text)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var mgr = ManagerDbName();

        // Ocultar la fila actual de la grilla lanza una excepción: se suelta antes de filtrar.
        _grid.CurrentCell = null;

        foreach (DataGridViewRow gr in _grid.Rows)
        {
            if (gr.IsNewRow || gr.Tag is not ServerDatabaseRow r)
                continue;

            var isMgr = r.PhysicalName.Equals(mgr, StringComparison.OrdinalIgnoreCase);
            var matchesEmpresa = code is null
                || isMgr
                || (r.MatchedEmpCode is not null && r.MatchedEmpCode.Equals(code, StringComparison.OrdinalIgnoreCase));

            var matchesText = true;
            if (terms.Length > 0)
            {
                var haystack = DatabasePicker.Normalize(
                    $"{BejermanDatabaseRules.DisplayNameWithCompany(r)} {r.FriendlyName} {r.GridNombre} " +
                    $"{r.PhysicalName} {r.GridTipo} {r.MatchedEmpCode}");
                matchesText = terms.All(t => haystack.Contains(t, StringComparison.Ordinal));
            }

            gr.Visible = matchesEmpresa && matchesText;
        }

        PinManagerRowFirst();
        UpdateSelectionSummary();
    }

    private async Task LoadDatabasesAsync()
    {
        if (IsDisposed || !IsHandleCreated)
            return;

        if (!AppSession.IsConnected || string.IsNullOrEmpty(AppSession.ConnectionString))
        {
            SetConnectionStatus(false, null);
            return;
        }

        _connectionString = AppSession.ConnectionString;
        SetConnectionStatus(true, AppSession.ServerName);
        var ct = _lifetimeCts?.Token ?? CancellationToken.None;

        try
        {
            _suspendEmpresaFilter = true;
            _empresaPicker.SetItems(
                [new DatabasePickerItem("Todas las empresas", "", "", payload: null)],
                preferredPhysical: null,
                selectFirstIfNone: true);
            _empresaPicker.Enabled = false;
            _grid.Rows.Clear();
            _rows.Clear();

            var server = AppSession.ServerName ?? "";
            var progress = new Progress<string>(msg =>
            {
                if (!IsDisposed && IsHandleCreated)
                    AppendLog(msg);
            });
            AppendLog("Listando bases Bejerman (sin master, model, msdb ni tempdb)…");

            var list = await _bejermanCatalog
                .LoadAsync(_connectionString, progress, ct)
                .ConfigureAwait(true);

            if (IsDisposed || !IsHandleCreated || ct.IsCancellationRequested)
                return;

            _rows.AddRange(list);

            var mgrName = ManagerDbName();

            // Tamaño de cada base (informativo): una sola consulta; si falla, la columna muestra «—».
            var sizes = await BackupCoordinator.ReadDatabaseSizesAsync(_connectionString, ct).ConfigureAwait(true);
            if (IsDisposed || !IsHandleCreated || ct.IsCancellationRequested)
                return;

            foreach (var row in _rows)
            {
                var isManager = row.PhysicalName.Equals(mgrName, StringComparison.OrdinalIgnoreCase);
                row.Selected = isManager;
                row.SizeBytes = sizes.TryGetValue(row.PhysicalName, out var bytes) ? bytes : null;

                var incluir = row.Selected ? "Sí" : "No";
                var i = _grid.Rows.Add(
                    incluir,
                    row.GridTipo,
                    BejermanDatabaseRules.DisplayNameWithCompany(row), // con la empresa: «Facilities SA · Ejercicio 29»
                    row.PhysicalName,
                    FormatSize(row));
                _grid.Rows[i].Tag = row;
            }

            PinManagerRowFirst();
            PopulateEmpresaPicker();
            _empresaPicker.Enabled = true;
            UpdateSelectionSummary();

            SetConnectionStatus(true, server);
            AppendLog($"Se listaron {_rows.Count} bases. Listo para respaldar.");
        }
        catch (OperationCanceledException)
        {
            // Ventana cerrada mientras cargaba: no mostrar error.
        }
        catch (Exception ex)
        {
            if (IsDisposed || !IsHandleCreated)
                return;

            SetConnectionStatus(false, null);
            try
            {
                MessageBox.Show(
                    this,
                    UserMessageSpanish.FriendlyError(
                        "No se pudo armar el listado de bases. Revisá la conexión y volvé a conectar desde la pantalla principal.",
                        ex),
                    Text,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            catch (ObjectDisposedException)
            {
                // Form cerrado entre el check y el Show.
            }

            if (!IsDisposed && IsHandleCreated)
                AppendLog("ERROR: " + ex);
        }
        finally
        {
            if (!IsDisposed)
                _suspendEmpresaFilter = false;
        }
    }

    private static string FormatSize(ServerDatabaseRow row) =>
        row.SizeBytes is { } bytes ? ProgressText.FormatBytes(bytes) : "—";

    private void SetConnectionStatus(bool connected, string? server)
    {
        if (IsDisposed || !IsHandleCreated)
            return;
        UiTheme.SetConnectionStatusLabel(_lblConnStatus, connected, server);
    }

    private string ManagerDbName() => BejermanDatabaseRules.ResolveManagerDbName(_config);

    /// <summary>
    /// TODAS las bases marcadas, estén visibles o no. Antes las que quedaban ocultas por el filtro
    /// de empresa se salteaban sin avisar; el filtro es solo una ayuda para ver la lista.
    /// </summary>
    private List<ServerDatabaseRow> GetSelectedRows() => _rows.Where(r => r.Selected).ToList();

    /// <summary>Contador de la lista y resumen «qué se va a respaldar» junto al botón.</summary>
    private void UpdateSelectionSummary()
    {
        if (_lblSelectionSummary is null || _lblListCount is null)
            return;

        var selected = GetSelectedRows();
        _lblListCount.Text = $"{selected.Count} de {_rows.Count} marcadas";

        if (selected.Count == 0)
        {
            _lblSelectionSummary.ForeColor = UiTheme.TextMuted;
            _lblSelectionSummary.Text = "Marcá al menos una base en la lista para respaldar.";
            _toolTip.SetToolTip(_lblSelectionSummary, "");
            return;
        }

        var visible = new HashSet<ServerDatabaseRow>();
        foreach (DataGridViewRow gr in _grid.Rows)
        {
            if (!gr.IsNewRow && gr.Visible && gr.Tag is ServerDatabaseRow vr)
                visible.Add(vr);
        }

        var hidden = selected.Count(r => !visible.Contains(r));
        var knownBytes = selected.Where(r => r.SizeBytes.HasValue).Sum(r => r.SizeBytes!.Value);

        var text = selected.Count == 1
            ? "Se va a respaldar 1 base"
            : $"Se van a respaldar {selected.Count} bases";
        if (knownBytes > 0)
            text += "  ·  " + ProgressText.FormatBytes(knownBytes);
        if (hidden > 0)
            text += hidden == 1
                ? "  ·  1 marcada fuera del filtro actual (también se respalda)"
                : $"  ·  {hidden} marcadas fuera del filtro actual (también se respaldan)";

        _lblSelectionSummary.ForeColor = UiTheme.PrimaryDark;
        _lblSelectionSummary.Text = text;

        var names = selected.Take(25).Select(r => "• " + BejermanDatabaseRules.DisplayNameWithCompany(r) + "  [" + r.PhysicalName + "]");
        var tip = string.Join("\r\n", names);
        if (selected.Count > 25)
            tip += $"\r\n… y {selected.Count - 25} más";
        _toolTip.SetToolTip(_lblSelectionSummary, tip);
    }

    private async Task RunAsync()
    {
        if (string.IsNullOrEmpty(_connectionString))
        {
            MessageBox.Show(this, "Conectá al servidor SQL desde la pantalla principal.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var folder = string.IsNullOrWhiteSpace(_outputFolder)
            ? OutputPathHelper.GetDefaultOutputDirectory()
            : _outputFolder.Trim();
        if (!OutputPathHelper.TryValidateWriteAccess(folder, out var pathError))
        {
            MessageBox.Show(this, pathError, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        folder = OutputPathHelper.ResolveWorkspaceDirectory(folder);
        _outputFolder = folder;
        _txtFolder.Text = folder;

        var selected = GetSelectedRows();
        if (selected.Count == 0)
        {
            MessageBox.Show(this, "Marcá al menos una base con «Sí» en la columna Incluir.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _btnRun.Enabled = false;
        _progressSession.Begin("Preparando");

        var log = new Progress<string>(AppendLog);
        var uiProgress = new Progress<BackupProgressUpdate>(ApplyBackupProgress);

        try
        {
            var result = await _backup.RunBackupsAsync(
                    _connectionString,
                    selected,
                    folder,
                    log,
                    uiProgress,
                    CancellationToken.None)
                .ConfigureAwait(true);
            AppendLog("Operación finalizada.");

            _progressSession.Finish("Backup completo");

            if (!string.IsNullOrEmpty(result.ZipFilePath))
                OpenFolderInExplorer(result.OutputDirectory);
            else if (!string.IsNullOrEmpty(result.OutputDirectory))
                OpenFolderInExplorer(result.OutputDirectory);

            ResetUiAfterBackup();
        }
        catch (ZipCreationException ex)
        {
            AppendLog("ERROR ZIP: " + ex);
            var failure = ex.InnerException ?? ex;
            var prompt = UserMessageSpanish.ZipFailurePrompt(ex.ZipPath, ex.OutputDirectory, failure);
            var keepBak = MessageBox.Show(
                this,
                prompt,
                Text,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning) == DialogResult.Yes;

            if (keepBak)
            {
                WorkspaceFileCleanup.RemoveZipFile(ex.ZipPath, log);
                OpenFolderInExplorer(ex.OutputDirectory);
                ResetUiAfterBackup();
                return;
            }

            WorkspaceFileCleanup.RemoveBakFilesOnly(folder, ex.BackupPaths, log);
            MessageBox.Show(
                this,
                "Se descartaron los archivos .bak porque elegiste no conservarlos.",
                Text,
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (UnauthorizedAccessException ex)
        {
            AppendLog("ERROR: " + ex);
            MessageBox.Show(
                this,
                OutputPathHelper.FormatAccessDeniedMessage(folder, ex),
                Text,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        catch (IOException ex)
        {
            AppendLog("ERROR: " + ex);
            MessageBox.Show(
                this,
                OutputPathHelper.FormatIOException(ex, folder),
                Text,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        catch (InvalidOperationException ex)
        {
            AppendLog("ERROR: " + ex);
            MessageBox.Show(
                this,
                UserMessageSpanish.FriendlyError(
                    "No se pudo completar el backup en el servidor SQL (permisos o configuración del motor).",
                    ex),
                Text,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        catch (Exception ex)
        {
            AppendLog("ERROR: " + ex);
            MessageBox.Show(
                this,
                UserMessageSpanish.FriendlyError(
                    "Ocurrió un error durante el backup. Si el problema continúa, probá con menos bases o otra carpeta de destino.",
                    ex),
                Text,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        finally
        {
            // Si terminó con error o se descartó, no dejar la barra «corriendo» ni con valores viejos.
            if (_progressSession.IsRunning)
                _progressSession.Reset("El backup no se completó.");
            _btnRun.Enabled = true;
        }
    }

    private void ResetUiAfterBackup()
    {
        var mgr = ManagerDbName();
        foreach (DataGridViewRow gr in _grid.Rows)
        {
            if (gr.IsNewRow || gr.Tag is not ServerDatabaseRow row)
                continue;

            var isManager = row.PhysicalName.Equals(mgr, StringComparison.OrdinalIgnoreCase);
            row.Selected = isManager;
            gr.Cells["colSel"].Value = isManager ? "Sí" : "No";
        }

        _grid.ClearSelection();
        _grid.Invalidate();

        _suspendEmpresaFilter = true;
        try
        {
            _empresaPicker.SelectFirst();
            _txtSearch.Clear();
        }
        finally
        {
            _suspendEmpresaFilter = false;
        }

        ApplyRowVisibilityFilter();
        UpdateSelectionSummary();
        // La barra queda en «Backup completo» con el tiempo total; se reinicia al próximo backup.
    }

    private void ApplyBackupProgress(BackupProgressUpdate u)
    {
        var stageTitle = u.StageCount > 1
            ? $"Etapa {u.StageIndex + 1} de {u.StageCount} · {u.StageName}"
            : u.StageName;

        _progressSession.Update(
            stageKey: u.StageName,
            title: stageTitle,
            detail: u.Status,
            done: u.DoneUnits,
            total: u.TotalUnits,
            indeterminate: u.Indeterminate);
    }

    private void OpenFolderInExplorer(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                UserMessageSpanish.FriendlyError(
                    "No se pudo abrir la carpeta en el Explorador de archivos.",
                    ex),
                Text,
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }
}
