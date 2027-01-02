using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace NcStudioProbeGen
{
    public class ToolpathSeg
    {
        public double X1, Y1, Z1, X2, Y2, Z2;
        public int Kind; // 0 = rapid, 1 = cut, 2 = part outline, 3 = lead-in/out/ramp
        public int OpId = -1;
        public double Feed = 0.0;
        public ToolpathSeg(double x1, double y1, double x2, double y2, int kind)
        {
            X1 = x1; Y1 = y1; Z1 = 0; X2 = x2; Y2 = y2; Z2 = 0; Kind = kind;
        }
        public ToolpathSeg(double x1, double y1, double z1, double x2, double y2, double z2, int kind)
        {
            X1 = x1; Y1 = y1; Z1 = z1; X2 = x2; Y2 = y2; Z2 = z2; Kind = kind;
        }
        public ToolpathSeg(double x1, double y1, double z1, double x2, double y2, double z2, int kind, double feed)
        {
            X1 = x1; Y1 = y1; Z1 = z1; X2 = x2; Y2 = y2; Z2 = z2; Kind = kind; Feed = feed;
        }
    }

    public class ContourPointsDialog : Form
    {
        private MainForm main;
        private WorkpieceSpec workpiece;
        private ContourPath workingPath;
        private DataGridView grid;
        private CheckBox chkClosed;
        private Label lblSummary;
        private ToolTip dlgTip;
        private bool suppressGrid = false;

        public ContourPath ResultPath { get { return workingPath; } }

        protected override void Dispose(bool disposing)
        {
            if (disposing && dlgTip != null) { dlgTip.Dispose(); dlgTip = null; }
            base.Dispose(disposing);
        }

        public ContourPointsDialog(MainForm ownerMain, ContourPath initial)
            : this(ownerMain, initial, null)
        {
        }

        public ContourPointsDialog(MainForm ownerMain, ContourPath initial, WorkpieceSpec wp)
        {
            main = ownerMain;
            workpiece = wp;
            workingPath = (initial != null) ? initial.Clone() : new ContourPath();
            if (workingPath.Vertices == null) workingPath.Vertices = new List<ContourVertex>();
            InitUI();
            LoadGridFromPath();
        }

        private void InitUI()
        {
            this.Text = "Редактор точек и дуг контура (X, Y, Bulge)";
            this.Size = new Size(640, 440);
            this.MinimumSize = new Size(560, 380);
            this.FormBorderStyle = FormBorderStyle.Sizable;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.KeyPreview = true;
            dlgTip = new ToolTip();
            this.BackColor = Color.FromArgb(22, 26, 34);
            this.ForeColor = Color.FromArgb(230, 236, 246);
            this.Font = new Font("Segoe UI", 8.6F);

            Panel pnlTop = new Panel();
            pnlTop.Dock = DockStyle.Top;
            pnlTop.Height = 34;
            pnlTop.BackColor = Color.FromArgb(28, 34, 46);
            pnlTop.Padding = new Padding(10, 6, 10, 4);

            chkClosed = new CheckBox();
            chkClosed.Text = "Замкнуть контур";
            chkClosed.Checked = workingPath.Closed;
            chkClosed.Location = new Point(10, 7);
            chkClosed.Size = new Size(150, 22);
            chkClosed.ForeColor = Color.FromArgb(140, 210, 255);
            chkClosed.Font = new Font("Segoe UI", 8.6F, FontStyle.Bold);
            chkClosed.CheckedChanged += delegate {
                workingPath.Closed = chkClosed.Checked;
                UpdateSummary();
            };

            lblSummary = new Label();
            lblSummary.Location = new Point(170, 8);
            lblSummary.Size = new Size(440, 20);
            lblSummary.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblSummary.ForeColor = Color.FromArgb(165, 220, 175);
            lblSummary.Font = new Font("Consolas", 8.2F);

            pnlTop.Controls.Add(chkClosed);
            pnlTop.Controls.Add(lblSummary);

            Panel pnlTools = new Panel();
            pnlTools.Dock = DockStyle.Right;
            pnlTools.Width = 152;
            pnlTools.BackColor = Color.FromArgb(28, 33, 44);
            pnlTools.Padding = new Padding(8, 8, 8, 8);

            int y = 8;
            Button bAdd = MakeToolBtn("+ Добавить", y, Color.FromArgb(35, 134, 54)); y += 32;
            bAdd.Click += delegate { AddRow(0.0, 0.0, 0.0); };

            Button bDel = MakeToolBtn("Удалить", y, Color.FromArgb(110, 48, 56)); y += 32;
            bDel.Click += BtnDeleteRow_Click;

            Button bUp = MakeToolBtn("▲ Вверх", y, Color.FromArgb(46, 56, 74)); y += 32;
            bUp.Click += delegate { MoveSelectedRow(-1); };

            Button bDown = MakeToolBtn("▼ Вниз", y, Color.FromArgb(46, 56, 74)); y += 38;
            bDown.Click += delegate { MoveSelectedRow(1); };

            Button bDro = MakeToolBtn("Взять DRO (X,Y)", y, Color.FromArgb(36, 72, 118)); y += 32;
            bDro.Click += BtnAddDro_Click;

            Button bDxf = MakeToolBtn("Импорт DXF...", y, Color.FromArgb(118, 72, 152)); y += 32;
            bDxf.Click += BtnImportDxf_Click;

            Button bKmm = MakeToolBtn("Из обмера КИМ", y, Color.FromArgb(35, 96, 118));
            bKmm.Click += BtnImportKmm_Click;

            dlgTip.SetToolTip(chkClosed, "Соединить последнюю точку с первой");
            dlgTip.SetToolTip(bAdd, "Добавить новую вершину в конец контура");
            dlgTip.SetToolTip(bDel, "Удалить выбранную точку (клавиша Delete)");
            dlgTip.SetToolTip(bUp, "Переместить выбранную точку выше");
            dlgTip.SetToolTip(bDown, "Переместить выбранную точку ниже");
            dlgTip.SetToolTip(bDro, "Добавить текущие координаты X, Y из DRO NcStudio");
            dlgTip.SetToolTip(bDxf, "Загрузить контур из файла AutoCAD ASCII DXF");
            dlgTip.SetToolTip(bKmm, "Перенести точки из последнего обмера КИМ");

            pnlTools.Controls.AddRange(new Control[] { bAdd, bDel, bUp, bDown, bDro, bDxf, bKmm });

            Panel pnlBottom = new Panel();
            pnlBottom.Dock = DockStyle.Bottom;
            pnlBottom.Height = 46;
            pnlBottom.BackColor = Color.FromArgb(26, 30, 40);

            Label lHint = new Label();
            lHint.Text = "Bulge = tan(угол_дуги / 4): 0 = отрезок, +1 = +180° CCW, -1 = -180° CW";
            lHint.Location = new Point(10, 14);
            lHint.Size = new Size(400, 18);
            lHint.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lHint.ForeColor = Color.FromArgb(165, 185, 212);
            lHint.Font = new Font("Segoe UI", 7.8F);

            Button bOk = new Button();
            bOk.Text = "OK";
            bOk.Location = new Point(428, 8);
            bOk.Size = new Size(92, 30);
            bOk.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bOk.BackColor = Color.FromArgb(35, 134, 54);
            bOk.ForeColor = Color.White;
            bOk.FlatStyle = FlatStyle.Flat;
            bOk.Font = new Font("Segoe UI", 8.8F, FontStyle.Bold);
            bOk.Click += delegate {
                CommitGridToPath();
                if (workingPath.Vertices.Count < 2)
                {
                    MessageBox.Show("Контур должен содержать минимум 2 точки!", "Контур", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                this.DialogResult = DialogResult.OK;
                this.Close();
            };

            Button bCancel = new Button();
            bCancel.Text = "Отмена";
            bCancel.DialogResult = DialogResult.Cancel;
            bCancel.Location = new Point(526, 8);
            bCancel.Size = new Size(88, 30);
            bCancel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bCancel.BackColor = Color.FromArgb(52, 60, 74);
            bCancel.ForeColor = Color.White;
            bCancel.FlatStyle = FlatStyle.Flat;
            bCancel.Click += delegate { this.DialogResult = DialogResult.Cancel; this.Close(); };

            this.AcceptButton = bOk;
            this.CancelButton = bCancel;

            pnlBottom.Controls.AddRange(new Control[] { lHint, bOk, bCancel });

            grid = new DataGridView();
            grid.Dock = DockStyle.Fill;
            grid.BackgroundColor = Color.FromArgb(16, 20, 26);
            grid.GridColor = Color.FromArgb(46, 54, 70);
            grid.BorderStyle = BorderStyle.FixedSingle;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.RowHeadersVisible = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.MultiSelect = false;
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(36, 44, 58);
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.FromArgb(220, 232, 248);
            grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 8.4F, FontStyle.Bold);
            grid.DefaultCellStyle.BackColor = Color.FromArgb(20, 24, 32);
            grid.DefaultCellStyle.ForeColor = Color.White;
            grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(37, 77, 126);
            grid.DefaultCellStyle.SelectionForeColor = Color.White;
            grid.DefaultCellStyle.Font = new Font("Consolas", 9.0F);
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;

            DataGridViewTextBoxColumn colN = new DataGridViewTextBoxColumn();
            colN.HeaderText = "#";
            colN.ReadOnly = true;
            colN.FillWeight = 14F;
            colN.SortMode = DataGridViewColumnSortMode.NotSortable;

            DataGridViewTextBoxColumn colX = new DataGridViewTextBoxColumn();
            colX.HeaderText = "X (мм)";
            colX.FillWeight = 29F;
            colX.SortMode = DataGridViewColumnSortMode.NotSortable;

            DataGridViewTextBoxColumn colY = new DataGridViewTextBoxColumn();
            colY.HeaderText = "Y (мм)";
            colY.FillWeight = 29F;
            colY.SortMode = DataGridViewColumnSortMode.NotSortable;

            DataGridViewTextBoxColumn colB = new DataGridViewTextBoxColumn();
            colB.HeaderText = "Bulge (дуга)";
            colB.FillWeight = 28F;
            colB.SortMode = DataGridViewColumnSortMode.NotSortable;

            grid.Columns.AddRange(new DataGridViewColumn[] { colN, colX, colY, colB });
            grid.AccessibleName = "Таблица вершин и дуг контура";
            grid.KeyDown += delegate(object s, KeyEventArgs ke) {
                if (ke.KeyCode == Keys.Delete && !grid.IsCurrentCellInEditMode && grid.SelectedRows.Count > 0)
                {
                    BtnDeleteRow_Click(s, EventArgs.Empty);
                    ke.Handled = true;
                }
            };
            grid.CellEndEdit += delegate(object s, DataGridViewCellEventArgs ce) {
                if (!suppressGrid)
                {
                    if (ce.RowIndex >= 0 && ce.ColumnIndex >= 1 && ce.ColumnIndex <= 3)
                    {
                        DataGridViewCell cell = grid.Rows[ce.RowIndex].Cells[ce.ColumnIndex];
                        double tmp;
                        string raw = cell.Value != null ? cell.Value.ToString().Trim().Replace(',', '.') : "";
                        bool okNum = double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out tmp) && !double.IsNaN(tmp) && !double.IsInfinity(tmp);
                        cell.Style.BackColor = okNum ? Color.FromArgb(20, 24, 32) : Color.FromArgb(72, 28, 32);
                    }
                    CommitGridToPath();
                    UpdateSummary();
                }
            };

            this.Controls.Add(grid);
            this.Controls.Add(pnlTools);
            this.Controls.Add(pnlTop);
            this.Controls.Add(pnlBottom);
        }

        private Button MakeToolBtn(string text, int y, Color bg)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = new Point(8, y);
            b.Size = new Size(136, 26);
            b.BackColor = bg;
            b.ForeColor = Color.White;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.Font = new Font("Segoe UI", 8.1F, FontStyle.Bold);
            return b;
        }

        private void LoadGridFromPath()
        {
            suppressGrid = true;
            try
            {
                grid.Rows.Clear();
                for (int i = 0; i < workingPath.Vertices.Count; i++)
                {
                    ContourVertex v = workingPath.Vertices[i];
                    grid.Rows.Add(
                        (i + 1).ToString(CultureInfo.InvariantCulture),
                        v.X.ToString("0.###", CultureInfo.InvariantCulture),
                        v.Y.ToString("0.###", CultureInfo.InvariantCulture),
                        v.Bulge.ToString("0.####", CultureInfo.InvariantCulture));
                }
                chkClosed.Checked = workingPath.Closed;
                UpdateSummary();
            }
            finally { suppressGrid = false; }
        }

        private static double ParseCell(object val, double def)
        {
            if (val == null) return def;
            double v;
            if (double.TryParse(val.ToString().Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)
                && !double.IsNaN(v) && !double.IsInfinity(v))
                return v;
            return def;
        }

        private void CommitGridToPath()
        {
            List<ContourVertex> list = new List<ContourVertex>();
            for (int i = 0; i < grid.Rows.Count; i++)
            {
                double x = ParseCell(grid.Rows[i].Cells[1].Value, 0.0);
                double y = ParseCell(grid.Rows[i].Cells[2].Value, 0.0);
                double b = ParseCell(grid.Rows[i].Cells[3].Value, 0.0);
                list.Add(new ContourVertex(x, y, b));
            }
            workingPath.Vertices = list;
            workingPath.Closed = chkClosed.Checked;
        }

        private void UpdateSummary()
        {
            int n = workingPath.Vertices.Count;
            int arcs = 0;
            for (int i = 0; i < n; i++)
                if (Math.Abs(workingPath.Vertices[i].Bulge) > 1e-6) arcs++;
            lblSummary.Text = string.Format(CultureInfo.InvariantCulture,
                "Точек: {0} | Дуг: {1} | {2}", n, arcs, workingPath.Closed ? "Замкнутый" : "Открытый");
        }

        private void AddRow(double x, double y, double bulge)
        {
            CommitGridToPath();
            workingPath.Vertices.Add(new ContourVertex(x, y, bulge));
            LoadGridFromPath();
            if (grid.Rows.Count > 0)
            {
                grid.ClearSelection();
                grid.Rows[grid.Rows.Count - 1].Selected = true;
            }
        }

        private void BtnDeleteRow_Click(object sender, EventArgs e)
        {
            if (grid.SelectedRows.Count == 0) return;
            int idx = grid.SelectedRows[0].Index;
            CommitGridToPath();
            if (idx >= 0 && idx < workingPath.Vertices.Count)
            {
                workingPath.Vertices.RemoveAt(idx);
                LoadGridFromPath();
                if (grid.Rows.Count > 0)
                {
                    int sel = Math.Min(idx, grid.Rows.Count - 1);
                    grid.Rows[sel].Selected = true;
                }
            }
        }

        private void MoveSelectedRow(int dir)
        {
            if (grid.SelectedRows.Count == 0) return;
            int idx = grid.SelectedRows[0].Index;
            CommitGridToPath();
            int dst = idx + dir;
            if (idx < 0 || idx >= workingPath.Vertices.Count || dst < 0 || dst >= workingPath.Vertices.Count) return;
            ContourVertex tmp = workingPath.Vertices[idx];
            workingPath.Vertices[idx] = workingPath.Vertices[dst];
            workingPath.Vertices[dst] = tmp;
            LoadGridFromPath();
            grid.ClearSelection();
            grid.Rows[dst].Selected = true;
        }

        private void BtnAddDro_Click(object sender, EventArgs e)
        {
            double dx, dy, dz;
            if (main != null && main.TryGetLiveDro(out dx, out dy, out dz))
            {
                AddRow(dx, dy, 0.0);
            }
            else
            {
                MessageBox.Show("DLL-мост не подключён — не удалось прочитать координаты DRO.", "DRO", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void BtnImportDxf_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Filter = "AutoCAD ASCII DXF (*.dxf)|*.dxf|Все файлы (*.*)|*.*";
                if (main != null) ofd.InitialDirectory = main.GetAppDir();
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                bool shift = (MessageBox.Show("Сдвинуть контур DXF к локальному нулю (0,0)?\r\n«Да» — выровнять левый нижний угол в (0,0).\r\n«Нет» — сохранить исходные координаты из DXF.",
                    "Импорт DXF", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes);
                DxfImportResult res = DxfImporter.ParseFile(ofd.FileName, shift);
                if (!res.Success || res.Contours.Count == 0)
                {
                    MessageBox.Show(res.ErrorMessage, "Импорт DXF", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                ContourPath chosen = res.Contours[0];
                if (res.Contours.Count > 1)
                {
                    // Pick the largest contour by vertex/bounding area
                    double bestScore = -1.0;
                    for (int i = 0; i < res.Contours.Count; i++)
                    {
                        double sc = Math.Abs(res.Contours[i].ComputeSignedArea2()) + res.Contours[i].Vertices.Count;
                        if (sc > bestScore) { bestScore = sc; chosen = res.Contours[i]; }
                    }
                }
                workingPath = chosen.Clone();
                LoadGridFromPath();
                MessageBox.Show(res.Notice, "Импорт DXF выполнен", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void BtnImportKmm_Click(object sender, EventArgs e)
        {
            if (main == null) return;
            List<ScanPoint> pts = main.GetLastScanPoints();
            List<MeasuredFeature> feats = main.GetLastFeatures();
            if (pts == null || pts.Count < 2)
            {
                MessageBox.Show("В разделе КИМ нет снятых точек контура (минимум 2 точки).", "Из обмера КИМ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            int targetFeatId = -1;
            for (int i = feats.Count - 1; i >= 0; i--)
            {
                if (feats[i].Kind == 3 && feats[i].Valid) { targetFeatId = feats[i].Id; break; }
            }
            ContourPath cp = new ContourPath();
            cp.Name = "Контур КИМ";
            cp.Closed = true;
            for (int i = 0; i < pts.Count; i++)
            {
                if (pts[i].DirTag == "Z-") continue;
                if (targetFeatId < 0 || pts[i].FeatureId == targetFeatId)
                {
                    double lx = pts[i].X;
                    double ly = pts[i].Y;
                    if (workpiece != null)
                    {
                        double dx = lx - workpiece.BaseX;
                        double dy = ly - workpiece.BaseY;
                        if (workpiece.ApplyRotation && Math.Abs(workpiece.AngleDeg) > 1e-4)
                        {
                            double rad = -workpiece.AngleDeg * Math.PI / 180.0;
                            lx = dx * Math.Cos(rad) - dy * Math.Sin(rad);
                            ly = dx * Math.Sin(rad) + dy * Math.Cos(rad);
                        }
                        else
                        {
                            lx = dx;
                            ly = dy;
                        }
                    }
                    cp.Vertices.Add(new ContourVertex(lx, ly, 0.0));
                }
            }
            cp.StripDuplicateVertices(1e-4);
            if (cp.Vertices.Count < 2)
            {
                MessageBox.Show("Не найдено XY точек контура в замере КИМ.", "Из обмера КИМ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            workingPath = cp;
            LoadGridFromPath();
        }
    }

    public class MillForm : Form
    {
        private MainForm main;
        private bool hostedMode = false;
        private WorkpieceSpec boundWorkpiece = new WorkpieceSpec();
        private CamOperation boundOperation = CamOperation.CreateDefault(CamOpKind.Chamfer45);

        public event EventHandler OperationChanged;
        public event EventHandler ContentHeightChanged;

        public event Action<string> ActiveParamChanged;
        public event Action ToolLibraryRequested;
        private ToolLibrary toolLibrary = null;
        private Panel pnlToolRow;
        private ComboBox cbToolPreset;
        private Button[] anchorButtons = new Button[9];
        private Button[] featureAnchorButtons = new Button[9];
        private int selectedAnchor = 4; // 0=TL,1=TC,2=TR,3=ML,4=MC(Center),5=MR,6=BL,7=BC,8=BR
        private int selectedFeatureAnchor = 4; // 0..8 feature's own anchor
        private Label lblAnchorName;
        private Label lblFeatureAnchorName;
        private PartProject boundProject = null;
        private static readonly string[] AnchorLabels = new string[] {
            "Лев.верх", "Верх", "Прав.верх",
            "Лево", "Центр", "Право",
            "Лев.низ", "Низ", "Прав.низ"
        };

        private Panel pnlLeft, pnlRightHost, pnlOpOffset;
        private Panel pnlOpChamfer, pnlOpFace, pnlOpBore, pnlOpPocket, pnlOpGrid, pnlOpCircle, pnlOpSlot, pnlOpContour, pnlOpBoss, pnlOpTextEngrave;
        private GroupBox gbSource, gbCommon;
        private Panel pnlAdvWrap, pnlAdvanced;
        private Button btnAdvToggle;
        private bool advExpanded = false;
        private bool forceLocalGen = false;
        private bool showLocalOrigin = false;
        private BufferedPanel pnlToolpath;
        private SplitContainer splitMill;

        private ComboBox cbOp, cbLocalOrigin, cbChGeom, cbChEdgeDir, cbChScanSide;
        private ComboBox cbEntryZ, cbLeadType, cbCutDir;
        private ComboBox cbBoreMode, cbGridMode, cbCircleMode, cbContourSide;
        private Label lblLocalOrigin, lblOpHeader, lblBorePitchOrPeck, lblGridPitchOrPeck, lblCirclePitchOrPeck;
        private TextBox tbOpOffsetX, tbOpOffsetY, tbStartZ;
        private ComboBox cbSetupSide;
        private TextBox tbTabsCount, tbTabsWidth, tbTabsHeight;
        private TextBox tbTextEngrave, tbTextHeight, tbTextDepth, tbTextPassZ, tbTextToolD, tbTextAngle;
        private CheckBox chkTextMirrorX, chkTextVCarve;
        private TextBox tbBaseX, tbBaseY, tbBaseZ, tbMillProbeF, tbMillProbeZF;
        private TextBox tbPartAngle, tbPartThick;
        private CheckBox chkApplyAngle, chkPauseToolChange;
        private Label lblApplyAngle;
        private Button btnMillCorners, btnProbeAngle, btnQuickProbe;
        private Label lblProbeHint;

        private bool activeRotActive = false;
        private double activeRotCx = 0.0, activeRotCy = 0.0, activeRotDeg = 0.0;
        private int lastStockKind = 0; // 0=none, 1=rect, 2=circle
        private double lastStockX0 = 0, lastStockY0 = 0, lastStockX1 = 0, lastStockY1 = 0;
        private double lastStockCx = 0, lastStockCy = 0, lastStockR = 0;
        private bool lastChamferTooLarge = false;
        private CheckBox chkMill3D, chkShowRest;
        private Bitmap restBitmap = null;
        private double restWorldX0 = 0, restWorldY0 = 0, restWorldX1 = 0, restWorldY1 = 0;
        private double lastCoveragePct = -1.0;
        private double lastRestPct = -1.0;
        private int arcMismatchCount = 0;
        private string lastArcMismatch = "";
        private List<ToolpathSeg> previewSegs = new List<ToolpathSeg>();
        private double millYaw = -0.65, millPitch = 0.62;
        private double millZoom = 1.0, millPanX = 0.0, millPanY = 0.0;
        private bool isDraggingMill3D = false, isPanningMill = false;
        private Point lastMillDragPt, lastMillPanPt;
        private volatile bool isMillProbing = false;
        private volatile bool millStopRequested = false;
        private System.Windows.Forms.Timer regenDebounceTimer;
        private Label lblCodeStats, lblMillStatus;
        private ToolTip millTip = new ToolTip();

        // Chamfer controls
        private Label lblChGeomHdr, lblChParentOp, lblChDimX, lblChDimY, lblChCornerR, lblChSlotAngle, lblChEdgeDir, lblChScanInfo, lblChCalc, lblUseG02G03;
        private Label lblChSizeHdr, lblChToolDHdr;
        private ComboBox cbChParentOp;
        private List<int> chParentOpIds = new List<int>();
        private TextBox tbChDimX, tbChDimY, tbChCornerR, tbChSlotAngle, tbChSize, tbChToolD, tbChTipD, tbChExtraZ;
        private CheckBox chkChClosed, chkUseG02G03;
        private Button btnChReloadScan, btnRefreshCmmTargets;
        private CheckedListBox clbCmmTargets;
        private List<int> cmmTargetIds = new List<int>();
        private bool suppressCmmCheck = false;
        private bool suppressParentOp = false;

        // FaceMill controls
        private TextBox tbFaceX, tbFaceY, tbFaceToolD, tbFaceStepPct, tbFaceTotalZ, tbFacePassZ, tbFaceOver, tbFaceOverY;

        // Single Hole controls
        private TextBox tbBoreHoleD, tbBoreDepth, tbBoreToolD, tbBorePitchZ;
        private CheckBox chkBoreSpring;

        // RectPocket controls
        private TextBox tbPocketX, tbPocketY, tbPocketDepth, tbPocketPassZ, tbPocketToolD, tbPocketStepPct, tbPocketCornerR, tbPrevToolD, tbFinishAllowance;
        private CheckBox chkPocketFinish, chkRestMachining, chkAdaptivePocket;

        // HoleGrid controls
        private TextBox tbGridHoleD, tbGridDepth, tbGridToolD, tbGridPitchOrPeck, tbGridStepX, tbGridStepY, tbGridCountX, tbGridCountY;

        // HoleCircle controls
        private TextBox tbCircleHoleD, tbCircleDepth, tbCircleToolD, tbCirclePitchOrPeck, tbCirclePcd, tbCircleCount, tbCircleStartAng, tbCircleStepAng;
        private CheckBox chkCircleFull;

        // Slot controls
        private TextBox tbSlotLen, tbSlotWidth, tbSlotAngle, tbSlotDepth, tbSlotPassZ, tbSlotToolD, tbSlotStepPct;
        private CheckBox chkSlotFinish;

        // Contour controls
        private TextBox tbContourDepth, tbContourPassZ, tbContourToolD;
        private CheckBox chkContourClosed, chkContourPocketFill, chkContourVCarve;
        private Label lblContourInfo;

        // Boss controls
        private ComboBox cbBossShape;
        private Label lblBossX, lblBossY, lblBossCornerR, lblBossD, lblBossSlotLen, lblBossSlotWidth, lblBossSlotAngle;
        private Label lblBossDepth, lblBossPassZ, lblBossToolD, lblBossStepPct, lblBossClearMargin, lblBossFinishAllow;
        private TextBox tbBossX, tbBossY, tbBossCornerR, tbBossD, tbBossSlotLen, tbBossSlotWidth, tbBossSlotAngle;
        private TextBox tbBossDepth, tbBossPassZ, tbBossToolD, tbBossStepPct, tbBossClearMargin, tbBossFinishAllow;
        private CheckBox chkBossFinish;

        // Common & Advanced controls
        private TextBox tbFeedEntry, tbLeadSize, tbRampDeg, tbOverlap;
        private TextBox tbDwellMs, tbVCarveAngle;
        private CheckBox chkThreadRightHand;
        private TextBox tbSpindle, tbFeedXY, tbFeedZ, tbSafeZ, tbApproachZ, tbMillCode;
        private List<ScanPoint> millProbePoints = new List<ScanPoint>();
        private List<MeasuredFeature> cachedFeatures = new List<MeasuredFeature>();
        private int selectedContourFeatureId = -1;
        private bool suppressMillRegen = false;
        private bool millSplitterInit = false;

        public MillForm(MainForm owner)
        {
            main = owner;
            InitMillUI();
            regenDebounceTimer = new System.Windows.Forms.Timer();
            regenDebounceTimer.Interval = 120;
            regenDebounceTimer.Tick += delegate {
                regenDebounceTimer.Stop();
                if (!suppressMillRegen) RegenerateMillCode();
            };
            RefreshMeasuredSources(-1);
            UpdateOpVisibility();
            SyncAnchorHighlightFromOffsets();
            RegenerateMillCode();
        }

        public bool HostedMode
        {
            get { return hostedMode; }
            set
            {
                if (hostedMode == value) return;
                hostedMode = value;
                ApplyHostedModeLayout();
            }
        }

        public bool AdvancedExpanded
        {
            get { return advExpanded; }
            set { SetAdvancedExpanded(value); }
        }

        public WorkpieceSpec BoundWorkpiece
        {
            get { return boundWorkpiece; }
            set
            {
                boundWorkpiece = value ?? new WorkpieceSpec();
                SyncWorkpieceToControls();
            }
        }

        public CamOperation BoundOperation
        {
            get { return boundOperation; }
        }

        public List<ToolpathSeg> PreviewSegs { get { return previewSegs; } }
        public List<ScanPoint> MillProbePoints { get { return millProbePoints; } }
        public bool IsMillProbing { get { return isMillProbing; } }
        public string GeneratedGCode { get { return (tbMillCode != null) ? tbMillCode.Text : ""; } }

        private void ApplyHostedModeLayout()
        {
            if (pnlRightHost != null)
            {
                pnlRightHost.Visible = !hostedMode;
            }
            if (pnlLeft != null)
            {
                pnlLeft.Dock = hostedMode ? DockStyle.Fill : DockStyle.Left;
                pnlLeft.AutoScroll = true;
                pnlLeft.Padding = new Padding(0, 0, 0, 14);
                if (!hostedMode) pnlLeft.Width = 342;
            }
            if (gbSource != null)
            {
                gbSource.Visible = !hostedMode;
            }
            if (pnlToolRow != null)
            {
                pnlToolRow.Visible = hostedMode;
            }
            if (pnlOpOffset != null)
            {
                pnlOpOffset.Visible = hostedMode;
            }
            RelayoutLeftPanel();
        }

        public void SetToolLibrary(ToolLibrary lib)
        {
            toolLibrary = lib;
            RefreshToolPresetDropdown();
        }

        public void RefreshToolPresetDropdown()
        {
            if (cbToolPreset == null) return;
            bool oldSup = suppressMillRegen;
            suppressMillRegen = true;
            try
            {
                cbToolPreset.Items.Clear();
                cbToolPreset.Items.Add("(вручную)");
                int selIdx = 0;
                if (toolLibrary != null)
                {
                    for (int i = 0; i < toolLibrary.Tools.Count; i++)
                    {
                        ToolPreset tp = toolLibrary.Tools[i];
                        cbToolPreset.Items.Add(tp.DisplayLabel());
                        if (boundOperation != null && boundOperation.ToolNumber == tp.Number)
                            selIdx = i + 1;
                    }
                }
                if (selIdx < cbToolPreset.Items.Count) cbToolPreset.SelectedIndex = selIdx;
            }
            finally { suppressMillRegen = oldSup; }
        }

        public void ApplyToolPreset(ToolPreset tp)
        {
            if (tp == null) return;
            bool oldSup = suppressMillRegen;
            suppressMillRegen = true;
            try
            {
                if (boundOperation != null) boundOperation.ToolNumber = tp.Number;
                string sd = tp.Diameter.ToString("0.###", CultureInfo.InvariantCulture);
                string sTip = tp.TipDiameter.ToString("0.###", CultureInfo.InvariantCulture);
                string sRpm = tp.Rpm.ToString("0.#", CultureInfo.InvariantCulture);
                string sFxy = tp.FeedXY.ToString("0.#", CultureInfo.InvariantCulture);
                string sFz = tp.FeedZ.ToString("0.#", CultureInfo.InvariantCulture);
                string sFent = tp.FeedEntry.ToString("0.#", CultureInfo.InvariantCulture);
                string sAp = tp.PassZ.ToString("0.###", CultureInfo.InvariantCulture);
                string sStep = tp.StepPct.ToString("0.#", CultureInfo.InvariantCulture);

                if (tbSpindle != null) tbSpindle.Text = sRpm;
                if (tbFeedXY != null) tbFeedXY.Text = sFxy;
                if (tbFeedZ != null) tbFeedZ.Text = sFz;
                if (tbFeedEntry != null) tbFeedEntry.Text = sFent;

                if (tbChToolD != null) tbChToolD.Text = sd;
                if (tbChTipD != null) tbChTipD.Text = sTip;
                if (tbFaceToolD != null) tbFaceToolD.Text = sd;
                if (tbFacePassZ != null) tbFacePassZ.Text = sAp;
                if (tbFaceStepPct != null) tbFaceStepPct.Text = sStep;
                if (tbBoreToolD != null) tbBoreToolD.Text = sd;
                if (tbBorePitchZ != null) tbBorePitchZ.Text = sAp;
                if (tbPocketToolD != null) tbPocketToolD.Text = sd;
                if (tbPocketPassZ != null) tbPocketPassZ.Text = sAp;
                if (tbPocketStepPct != null) tbPocketStepPct.Text = sStep;
                if (tbGridToolD != null) tbGridToolD.Text = sd;
                if (tbGridPitchOrPeck != null) tbGridPitchOrPeck.Text = sAp;
                if (tbCircleToolD != null) tbCircleToolD.Text = sd;
                if (tbCirclePitchOrPeck != null) tbCirclePitchOrPeck.Text = sAp;
                if (tbSlotToolD != null) tbSlotToolD.Text = sd;
                if (tbSlotPassZ != null) tbSlotPassZ.Text = sAp;
                if (tbSlotStepPct != null) tbSlotStepPct.Text = sStep;
                if (tbContourToolD != null) tbContourToolD.Text = sd;
                if (tbContourPassZ != null) tbContourPassZ.Text = sAp;
                if (tbBossToolD != null) tbBossToolD.Text = sd;
                if (tbBossPassZ != null) tbBossPassZ.Text = sAp;
                if (tbBossStepPct != null) tbBossStepPct.Text = sStep;
                if (tbTextToolD != null) tbTextToolD.Text = sd;
                if (tbTextPassZ != null) tbTextPassZ.Text = sAp;
            }
            finally { suppressMillRegen = oldSup; }
            RegenerateMillCode();
        }

        private void WireFocusParam(TextBox tb, string paramName)
        {
            if (tb == null) return;
            tb.Enter += delegate { if (ActiveParamChanged != null) ActiveParamChanged(paramName); };
            tb.Leave += delegate { if (ActiveParamChanged != null) ActiveParamChanged(""); };
        }

        public void SetAnchor(int idx, bool applyToOffset)
        {
            if (idx < -1 || idx > 8) idx = -1;
            selectedAnchor = idx;
            for (int i = 0; i < 9; i++)
            {
                if (anchorButtons[i] == null) continue;
                bool active = (i == selectedAnchor);
                anchorButtons[i].BackColor = active ? Color.FromArgb(46, 130, 210) : Color.FromArgb(46, 54, 70);
                anchorButtons[i].FlatAppearance.BorderColor = active ? Color.FromArgb(135, 205, 255) : Color.FromArgb(72, 84, 106);
            }
            if (lblAnchorName != null)
                lblAnchorName.Text = (selectedAnchor >= 0) ? ("Загот.: " + AnchorLabels[selectedAnchor]) : "Загот.: Своя";
            if (applyToOffset && selectedAnchor >= 0)
            {
                ApplyAnchorPresetToOffset(selectedAnchor);
            }
        }

        public void SetFeatureAnchor(int idx, bool regen)
        {
            if (idx < 0 || idx > 8) idx = 4;
            selectedFeatureAnchor = idx;
            if (boundOperation != null) boundOperation.FeatureAnchor = selectedFeatureAnchor;
            for (int i = 0; i < 9; i++)
            {
                if (featureAnchorButtons[i] == null) continue;
                bool active = (i == selectedFeatureAnchor);
                featureAnchorButtons[i].BackColor = active ? Color.FromArgb(204, 140, 32) : Color.FromArgb(46, 54, 70);
                featureAnchorButtons[i].FlatAppearance.BorderColor = active ? Color.FromArgb(255, 220, 120) : Color.FromArgb(72, 84, 106);
            }
            if (lblFeatureAnchorName != null)
                lblFeatureAnchorName.Text = "Деталь: " + AnchorLabels[selectedFeatureAnchor];
            if (regen && !suppressMillRegen)
            {
                SyncAnchorHighlightFromOffsets();
                RegenerateMillCode();
            }
        }

        private void GetCurrentFeatureSpan(out double spanX, out double spanY)
        {
            spanX = 0.0;
            spanY = 0.0;
            if (boundOperation != null)
            {
                SyncControlsToModel();
                boundOperation.GetFeatureSize(out spanX, out spanY);
                return;
            }
            int op = (cbOp != null) ? cbOp.SelectedIndex : 0;
            if (op == 0)
            {
                int g = (cbChGeom != null) ? cbChGeom.SelectedIndex : 0;
                if (g == 0 || g == 1) { spanX = ParseM(tbChDimX, 0.0); spanY = ParseM(tbChDimY, 0.0); }
                else if (g == 2 || g == 3) { spanX = spanY = ParseM(tbChDimX, 0.0); }
                else if (g == 7 || g == 8)
                {
                    double len = ParseM(tbChDimX, 0.0), w = ParseM(tbChDimY, 0.0);
                    double rad = ParseM(tbChSlotAngle, 0.0) * Math.PI / 180.0;
                    double c = Math.Abs(Math.Cos(rad)), s = Math.Abs(Math.Sin(rad));
                    spanX = (len - w) * c + w;
                    spanY = (len - w) * s + w;
                }
            }
            else if (op == 1) { spanX = ParseM(tbFaceX, 0.0); spanY = ParseM(tbFaceY, 0.0); }
            else if (op == 2) { spanX = spanY = ParseM(tbBoreHoleD, 0.0); }
            else if (op == 3) { spanX = ParseM(tbPocketX, 0.0); spanY = ParseM(tbPocketY, 0.0); }
            else if (op == 4)
            {
                int nx = Math.Max(1, (int)Math.Round(ParseM(tbGridCountX, 1.0)));
                int ny = Math.Max(1, (int)Math.Round(ParseM(tbGridCountY, 1.0)));
                double hd = ParseM(tbGridHoleD, 0.0);
                spanX = (nx - 1) * ParseM(tbGridStepX, 0.0) + hd;
                spanY = (ny - 1) * ParseM(tbGridStepY, 0.0) + hd;
            }
            else if (op == 5) { spanX = spanY = ParseM(tbCirclePcd, 0.0) + ParseM(tbCircleHoleD, 0.0); }
            else if (op == 6)
            {
                double len = ParseM(tbSlotLen, 0.0), w = ParseM(tbSlotWidth, 0.0);
                double rad = ParseM(tbSlotAngle, 0.0) * Math.PI / 180.0;
                double c = Math.Abs(Math.Cos(rad)), s = Math.Abs(Math.Sin(rad));
                spanX = (len - w) * c + w;
                spanY = (len - w) * s + w;
            }
            else if (op == 8)
            {
                int bs = (cbBossShape != null) ? cbBossShape.SelectedIndex : 0;
                if (bs == 1) { spanX = spanY = ParseM(tbBossD, 0.0); }
                else if (bs == 2)
                {
                    double len = ParseM(tbBossSlotLen, 0.0), w = ParseM(tbBossSlotWidth, 0.0);
                    double rad = ParseM(tbBossSlotAngle, 0.0) * Math.PI / 180.0;
                    double c = Math.Abs(Math.Cos(rad)), s = Math.Abs(Math.Sin(rad));
                    spanX = (len - w) * c + w;
                    spanY = (len - w) * s + w;
                }
                else { spanX = ParseM(tbBossX, 0.0); spanY = ParseM(tbBossY, 0.0); }
            }
        }

        private void ComputeAnchorOffset(int anchorIdx, out double tx, out double ty)
        {
            WorkpieceSpec wp = boundWorkpiece ?? new WorkpieceSpec();
            double x0, y0, x1, y1;
            wp.GetLocalStockBounds(out x0, out y0, out x1, out y1);
            // Convert bounds to workpiece-local offsets relative to (wp.BaseX, wp.BaseY)
            x0 -= wp.BaseX; x1 -= wp.BaseX;
            y0 -= wp.BaseY; y1 -= wp.BaseY;

            int col = anchorIdx % 3; // 0=L, 1=C, 2=R
            int row = anchorIdx / 3; // 0=T, 1=M, 2=B
            tx = (col == 0) ? x0 : (col == 1 ? (x0 + x1) * 0.5 : x1);
            ty = (row == 0) ? y1 : (row == 1 ? (y0 + y1) * 0.5 : y0);
            // Because PartProject computes cx = OffsetX - fCol*sizeX/2, cy = OffsetY - fRow*sizeY/2,
            // placing (OffsetX, OffsetY) directly at the workpiece anchor (tx, ty) aligns
            // the feature's chosen FeatureAnchor point exactly onto the workpiece anchor point!
        }

        public void SyncAnchorHighlightFromOffsets()
        {
            if (tbOpOffsetX == null || tbOpOffsetY == null) return;
            double ox = ParseM(tbOpOffsetX, 0.0);
            double oy = ParseM(tbOpOffsetY, 0.0);
            int matched = -1;
            for (int i = 0; i < 9; i++)
            {
                double ax, ay;
                ComputeAnchorOffset(i, out ax, out ay);
                if (Math.Abs(ox - ax) <= 0.05 && Math.Abs(oy - ay) <= 0.05)
                {
                    matched = i;
                    break;
                }
            }
            SetAnchor(matched, false);
        }

        public void ApplyAnchorPresetToOffset(int anchorIdx)
        {
            double tx, ty;
            ComputeAnchorOffset(anchorIdx, out tx, out ty);
            suppressMillRegen = true;
            if (tbOpOffsetX != null) tbOpOffsetX.Text = tx.ToString("0.###", CultureInfo.InvariantCulture);
            if (tbOpOffsetY != null) tbOpOffsetY.Text = ty.ToString("0.###", CultureInfo.InvariantCulture);
            suppressMillRegen = false;
            RegenerateMillCode();
        }

        public void SetWorkpieceContext(WorkpieceSpec wp)
        {
            if (wp != null) boundWorkpiece = wp;
        }

        public void CenterOperationOnWorkpiece(bool centerX, bool centerY)
        {
            WorkpieceSpec wp = boundWorkpiece ?? new WorkpieceSpec();
            double wpCx = (wp.Shape == 1 || wp.OriginMode == 0) ? 0.0 : (wp.WidthX * 0.5);
            double wpCy = (wp.Shape == 1 || wp.OriginMode == 0) ? 0.0 : (wp.LengthY * 0.5);

            double spanX, spanY;
            GetCurrentFeatureSpan(out spanX, out spanY);
            int fCol = (selectedFeatureAnchor % 3) - 1;
            int fRow = 1 - (selectedFeatureAnchor / 3);
            double targetX = wpCx + fCol * spanX * 0.5;
            double targetY = wpCy + fRow * spanY * 0.5;

            suppressMillRegen = true;
            if (centerX && tbOpOffsetX != null) tbOpOffsetX.Text = targetX.ToString("0.###", CultureInfo.InvariantCulture);
            if (centerY && tbOpOffsetY != null) tbOpOffsetY.Text = targetY.ToString("0.###", CultureInfo.InvariantCulture);
            suppressMillRegen = false;
            SyncAnchorHighlightFromOffsets();
            RegenerateMillCode();
        }

        public void SyncWorkpieceToControls()
        {
            if (boundWorkpiece == null) return;
            suppressMillRegen = true;
            try
            {
                if (tbBaseX != null) tbBaseX.Text = boundWorkpiece.BaseX.ToString("0.000", CultureInfo.InvariantCulture);
                if (tbBaseY != null) tbBaseY.Text = boundWorkpiece.BaseY.ToString("0.000", CultureInfo.InvariantCulture);
                if (tbBaseZ != null) tbBaseZ.Text = boundWorkpiece.ZTop.ToString("0.000", CultureInfo.InvariantCulture);
                if (tbPartThick != null) tbPartThick.Text = boundWorkpiece.Thickness.ToString("0.###", CultureInfo.InvariantCulture);
                if (tbPartAngle != null) tbPartAngle.Text = boundWorkpiece.AngleDeg.ToString("0.00", CultureInfo.InvariantCulture);
                if (chkApplyAngle != null) chkApplyAngle.Checked = boundWorkpiece.ApplyRotation;
            }
            finally { suppressMillRegen = false; }
            if (!hostedMode || forceLocalGen) RegenerateMillCode();
        }

        public void LoadOperation(CamOperation op, WorkpieceSpec wp)
        {
            if (wp != null) boundWorkpiece = wp;
            if (op == null) op = CamOperation.CreateDefault(CamOpKind.Chamfer45);
            boundOperation = op;

            suppressMillRegen = true;
            try
            {
                if (tbBaseX != null) tbBaseX.Text = boundWorkpiece.BaseX.ToString("0.000", CultureInfo.InvariantCulture);
                if (tbBaseY != null) tbBaseY.Text = boundWorkpiece.BaseY.ToString("0.000", CultureInfo.InvariantCulture);
                if (tbBaseZ != null) tbBaseZ.Text = boundWorkpiece.ZTop.ToString("0.000", CultureInfo.InvariantCulture);
                if (tbPartThick != null) tbPartThick.Text = boundWorkpiece.Thickness.ToString("0.###", CultureInfo.InvariantCulture);
                if (tbPartAngle != null) tbPartAngle.Text = boundWorkpiece.AngleDeg.ToString("0.00", CultureInfo.InvariantCulture);
                if (chkApplyAngle != null) chkApplyAngle.Checked = boundWorkpiece.ApplyRotation;

                if (cbOp != null) cbOp.SelectedIndex = KindToComboIdx(op.Kind);
                if (tbOpOffsetX != null) tbOpOffsetX.Text = op.OffsetX.ToString("0.###", CultureInfo.InvariantCulture);
                if (tbOpOffsetY != null) tbOpOffsetY.Text = op.OffsetY.ToString("0.###", CultureInfo.InvariantCulture);
                if (tbStartZ != null) tbStartZ.Text = FmtM(op.StartZ);
                if (cbSetupSide != null) cbSetupSide.SelectedIndex = (op.SetupSide == 1) ? 1 : 0;
                SetFeatureAnchor(op.FeatureAnchor, false);
                if (cbLocalOrigin != null) cbLocalOrigin.SelectedIndex = (op.OriginMode == 1) ? 1 : 0;

                // Common & Advanced
                if (tbSpindle != null) tbSpindle.Text = op.SpindleRpm.ToString(CultureInfo.InvariantCulture);
                if (tbFeedXY != null) tbFeedXY.Text = FmtM(op.FeedXY);
                if (tbFeedZ != null) tbFeedZ.Text = FmtM(op.FeedZ);
                if (tbFeedEntry != null) tbFeedEntry.Text = FmtM(op.FeedEntry);
                if (tbSafeZ != null) tbSafeZ.Text = FmtM(op.SafeZ);
                if (tbApproachZ != null) tbApproachZ.Text = FmtM(op.ApproachZ);
                if (cbEntryZ != null) cbEntryZ.SelectedIndex = Math.Max(0, Math.Min(2, op.EntryZ));
                if (cbLeadType != null) cbLeadType.SelectedIndex = Math.Max(0, Math.Min(2, op.LeadType));
                if (cbCutDir != null) cbCutDir.SelectedIndex = op.ClimbCut ? 0 : 1;
                if (tbLeadSize != null) tbLeadSize.Text = FmtM(op.LeadSize);
                if (tbRampDeg != null) tbRampDeg.Text = FmtM(op.RampDeg);
                if (tbOverlap != null) tbOverlap.Text = FmtM(op.Overlap);
                if (chkUseG02G03 != null) chkUseG02G03.Checked = op.UseG02G03;
                if (chkPauseToolChange != null) chkPauseToolChange.Checked = op.PauseOnToolChange;
                if (tbFinishAllowance != null) tbFinishAllowance.Text = FmtM(op.FinishAllowance);
                if (tbDwellMs != null) tbDwellMs.Text = op.DwellMs.ToString(CultureInfo.InvariantCulture);
                if (tbVCarveAngle != null) tbVCarveAngle.Text = FmtM(op.VCarveAngleDeg);
                if (chkThreadRightHand != null) chkThreadRightHand.Checked = op.ThreadRightHand;

                // Kind-specific
                if (op.Kind == CamOpKind.Chamfer45)
                {
                    if (cbChGeom != null) cbChGeom.SelectedIndex = Math.Max(0, Math.Min(8, op.ChamferGeom));
                    if (cbChEdgeDir != null) cbChEdgeDir.SelectedIndex = Math.Max(0, Math.Min(3, op.ChamferEdgeDir));
                    if (op.ChamferGeom == 7 || op.ChamferGeom == 8)
                    {
                        if (tbChDimX != null) tbChDimX.Text = FmtM(op.SlotLength);
                        if (tbChDimY != null) tbChDimY.Text = FmtM(op.SlotWidth);
                        if (tbChSlotAngle != null) tbChSlotAngle.Text = FmtM(op.SlotAngleDeg);
                    }
                    else
                    {
                        double chDx = ((op.ChamferGeom == 2 || op.ChamferGeom == 3) && op.WidthX <= 0.05 && op.HoleD > 0.05) ? op.HoleD : op.WidthX;
                        if (tbChDimX != null) tbChDimX.Text = FmtM(chDx);
                        if (tbChDimY != null) tbChDimY.Text = FmtM(op.WidthY);
                    }
                    if (tbChCornerR != null) tbChCornerR.Text = FmtM(op.CornerRadius);
                    if (tbChSize != null) tbChSize.Text = FmtM(op.ChamferSize);
                    if (tbChToolD != null) tbChToolD.Text = FmtM(op.ToolD);
                    if (tbChTipD != null) tbChTipD.Text = FmtM(op.ChamferTipD);
                    if (tbChExtraZ != null) tbChExtraZ.Text = FmtM(op.ChamferExtraZ);
                    if (chkChClosed != null) chkChClosed.Checked = op.ChamferScanClosed;
                    if (cbChScanSide != null) cbChScanSide.SelectedIndex = Math.Max(0, Math.Min(2, op.ChamferScanSide));
                    selectedContourFeatureId = op.SelectedContourFeatureId;
                    RefreshParentOpsList(boundProject);
                    if (op.ChamferGeom == 6 && clbCmmTargets != null)
                    {
                        RefreshCmmTargetsList(false);
                        suppressCmmCheck = true;
                        for (int i = 0; i < cmmTargetIds.Count && i < clbCmmTargets.Items.Count; i++)
                            clbCmmTargets.SetItemChecked(i, op.SelectedCmmFeatureIds.Contains(cmmTargetIds[i]));
                        suppressCmmCheck = false;
                    }
                }
                else if (op.Kind == CamOpKind.FaceMill)
                {
                    if (tbFaceX != null) tbFaceX.Text = FmtM(op.WidthX);
                    if (tbFaceY != null) tbFaceY.Text = FmtM(op.WidthY);
                    if (tbFaceToolD != null) tbFaceToolD.Text = FmtM(op.ToolD);
                    if (tbFaceStepPct != null) tbFaceStepPct.Text = FmtM(op.StepPct);
                    if (tbFaceTotalZ != null) tbFaceTotalZ.Text = FmtM(op.Depth);
                    if (tbFacePassZ != null) tbFacePassZ.Text = FmtM(op.PassZ);
                    if (tbFaceOver != null) tbFaceOver.Text = FmtM(op.OverX);
                    if (tbFaceOverY != null) tbFaceOverY.Text = FmtM(op.OverY);
                }
                else if (op.Kind == CamOpKind.HoleSingle)
                {
                    if (cbBoreMode != null) cbBoreMode.SelectedIndex = (op.HoleMode >= 0 && op.HoleMode <= 2) ? op.HoleMode : 0;
                    if (tbBoreHoleD != null) tbBoreHoleD.Text = FmtM(op.HoleD);
                    if (tbBoreDepth != null) tbBoreDepth.Text = FmtM(op.Depth);
                    if (tbBoreToolD != null) tbBoreToolD.Text = FmtM(op.ToolD);
                    if (tbBorePitchZ != null) tbBorePitchZ.Text = FmtM(op.HoleMode == 1 ? op.PeckZ : (op.HoleMode == 2 ? op.ThreadPitch : op.PitchZ));
                    if (chkBoreSpring != null) chkBoreSpring.Checked = op.SpringPass;
                }
                else if (op.Kind == CamOpKind.RectPocket)
                {
                    if (tbPocketX != null) tbPocketX.Text = FmtM(op.WidthX);
                    if (tbPocketY != null) tbPocketY.Text = FmtM(op.WidthY);
                    if (tbPocketDepth != null) tbPocketDepth.Text = FmtM(op.Depth);
                    if (tbPocketPassZ != null) tbPocketPassZ.Text = FmtM(op.PassZ);
                    if (tbPocketToolD != null) tbPocketToolD.Text = FmtM(op.ToolD);
                    if (tbPocketStepPct != null) tbPocketStepPct.Text = FmtM(op.StepPct);
                    if (tbPocketCornerR != null) tbPocketCornerR.Text = FmtM(op.CornerRadius);
                    if (chkRestMachining != null) chkRestMachining.Checked = op.RestMachining;
                    if (tbPrevToolD != null)
                    {
                        tbPrevToolD.Text = FmtM(op.PrevToolD);
                        tbPrevToolD.Enabled = op.RestMachining;
                    }
                    if (chkPocketFinish != null) chkPocketFinish.Checked = op.FinishWall;
                    if (chkAdaptivePocket != null) chkAdaptivePocket.Checked = (op.PocketStrategy == 1);
                }
                else if (op.Kind == CamOpKind.HoleGrid)
                {
                    if (cbGridMode != null) cbGridMode.SelectedIndex = (op.HoleMode >= 0 && op.HoleMode <= 2) ? op.HoleMode : 0;
                    if (tbGridHoleD != null) tbGridHoleD.Text = FmtM(op.HoleD);
                    if (tbGridDepth != null) tbGridDepth.Text = FmtM(op.Depth);
                    if (tbGridToolD != null) tbGridToolD.Text = FmtM(op.ToolD);
                    if (tbGridPitchOrPeck != null) tbGridPitchOrPeck.Text = FmtM(op.HoleMode == 1 ? op.PeckZ : (op.HoleMode == 2 ? op.ThreadPitch : op.PitchZ));
                    if (tbGridStepX != null) tbGridStepX.Text = FmtM(op.StepX);
                    if (tbGridStepY != null) tbGridStepY.Text = FmtM(op.StepY);
                    if (tbGridCountX != null) tbGridCountX.Text = op.CountX.ToString(CultureInfo.InvariantCulture);
                    if (tbGridCountY != null) tbGridCountY.Text = op.CountY.ToString(CultureInfo.InvariantCulture);
                }
                else if (op.Kind == CamOpKind.HoleCircle)
                {
                    if (cbCircleMode != null) cbCircleMode.SelectedIndex = (op.HoleMode >= 0 && op.HoleMode <= 2) ? op.HoleMode : 0;
                    if (tbCircleHoleD != null) tbCircleHoleD.Text = FmtM(op.HoleD);
                    if (tbCircleDepth != null) tbCircleDepth.Text = FmtM(op.Depth);
                    if (tbCircleToolD != null) tbCircleToolD.Text = FmtM(op.ToolD);
                    if (tbCirclePitchOrPeck != null) tbCirclePitchOrPeck.Text = FmtM(op.HoleMode == 1 ? op.PeckZ : (op.HoleMode == 2 ? op.ThreadPitch : op.PitchZ));
                    if (tbCirclePcd != null) tbCirclePcd.Text = FmtM(op.CircleDiameter);
                    if (tbCircleCount != null) tbCircleCount.Text = op.CircleCount.ToString(CultureInfo.InvariantCulture);
                    if (tbCircleStartAng != null) tbCircleStartAng.Text = FmtM(op.StartAngleDeg);
                    if (tbCircleStepAng != null) tbCircleStepAng.Text = FmtM(op.StepAngleDeg);
                    if (chkCircleFull != null) chkCircleFull.Checked = op.FullCircle;
                }
                else if (op.Kind == CamOpKind.Slot)
                {
                    if (tbSlotLen != null) tbSlotLen.Text = FmtM(op.SlotLength);
                    if (tbSlotWidth != null) tbSlotWidth.Text = FmtM(op.SlotWidth);
                    if (tbSlotAngle != null) tbSlotAngle.Text = FmtM(op.SlotAngleDeg);
                    if (tbSlotDepth != null) tbSlotDepth.Text = FmtM(op.Depth);
                    if (tbSlotPassZ != null) tbSlotPassZ.Text = FmtM(op.PassZ);
                    if (tbSlotToolD != null) tbSlotToolD.Text = FmtM(op.ToolD);
                    if (tbSlotStepPct != null) tbSlotStepPct.Text = FmtM(op.StepPct);
                    if (chkSlotFinish != null) chkSlotFinish.Checked = op.SlotFinishWall;
                }
                else if (op.Kind == CamOpKind.Contour)
                {
                    if (cbContourSide != null) cbContourSide.SelectedIndex = Math.Max(0, Math.Min(2, op.CutSide));
                    if (tbContourDepth != null) tbContourDepth.Text = FmtM(op.Depth);
                    if (tbContourPassZ != null) tbContourPassZ.Text = FmtM(op.PassZ);
                    if (tbContourToolD != null) tbContourToolD.Text = FmtM(op.ToolD);
                    if (tbTabsCount != null) tbTabsCount.Text = op.TabsCount.ToString(CultureInfo.InvariantCulture);
                    if (tbTabsWidth != null) tbTabsWidth.Text = FmtM(op.TabsWidth);
                    if (tbTabsHeight != null) tbTabsHeight.Text = FmtM(op.TabsHeight);
                    if (chkContourClosed != null) chkContourClosed.Checked = (op.Contour != null) ? op.Contour.Closed : true;
                    if (chkContourPocketFill != null) chkContourPocketFill.Checked = op.ContourPocketFill;
                    if (chkContourVCarve != null) chkContourVCarve.Checked = op.VCarveEnabled;
                    UpdateContourInfoLabel(op);
                }
                else if (op.Kind == CamOpKind.Boss)
                {
                    if (cbBossShape != null) cbBossShape.SelectedIndex = Math.Max(0, Math.Min(2, op.BossShape));
                    if (tbBossX != null) tbBossX.Text = FmtM(op.WidthX);
                    if (tbBossY != null) tbBossY.Text = FmtM(op.WidthY);
                    if (tbBossCornerR != null) tbBossCornerR.Text = FmtM(op.CornerRadius);
                    if (tbBossD != null) tbBossD.Text = FmtM(op.HoleD);
                    if (tbBossSlotLen != null) tbBossSlotLen.Text = FmtM(op.SlotLength);
                    if (tbBossSlotWidth != null) tbBossSlotWidth.Text = FmtM(op.SlotWidth);
                    if (tbBossSlotAngle != null) tbBossSlotAngle.Text = FmtM(op.SlotAngleDeg);
                    if (tbBossDepth != null) tbBossDepth.Text = FmtM(op.Depth);
                    if (tbBossPassZ != null) tbBossPassZ.Text = FmtM(op.PassZ);
                    if (tbBossToolD != null) tbBossToolD.Text = FmtM(op.ToolD);
                    if (tbBossStepPct != null) tbBossStepPct.Text = FmtM(op.StepPct);
                    if (tbBossClearMargin != null) tbBossClearMargin.Text = FmtM(op.BossClearMargin);
                    if (chkBossFinish != null) chkBossFinish.Checked = op.FinishWall;
                    if (tbBossFinishAllow != null)
                    {
                        tbBossFinishAllow.Text = FmtM(op.FinishAllowance);
                        tbBossFinishAllow.Enabled = op.FinishWall;
                    }
                }
                else if (op.Kind == CamOpKind.TextEngrave)
                {
                    if (tbTextEngrave != null) tbTextEngrave.Text = op.EngraveText ?? "";
                    if (tbTextHeight != null) tbTextHeight.Text = FmtM(op.TextHeight);
                    if (tbTextDepth != null) tbTextDepth.Text = FmtM(op.Depth);
                    if (tbTextPassZ != null) tbTextPassZ.Text = FmtM(op.PassZ);
                    if (tbTextToolD != null) tbTextToolD.Text = FmtM(op.ToolD);
                    if (tbTextAngle != null) tbTextAngle.Text = FmtM(op.TextAngleDeg);
                    if (chkTextMirrorX != null) chkTextMirrorX.Checked = op.TextMirrorX;
                    if (chkTextVCarve != null) chkTextVCarve.Checked = op.VCarveEnabled;
                }
            }
            finally { suppressMillRegen = false; }
            if (pnlLeft != null) pnlLeft.AutoScrollPosition = new Point(0, 0);
            UpdateOpVisibility();
            SyncAnchorHighlightFromOffsets();
            RegenerateMillCode();
        }

        private static int KindToComboIdx(CamOpKind k)
        {
            if (k == CamOpKind.Chamfer45) return 0;
            if (k == CamOpKind.FaceMill) return 1;
            if (k == CamOpKind.HoleSingle) return 2;
            if (k == CamOpKind.RectPocket) return 3;
            if (k == CamOpKind.HoleGrid) return 4;
            if (k == CamOpKind.HoleCircle) return 5;
            if (k == CamOpKind.Slot) return 6;
            if (k == CamOpKind.Contour) return 7;
            if (k == CamOpKind.Boss) return 8;
            if (k == CamOpKind.TextEngrave) return 9;
            return 0;
        }

        private static CamOpKind ComboIdxToKind(int idx)
        {
            if (idx == 0) return CamOpKind.Chamfer45;
            if (idx == 1) return CamOpKind.FaceMill;
            if (idx == 2) return CamOpKind.HoleSingle;
            if (idx == 3) return CamOpKind.RectPocket;
            if (idx == 4) return CamOpKind.HoleGrid;
            if (idx == 5) return CamOpKind.HoleCircle;
            if (idx == 6) return CamOpKind.Slot;
            if (idx == 7) return CamOpKind.Contour;
            if (idx == 8) return CamOpKind.Boss;
            if (idx == 9) return CamOpKind.TextEngrave;
            return CamOpKind.Chamfer45;
        }

        private void SyncControlsToModel()
        {
            if (boundWorkpiece == null) boundWorkpiece = new WorkpieceSpec();
            if (!hostedMode)
            {
                if (tbBaseX != null) boundWorkpiece.BaseX = ParseM(tbBaseX, 0.0);
                if (tbBaseY != null) boundWorkpiece.BaseY = ParseM(tbBaseY, 0.0);
                if (tbBaseZ != null) boundWorkpiece.ZTop = ParseM(tbBaseZ, 0.0);
                if (tbPartThick != null) boundWorkpiece.Thickness = Math.Max(0.1, ParseM(tbPartThick, 10.0));
                if (tbPartAngle != null) boundWorkpiece.AngleDeg = ParseM(tbPartAngle, 0.0);
                if (chkApplyAngle != null) boundWorkpiece.ApplyRotation = chkApplyAngle.Checked;
            }

            if (boundOperation == null) boundOperation = CamOperation.CreateDefault(CamOpKind.Chamfer45);
            CamOperation op = boundOperation;
            CamOpKind kind = ComboIdxToKind((cbOp != null) ? cbOp.SelectedIndex : 0);
            op.Kind = kind;
            if (!op.ExplicitToolCategory)
                op.ToolCat = op.EffectiveToolCategory();

            if (hostedMode && tbOpOffsetX != null && tbOpOffsetY != null)
            {
                op.OffsetX = ParseM(tbOpOffsetX, 0.0);
                op.OffsetY = ParseM(tbOpOffsetY, 0.0);
            }
            if (tbStartZ != null) op.StartZ = Math.Max(0.0, ParseM(tbStartZ, 0.0));
            if (cbSetupSide != null) op.SetupSide = (cbSetupSide.SelectedIndex == 1) ? 1 : 0;
            op.FeatureAnchor = Math.Max(0, Math.Min(8, selectedFeatureAnchor));
            if (cbLocalOrigin != null) op.OriginMode = (cbLocalOrigin.SelectedIndex == 1) ? 1 : 0;

            op.SpindleRpm = (int)Math.Round(ParseM(tbSpindle, 12000));
            op.FeedXY = Math.Max(10.0, ParseM(tbFeedXY, 600.0));
            op.FeedZ = Math.Max(10.0, ParseM(tbFeedZ, 150.0));
            op.FeedEntry = Math.Max(10.0, ParseM(tbFeedEntry, 250.0));
            op.SafeZ = Math.Max(1.0, ParseM(tbSafeZ, 15.0));
            op.ApproachZ = Math.Max(0.5, ParseM(tbApproachZ, 2.0));
            if (cbEntryZ != null) op.EntryZ = cbEntryZ.SelectedIndex;
            if (cbLeadType != null) op.LeadType = cbLeadType.SelectedIndex;
            if (cbCutDir != null) op.ClimbCut = (cbCutDir.SelectedIndex == 0);
            op.LeadSize = Math.Max(0.2, ParseM(tbLeadSize, 2.5));
            op.RampDeg = Math.Max(0.5, Math.Min(45.0, ParseM(tbRampDeg, 3.0)));
            op.Overlap = Math.Max(0.0, ParseM(tbOverlap, 1.0));
            if (chkUseG02G03 != null) op.UseG02G03 = chkUseG02G03.Checked;
            if (chkPauseToolChange != null) op.PauseOnToolChange = chkPauseToolChange.Checked;
            if (tbFinishAllowance != null) op.FinishAllowance = Math.Max(0.0, ParseM(tbFinishAllowance, 0.15));
            if (tbDwellMs != null) op.DwellMs = Math.Max(0, Math.Min(60000, (int)Math.Round(ParseM(tbDwellMs, 0.0))));
            if (tbVCarveAngle != null) op.VCarveAngleDeg = Math.Max(15.0, Math.Min(150.0, ParseM(tbVCarveAngle, 90.0)));
            if (chkThreadRightHand != null) op.ThreadRightHand = chkThreadRightHand.Checked;

            if (kind == CamOpKind.Chamfer45)
            {
                if (cbChParentOp != null && cbChParentOp.SelectedIndex >= 0 && cbChParentOp.SelectedIndex < chParentOpIds.Count)
                    op.ParentOpId = chParentOpIds[cbChParentOp.SelectedIndex];
                if (cbChGeom != null) op.ChamferGeom = cbChGeom.SelectedIndex;
                if (cbChEdgeDir != null) op.ChamferEdgeDir = cbChEdgeDir.SelectedIndex;
                if (op.ChamferGeom == 7 || op.ChamferGeom == 8)
                {
                    op.SlotLength = Math.Max(0.5, ParseM(tbChDimX, 40.0));
                    op.SlotWidth = Math.Max(0.5, ParseM(tbChDimY, 10.0));
                    if (tbChSlotAngle != null) op.SlotAngleDeg = ParseM(tbChSlotAngle, 0.0);
                }
                else
                {
                    op.WidthX = Math.Max(0.5, ParseM(tbChDimX, 100.0));
                    op.WidthY = Math.Max(0.5, ParseM(tbChDimY, 60.0));
                    if (op.ChamferGeom == 2 || op.ChamferGeom == 3) op.HoleD = op.WidthX;
                }
                if (tbChCornerR != null) op.CornerRadius = Math.Max(0.0, ParseM(tbChCornerR, 0.0));
                op.ChamferSize = Math.Max(0.05, ParseM(tbChSize, 1.0));
                op.ToolD = Math.Max(0.5, ParseM(tbChToolD, 6.0));
                op.ChamferTipD = Math.Max(0.0, ParseM(tbChTipD, 0.5));
                op.ChamferExtraZ = Math.Max(0.0, ParseM(tbChExtraZ, 1.0));
                if (chkChClosed != null) op.ChamferScanClosed = chkChClosed.Checked;
                if (cbChScanSide != null) op.ChamferScanSide = cbChScanSide.SelectedIndex;
                op.SelectedContourFeatureId = selectedContourFeatureId;
                if (clbCmmTargets != null && op.ChamferGeom == 6)
                {
                    op.SelectedCmmFeatureIds.Clear();
                    for (int i = 0; i < cmmTargetIds.Count && i < clbCmmTargets.Items.Count; i++)
                    {
                        if (clbCmmTargets.GetItemChecked(i))
                            op.SelectedCmmFeatureIds.Add(cmmTargetIds[i]);
                    }
                }
            }
            else if (kind == CamOpKind.FaceMill)
            {
                op.WidthX = Math.Max(1.0, ParseM(tbFaceX, 100.0));
                op.WidthY = Math.Max(1.0, ParseM(tbFaceY, 60.0));
                op.ToolD = Math.Max(1.0, ParseM(tbFaceToolD, 20.0));
                op.StepPct = Math.Max(10.0, Math.Min(95.0, ParseM(tbFaceStepPct, 65.0)));
                op.Depth = Math.Max(0.05, ParseM(tbFaceTotalZ, 1.0));
                op.PassZ = Math.Max(0.05, ParseM(tbFacePassZ, 0.5));
                op.OverX = Math.Max(0.0, ParseM(tbFaceOver, 0.0));
                op.OverY = Math.Max(0.0, ParseM(tbFaceOverY, 0.0));
            }
            else if (kind == CamOpKind.HoleSingle)
            {
                op.HoleMode = (cbBoreMode != null && cbBoreMode.SelectedIndex >= 0 && cbBoreMode.SelectedIndex <= 2) ? cbBoreMode.SelectedIndex : 0;
                op.HoleD = Math.Max(0.5, ParseM(tbBoreHoleD, 20.0));
                op.Depth = Math.Max(0.1, ParseM(tbBoreDepth, 10.0));
                op.ToolD = Math.Max(0.5, ParseM(tbBoreToolD, 6.0));
                double pv = Math.Max(0.05, ParseM(tbBorePitchZ, (op.HoleMode == 1) ? 3.0 : (op.HoleMode == 2 ? 1.0 : 0.5)));
                if (op.HoleMode == 1) op.PeckZ = pv;
                else if (op.HoleMode == 2) op.ThreadPitch = Math.Max(0.2, pv);
                else op.PitchZ = pv;
                if (chkBoreSpring != null) op.SpringPass = chkBoreSpring.Checked;
            }
            else if (kind == CamOpKind.RectPocket)
            {
                op.WidthX = Math.Max(1.0, ParseM(tbPocketX, 40.0));
                op.WidthY = Math.Max(1.0, ParseM(tbPocketY, 30.0));
                op.Depth = Math.Max(0.1, ParseM(tbPocketDepth, 5.0));
                op.PassZ = Math.Max(0.05, ParseM(tbPocketPassZ, 1.0));
                op.ToolD = Math.Max(0.5, ParseM(tbPocketToolD, 6.0));
                op.StepPct = Math.Max(10.0, Math.Min(95.0, ParseM(tbPocketStepPct, 60.0)));
                if (tbPocketCornerR != null) op.CornerRadius = Math.Max(0.0, ParseM(tbPocketCornerR, 0.0));
                if (chkRestMachining != null) op.RestMachining = chkRestMachining.Checked;
                if (tbPrevToolD != null) op.PrevToolD = Math.Max(0.0, ParseM(tbPrevToolD, 0.0));
                if (chkPocketFinish != null) op.FinishWall = chkPocketFinish.Checked;
                if (chkAdaptivePocket != null) op.PocketStrategy = chkAdaptivePocket.Checked ? 1 : 0;
            }
            else if (kind == CamOpKind.HoleGrid)
            {
                op.HoleMode = (cbGridMode != null && cbGridMode.SelectedIndex >= 0 && cbGridMode.SelectedIndex <= 2) ? cbGridMode.SelectedIndex : 0;
                op.HoleD = Math.Max(0.5, ParseM(tbGridHoleD, 6.0));
                op.Depth = Math.Max(0.1, ParseM(tbGridDepth, 10.0));
                op.ToolD = Math.Max(0.5, ParseM(tbGridToolD, 6.0));
                double pv = Math.Max(0.05, ParseM(tbGridPitchOrPeck, (op.HoleMode == 1) ? 3.0 : (op.HoleMode == 2 ? 1.0 : 0.5)));
                if (op.HoleMode == 1) op.PeckZ = pv;
                else if (op.HoleMode == 2) op.ThreadPitch = Math.Max(0.2, pv);
                else op.PitchZ = pv;
                op.StepX = ParseM(tbGridStepX, 25.0);
                op.StepY = ParseM(tbGridStepY, 20.0);
                op.CountX = (int)Math.Round(ParseM(tbGridCountX, 3));
                op.CountY = (int)Math.Round(ParseM(tbGridCountY, 2));
            }
            else if (kind == CamOpKind.HoleCircle)
            {
                op.HoleMode = (cbCircleMode != null && cbCircleMode.SelectedIndex >= 0 && cbCircleMode.SelectedIndex <= 2) ? cbCircleMode.SelectedIndex : 0;
                op.HoleD = Math.Max(0.5, ParseM(tbCircleHoleD, 10.0));
                op.Depth = Math.Max(0.1, ParseM(tbCircleDepth, 10.0));
                op.ToolD = Math.Max(0.5, ParseM(tbCircleToolD, 6.0));
                double pv = Math.Max(0.05, ParseM(tbCirclePitchOrPeck, (op.HoleMode == 1) ? 3.0 : (op.HoleMode == 2 ? 1.0 : 0.5)));
                if (op.HoleMode == 1) op.PeckZ = pv;
                else if (op.HoleMode == 2) op.ThreadPitch = Math.Max(0.2, pv);
                else op.PitchZ = pv;
                op.CircleDiameter = ParseM(tbCirclePcd, 50.0);
                op.CircleCount = (int)Math.Round(ParseM(tbCircleCount, 6));
                op.StartAngleDeg = ParseM(tbCircleStartAng, 0.0);
                op.StepAngleDeg = ParseM(tbCircleStepAng, 60.0);
                if (chkCircleFull != null) op.FullCircle = chkCircleFull.Checked;
            }
            else if (kind == CamOpKind.Slot)
            {
                op.SlotLength = ParseM(tbSlotLen, 40.0);
                op.SlotWidth = ParseM(tbSlotWidth, 10.0);
                op.SlotAngleDeg = ParseM(tbSlotAngle, 0.0);
                op.Depth = Math.Max(0.1, ParseM(tbSlotDepth, 5.0));
                op.PassZ = Math.Max(0.05, ParseM(tbSlotPassZ, 1.0));
                op.ToolD = Math.Max(0.5, ParseM(tbSlotToolD, 6.0));
                op.StepPct = Math.Max(10.0, Math.Min(95.0, ParseM(tbSlotStepPct, 60.0)));
                if (chkSlotFinish != null) op.SlotFinishWall = chkSlotFinish.Checked;
            }
            else if (kind == CamOpKind.Contour)
            {
                if (cbContourSide != null) op.CutSide = cbContourSide.SelectedIndex;
                op.Depth = Math.Max(0.05, ParseM(tbContourDepth, 5.0));
                op.PassZ = Math.Max(0.05, ParseM(tbContourPassZ, 1.5));
                op.ToolD = Math.Max(0.5, ParseM(tbContourToolD, 6.0));
                if (tbTabsCount != null) op.TabsCount = Math.Max(0, Math.Min(8, (int)Math.Round(ParseM(tbTabsCount, 0.0))));
                if (tbTabsWidth != null) op.TabsWidth = Math.Max(0.5, ParseM(tbTabsWidth, 5.0));
                if (tbTabsHeight != null) op.TabsHeight = Math.Max(0.1, ParseM(tbTabsHeight, 1.5));
                if (op.Contour == null) op.Contour = new ContourPath();
                if (chkContourClosed != null) op.Contour.Closed = chkContourClosed.Checked;
                if (chkContourPocketFill != null) op.ContourPocketFill = chkContourPocketFill.Checked;
                if (chkContourVCarve != null) op.VCarveEnabled = chkContourVCarve.Checked;
                UpdateContourInfoLabel(op);
            }
            else if (kind == CamOpKind.Boss)
            {
                if (cbBossShape != null) op.BossShape = Math.Max(0, Math.Min(2, cbBossShape.SelectedIndex));
                op.WidthX = Math.Max(0.5, ParseM(tbBossX, 40.0));
                op.WidthY = Math.Max(0.5, ParseM(tbBossY, 30.0));
                if (tbBossCornerR != null) op.CornerRadius = Math.Max(0.0, ParseM(tbBossCornerR, 0.0));
                if (tbBossD != null) op.HoleD = Math.Max(0.5, ParseM(tbBossD, 30.0));
                if (tbBossSlotLen != null) op.SlotLength = Math.Max(0.5, ParseM(tbBossSlotLen, 40.0));
                if (tbBossSlotWidth != null) op.SlotWidth = Math.Max(0.5, ParseM(tbBossSlotWidth, 16.0));
                if (tbBossSlotAngle != null) op.SlotAngleDeg = ParseM(tbBossSlotAngle, 0.0);
                op.Depth = Math.Max(0.1, ParseM(tbBossDepth, 5.0));
                op.PassZ = Math.Max(0.05, ParseM(tbBossPassZ, 1.0));
                op.ToolD = Math.Max(0.5, ParseM(tbBossToolD, 6.0));
                op.StepPct = Math.Max(10.0, Math.Min(95.0, ParseM(tbBossStepPct, 60.0)));
                if (tbBossClearMargin != null) op.BossClearMargin = Math.Max(0.0, ParseM(tbBossClearMargin, 0.0));
                if (chkBossFinish != null) op.FinishWall = chkBossFinish.Checked;
                if (tbBossFinishAllow != null) op.FinishAllowance = Math.Max(0.0, ParseM(tbBossFinishAllow, 0.15));
            }
            else if (kind == CamOpKind.TextEngrave)
            {
                if (tbTextEngrave != null) op.EngraveText = tbTextEngrave.Text;
                if (tbTextHeight != null) op.TextHeight = Math.Max(1.0, ParseM(tbTextHeight, 8.0));
                if (tbTextDepth != null) op.Depth = Math.Max(0.05, ParseM(tbTextDepth, 0.3));
                if (tbTextPassZ != null) op.PassZ = Math.Max(0.05, ParseM(tbTextPassZ, 0.3));
                if (tbTextToolD != null) op.ToolD = Math.Max(0.2, ParseM(tbTextToolD, 3.0));
                if (tbTextAngle != null) op.TextAngleDeg = ParseM(tbTextAngle, 0.0);
                if (chkTextMirrorX != null) op.TextMirrorX = chkTextMirrorX.Checked;
                if (chkTextVCarve != null) op.VCarveEnabled = chkTextVCarve.Checked;
            }
        }

        private void UpdateContourInfoLabel(CamOperation op)
        {
            if (lblContourInfo == null || op == null || op.Contour == null) return;
            int n = (op.Contour.Vertices != null) ? op.Contour.Vertices.Count : 0;
            int arcs = 0;
            if (op.Contour.Vertices != null)
            {
                for (int i = 0; i < op.Contour.Vertices.Count; i++)
                    if (Math.Abs(op.Contour.Vertices[i].Bulge) > 1e-6) arcs++;
            }
            lblContourInfo.Text = string.Format(CultureInfo.InvariantCulture,
                "{0}: {1} т., {2} дуг ({3})", op.Contour.Name ?? "Контур", n, arcs, op.Contour.Closed ? "замкн." : "откр.");
        }

        private void SafeBeginInvoke(MethodInvoker action)
        {
            if (this.IsDisposed || !this.IsHandleCreated) return;
            try { this.BeginInvoke(action); } catch { }
        }

        public void RequestStop()
        {
            millStopRequested = true;
        }

        private static void SetComboSafe(ComboBox cb, Dictionary<string, string> src, string key)
        {
            if (cb == null || src == null) return;
            string v; int idx;
            if (src.TryGetValue(key, out v) && int.TryParse(v, out idx) && idx >= 0 && idx < cb.Items.Count)
                cb.SelectedIndex = idx;
        }

        private static void SetTextSafe(TextBox tb, Dictionary<string, string> src, string key)
        {
            if (tb == null || src == null) return;
            string v;
            if (src.TryGetValue(key, out v) && v != null) tb.Text = v;
        }

        private static void SetCheckSafe(CheckBox cb, Dictionary<string, string> src, string key)
        {
            if (cb == null || src == null) return;
            string v;
            if (src.TryGetValue(key, out v)) cb.Checked = (v == "1");
        }

        public void CollectSettingsDict(Dictionary<string, string> dst)
        {
            if (dst == null) return;
            dst["mill_op"] = cbOp.SelectedIndex.ToString();
            dst["mill_geom"] = cbChGeom.SelectedIndex.ToString();
            dst["mill_local_origin"] = cbLocalOrigin.SelectedIndex.ToString();
            dst["mill_ch_origin"] = cbLocalOrigin.SelectedIndex.ToString();
            dst["mill_ch_edgedir"] = cbChEdgeDir.SelectedIndex.ToString();
            dst["mill_face_origin"] = cbLocalOrigin.SelectedIndex.ToString();
            dst["mill_pocket_origin"] = cbLocalOrigin.SelectedIndex.ToString();
            dst["mill_entry_z"] = cbEntryZ.SelectedIndex.ToString();
            dst["mill_lead_type"] = cbLeadType.SelectedIndex.ToString();
            dst["mill_cut_dir"] = cbCutDir.SelectedIndex.ToString();
            dst["mill_ch_dimx"] = tbChDimX.Text;
            dst["mill_ch_dimy"] = tbChDimY.Text;
            dst["mill_ch_size"] = tbChSize.Text;
            dst["mill_ch_toold"] = tbChToolD.Text;
            dst["mill_ch_tipd"] = tbChTipD.Text;
            dst["mill_ch_extraz"] = tbChExtraZ.Text;
            dst["mill_ch_closed"] = chkChClosed.Checked ? "1" : "0";
            dst["mill_face_x"] = tbFaceX.Text;
            dst["mill_face_y"] = tbFaceY.Text;
            dst["mill_face_toold"] = tbFaceToolD.Text;
            dst["mill_face_steppct"] = tbFaceStepPct.Text;
            dst["mill_face_totalz"] = tbFaceTotalZ.Text;
            dst["mill_face_passz"] = tbFacePassZ.Text;
            dst["mill_face_over"] = tbFaceOver.Text;
            dst["mill_face_overy"] = tbFaceOverY.Text;
            dst["mill_bore_holed"] = tbBoreHoleD.Text;
            dst["mill_bore_depth"] = tbBoreDepth.Text;
            dst["mill_bore_toold"] = tbBoreToolD.Text;
            dst["mill_bore_pitchz"] = tbBorePitchZ.Text;
            dst["mill_bore_spring"] = chkBoreSpring.Checked ? "1" : "0";
            dst["mill_pocket_x"] = tbPocketX.Text;
            dst["mill_pocket_y"] = tbPocketY.Text;
            dst["mill_pocket_depth"] = tbPocketDepth.Text;
            dst["mill_pocket_passz"] = tbPocketPassZ.Text;
            dst["mill_pocket_toold"] = tbPocketToolD.Text;
            dst["mill_pocket_steppct"] = tbPocketStepPct.Text;
            dst["mill_pocket_finish"] = chkPocketFinish.Checked ? "1" : "0";
            dst["mill_finish_allow"] = tbFinishAllowance.Text;
            if (tbDwellMs != null) dst["mill_dwell_ms"] = tbDwellMs.Text;
            if (tbVCarveAngle != null) dst["mill_vcarve_angle"] = tbVCarveAngle.Text;
            if (chkThreadRightHand != null) dst["mill_thread_rh"] = chkThreadRightHand.Checked ? "1" : "0";
            if (chkAdaptivePocket != null) dst["mill_adaptive_pocket"] = chkAdaptivePocket.Checked ? "1" : "0";
            if (chkContourPocketFill != null) dst["mill_contour_pocket_fill"] = chkContourPocketFill.Checked ? "1" : "0";
            if (chkContourVCarve != null) dst["mill_contour_vcarve"] = chkContourVCarve.Checked ? "1" : "0";
            if (chkTextVCarve != null) dst["mill_text_vcarve"] = chkTextVCarve.Checked ? "1" : "0";
            dst["mill_spindle"] = tbSpindle.Text;
            dst["mill_feedxy"] = tbFeedXY.Text;
            dst["mill_feedz"] = tbFeedZ.Text;
            dst["mill_safez"] = tbSafeZ.Text;
            dst["mill_approachz"] = tbApproachZ.Text;
            dst["mill_feedentry"] = tbFeedEntry.Text;
            dst["mill_leadsize"] = tbLeadSize.Text;
            dst["mill_rampdeg"] = tbRampDeg.Text;
            dst["mill_overlap"] = tbOverlap.Text;
            dst["mill_use_g02"] = chkUseG02G03.Checked ? "1" : "0";
            dst["mill_pause_tc"] = chkPauseToolChange.Checked ? "1" : "0";
            dst["mill_adv_expanded"] = advExpanded ? "1" : "0";
            if (chkShowRest != null) dst["mill_show_rest"] = chkShowRest.Checked ? "1" : "0";
            if (chkApplyAngle != null) dst["mill_apply_angle"] = chkApplyAngle.Checked ? "1" : "0";
            if (tbPartAngle != null) dst["mill_part_angle"] = tbPartAngle.Text;
            if (tbPartThick != null) dst["mill_part_thick"] = tbPartThick.Text;
        }

        public void ApplySettingsDict(Dictionary<string, string> src)
        {
            if (src == null || src.Count == 0) return;
            suppressMillRegen = true;
            try
            {
                SetComboSafe(cbOp, src, "mill_op");
                SetComboSafe(cbChGeom, src, "mill_geom");
                if (src.ContainsKey("mill_local_origin")) SetComboSafe(cbLocalOrigin, src, "mill_local_origin");
                else if (src.ContainsKey("mill_ch_origin")) SetComboSafe(cbLocalOrigin, src, "mill_ch_origin");
                SetComboSafe(cbChEdgeDir, src, "mill_ch_edgedir");
                SetComboSafe(cbEntryZ, src, "mill_entry_z");
                SetComboSafe(cbLeadType, src, "mill_lead_type");
                SetComboSafe(cbCutDir, src, "mill_cut_dir");
                SetTextSafe(tbChDimX, src, "mill_ch_dimx");
                SetTextSafe(tbChDimY, src, "mill_ch_dimy");
                SetTextSafe(tbChSize, src, "mill_ch_size");
                SetTextSafe(tbChToolD, src, "mill_ch_toold");
                SetTextSafe(tbChTipD, src, "mill_ch_tipd");
                SetTextSafe(tbChExtraZ, src, "mill_ch_extraz");
                SetCheckSafe(chkChClosed, src, "mill_ch_closed");
                SetTextSafe(tbFaceX, src, "mill_face_x");
                SetTextSafe(tbFaceY, src, "mill_face_y");
                SetTextSafe(tbFaceToolD, src, "mill_face_toold");
                SetTextSafe(tbFaceStepPct, src, "mill_face_steppct");
                SetTextSafe(tbFaceTotalZ, src, "mill_face_totalz");
                SetTextSafe(tbFacePassZ, src, "mill_face_passz");
                SetTextSafe(tbFaceOver, src, "mill_face_over");
                SetTextSafe(tbFaceOverY, src, "mill_face_overy");
                SetTextSafe(tbBoreHoleD, src, "mill_bore_holed");
                SetTextSafe(tbBoreDepth, src, "mill_bore_depth");
                SetTextSafe(tbBoreToolD, src, "mill_bore_toold");
                SetTextSafe(tbBorePitchZ, src, "mill_bore_pitchz");
                SetCheckSafe(chkBoreSpring, src, "mill_bore_spring");
                SetTextSafe(tbPocketX, src, "mill_pocket_x");
                SetTextSafe(tbPocketY, src, "mill_pocket_y");
                SetTextSafe(tbPocketDepth, src, "mill_pocket_depth");
                SetTextSafe(tbPocketPassZ, src, "mill_pocket_passz");
                SetTextSafe(tbPocketToolD, src, "mill_pocket_toold");
                SetTextSafe(tbPocketStepPct, src, "mill_pocket_steppct");
                SetCheckSafe(chkPocketFinish, src, "mill_pocket_finish");
                SetTextSafe(tbFinishAllowance, src, "mill_finish_allow");
                SetTextSafe(tbDwellMs, src, "mill_dwell_ms");
                SetTextSafe(tbVCarveAngle, src, "mill_vcarve_angle");
                SetCheckSafe(chkThreadRightHand, src, "mill_thread_rh");
                SetCheckSafe(chkAdaptivePocket, src, "mill_adaptive_pocket");
                SetCheckSafe(chkContourPocketFill, src, "mill_contour_pocket_fill");
                SetCheckSafe(chkContourVCarve, src, "mill_contour_vcarve");
                SetCheckSafe(chkTextVCarve, src, "mill_text_vcarve");
                SetTextSafe(tbSpindle, src, "mill_spindle");
                SetTextSafe(tbFeedXY, src, "mill_feedxy");
                SetTextSafe(tbFeedZ, src, "mill_feedz");
                SetTextSafe(tbSafeZ, src, "mill_safez");
                SetTextSafe(tbApproachZ, src, "mill_approachz");
                SetTextSafe(tbFeedEntry, src, "mill_feedentry");
                SetTextSafe(tbLeadSize, src, "mill_leadsize");
                SetTextSafe(tbRampDeg, src, "mill_rampdeg");
                SetTextSafe(tbOverlap, src, "mill_overlap");
                SetCheckSafe(chkUseG02G03, src, "mill_use_g02");
                SetCheckSafe(chkPauseToolChange, src, "mill_pause_tc");
                SetCheckSafe(chkShowRest, src, "mill_show_rest");
                SetCheckSafe(chkApplyAngle, src, "mill_apply_angle");
                SetTextSafe(tbPartAngle, src, "mill_part_angle");
                SetTextSafe(tbPartThick, src, "mill_part_thick");
                if (boundWorkpiece != null)
                {
                    if (src.ContainsKey("mill_part_thick"))
                        boundWorkpiece.Thickness = Math.Max(0.1, ParseM(tbPartThick, boundWorkpiece.Thickness));
                    if (src.ContainsKey("mill_part_angle"))
                        boundWorkpiece.AngleDeg = ParseM(tbPartAngle, boundWorkpiece.AngleDeg);
                    if (src.ContainsKey("mill_apply_angle"))
                        boundWorkpiece.ApplyRotation = (src["mill_apply_angle"] == "1");
                }
                string advV;
                if (src.TryGetValue("mill_adv_expanded", out advV))
                    SetAdvancedExpanded(advV == "1");
            }
            finally { suppressMillRegen = false; }
            UpdateOpVisibility();
            SyncAnchorHighlightFromOffsets();
            RegenerateMillCode();
        }

        public void FlushPendingEdits()
        {
            if (suppressMillRegen) return;
            bool wasPending = (regenDebounceTimer != null && regenDebounceTimer.Enabled);
            if (regenDebounceTimer != null) regenDebounceTimer.Stop();
            if (wasPending)
            {
                RegenerateMillCode();
            }
            else if (boundOperation != null)
            {
                SyncControlsToModel();
            }
        }

        public void RunMillSelfTest()
        {
            bool oldForce = forceLocalGen;
            forceLocalGen = true;
            WorkpieceSpec wpBackup = boundWorkpiece.Clone();
            CamOperation opBackup = boundOperation.Clone();
            int prevOpIdx = cbOp.SelectedIndex;
            try
            {
                for (int op = 0; op < cbOp.Items.Count; op++)
                {
                    cbOp.SelectedIndex = op;
                    Application.DoEvents();
                    if (!chkUseG02G03.Enabled)
                        throw new InvalidOperationException("chkUseG02G03 must be enabled for op=" + op);
                }
                cbOp.SelectedIndex = 0;
                for (int g = 0; g < cbChGeom.Items.Count; g++)
                {
                    cbChGeom.SelectedIndex = g;
                    Application.DoEvents();
                }

                Action<string, int, int> verifyLeadAndArcs = delegate(string label, int opIdx, int geomIdx) {
                    cbOp.SelectedIndex = opIdx;
                    if (opIdx == 0) cbChGeom.SelectedIndex = geomIdx;
                    cbEntryZ.SelectedIndex = 0;
                    chkUseG02G03.Checked = false;
                    string[] leadCode = new string[3];
                    for (int lt = 0; lt < 3; lt++)
                    {
                        cbLeadType.SelectedIndex = lt;
                        RegenerateMillCode();
                        leadCode[lt] = tbMillCode.Text ?? "";
                        if (leadCode[lt].Length == 0)
                            throw new InvalidOperationException("Empty G-code for " + label + " lead=" + lt);
                    }
                    if (leadCode[0] == leadCode[1] || leadCode[1] == leadCode[2] || leadCode[0] == leadCode[2])
                        throw new InvalidOperationException("LeadType 0/1/2 did not change G-code for " + label);

                    cbLeadType.SelectedIndex = 0;
                    chkUseG02G03.Checked = false;
                    RegenerateMillCode();
                    string gOff = tbMillCode.Text ?? "";
                    chkUseG02G03.Checked = true;
                    RegenerateMillCode();
                    string gOn = tbMillCode.Text ?? "";
                    if (gOff == gOn)
                        throw new InvalidOperationException("G02/G03 toggle did not change G-code for " + label);
                    if (!gOn.Contains("G02 ") && !gOn.Contains("G03 "))
                        throw new InvalidOperationException("G02/G03 enabled produced no G02/G03 lines for " + label);
                };

                verifyLeadAndArcs("ChamferRect", 0, 0);
                verifyLeadAndArcs("ChamferHole", 0, 2);
                verifyLeadAndArcs("ChamferEdge", 0, 4);
                verifyLeadAndArcs("FaceMill", 1, 0);
                verifyLeadAndArcs("HelicalBore", 2, 0);
                verifyLeadAndArcs("RectPocket", 3, 0);

                // Strict arc invariant matrix across legacy operations x entryZ x leadType x G02/G03 x rotation
                int[] testOps = new int[] { 0, 0, 0, 0, 1, 2, 3 };
                int[] testGeoms = new int[] { 0, 1, 2, 4, 0, 0, 0 };
                string[] testNames = new string[] { "ChamferRect", "ChamferPocket", "ChamferHole", "ChamferEdge", "FaceMill", "HelicalBore", "RectPocket" };
                for (int ti = 0; ti < testOps.Length; ti++)
                {
                    cbOp.SelectedIndex = testOps[ti];
                    if (testOps[ti] == 0) cbChGeom.SelectedIndex = testGeoms[ti];
                    for (int ez = 0; ez < 3; ez++)
                    {
                        cbEntryZ.SelectedIndex = ez;
                        for (int lt = 0; lt < 3; lt++)
                        {
                            cbLeadType.SelectedIndex = lt;
                            for (int g2 = 0; g2 < 2; g2++)
                            {
                                chkUseG02G03.Checked = (g2 == 1);
                                for (int rot = 0; rot < 2; rot++)
                                {
                                    tbPartAngle.Text = (rot == 1) ? "15.00" : "0.00";
                                    chkApplyAngle.Checked = (rot == 1);
                                    boundWorkpiece.AngleDeg = (rot == 1) ? 15.0 : 0.0;
                                    boundWorkpiece.ApplyRotation = (rot == 1);
                                    RegenerateMillCode();
                                    if (arcMismatchCount > 0)
                                        throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                                            "Arc mismatch ({0}) in {1} entryZ={2} lead={3} g02={4} rot={5}: {6}",
                                            arcMismatchCount, testNames[ti], ez, lt, g2, rot, lastArcMismatch));
                                }
                            }
                        }
                    }
                }
                chkApplyAngle.Checked = false;
                tbPartAngle.Text = "0.00";
                boundWorkpiece.ApplyRotation = false;
                boundWorkpiece.AngleDeg = 0.0;

                // Verify FaceMill rest coverage
                cbOp.SelectedIndex = 1;
                cbEntryZ.SelectedIndex = 0;
                cbLeadType.SelectedIndex = 2;
                double fmToolD = Math.Max(1.0, ParseM(tbFaceToolD, 20.0));
                tbFaceOver.Text = "0.0";
                tbFaceOverY.Text = "0.0";
                RegenerateMillCode();
                if (lastRestPct <= 0.0)
                    throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                        "FaceMill over=0 expected rest > 0%, got {0:0.00}%", lastRestPct));
                string overStr = FmtM(fmToolD * 0.6);
                tbFaceOver.Text = overStr;
                tbFaceOverY.Text = overStr;
                RegenerateMillCode();
                if (lastRestPct < 0.0 || lastRestPct >= 0.5)
                    throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                        "FaceMill over=0.6*D expected rest < 0.5%, got {0:0.00}%", lastRestPct));
                tbFaceOver.Text = "0.0";
                tbFaceOverY.Text = "0.0";

                // Verify RectPocket rest coverage
                cbOp.SelectedIndex = 3;
                cbEntryZ.SelectedIndex = 0;
                cbLeadType.SelectedIndex = 0;
                RegenerateMillCode();
                if (lastRestPct <= 0.0)
                    throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                        "RectPocket expected corner rest > 0%, got {0:0.00}%", lastRestPct));

                // Verify reactive G54 base X/Y/Z
                cbOp.SelectedIndex = 0;
                cbChGeom.SelectedIndex = 2;
                cbLeadType.SelectedIndex = 0;
                chkUseG02G03.Checked = true;
                chkApplyAngle.Checked = false;
                boundWorkpiece.BaseX = 0.0; boundWorkpiece.BaseY = 0.0; boundWorkpiece.ZTop = 0.0;
                tbBaseX.Text = "0.000"; tbBaseY.Text = "0.000"; tbBaseZ.Text = "0.000";
                RegenerateMillCode();
                string base0 = tbMillCode.Text ?? "";
                boundWorkpiece.BaseX = 25.0; boundWorkpiece.BaseY = 15.0; boundWorkpiece.ZTop = 2.0;
                tbBaseX.Text = "25.000"; tbBaseY.Text = "15.000"; tbBaseZ.Text = "2.000";
                RegenerateMillCode();
                string base1 = tbMillCode.Text ?? "";
                if (base0 == base1 || !base1.Contains("X") || !base1.Contains("Z"))
                    throw new InvalidOperationException("Changing tbBaseX/Y/Z did not update G-code");

                // Verify part rotation (including G02/G03 I/J)
                boundWorkpiece.AngleDeg = 15.0;
                boundWorkpiece.ApplyRotation = false;
                tbPartAngle.Text = "15.00";
                chkApplyAngle.Checked = false;
                RegenerateMillCode();
                string rotOff = tbMillCode.Text ?? "";
                boundWorkpiece.ApplyRotation = true;
                chkApplyAngle.Checked = true;
                RegenerateMillCode();
                string rotOn = tbMillCode.Text ?? "";
                if (rotOff == rotOn || !rotOn.Contains("' PART ROTATION ="))
                    throw new InvalidOperationException("chkApplyAngle=true (15 deg) did not rotate G-code");
                if (!rotOn.Contains("G02 ") && !rotOn.Contains("G03 "))
                    throw new InvalidOperationException("Rotated G-code missing G02/G03 I/J");

                // Verify oriented 3/4-corner solver
                List<ScanPoint> crnTest = new List<ScanPoint>();
                crnTest.Add(new ScanPoint("Угол1", 20.00, 10.00, 2.00, 0, "CRN"));
                crnTest.Add(new ScanPoint("Угол2", 70.37, 61.60, 2.00, 0, "CRN"));
                crnTest.Add(new ScanPoint("Угол3", 78.69, 22.47, 2.00, 0, "CRN"));
                crnTest.Add(new ScanPoint("Угол4", 11.68, 49.13, 2.00, 0, "CRN"));
                MeasuredFeature cf4 = new MeasuredFeature(0, "t4", 1, false);
                cf4.Recalculate(crnTest);
                if (!cf4.Valid || Math.Abs(cf4.WidthX - 60.0) > 0.05 || Math.Abs(cf4.WidthY - 40.0) > 0.05 || Math.Abs(cf4.AngleDeg - 12.0) > 0.05)
                    throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                        "4-corner solver mismatch: {0:0.00}x{1:0.00} angle={2:0.00}", cf4.WidthX, cf4.WidthY, cf4.AngleDeg));

                // Verify tbPartThick & tbPocketDepth
                if (tbPartThick == null || !tbPartThick.Enabled)
                    throw new InvalidOperationException("tbPartThick must exist and be enabled");
                boundWorkpiece.Thickness = 12.0;
                tbPartThick.Text = "12.0";
                cbOp.SelectedIndex = 3; // Pocket
                if (tbPocketDepth == null || !tbPocketDepth.Enabled)
                    throw new InvalidOperationException("tbPocketDepth must exist and be enabled");
                tbPocketDepth.Text = "5.0";
                RegenerateMillCode();
                string pkt5 = tbMillCode.Text ?? "";
                tbPocketDepth.Text = "8.0";
                RegenerateMillCode();
                string pkt8 = tbMillCode.Text ?? "";
                if (pkt5 == pkt8)
                    throw new InvalidOperationException("Changing tbPocketDepth did not update pocket G-code");

                // Verify 2-point edge angle calculation for all 4 edges (+12 deg)
                double rad12 = 12.0 * Math.PI / 180.0;
                double c12 = Math.Cos(rad12), s12 = Math.Sin(rad12);
                double aYp = ComputeEdgeAngleDeg(0, 0, 0, 50.0 * c12, 50.0 * s12);
                double aYm = ComputeEdgeAngleDeg(1, 0, 0, 50.0 * c12, 50.0 * s12);
                double aXp = ComputeEdgeAngleDeg(2, 0, 0, -50.0 * s12, 50.0 * c12);
                double aXm = ComputeEdgeAngleDeg(3, 0, 0, -50.0 * s12, 50.0 * c12);
                if (Math.Abs(aYp - 12.0) > 1e-3 || Math.Abs(aYm - 12.0) > 1e-3 || Math.Abs(aXp - 12.0) > 1e-3 || Math.Abs(aXm - 12.0) > 1e-3)
                    throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                        "ComputeEdgeAngleDeg mismatch: Y+={0:0.000} Y-={1:0.000} X+={2:0.000} X-={3:0.000}", aYp, aYm, aXp, aXm));
                ApplyProbedPartAngle(12.0, true);
                if (!chkApplyAngle.Checked || Math.Abs(ParseM(tbPartAngle, 0.0) - 12.0) > 1e-3)
                    throw new InvalidOperationException("ApplyProbedPartAngle did not update angle/checkbox");
                if (!(tbMillCode.Text ?? "").Contains("' PART ROTATION = 12"))
                    throw new InvalidOperationException("ApplyProbedPartAngle did not emit PART ROTATION header");
            }
            finally
            {
                boundWorkpiece = wpBackup;
                boundOperation = opBackup;
                LoadOperation(boundOperation, boundWorkpiece);
                if (prevOpIdx >= 0 && prevOpIdx < cbOp.Items.Count)
                    cbOp.SelectedIndex = prevOpIdx;
                RegenerateMillCode();
                Application.DoEvents();
                forceLocalGen = oldForce;
            }
        }

        public void StopAndDispose()
        {
            millStopRequested = true;
            if (regenDebounceTimer != null)
            {
                regenDebounceTimer.Stop();
                regenDebounceTimer.Dispose();
                regenDebounceTimer = null;
            }
            if (restBitmap != null)
            {
                restBitmap.Dispose();
                restBitmap = null;
            }
            if (millTip != null)
            {
                millTip.Dispose();
                millTip = null;
            }
        }

        private void ScheduleRegen()
        {
            if (suppressMillRegen) return;
            if (regenDebounceTimer == null) { RegenerateMillCode(); return; }
            regenDebounceTimer.Stop();
            regenDebounceTimer.Start();
        }

        public void LoadContourFromScan()
        {
            suppressMillRegen = true;
            RefreshMeasuredSources(-1);
            int contourId = -1;
            for (int i = cachedFeatures.Count - 1; i >= 0; i--)
            {
                if (cachedFeatures[i].Valid && cachedFeatures[i].Kind == 3)
                {
                    contourId = cachedFeatures[i].Id;
                    break;
                }
            }
            if (contourId >= 0) RefreshMeasuredSources(contourId);
            cbOp.SelectedIndex = 0;
            cbChGeom.SelectedIndex = 5;
            selectedContourFeatureId = contourId;
            suppressMillRegen = false;
            UpdateOpVisibility();
            SyncAnchorHighlightFromOffsets();
            RegenerateMillCode();
        }

        public void LoadFeatureFromScan(int featureId)
        {
            suppressMillRegen = true;
            RefreshMeasuredSources(featureId);
            suppressMillRegen = false;
            ApplyFeatureToCurrentOp(GetSelectedSourceFeature(), true);
            UpdateOpVisibility();
            SyncAnchorHighlightFromOffsets();
            RegenerateMillCode();
        }

        private void SetAdvancedExpanded(bool expanded)
        {
            advExpanded = expanded;
            if (pnlAdvanced != null) pnlAdvanced.Visible = expanded;
            if (btnAdvToggle != null)
                btnAdvToggle.Text = expanded
                    ? "▾ Дополнительно (заходы, G02/G03, подачи...)"
                    : "▸ Дополнительно (заходы, G02/G03, подачи...)";
            RelayoutLeftPanel();
        }

        private void InitMillUI()
        {
            this.Text = "Фрезеровка (Conversational CAM) — NcStudio 5.5.60";
            this.Size = new Size(1120, 720);
            this.MinimumSize = new Size(330, 320);
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = Color.FromArgb(22, 26, 34);
            this.ForeColor = Color.FromArgb(230, 234, 240);
            this.Font = new Font("Segoe UI", 8.8F);

            pnlLeft = new Panel();
            pnlLeft.Dock = DockStyle.Left;
            pnlLeft.Width = 342;
            pnlLeft.BackColor = Color.FromArgb(31, 37, 50);
            pnlLeft.AutoScroll = true;
            pnlLeft.Padding = new Padding(0, 0, 0, 12);
            this.Controls.Add(pnlLeft);

            // === 1. OPERATION SELECTOR (All 8 R2 Operations) ===
            lblOpHeader = MakeLbl("Операция обработки:", 10, 6, 290);
            lblOpHeader.ForeColor = Color.FromArgb(122, 184, 255);
            lblOpHeader.Font = new Font("Segoe UI", 8.8F, FontStyle.Bold);
            pnlLeft.Controls.Add(lblOpHeader);

            cbOp = new ComboBox();
            cbOp.DropDownStyle = ComboBoxStyle.DropDownList;
            cbOp.Location = new Point(10, 24);
            cbOp.Size = new Size(306, 24);
            cbOp.BackColor = Color.FromArgb(22, 25, 32);
            cbOp.ForeColor = Color.White;
            cbOp.Items.AddRange(new object[] {
                "1. Фаска 45° (Chamfer)",
                "2. Торцовка плоскости (Face Mill)",
                "3. Отверстие одиночное",
                "4. Прямоугольный карман (Pocket)",
                "5. Сетка отверстий (массив X×Y)",
                "6. Отверстия по окружности (PCD)",
                "7. Паз (прямой / под углом)",
                "8. Произвольный контур / DXF",
                "9. Бобышка / Экструд",
                "10. Гравировка текста (Text)"
            });
            cbOp.SelectedIndex = 0;
            cbOp.SelectedIndexChanged += delegate {
                if (!suppressMillRegen)
                {
                    millProbePoints.Clear();
                    boundOperation.Kind = ComboIdxToKind(cbOp.SelectedIndex);
                    UpdateOpVisibility();
                    RegenerateMillCode();
                }
            };
            pnlLeft.Controls.Add(cbOp);

            // === 2. STANDALONE WORKPIECE / PROBE CARD (hidden in HostedMode) ===
            gbSource = new GroupBox();
            gbSource.Text = "Привязка G54, углы и замер щупом";
            gbSource.ForeColor = Color.FromArgb(126, 231, 135);
            gbSource.Location = new Point(10, 54);
            gbSource.Size = new Size(306, 152);
            gbSource.BackColor = Color.FromArgb(35, 41, 52);
            pnlLeft.Controls.Add(gbSource);

            btnQuickProbe = new Button();
            btnQuickProbe.Text = "► Замер щупом";
            btnQuickProbe.Location = new Point(8, 18);
            btnQuickProbe.Size = new Size(122, 26);
            btnQuickProbe.BackColor = Color.FromArgb(35, 134, 54);
            btnQuickProbe.ForeColor = Color.White;
            btnQuickProbe.FlatStyle = FlatStyle.Flat;
            btnQuickProbe.FlatAppearance.BorderSize = 0;
            btnQuickProbe.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            btnQuickProbe.Click += BtnQuickProbe_Click;

            btnMillCorners = new Button();
            btnMillCorners.Text = "По углам";
            btnMillCorners.Location = new Point(134, 18);
            btnMillCorners.Size = new Size(78, 26);
            btnMillCorners.BackColor = Color.FromArgb(35, 96, 118);
            btnMillCorners.ForeColor = Color.White;
            btnMillCorners.FlatStyle = FlatStyle.Flat;
            btnMillCorners.FlatAppearance.BorderColor = Color.FromArgb(58, 130, 158);
            btnMillCorners.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            btnMillCorners.Click += BtnMillCorners_Click;

            Button btnGrabDro = new Button();
            btnGrabDro.Text = "Взять DRO";
            btnGrabDro.Location = new Point(216, 18);
            btnGrabDro.Size = new Size(82, 26);
            btnGrabDro.BackColor = Color.FromArgb(38, 72, 118);
            btnGrabDro.ForeColor = Color.White;
            btnGrabDro.FlatStyle = FlatStyle.Flat;
            btnGrabDro.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            btnGrabDro.Click += delegate { GrabDroToWorkpiece(); };

            Label lblBaseHdr = MakeLbl("База G54 (X/Y, Z верха):", 8, 51, 196);
            lblBaseHdr.ForeColor = Color.FromArgb(180, 210, 245);
            gbSource.Controls.Add(lblBaseHdr);

            Button btnSetG54 = new Button();
            btnSetG54.Text = "Сброс 0,0,0";
            btnSetG54.Location = new Point(210, 48);
            btnSetG54.Size = new Size(88, 20);
            btnSetG54.BackColor = Color.FromArgb(46, 56, 74);
            btnSetG54.ForeColor = Color.White;
            btnSetG54.FlatStyle = FlatStyle.Flat;
            btnSetG54.Font = new Font("Segoe UI", 7.4F, FontStyle.Bold);
            btnSetG54.Click += delegate { ResetWorkpieceBaseZero(); };

            gbSource.Controls.Add(MakeLbl("X:", 8, 73, 18));
            tbBaseX = MakeTb("0.000", 26, 70, 72);
            gbSource.Controls.Add(MakeLbl("Y:", 104, 73, 18));
            tbBaseY = MakeTb("0.000", 122, 70, 72);
            gbSource.Controls.Add(MakeLbl("Z:", 200, 73, 18));
            tbBaseZ = MakeTb("0.000", 218, 70, 80);

            chkApplyAngle = new CheckBox();
            chkApplyAngle.Text = "";
            chkApplyAngle.Checked = false;
            chkApplyAngle.Location = new Point(6, 99);
            chkApplyAngle.Size = new Size(18, 18);
            chkApplyAngle.CheckedChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };

            lblApplyAngle = new Label();
            lblApplyAngle.Text = "Поворот ∠ (°):";
            lblApplyAngle.Location = new Point(24, 98);
            lblApplyAngle.Size = new Size(88, 20);
            lblApplyAngle.Font = new Font("Segoe UI", 7.8F);
            lblApplyAngle.ForeColor = Color.FromArgb(228, 236, 250);
            lblApplyAngle.TextAlign = ContentAlignment.MiddleLeft;
            lblApplyAngle.Cursor = Cursors.Hand;
            lblApplyAngle.Click += delegate { chkApplyAngle.Checked = !chkApplyAngle.Checked; };

            tbPartAngle = MakeTb("0.00", 112, 96, 46);

            btnProbeAngle = new Button();
            btnProbeAngle.Text = "Замер ∠";
            btnProbeAngle.Location = new Point(162, 96);
            btnProbeAngle.Size = new Size(70, 22);
            btnProbeAngle.BackColor = Color.FromArgb(35, 96, 118);
            btnProbeAngle.ForeColor = Color.White;
            btnProbeAngle.FlatStyle = FlatStyle.Flat;
            btnProbeAngle.FlatAppearance.BorderColor = Color.FromArgb(58, 130, 158);
            btnProbeAngle.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            btnProbeAngle.Click += BtnProbeAngle_Click;

            gbSource.Controls.Add(MakeLbl("H:", 236, 98, 16));
            tbPartThick = MakeTb("10.0", 252, 96, 46);

            lblProbeHint = new Label();
            lblProbeHint.Text = "4 касания внутри → центр X/Y и размеры";
            lblProbeHint.Location = new Point(8, 126);
            lblProbeHint.Size = new Size(290, 18);
            lblProbeHint.ForeColor = Color.FromArgb(165, 200, 235);
            lblProbeHint.Font = new Font("Segoe UI", 7.6F);

            gbSource.Controls.AddRange(new Control[] {
                btnQuickProbe, btnMillCorners, btnGrabDro, btnSetG54,
                tbBaseX, tbBaseY, tbBaseZ,
                chkApplyAngle, lblApplyAngle, tbPartAngle, btnProbeAngle, tbPartThick,
                lblProbeHint
            });

            // === 2A. TOOL LIBRARY PRESET ROW (HostedMode) ===
            pnlToolRow = new Panel();
            pnlToolRow.Location = new Point(10, 54);
            pnlToolRow.Size = new Size(306, 28);
            pnlToolRow.BackColor = Color.FromArgb(30, 36, 48);
            pnlToolRow.Visible = false;
            pnlLeft.Controls.Add(pnlToolRow);

            pnlToolRow.Controls.Add(MakeLbl("Фреза:", 6, 5, 48));
            cbToolPreset = new ComboBox();
            cbToolPreset.DropDownStyle = ComboBoxStyle.DropDownList;
            cbToolPreset.Location = new Point(54, 3);
            cbToolPreset.Size = new Size(218, 22);
            cbToolPreset.BackColor = Color.FromArgb(18, 22, 29);
            cbToolPreset.ForeColor = Color.White;
            cbToolPreset.Items.Add("(вручную)");
            cbToolPreset.SelectedIndex = 0;
            cbToolPreset.SelectedIndexChanged += delegate {
                if (suppressMillRegen || toolLibrary == null) return;
                int si = cbToolPreset.SelectedIndex;
                if (si == 0)
                {
                    if (boundOperation != null) boundOperation.ToolNumber = 0;
                    if (!suppressMillRegen) RegenerateMillCode();
                }
                else if (si > 0 && si - 1 < toolLibrary.Tools.Count)
                {
                    ApplyToolPreset(toolLibrary.Tools[si - 1]);
                }
            };
            pnlToolRow.Controls.Add(cbToolPreset);

            Button btnOpenLib = new Button();
            btnOpenLib.Text = "…";
            btnOpenLib.Location = new Point(276, 2);
            btnOpenLib.Size = new Size(26, 23);
            btnOpenLib.BackColor = Color.FromArgb(46, 56, 74);
            btnOpenLib.ForeColor = Color.White;
            btnOpenLib.FlatStyle = FlatStyle.Flat;
            btnOpenLib.FlatAppearance.BorderColor = Color.FromArgb(72, 86, 110);
            btnOpenLib.Font = new Font("Segoe UI", 8.2F, FontStyle.Bold);
            btnOpenLib.Click += delegate { if (ToolLibraryRequested != null) ToolLibraryRequested(); };
            millTip.SetToolTip(btnOpenLib, "Открыть библиотеку фрез и свёрл");
            pnlToolRow.Controls.Add(btnOpenLib);

            // === 2B. WORKPIECE-LOCAL OFFSET + DUAL 9-POINT ANCHOR MATRICES ===
            pnlOpOffset = new Panel();
            pnlOpOffset.Location = new Point(10, 54);
            pnlOpOffset.Size = new Size(306, 124);
            pnlOpOffset.BackColor = Color.FromArgb(35, 41, 52);
            pnlOpOffset.Visible = false;
            pnlLeft.Controls.Add(pnlOpOffset);

            lblAnchorName = MakeLbl("Загот.: Центр", 6, 4, 146);
            lblAnchorName.ForeColor = Color.FromArgb(145, 205, 255);
            lblAnchorName.Font = new Font("Segoe UI", 7.6F, FontStyle.Bold);
            pnlOpOffset.Controls.Add(lblAnchorName);

            lblFeatureAnchorName = MakeLbl("Деталь: Центр", 156, 4, 144);
            lblFeatureAnchorName.ForeColor = Color.FromArgb(255, 209, 102);
            lblFeatureAnchorName.Font = new Font("Segoe UI", 7.6F, FontStyle.Bold);
            pnlOpOffset.Controls.Add(lblFeatureAnchorName);

            // Workpiece 3x3 anchor matrix (blue)
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++)
                {
                    int aIdx = r * 3 + c;
                    Button ba = new Button();
                    ba.Location = new Point(6 + c * 22, 23 + r * 22);
                    ba.Size = new Size(20, 20);
                    ba.Text = (aIdx == 4) ? "●" : "";
                    ba.Font = new Font("Segoe UI", 6.5F);
                    ba.ForeColor = Color.White;
                    ba.FlatStyle = FlatStyle.Flat;
                    ba.FlatAppearance.BorderSize = 1;
                    ba.Click += delegate { SetAnchor(aIdx, true); };
                    millTip.SetToolTip(ba, "Точка на заготовке: " + AnchorLabels[aIdx]);
                    anchorButtons[aIdx] = ba;
                    pnlOpOffset.Controls.Add(ba);
                }
            }

            Label lblAnchorLink = MakeLbl("←", 71, 46, 12);
            lblAnchorLink.ForeColor = Color.FromArgb(150, 175, 205);
            lblAnchorLink.Font = new Font("Segoe UI", 7.6F, FontStyle.Bold);
            lblAnchorLink.TextAlign = ContentAlignment.MiddleCenter;
            pnlOpOffset.Controls.Add(lblAnchorLink);

            // Feature 3x3 anchor matrix (amber)
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++)
                {
                    int fIdx = r * 3 + c;
                    Button bf = new Button();
                    bf.Location = new Point(84 + c * 22, 23 + r * 22);
                    bf.Size = new Size(20, 20);
                    bf.Text = (fIdx == 4) ? "◆" : "";
                    bf.Font = new Font("Segoe UI", 6.5F);
                    bf.ForeColor = Color.White;
                    bf.FlatStyle = FlatStyle.Flat;
                    bf.FlatAppearance.BorderSize = 1;
                    bf.Click += delegate { SetFeatureAnchor(fIdx, true); };
                    millTip.SetToolTip(bf, "Якорь детали (операции): " + AnchorLabels[fIdx]);
                    featureAnchorButtons[fIdx] = bf;
                    pnlOpOffset.Controls.Add(bf);
                }
            }

            pnlOpOffset.Controls.Add(MakeLbl("X:", 156, 25, 16));
            tbOpOffsetX = MakeTb("0.0", 172, 23, 52);
            pnlOpOffset.Controls.Add(tbOpOffsetX);
            pnlOpOffset.Controls.Add(MakeLbl("Y:", 228, 25, 16));
            tbOpOffsetY = MakeTb("0.0", 244, 23, 54);
            pnlOpOffset.Controls.Add(tbOpOffsetY);
            WireFocusParam(tbOpOffsetX, "offsetX");
            WireFocusParam(tbOpOffsetY, "offsetY");
            tbOpOffsetX.TextChanged += delegate { if (!suppressMillRegen) SyncAnchorHighlightFromOffsets(); };
            tbOpOffsetY.TextChanged += delegate { if (!suppressMillRegen) SyncAnchorHighlightFromOffsets(); };

            Button btnCenterXY = new Button();
            btnCenterXY.Text = "По центру";
            btnCenterXY.Location = new Point(156, 48);
            btnCenterXY.Size = new Size(142, 20);
            btnCenterXY.BackColor = Color.FromArgb(35, 96, 118);
            btnCenterXY.ForeColor = Color.White;
            btnCenterXY.FlatStyle = FlatStyle.Flat;
            btnCenterXY.FlatAppearance.BorderColor = Color.FromArgb(58, 130, 158);
            btnCenterXY.Font = new Font("Segoe UI", 7.4F, FontStyle.Bold);
            btnCenterXY.Click += delegate { CenterOperationOnWorkpiece(true, true); };
            millTip.SetToolTip(btnCenterXY, "Поставить операцию по центру заготовки.");
            pnlOpOffset.Controls.Add(btnCenterXY);

            Button btnCenterX = new Button();
            btnCenterX.Text = "Центр X";
            btnCenterX.Location = new Point(156, 70);
            btnCenterX.Size = new Size(69, 20);
            btnCenterX.BackColor = Color.FromArgb(46, 56, 74);
            btnCenterX.ForeColor = Color.White;
            btnCenterX.FlatStyle = FlatStyle.Flat;
            btnCenterX.FlatAppearance.BorderColor = Color.FromArgb(72, 86, 110);
            btnCenterX.Font = new Font("Segoe UI", 7.4F, FontStyle.Bold);
            btnCenterX.Click += delegate { CenterOperationOnWorkpiece(true, false); };
            pnlOpOffset.Controls.Add(btnCenterX);

            Button btnCenterY = new Button();
            btnCenterY.Text = "Центр Y";
            btnCenterY.Location = new Point(229, 70);
            btnCenterY.Size = new Size(69, 20);
            btnCenterY.BackColor = Color.FromArgb(46, 56, 74);
            btnCenterY.ForeColor = Color.White;
            btnCenterY.FlatStyle = FlatStyle.Flat;
            btnCenterY.FlatAppearance.BorderColor = Color.FromArgb(72, 86, 110);
            btnCenterY.Font = new Font("Segoe UI", 7.4F, FontStyle.Bold);
            btnCenterY.Click += delegate { CenterOperationOnWorkpiece(false, true); };
            pnlOpOffset.Controls.Add(btnCenterY);

            Label lblStartZ = MakeLbl("Верх Z:", 6, 98, 46);
            lblStartZ.ForeColor = Color.FromArgb(255, 209, 102);
            pnlOpOffset.Controls.Add(lblStartZ);
            tbStartZ = MakeTb("0.0", 54, 96, 52);
            millTip.SetToolTip(tbStartZ, "Уровень верха операции (глубина уступа от Z0 заготовки, мм). Например 3.0 для утопленной бобышки или кармана на дне.");
            pnlOpOffset.Controls.Add(tbStartZ);

            Label lblSide = MakeLbl("Сторона:", 112, 98, 52);
            lblSide.ForeColor = Color.FromArgb(165, 210, 255);
            pnlOpOffset.Controls.Add(lblSide);
            cbSetupSide = new ComboBox();
            cbSetupSide.DropDownStyle = ComboBoxStyle.DropDownList;
            cbSetupSide.Location = new Point(166, 95);
            cbSetupSide.Size = new Size(132, 22);
            cbSetupSide.BackColor = Color.FromArgb(22, 25, 32);
            cbSetupSide.ForeColor = Color.White;
            cbSetupSide.Items.AddRange(new object[] { "Установ 1 (A)", "Установ 2 (B)" });
            cbSetupSide.SelectedIndex = 0;
            cbSetupSide.SelectedIndexChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };
            pnlOpOffset.Controls.Add(cbSetupSide);

            SetAnchor(4, false);
            SetFeatureAnchor(4, false);

            // Unified Local Origin panel (placed inside active operation area or right before op fields)
            lblLocalOrigin = MakeLbl("Привязка X/Y:", 10, 54, 92);
            lblLocalOrigin.ForeColor = Color.FromArgb(185, 210, 240);
            cbLocalOrigin = new ComboBox();
            cbLocalOrigin.DropDownStyle = ComboBoxStyle.DropDownList;
            cbLocalOrigin.Location = new Point(104, 52);
            cbLocalOrigin.Size = new Size(212, 22);
            cbLocalOrigin.BackColor = Color.FromArgb(22, 25, 32);
            cbLocalOrigin.ForeColor = Color.White;
            cbLocalOrigin.Items.AddRange(new object[] {
                "Центр (X/Y)",
                "Левый нижний угол (X/Y)"
            });
            cbLocalOrigin.SelectedIndex = 0;
            cbLocalOrigin.SelectedIndexChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };
            pnlLeft.Controls.Add(lblLocalOrigin);
            pnlLeft.Controls.Add(cbLocalOrigin);

            // === OPERATION PANELS (All 8 CamOpKind) ===
            BuildOpChamferPanel();
            BuildOpFacePanel();
            BuildOpHoleSinglePanel();
            BuildOpPocketPanel();
            BuildOpHoleGridPanel();
            BuildOpHoleCirclePanel();
            BuildOpSlotPanel();
            BuildOpContourPanel();
            BuildOpBossPanel();
            BuildOpTextEngravePanel();

            // === COMMON CUTTING PARAMETERS ===
            gbCommon = new GroupBox();
            gbCommon.Text = "Основные режимы резания";
            gbCommon.ForeColor = Color.FromArgb(122, 184, 255);
            gbCommon.Location = new Point(10, 500);
            gbCommon.Size = new Size(306, 162);
            gbCommon.BackColor = Color.FromArgb(38, 43, 54);
            pnlLeft.Controls.Add(gbCommon);

            AddMillPair(gbCommon, "Обороты S (0=выкл):", "12000", out tbSpindle, "Подача XY (мм/мин):", "600", out tbFeedXY, 18);
            AddMillPair(gbCommon, "Подача врезания Z:", "150", out tbFeedZ, "Способ врезания Z:", "", out tbMillProbeF, 64);
            // Replace dummy tbMillProbeF placeholder in row 2 col 2 with cbEntryZ
            gbCommon.Controls.Remove(tbMillProbeF);
            cbEntryZ = new ComboBox();
            cbEntryZ.DropDownStyle = ComboBoxStyle.DropDownList;
            cbEntryZ.Location = new Point(156, 81);
            cbEntryZ.Size = new Size(142, 22);
            cbEntryZ.BackColor = Color.FromArgb(22, 25, 32);
            cbEntryZ.ForeColor = Color.White;
            cbEntryZ.Items.AddRange(new object[] { "Прямое (верт.)", "Рампа (под углом)", "Спираль (Helix)" });
            cbEntryZ.SelectedIndex = 1;
            cbEntryZ.SelectedIndexChanged += delegate { UpdateEntryControlsState(); if (!suppressMillRegen) RegenerateMillCode(); };
            gbCommon.Controls.Add(cbEntryZ);

            // Row 3 in gbCommon: Quick Speeds & Feeds calculator button
            Button btnSpeedsCalc = new Button();
            btnSpeedsCalc.Text = "⚙ Калькулятор режимов (S / F / ap)";
            btnSpeedsCalc.Location = new Point(8, 108);
            btnSpeedsCalc.Size = new Size(290, 24);
            btnSpeedsCalc.BackColor = Color.FromArgb(35, 96, 118);
            btnSpeedsCalc.ForeColor = Color.White;
            btnSpeedsCalc.FlatStyle = FlatStyle.Flat;
            btnSpeedsCalc.FlatAppearance.BorderColor = Color.FromArgb(58, 130, 158);
            btnSpeedsCalc.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            btnSpeedsCalc.Click += delegate {
                double curD = (boundOperation != null && boundOperation.ToolD > 0.2) ? boundOperation.ToolD : 6.0;
                SpeedsFeedsResult sf;
                if (SpeedsFeedsCalculator.ShowCalculatorDialog(this, curD, out sf))
                {
                    suppressMillRegen = true;
                    try
                    {
                        if (tbSpindle != null) tbSpindle.Text = sf.SpindleRpm.ToString(CultureInfo.InvariantCulture);
                        if (tbFeedXY != null) tbFeedXY.Text = FmtM(sf.FeedXY);
                        if (tbFeedZ != null) tbFeedZ.Text = FmtM(sf.FeedZ);
                        if (tbFeedEntry != null) tbFeedEntry.Text = FmtM(sf.FeedEntry);
                        if (boundOperation != null)
                        {
                            boundOperation.PassZ = sf.PassZ;
                            if (tbPocketPassZ != null && boundOperation.Kind == CamOpKind.RectPocket) tbPocketPassZ.Text = FmtM(sf.PassZ);
                            if (tbFacePassZ != null && boundOperation.Kind == CamOpKind.FaceMill) tbFacePassZ.Text = FmtM(sf.PassZ);
                            if (tbSlotPassZ != null && boundOperation.Kind == CamOpKind.Slot) tbSlotPassZ.Text = FmtM(sf.PassZ);
                            if (tbContourPassZ != null && boundOperation.Kind == CamOpKind.Contour) tbContourPassZ.Text = FmtM(sf.PassZ);
                            if (tbBossPassZ != null && boundOperation.Kind == CamOpKind.Boss) tbBossPassZ.Text = FmtM(sf.PassZ);
                            if (tbTextPassZ != null && boundOperation.Kind == CamOpKind.TextEngrave) tbTextPassZ.Text = FmtM(sf.PassZ);
                        }
                    }
                    finally { suppressMillRegen = false; }
                    RegenerateMillCode();
                }
            };
            gbCommon.Controls.Add(btnSpeedsCalc);
            gbCommon.Height = 138;

            // === COLLAPSIBLE ADVANCED SPOILER (R3) ===
            pnlAdvWrap = new Panel();
            pnlAdvWrap.Location = new Point(10, 644);
            pnlAdvWrap.Size = new Size(306, 30);
            pnlAdvWrap.BackColor = Color.FromArgb(34, 40, 52);
            pnlLeft.Controls.Add(pnlAdvWrap);

            btnAdvToggle = new Button();
            btnAdvToggle.Text = "▸ Дополнительно (заходы, G02/G03, подачи...)";
            btnAdvToggle.Location = new Point(0, 0);
            btnAdvToggle.Size = new Size(306, 28);
            btnAdvToggle.BackColor = Color.FromArgb(40, 48, 64);
            btnAdvToggle.ForeColor = Color.FromArgb(255, 209, 102);
            btnAdvToggle.FlatStyle = FlatStyle.Flat;
            btnAdvToggle.FlatAppearance.BorderColor = Color.FromArgb(58, 70, 94);
            btnAdvToggle.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            btnAdvToggle.TextAlign = ContentAlignment.MiddleLeft;
            btnAdvToggle.Padding = new Padding(6, 0, 0, 0);
            btnAdvToggle.Click += delegate { SetAdvancedExpanded(!advExpanded); };
            pnlAdvWrap.Controls.Add(btnAdvToggle);

            pnlAdvanced = new Panel();
            pnlAdvanced.Location = new Point(0, 30);
            pnlAdvanced.Size = new Size(306, 370);
            pnlAdvanced.BackColor = Color.FromArgb(36, 42, 54);
            pnlAdvanced.Visible = false;
            pnlAdvWrap.Controls.Add(pnlAdvanced);

            int ay = 6;
            pnlAdvanced.Controls.Add(MakeLbl("Подвод / Отход XY:", 8, ay, 140));
            cbLeadType = new ComboBox();
            cbLeadType.DropDownStyle = ComboBoxStyle.DropDownList;
            cbLeadType.Location = new Point(8, ay + 17);
            cbLeadType.Size = new Size(140, 22);
            cbLeadType.BackColor = Color.FromArgb(22, 25, 32);
            cbLeadType.ForeColor = Color.White;
            cbLeadType.Items.AddRange(new object[] { "По дуге (R)", "По прямой (L)", "Без подвода" });
            cbLeadType.SelectedIndex = 0;
            cbLeadType.SelectedIndexChanged += delegate { UpdateEntryControlsState(); if (!suppressMillRegen) RegenerateMillCode(); };
            pnlAdvanced.Controls.Add(cbLeadType);

            pnlAdvanced.Controls.Add(MakeLbl("Направление реза:", 156, ay, 142));
            cbCutDir = new ComboBox();
            cbCutDir.DropDownStyle = ComboBoxStyle.DropDownList;
            cbCutDir.Location = new Point(156, ay + 17);
            cbCutDir.Size = new Size(142, 22);
            cbCutDir.BackColor = Color.FromArgb(22, 25, 32);
            cbCutDir.ForeColor = Color.White;
            cbCutDir.Items.AddRange(new object[] { "Попутное (Climb)", "Встречное (Conv.)" });
            cbCutDir.SelectedIndex = 0;
            cbCutDir.SelectedIndexChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };
            pnlAdvanced.Controls.Add(cbCutDir);
            ay += 46;

            AddMillPair(pnlAdvanced, "Размер подвода (мм):", "2.5", out tbLeadSize, "Угол рампы (°):", "3.0", out tbRampDeg, ay); ay += 46;
            AddMillPair(pnlAdvanced, "Подача захода F:", "250", out tbFeedEntry, "Перебег стыка (мм):", "1.0", out tbOverlap, ay); ay += 46;
            AddMillPair(pnlAdvanced, "Высота подвода Z (+мм):", "2.0", out tbApproachZ, "Безопасная Z (+мм):", "15.0", out tbSafeZ, ay); ay += 46;

            chkUseG02G03 = new CheckBox();
            chkUseG02G03.Text = "";
            chkUseG02G03.Checked = false;
            chkUseG02G03.Location = new Point(8, ay + 2);
            chkUseG02G03.Size = new Size(18, 18);
            chkUseG02G03.CheckedChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };
            lblUseG02G03 = MakeLbl("Дуги G02/G03 I/J", 26, ay + 2, 122);
            lblUseG02G03.ForeColor = Color.FromArgb(228, 236, 250);
            lblUseG02G03.Cursor = Cursors.Hand;
            lblUseG02G03.Click += delegate { if (chkUseG02G03.Enabled) chkUseG02G03.Checked = !chkUseG02G03.Checked; };

            chkPauseToolChange = new CheckBox();
            chkPauseToolChange.Text = "Пауза M00 при смене инстр.";
            chkPauseToolChange.Checked = false;
            chkPauseToolChange.Location = new Point(150, ay);
            chkPauseToolChange.Size = new Size(152, 22);
            chkPauseToolChange.Font = new Font("Segoe UI", 7.6F);
            chkPauseToolChange.ForeColor = Color.FromArgb(255, 215, 130);
            chkPauseToolChange.CheckedChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };
            pnlAdvanced.Controls.AddRange(new Control[] { chkUseG02G03, lblUseG02G03, chkPauseToolChange });
            ay += 28;

            AddMillPair(pnlAdvanced, "Подача обмера XY:", main.GetXYProbeFast().ToString("0", CultureInfo.InvariantCulture), out tbMillProbeF,
                                     "Подача обмера Z:", main.GetZProbeFast().ToString("0", CultureInfo.InvariantCulture), out tbMillProbeZF, ay); ay += 46;
            AddMillPair(pnlAdvanced, "Площадка кончика (мм):", "0.5", out tbChTipD,
                                     "Выход кончика ниже Z (мм):", "1.0", out tbChExtraZ, ay); ay += 46;

            chkBoreSpring = new CheckBox();
            chkBoreSpring.Text = "Выхаживание дна (круг)";
            chkBoreSpring.Checked = true;
            chkBoreSpring.Location = new Point(8, ay);
            chkBoreSpring.Size = new Size(158, 22);
            chkBoreSpring.ForeColor = Color.FromArgb(200, 225, 255);
            chkBoreSpring.CheckedChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };
            pnlAdvanced.Controls.Add(chkBoreSpring);

            chkPocketFinish = new CheckBox();
            chkPocketFinish.Text = "Чистовой припуск стенки:";
            chkPocketFinish.Checked = true;
            chkPocketFinish.Location = new Point(8, ay + 24);
            chkPocketFinish.Size = new Size(176, 22);
            chkPocketFinish.ForeColor = Color.FromArgb(200, 225, 255);
            chkPocketFinish.CheckedChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };
            pnlAdvanced.Controls.Add(chkPocketFinish);

            tbFinishAllowance = MakeTb("0.15", 190, ay + 24, 108);
            pnlAdvanced.Controls.Add(tbFinishAllowance);
            ay += 54;

            AddMillPair(pnlAdvanced, "Выдержка дна (мс):", "0", out tbDwellMs,
                                     "Угол V-гравера (°):", "90", out tbVCarveAngle, ay); ay += 46;

            chkThreadRightHand = new CheckBox();
            chkThreadRightHand.Text = "Правая резьба (RH) — снять для левой (LH)";
            chkThreadRightHand.Checked = true;
            chkThreadRightHand.Location = new Point(8, ay);
            chkThreadRightHand.Size = new Size(288, 22);
            chkThreadRightHand.ForeColor = Color.FromArgb(200, 225, 255);
            chkThreadRightHand.CheckedChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };
            pnlAdvanced.Controls.Add(chkThreadRightHand);

            pnlAdvanced.Height = ay + 30;

            // === RIGHT AREA (hidden in HostedMode) ===
            BuildRightStandaloneArea();

            millTip.SetToolTip(tbDwellMs, "Пауза G04 P<мс> на дне отверстия при сверлении/зенковании (0 = выкл).");
            millTip.SetToolTip(tbVCarveAngle, "Угол при вершине V-гравера (обычно 60° или 90°) для расчёта переменной глубины V-Carve.");
            millTip.SetToolTip(chkThreadRightHand, "Направление резьбофрезерования: включено = правая (RH, G03 снизу вверх), выключено = левая (LH, G02 снизу вверх).");

            millTip.SetToolTip(tbChTipD, "Диаметр притупления (площадки) на кончике фасочной фрезы.");
            millTip.SetToolTip(tbChExtraZ, "Дополнительное опускание ниже кромки (чтобы резала рабочая часть конуса).");
            millTip.SetToolTip(tbOverlap, "Перебег после замыкания контура для устранения следа входа/выхода.");
            millTip.SetToolTip(chkUseG02G03, "Выводить полные окружности/дуги нативными G02/G03 I/J вместо отрезков G01.");

            EventHandler clearProbeOnDim = delegate {
                if (!suppressMillRegen && millProbePoints.Count > 0)
                    millProbePoints.Clear();
            };
            tbChDimX.TextChanged += clearProbeOnDim;
            tbChDimY.TextChanged += clearProbeOnDim;
            tbFaceX.TextChanged += clearProbeOnDim;
            tbFaceY.TextChanged += clearProbeOnDim;
            tbBoreHoleD.TextChanged += clearProbeOnDim;
            tbPocketX.TextChanged += clearProbeOnDim;
            tbPocketY.TextChanged += clearProbeOnDim;
        }

        private void BuildOpChamferPanel()
        {
            pnlOpChamfer = new Panel();
            pnlOpChamfer.Location = new Point(10, 200);
            pnlOpChamfer.Size = new Size(306, 286);
            pnlOpChamfer.BackColor = Color.FromArgb(44, 50, 64);
            pnlLeft.Controls.Add(pnlOpChamfer);

            lblChParentOp = MakeLbl("Привязка к элементу:", 8, 4, 290);
            lblChParentOp.ForeColor = Color.FromArgb(145, 205, 255);
            pnlOpChamfer.Controls.Add(lblChParentOp);

            cbChParentOp = new ComboBox();
            cbChParentOp.DropDownStyle = ComboBoxStyle.DropDownList;
            cbChParentOp.Location = new Point(8, 21);
            cbChParentOp.Size = new Size(290, 22);
            cbChParentOp.BackColor = Color.FromArgb(22, 25, 32);
            cbChParentOp.ForeColor = Color.White;
            cbChParentOp.Items.AddRange(new object[] {
                "Независимая",
                "Заготовка (внешн. контур)"
            });
            chParentOpIds.Clear();
            chParentOpIds.Add(-1);
            chParentOpIds.Add(0);
            cbChParentOp.SelectedIndex = 0;
            cbChParentOp.SelectedIndexChanged += CbChParentOp_SelectedIndexChanged;
            pnlOpChamfer.Controls.Add(cbChParentOp);

            lblChGeomHdr = MakeLbl("Геометрия фаски:", 8, 47, 280);
            pnlOpChamfer.Controls.Add(lblChGeomHdr);

            cbChGeom = new ComboBox();
            cbChGeom.DropDownStyle = ComboBoxStyle.DropDownList;
            cbChGeom.Location = new Point(8, 64);
            cbChGeom.Size = new Size(290, 22);
            cbChGeom.BackColor = Color.FromArgb(22, 25, 32);
            cbChGeom.ForeColor = Color.White;
            cbChGeom.Items.AddRange(new object[] {
                "Прямоугольник (наруж.)",
                "Прямоугольник (внутр. карман)",
                "Отверстие круглое (внутр.)",
                "Бобышка круглая (наруж.)",
                "Прямая кромка",
                "Контур из «Обмера» (КИМ)",
                "Из КИМ (выбор элементов)",
                "7: Паз (внутр.)",
                "8: Паз (внешн.)"
            });
            cbChGeom.SelectedIndex = 0;
            cbChGeom.SelectedIndexChanged += delegate {
                if (!suppressMillRegen)
                {
                    millProbePoints.Clear();
                    UpdateChamferSubControls();
                    RegenerateMillCode();
                }
            };
            pnlOpChamfer.Controls.Add(cbChGeom);

            lblChEdgeDir = MakeLbl("Направление кромки от X/Y:", 8, 92, 280);
            cbChEdgeDir = new ComboBox();
            cbChEdgeDir.DropDownStyle = ComboBoxStyle.DropDownList;
            cbChEdgeDir.Location = new Point(8, 109);
            cbChEdgeDir.Size = new Size(290, 22);
            cbChEdgeDir.BackColor = Color.FromArgb(22, 25, 32);
            cbChEdgeDir.ForeColor = Color.White;
            cbChEdgeDir.Items.AddRange(new object[] {
                "Вдоль X+ (деталь сверху)",
                "Вдоль X+ (деталь снизу)",
                "Вдоль Y+ (деталь справа)",
                "Вдоль Y+ (деталь слева)"
            });
            cbChEdgeDir.SelectedIndex = 0;
            cbChEdgeDir.SelectedIndexChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };
            pnlOpChamfer.Controls.Add(lblChEdgeDir);
            pnlOpChamfer.Controls.Add(cbChEdgeDir);

            chkChClosed = new CheckBox();
            chkChClosed.Text = "Замкнуть контур";
            chkChClosed.Checked = true;
            chkChClosed.Location = new Point(8, 92);
            chkChClosed.Size = new Size(134, 22);
            chkChClosed.CheckedChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };
            pnlOpChamfer.Controls.Add(chkChClosed);

            cbChScanSide = new ComboBox();
            cbChScanSide.DropDownStyle = ComboBoxStyle.DropDownList;
            cbChScanSide.Location = new Point(146, 92);
            cbChScanSide.Size = new Size(152, 22);
            cbChScanSide.BackColor = Color.FromArgb(22, 25, 32);
            cbChScanSide.ForeColor = Color.White;
            cbChScanSide.Items.AddRange(new object[] { "Снаружи", "Внутри", "По линии" });
            cbChScanSide.SelectedIndex = 0;
            cbChScanSide.SelectedIndexChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };
            pnlOpChamfer.Controls.Add(cbChScanSide);

            btnChReloadScan = new Button();
            btnChReloadScan.Text = "Обновить точки контура из Обмера";
            btnChReloadScan.Location = new Point(8, 118);
            btnChReloadScan.Size = new Size(290, 24);
            btnChReloadScan.BackColor = Color.FromArgb(46, 98, 72);
            btnChReloadScan.ForeColor = Color.White;
            btnChReloadScan.FlatStyle = FlatStyle.Flat;
            btnChReloadScan.Click += delegate { RegenerateMillCode(); };
            pnlOpChamfer.Controls.Add(btnChReloadScan);

            lblChScanInfo = MakeLbl("Точек из обмера: 0", 8, 146, 290);
            lblChScanInfo.ForeColor = Color.FromArgb(255, 215, 130);
            pnlOpChamfer.Controls.Add(lblChScanInfo);

            clbCmmTargets = new CheckedListBox();
            clbCmmTargets.Location = new Point(8, 92);
            clbCmmTargets.Size = new Size(290, 90);
            clbCmmTargets.CheckOnClick = true;
            clbCmmTargets.BackColor = Color.FromArgb(22, 25, 32);
            clbCmmTargets.ForeColor = Color.White;
            clbCmmTargets.BorderStyle = BorderStyle.FixedSingle;
            clbCmmTargets.Font = new Font("Segoe UI", 8.0F);
            clbCmmTargets.Visible = false;
            clbCmmTargets.ItemCheck += delegate {
                if (!suppressCmmCheck && !suppressMillRegen)
                    SafeBeginInvoke(delegate { RegenerateMillCode(); });
            };
            pnlOpChamfer.Controls.Add(clbCmmTargets);

            btnRefreshCmmTargets = new Button();
            btnRefreshCmmTargets.Text = "Обновить список элементов из КИМ";
            btnRefreshCmmTargets.Location = new Point(8, 186);
            btnRefreshCmmTargets.Size = new Size(290, 22);
            btnRefreshCmmTargets.BackColor = Color.FromArgb(46, 98, 72);
            btnRefreshCmmTargets.ForeColor = Color.White;
            btnRefreshCmmTargets.FlatStyle = FlatStyle.Flat;
            btnRefreshCmmTargets.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            btnRefreshCmmTargets.Visible = false;
            btnRefreshCmmTargets.Click += delegate { RefreshCmmTargetsList(true); RegenerateMillCode(); };
            pnlOpChamfer.Controls.Add(btnRefreshCmmTargets);

            lblChDimX = MakeLbl("Размер X (мм):", 8, 92, 140);
            tbChDimX = MakeTb("100.0", 8, 109, 138);
            lblChDimY = MakeLbl("Размер Y (мм):", 156, 92, 142);
            tbChDimY = MakeTb("60.0", 156, 109, 142);
            pnlOpChamfer.Controls.AddRange(new Control[] { lblChDimX, tbChDimX, lblChDimY, tbChDimY });

            lblChCornerR = MakeLbl("Радиус углов R (мм):", 8, 137, 140);
            tbChCornerR = MakeTb("0.0", 8, 154, 138);
            millTip.SetToolTip(tbChCornerR, "Радиус скругления углов прямоугольника (0 = острые углы).");
            pnlOpChamfer.Controls.AddRange(new Control[] { lblChCornerR, tbChCornerR });

            lblChSlotAngle = MakeLbl("Угол паза (°):", 8, 137, 140);
            tbChSlotAngle = MakeTb("0.0", 8, 154, 138);
            lblChSlotAngle.Visible = false;
            tbChSlotAngle.Visible = false;
            pnlOpChamfer.Controls.AddRange(new Control[] { lblChSlotAngle, tbChSlotAngle });

            lblChSizeHdr = MakeLbl("Размер фаски C (мм):", 8, 182, 140);
            tbChSize = MakeTb("1.0", 8, 199, 138);
            lblChToolDHdr = MakeLbl("Диаметр фрезы D (мм):", 156, 182, 142);
            tbChToolD = MakeTb("6.0", 156, 199, 142);
            pnlOpChamfer.Controls.AddRange(new Control[] { lblChSizeHdr, tbChSize, lblChToolDHdr, tbChToolD });

            lblChCalc = new Label();
            lblChCalc.Location = new Point(8, 229);
            lblChCalc.Size = new Size(290, 38);
            lblChCalc.ForeColor = Color.FromArgb(126, 231, 135);
            lblChCalc.Font = new Font("Segoe UI", 7.9F);
            pnlOpChamfer.Controls.Add(lblChCalc);
        }

        private void BuildOpFacePanel()
        {
            pnlOpFace = new Panel();
            pnlOpFace.Location = new Point(10, 200);
            pnlOpFace.Size = new Size(306, 194);
            pnlOpFace.BackColor = Color.FromArgb(44, 50, 64);
            pnlLeft.Controls.Add(pnlOpFace);

            AddMillPair(pnlOpFace, "Ширина X (мм):", "100.0", out tbFaceX, "Длина Y (мм):", "60.0", out tbFaceY, 6);
            AddMillPair(pnlOpFace, "Диаметр фрезы D (мм):", "20.0", out tbFaceToolD, "Шаг по Y (% от D):", "65", out tbFaceStepPct, 52);
            AddMillPair(pnlOpFace, "Общий съем Z (мм):", "1.0", out tbFaceTotalZ, "Съем за проход (мм):", "0.5", out tbFacePassZ, 98);
            AddMillPair(pnlOpFace, "Вылет X (0=внутри):", "0.0", out tbFaceOver, "Вылет Y (0=внутри):", "0.0", out tbFaceOverY, 144);
        }

        private void BuildOpHoleSinglePanel()
        {
            pnlOpBore = new Panel();
            pnlOpBore.Location = new Point(10, 200);
            pnlOpBore.Size = new Size(306, 148);
            pnlOpBore.BackColor = Color.FromArgb(44, 50, 64);
            pnlLeft.Controls.Add(pnlOpBore);

            pnlOpBore.Controls.Add(MakeLbl("Способ обработки:", 8, 6, 286));
            cbBoreMode = new ComboBox();
            cbBoreMode.DropDownStyle = ComboBoxStyle.DropDownList;
            cbBoreMode.Location = new Point(8, 24);
            cbBoreMode.Size = new Size(290, 22);
            cbBoreMode.BackColor = Color.FromArgb(22, 25, 32);
            cbBoreMode.ForeColor = Color.White;
            cbBoreMode.Items.AddRange(new object[] { "Спиральная расточка фрезой", "Сверление (Peck)", "Резьбофреза (спираль снизу-вверх)" });
            cbBoreMode.SelectedIndex = 0;
            cbBoreMode.SelectedIndexChanged += delegate {
                if (lblBorePitchOrPeck != null)
                    lblBorePitchOrPeck.Text = (cbBoreMode.SelectedIndex == 1) ? "Шаг сверления Peck Z:" : ((cbBoreMode.SelectedIndex == 2) ? "Шаг резьбы P (мм):" : "Шаг спирали Z (мм):");
                if (!suppressMillRegen) RegenerateMillCode();
            };
            pnlOpBore.Controls.Add(cbBoreMode);

            AddMillPair(pnlOpBore, "Диаметр отв. (мм):", "20.0", out tbBoreHoleD, "Глубина Z (мм):", "10.0", out tbBoreDepth, 52);
            pnlOpBore.Controls.Add(MakeLbl("Диаметр инстр. D (мм):", 8, 98, 140));
            tbBoreToolD = MakeTb("6.0", 8, 115, 138);
            pnlOpBore.Controls.Add(tbBoreToolD);
            lblBorePitchOrPeck = MakeLbl("Шаг спирали Z (мм):", 156, 98, 142);
            pnlOpBore.Controls.Add(lblBorePitchOrPeck);
            tbBorePitchZ = MakeTb("0.5", 156, 115, 142);
            pnlOpBore.Controls.Add(tbBorePitchZ);
        }

        private void BuildOpPocketPanel()
        {
            pnlOpPocket = new Panel();
            pnlOpPocket.Location = new Point(10, 200);
            pnlOpPocket.Size = new Size(306, 246);
            pnlOpPocket.BackColor = Color.FromArgb(44, 50, 64);
            pnlOpPocket.Visible = false;
            pnlLeft.Controls.Add(pnlOpPocket);

            AddMillPair(pnlOpPocket, "Ширина кармана X (мм):", "40.0", out tbPocketX, "Длина кармана Y (мм):", "30.0", out tbPocketY, 6);
            AddMillPair(pnlOpPocket, "Глубина кармана Z (мм):", "5.0", out tbPocketDepth, "Съем за проход Z (мм):", "1.0", out tbPocketPassZ, 52);
            AddMillPair(pnlOpPocket, "Диаметр фрезы D (мм):", "6.0", out tbPocketToolD, "Шаг вбок (% от D):", "60", out tbPocketStepPct, 98);
            AddMillPair(pnlOpPocket, "Радиус углов R (мм):", "0.0", out tbPocketCornerR, "Прошлая фреза Ø (мм):", "0.0", out tbPrevToolD, 144);
            millTip.SetToolTip(tbPocketCornerR, "Радиус скругления углов кармана (0 = по радиусу фрезы).");
            millTip.SetToolTip(tbPrevToolD, "Диаметр предыдущей (более крупной) фрезы для доработки углов.");
            tbPrevToolD.Enabled = false;

            chkRestMachining = new CheckBox();
            chkRestMachining.Text = "Доработка углов после Ø";
            chkRestMachining.Checked = false;
            chkRestMachining.Location = new Point(8, 192);
            chkRestMachining.Size = new Size(290, 22);
            chkRestMachining.ForeColor = Color.FromArgb(255, 209, 102);
            chkRestMachining.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            chkRestMachining.CheckedChanged += delegate {
                if (chkRestMachining.Checked && chkAdaptivePocket != null && chkAdaptivePocket.Checked)
                    chkAdaptivePocket.Checked = false;
                if (tbPrevToolD != null) tbPrevToolD.Enabled = chkRestMachining.Checked;
                if (!suppressMillRegen) RegenerateMillCode();
            };
            pnlOpPocket.Controls.Add(chkRestMachining);

            chkAdaptivePocket = new CheckBox();
            chkAdaptivePocket.Text = "Адаптивная (трохоида)";
            chkAdaptivePocket.Checked = false;
            chkAdaptivePocket.Location = new Point(8, 218);
            chkAdaptivePocket.Size = new Size(290, 22);
            chkAdaptivePocket.ForeColor = Color.FromArgb(146, 238, 155);
            chkAdaptivePocket.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            chkAdaptivePocket.CheckedChanged += delegate {
                if (chkAdaptivePocket.Checked && chkRestMachining != null && chkRestMachining.Checked)
                    chkRestMachining.Checked = false;
                if (!suppressMillRegen) RegenerateMillCode();
            };
            millTip.SetToolTip(chkAdaptivePocket, "Трохоидальная выборка с постоянным малым радиальным съёмом (ae <= 0.25·D)");
            pnlOpPocket.Controls.Add(chkAdaptivePocket);
        }

        private void BuildOpHoleGridPanel()
        {
            pnlOpGrid = new Panel();
            pnlOpGrid.Location = new Point(10, 200);
            pnlOpGrid.Size = new Size(306, 240);
            pnlOpGrid.BackColor = Color.FromArgb(44, 50, 64);
            pnlOpGrid.Visible = false;
            pnlLeft.Controls.Add(pnlOpGrid);

            pnlOpGrid.Controls.Add(MakeLbl("Способ обработки:", 8, 6, 286));
            cbGridMode = new ComboBox();
            cbGridMode.DropDownStyle = ComboBoxStyle.DropDownList;
            cbGridMode.Location = new Point(8, 24);
            cbGridMode.Size = new Size(290, 22);
            cbGridMode.BackColor = Color.FromArgb(22, 25, 32);
            cbGridMode.ForeColor = Color.White;
            cbGridMode.Items.AddRange(new object[] { "Спиральная расточка фрезой", "Сверление (Peck)", "Резьбофреза (спираль снизу-вверх)" });
            cbGridMode.SelectedIndex = 1;
            cbGridMode.SelectedIndexChanged += delegate {
                if (lblGridPitchOrPeck != null)
                    lblGridPitchOrPeck.Text = (cbGridMode.SelectedIndex == 1) ? "Шаг сверления Peck Z:" : ((cbGridMode.SelectedIndex == 2) ? "Шаг резьбы P (мм):" : "Шаг спирали Z (мм):");
                if (!suppressMillRegen) RegenerateMillCode();
            };
            pnlOpGrid.Controls.Add(cbGridMode);

            AddMillPair(pnlOpGrid, "Диаметр отв. (мм):", "6.0", out tbGridHoleD, "Глубина Z (мм):", "10.0", out tbGridDepth, 52);
            pnlOpGrid.Controls.Add(MakeLbl("Диаметр инстр. D (мм):", 8, 98, 140));
            tbGridToolD = MakeTb("6.0", 8, 115, 138);
            pnlOpGrid.Controls.Add(tbGridToolD);
            lblGridPitchOrPeck = MakeLbl("Шаг сверления Peck Z:", 156, 98, 142);
            pnlOpGrid.Controls.Add(lblGridPitchOrPeck);
            tbGridPitchOrPeck = MakeTb("3.0", 156, 115, 142);
            pnlOpGrid.Controls.Add(tbGridPitchOrPeck);

            AddMillPair(pnlOpGrid, "Шаг X (мм):", "25.0", out tbGridStepX, "Шаг Y (мм):", "20.0", out tbGridStepY, 144);
            AddMillPair(pnlOpGrid, "Кол-во по X:", "3", out tbGridCountX, "Кол-во по Y:", "2", out tbGridCountY, 190);
        }

        private void BuildOpHoleCirclePanel()
        {
            pnlOpCircle = new Panel();
            pnlOpCircle.Location = new Point(10, 200);
            pnlOpCircle.Size = new Size(306, 266);
            pnlOpCircle.BackColor = Color.FromArgb(44, 50, 64);
            pnlOpCircle.Visible = false;
            pnlLeft.Controls.Add(pnlOpCircle);

            pnlOpCircle.Controls.Add(MakeLbl("Способ обработки:", 8, 6, 286));
            cbCircleMode = new ComboBox();
            cbCircleMode.DropDownStyle = ComboBoxStyle.DropDownList;
            cbCircleMode.Location = new Point(8, 24);
            cbCircleMode.Size = new Size(290, 22);
            cbCircleMode.BackColor = Color.FromArgb(22, 25, 32);
            cbCircleMode.ForeColor = Color.White;
            cbCircleMode.Items.AddRange(new object[] { "Спиральная расточка фрезой", "Сверление (Peck)", "Резьбофреза (спираль снизу-вверх)" });
            cbCircleMode.SelectedIndex = 0;
            cbCircleMode.SelectedIndexChanged += delegate {
                if (lblCirclePitchOrPeck != null)
                    lblCirclePitchOrPeck.Text = (cbCircleMode.SelectedIndex == 1) ? "Шаг сверления Peck Z:" : ((cbCircleMode.SelectedIndex == 2) ? "Шаг резьбы P (мм):" : "Шаг спирали Z (мм):");
                if (!suppressMillRegen) RegenerateMillCode();
            };
            pnlOpCircle.Controls.Add(cbCircleMode);

            AddMillPair(pnlOpCircle, "Диаметр отв. (мм):", "10.0", out tbCircleHoleD, "Глубина Z (мм):", "10.0", out tbCircleDepth, 52);
            pnlOpCircle.Controls.Add(MakeLbl("Диаметр инстр. D (мм):", 8, 98, 140));
            tbCircleToolD = MakeTb("6.0", 8, 115, 138);
            pnlOpCircle.Controls.Add(tbCircleToolD);
            lblCirclePitchOrPeck = MakeLbl("Шаг спирали Z (мм):", 156, 98, 142);
            pnlOpCircle.Controls.Add(lblCirclePitchOrPeck);
            tbCirclePitchOrPeck = MakeTb("0.5", 156, 115, 142);
            pnlOpCircle.Controls.Add(tbCirclePitchOrPeck);

            AddMillPair(pnlOpCircle, "Диаметр окруж. PCD:", "50.0", out tbCirclePcd, "Кол-во отверстий:", "6", out tbCircleCount, 144);
            AddMillPair(pnlOpCircle, "Нач. угол (°):", "0.0", out tbCircleStartAng, "Шаг угла (°):", "60.0", out tbCircleStepAng, 190);

            chkCircleFull = new CheckBox();
            chkCircleFull.Text = "Полный круг (360° / Кол-во)";
            chkCircleFull.Checked = true;
            chkCircleFull.Location = new Point(8, 238);
            chkCircleFull.Size = new Size(288, 22);
            chkCircleFull.ForeColor = Color.FromArgb(200, 225, 255);
            chkCircleFull.CheckedChanged += delegate {
                if (tbCircleStepAng != null) tbCircleStepAng.Enabled = !chkCircleFull.Checked;
                if (!suppressMillRegen) RegenerateMillCode();
            };
            pnlOpCircle.Controls.Add(chkCircleFull);
        }

        private void BuildOpSlotPanel()
        {
            pnlOpSlot = new Panel();
            pnlOpSlot.Location = new Point(10, 200);
            pnlOpSlot.Size = new Size(306, 218);
            pnlOpSlot.BackColor = Color.FromArgb(44, 50, 64);
            pnlOpSlot.Visible = false;
            pnlLeft.Controls.Add(pnlOpSlot);

            AddMillPair(pnlOpSlot, "Длина паза (мм):", "40.0", out tbSlotLen, "Ширина паза (мм):", "10.0", out tbSlotWidth, 6);
            AddMillPair(pnlOpSlot, "Угол паза (°):", "0.0", out tbSlotAngle, "Глубина Z (мм):", "5.0", out tbSlotDepth, 52);
            AddMillPair(pnlOpSlot, "Съем за проход Z:", "1.0", out tbSlotPassZ, "Диаметр фрезы D:", "6.0", out tbSlotToolD, 98);
            AddMillPair(pnlOpSlot, "Шаг по ширине (% D):", "60", out tbSlotStepPct, "", "", out tbFinishAllowance, 144);
            // Replace unused second tb in row 4 with FinishWall checkbox
            if (tbFinishAllowance != null) { pnlOpSlot.Controls.Remove(tbFinishAllowance); tbFinishAllowance = null; }

            chkSlotFinish = new CheckBox();
            chkSlotFinish.Text = "Чистовой проход стенки";
            chkSlotFinish.Checked = true;
            chkSlotFinish.Location = new Point(156, 161);
            chkSlotFinish.Size = new Size(146, 22);
            chkSlotFinish.Font = new Font("Segoe UI", 7.8F);
            chkSlotFinish.ForeColor = Color.FromArgb(200, 225, 255);
            chkSlotFinish.CheckedChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };
            pnlOpSlot.Controls.Add(chkSlotFinish);
            pnlOpSlot.Height = 194;
        }

        private void BuildOpContourPanel()
        {
            pnlOpContour = new Panel();
            pnlOpContour.Location = new Point(10, 200);
            pnlOpContour.Size = new Size(306, 282);
            pnlOpContour.BackColor = Color.FromArgb(44, 50, 64);
            pnlOpContour.Visible = false;
            pnlLeft.Controls.Add(pnlOpContour);

            pnlOpContour.Controls.Add(MakeLbl("Сторона реза:", 8, 6, 140));
            cbContourSide = new ComboBox();
            cbContourSide.DropDownStyle = ComboBoxStyle.DropDownList;
            cbContourSide.Location = new Point(8, 24);
            cbContourSide.Size = new Size(140, 22);
            cbContourSide.BackColor = Color.FromArgb(22, 25, 32);
            cbContourSide.ForeColor = Color.White;
            cbContourSide.Items.AddRange(new object[] { "Снаружи", "Внутри", "По линии" });
            cbContourSide.SelectedIndex = 0;
            cbContourSide.SelectedIndexChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };
            pnlOpContour.Controls.Add(cbContourSide);

            chkContourClosed = new CheckBox();
            chkContourClosed.Text = "Замкнуть контур";
            chkContourClosed.Checked = true;
            chkContourClosed.Location = new Point(156, 25);
            chkContourClosed.Size = new Size(142, 22);
            chkContourClosed.ForeColor = Color.FromArgb(200, 225, 255);
            chkContourClosed.CheckedChanged += delegate {
                if (boundOperation != null && boundOperation.Contour != null)
                    boundOperation.Contour.Closed = chkContourClosed.Checked;
                if (!suppressMillRegen) RegenerateMillCode();
            };
            pnlOpContour.Controls.Add(chkContourClosed);

            AddMillPair(pnlOpContour, "Глубина Z (мм):", "5.0", out tbContourDepth, "Съем за проход Z:", "1.5", out tbContourPassZ, 52);
            AddMillPair(pnlOpContour, "Диаметр фрезы D (мм):", "6.0", out tbContourToolD, "", "", out tbFinishAllowance, 98);
            if (tbFinishAllowance != null) { pnlOpContour.Controls.Remove(tbFinishAllowance); tbFinishAllowance = null; }

            lblContourInfo = MakeLbl("Контур: 4 т., 0 дуг (замкн.)", 156, 117, 144);
            lblContourInfo.ForeColor = Color.FromArgb(126, 231, 135);
            lblContourInfo.Font = new Font("Segoe UI", 7.6F);
            pnlOpContour.Controls.Add(lblContourInfo);

            Button btnEditPts = new Button();
            btnEditPts.Text = "Точки контура...";
            btnEditPts.Location = new Point(8, 146);
            btnEditPts.Size = new Size(142, 26);
            btnEditPts.BackColor = Color.FromArgb(36, 72, 118);
            btnEditPts.ForeColor = Color.White;
            btnEditPts.FlatStyle = FlatStyle.Flat;
            btnEditPts.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            btnEditPts.Click += BtnEditContourPoints_Click;
            pnlOpContour.Controls.Add(btnEditPts);

            Button btnImpDxf = new Button();
            btnImpDxf.Text = "Импорт DXF...";
            btnImpDxf.Location = new Point(156, 146);
            btnImpDxf.Size = new Size(142, 26);
            btnImpDxf.BackColor = Color.FromArgb(118, 72, 152);
            btnImpDxf.ForeColor = Color.White;
            btnImpDxf.FlatStyle = FlatStyle.Flat;
            btnImpDxf.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            btnImpDxf.Click += BtnImportContourDxf_Click;
            pnlOpContour.Controls.Add(btnImpDxf);

            Button btnImpKmm = new Button();
            btnImpKmm.Text = "Из обмера КИМ";
            btnImpKmm.Location = new Point(8, 178);
            btnImpKmm.Size = new Size(290, 24);
            btnImpKmm.BackColor = Color.FromArgb(35, 96, 118);
            btnImpKmm.ForeColor = Color.White;
            btnImpKmm.FlatStyle = FlatStyle.Flat;
            btnImpKmm.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            btnImpKmm.Click += BtnImportContourKmm_Click;
            pnlOpContour.Controls.Add(btnImpKmm);

            Label lblTabs = MakeLbl("Мостики (шт / шир / выс):", 8, 208, 290);
            lblTabs.ForeColor = Color.FromArgb(255, 209, 102);
            pnlOpContour.Controls.Add(lblTabs);
            tbTabsCount = MakeTb("0", 8, 226, 86);
            tbTabsWidth = MakeTb("5.0", 104, 226, 92);
            tbTabsHeight = MakeTb("1.5", 206, 226, 92);
            millTip.SetToolTip(tbTabsCount, "Количество перемычек (мостиков) 0..8 на последних слоях замкнутого контура");
            millTip.SetToolTip(tbTabsWidth, "Ширина перемычки (мм)");
            millTip.SetToolTip(tbTabsHeight, "Высота перемычки от дна контура (мм)");
            pnlOpContour.Controls.AddRange(new Control[] { tbTabsCount, tbTabsWidth, tbTabsHeight });

            chkContourPocketFill = new CheckBox();
            chkContourPocketFill.Text = "Выборка кармана (DXF)";
            chkContourPocketFill.Checked = false;
            chkContourPocketFill.Location = new Point(8, 254);
            chkContourPocketFill.Size = new Size(172, 22);
            chkContourPocketFill.ForeColor = Color.FromArgb(146, 238, 155);
            chkContourPocketFill.Font = new Font("Segoe UI", 7.9F, FontStyle.Bold);
            chkContourPocketFill.CheckedChanged += delegate {
                if (chkContourPocketFill.Checked && chkContourVCarve != null && chkContourVCarve.Checked)
                    chkContourVCarve.Checked = false;
                if (!suppressMillRegen) RegenerateMillCode();
            };
            millTip.SetToolTip(chkContourPocketFill, "Полная выборка площади внутри замкнутого DXF-контура");
            pnlOpContour.Controls.Add(chkContourPocketFill);

            chkContourVCarve = new CheckBox();
            chkContourVCarve.Text = "V-Carve";
            chkContourVCarve.Checked = false;
            chkContourVCarve.Location = new Point(184, 254);
            chkContourVCarve.Size = new Size(114, 22);
            chkContourVCarve.ForeColor = Color.FromArgb(255, 209, 102);
            chkContourVCarve.Font = new Font("Segoe UI", 7.9F, FontStyle.Bold);
            chkContourVCarve.CheckedChanged += delegate {
                if (chkContourVCarve.Checked && chkContourPocketFill != null && chkContourPocketFill.Checked)
                    chkContourPocketFill.Checked = false;
                if (!suppressMillRegen) RegenerateMillCode();
            };
            millTip.SetToolTip(chkContourVCarve, "V-гравировка переменной глубины внутри замкнутого контура");
            pnlOpContour.Controls.Add(chkContourVCarve);
        }

        private void BuildOpBossPanel()
        {
            pnlOpBoss = new Panel();
            pnlOpBoss.Location = new Point(10, 200);
            pnlOpBoss.Size = new Size(306, 300);
            pnlOpBoss.BackColor = Color.FromArgb(44, 50, 64);
            pnlOpBoss.Visible = false;
            pnlLeft.Controls.Add(pnlOpBoss);

            pnlOpBoss.Controls.Add(MakeLbl("Форма бобышки:", 8, 6, 290));
            cbBossShape = new ComboBox();
            cbBossShape.DropDownStyle = ComboBoxStyle.DropDownList;
            cbBossShape.Location = new Point(8, 23);
            cbBossShape.Size = new Size(290, 22);
            cbBossShape.BackColor = Color.FromArgb(22, 25, 32);
            cbBossShape.ForeColor = Color.White;
            cbBossShape.Items.AddRange(new object[] {
                "Прямоугольник",
                "Круг",
                "Паз / Овал"
            });
            cbBossShape.SelectedIndex = 0;
            cbBossShape.SelectedIndexChanged += delegate {
                if (!suppressMillRegen)
                {
                    UpdateBossSubControls();
                    RegenerateMillCode();
                }
            };
            pnlOpBoss.Controls.Add(cbBossShape);

            // Shape 0: Rect
            lblBossX = MakeLbl("Ширина X (мм):", 8, 52, 140);
            tbBossX = MakeTb("40.0", 8, 69, 138);
            lblBossY = MakeLbl("Длина Y (мм):", 156, 52, 142);
            tbBossY = MakeTb("30.0", 156, 69, 142);
            lblBossCornerR = MakeLbl("Радиус углов R (мм):", 8, 98, 140);
            tbBossCornerR = MakeTb("0.0", 8, 115, 138);
            millTip.SetToolTip(tbBossCornerR, "Радиус скругления углов прямоугольной бобышки (0 = острые).");
            pnlOpBoss.Controls.AddRange(new Control[] { lblBossX, tbBossX, lblBossY, tbBossY, lblBossCornerR, tbBossCornerR });

            // Shape 1: Circle
            lblBossD = MakeLbl("Диаметр Ø (мм):", 8, 52, 140);
            tbBossD = MakeTb("30.0", 8, 69, 138);
            lblBossD.Visible = false;
            tbBossD.Visible = false;
            pnlOpBoss.Controls.AddRange(new Control[] { lblBossD, tbBossD });

            // Shape 2: Slot / Oval
            lblBossSlotLen = MakeLbl("Длина паза (мм):", 8, 52, 140);
            tbBossSlotLen = MakeTb("40.0", 8, 69, 138);
            lblBossSlotWidth = MakeLbl("Ширина паза (мм):", 156, 52, 142);
            tbBossSlotWidth = MakeTb("16.0", 156, 69, 142);
            lblBossSlotAngle = MakeLbl("Угол паза ∠ (°):", 8, 98, 140);
            tbBossSlotAngle = MakeTb("0.0", 8, 115, 138);
            lblBossSlotLen.Visible = tbBossSlotLen.Visible = false;
            lblBossSlotWidth.Visible = tbBossSlotWidth.Visible = false;
            lblBossSlotAngle.Visible = tbBossSlotAngle.Visible = false;
            pnlOpBoss.Controls.AddRange(new Control[] {
                lblBossSlotLen, tbBossSlotLen, lblBossSlotWidth, tbBossSlotWidth,
                lblBossSlotAngle, tbBossSlotAngle
            });

            // Common clearing parameters
            lblBossDepth = MakeLbl("Глубина вокруг Z (мм):", 8, 144, 140);
            tbBossDepth = MakeTb("5.0", 8, 161, 138);
            lblBossPassZ = MakeLbl("Шаг Z ap (мм):", 156, 144, 142);
            tbBossPassZ = MakeTb("1.0", 156, 161, 142);

            lblBossToolD = MakeLbl("Диаметр фрезы D (мм):", 8, 190, 140);
            tbBossToolD = MakeTb("6.0", 8, 207, 138);
            lblBossStepPct = MakeLbl("Шаг XY (% от D):", 156, 190, 142);
            tbBossStepPct = MakeTb("60", 156, 207, 142);

            lblBossClearMargin = MakeLbl("Зона вокруг (0=вся заг.):", 8, 236, 140);
            tbBossClearMargin = MakeTb("0.0", 8, 253, 138);
            millTip.SetToolTip(tbBossClearMargin, "0 = выбирать материал снаружи до границ заготовки; >0 = зона вокруг бобышки (мм).");

            lblBossFinishAllow = MakeLbl("Припуск стенки (мм):", 156, 236, 142);
            tbBossFinishAllow = MakeTb("0.15", 156, 253, 142);

            chkBossFinish = new CheckBox();
            chkBossFinish.Text = "Чистовая стенка бобышки";
            chkBossFinish.Checked = true;
            chkBossFinish.Location = new Point(8, 280);
            chkBossFinish.Size = new Size(290, 22);
            chkBossFinish.ForeColor = Color.FromArgb(200, 225, 255);
            chkBossFinish.CheckedChanged += delegate {
                if (tbBossFinishAllow != null) tbBossFinishAllow.Enabled = chkBossFinish.Checked;
                if (!suppressMillRegen) RegenerateMillCode();
            };

            pnlOpBoss.Controls.AddRange(new Control[] {
                lblBossDepth, tbBossDepth, lblBossPassZ, tbBossPassZ,
                lblBossToolD, tbBossToolD, lblBossStepPct, tbBossStepPct,
                lblBossClearMargin, tbBossClearMargin, lblBossFinishAllow, tbBossFinishAllow,
                chkBossFinish
            });

            UpdateBossSubControls();
        }

        private void BuildOpTextEngravePanel()
        {
            pnlOpTextEngrave = new Panel();
            pnlOpTextEngrave.Location = new Point(10, 200);
            pnlOpTextEngrave.Size = new Size(306, 214);
            pnlOpTextEngrave.BackColor = Color.FromArgb(44, 50, 64);
            pnlOpTextEngrave.Visible = false;
            pnlLeft.Controls.Add(pnlOpTextEngrave);

            pnlOpTextEngrave.Controls.Add(MakeLbl("Текст маркировки (Лат/Кир/Цифры):", 8, 6, 290));
            tbTextEngrave = new TextBox();
            tbTextEngrave.Text = "PART-01";
            tbTextEngrave.Location = new Point(8, 24);
            tbTextEngrave.Size = new Size(290, 23);
            tbTextEngrave.BackColor = Color.FromArgb(22, 25, 32);
            tbTextEngrave.ForeColor = Color.FromArgb(255, 220, 120);
            tbTextEngrave.Font = new Font("Consolas", 9.5F, FontStyle.Bold);
            tbTextEngrave.TextChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };
            pnlOpTextEngrave.Controls.Add(tbTextEngrave);

            AddMillPair(pnlOpTextEngrave, "Высота букв (мм):", "8.0", out tbTextHeight, "Угол поворота (°):", "0.0", out tbTextAngle, 54);
            AddMillPair(pnlOpTextEngrave, "Глубина Z (мм):", "0.3", out tbTextDepth, "Съем за проход Z:", "0.3", out tbTextPassZ, 100);
            TextBox dummyTextPlaceholder;
            AddMillPair(pnlOpTextEngrave, "Диаметр гравера D:", "3.0", out tbTextToolD, "", "", out dummyTextPlaceholder, 146);
            if (dummyTextPlaceholder != null) pnlOpTextEngrave.Controls.Remove(dummyTextPlaceholder);

            chkTextMirrorX = new CheckBox();
            chkTextMirrorX.Text = "Зеркально по X (для штампа)";
            chkTextMirrorX.Location = new Point(8, 190);
            chkTextMirrorX.Size = new Size(290, 22);
            chkTextMirrorX.ForeColor = Color.FromArgb(200, 225, 255);
            chkTextMirrorX.CheckedChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };
            pnlOpTextEngrave.Controls.Add(chkTextMirrorX);

            chkTextVCarve = new CheckBox();
            chkTextVCarve.Text = "V-Carve (перем. Z)";
            chkTextVCarve.Location = new Point(156, 162);
            chkTextVCarve.Size = new Size(142, 22);
            chkTextVCarve.ForeColor = Color.FromArgb(255, 209, 102);
            chkTextVCarve.Font = new Font("Segoe UI", 7.9F, FontStyle.Bold);
            chkTextVCarve.CheckedChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };
            millTip.SetToolTip(chkTextVCarve, "Плавные серифные V-заходы и выходы переменной глубины Z");
            pnlOpTextEngrave.Controls.Add(chkTextVCarve);
        }

        private void UpdateBossSubControls()
        {
            if (pnlOpBoss == null || cbBossShape == null) return;
            int bs = cbBossShape.SelectedIndex;
            bool isRect = (bs == 0);
            bool isCircle = (bs == 1);
            bool isSlot = (bs == 2);

            lblBossX.Visible = tbBossX.Visible = isRect;
            lblBossY.Visible = tbBossY.Visible = isRect;
            lblBossCornerR.Visible = tbBossCornerR.Visible = isRect;

            lblBossD.Visible = tbBossD.Visible = isCircle;

            lblBossSlotLen.Visible = tbBossSlotLen.Visible = isSlot;
            lblBossSlotWidth.Visible = tbBossSlotWidth.Visible = isSlot;
            lblBossSlotAngle.Visible = tbBossSlotAngle.Visible = isSlot;

            int curY = 52;
            if (isRect)
            {
                lblBossX.Top = curY; lblBossY.Top = curY; curY += 17;
                tbBossX.Top = curY; tbBossY.Top = curY; curY += 28;
                lblBossCornerR.Top = curY; curY += 17;
                tbBossCornerR.Top = curY; curY += 28;
            }
            else if (isCircle)
            {
                lblBossD.Top = curY; curY += 17;
                tbBossD.Top = curY; curY += 28;
            }
            else if (isSlot)
            {
                lblBossSlotLen.Top = curY; lblBossSlotWidth.Top = curY; curY += 17;
                tbBossSlotLen.Top = curY; tbBossSlotWidth.Top = curY; curY += 28;
                lblBossSlotAngle.Top = curY; curY += 17;
                tbBossSlotAngle.Top = curY; curY += 28;
            }

            lblBossDepth.Top = curY; lblBossPassZ.Top = curY; curY += 17;
            tbBossDepth.Top = curY; tbBossPassZ.Top = curY; curY += 28;

            lblBossToolD.Top = curY; lblBossStepPct.Top = curY; curY += 17;
            tbBossToolD.Top = curY; tbBossStepPct.Top = curY; curY += 28;

            lblBossClearMargin.Top = curY; lblBossFinishAllow.Top = curY; curY += 17;
            tbBossClearMargin.Top = curY; tbBossFinishAllow.Top = curY; curY += 27;

            chkBossFinish.Top = curY; curY += 26;
            pnlOpBoss.Height = curY + 4;

            if (cbOp != null && cbOp.SelectedIndex == 8)
            {
                showLocalOrigin = isRect;
                if (lblLocalOrigin != null) lblLocalOrigin.Visible = showLocalOrigin;
                if (cbLocalOrigin != null) cbLocalOrigin.Visible = showLocalOrigin;
                RelayoutLeftPanel();
            }
        }

        private void BuildRightStandaloneArea()
        {
            pnlRightHost = new Panel();
            pnlRightHost.Dock = DockStyle.Fill;
            pnlRightHost.Padding = new Padding(8, 8, 10, 10);
            pnlRightHost.BackColor = Color.FromArgb(22, 26, 34);
            this.Controls.Add(pnlRightHost);
            pnlRightHost.BringToFront();

            splitMill = new SplitContainer();
            splitMill.Size = new Size(760, 580);
            splitMill.Dock = DockStyle.Fill;
            splitMill.Orientation = Orientation.Horizontal;
            splitMill.SplitterWidth = 6;
            splitMill.BackColor = Color.FromArgb(22, 26, 34);
            splitMill.SizeChanged += delegate {
                if (!millSplitterInit && splitMill.Height >= 320)
                {
                    millSplitterInit = true;
                    try { splitMill.SplitterDistance = Math.Max(150, Math.Min(300, (int)(splitMill.Height * 0.50))); } catch { }
                }
            };
            pnlRightHost.Controls.Add(splitMill);

            Panel pnlMillVisHeader = new Panel();
            pnlMillVisHeader.Dock = DockStyle.Top;
            pnlMillVisHeader.Height = 28;
            pnlMillVisHeader.BackColor = Color.FromArgb(26, 32, 44);
            pnlMillVisHeader.Padding = new Padding(8, 2, 4, 2);

            Label lblVisTitle = new Label();
            lblVisTitle.Text = "Траектория: синий=деталь | бирюзовый=рез | жёлтый=заход/рампа | пунктир=холостой";
            lblVisTitle.Dock = DockStyle.Fill;
            lblVisTitle.ForeColor = Color.FromArgb(175, 195, 222);
            lblVisTitle.Font = new Font("Segoe UI", 7.9F);
            lblVisTitle.TextAlign = ContentAlignment.MiddleLeft;
            lblVisTitle.AutoEllipsis = true;

            chkShowRest = new CheckBox();
            chkShowRest.Text = "Недорез";
            chkShowRest.Checked = true;
            chkShowRest.Dock = DockStyle.Right;
            chkShowRest.Width = 78;
            chkShowRest.ForeColor = Color.FromArgb(255, 145, 125);
            chkShowRest.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            chkShowRest.CheckedChanged += delegate { if (pnlToolpath != null) pnlToolpath.Invalidate(); };

            chkMill3D = new CheckBox();
            chkMill3D.Text = "3D вид (ЛКМ=вращ.)";
            chkMill3D.Checked = true;
            chkMill3D.Dock = DockStyle.Right;
            chkMill3D.Width = 152;
            chkMill3D.ForeColor = Color.FromArgb(140, 200, 255);
            chkMill3D.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            chkMill3D.CheckedChanged += delegate { if (pnlToolpath != null) pnlToolpath.Invalidate(); };

            Button btnMillResetView = new Button();
            btnMillResetView.Text = "1:1";
            btnMillResetView.Dock = DockStyle.Right;
            btnMillResetView.Width = 44;
            btnMillResetView.BackColor = Color.FromArgb(46, 56, 74);
            btnMillResetView.ForeColor = Color.White;
            btnMillResetView.FlatStyle = FlatStyle.Flat;
            btnMillResetView.FlatAppearance.BorderSize = 0;
            btnMillResetView.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            btnMillResetView.Click += delegate {
                millZoom = 1.0; millPanX = 0.0; millPanY = 0.0;
                millYaw = -0.65; millPitch = 0.62;
                pnlToolpath.Invalidate();
            };

            pnlMillVisHeader.Controls.Add(lblVisTitle);
            pnlMillVisHeader.Controls.Add(chkShowRest);
            pnlMillVisHeader.Controls.Add(chkMill3D);
            pnlMillVisHeader.Controls.Add(btnMillResetView);

            pnlToolpath = new BufferedPanel();
            pnlToolpath.Dock = DockStyle.Fill;
            pnlToolpath.BackColor = Color.FromArgb(16, 20, 27);
            pnlToolpath.BorderStyle = BorderStyle.FixedSingle;
            pnlToolpath.Paint += PnlToolpath_Paint;
            pnlToolpath.MouseEnter += delegate { if (!pnlToolpath.Focused && !(this.ActiveControl is TextBox)) pnlToolpath.Focus(); };
            pnlToolpath.MouseWheel += delegate(object s, MouseEventArgs me) {
                double factor = (me.Delta > 0) ? 1.15 : (1.0 / 1.15);
                millZoom *= factor;
                if (millZoom < 0.2) millZoom = 0.2;
                if (millZoom > 25.0) millZoom = 25.0;
                pnlToolpath.Invalidate();
            };
            pnlToolpath.MouseDown += delegate(object s, MouseEventArgs me) {
                if (!pnlToolpath.Focused) pnlToolpath.Focus();
                if (chkMill3D != null && chkMill3D.Checked && me.Button == MouseButtons.Left)
                {
                    isDraggingMill3D = true;
                    lastMillDragPt = me.Location;
                }
                else if (me.Button == MouseButtons.Right || me.Button == MouseButtons.Middle || ((chkMill3D == null || !chkMill3D.Checked) && me.Button == MouseButtons.Left))
                {
                    isPanningMill = true;
                    lastMillPanPt = me.Location;
                }
            };
            pnlToolpath.MouseMove += delegate(object s, MouseEventArgs me) {
                if (isDraggingMill3D)
                {
                    millYaw += (me.X - lastMillDragPt.X) * 0.01;
                    millPitch += (me.Y - lastMillDragPt.Y) * 0.01;
                    if (millPitch < -1.4) millPitch = -1.4;
                    if (millPitch > 1.4) millPitch = 1.4;
                    lastMillDragPt = me.Location;
                    pnlToolpath.Invalidate();
                }
                else if (isPanningMill)
                {
                    millPanX += (me.X - lastMillPanPt.X);
                    millPanY += (me.Y - lastMillPanPt.Y);
                    lastMillPanPt = me.Location;
                    pnlToolpath.Invalidate();
                }
            };
            pnlToolpath.MouseUp += delegate { isDraggingMill3D = false; isPanningMill = false; };
            pnlToolpath.MouseDoubleClick += delegate {
                millZoom = 1.0; millPanX = 0.0; millPanY = 0.0;
                millYaw = -0.65; millPitch = 0.62;
                pnlToolpath.Invalidate();
            };

            splitMill.Panel1.Controls.Add(pnlToolpath);
            splitMill.Panel1.Controls.Add(pnlMillVisHeader);

            TableLayoutPanel tlpActions = new TableLayoutPanel();
            tlpActions.Dock = DockStyle.Top;
            tlpActions.Height = 38;
            tlpActions.ColumnCount = 4;
            tlpActions.RowCount = 1;
            tlpActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            tlpActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 29F));
            tlpActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26F));
            tlpActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            tlpActions.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            tlpActions.Margin = new Padding(0);
            tlpActions.Padding = new Padding(0, 2, 0, 2);

            Button btnSave = MakeMillBtnDock("Сохранить .nc", Color.FromArgb(35, 134, 54));
            btnSave.Click += BtnMillSave_Click;
            Button btnOpenNc = MakeMillBtnDock("Открыть в NcStudio", Color.FromArgb(31, 92, 168));
            btnOpenNc.Click += BtnMillOpenNc_Click;
            Button btnRunDll = MakeMillBtnDock("► Выполнить (DLL)", Color.FromArgb(148, 86, 24));
            btnRunDll.Click += BtnMillRunDll_Click;
            Button btnCopy = MakeMillBtnDock("Копировать", Color.FromArgb(52, 60, 76));
            btnCopy.Margin = new Padding(0, 2, 0, 2);
            btnCopy.Click += delegate {
                try { Clipboard.SetText(tbMillCode.Text); lblMillStatus.Text = "G-код скопирован в буфер"; } catch { }
            };

            tlpActions.Controls.Add(btnSave, 0, 0);
            tlpActions.Controls.Add(btnOpenNc, 1, 0);
            tlpActions.Controls.Add(btnRunDll, 2, 0);
            tlpActions.Controls.Add(btnCopy, 3, 0);

            TableLayoutPanel tlpStatus = new TableLayoutPanel();
            tlpStatus.Dock = DockStyle.Top;
            tlpStatus.Height = 22;
            tlpStatus.ColumnCount = 2;
            tlpStatus.RowCount = 1;
            tlpStatus.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54F));
            tlpStatus.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46F));
            tlpStatus.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            tlpStatus.Margin = new Padding(0);
            tlpStatus.Padding = new Padding(0, 1, 0, 1);

            lblMillStatus = new Label();
            lblMillStatus.Dock = DockStyle.Fill;
            lblMillStatus.ForeColor = Color.FromArgb(126, 231, 135);
            lblMillStatus.Text = "Готово";
            lblMillStatus.TextAlign = ContentAlignment.MiddleLeft;
            lblMillStatus.AutoEllipsis = true;

            lblCodeStats = new Label();
            lblCodeStats.Dock = DockStyle.Fill;
            lblCodeStats.ForeColor = Color.FromArgb(165, 188, 220);
            lblCodeStats.Font = new Font("Consolas", 8.0F);
            lblCodeStats.TextAlign = ContentAlignment.MiddleRight;
            lblCodeStats.AutoEllipsis = true;

            tlpStatus.Controls.Add(lblMillStatus, 0, 0);
            tlpStatus.Controls.Add(lblCodeStats, 1, 0);

            tbMillCode = new TextBox();
            tbMillCode.Dock = DockStyle.Fill;
            tbMillCode.Multiline = true;
            tbMillCode.ReadOnly = true;
            tbMillCode.WordWrap = false;
            tbMillCode.ScrollBars = ScrollBars.Both;
            tbMillCode.Font = new Font("Consolas", 8.8F);
            tbMillCode.BackColor = Color.FromArgb(17, 20, 26);
            tbMillCode.ForeColor = Color.FromArgb(166, 227, 161);

            splitMill.Panel2.Controls.Add(tbMillCode);
            splitMill.Panel2.Controls.Add(tlpStatus);
            splitMill.Panel2.Controls.Add(tlpActions);
        }

        private void BtnEditContourPoints_Click(object sender, EventArgs e)
        {
            SyncControlsToModel();
            using (ContourPointsDialog dlg = new ContourPointsDialog(main, boundOperation.Contour, boundWorkpiece))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.ResultPath != null)
                {
                    boundOperation.Contour = dlg.ResultPath.Clone();
                    suppressMillRegen = true;
                    if (chkContourClosed != null) chkContourClosed.Checked = boundOperation.Contour.Closed;
                    UpdateContourInfoLabel(boundOperation);
                    suppressMillRegen = false;
                    RegenerateMillCode();
                }
            }
        }

        private void BtnImportContourDxf_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Filter = "AutoCAD ASCII DXF (*.dxf)|*.dxf|Все файлы (*.*)|*.*";
                if (main != null) ofd.InitialDirectory = main.GetAppDir();
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                bool shift = (MessageBox.Show("Сдвинуть контур DXF к локальному нулю (0,0)?\r\n«Да» — выровнять левый нижний угол в (0,0).\r\n«Нет» — сохранить исходные координаты DXF.",
                    "Импорт DXF", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes);
                DxfImportResult res = DxfImporter.ParseFile(ofd.FileName, shift);
                if (!res.Success || res.Contours.Count == 0)
                {
                    MessageBox.Show(res.ErrorMessage, "Импорт DXF", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                ContourPath chosen = res.Contours[0];
                if (res.Contours.Count > 1)
                {
                    double bestScore = -1.0;
                    for (int i = 0; i < res.Contours.Count; i++)
                    {
                        double sc = Math.Abs(res.Contours[i].ComputeSignedArea2()) + res.Contours[i].Vertices.Count;
                        if (sc > bestScore) { bestScore = sc; chosen = res.Contours[i]; }
                    }
                }
                boundOperation.Contour = chosen.Clone();
                suppressMillRegen = true;
                if (chkContourClosed != null) chkContourClosed.Checked = boundOperation.Contour.Closed;
                UpdateContourInfoLabel(boundOperation);
                suppressMillRegen = false;
                RegenerateMillCode();
            }
        }

        private void BtnImportContourKmm_Click(object sender, EventArgs e)
        {
            if (main == null) return;
            List<ScanPoint> pts = main.GetLastScanPoints();
            List<MeasuredFeature> feats = main.GetLastFeatures();
            if (pts == null || pts.Count < 2)
            {
                MessageBox.Show("В разделе КИМ нет снятых точек контура (минимум 2 точки).", "Из обмера КИМ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            int targetFeatId = -1;
            for (int i = feats.Count - 1; i >= 0; i--)
            {
                if (feats[i].Kind == 3 && feats[i].Valid) { targetFeatId = feats[i].Id; break; }
            }
            ContourPath cp = new ContourPath();
            cp.Name = "Контур КИМ";
            cp.Closed = true;
            for (int i = 0; i < pts.Count; i++)
            {
                if (pts[i].DirTag == "Z-") continue;
                if (targetFeatId < 0 || pts[i].FeatureId == targetFeatId)
                {
                    double lx, ly;
                    double dx = pts[i].X - boundWorkpiece.BaseX;
                    double dy = pts[i].Y - boundWorkpiece.BaseY;
                    if (boundWorkpiece.ApplyRotation && Math.Abs(boundWorkpiece.AngleDeg) > 1e-4)
                    {
                        double rad = -boundWorkpiece.AngleDeg * Math.PI / 180.0;
                        lx = dx * Math.Cos(rad) - dy * Math.Sin(rad);
                        ly = dx * Math.Sin(rad) + dy * Math.Cos(rad);
                    }
                    else { lx = dx; ly = dy; }
                    cp.Vertices.Add(new ContourVertex(lx, ly, 0.0));
                }
            }
            cp.StripDuplicateVertices(1e-4);
            if (cp.Vertices.Count < 2)
            {
                MessageBox.Show("Не найдено XY точек контура в замере КИМ.", "Из обмера КИМ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            boundOperation.Contour = cp;
            suppressMillRegen = true;
            if (chkContourClosed != null) chkContourClosed.Checked = cp.Closed;
            UpdateContourInfoLabel(boundOperation);
            suppressMillRegen = false;
            RegenerateMillCode();
        }

        public void GrabDroToWorkpiece()
        {
            double dx, dy, dz;
            if (main != null && main.TryGetLiveDro(out dx, out dy, out dz))
            {
                suppressMillRegen = true;
                boundWorkpiece.BaseX = dx;
                boundWorkpiece.BaseY = dy;
                boundWorkpiece.ZTop = dz;
                if (tbBaseX != null) tbBaseX.Text = dx.ToString("0.000", CultureInfo.InvariantCulture);
                if (tbBaseY != null) tbBaseY.Text = dy.ToString("0.000", CultureInfo.InvariantCulture);
                if (tbBaseZ != null) tbBaseZ.Text = dz.ToString("0.000", CultureInfo.InvariantCulture);
                suppressMillRegen = false;
                RegenerateMillCode();
            }
            else
            {
                MessageBox.Show("DLL-мост не подключён — не удалось прочитать координаты DRO.", "Взять DRO", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        public void ResetWorkpieceBaseZero()
        {
            suppressMillRegen = true;
            boundWorkpiece.BaseX = 0.0;
            boundWorkpiece.BaseY = 0.0;
            boundWorkpiece.ZTop = 0.0;
            if (tbBaseX != null) tbBaseX.Text = "0.000";
            if (tbBaseY != null) tbBaseY.Text = "0.000";
            if (tbBaseZ != null) tbBaseZ.Text = "0.000";
            suppressMillRegen = false;
            RegenerateMillCode();
        }

        public void RefreshSourcesQuiet()
        {
            cachedFeatures = main.GetLastFeatures();
            if (clbCmmTargets != null && cbOp != null && cbChGeom != null && cbOp.SelectedIndex == 0 && cbChGeom.SelectedIndex == 6)
            {
                RefreshCmmTargetsList(true);
            }
        }

        private void RefreshMeasuredSources(int selectFeatureId)
        {
            cachedFeatures = main.GetLastFeatures();
            selectedContourFeatureId = selectFeatureId;
        }

        private MeasuredFeature GetSelectedSourceFeature()
        {
            if (selectedContourFeatureId < 0) return null;
            for (int i = 0; i < cachedFeatures.Count; i++)
                if (cachedFeatures[i].Id == selectedContourFeatureId) return cachedFeatures[i];
            return null;
        }

        private void UpdateQuickProbeHint()
        {
            if (lblProbeHint == null || cbOp == null || cbChGeom == null) return;
            int op = cbOp.SelectedIndex;
            int g = cbChGeom.SelectedIndex;
            if (op == 2) lblProbeHint.Text = "4 касания внутри → центр X/Y и Ø отверстия";
            else if (op == 3) lblProbeHint.Text = "4 касания внутри → центр X/Y и карман X×Y";
            else if (op == 1) lblProbeHint.Text = "Z- + 4 стенки снаружи → X, Y, Z и Wx×Wy";
            else if (op == 0 && g == 0) lblProbeHint.Text = "Z- + 4 стенки снаружи → X, Y, Z и Wx×Wy";
            else if (op == 0 && g == 1) lblProbeHint.Text = "4 касания внутри → центр X/Y и размер X×Y";
            else if (op == 0 && g == 2) lblProbeHint.Text = "4 касания внутри → центр X/Y и Ø отверстия";
            else if (op == 0 && g == 3) lblProbeHint.Text = "Z- + 4 стенки снаружи → X, Y, Z и Ø";
            else if (op == 0 && g == 4) lblProbeHint.Text = "Z- + кромка (2 касания) → Z=0 и край";
            else if (op == 0 && g == 5) lblProbeHint.Text = "Контур берётся из вкладки «КИМ / Обмер»";
            else if (op == 0 && g == 6) lblProbeHint.Text = "Берутся отмеченные элементы из КИМ";
            else lblProbeHint.Text = "Касание Z- → запишет высоту Z верха";
        }

        private void SetQuickProbeButtonRunning(bool running)
        {
            if (btnQuickProbe == null) return;
            if (running)
            {
                btnQuickProbe.Text = "■ СТОП ЗАМЕРА";
                btnQuickProbe.BackColor = Color.FromArgb(200, 38, 38);
                btnQuickProbe.Enabled = true;
            }
            else
            {
                btnQuickProbe.Text = "► Замер щупом";
                btnQuickProbe.BackColor = Color.FromArgb(35, 134, 54);
                btnQuickProbe.Enabled = true;
            }
        }

        private bool RunMillPipeWaitIdle(string gcode, bool autoSimPulse, bool isZProbe, out string errMsg)
        {
            errMsg = "";
            if (millStopRequested) { errMsg = "Остановлено пользователем"; return false; }
            string escaped = gcode.Replace("\\", "\\\\").Replace("\r\n", "\\n").Replace("\n", "\\n");
            string resp = null;
            for (int r = 0; r < 8; r++)
            {
                if (millStopRequested) { errMsg = "Остановлено пользователем"; return false; }
                resp = main.SendPipe("RUN " + escaped);
                if (resp != null && resp.StartsWith("OK")) break;
                if (resp != null && (resp.Contains("ERR BUSY") || resp.Contains("PARSE=0") || resp.Contains("RUN_FAIL (0)")))
                {
                    Thread.Sleep(200);
                    continue;
                }
                Thread.Sleep(150);
            }
            if (resp == null || !resp.StartsWith("OK"))
            {
                errMsg = "Ошибка RUN: " + main.ExplainRunError(resp);
                return false;
            }
            if (autoSimPulse)
            {
                int port = main.GetProbePort();
                int hit = main.GetHitLogicValue();
                int count = main.IsDoubleTouchEnabled() ? 2 : 1;
                int gap = main.GetAutoSimGapMs(isZProbe);
                Thread thSim = new Thread(delegate() {
                    Thread.Sleep(550);
                    if (!millStopRequested)
                        main.SendPipe("SIMPULSE " + port + " " + hit + " 300 " + count + " " + gap);
                });
                thSim.IsBackground = true;
                thSim.Start();
            }
            Thread.Sleep(250);
            for (int i = 0; i < 600; i++)
            {
                if (millStopRequested) { errMsg = "Остановлено пользователем"; return false; }
                string ping = main.SendPipe("PING");
                if (ping != null && ping.Contains("IDLE=1"))
                {
                    Thread.Sleep(150);
                    return true;
                }
                Thread.Sleep(150);
            }
            errMsg = "Таймаут ожидания IDLE=1";
            return false;
        }

        private void BtnQuickProbe_Click(object sender, EventArgs e)
        {
            if (isMillProbing)
            {
                millStopRequested = true;
                main.TriggerEmergencyStopAll();
                return;
            }
            string ping = main.SendPipe("PING");
            if (ping == null || !ping.StartsWith("OK PONG"))
            {
                MessageBox.Show("DLL-мост не подключен. Нажмите «Подкл. DLL» в главном окне.", "Замер щупом", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!ping.Contains("IDLE=1"))
            {
                MessageBox.Show("Станок сейчас занят.", "Занято", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            double startX, startY, startZ;
            if (!main.TryReadWorkCoords(out startX, out startY, out startZ))
            {
                MessageBox.Show("Не удалось прочитать стартовые координаты.", "Замер щупом", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            int op = cbOp.SelectedIndex;
            int gIdx = cbChGeom.SelectedIndex;
            bool autoSim = (main.IsAutoSimTouchEnabled() && ping.Contains("SIMVER=1"));
            bool doInternal4 = (op == 2) || (op == 3) || (op == 0 && (gIdx == 1 || gIdx == 2));

            MainForm.ProbeParams pp = main.CaptureProbeParams();
            double rBall = pp.BallD * 0.5;
            double xyFeed = pp.MoveXY;
            double zFeedCap = pp.MoveZ;
            bool useCornerInt = ((op == 0 && gIdx == 1) || op == 3) && (cbLocalOrigin.SelectedIndex == 1);
            bool useCornerExt = (op == 1 || (op == 0 && gIdx == 0)) && (cbLocalOrigin.SelectedIndex == 1);
            main.SetProbeFeeds(ParseM(tbMillProbeF, main.GetXYProbeFast()), ParseM(tbMillProbeZF, main.GetZProbeFast()));
            pp = main.CaptureProbeParams();

            if (doInternal4)
            {
                string what = (op == 2 || gIdx == 2) ? "отверстия (центр + Ø)" : "кармана (центр + X×Y)";
                if (MessageBox.Show(
                    "Замерить 4 точками внутри " + what + "?\r\n" +
                    (autoSim ? "[РЕЖИМ СИМУЛЯЦИИ: авто-тык ВКЛ]\r\n" : "") +
                    "Убедитесь, что щуп стоит ВНУТРИ на рабочей высоте Z!",
                    "Замер щупом", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;

                isMillProbing = true;
                millStopRequested = false;
                millProbePoints.Clear();
                if (pnlToolpath != null) pnlToolpath.Invalidate();
                SetQuickProbeButtonRunning(true);
                Thread th = new Thread(delegate() {
                    try
                    {
                        string[] axes = new string[] { "X", "X", "Y", "Y" };
                        int[] dirs = new int[] { -1, 1, -1, 1 };
                        double[] vals = new double[4];
                        List<ScanPoint> rawBallPts = new List<ScanPoint>();
                        double refX = startX;
                        for (int k = 0; k < 4; k++)
                        {
                            if (millStopRequested) return;
                            string dTag = axes[k] + (dirs[k] > 0 ? "+" : "-");
                            SafeBeginInvoke(delegate {
                                if (lblProbeHint != null) { lblProbeHint.Text = (k + 1) + "/4 ПОИСК " + dTag + " (жду датчик!)"; lblProbeHint.ForeColor = Color.FromArgb(255, 215, 110); }
                            });
                            string gTouch = main.BuildSingleTouchAxisCode(pp, axes[k], dirs[k]);
                            string err;
                            if (!RunMillPipeWaitIdle(gTouch, autoSim, false, out err)) return;
                            double wx, wy, wz;
                            if (!main.TryReadWorkCoords(out wx, out wy, out wz)) return;
                            rawBallPts.Add(new ScanPoint(dTag, wx, wy, wz, 0, dTag, 0.0));
                            double px = wx, py = wy;
                            if (axes[k] == "X") { px = wx + dirs[k] * rBall; vals[k] = px; }
                            else { py = wy + dirs[k] * rBall; vals[k] = py; }
                            if (k == 1) refX = (vals[0] + vals[1]) * 0.5;
                            string pTag = dTag;
                            double capX = px, capY = py, capZ = wz;
                            SafeBeginInvoke(delegate {
                                millProbePoints.Add(new ScanPoint(pTag, capX, capY, capZ, 0, pTag, rBall));
                                if (pnlToolpath != null) pnlToolpath.Invalidate();
                            });
                            if (k < 3)
                            {
                                string gRet = string.Format(CultureInfo.InvariantCulture,
                                    "G90 G01 X{0:0.000} Y{1:0.000} F{2:0}\r\nM30\r\n", refX, startY, xyFeed);
                                string rErr;
                                if (!RunMillPipeWaitIdle(gRet, false, false, out rErr)) return;
                            }
                        }
                        if (millStopRequested) return;
                        double xMin = Math.Min(vals[0], vals[1]), xMax = Math.Max(vals[0], vals[1]);
                        double yMin = Math.Min(vals[2], vals[3]), yMax = Math.Max(vals[2], vals[3]);
                        double cx = (xMin + xMax) * 0.5, cy = (yMin + yMax) * 0.5;
                        double wxSize = Math.Abs(xMax - xMin), wySize = Math.Abs(yMax - yMin);
                        bool isRectInt = !(op == 2 || gIdx == 2);
                        if (isRectInt && chkApplyAngle != null && chkApplyAngle.Checked)
                        {
                            double angA = ParseM(tbPartAngle, 0.0);
                            if (Math.Abs(angA) > 0.05 && Math.Abs(angA) < 40.0)
                            {
                                double cA = Math.Cos(angA * Math.PI / 180.0);
                                wxSize *= cA; wySize *= cA;
                            }
                        }
                        double dAvg = (wxSize + wySize) * 0.5;
                        if (!isRectInt && rawBallPts.Count == 4)
                        {
                            double fcx, fcy, fdiam, ferr;
                            if (MeasuredFeature.FitCircle2D(rawBallPts, out fcx, out fcy, out fdiam, out ferr))
                            {
                                cx = fcx;
                                cy = fcy;
                                dAvg = fdiam + 2.0 * rBall;
                            }
                        }
                        double origX = useCornerInt ? xMin : cx;
                        double origY = useCornerInt ? yMin : cy;

                        string gHome = string.Format(CultureInfo.InvariantCulture,
                            "G90 G01 X{0:0.000} Y{1:0.000} F{2:0}\r\nM30\r\n", origX, origY, xyFeed);
                        string hErr;
                        RunMillPipeWaitIdle(gHome, false, false, out hErr);
                        if (millStopRequested) return;

                        string zErr;
                        bool zeroed = main.SetWorkZeroAt(3, origX, origY, 0, out zErr);
                        double showX = zeroed ? 0.0 : origX;
                        double showY = zeroed ? 0.0 : origY;

                        SafeBeginInvoke(delegate {
                            if (zeroed)
                            {
                                for (int i = 0; i < millProbePoints.Count; i++)
                                {
                                    millProbePoints[i].X -= origX;
                                    millProbePoints[i].Y -= origY;
                                }
                            }
                            suppressMillRegen = true;
                            tbBaseX.Text = showX.ToString("0.000", CultureInfo.InvariantCulture);
                            tbBaseY.Text = showY.ToString("0.000", CultureInfo.InvariantCulture);
                            tbBoreHoleD.Text = dAvg.ToString("0.000", CultureInfo.InvariantCulture);
                            tbChDimX.Text = (op == 2 || gIdx == 2) ? dAvg.ToString("0.000", CultureInfo.InvariantCulture) : wxSize.ToString("0.000", CultureInfo.InvariantCulture);
                            tbChDimY.Text = wySize.ToString("0.000", CultureInfo.InvariantCulture);
                            tbFaceX.Text = wxSize.ToString("0.000", CultureInfo.InvariantCulture);
                            tbFaceY.Text = wySize.ToString("0.000", CultureInfo.InvariantCulture);
                            tbPocketX.Text = wxSize.ToString("0.000", CultureInfo.InvariantCulture);
                            tbPocketY.Text = wySize.ToString("0.000", CultureInfo.InvariantCulture);
                            suppressMillRegen = false;
                            RegenerateMillCode();
                            if (lblProbeHint != null)
                            {
                                lblProbeHint.ForeColor = Color.FromArgb(126, 231, 135);
                                lblProbeHint.Text = (op == 2 || gIdx == 2)
                                    ? string.Format(CultureInfo.InvariantCulture, "Готово: Ø{0:0.00}", dAvg)
                                    : string.Format(CultureInfo.InvariantCulture, "Готово: {0:0.00}×{1:0.00}", wxSize, wySize);
                            }
                        });
                    }
                    finally
                    {
                        SafeBeginInvoke(delegate {
                            isMillProbing = false; millStopRequested = false;
                            SetQuickProbeButtonRunning(false);
                            if (pnlToolpath != null) pnlToolpath.Invalidate();
                        });
                    }
                });
                th.IsBackground = true;
                th.Start();
            }
            else if ((op == 0 && (gIdx == 0 || gIdx == 3)) || op == 1)
            {
                double approxX = (op == 1) ? Math.Max(10.0, Math.Abs(ParseM(tbFaceX, 60.0))) : Math.Max(10.0, Math.Abs(ParseM(tbChDimX, 60.0)));
                double approxY = (op == 1) ? Math.Max(10.0, Math.Abs(ParseM(tbFaceY, 60.0))) : ((gIdx == 3) ? approxX : Math.Max(10.0, Math.Abs(ParseM(tbChDimY, 60.0))));
                double margin = 10.0, safeUp = 5.0, zDrop = 3.0;
                double zFeed = main.GetZMoveFeed();

                if (MessageBox.Show(string.Format(CultureInfo.InvariantCulture,
                    "Полный наружный обмер (Z + 4 стенки X/Y)?\r\nЩуп должен быть НАД ЦЕНТРОМ детали.\r\nГабарит {0:0.#}×{1:0.#} + запас {2:0.#} мм",
                    approxX, approxY, margin),
                    "Наружный обмер 5 точек", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;

                isMillProbing = true; millStopRequested = false;
                millProbePoints.Clear();
                if (pnlToolpath != null) pnlToolpath.Invalidate();
                SetQuickProbeButtonRunning(true);
                Thread th = new Thread(delegate() {
                    try
                    {
                        string err;
                        if (!RunMillPipeWaitIdle(main.BuildSingleTouchZCode(startX, startY, false), autoSim, true, out err)) return;
                        if (millStopRequested) return;
                        double wx, wy, zTop;
                        if (!main.TryReadWorkCoords(out wx, out wy, out zTop)) return;
                        SafeBeginInvoke(delegate { millProbePoints.Add(new ScanPoint("Z-", wx, wy, zTop, 0, "Z-")); });

                        double zSafe = zTop + safeUp, zProbe = zTop - zDrop;
                        double xMin = startX - approxX * 0.5, xMax = startX + approxX * 0.5;
                        double yMin = startY - approxY * 0.5, yMax = startY + approxY * 0.5;
                        string[] sAxes = new string[] { "X", "X", "Y", "Y" };
                        int[] sDirs = new int[] { 1, -1, 1, -1 };
                        string[] sTags = new string[] { "X-", "X+", "Y-", "Y+" };

                        for (int k = 0; k < 4; k++)
                        {
                            if (millStopRequested) return;
                            double tx = (k == 0) ? (startX - approxX * 0.5 - margin) : (k == 1) ? (startX + approxX * 0.5 + margin) : ((xMin + xMax) * 0.5);
                            double ty = (k == 2) ? (startY - approxY * 0.5 - margin) : (k == 3) ? (startY + approxY * 0.5 + margin) : startY;
                            string gMove = string.Format(CultureInfo.InvariantCulture,
                                "G90\r\nG01 Z{0:0.000} F{1:0}\r\nG01 X{2:0.000} Y{3:0.000} F{4:0}\r\nG01 Z{5:0.000} F{1:0}\r\nM30\r\n",
                                zSafe, zFeed, tx, ty, xyFeed, zProbe);
                            if (!RunMillPipeWaitIdle(gMove, false, false, out err) || millStopRequested) return;
                            if (!RunMillPipeWaitIdle(main.BuildSingleTouchAxisCode(sAxes[k], sDirs[k]), autoSim, false, out err) || millStopRequested) return;
                            double curZ;
                            if (main.TryReadWorkCoords(out wx, out wy, out curZ))
                            {
                                double px = wx, py = wy;
                                if (k == 0) { px = wx + rBall; xMin = px; }
                                else if (k == 1) { px = wx - rBall; xMax = px; }
                                else if (k == 2) { py = wy + rBall; yMin = py; }
                                else if (k == 3) { py = wy - rBall; yMax = py; }
                                string pTag = sTags[k];
                                double capX = px, capY = py, capZ = curZ;
                                SafeBeginInvoke(delegate { millProbePoints.Add(new ScanPoint(pTag, capX, capY, capZ, 0, pTag)); });
                            }
                            string gUp = string.Format(CultureInfo.InvariantCulture, "G90\r\nG01 Z{0:0.000} F{1:0}\r\nM30\r\n", zSafe, zFeedCap);
                            RunMillPipeWaitIdle(gUp, false, false, out err);
                        }

                        double cx = (xMin + xMax) * 0.5, cy = (yMin + yMax) * 0.5;
                        double wxSize = Math.Abs(xMax - xMin), wySize = Math.Abs(yMax - yMin);
                        bool isRectExt = !(op == 0 && gIdx == 3);
                        if (isRectExt && chkApplyAngle != null && chkApplyAngle.Checked)
                        {
                            double angA = ParseM(tbPartAngle, 0.0);
                            if (Math.Abs(angA) > 0.05 && Math.Abs(angA) < 40.0)
                            {
                                double cA = Math.Cos(angA * Math.PI / 180.0);
                                wxSize *= cA; wySize *= cA;
                            }
                        }
                        double dAvg = (wxSize + wySize) * 0.5;
                        double origX = useCornerExt ? xMin : cx;
                        double origY = useCornerExt ? yMin : cy;
                        string gHome = string.Format(CultureInfo.InvariantCulture, "G90\r\nG01 X{0:0.000} Y{1:0.000} F{2:0}\r\nM30\r\n", origX, origY, xyFeed);
                        RunMillPipeWaitIdle(gHome, false, false, out err);
                        if (millStopRequested) return;

                        string zErr;
                        bool zeroed = main.SetWorkZeroAt(7, origX, origY, zTop, out zErr);
                        double showX = zeroed ? 0.0 : origX, showY = zeroed ? 0.0 : origY, showZ = zeroed ? 0.0 : zTop;

                        SafeBeginInvoke(delegate {
                            if (zeroed)
                            {
                                for (int i = 0; i < millProbePoints.Count; i++)
                                {
                                    millProbePoints[i].X -= origX;
                                    millProbePoints[i].Y -= origY;
                                    millProbePoints[i].Z -= zTop;
                                }
                            }
                            suppressMillRegen = true;
                            tbBaseX.Text = showX.ToString("0.000", CultureInfo.InvariantCulture);
                            tbBaseY.Text = showY.ToString("0.000", CultureInfo.InvariantCulture);
                            tbBaseZ.Text = showZ.ToString("0.000", CultureInfo.InvariantCulture);
                            tbFaceX.Text = wxSize.ToString("0.000", CultureInfo.InvariantCulture);
                            tbFaceY.Text = wySize.ToString("0.000", CultureInfo.InvariantCulture);
                            tbPocketX.Text = wxSize.ToString("0.000", CultureInfo.InvariantCulture);
                            tbPocketY.Text = wySize.ToString("0.000", CultureInfo.InvariantCulture);
                            tbBoreHoleD.Text = dAvg.ToString("0.000", CultureInfo.InvariantCulture);
                            tbChDimX.Text = (gIdx == 3) ? dAvg.ToString("0.000", CultureInfo.InvariantCulture) : wxSize.ToString("0.000", CultureInfo.InvariantCulture);
                            tbChDimY.Text = wySize.ToString("0.000", CultureInfo.InvariantCulture);
                            suppressMillRegen = false;
                            RegenerateMillCode();
                        });
                    }
                    finally
                    {
                        SafeBeginInvoke(delegate {
                            isMillProbing = false; millStopRequested = false;
                            SetQuickProbeButtonRunning(false);
                            if (pnlToolpath != null) pnlToolpath.Invalidate();
                        });
                    }
                });
                th.IsBackground = true;
                th.Start();
            }
            else
            {
                if (MessageBox.Show("Замерить высоту Z верха детали (касание Z-)?", "Замер Z", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
                isMillProbing = true; millStopRequested = false;
                SetQuickProbeButtonRunning(true);
                Thread th = new Thread(delegate() {
                    try
                    {
                        string err;
                        if (!RunMillPipeWaitIdle(main.BuildSingleTouchZCode(startX, startY, false), autoSim, true, out err) || millStopRequested) return;
                        double wx, wy, wz;
                        if (main.TryReadWorkCoords(out wx, out wy, out wz))
                        {
                            string zErr;
                            bool zeroed = main.SetWorkZeroAt(4, 0, 0, wz, out zErr);
                            double showZ = zeroed ? 0.0 : wz;
                            SafeBeginInvoke(delegate {
                                millProbePoints.Clear();
                                millProbePoints.Add(new ScanPoint("Z-", wx, wy, showZ, 0, "Z-"));
                                suppressMillRegen = true;
                                tbBaseZ.Text = showZ.ToString("0.000", CultureInfo.InvariantCulture);
                                suppressMillRegen = false;
                                RegenerateMillCode();
                            });
                        }
                    }
                    finally
                    {
                        SafeBeginInvoke(delegate { isMillProbing = false; millStopRequested = false; SetQuickProbeButtonRunning(false); });
                    }
                });
                th.IsBackground = true;
                th.Start();
            }
        }

        public static double ComputeEdgeAngleDeg(int edgeIdx, double x1, double y1, double x2, double y2)
        {
            double dx = x2 - x1;
            double dy = y2 - y1;
            if (edgeIdx == 0 || edgeIdx == 1)
                return Math.Atan2(dy, dx) * 180.0 / Math.PI;
            return Math.Atan2(-dx, dy) * 180.0 / Math.PI;
        }

        public void ApplyProbedPartAngle(double angleDeg, bool enableRotation)
        {
            if (this.InvokeRequired)
            {
                SafeBeginInvoke(delegate { ApplyProbedPartAngle(angleDeg, enableRotation); });
                return;
            }
            suppressMillRegen = true;
            if (boundWorkpiece != null)
            {
                boundWorkpiece.AngleDeg = angleDeg;
                boundWorkpiece.ApplyRotation = enableRotation;
            }
            if (tbPartAngle != null)
                tbPartAngle.Text = angleDeg.ToString("0.000", CultureInfo.InvariantCulture);
            if (chkApplyAngle != null)
                chkApplyAngle.Checked = enableRotation;
            suppressMillRegen = false;
            RegenerateMillCode();
            if (lblProbeHint != null)
            {
                lblProbeHint.ForeColor = Color.FromArgb(126, 231, 135);
                lblProbeHint.Text = string.Format(CultureInfo.InvariantCulture,
                    "Угол детали: ∠ = {0:+0.000;-0.000;0.000}° ({1})",
                    angleDeg, enableRotation ? "поворот ВКЛ" : "поворот ВЫКЛ");
            }
        }

        public void ProbeAngleInteractive(IWin32Window dialogOwner, Action<double, bool> onAngleMeasured)
        {
            if (isMillProbing)
            {
                millStopRequested = true;
                main.TriggerEmergencyStopAll();
                return;
            }

            Form dlg = new Form();
            dlg.Text = "Замер угла поворота детали (2 касания)";
            dlg.Size = new Size(380, 215);
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.MaximizeBox = false;
            dlg.MinimizeBox = false;
            dlg.StartPosition = FormStartPosition.CenterParent;
            dlg.BackColor = Color.FromArgb(22, 26, 34);
            dlg.ForeColor = Color.FromArgb(228, 236, 248);
            dlg.Font = new Font("Segoe UI", 8.4F);

            Label lEdge = new Label();
            lEdge.Text = "Грань для замера (встаньте щупом перед кромкой):";
            lEdge.Location = new Point(12, 12);
            lEdge.Size = new Size(346, 18);
            lEdge.ForeColor = Color.FromArgb(170, 200, 235);

            ComboBox cbEdge = new ComboBox();
            cbEdge.DropDownStyle = ComboBoxStyle.DropDownList;
            cbEdge.Location = new Point(12, 32);
            cbEdge.Size = new Size(342, 23);
            cbEdge.BackColor = Color.FromArgb(30, 35, 46);
            cbEdge.ForeColor = Color.White;
            cbEdge.Items.AddRange(new object[] {
                "Передняя грань (касание Y+, шаг X+)",
                "Задняя грань (касание Y-, шаг X+)",
                "Левая грань (касание X+, шаг Y+)",
                "Правая грань (касание X-, шаг Y+)"
            });
            cbEdge.SelectedIndex = 0;

            Label lStep = new Label();
            lStep.Text = "Шаг вдоль грани (мм):";
            lStep.Location = new Point(12, 69);
            lStep.Size = new Size(148, 18);
            TextBox tbStep = MakeTb("50.0", 162, 66, 62);

            Label lRet = new Label();
            lRet.Text = "Отвод (мм):";
            lRet.Location = new Point(232, 69);
            lRet.Size = new Size(68, 18);
            TextBox tbRet = MakeTb("5.0", 302, 66, 52);

            Label lNote = new Label();
            lNote.Text = "1) Касание 1  →  2) Отвод + шаг  →  3) Касание 2  →  расчёт ∠";
            lNote.Location = new Point(12, 98);
            lNote.Size = new Size(346, 18);
            lNote.ForeColor = Color.FromArgb(165, 200, 235);
            lNote.Font = new Font("Segoe UI", 7.8F);

            Button bStart = new Button();
            bStart.Text = "► Замерить угол (2т.)";
            bStart.Location = new Point(108, 128);
            bStart.Size = new Size(164, 30);
            bStart.BackColor = Color.FromArgb(34, 120, 74);
            bStart.ForeColor = Color.White;
            bStart.FlatStyle = FlatStyle.Flat;
            bStart.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
            bStart.DialogResult = DialogResult.OK;

            Button bCancel = new Button();
            bCancel.Text = "Отмена";
            bCancel.Location = new Point(280, 128);
            bCancel.Size = new Size(74, 30);
            bCancel.BackColor = Color.FromArgb(52, 58, 72);
            bCancel.ForeColor = Color.White;
            bCancel.FlatStyle = FlatStyle.Flat;
            bCancel.DialogResult = DialogResult.Cancel;

            dlg.Controls.AddRange(new Control[] { lEdge, cbEdge, lStep, tbStep, lRet, tbRet, lNote, bStart, bCancel });
            dlg.AcceptButton = bStart;
            dlg.CancelButton = bCancel;

            if (dlg.ShowDialog(dialogOwner ?? this) != DialogResult.OK) return;

            int edgeIdx = cbEdge.SelectedIndex;
            double stepDist = Math.Max(2.0, ParseM(tbStep, 50.0));
            double retractDist = Math.Max(0.5, ParseM(tbRet, 5.0));

            string ping = main.SendPipe("PING");
            if (!ping.StartsWith("OK PONG") || !ping.Contains("KERNEL=1"))
            {
                MessageBox.Show("Нет связи с NcStudio (DLL-мост не подключён).", "Замер угла", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            bool autoSim = (main.IsAutoSimTouchEnabled() && ping.Contains("SIMVER=1"));
            main.SetProbeFeeds(ParseM(tbMillProbeF, main.GetXYProbeFast()), ParseM(tbMillProbeZF, main.GetZProbeFast()));
            MainForm.ProbeParams pp = main.CaptureProbeParams();
            double xyFeed = pp.MoveXY;

            string pAxis = (edgeIdx == 0 || edgeIdx == 1) ? "Y" : "X";
            int pDir = (edgeIdx == 0 || edgeIdx == 2) ? 1 : -1;
            string sAxis = (edgeIdx == 0 || edgeIdx == 1) ? "X" : "Y";

            isMillProbing = true;
            millStopRequested = false;
            millProbePoints.Clear();
            if (pnlToolpath != null) pnlToolpath.Invalidate();
            SetQuickProbeButtonRunning(true);

            Thread th = new Thread(delegate() {
                try
                {
                    string err;
                    if (!RunMillPipeWaitIdle(main.BuildSingleTouchAxisCode(pp, pAxis, pDir), autoSim, false, out err)) return;
                    double x1, y1, z1;
                    if (!main.TryGetLiveDro(out x1, out y1, out z1)) return;
                    SafeBeginInvoke(delegate { millProbePoints.Add(new ScanPoint("∠1", x1, y1, z1, 0, "∠1")); });

                    string gMove = string.Format(CultureInfo.InvariantCulture,
                        "G91\r\nG01 {0}{1:0.000} F{2:0}\r\nG01 {3}{4:0.000} F{2:0}\r\nG90\r\nM30\r\n",
                        pAxis, -pDir * retractDist, xyFeed, sAxis, stepDist);
                    if (!RunMillPipeWaitIdle(gMove, false, false, out err)) return;
                    if (!RunMillPipeWaitIdle(main.BuildSingleTouchAxisCode(pp, pAxis, pDir), autoSim, false, out err)) return;
                    double x2, y2, z2;
                    if (!main.TryGetLiveDro(out x2, out y2, out z2)) return;

                    string gRet = string.Format(CultureInfo.InvariantCulture,
                        "G91\r\nG01 {0}{1:0.000} F{2:0}\r\nG90\r\nM30\r\n",
                        pAxis, -pDir * retractDist, xyFeed);
                    RunMillPipeWaitIdle(gRet, false, false, out err);

                    double ang = ComputeEdgeAngleDeg(edgeIdx, x1, y1, x2, y2);
                    double mx, my, mz;
                    if (main.TryGetLiveDro(out mx, out my, out mz))
                        main.RecordProbeHistory("Замер угла ∠", x2, y2, z2, mx, my, mz,
                            string.Format(CultureInfo.InvariantCulture, "∠={0:+0.000;-0.000;0.000}°", ang));

                    SafeBeginInvoke(delegate {
                        millProbePoints.Add(new ScanPoint("∠2", x2, y2, z2, 0, "∠2"));
                        bool enRot = Math.Abs(ang) > 0.02;
                        ApplyProbedPartAngle(ang, enRot);
                        if (onAngleMeasured != null) onAngleMeasured(ang, enRot);
                    });
                }
                finally
                {
                    SafeBeginInvoke(delegate {
                        isMillProbing = false;
                        SetQuickProbeButtonRunning(false);
                        if (pnlToolpath != null) pnlToolpath.Invalidate();
                    });
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        private void BtnProbeAngle_Click(object sender, EventArgs e)
        {
            ProbeAngleInteractive(this, null);
        }

        private void BtnMillCorners_Click(object sender, EventArgs e)
        {
            if (isMillProbing) return;
            bool defInt = (cbOp.SelectedIndex == 3) || (cbOp.SelectedIndex == 0 && cbChGeom.SelectedIndex == 1);
            bool isInt;
            List<ScanPoint> list;
            MeasuredFeature nf;
            if (!ScanForm.ShowCornersDialog(this, main, defInt, "Применить к операции", out isInt, out list, out nf))
                return;

            suppressMillRegen = true;
            try
            {
                tbBaseX.Text = nf.CenterX.ToString("0.000", CultureInfo.InvariantCulture);
                tbBaseY.Text = nf.CenterY.ToString("0.000", CultureInfo.InvariantCulture);
                tbBaseZ.Text = nf.ZTop.ToString("0.000", CultureInfo.InvariantCulture);
                cbLocalOrigin.SelectedIndex = 0;

                if (cbOp.SelectedIndex == 0 && (cbChGeom.SelectedIndex == 0 || cbChGeom.SelectedIndex == 1))
                {
                    cbChGeom.SelectedIndex = isInt ? 1 : 0;
                    if (nf.WidthX > 0.05) tbChDimX.Text = nf.WidthX.ToString("0.000", CultureInfo.InvariantCulture);
                    if (nf.WidthY > 0.05) tbChDimY.Text = nf.WidthY.ToString("0.000", CultureInfo.InvariantCulture);
                }
                else if (cbOp.SelectedIndex == 1)
                {
                    if (nf.WidthX > 0.05) tbFaceX.Text = nf.WidthX.ToString("0.000", CultureInfo.InvariantCulture);
                    if (nf.WidthY > 0.05) tbFaceY.Text = nf.WidthY.ToString("0.000", CultureInfo.InvariantCulture);
                }
                else if (cbOp.SelectedIndex == 3)
                {
                    if (nf.WidthX > 0.05 && tbPocketX != null) tbPocketX.Text = nf.WidthX.ToString("0.000", CultureInfo.InvariantCulture);
                    if (nf.WidthY > 0.05 && tbPocketY != null) tbPocketY.Text = nf.WidthY.ToString("0.000", CultureInfo.InvariantCulture);
                }

                if (tbPartAngle != null) tbPartAngle.Text = nf.AngleDeg.ToString("0.00", CultureInfo.InvariantCulture);
                if (chkApplyAngle != null) chkApplyAngle.Checked = Math.Abs(nf.AngleDeg) > 0.05;

                millProbePoints.Clear();
                for (int i = 0; i < list.Count; i++)
                {
                    ScanPoint p = list[i];
                    millProbePoints.Add(new ScanPoint(p.Label, p.X, p.Y, p.Z, 0, "CRN" + (i + 1)));
                }
            }
            finally { suppressMillRegen = false; }
            RegenerateMillCode();
        }

        private void ApplyFeatureToCurrentOp(MeasuredFeature f, bool allowSwitchGeometry)
        {
            if (f == null) return;
            suppressMillRegen = true;
            tbBaseX.Text = f.CenterX.ToString("0.000", CultureInfo.InvariantCulture);
            tbBaseY.Text = f.CenterY.ToString("0.000", CultureInfo.InvariantCulture);
            tbBaseZ.Text = f.ZTop.ToString("0.000", CultureInfo.InvariantCulture);
            if (tbPartAngle != null) tbPartAngle.Text = f.AngleDeg.ToString("0.00", CultureInfo.InvariantCulture);
            if (chkApplyAngle != null) chkApplyAngle.Checked = Math.Abs(f.AngleDeg) > 0.05;

            if (allowSwitchGeometry)
            {
                if (f.Kind == 0)
                {
                    selectedContourFeatureId = -1;
                    if (cbOp.SelectedIndex != 2)
                    {
                        cbOp.SelectedIndex = 0;
                        cbChGeom.SelectedIndex = f.IsInternal ? 2 : 3;
                    }
                }
                else if (f.Kind == 1)
                {
                    selectedContourFeatureId = -1;
                    if (cbOp.SelectedIndex != 1)
                    {
                        cbOp.SelectedIndex = 0;
                        cbChGeom.SelectedIndex = f.IsInternal ? 1 : 0;
                    }
                    cbLocalOrigin.SelectedIndex = 0;
                }
                else if (f.Kind == 3)
                {
                    cbOp.SelectedIndex = 0;
                    cbChGeom.SelectedIndex = 5;
                    selectedContourFeatureId = f.Id;
                }
            }

            double dimX = (f.WidthX > 0.05) ? f.WidthX : f.Diameter;
            double dimY = (f.WidthY > 0.05) ? f.WidthY : dimX;
            double dVal = (f.Diameter > 0.05) ? f.Diameter : f.WidthX;

            if (cbOp.SelectedIndex == 0)
            {
                int gIdx = cbChGeom.SelectedIndex;
                if (gIdx == 0 || gIdx == 1)
                {
                    if (dimX > 0.05) tbChDimX.Text = dimX.ToString("0.000", CultureInfo.InvariantCulture);
                    if (dimY > 0.05) tbChDimY.Text = dimY.ToString("0.000", CultureInfo.InvariantCulture);
                }
                else if (gIdx == 2 || gIdx == 3)
                {
                    if (dVal > 0.05) tbChDimX.Text = dVal.ToString("0.000", CultureInfo.InvariantCulture);
                }
                else if (gIdx == 5 && f.Kind == 3)
                {
                    selectedContourFeatureId = f.Id;
                }
            }
            else if (cbOp.SelectedIndex == 1)
            {
                if (dimX > 0.05) tbFaceX.Text = dimX.ToString("0.000", CultureInfo.InvariantCulture);
                if (dimY > 0.05) tbFaceY.Text = dimY.ToString("0.000", CultureInfo.InvariantCulture);
            }
            else if (cbOp.SelectedIndex == 2)
            {
                if (dVal > 0.05) tbBoreHoleD.Text = dVal.ToString("0.000", CultureInfo.InvariantCulture);
            }
            else if (cbOp.SelectedIndex == 3)
            {
                if (dimX > 0.05 && tbPocketX != null) tbPocketX.Text = dimX.ToString("0.000", CultureInfo.InvariantCulture);
                if (dimY > 0.05 && tbPocketY != null) tbPocketY.Text = dimY.ToString("0.000", CultureInfo.InvariantCulture);
            }
            suppressMillRegen = false;
        }

        private Label MakeLbl(string txt, int x, int y, int w)
        {
            Label l = new Label();
            l.Text = txt; l.Location = new Point(x, y); l.Size = new Size(w, 16);
            l.ForeColor = Color.FromArgb(190, 200, 218);
            l.Font = new Font("Segoe UI", 8.0F);
            return l;
        }

        private TextBox MakeTb(string def, int x, int y, int w)
        {
            TextBox tb = new TextBox();
            tb.Text = def; tb.Location = new Point(x, y); tb.Size = new Size(w, 22);
            tb.BackColor = Color.FromArgb(22, 25, 32);
            tb.ForeColor = Color.White;
            tb.BorderStyle = BorderStyle.FixedSingle;
            tb.TextChanged += delegate { ScheduleRegen(); };
            return tb;
        }

        private void AddMillPair(Control p, string l1, string v1, out TextBox tb1, string l2, string v2, out TextBox tb2, int y)
        {
            p.Controls.Add(MakeLbl(l1, 8, y, 140));
            tb1 = MakeTb(v1, 8, y + 17, 138);
            p.Controls.Add(tb1);
            if (!string.IsNullOrEmpty(l2))
            {
                p.Controls.Add(MakeLbl(l2, 156, y, 142));
                tb2 = MakeTb(v2, 156, y + 17, 142);
                p.Controls.Add(tb2);
            }
            else
            {
                tb2 = null;
            }
        }

        private Button MakeMillBtnDock(string txt, Color bg)
        {
            Button b = new Button();
            b.Text = txt;
            b.Dock = DockStyle.Fill;
            b.Margin = new Padding(0, 2, 5, 2);
            b.BackColor = bg;
            b.ForeColor = Color.White;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.Font = new Font("Segoe UI", 8.2F, FontStyle.Bold);
            return b;
        }

        private double ParseM(TextBox tb, double def)
        {
            if (tb == null) return def;
            double v;
            if (double.TryParse(tb.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)
                && !double.IsNaN(v) && !double.IsInfinity(v))
                return v;
            return def;
        }

        private string FmtM(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "0";
            return v.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private void UpdateOpVisibility()
        {
            int op = cbOp.SelectedIndex;
            if (pnlLeft != null) pnlLeft.SuspendLayout();
            try
            {
                pnlOpChamfer.Visible = (op == 0);
                pnlOpFace.Visible = (op == 1);
                pnlOpBore.Visible = (op == 2);
                pnlOpPocket.Visible = (op == 3);
                pnlOpGrid.Visible = (op == 4);
                pnlOpCircle.Visible = (op == 5);
                pnlOpSlot.Visible = (op == 6);
                pnlOpContour.Visible = (op == 7);
                if (pnlOpBoss != null) pnlOpBoss.Visible = (op == 8);
                if (pnlOpTextEngrave != null) pnlOpTextEngrave.Visible = (op == 9);

                if (op == 0) UpdateChamferSubControls();
                if (op == 8) UpdateBossSubControls();

                // Unified Привязка X/Y visibility (use logical bool — .Visible is false while parent tab is hidden!)
                bool bossRect = (op == 8 && cbBossShape != null && cbBossShape.SelectedIndex == 0);
                showLocalOrigin = (op == 1 || op == 3 || op == 6 || bossRect || (op == 0 && (cbChGeom.SelectedIndex == 0 || cbChGeom.SelectedIndex == 1)));
                if (lblLocalOrigin != null) lblLocalOrigin.Visible = showLocalOrigin;
                if (cbLocalOrigin != null) cbLocalOrigin.Visible = showLocalOrigin;

                RelayoutLeftPanel();
                UpdateEntryControlsState();
                UpdateQuickProbeHint();
            }
            finally
            {
                if (pnlLeft != null) pnlLeft.ResumeLayout(true);
            }
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (this.Visible) RelayoutLeftPanel();
        }

        public void RelayoutLeftPanel()
        {
            if (cbOp == null || pnlLeft == null) return;
            // Use ONLY logical flags (hostedMode, showLocalOrigin), NEVER child .Visible!
            // In WinForms, child.Visible is false whenever any ancestor tab/panel is hidden.
            int y = pnlLeft.AutoScrollPosition.Y + 6;
            if (lblOpHeader != null)
            {
                lblOpHeader.Top = y;
                y += 18;
            }
            cbOp.Top = y;
            y += cbOp.Height + 6;
            if (!hostedMode && gbSource != null)
            {
                gbSource.Top = y;
                y += gbSource.Height + 6;
            }
            if (hostedMode && pnlToolRow != null)
            {
                pnlToolRow.Top = y;
                y += pnlToolRow.Height + 5;
            }
            if (hostedMode && pnlOpOffset != null)
            {
                pnlOpOffset.Top = y;
                y += pnlOpOffset.Height + 6;
            }
            if (showLocalOrigin && cbLocalOrigin != null)
            {
                lblLocalOrigin.Top = y + 3;
                cbLocalOrigin.Top = y;
                y += cbLocalOrigin.Height + 6;
            }

            int op = cbOp.SelectedIndex;
            Panel active = pnlOpChamfer;
            if (op == 1) active = pnlOpFace;
            else if (op == 2) active = pnlOpBore;
            else if (op == 3) active = pnlOpPocket;
            else if (op == 4) active = pnlOpGrid;
            else if (op == 5) active = pnlOpCircle;
            else if (op == 6) active = pnlOpSlot;
            else if (op == 7) active = pnlOpContour;
            else if (op == 8) active = pnlOpBoss;
            else if (op == 9) active = pnlOpTextEngrave;

            if (active != null)
            {
                active.Top = y;
                y += active.Height + 6;
            }
            if (gbCommon != null)
            {
                gbCommon.Top = y;
                y += gbCommon.Height + 6;
            }
            if (pnlAdvWrap != null)
            {
                pnlAdvWrap.Top = y;
                pnlAdvWrap.Height = advExpanded ? (30 + pnlAdvanced.Height) : 28;
            }
            if (ContentHeightChanged != null)
                ContentHeightChanged(this, EventArgs.Empty);
        }

        public int GetContentBottom()
        {
            if (pnlAdvWrap != null) return pnlAdvWrap.Bottom + 8;
            if (gbCommon != null) return gbCommon.Bottom + 8;
            return 420;
        }

        private void UpdateEntryControlsState()
        {
            if (cbOp == null || cbEntryZ == null || cbLeadType == null) return;
            int op = cbOp.SelectedIndex;
            int g = (cbChGeom != null) ? cbChGeom.SelectedIndex : 0;
            int entryZ = cbEntryZ.SelectedIndex;
            int leadT = cbLeadType.SelectedIndex;

            bool isFace = (op == 1);
            bool isEdge = (op == 0 && g == 4);

            cbEntryZ.Enabled = true;
            cbLeadType.Enabled = true;
            cbCutDir.Enabled = (!isFace && !isEdge);
            tbFeedEntry.Enabled = true;
            tbLeadSize.Enabled = (leadT != 2);
            tbRampDeg.Enabled = (entryZ != 0);
            tbOverlap.Enabled = ((op == 0 && !isEdge) || op == 7);
            chkUseG02G03.Enabled = true;
        }

        public void RefreshCmmTargetsList(bool preserveChecks)
        {
            if (clbCmmTargets == null) return;
            List<int> prevChecked = new List<int>();
            if (preserveChecks)
            {
                for (int i = 0; i < cmmTargetIds.Count && i < clbCmmTargets.Items.Count; i++)
                    if (clbCmmTargets.GetItemChecked(i)) prevChecked.Add(cmmTargetIds[i]);
            }
            List<MeasuredFeature> allF = main.GetLastFeatures();
            suppressCmmCheck = true;
            clbCmmTargets.Items.Clear();
            cmmTargetIds.Clear();
            for (int i = 0; i < allF.Count; i++)
            {
                MeasuredFeature f = allF[i];
                if (!f.Valid || (f.Kind != 0 && f.Kind != 1 && f.Kind != 3)) continue;
                bool chk = preserveChecks && prevChecked.Count > 0 ? prevChecked.Contains(f.Id) : (f.Kind == 0 && f.IsInternal);
                clbCmmTargets.Items.Add("#" + f.Id + " " + f.SummaryText(), chk);
                cmmTargetIds.Add(f.Id);
            }
            suppressCmmCheck = false;
        }

        public void RefreshParentOpsList(PartProject proj)
        {
            boundProject = proj;
            if (cbChParentOp == null) return;
            int targetParentId = (boundOperation != null) ? boundOperation.ParentOpId : -1;
            int selfId = (boundOperation != null) ? boundOperation.Id : -1;

            bool oldSup = suppressParentOp;
            suppressParentOp = true;
            try
            {
                cbChParentOp.Items.Clear();
                chParentOpIds.Clear();

                cbChParentOp.Items.Add("Независимая");
                chParentOpIds.Add(-1);
                cbChParentOp.Items.Add("Заготовка (внешн. контур)");
                chParentOpIds.Add(0);

                if (proj != null && proj.Operations != null)
                {
                    for (int i = 0; i < proj.Operations.Count; i++)
                    {
                        CamOperation p = proj.Operations[i];
                        if (p == null || p.Id == selfId || p.Kind == CamOpKind.Chamfer45) continue;
                        string label = "#" + p.Id + " " + p.DisplayTitle();
                        cbChParentOp.Items.Add(label);
                        chParentOpIds.Add(p.Id);
                    }
                }

                int selIdx = 0;
                for (int i = 0; i < chParentOpIds.Count; i++)
                {
                    if (chParentOpIds[i] == targetParentId) { selIdx = i; break; }
                }
                cbChParentOp.SelectedIndex = selIdx;
            }
            finally { suppressParentOp = oldSup; }
            UpdateChamferParentLockState();
        }

        private void CbChParentOp_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (suppressParentOp || suppressMillRegen || boundOperation == null) return;
            if (cbChParentOp == null || cbChParentOp.SelectedIndex < 0 || cbChParentOp.SelectedIndex >= chParentOpIds.Count) return;

            int newParentId = chParentOpIds[cbChParentOp.SelectedIndex];
            boundOperation.ParentOpId = newParentId;

            if (newParentId >= 0 && boundProject != null)
            {
                boundProject.SyncAssociativeOperations();
                bool oldSup = suppressMillRegen;
                suppressMillRegen = true;
                try
                {
                    if (cbChGeom != null) cbChGeom.SelectedIndex = Math.Max(0, Math.Min(8, boundOperation.ChamferGeom));
                    if (boundOperation.ChamferGeom == 7 || boundOperation.ChamferGeom == 8)
                    {
                        if (tbChDimX != null) tbChDimX.Text = FmtM(boundOperation.SlotLength);
                        if (tbChDimY != null) tbChDimY.Text = FmtM(boundOperation.SlotWidth);
                        if (tbChSlotAngle != null) tbChSlotAngle.Text = FmtM(boundOperation.SlotAngleDeg);
                    }
                    else
                    {
                        double dx = ((boundOperation.ChamferGeom == 2 || boundOperation.ChamferGeom == 3) && boundOperation.WidthX <= 0.05 && boundOperation.HoleD > 0.05)
                            ? boundOperation.HoleD : boundOperation.WidthX;
                        if (tbChDimX != null) tbChDimX.Text = FmtM(dx);
                        if (tbChDimY != null) tbChDimY.Text = FmtM(boundOperation.WidthY);
                    }
                    if (tbChCornerR != null) tbChCornerR.Text = FmtM(boundOperation.CornerRadius);
                    if (chkChClosed != null) chkChClosed.Checked = boundOperation.ChamferScanClosed;
                    if (tbOpOffsetX != null) tbOpOffsetX.Text = boundOperation.OffsetX.ToString("0.###", CultureInfo.InvariantCulture);
                    if (tbOpOffsetY != null) tbOpOffsetY.Text = boundOperation.OffsetY.ToString("0.###", CultureInfo.InvariantCulture);
                    SetFeatureAnchor(boundOperation.FeatureAnchor, false);
                }
                finally { suppressMillRegen = oldSup; }
            }

            UpdateChamferParentLockState();
            UpdateChamferSubControls();
            SyncAnchorHighlightFromOffsets();
            RegenerateMillCode();
        }

        private void UpdateChamferParentLockState()
        {
            bool locked = (boundOperation != null && boundOperation.Kind == CamOpKind.Chamfer45 && boundOperation.ParentOpId >= 0);
            Color bg = locked ? Color.FromArgb(30, 42, 60) : Color.FromArgb(22, 25, 32);
            Color fg = locked ? Color.FromArgb(145, 205, 255) : Color.White;

            if (cbChGeom != null) { cbChGeom.Enabled = !locked; cbChGeom.BackColor = bg; cbChGeom.ForeColor = fg; }
            if (tbChDimX != null) { tbChDimX.Enabled = !locked; tbChDimX.BackColor = bg; tbChDimX.ForeColor = fg; }
            if (tbChDimY != null) { tbChDimY.Enabled = !locked; tbChDimY.BackColor = bg; tbChDimY.ForeColor = fg; }
            if (tbChCornerR != null) { tbChCornerR.Enabled = !locked; tbChCornerR.BackColor = bg; tbChCornerR.ForeColor = fg; }
            if (tbChSlotAngle != null) { tbChSlotAngle.Enabled = !locked; tbChSlotAngle.BackColor = bg; tbChSlotAngle.ForeColor = fg; }
            if (chkChClosed != null) chkChClosed.Enabled = !locked;
            if (lblChParentOp != null)
            {
                lblChParentOp.Text = locked ? "Привязка к элементу: (размеры унаследованы)" : "Привязка к элементу:";
                lblChParentOp.ForeColor = locked ? Color.FromArgb(255, 209, 102) : Color.FromArgb(145, 205, 255);
            }
        }

        private void UpdateChamferSubControls()
        {
            int g = cbChGeom.SelectedIndex;
            bool isRect = (g == 0 || g == 1);
            bool isCircle = (g == 2 || g == 3);
            bool isEdge = (g == 4);
            bool isScan = (g == 5);
            bool isMulti = (g == 6);
            bool isSlot = (g == 7 || g == 8);

            lblChEdgeDir.Visible = cbChEdgeDir.Visible = isEdge;
            chkChClosed.Visible = cbChScanSide.Visible = btnChReloadScan.Visible = lblChScanInfo.Visible = isScan;
            if (clbCmmTargets != null) clbCmmTargets.Visible = isMulti;
            if (btnRefreshCmmTargets != null) btnRefreshCmmTargets.Visible = isMulti;
            if (isMulti) RefreshCmmTargetsList(true);

            lblChDimX.Visible = tbChDimX.Visible = (!isScan && !isMulti);
            lblChDimY.Visible = tbChDimY.Visible = (isRect || isSlot);
            if (lblChCornerR != null) lblChCornerR.Visible = isRect;
            if (tbChCornerR != null) tbChCornerR.Visible = isRect;
            if (lblChSlotAngle != null) lblChSlotAngle.Visible = isSlot;
            if (tbChSlotAngle != null) tbChSlotAngle.Visible = isSlot;

            if (isRect)
            {
                lblChDimX.Text = "Размер X (мм):";
                lblChDimY.Text = "Размер Y (мм):";
            }
            else if (isSlot)
            {
                lblChDimX.Text = "Длина паза (мм):";
                lblChDimY.Text = "Ширина паза (мм):";
            }
            else if (isCircle) { lblChDimX.Text = (g == 2) ? "Диаметр отверстия (мм):" : "Диаметр бобышки (мм):"; }
            else if (isEdge) { lblChDimX.Text = "Длина кромки (мм):"; }

            int curY = 92;
            if (isEdge)
            {
                lblChEdgeDir.Top = curY; curY += 17;
                cbChEdgeDir.Top = curY; curY += 28;
            }
            else if (isScan)
            {
                chkChClosed.Top = curY; cbChScanSide.Top = curY; curY += 26;
                btnChReloadScan.Top = curY; curY += 28;
                lblChScanInfo.Top = curY; curY += 20;
            }
            else if (isMulti)
            {
                if (clbCmmTargets != null) { clbCmmTargets.Top = curY; curY += clbCmmTargets.Height + 4; }
                if (btnRefreshCmmTargets != null) { btnRefreshCmmTargets.Top = curY; curY += 28; }
            }

            if (!isScan && !isMulti)
            {
                lblChDimX.Top = curY; lblChDimY.Top = curY; curY += 17;
                tbChDimX.Top = curY; tbChDimY.Top = curY; curY += 28;
            }
            if (isRect && lblChCornerR != null && tbChCornerR != null)
            {
                lblChCornerR.Top = curY; curY += 17;
                tbChCornerR.Top = curY; curY += 28;
            }
            if (isSlot && lblChSlotAngle != null && tbChSlotAngle != null)
            {
                lblChSlotAngle.Top = curY; curY += 17;
                tbChSlotAngle.Top = curY; curY += 28;
            }

            if (lblChSizeHdr != null) lblChSizeHdr.Top = curY;
            if (lblChToolDHdr != null) lblChToolDHdr.Top = curY;
            curY += 17;
            if (tbChSize != null) tbChSize.Top = curY;
            if (tbChToolD != null) tbChToolD.Top = curY;
            curY += 28;

            if (lblChCalc != null)
            {
                lblChCalc.Top = curY;
                curY += lblChCalc.Height + 6;
            }
            pnlOpChamfer.Height = curY + 2;

            UpdateChamferParentLockState();

            showLocalOrigin = (cbOp.SelectedIndex == 1 || cbOp.SelectedIndex == 3 || cbOp.SelectedIndex == 6 || (cbOp.SelectedIndex == 0 && isRect));
            if (lblLocalOrigin != null) lblLocalOrigin.Visible = showLocalOrigin;
            if (cbLocalOrigin != null) cbLocalOrigin.Visible = showLocalOrigin;

            RelayoutLeftPanel();
            UpdateEntryControlsState();
            UpdateQuickProbeHint();
        }

        private void RegenerateMillCode()
        {
            SyncControlsToModel();

            // In HostedMode, UnifiedWorkspaceForm owns full CAM generation, RestBitmap & G-code textbox.
            // Skip duplicate GenerateSingle + bitmap allocation unless running RunMillSelfTest().
            if (hostedMode && !forceLocalGen)
            {
                if (lblChCalc != null && boundOperation.Kind == CamOpKind.Chamfer45)
                {
                    double cSz = Math.Max(0.05, ParseM(tbChSize, 1.0));
                    double tipD = Math.Max(0.0, ParseM(tbChTipD, 0.5));
                    double exZ = Math.Max(0.0, ParseM(tbChExtraZ, 1.0));
                    double tD = Math.Max(0.5, ParseM(tbChToolD, 6.0));
                    double reqR = tipD * 0.5 + cSz + exZ;
                    double maxR = tD * 0.5;
                    double zCut = boundWorkpiece.ZTop - (cSz + exZ);
                    if (reqR > maxR + 1e-6)
                    {
                        lblChCalc.Text = string.Format(CultureInfo.InvariantCulture,
                            "ВНИМАНИЕ! R={0:0.00} > Rфрезы {1:0.00}!", reqR, maxR);
                        lblChCalc.ForeColor = Color.FromArgb(255, 110, 110);
                    }
                    else
                    {
                        lblChCalc.Text = string.Format(CultureInfo.InvariantCulture,
                            "Фаска {0:0.00}x45° | Z={1:0.000} | XY={2:0.000}", cSz, zCut, tipD * 0.5 + exZ);
                        lblChCalc.ForeColor = Color.FromArgb(126, 231, 135);
                    }
                }
                if (OperationChanged != null) OperationChanged(this, EventArgs.Empty);
                return;
            }

            List<MeasuredFeature> feats = (main != null) ? main.GetLastFeatures() : new List<MeasuredFeature>();
            List<ScanPoint> pts = (main != null) ? main.GetLastScanPoints() : new List<ScanPoint>();

            if (boundOperation.Kind == CamOpKind.Chamfer45 && boundOperation.ChamferGeom == 5 && lblChScanInfo != null)
            {
                int cnt = 0;
                for (int i = 0; i < pts.Count; i++)
                    if (selectedContourFeatureId < 0 || pts[i].FeatureId == selectedContourFeatureId) cnt++;
                lblChScanInfo.Text = "Точек из обмера: " + cnt;
            }

            CamGenResult res = CamProjectGenerator.GenerateSingle(boundWorkpiece, boundOperation, feats, pts);

            previewSegs = res.PreviewSegs ?? new List<ToolpathSeg>();
            arcMismatchCount = res.ArcMismatchCount;
            lastArcMismatch = res.LastArcMismatch ?? "";
            lastChamferTooLarge = res.ChamferTooLarge;
            lastStockKind = res.StockKind;
            lastStockX0 = res.StockX0; lastStockY0 = res.StockY0;
            lastStockX1 = res.StockX1; lastStockY1 = res.StockY1;
            lastStockCx = res.StockCx; lastStockCy = res.StockCy; lastStockR = res.StockR;
            activeRotActive = (boundWorkpiece.ApplyRotation && Math.Abs(boundWorkpiece.AngleDeg) > 1e-4);
            activeRotCx = boundWorkpiece.BaseX;
            activeRotCy = boundWorkpiece.BaseY;
            activeRotDeg = boundWorkpiece.AngleDeg;

            if (restBitmap != null) { restBitmap.Dispose(); restBitmap = null; }
            restBitmap = res.RestBitmap;
            restWorldX0 = res.RestWorldX0; restWorldY0 = res.RestWorldY0;
            restWorldX1 = res.RestWorldX1; restWorldY1 = res.RestWorldY1;
            lastCoveragePct = res.CoveragePct;
            lastRestPct = res.RestPct;

            if (lblChCalc != null && boundOperation.Kind == CamOpKind.Chamfer45)
            {
                lblChCalc.Text = res.ChamferCalcText;
                lblChCalc.ForeColor = res.ChamferTooLarge ? Color.FromArgb(255, 110, 110) : Color.FromArgb(126, 231, 135);
            }

            if (lblMillStatus != null)
            {
                lblMillStatus.Text = res.StatusText;
                if (activeRotActive && !lblMillStatus.Text.Contains("∠="))
                    lblMillStatus.Text += string.Format(CultureInfo.InvariantCulture, " | ∠={0:0.00}°", activeRotDeg);
                if (res.DepthWarning)
                    lblMillStatus.Text += " | ⚠ Рез глубже толщины H!";
            }

            if (tbMillCode != null) tbMillCode.Text = res.GCode ?? "";

            if (lblCodeStats != null)
            {
                string warn = (boundOperation.SpindleRpm <= 0) ? " | [!]S=0" : "";
                if (res.DepthWarning) warn += " | ⚠ >H";
                if (activeRotActive) warn += string.Format(CultureInfo.InvariantCulture, " | ∠{0:0.0}°", activeRotDeg);
                string covStr = (lastCoveragePct >= 0.0)
                    ? string.Format(CultureInfo.InvariantCulture, " | Покр: {0:0.0}% | Недор: {1:0.0}%", lastCoveragePct, lastRestPct)
                    : "";
                lblCodeStats.Text = string.Format(CultureInfo.InvariantCulture,
                    "{0} стр. | {1:0.0} КБ | {2:0.0} мм | ~{3}{4}{5}",
                    res.LineCount, res.SizeKb, res.CutLengthMm, res.EstTimeText, warn, covStr);
                if (boundOperation.SpindleRpm <= 0 || res.DepthWarning || res.HasError)
                    lblCodeStats.ForeColor = Color.FromArgb(255, 195, 85);
                else if (lastRestPct >= 0.5)
                    lblCodeStats.ForeColor = Color.FromArgb(255, 130, 95);
                else if (lastCoveragePct >= 0.0)
                    lblCodeStats.ForeColor = Color.FromArgb(126, 231, 135);
                else
                    lblCodeStats.ForeColor = Color.FromArgb(165, 188, 220);
            }

            if (pnlToolpath != null && !hostedMode) pnlToolpath.Invalidate();

            if (OperationChanged != null)
                OperationChanged(this, EventArgs.Empty);
        }

        private void RotateXY(double x, double y, out double rx, out double ry)
        {
            double rad = activeRotDeg * Math.PI / 180.0;
            CamProjectGenerator.RotateXY(x, y, activeRotCx, activeRotCy, Math.Cos(rad), Math.Sin(rad), activeRotActive, out rx, out ry);
        }

        private void PnlToolpath_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int W = pnlToolpath.ClientSize.Width;
            int H = pnlToolpath.ClientSize.Height;
            if (W < 40 || H < 40) return;

            if (isMillProbing)
            {
                if (millProbePoints.Count == 0)
                {
                    using (Font f = new Font("Segoe UI", 9.5F, FontStyle.Bold))
                        g.DrawString("Замер щупом: жду первое касание датчика...", f, Brushes.Gold, 16, 16);
                    return;
                }
                double pMinX = millProbePoints[0].X, pMaxX = millProbePoints[0].X;
                double pMinY = millProbePoints[0].Y, pMaxY = millProbePoints[0].Y;
                for (int i = 1; i < millProbePoints.Count; i++)
                {
                    if (millProbePoints[i].X < pMinX) pMinX = millProbePoints[i].X;
                    if (millProbePoints[i].X > pMaxX) pMaxX = millProbePoints[i].X;
                    if (millProbePoints[i].Y < pMinY) pMinY = millProbePoints[i].Y;
                    if (millProbePoints[i].Y > pMaxY) pMaxY = millProbePoints[i].Y;
                }
                double pSpanX = Math.Max(10.0, pMaxX - pMinX);
                double pSpanY = Math.Max(10.0, pMaxY - pMinY);
                int pPad = 42;
                double pScale = Math.Min((W - pPad * 2) / pSpanX, (H - pPad * 2 - 18) / pSpanY);
                double pox = pPad + ((W - pPad * 2) - pSpanX * pScale) * 0.5 - pMinX * pScale;
                double poy = pPad + ((H - pPad * 2 - 18) - pSpanY * pScale) * 0.5 + pMaxY * pScale;
                using (Font fPt = new Font("Consolas", 8.2F, FontStyle.Bold))
                using (Brush bPt = new SolidBrush(Color.FromArgb(255, 209, 102)))
                {
                    for (int i = 0; i < millProbePoints.Count; i++)
                    {
                        ScanPoint pt = millProbePoints[i];
                        float sx = (float)(pox + pt.X * pScale), sy = (float)(poy - pt.Y * pScale);
                        g.FillEllipse(bPt, sx - 5, sy - 5, 10, 10);
                        g.DrawEllipse(Pens.White, sx - 5, sy - 5, 10, 10);
                        g.DrawString(string.Format(CultureInfo.InvariantCulture, "{0} ({1:0.0}, {2:0.0})", pt.DirTag, pt.X, pt.Y),
                            fPt, Brushes.WhiteSmoke, sx + 8, sy - 7);
                    }
                }
                return;
            }

            if (previewSegs.Count == 0)
            {
                using (Font f = new Font("Segoe UI", 9F))
                    g.DrawString("Нет траектории для отображения", f, Brushes.SlateGray, 16, 16);
                return;
            }

            double baseX = boundWorkpiece.BaseX;
            double baseY = boundWorkpiece.BaseY;
            double zTop = boundWorkpiece.ZTop;
            double partThick = Math.Max(0.1, boundWorkpiece.Thickness);
            string hudText = string.Format(CultureInfo.InvariantCulture,
                "База: X={0:0.##} Y={1:0.##} Zверх={2:0.##}  H={3:0.#}", baseX, baseY, zTop, partThick);
            if (activeRotActive) hudText += string.Format(CultureInfo.InvariantCulture, "  ∠={0:0.00}°", activeRotDeg);
            if (lastCoveragePct >= 0.0) hudText += string.Format(CultureInfo.InvariantCulture, "  Покр: {0:0.0}% | Недор: {1:0.0}%", lastCoveragePct, lastRestPct);

            if (chkMill3D != null && chkMill3D.Checked)
            {
                double bMinX = previewSegs[0].X1, bMaxX = previewSegs[0].X1;
                double bMinY = previewSegs[0].Y1, bMaxY = previewSegs[0].Y1;
                double bMinZ = previewSegs[0].Z1, bMaxZ = previewSegs[0].Z1;
                for (int i = 0; i < previewSegs.Count; i++)
                {
                    ToolpathSeg s = previewSegs[i];
                    if (s.X1 < bMinX) bMinX = s.X1; if (s.X1 > bMaxX) bMaxX = s.X1;
                    if (s.X2 < bMinX) bMinX = s.X2; if (s.X2 > bMaxX) bMaxX = s.X2;
                    if (s.Y1 < bMinY) bMinY = s.Y1; if (s.Y1 > bMaxY) bMaxY = s.Y1;
                    if (s.Y2 < bMinY) bMinY = s.Y2; if (s.Y2 > bMaxY) bMaxY = s.Y2;
                    if (s.Z1 < bMinZ) bMinZ = s.Z1; if (s.Z1 > bMaxZ) bMaxZ = s.Z1;
                    if (s.Z2 < bMinZ) bMinZ = s.Z2; if (s.Z2 > bMaxZ) bMaxZ = s.Z2;
                }
                if (0 < bMinX) bMinX = 0; if (0 > bMaxX) bMaxX = 0;
                if (0 < bMinY) bMinY = 0; if (0 > bMaxY) bMaxY = 0;
                if (0 < bMinZ) bMinZ = 0; if (0 > bMaxZ) bMaxZ = 0;
                double zBotStock = zTop - partThick;
                if (lastStockKind != 0 && zBotStock < bMinZ) bMinZ = zBotStock;

                double mCx = (bMinX + bMaxX) * 0.5, mCy = (bMinY + bMaxY) * 0.5, mCz = (bMinZ + bMaxZ) * 0.5;
                double maxD = Math.Max(Math.Max(10.0, bMaxX - bMinX), Math.Max(bMaxY - bMinY, (bMaxZ - bMinZ) * 2.0));
                double mScale = (Math.Min(W - 60, H - 64) / (maxD * 1.25)) * millZoom;
                double mOx = W * 0.5 + millPanX, mOy = H * 0.5 + millPanY;
                double cyaw = Math.Cos(millYaw), syaw = Math.Sin(millYaw), cp = Math.Cos(millPitch), sp = Math.Sin(millPitch);

                Func<double, double, double, PointF> proj3 = delegate(double px, double py, double pz) {
                    double dx = px - mCx, dy = py - mCy, dz = (pz - mCz) * 1.5;
                    double rx = dx * cyaw - dy * syaw, ry = dx * syaw + dy * cyaw, rz = dz * cp + ry * sp;
                    return new PointF((float)(mOx + rx * mScale), (float)(mOy - rz * mScale));
                };

                if (chkShowRest != null && chkShowRest.Checked && restBitmap != null)
                {
                    double tlx, tly, trx, try_, blx, bly;
                    RotateXY(restWorldX0, restWorldY1, out tlx, out tly);
                    RotateXY(restWorldX1, restWorldY1, out trx, out try_);
                    RotateXY(restWorldX0, restWorldY0, out blx, out bly);
                    g.DrawImage(restBitmap, new PointF[] { proj3(tlx, tly, zTop), proj3(trx, try_, zTop), proj3(blx, bly, zTop) });
                }

                if (lastStockKind == 1)
                {
                    using (Pen stPen = new Pen(Color.FromArgb(120, 95, 165, 255), 1.2F))
                    {
                        stPen.DashStyle = DashStyle.Dot;
                        double[,] corners = new double[,] { { lastStockX0, lastStockY0 }, { lastStockX1, lastStockY0 }, { lastStockX1, lastStockY1 }, { lastStockX0, lastStockY1 } };
                        PointF[] botPts = new PointF[4], topPts = new PointF[4];
                        for (int ci = 0; ci < 4; ci++)
                        {
                            double rcx, rcy; RotateXY(corners[ci, 0], corners[ci, 1], out rcx, out rcy);
                            topPts[ci] = proj3(rcx, rcy, zTop); botPts[ci] = proj3(rcx, rcy, zBotStock);
                        }
                        for (int ci = 0; ci < 4; ci++)
                        {
                            int next = (ci + 1) % 4;
                            g.DrawLine(stPen, botPts[ci], botPts[next]);
                            g.DrawLine(stPen, topPts[ci], botPts[ci]);
                        }
                    }
                }
                else if (lastStockKind == 2 && lastStockR > 0.1)
                {
                    using (Pen stPen = new Pen(Color.FromArgb(120, 95, 165, 255), 1.2F))
                    {
                        stPen.DashStyle = DashStyle.Dot;
                        int segs = 36; PointF prevB = new PointF();
                        for (int si = 0; si <= segs; si++)
                        {
                            double a = (2.0 * Math.PI * si) / segs;
                            double rcx, rcy; RotateXY(lastStockCx + lastStockR * Math.Cos(a), lastStockCy + lastStockR * Math.Sin(a), out rcx, out rcy);
                            PointF curB = proj3(rcx, rcy, zBotStock);
                            if (si > 0) g.DrawLine(stPen, prevB, curB);
                            if (si < segs && (si % (segs / 4) == 0)) g.DrawLine(stPen, proj3(rcx, rcy, zTop), curB);
                            prevB = curB;
                        }
                    }
                }

                DrawToolpathPasses3D(g, previewSegs, mCx, mCy, mCz, 1.5, mScale, mOx, mOy, cyaw, syaw, cp, sp);

                PointF pG54 = proj3(0, 0, 0);
                using (Pen zp = new Pen(Color.Gold, 2F))
                using (Font fG54 = new Font("Consolas", 7.6F, FontStyle.Bold))
                {
                    g.DrawLine(zp, pG54.X - 7, pG54.Y, pG54.X + 7, pG54.Y);
                    g.DrawLine(zp, pG54.X, pG54.Y - 7, pG54.X, pG54.Y + 7);
                    g.DrawString("G54 0,0", fG54, Brushes.Gold, pG54.X + 7, pG54.Y - 12);
                }
                using (Font fHud = new Font("Consolas", 8.0F, FontStyle.Bold))
                using (Brush bHud = new SolidBrush(Color.FromArgb(200, 225, 255)))
                    g.DrawString(hudText, fHud, bHud, 8, 6);
                return;
            }

            double minX = 0, maxX = 0, minY = 0, maxY = 0;
            bool first = true;
            for (int i = 0; i < previewSegs.Count; i++)
            {
                ToolpathSeg s = previewSegs[i];
                if (first) { minX = Math.Min(s.X1, s.X2); maxX = Math.Max(s.X1, s.X2); minY = Math.Min(s.Y1, s.Y2); maxY = Math.Max(s.Y1, s.Y2); first = false; }
                else
                {
                    if (s.X1 < minX) minX = s.X1; if (s.X1 > maxX) maxX = s.X1;
                    if (s.X2 < minX) minX = s.X2; if (s.X2 > maxX) maxX = s.X2;
                    if (s.Y1 < minY) minY = s.Y1; if (s.Y1 > maxY) maxY = s.Y1;
                    if (s.Y2 < minY) minY = s.Y2; if (s.Y2 > maxY) maxY = s.Y2;
                }
            }
            if (0 < minX) minX = 0; if (0 > maxX) maxX = 0;
            if (0 < minY) minY = 0; if (0 > maxY) maxY = 0;

            double spanX = Math.Max(5.0, maxX - minX), spanY = Math.Max(5.0, maxY - minY);
            int pad = 28;
            double scale = Math.Min((W - pad * 2) / spanX, (H - pad * 2 - 14) / spanY) * millZoom;
            double mCx2 = (minX + maxX) * 0.5, mCy2 = (minY + maxY) * 0.5;
            double ox = pad + (W - pad * 2) * 0.5 - mCx2 * scale + millPanX;
            double oy = pad + (H - pad * 2 - 14) * 0.5 + mCy2 * scale + millPanY;

            float x0s = (float)ox, y0s = (float)oy;
            using (Pen axPen = new Pen(Color.FromArgb(45, 58, 76), 1F))
            {
                g.DrawLine(axPen, x0s, 6, x0s, H - 20);
                g.DrawLine(axPen, 6, y0s, W - 6, y0s);
            }
            if (chkShowRest != null && chkShowRest.Checked && restBitmap != null)
            {
                double tlx, tly, trx, try_, blx, bly;
                RotateXY(restWorldX0, restWorldY1, out tlx, out tly);
                RotateXY(restWorldX1, restWorldY1, out trx, out try_);
                RotateXY(restWorldX0, restWorldY0, out blx, out bly);
                g.DrawImage(restBitmap, new PointF[] {
                    new PointF((float)(ox + tlx * scale), (float)(oy - tly * scale)),
                    new PointF((float)(ox + trx * scale), (float)(oy - try_ * scale)),
                    new PointF((float)(ox + blx * scale), (float)(oy - bly * scale))
                });
            }
            DrawToolpathPasses2D(g, previewSegs, ox, oy, scale);

            using (Pen zeroPen = new Pen(Color.Gold, 2F))
            using (Font fG54 = new Font("Consolas", 7.6F, FontStyle.Bold))
            {
                g.DrawLine(zeroPen, x0s - 7, y0s, x0s + 7, y0s);
                g.DrawLine(zeroPen, x0s, y0s - 7, x0s, y0s + 7);
                g.DrawString("G54 0,0", fG54, Brushes.Gold, x0s + 7, y0s - 12);
            }
            using (Font fHud = new Font("Consolas", 8.0F, FontStyle.Bold))
            using (Brush bHud = new SolidBrush(Color.FromArgb(200, 225, 255)))
                g.DrawString(hudText, fHud, bHud, 8, 6);
        }

        // Cached GDI+ pens and pass order for toolpath rendering (avoids 4 native Pen allocations per frame).
        private static readonly int[] ToolpathPassOrder = new int[] { 2, 0, 3, 1 };
        private static readonly Pen tpPartPen2D = new Pen(Color.FromArgb(95, 165, 255), 2F);
        private static readonly Pen tpRapidPen2D = CreateDashedPen(Color.FromArgb(145, 155, 170), 1.2F);
        private static readonly Pen tpLeadPen2D = new Pen(Color.FromArgb(255, 200, 75), 1.8F);
        private static readonly Pen tpCutPen2D = new Pen(Color.FromArgb(80, 240, 180), 2.1F);
        private static readonly Pen tpPartPen3D = new Pen(Color.FromArgb(95, 165, 255), 1.8F);
        private static readonly Pen tpRapidPen3D = CreateDashedPen(Color.FromArgb(135, 145, 165), 1.1F);

        private static Pen CreateDashedPen(Color col, float width)
        {
            Pen p = new Pen(col, width);
            p.DashStyle = DashStyle.Dash;
            return p;
        }

        public static void DrawToolpathPasses2D(Graphics g, List<ToolpathSeg> segs, double ox, double oy, double scale)
        {
            if (segs == null || segs.Count == 0) return;
            for (int p = 0; p < ToolpathPassOrder.Length; p++)
            {
                int k = ToolpathPassOrder[p];
                Pen pn = (k == 2) ? tpPartPen2D : (k == 0 ? tpRapidPen2D : (k == 3 ? tpLeadPen2D : tpCutPen2D));
                for (int i = 0; i < segs.Count; i++)
                {
                    ToolpathSeg s = segs[i];
                    if (s.Kind != k) continue;
                    g.DrawLine(pn, (float)(ox + s.X1 * scale), (float)(oy - s.Y1 * scale),
                                   (float)(ox + s.X2 * scale), (float)(oy - s.Y2 * scale));
                }
            }
        }

        public static void DrawToolpathPasses3D(
            Graphics g, List<ToolpathSeg> segs,
            double mCx, double mCy, double mCz, double zMul,
            double mScale, double mOx, double mOy,
            double cyaw, double syaw, double cp, double sp)
        {
            if (segs == null || segs.Count == 0) return;
            for (int p = 0; p < ToolpathPassOrder.Length; p++)
            {
                int k = ToolpathPassOrder[p];
                Pen pn = (k == 2) ? tpPartPen3D : (k == 0 ? tpRapidPen3D : (k == 3 ? tpLeadPen2D : tpCutPen2D));
                for (int i = 0; i < segs.Count; i++)
                {
                    ToolpathSeg s = segs[i];
                    if (s.Kind != k) continue;
                    double x1 = s.X1 - mCx, y1 = s.Y1 - mCy, z1 = (s.Z1 - mCz) * zMul;
                    double x2 = s.X2 - mCx, y2 = s.Y2 - mCy, z2 = (s.Z2 - mCz) * zMul;
                    double rx1 = x1 * cyaw - y1 * syaw, ry1 = x1 * syaw + y1 * cyaw, rz1 = z1 * cp + ry1 * sp;
                    double rx2 = x2 * cyaw - y2 * syaw, ry2 = x2 * syaw + y2 * cyaw, rz2 = z2 * cp + ry2 * sp;
                    g.DrawLine(pn, (float)(mOx + rx1 * mScale), (float)(mOy - rz1 * mScale),
                                   (float)(mOx + rx2 * mScale), (float)(mOy - rz2 * mScale));
                }
            }
        }

        private void BtnMillSave_Click(object sender, EventArgs e)
        {
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Filter = "NcStudio G-code (*.nc)|*.nc";
                sfd.InitialDirectory = main.GetAppDir();
                sfd.FileName = (cbOp.SelectedIndex == 0) ? "chamfer45.nc" : (cbOp.SelectedIndex == 1 ? "facemill.nc" : (cbOp.SelectedIndex == 2 ? "helical_bore.nc" : "operation.nc"));
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    main.SaveGCodeToFile(sfd.FileName, tbMillCode.Text);
                    if (lblMillStatus != null) lblMillStatus.Text = "Сохранено: " + Path.GetFileName(sfd.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Ошибка записи файла:\r\n" + ex.Message, "Сохранение G-кода", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void BtnMillOpenNc_Click(object sender, EventArgs e)
        {
            try
            {
                string fname = (cbOp.SelectedIndex == 0) ? "chamfer45.nc" : (cbOp.SelectedIndex == 1 ? "facemill.nc" : "operation.nc");
                string full = Path.Combine(main.GetAppDir(), fname);
                main.SaveGCodeToFile(full, tbMillCode.Text);
                string msg;
                main.OpenFileInNcStudio(full, out msg);
                if (msg.Length > 0 && lblMillStatus != null) lblMillStatus.Text = msg;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка записи/открытия файла:\r\n" + ex.Message, "Открытие в NcStudio", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void BtnMillRunDll_Click(object sender, EventArgs e)
        {
            if (tbMillCode.Text.Contains("' ERROR:"))
            {
                MessageBox.Show("В сгенерированной программе обнаружена ошибка (' ERROR:).\r\nИсправьте параметры операции перед запуском!",
                    "Запуск заблокирован", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (cbOp.SelectedIndex == 0 && lastChamferTooLarge)
            {
                if (MessageBox.Show("Требуемый радиус фасочной фрезы БОЛЬШЕ радиуса инструмента!\r\nВсё равно продолжить?",
                    "Предупреждение о фрезе", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;
            }
            if (ParseM(tbSpindle, 12000) <= 0)
            {
                if (MessageBox.Show("Обороты S = 0 (шпиндель ВЫКЛЮЧЕН)!\r\nЗапустить траекторию без вращения шпинделя?",
                    "Шпиндель выключен", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;
            }
            string statusOut;
            bool runOk = main.RunMillGCodeViaBridge(tbMillCode.Text, delegate { BtnMillOpenNc_Click(sender, e); }, out statusOut);
            if (lblMillStatus != null)
                lblMillStatus.Text = runOk ? "DLL: фрезеровка запущена!" : (statusOut.Length > 0 ? statusOut : lblMillStatus.Text);
        }
    }
}
