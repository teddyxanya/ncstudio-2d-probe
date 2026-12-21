using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace NcStudioProbeGen
{
    public class UnifiedWorkspaceForm : Form
    {
        private MainForm main;
        private PartProject project = new PartProject();
        private ScanForm scanForm;
        private MillForm millForm;

        private bool isCamMode = true;
        private bool suppressWpSync = false;
        private bool suppressOpList = false;
        private bool outerSplitInit = false;
        private bool rightSplitInit = false;
        private int selectedOpIndex = 0;

        // Left pane
        private SplitContainer splitOuter;
        private Button btnModeCmm, btnModeCam;
        private Panel pnlCmmHost, pnlCamHost, pnlOpEditorHost;
        private GroupBox gbWorkpiece, gbProjectOps;
        private TextBox tbWpX, tbWpY, tbWpZ, tbWpWidthX, tbWpLengthY, tbWpThick, tbWpAngle;
        private ComboBox cbWpOrigin, cbWpShape;
        private CheckBox chkWpRot;
        private Button btnWpProbeAngle;
        private CheckedListBox lstProjectOps;
        private ContextMenuStrip addOpMenu;

        // Right pane (unified canvas + G-code)
        private SplitContainer splitRight;
        private ComboBox cbViewMode;
        private CheckBox chkShowRest, chkZExag, chkShowKmm, chkWholeProject;
        private BufferedPanel pnlCanvas;
        private Label lblProjectStatus, lblProjectStats;
        private TextBox tbProjectCode;
        private ToolTip wsTip = new ToolTip();

        // Viewport state
        private double viewZoom = 1.0, viewPanX = 0.0, viewPanY = 0.0;
        private double viewYaw = -0.65, viewPitch = 0.58;
        private bool isDragging3D = false, isPanning = false;
        private Point dragLastPt;

        private CamGenResult lastGenResult = null;
        private System.Windows.Forms.Timer regenTimer;

        public ScanForm ScanHostForm { get { return scanForm; } }
        public MillForm MillHostForm { get { return millForm; } }
        public PartProject Project { get { return project; } }
        public bool IsCamMode { get { return isCamMode; } }

        public UnifiedWorkspaceForm(MainForm owner)
        {
            main = owner;
            CamOperation initialOp = CamOperation.CreateDefault(CamOpKind.Chamfer45);
            project.AddOperation(initialOp);

            InitWorkspaceUI();

            regenTimer = new System.Windows.Forms.Timer();
            regenTimer.Interval = 90;
            regenTimer.Tick += delegate {
                regenTimer.Stop();
                RefreshProjectGeneration();
            };

            SyncWorkpieceToUi();
            RefreshOpsList(0);
            millForm.LoadOperation(project.Operations[0], project.Workpiece);
            SwitchSubMode(false);
            RefreshProjectGeneration();
        }

        public void RequestStop()
        {
            if (scanForm != null && !scanForm.IsDisposed) scanForm.RequestStop();
            if (millForm != null && !millForm.IsDisposed) millForm.RequestStop();
        }

        public void StopAndDispose()
        {
            if (regenTimer != null)
            {
                regenTimer.Stop();
                regenTimer.Dispose();
                regenTimer = null;
            }
            if (lastGenResult != null && lastGenResult.RestBitmap != null)
            {
                lastGenResult.RestBitmap.Dispose();
                lastGenResult.RestBitmap = null;
            }
            if (scanForm != null && !scanForm.IsDisposed) scanForm.StopAndDispose();
            if (millForm != null && !millForm.IsDisposed) millForm.StopAndDispose();
            if (wsTip != null) { wsTip.Dispose(); wsTip = null; }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            StopAndDispose();
            base.OnFormClosing(e);
        }

        public void CollectSettingsDict(Dictionary<string, string> dst)
        {
            if (dst == null) return;
            if (millForm != null && !millForm.IsDisposed)
            {
                millForm.FlushPendingEdits();
                millForm.CollectSettingsDict(dst);
            }
            dst["mill_part_thick"] = project.Workpiece.Thickness.ToString("0.###", CultureInfo.InvariantCulture);
            dst["mill_part_angle"] = project.Workpiece.AngleDeg.ToString("0.00", CultureInfo.InvariantCulture);
            dst["mill_apply_angle"] = project.Workpiece.ApplyRotation ? "1" : "0";
        }

        public void ApplySettingsDict(Dictionary<string, string> src)
        {
            if (millForm == null || millForm.IsDisposed || src == null || src.Count == 0) return;
            millForm.ApplySettingsDict(src);
            if (project.Operations.Count > 0 && millForm.BoundOperation != null)
            {
                project.Operations[0] = millForm.BoundOperation;
                if (millForm.BoundWorkpiece != null)
                    project.Workpiece = millForm.BoundWorkpiece.Clone();

                // Explicitly preserve workpiece keys even in HostedMode
                string v;
                double d;
                if (src.TryGetValue("mill_part_thick", out v) && double.TryParse(v.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d >= 0.1)
                    project.Workpiece.Thickness = d;
                if (src.TryGetValue("mill_part_angle", out v) && double.TryParse(v.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                    project.Workpiece.AngleDeg = d;
                if (src.TryGetValue("mill_apply_angle", out v))
                    project.Workpiece.ApplyRotation = (v == "1");

                selectedOpIndex = 0;
                SyncWorkpieceToUi();
                RefreshOpsList(0);
                millForm.LoadOperation(project.Operations[0], project.Workpiece);
                RefreshProjectGeneration();
            }
        }

        public void SwitchSubMode(bool camMode)
        {
            isCamMode = camMode;
            if (pnlCmmHost != null) pnlCmmHost.Visible = !camMode;
            if (pnlCamHost != null) pnlCamHost.Visible = camMode;
            if (btnModeCmm != null && btnModeCam != null)
            {
                btnModeCmm.BackColor = !camMode ? Color.FromArgb(37, 99, 235) : Color.FromArgb(30, 36, 48);
                btnModeCmm.ForeColor = !camMode ? Color.White : Color.FromArgb(175, 190, 212);
                btnModeCam.BackColor = camMode ? Color.FromArgb(35, 134, 54) : Color.FromArgb(30, 36, 48);
                btnModeCam.ForeColor = camMode ? Color.White : Color.FromArgb(175, 190, 212);
            }
            if (camMode)
            {
                millForm.RefreshSourcesQuiet();
                RelayoutCamHost();
            }
            if (pnlCanvas != null) pnlCanvas.Invalidate();
        }

        private void InitWorkspaceUI()
        {
            this.Text = "Единое рабочее пространство: КИМ • Проект • Фрезеровка";
            this.DoubleBuffered = true;
            this.BackColor = Color.FromArgb(22, 26, 34);
            this.ForeColor = Color.FromArgb(230, 234, 240);
            this.Font = new Font("Segoe UI", 8.8F);

            splitOuter = new SplitContainer();
            splitOuter.Size = new Size(1100, 600);
            splitOuter.Dock = DockStyle.Fill;
            splitOuter.Orientation = Orientation.Vertical;
            splitOuter.FixedPanel = FixedPanel.Panel1;
            splitOuter.SplitterWidth = 6;
            splitOuter.Panel1MinSize = 355;
            splitOuter.Panel2MinSize = 420;
            splitOuter.BackColor = Color.FromArgb(22, 26, 34);
            splitOuter.SizeChanged += delegate {
                if (!outerSplitInit && splitOuter.Width >= 820)
                {
                    outerSplitInit = true;
                    try
                    {
                        int desired = Math.Max(362, Math.Min(386, (int)(splitOuter.Width * 0.32)));
                        if (splitOuter.Width - desired - splitOuter.SplitterWidth < splitOuter.Panel2MinSize)
                            desired = splitOuter.Width - splitOuter.Panel2MinSize - splitOuter.SplitterWidth;
                        splitOuter.SplitterDistance = Math.Max(splitOuter.Panel1MinSize, desired);
                    }
                    catch { }
                }
            };
            this.Controls.Add(splitOuter);

            // === LEFT PANE: Sub-Mode Switcher + CMM Host / CAM Project Host ===
            Panel pnlSubModes = new Panel();
            pnlSubModes.Dock = DockStyle.Top;
            pnlSubModes.Height = 32;
            pnlSubModes.BackColor = Color.FromArgb(17, 21, 28);
            pnlSubModes.Padding = new Padding(4, 3, 4, 3);

            TableLayoutPanel tlpModes = new TableLayoutPanel();
            tlpModes.Dock = DockStyle.Fill;
            tlpModes.ColumnCount = 2;
            tlpModes.RowCount = 1;
            tlpModes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44F));
            tlpModes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56F));
            tlpModes.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            btnModeCmm = new Button();
            btnModeCmm.Text = "КИМ / Обмер";
            btnModeCmm.Dock = DockStyle.Fill;
            btnModeCmm.Margin = new Padding(0, 0, 3, 0);
            btnModeCmm.FlatStyle = FlatStyle.Flat;
            btnModeCmm.FlatAppearance.BorderSize = 0;
            btnModeCmm.Font = new Font("Segoe UI", 8.6F, FontStyle.Bold);
            btnModeCmm.Click += delegate { SwitchSubMode(false); };

            btnModeCam = new Button();
            btnModeCam.Text = "Проект и Фрезеровка";
            btnModeCam.Dock = DockStyle.Fill;
            btnModeCam.Margin = new Padding(0);
            btnModeCam.FlatStyle = FlatStyle.Flat;
            btnModeCam.FlatAppearance.BorderSize = 0;
            btnModeCam.Font = new Font("Segoe UI", 8.6F, FontStyle.Bold);
            btnModeCam.Click += delegate { SwitchSubMode(true); };

            tlpModes.Controls.Add(btnModeCmm, 0, 0);
            tlpModes.Controls.Add(btnModeCam, 1, 0);
            pnlSubModes.Controls.Add(tlpModes);

            pnlCmmHost = new Panel();
            pnlCmmHost.Dock = DockStyle.Fill;
            pnlCmmHost.BackColor = Color.FromArgb(22, 26, 34);

            scanForm = new ScanForm(main);
            scanForm.HostedMode = true;
            scanForm.TopLevel = false;
            scanForm.FormBorderStyle = FormBorderStyle.None;
            scanForm.Dock = DockStyle.Fill;
            scanForm.ScanDataChanged += delegate {
                if (cbViewMode != null && cbViewMode.SelectedIndex == 2)
                {
                    // Keep heatmap responsive when Z-grid scans run
                }
                if (pnlCanvas != null) pnlCanvas.Invalidate();
            };
            scanForm.TransferToWorkpieceRequested += delegate(MeasuredFeature f) {
                TransferKmmFeatureToWorkpiece(f);
            };
            scanForm.TransferToProjectRequested += delegate(MeasuredFeature f) {
                TransferKmmFeatureToOperation(f);
            };
            pnlCmmHost.Controls.Add(scanForm);
            scanForm.Show();

            pnlCamHost = new Panel();
            pnlCamHost.Dock = DockStyle.Fill;
            pnlCamHost.BackColor = Color.FromArgb(24, 29, 38);
            pnlCamHost.AutoScroll = true;
            pnlCamHost.Padding = new Padding(0, 0, 0, 12);

            BuildWorkpieceCard();
            BuildProjectOpsCard();
            BuildOpEditorHost();

            splitOuter.Panel1.Controls.Add(pnlCamHost);
            splitOuter.Panel1.Controls.Add(pnlCmmHost);
            splitOuter.Panel1.Controls.Add(pnlSubModes);

            // === RIGHT PANE: Unified 2D/3D/Heatmap + Combined G-code ===
            BuildRightUnifiedPane();
        }

        private Label MakeLbl(string text, int x, int y, int w)
        {
            Label l = new Label();
            l.Text = text;
            l.Location = new Point(x, y);
            l.Size = new Size(w, 16);
            l.ForeColor = Color.FromArgb(190, 202, 220);
            l.Font = new Font("Segoe UI", 7.8F);
            return l;
        }

        private TextBox MakeWpTb(string def, int x, int y, int w)
        {
            TextBox tb = new TextBox();
            tb.Text = def;
            tb.Location = new Point(x, y);
            tb.Size = new Size(w, 21);
            tb.BackColor = Color.FromArgb(20, 24, 32);
            tb.ForeColor = Color.White;
            tb.BorderStyle = BorderStyle.FixedSingle;
            tb.TextChanged += delegate {
                if (!suppressWpSync)
                {
                    SyncUiToWorkpiece();
                    ScheduleProjectRegen();
                }
            };
            return tb;
        }

        private void BuildWorkpieceCard()
        {
            gbWorkpiece = new GroupBox();
            gbWorkpiece.Text = "Заготовка и база G54";
            gbWorkpiece.ForeColor = Color.FromArgb(126, 231, 135);
            gbWorkpiece.Location = new Point(8, 6);
            gbWorkpiece.Size = new Size(322, 214);
            gbWorkpiece.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            gbWorkpiece.BackColor = Color.FromArgb(32, 38, 50);
            pnlCamHost.Controls.Add(gbWorkpiece);

            gbWorkpiece.Controls.Add(MakeLbl("G54 X:", 8, 21, 44));
            tbWpX = MakeWpTb("0.000", 52, 18, 60);
            gbWorkpiece.Controls.Add(tbWpX);

            gbWorkpiece.Controls.Add(MakeLbl("Y:", 116, 21, 18));
            tbWpY = MakeWpTb("0.000", 134, 18, 60);
            gbWorkpiece.Controls.Add(tbWpY);

            gbWorkpiece.Controls.Add(MakeLbl("Z верха:", 198, 21, 52));
            tbWpZ = MakeWpTb("0.000", 250, 18, 64);
            gbWorkpiece.Controls.Add(tbWpZ);

            gbWorkpiece.Controls.Add(MakeLbl("Привязка X/Y:", 8, 47, 86));
            cbWpOrigin = new ComboBox();
            cbWpOrigin.DropDownStyle = ComboBoxStyle.DropDownList;
            cbWpOrigin.Location = new Point(96, 44);
            cbWpOrigin.Size = new Size(218, 22);
            cbWpOrigin.BackColor = Color.FromArgb(20, 24, 32);
            cbWpOrigin.ForeColor = Color.White;
            cbWpOrigin.Items.AddRange(new object[] { "Центр заготовки", "Левый нижний угол" });
            cbWpOrigin.SelectedIndex = 0;
            cbWpOrigin.SelectedIndexChanged += delegate {
                if (!suppressWpSync) { SyncUiToWorkpiece(); ScheduleProjectRegen(); }
            };
            gbWorkpiece.Controls.Add(cbWpOrigin);

            gbWorkpiece.Controls.Add(MakeLbl("Форма:", 8, 74, 48));
            cbWpShape = new ComboBox();
            cbWpShape.DropDownStyle = ComboBoxStyle.DropDownList;
            cbWpShape.Location = new Point(56, 71);
            cbWpShape.Size = new Size(124, 22);
            cbWpShape.BackColor = Color.FromArgb(20, 24, 32);
            cbWpShape.ForeColor = Color.White;
            cbWpShape.Items.AddRange(new object[] { "Прямоугольник", "Цилиндр / Круг" });
            cbWpShape.SelectedIndex = 0;
            cbWpShape.SelectedIndexChanged += delegate {
                if (tbWpLengthY != null) tbWpLengthY.Enabled = (cbWpShape.SelectedIndex == 0);
                if (!suppressWpSync) { SyncUiToWorkpiece(); ScheduleProjectRegen(); }
            };
            gbWorkpiece.Controls.Add(cbWpShape);

            gbWorkpiece.Controls.Add(MakeLbl("Толщина H:", 186, 74, 68));
            tbWpThick = MakeWpTb("10.0", 254, 71, 60);
            gbWorkpiece.Controls.Add(tbWpThick);

            gbWorkpiece.Controls.Add(MakeLbl("Габарит X / Ø:", 8, 102, 82));
            tbWpWidthX = MakeWpTb("100.0", 90, 99, 64);
            gbWorkpiece.Controls.Add(tbWpWidthX);

            gbWorkpiece.Controls.Add(MakeLbl("Габарит Y:", 162, 102, 64));
            tbWpLengthY = MakeWpTb("60.0", 228, 99, 86);
            gbWorkpiece.Controls.Add(tbWpLengthY);

            chkWpRot = new CheckBox();
            chkWpRot.Text = "Поворот ∠ (°):";
            chkWpRot.Checked = false;
            chkWpRot.Location = new Point(8, 128);
            chkWpRot.Size = new Size(106, 22);
            chkWpRot.Font = new Font("Segoe UI", 7.8F);
            chkWpRot.ForeColor = Color.FromArgb(228, 236, 250);
            chkWpRot.CheckedChanged += delegate {
                if (!suppressWpSync) { SyncUiToWorkpiece(); ScheduleProjectRegen(); }
            };
            gbWorkpiece.Controls.Add(chkWpRot);

            tbWpAngle = MakeWpTb("0.00", 116, 128, 56);
            gbWorkpiece.Controls.Add(tbWpAngle);

            btnWpProbeAngle = new Button();
            btnWpProbeAngle.Text = "Замер ∠";
            btnWpProbeAngle.Location = new Point(176, 127);
            btnWpProbeAngle.Size = new Size(72, 23);
            btnWpProbeAngle.BackColor = Color.FromArgb(35, 96, 118);
            btnWpProbeAngle.ForeColor = Color.White;
            btnWpProbeAngle.FlatStyle = FlatStyle.Flat;
            btnWpProbeAngle.Font = new Font("Segoe UI", 7.7F, FontStyle.Bold);
            btnWpProbeAngle.Click += delegate {
                millForm.ProbeAngleInteractive(this, delegate(double ang, bool en) {
                    ApplyProbedPartAngle(ang, en);
                });
            };
            gbWorkpiece.Controls.Add(btnWpProbeAngle);

            Button btnWpReset = new Button();
            btnWpReset.Text = "0,0,0";
            btnWpReset.Location = new Point(252, 127);
            btnWpReset.Size = new Size(62, 23);
            btnWpReset.BackColor = Color.FromArgb(46, 56, 74);
            btnWpReset.ForeColor = Color.White;
            btnWpReset.FlatStyle = FlatStyle.Flat;
            btnWpReset.Font = new Font("Segoe UI", 7.7F, FontStyle.Bold);
            btnWpReset.Click += delegate {
                suppressWpSync = true;
                project.Workpiece.BaseX = 0.0;
                project.Workpiece.BaseY = 0.0;
                project.Workpiece.ZTop = 0.0;
                SyncWorkpieceToUi();
                suppressWpSync = false;
                millForm.SyncWorkpieceToControls();
                RefreshProjectGeneration();
            };
            gbWorkpiece.Controls.Add(btnWpReset);

            // Row of workpiece transfer buttons
            Button btnWpDro = MakeWpSmallBtn("Взять DRO", 8, 158, 92, Color.FromArgb(38, 72, 118));
            btnWpDro.Click += delegate {
                double dx, dy, dz;
                if (main != null && main.TryGetLiveDro(out dx, out dy, out dz))
                {
                    suppressWpSync = true;
                    project.Workpiece.BaseX = dx;
                    project.Workpiece.BaseY = dy;
                    project.Workpiece.ZTop = dz;
                    SyncWorkpieceToUi();
                    suppressWpSync = false;
                    millForm.SyncWorkpieceToControls();
                    RefreshProjectGeneration();
                }
                else
                {
                    MessageBox.Show("DLL-мост не подключён — не удалось прочитать DRO.", "Взять DRO", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };

            Button btnWpCorners = MakeWpSmallBtn("По углам", 104, 158, 96, Color.FromArgb(35, 96, 118));
            btnWpCorners.Click += BtnWpCorners_Click;

            Button btnWpFromKmm = MakeWpSmallBtn("Из обмера КИМ", 204, 158, 110, Color.FromArgb(46, 98, 72));
            btnWpFromKmm.Click += delegate {
                MeasuredFeature f = (scanForm != null) ? scanForm.ActiveFeature : null;
                if (f == null || !f.Valid)
                {
                    List<MeasuredFeature> list = main.GetLastFeatures();
                    for (int i = list.Count - 1; i >= 0; i--)
                        if (list[i].Valid) { f = list[i]; break; }
                }
                if (f == null || !f.Valid)
                {
                    MessageBox.Show("Нет замеренного элемента в КИМ. Сначала обмерьте деталь во вкладке «КИМ / Обмер».", "Из обмера КИМ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                TransferKmmFeatureToWorkpiece(f);
            };

            Label lWpHint = MakeLbl("Габариты и угол едины для всех операций проекта", 8, 188, 306);
            lWpHint.ForeColor = Color.FromArgb(150, 175, 205);
            lWpHint.Font = new Font("Segoe UI", 7.4F);

            gbWorkpiece.Controls.AddRange(new Control[] { btnWpDro, btnWpCorners, btnWpFromKmm, lWpHint });
        }

        private Button MakeWpSmallBtn(string txt, int x, int y, int w, Color bg)
        {
            Button b = new Button();
            b.Text = txt;
            b.Location = new Point(x, y);
            b.Size = new Size(w, 25);
            b.BackColor = bg;
            b.ForeColor = Color.White;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.Font = new Font("Segoe UI", 7.7F, FontStyle.Bold);
            return b;
        }

        private void BuildProjectOpsCard()
        {
            gbProjectOps = new GroupBox();
            gbProjectOps.Text = "Операции проекта";
            gbProjectOps.ForeColor = Color.FromArgb(255, 209, 102);
            gbProjectOps.Location = new Point(8, 226);
            gbProjectOps.Size = new Size(322, 138);
            gbProjectOps.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            gbProjectOps.BackColor = Color.FromArgb(32, 38, 50);
            pnlCamHost.Controls.Add(gbProjectOps);

            addOpMenu = new ContextMenuStrip();
            addOpMenu.Items.Add("Отверстие одиночное", null, delegate { AddNewOperation(CamOpKind.HoleSingle); });
            addOpMenu.Items.Add("Сетка отверстий (X×Y)", null, delegate { AddNewOperation(CamOpKind.HoleGrid); });
            addOpMenu.Items.Add("Отверстия по окружности (PCD)", null, delegate { AddNewOperation(CamOpKind.HoleCircle); });
            addOpMenu.Items.Add("Паз (прямой / под углом)", null, delegate { AddNewOperation(CamOpKind.Slot); });
            addOpMenu.Items.Add("Прямоугольный карман", null, delegate { AddNewOperation(CamOpKind.RectPocket); });
            addOpMenu.Items.Add("Фаска 45°", null, delegate { AddNewOperation(CamOpKind.Chamfer45); });
            addOpMenu.Items.Add("Торцовка плоскости", null, delegate { AddNewOperation(CamOpKind.FaceMill); });
            addOpMenu.Items.Add("Произвольный контур", null, delegate { AddNewOperation(CamOpKind.Contour); });
            addOpMenu.Items.Add(new ToolStripSeparator());
            addOpMenu.Items.Add("Импорт DXF в проект...", null, delegate { ImportDxfViaDialog(); });

            Button btnAddOp = MakeWpSmallBtn("+ Добавить ▾", 8, 18, 96, Color.FromArgb(35, 134, 54));
            btnAddOp.Click += delegate { addOpMenu.Show(btnAddOp, new Point(0, btnAddOp.Height)); };

            Button btnDupOp = MakeWpSmallBtn("Дубл.", 108, 18, 54, Color.FromArgb(46, 72, 112));
            btnDupOp.Click += delegate { DuplicateSelectedOperation(); };

            Button btnUpOp = MakeWpSmallBtn("▲", 166, 18, 36, Color.FromArgb(46, 56, 74));
            btnUpOp.Click += delegate { MoveSelectedOperation(-1); };

            Button btnDownOp = MakeWpSmallBtn("▼", 206, 18, 36, Color.FromArgb(46, 56, 74));
            btnDownOp.Click += delegate { MoveSelectedOperation(1); };

            Button btnDelOp = MakeWpSmallBtn("Удалить", 246, 18, 68, Color.FromArgb(118, 48, 56));
            btnDelOp.Click += delegate { DeleteSelectedOperation(); };

            lstProjectOps = new CheckedListBox();
            lstProjectOps.Location = new Point(8, 48);
            lstProjectOps.Size = new Size(306, 82);
            lstProjectOps.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lstProjectOps.CheckOnClick = false;
            lstProjectOps.IntegralHeight = false;
            lstProjectOps.BackColor = Color.FromArgb(18, 22, 29);
            lstProjectOps.ForeColor = Color.White;
            lstProjectOps.BorderStyle = BorderStyle.FixedSingle;
            lstProjectOps.Font = new Font("Segoe UI", 8.2F);
            lstProjectOps.SelectedIndexChanged += delegate {
                if (suppressOpList) return;
                int idx = lstProjectOps.SelectedIndex;
                if (idx >= 0 && idx < project.Operations.Count && idx != selectedOpIndex)
                {
                    if (millForm != null && !millForm.IsDisposed) millForm.FlushPendingEdits();
                    selectedOpIndex = idx;
                    millForm.LoadOperation(project.Operations[idx], project.Workpiece);
                    if (chkWholeProject != null && !chkWholeProject.Checked)
                        RefreshProjectGeneration();
                }
            };
            lstProjectOps.ItemCheck += delegate(object s, ItemCheckEventArgs ice) {
                if (suppressOpList) return;
                int idx = ice.Index;
                if (idx >= 0 && idx < project.Operations.Count)
                {
                    project.Operations[idx].Enabled = (ice.NewValue == CheckState.Checked);
                    ScheduleProjectRegen();
                }
            };

            gbProjectOps.Controls.AddRange(new Control[] { btnAddOp, btnDupOp, btnUpOp, btnDownOp, btnDelOp, lstProjectOps });
        }

        private void BuildOpEditorHost()
        {
            pnlOpEditorHost = new Panel();
            pnlOpEditorHost.Location = new Point(4, 370);
            pnlOpEditorHost.Size = new Size(330, 560);
            pnlOpEditorHost.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            pnlOpEditorHost.BackColor = Color.FromArgb(31, 37, 50);
            pnlCamHost.Controls.Add(pnlOpEditorHost);

            millForm = new MillForm(main);
            millForm.HostedMode = true;
            millForm.TopLevel = false;
            millForm.FormBorderStyle = FormBorderStyle.None;
            millForm.Dock = DockStyle.Fill;
            millForm.OperationChanged += delegate {
                UpdateSelectedOpListTitle();
                ScheduleProjectRegen();
            };
            millForm.ContentHeightChanged += delegate {
                RelayoutCamHost();
            };
            pnlOpEditorHost.Controls.Add(millForm);
            millForm.Show();
        }

        private void RelayoutCamHost()
        {
            if (pnlOpEditorHost == null || millForm == null || gbProjectOps == null) return;
            int targetTop = gbProjectOps.Bottom + 6;
            int targetH = Math.Max(340, millForm.GetContentBottom());
            if (pnlOpEditorHost.Top != targetTop) pnlOpEditorHost.Top = targetTop;
            if (pnlOpEditorHost.Height != targetH) pnlOpEditorHost.Height = targetH;
        }

        public void InvalidateCanvas()
        {
            if (pnlCanvas != null && !pnlCanvas.IsDisposed) pnlCanvas.Invalidate();
        }

        private void BuildRightUnifiedPane()
        {
            splitRight = new SplitContainer();
            splitRight.Size = new Size(720, 560);
            splitRight.Dock = DockStyle.Fill;
            splitRight.Orientation = Orientation.Horizontal;
            splitRight.FixedPanel = FixedPanel.Panel2;
            splitRight.SplitterWidth = 6;
            splitRight.Panel1MinSize = 180;
            splitRight.Panel2MinSize = 150;
            splitRight.BackColor = Color.FromArgb(22, 26, 34);
            splitRight.SizeChanged += delegate {
                if (!rightSplitInit && splitRight.Height >= 360)
                {
                    rightSplitInit = true;
                    try
                    {
                        int desiredBottom = Math.Max(180, Math.Min(230, (int)(splitRight.Height * 0.40)));
                        int dist = splitRight.Height - desiredBottom - splitRight.SplitterWidth;
                        splitRight.SplitterDistance = Math.Max(splitRight.Panel1MinSize, dist);
                    }
                    catch { }
                }
            };
            splitOuter.Panel2.Padding = new Padding(4, 6, 8, 8);
            splitOuter.Panel2.Controls.Add(splitRight);

            // Top: View Header + Unified Canvas
            Panel pnlVisHeader = new Panel();
            pnlVisHeader.Dock = DockStyle.Top;
            pnlVisHeader.Height = 30;
            pnlVisHeader.BackColor = Color.FromArgb(26, 32, 44);
            pnlVisHeader.Padding = new Padding(4, 3, 4, 3);

            cbViewMode = new ComboBox();
            cbViewMode.DropDownStyle = ComboBoxStyle.DropDownList;
            cbViewMode.Dock = DockStyle.Fill;
            cbViewMode.BackColor = Color.FromArgb(20, 24, 32);
            cbViewMode.ForeColor = Color.White;
            cbViewMode.Items.AddRange(new object[] {
                "2D Проект + КИМ",
                "3D Сборка + Траектория",
                "Тепловая карта Z (КИМ)"
            });
            cbViewMode.SelectedIndex = 0;
            cbViewMode.SelectedIndexChanged += delegate {
                if (chkZExag != null) chkZExag.Enabled = (cbViewMode.SelectedIndex == 1 || cbViewMode.SelectedIndex == 2);
                if (pnlCanvas != null) pnlCanvas.Invalidate();
            };

            FlowLayoutPanel flpVisRight = new FlowLayoutPanel();
            flpVisRight.Dock = DockStyle.Right;
            flpVisRight.Width = 392;
            flpVisRight.FlowDirection = FlowDirection.LeftToRight;
            flpVisRight.WrapContents = false;
            flpVisRight.Padding = new Padding(4, 1, 0, 0);

            chkShowRest = MakeHeaderChk("Недорез", true, 74, Color.FromArgb(255, 145, 125));
            chkZExag = MakeHeaderChk("Z×3", false, 48, Color.FromArgb(200, 220, 245));
            chkZExag.Enabled = false;
            chkShowKmm = MakeHeaderChk("Показать КИМ", true, 106, Color.FromArgb(140, 225, 180));
            chkWholeProject = MakeHeaderChk("Весь проект", true, 96, Color.FromArgb(255, 215, 130));
            chkWholeProject.CheckedChanged += delegate { RefreshProjectGeneration(); };

            Button btnResetView = new Button();
            btnResetView.Text = "1:1";
            btnResetView.Size = new Size(40, 22);
            btnResetView.Margin = new Padding(2, 0, 0, 0);
            btnResetView.BackColor = Color.FromArgb(46, 56, 74);
            btnResetView.ForeColor = Color.White;
            btnResetView.FlatStyle = FlatStyle.Flat;
            btnResetView.FlatAppearance.BorderSize = 0;
            btnResetView.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            btnResetView.Click += delegate {
                viewZoom = 1.0; viewPanX = 0.0; viewPanY = 0.0;
                viewYaw = -0.65; viewPitch = 0.58;
                if (pnlCanvas != null) pnlCanvas.Invalidate();
            };

            flpVisRight.Controls.AddRange(new Control[] { chkShowRest, chkZExag, chkShowKmm, chkWholeProject, btnResetView });
            pnlVisHeader.Controls.Add(cbViewMode);
            pnlVisHeader.Controls.Add(flpVisRight);

            pnlCanvas = new BufferedPanel();
            pnlCanvas.Dock = DockStyle.Fill;
            pnlCanvas.BackColor = Color.FromArgb(16, 20, 27);
            pnlCanvas.BorderStyle = BorderStyle.FixedSingle;
            pnlCanvas.Paint += PnlCanvas_Paint;
            pnlCanvas.MouseEnter += delegate { if (!pnlCanvas.Focused && !(this.ActiveControl is TextBox)) pnlCanvas.Focus(); };
            pnlCanvas.MouseWheel += delegate(object s, MouseEventArgs me) {
                double factor = (me.Delta > 0) ? 1.15 : (1.0 / 1.15);
                viewZoom *= factor;
                if (viewZoom < 0.2) viewZoom = 0.2;
                if (viewZoom > 25.0) viewZoom = 25.0;
                pnlCanvas.Invalidate();
            };
            pnlCanvas.MouseDown += delegate(object s, MouseEventArgs me) {
                if (!pnlCanvas.Focused) pnlCanvas.Focus();
                if (cbViewMode.SelectedIndex == 1 && me.Button == MouseButtons.Left)
                {
                    isDragging3D = true;
                    dragLastPt = me.Location;
                }
                else if (me.Button == MouseButtons.Right || me.Button == MouseButtons.Middle || (cbViewMode.SelectedIndex != 1 && me.Button == MouseButtons.Left))
                {
                    isPanning = true;
                    dragLastPt = me.Location;
                }
            };
            pnlCanvas.MouseMove += delegate(object s, MouseEventArgs me) {
                if (isDragging3D)
                {
                    viewYaw += (me.X - dragLastPt.X) * 0.011;
                    viewPitch += (me.Y - dragLastPt.Y) * 0.011;
                    if (viewPitch > 1.48) viewPitch = 1.48;
                    if (viewPitch < -1.48) viewPitch = -1.48;
                    dragLastPt = me.Location;
                    pnlCanvas.Invalidate();
                }
                else if (isPanning)
                {
                    viewPanX += (me.X - dragLastPt.X);
                    viewPanY += (me.Y - dragLastPt.Y);
                    dragLastPt = me.Location;
                    pnlCanvas.Invalidate();
                }
            };
            pnlCanvas.MouseUp += delegate { isDragging3D = false; isPanning = false; };
            pnlCanvas.MouseDoubleClick += delegate {
                viewZoom = 1.0; viewPanX = 0.0; viewPanY = 0.0;
                viewYaw = -0.65; viewPitch = 0.58;
                pnlCanvas.Invalidate();
            };

            splitRight.Panel1.Controls.Add(pnlCanvas);
            splitRight.Panel1.Controls.Add(pnlVisHeader);

            // Bottom: 4-button action bar + Status/Stats + G-code
            TableLayoutPanel tlpActions = new TableLayoutPanel();
            tlpActions.Dock = DockStyle.Top;
            tlpActions.Height = 36;
            tlpActions.ColumnCount = 4;
            tlpActions.RowCount = 1;
            tlpActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            tlpActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 29F));
            tlpActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26F));
            tlpActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            tlpActions.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            tlpActions.Padding = new Padding(0, 2, 0, 2);

            Button btnSave = MakeActionBtn("Сохранить .nc", Color.FromArgb(35, 134, 54));
            btnSave.Click += BtnSaveNc_Click;

            Button btnOpenNc = MakeActionBtn("Открыть в NcStudio", Color.FromArgb(31, 92, 168));
            btnOpenNc.Click += BtnOpenNc_Click;

            Button btnRunDll = MakeActionBtn("► Выполнить (DLL)", Color.FromArgb(148, 86, 24));
            btnRunDll.Click += BtnRunDll_Click;

            Button btnCopy = MakeActionBtn("Копировать", Color.FromArgb(52, 60, 76));
            btnCopy.Margin = new Padding(0, 2, 0, 2);
            btnCopy.Click += delegate {
                FlushAllPendingEdits();
                try { Clipboard.SetText(tbProjectCode.Text); lblProjectStatus.Text = "G-код проекта скопирован"; } catch { }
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
            tlpStatus.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48F));
            tlpStatus.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52F));
            tlpStatus.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            lblProjectStatus = new Label();
            lblProjectStatus.Dock = DockStyle.Fill;
            lblProjectStatus.ForeColor = Color.FromArgb(126, 231, 135);
            lblProjectStatus.Text = "Готово";
            lblProjectStatus.TextAlign = ContentAlignment.MiddleLeft;
            lblProjectStatus.AutoEllipsis = true;

            lblProjectStats = new Label();
            lblProjectStats.Dock = DockStyle.Fill;
            lblProjectStats.ForeColor = Color.FromArgb(165, 188, 220);
            lblProjectStats.Font = new Font("Consolas", 8.0F);
            lblProjectStats.TextAlign = ContentAlignment.MiddleRight;
            lblProjectStats.AutoEllipsis = true;

            tlpStatus.Controls.Add(lblProjectStatus, 0, 0);
            tlpStatus.Controls.Add(lblProjectStats, 1, 0);

            tbProjectCode = new TextBox();
            tbProjectCode.Dock = DockStyle.Fill;
            tbProjectCode.Multiline = true;
            tbProjectCode.ReadOnly = true;
            tbProjectCode.WordWrap = false;
            tbProjectCode.ScrollBars = ScrollBars.Both;
            tbProjectCode.Font = new Font("Consolas", 8.8F);
            tbProjectCode.BackColor = Color.FromArgb(14, 18, 25);
            tbProjectCode.ForeColor = Color.FromArgb(166, 227, 161);

            splitRight.Panel2.Controls.Add(tbProjectCode);
            splitRight.Panel2.Controls.Add(tlpStatus);
            splitRight.Panel2.Controls.Add(tlpActions);
        }

        private CheckBox MakeHeaderChk(string txt, bool chk, int w, Color fg)
        {
            CheckBox cb = new CheckBox();
            cb.Text = txt;
            cb.Checked = chk;
            cb.Size = new Size(w, 22);
            cb.Margin = new Padding(2, 0, 2, 0);
            cb.ForeColor = fg;
            cb.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            cb.CheckedChanged += delegate { if (pnlCanvas != null) pnlCanvas.Invalidate(); };
            return cb;
        }

        private Button MakeActionBtn(string txt, Color bg)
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

        private static double ParseD(TextBox tb, double def)
        {
            if (tb == null) return def;
            double v;
            if (double.TryParse(tb.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                return v;
            return def;
        }

        public void SyncWorkpieceToUi()
        {
            WorkpieceSpec wp = project.Workpiece;
            suppressWpSync = true;
            try
            {
                if (tbWpX != null) tbWpX.Text = wp.BaseX.ToString("0.000", CultureInfo.InvariantCulture);
                if (tbWpY != null) tbWpY.Text = wp.BaseY.ToString("0.000", CultureInfo.InvariantCulture);
                if (tbWpZ != null) tbWpZ.Text = wp.ZTop.ToString("0.000", CultureInfo.InvariantCulture);
                if (cbWpOrigin != null) cbWpOrigin.SelectedIndex = (wp.OriginMode == 1) ? 1 : 0;
                if (cbWpShape != null) cbWpShape.SelectedIndex = (wp.Shape == 1) ? 1 : 0;
                if (tbWpWidthX != null) tbWpWidthX.Text = wp.WidthX.ToString("0.###", CultureInfo.InvariantCulture);
                if (tbWpLengthY != null)
                {
                    tbWpLengthY.Text = wp.LengthY.ToString("0.###", CultureInfo.InvariantCulture);
                    tbWpLengthY.Enabled = (wp.Shape == 0);
                }
                if (tbWpThick != null) tbWpThick.Text = wp.Thickness.ToString("0.###", CultureInfo.InvariantCulture);
                if (tbWpAngle != null) tbWpAngle.Text = wp.AngleDeg.ToString("0.00", CultureInfo.InvariantCulture);
                if (chkWpRot != null) chkWpRot.Checked = wp.ApplyRotation;
            }
            finally { suppressWpSync = false; }
        }

        private void SyncUiToWorkpiece()
        {
            WorkpieceSpec wp = project.Workpiece;
            wp.BaseX = ParseD(tbWpX, wp.BaseX);
            wp.BaseY = ParseD(tbWpY, wp.BaseY);
            wp.ZTop = ParseD(tbWpZ, wp.ZTop);
            if (cbWpOrigin != null) wp.OriginMode = (cbWpOrigin.SelectedIndex == 1) ? 1 : 0;
            if (cbWpShape != null) wp.Shape = (cbWpShape.SelectedIndex == 1) ? 1 : 0;
            wp.WidthX = Math.Max(1.0, ParseD(tbWpWidthX, wp.WidthX));
            wp.LengthY = Math.Max(1.0, ParseD(tbWpLengthY, wp.LengthY));
            if (wp.Shape == 1) wp.LengthY = wp.WidthX;
            wp.Thickness = Math.Max(0.1, ParseD(tbWpThick, wp.Thickness));
            wp.AngleDeg = ParseD(tbWpAngle, wp.AngleDeg);
            if (chkWpRot != null) wp.ApplyRotation = chkWpRot.Checked;

            if (millForm != null && !millForm.IsDisposed)
                millForm.BoundWorkpiece = wp;
        }

        public void RefreshOpsList(int selectIdx)
        {
            if (lstProjectOps == null) return;
            suppressOpList = true;
            try
            {
                lstProjectOps.Items.Clear();
                for (int i = 0; i < project.Operations.Count; i++)
                {
                    CamOperation op = project.Operations[i];
                    lstProjectOps.Items.Add((i + 1) + ". " + op.DisplayTitle(), op.Enabled);
                }
                if (project.Operations.Count > 0)
                {
                    if (selectIdx < 0) selectIdx = 0;
                    if (selectIdx >= project.Operations.Count) selectIdx = project.Operations.Count - 1;
                    selectedOpIndex = selectIdx;
                    lstProjectOps.SelectedIndex = selectIdx;
                }
                else
                {
                    selectedOpIndex = -1;
                }
            }
            finally { suppressOpList = false; }
        }

        private void UpdateSelectedOpListTitle()
        {
            if (lstProjectOps == null || selectedOpIndex < 0 || selectedOpIndex >= project.Operations.Count) return;
            if (selectedOpIndex >= lstProjectOps.Items.Count) return;
            string wanted = (selectedOpIndex + 1) + ". " + project.Operations[selectedOpIndex].DisplayTitle();
            if (!string.Equals(lstProjectOps.Items[selectedOpIndex].ToString(), wanted, StringComparison.Ordinal))
            {
                int curSel = lstProjectOps.SelectedIndex;
                suppressOpList = true;
                lstProjectOps.Items[selectedOpIndex] = wanted;
                if (curSel >= 0 && curSel < lstProjectOps.Items.Count)
                    lstProjectOps.SelectedIndex = curSel;
                suppressOpList = false;
            }
        }

        private void FlushAllPendingEdits()
        {
            if (millForm != null && !millForm.IsDisposed) millForm.FlushPendingEdits();
            if (regenTimer != null && regenTimer.Enabled)
            {
                regenTimer.Stop();
                RefreshProjectGeneration();
            }
        }

        public void AddNewOperation(CamOpKind kind)
        {
            if (millForm != null && !millForm.IsDisposed) millForm.FlushPendingEdits();
            CamOperation op = CamOperation.CreateDefault(kind);
            if (kind == CamOpKind.FaceMill || kind == CamOpKind.Chamfer45)
            {
                op.WidthX = project.Workpiece.WidthX;
                op.WidthY = project.Workpiece.LengthY;
            }
            project.AddOperation(op);
            int idx = project.Operations.Count - 1;
            RefreshOpsList(idx);
            millForm.LoadOperation(op, project.Workpiece);
            RefreshProjectGeneration();
        }

        private void DuplicateSelectedOperation()
        {
            if (selectedOpIndex < 0 || selectedOpIndex >= project.Operations.Count) return;
            if (millForm != null && !millForm.IsDisposed) millForm.FlushPendingEdits();
            CamOperation copy = project.Operations[selectedOpIndex].Clone();
            copy.Id = 0;
            copy.Name = string.IsNullOrEmpty(copy.Name) ? "" : (copy.Name + " (копия)");
            project.AddOperation(copy);
            int idx = project.Operations.Count - 1;
            RefreshOpsList(idx);
            millForm.LoadOperation(copy, project.Workpiece);
            RefreshProjectGeneration();
        }

        private void MoveSelectedOperation(int dir)
        {
            if (selectedOpIndex < 0 || selectedOpIndex >= project.Operations.Count) return;
            int dst = selectedOpIndex + dir;
            if (dst < 0 || dst >= project.Operations.Count) return;
            if (millForm != null && !millForm.IsDisposed) millForm.FlushPendingEdits();
            CamOperation tmp = project.Operations[selectedOpIndex];
            project.Operations[selectedOpIndex] = project.Operations[dst];
            project.Operations[dst] = tmp;
            RefreshOpsList(dst);
            millForm.LoadOperation(project.Operations[dst], project.Workpiece);
            RefreshProjectGeneration();
        }

        private void DeleteSelectedOperation()
        {
            if (selectedOpIndex < 0 || selectedOpIndex >= project.Operations.Count) return;
            if (millForm != null && !millForm.IsDisposed) millForm.FlushPendingEdits();
            project.Operations.RemoveAt(selectedOpIndex);
            int nextIdx = Math.Min(selectedOpIndex, project.Operations.Count - 1);
            RefreshOpsList(nextIdx);
            if (nextIdx >= 0)
                millForm.LoadOperation(project.Operations[nextIdx], project.Workpiece);
            RefreshProjectGeneration();
        }

        private void ImportDxfViaDialog()
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Filter = "AutoCAD ASCII DXF (*.dxf)|*.dxf|Все файлы (*.*)|*.*";
                if (main != null) ofd.InitialDirectory = main.GetAppDir();
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                bool shift = (MessageBox.Show("Сдвинуть контуры DXF к локальному нулю (0,0)?\r\n«Да» — выровнять левый нижний угол в (0,0).\r\n«Нет» — сохранить исходные координаты DXF.",
                    "Импорт DXF в проект", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes);
                DxfImportResult res = DxfImporter.ParseFile(ofd.FileName, shift);
                if (!res.Success)
                {
                    MessageBox.Show(res.ErrorMessage, "Импорт DXF", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                ImportDxfToProject(res, shift);
                MessageBox.Show(res.Notice, "Импорт DXF", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        public void ImportDxfToProject(DxfImportResult dxf, bool shifted)
        {
            if (dxf == null || !dxf.Success || dxf.Contours.Count == 0) return;
            if (millForm != null && !millForm.IsDisposed) millForm.FlushPendingEdits();
            int firstAdded = project.Operations.Count;
            for (int i = 0; i < dxf.Contours.Count; i++)
            {
                CamOperation op = CamOperation.CreateDefault(CamOpKind.Contour);
                op.Contour = dxf.Contours[i].Clone();
                op.Name = dxf.Contours[i].Name;
                project.AddOperation(op);
            }
            SwitchSubMode(true);
            RefreshOpsList(firstAdded);
            millForm.LoadOperation(project.Operations[firstAdded], project.Workpiece);
            RefreshProjectGeneration();
        }

        private void BtnWpCorners_Click(object sender, EventArgs e)
        {
            bool isInt;
            List<ScanPoint> list;
            MeasuredFeature nf;
            if (!ScanForm.ShowCornersDialog(this, main, false, "Применить к заготовке", out isInt, out list, out nf))
                return;
            TransferKmmFeatureToWorkpiece(nf);
        }

        public void TransferKmmFeatureToWorkpiece(MeasuredFeature f)
        {
            if (f == null || !f.Valid) return;
            project.TransferFeatureToWorkpiece(f);
            SyncWorkpieceToUi();
            millForm.SyncWorkpieceToControls();
            SwitchSubMode(true);
            RefreshProjectGeneration();
            if (lblProjectStatus != null)
                lblProjectStatus.Text = "Заготовка обновлена из КИМ: " + f.Name;
        }

        public void TransferKmmFeatureToOperation(MeasuredFeature f)
        {
            if (millForm != null && !millForm.IsDisposed) millForm.FlushPendingEdits();
            if (f == null || !f.Valid)
            {
                // Fallback: import scan contour if no valid single feature
                List<ScanPoint> pts = main.GetLastScanPoints();
                if (pts != null && pts.Count >= 2)
                {
                    CamOperation cop = CamOperation.CreateDefault(CamOpKind.Contour);
                    cop.Contour = new ContourPath();
                    cop.Contour.Name = "КИМ Контур";
                    cop.Contour.Closed = true;
                    for (int i = 0; i < pts.Count; i++)
                    {
                        if (pts[i].DirTag == "Z-") continue;
                        double lx, ly;
                        project.ToWorkpieceLocal(pts[i].X, pts[i].Y, out lx, out ly);
                        cop.Contour.Vertices.Add(new ContourVertex(lx, ly, 0.0));
                    }
                    cop.Contour.StripDuplicateVertices(1e-4);
                    project.AddOperation(cop);
                    int idxC = project.Operations.Count - 1;
                    SwitchSubMode(true);
                    RefreshOpsList(idxC);
                    millForm.LoadOperation(cop, project.Workpiece);
                    RefreshProjectGeneration();
                }
                return;
            }

            if (f.Kind == 2)
            {
                TransferKmmFeatureToWorkpiece(f);
                return;
            }

            List<ScanPoint> scanPts = main.GetLastScanPoints();
            CamOperation op = project.AddOrUpdateOperationFromKmm(f, scanPts);
            if (op == null) return;
            int idx = project.Operations.IndexOf(op);
            if (idx < 0) idx = project.Operations.Count - 1;
            SwitchSubMode(true);
            RefreshOpsList(idx);
            millForm.LoadOperation(op, project.Workpiece);
            RefreshProjectGeneration();
            if (lblProjectStatus != null)
                lblProjectStatus.Text = "В проект добавлена/обновлена операция из КИМ: " + op.DisplayTitle();
        }

        public void ApplyProbedPartAngle(double angleDeg, bool enableRotation)
        {
            project.Workpiece.AngleDeg = angleDeg;
            project.Workpiece.ApplyRotation = enableRotation;
            SyncWorkpieceToUi();
            if (millForm != null && !millForm.IsDisposed)
                millForm.ApplyProbedPartAngle(angleDeg, enableRotation);
            RefreshProjectGeneration();
        }

        private void ScheduleProjectRegen()
        {
            if (millForm != null && !millForm.IsDisposed) millForm.SetWorkpieceContext(project.Workpiece);
            if (regenTimer == null) { RefreshProjectGeneration(); return; }
            regenTimer.Stop();
            regenTimer.Start();
        }

        public void RefreshProjectGeneration()
        {
            List<MeasuredFeature> feats = (main != null) ? main.GetLastFeatures() : new List<MeasuredFeature>();
            List<ScanPoint> pts = (main != null) ? main.GetLastScanPoints() : new List<ScanPoint>();

            int singleIdx = (chkWholeProject != null && !chkWholeProject.Checked) ? selectedOpIndex : -1;

            if (lastGenResult != null && lastGenResult.RestBitmap != null)
            {
                lastGenResult.RestBitmap.Dispose();
                lastGenResult.RestBitmap = null;
            }
            lastGenResult = CamProjectGenerator.Generate(project, feats, pts, singleIdx);

            if (tbProjectCode != null) tbProjectCode.Text = lastGenResult.GCode ?? "";
            if (lblProjectStatus != null)
            {
                string st = lastGenResult.HasError ? lastGenResult.ErrorSummary : lastGenResult.StatusText;
                if (project.Workpiece.ApplyRotation && Math.Abs(project.Workpiece.AngleDeg) > 1e-4 && !st.Contains("∠="))
                    st += string.Format(CultureInfo.InvariantCulture, " | ∠={0:0.00}°", project.Workpiece.AngleDeg);
                if (lastGenResult.DepthWarning)
                    st += " | ⚠ Рез > H!";
                lblProjectStatus.Text = st;
                lblProjectStatus.ForeColor = lastGenResult.HasError
                    ? Color.FromArgb(255, 110, 110)
                    : (lastGenResult.DepthWarning ? Color.FromArgb(255, 195, 85) : Color.FromArgb(126, 231, 135));
            }
            if (lblProjectStats != null)
            {
                string warn = lastGenResult.AnyZeroRpm ? " | [!]S=0" : "";
                if (lastGenResult.DepthWarning) warn += " | ⚠ >H";
                if (lastGenResult.ArcMismatchCount > 0) warn += " | ArcErr=" + lastGenResult.ArcMismatchCount;
                string covStr = (lastGenResult.CoveragePct >= 0.0)
                    ? string.Format(CultureInfo.InvariantCulture, " | Покр: {0:0.0}% | Недор: {1:0.0}%", lastGenResult.CoveragePct, lastGenResult.RestPct)
                    : "";
                lblProjectStats.Text = string.Format(CultureInfo.InvariantCulture,
                    "{0} стр. | {1:0.0} КБ | {2:0.0} мм | ~{3}{4}{5}",
                    lastGenResult.LineCount, lastGenResult.SizeKb, lastGenResult.CutLengthMm, lastGenResult.EstTimeText, warn, covStr);
            }
            if (pnlCanvas != null) pnlCanvas.Invalidate();
        }

        private void PnlCanvas_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int W = pnlCanvas.ClientSize.Width;
            int H = pnlCanvas.ClientSize.Height;
            if (W < 40 || H < 40) return;

            int vm = (cbViewMode != null) ? cbViewMode.SelectedIndex : 0;
            bool zExag = (chkZExag != null && chkZExag.Checked);
            if (vm == 2)
            {
                if (scanForm != null)
                    scanForm.RenderPlot(g, W, H, 2, zExag, viewZoom, viewPanX, viewPanY, viewYaw, viewPitch);
                return;
            }

            if (millForm != null && millForm.IsMillProbing && millForm.MillProbePoints.Count > 0)
            {
                // Live probing overlay
                List<ScanPoint> mpts = millForm.MillProbePoints;
                using (Font fPt = new Font("Consolas", 8.2F, FontStyle.Bold))
                {
                    g.DrawString("Идёт замер щупом: снято точек " + mpts.Count, fPt, Brushes.Gold, 10, 8);
                }
            }

            WorkpieceSpec wp = project.Workpiece;
            List<ToolpathSeg> segs = (lastGenResult != null && lastGenResult.PreviewSegs != null)
                ? lastGenResult.PreviewSegs : new List<ToolpathSeg>();

            // Compute unified bounds: Workpiece + Toolpath + (optional KMM)
            double minX = 0, maxX = 0, minY = 0, maxY = 0, minZ = Math.Min(0.0, wp.ZTop - wp.Thickness), maxZ = Math.Max(0.0, wp.ZTop);
            bool hasAny = false;

            double sx0, sy0, sx1, sy1;
            wp.GetLocalStockBounds(out sx0, out sy0, out sx1, out sy1);
            double rad = wp.AngleDeg * Math.PI / 180.0;
            double cA = Math.Cos(rad), sA = Math.Sin(rad);
            bool rotActive = wp.ApplyRotation && Math.Abs(wp.AngleDeg) > 1e-4;
            double[,] stockCorners = new double[,] { { sx0, sy0 }, { sx1, sy0 }, { sx1, sy1 }, { sx0, sy1 } };
            for (int i = 0; i < 4; i++)
            {
                double rx, ry;
                CamProjectGenerator.RotateXY(stockCorners[i, 0], stockCorners[i, 1], wp.BaseX, wp.BaseY, cA, sA, rotActive, out rx, out ry);
                if (!hasAny) { minX = maxX = rx; minY = maxY = ry; hasAny = true; }
                else
                {
                    if (rx < minX) minX = rx; if (rx > maxX) maxX = rx;
                    if (ry < minY) minY = ry; if (ry > maxY) maxY = ry;
                }
            }
            // Include G54 (0,0)
            if (0 < minX) minX = 0; if (0 > maxX) maxX = 0;
            if (0 < minY) minY = 0; if (0 > maxY) maxY = 0;

            for (int i = 0; i < segs.Count; i++)
            {
                ToolpathSeg s = segs[i];
                if (s.X1 < minX) minX = s.X1; if (s.X1 > maxX) maxX = s.X1;
                if (s.X2 < minX) minX = s.X2; if (s.X2 > maxX) maxX = s.X2;
                if (s.Y1 < minY) minY = s.Y1; if (s.Y1 > maxY) maxY = s.Y1;
                if (s.Y2 < minY) minY = s.Y2; if (s.Y2 > maxY) maxY = s.Y2;
                if (s.Z1 < minZ) minZ = s.Z1; if (s.Z1 > maxZ) maxZ = s.Z1;
                if (s.Z2 < minZ) minZ = s.Z2; if (s.Z2 > maxZ) maxZ = s.Z2;
            }

            bool showKmm = (chkShowKmm != null && chkShowKmm.Checked && scanForm != null);
            if (showKmm)
                scanForm.ComputeKmmBounds(ref minX, ref maxX, ref minY, ref maxY, ref minZ, ref maxZ, ref hasAny);

            string hud = string.Format(CultureInfo.InvariantCulture,
                "Заготовка: {0:0.#}×{1:0.#} H={2:0.#} | База: ({3:0.##}, {4:0.##}, Z{5:0.##}) | Опер.: {6}",
                wp.WidthX, wp.LengthY, wp.Thickness, wp.BaseX, wp.BaseY, wp.ZTop,
                (lastGenResult != null) ? lastGenResult.EnabledOpCount : 0);
            if (rotActive) hud += string.Format(CultureInfo.InvariantCulture, " | ∠={0:0.00}°", wp.AngleDeg);
            if (lastGenResult != null && lastGenResult.CoveragePct >= 0.0)
                hud += string.Format(CultureInfo.InvariantCulture, " | Покр: {0:0.0}%", lastGenResult.CoveragePct);

            if (vm == 1)
            {
                // 3D Assembly + Toolpath
                double mCx = (minX + maxX) * 0.5, mCy = (minY + maxY) * 0.5, mCz = (minZ + maxZ) * 0.5;
                double zMul = zExag ? 3.0 : 1.5;
                double spanX = Math.Max(10.0, maxX - minX);
                double spanY = Math.Max(10.0, maxY - minY);
                double spanZ = Math.Max(4.0, (maxZ - minZ) * zMul);
                double maxD = Math.Max(Math.Max(spanX, spanY), spanZ);
                double mScale = (Math.Min(W - 60, H - 64) / (maxD * 1.25)) * viewZoom;
                double mOx = W * 0.5 + viewPanX, mOy = H * 0.5 + viewPanY;
                double cyaw = Math.Cos(viewYaw), syaw = Math.Sin(viewYaw), cp = Math.Cos(viewPitch), sp = Math.Sin(viewPitch);

                Func<double, double, double, PointF> proj3 = delegate(double px, double py, double pz) {
                    double dx = px - mCx, dy = py - mCy, dz = (pz - mCz) * zMul;
                    double rx = dx * cyaw - dy * syaw, ry = dx * syaw + dy * cyaw, rz = dz * cp + ry * sp;
                    return new PointF((float)(mOx + rx * mScale), (float)(mOy - rz * mScale));
                };

                // Rest bitmap
                if (chkShowRest != null && chkShowRest.Checked && lastGenResult != null && lastGenResult.RestBitmap != null)
                {
                    double tlx, tly, trx, try_, blx, bly;
                    CamProjectGenerator.RotateXY(lastGenResult.RestWorldX0, lastGenResult.RestWorldY1, wp.BaseX, wp.BaseY, cA, sA, rotActive, out tlx, out tly);
                    CamProjectGenerator.RotateXY(lastGenResult.RestWorldX1, lastGenResult.RestWorldY1, wp.BaseX, wp.BaseY, cA, sA, rotActive, out trx, out try_);
                    CamProjectGenerator.RotateXY(lastGenResult.RestWorldX0, lastGenResult.RestWorldY0, wp.BaseX, wp.BaseY, cA, sA, rotActive, out blx, out bly);
                    g.DrawImage(lastGenResult.RestBitmap, new PointF[] { proj3(tlx, tly, wp.ZTop), proj3(trx, try_, wp.ZTop), proj3(blx, bly, wp.ZTop) });
                }

                // Workpiece 3D wireframe
                double zBot = wp.ZTop - wp.Thickness;
                using (Pen wpPen = new Pen(Color.FromArgb(135, 95, 165, 255), 1.3F))
                {
                    wpPen.DashStyle = DashStyle.Dot;
                    if (wp.Shape == 0)
                    {
                        PointF[] topPts = new PointF[4], botPts = new PointF[4];
                        for (int i = 0; i < 4; i++)
                        {
                            double rx, ry;
                            CamProjectGenerator.RotateXY(stockCorners[i, 0], stockCorners[i, 1], wp.BaseX, wp.BaseY, cA, sA, rotActive, out rx, out ry);
                            topPts[i] = proj3(rx, ry, wp.ZTop);
                            botPts[i] = proj3(rx, ry, zBot);
                        }
                        for (int i = 0; i < 4; i++)
                        {
                            int next = (i + 1) % 4;
                            g.DrawLine(wpPen, topPts[i], topPts[next]);
                            g.DrawLine(wpPen, botPts[i], botPts[next]);
                            g.DrawLine(wpPen, topPts[i], botPts[i]);
                        }
                    }
                    else
                    {
                        double r = Math.Max(0.5, wp.WidthX * 0.5);
                        int nSeg = 36;
                        PointF prevT = new PointF(), prevB = new PointF();
                        for (int si = 0; si <= nSeg; si++)
                        {
                            double a = (2.0 * Math.PI * si) / nSeg;
                            PointF curT = proj3(wp.BaseX + r * Math.Cos(a), wp.BaseY + r * Math.Sin(a), wp.ZTop);
                            PointF curB = proj3(wp.BaseX + r * Math.Cos(a), wp.BaseY + r * Math.Sin(a), zBot);
                            if (si > 0) { g.DrawLine(wpPen, prevT, curT); g.DrawLine(wpPen, prevB, curB); }
                            if (si < nSeg && (si % (nSeg / 4) == 0)) g.DrawLine(wpPen, curT, curB);
                            prevT = curT; prevB = curB;
                        }
                    }
                }

                if (showKmm)
                    scanForm.DrawKmmOverlay3D(g, proj3);

                MillForm.DrawToolpathPasses3D(g, segs, mCx, mCy, mCz, zMul, mScale, mOx, mOy, cyaw, syaw, cp, sp);

                PointF pG54 = proj3(0, 0, 0);
                using (Pen zp = new Pen(Color.Gold, 2F))
                using (Font fG54 = new Font("Consolas", 7.6F, FontStyle.Bold))
                {
                    g.DrawLine(zp, pG54.X - 7, pG54.Y, pG54.X + 7, pG54.Y);
                    g.DrawLine(zp, pG54.X, pG54.Y - 7, pG54.X, pG54.Y + 7);
                    g.DrawString("G54 0,0", fG54, Brushes.Gold, pG54.X + 7, pG54.Y - 12);
                }

                using (Font fAx = new Font("Consolas", 7.8F, FontStyle.Bold))
                {
                    float tx = W - 44, ty = H - 40, tl = 22;
                    double ax = 1 * cyaw, ay = 1 * syaw, az = ay * sp;
                    g.DrawLine(Pens.IndianRed, tx, ty, tx + (float)(ax * tl), ty - (float)(az * tl));
                    g.DrawString("X", fAx, Brushes.IndianRed, tx + (float)(ax * (tl + 5)) - 3, ty - (float)(az * (tl + 5)) - 6);
                    ax = -1 * syaw; ay = 1 * cyaw; az = ay * sp;
                    g.DrawLine(Pens.LightGreen, tx, ty, tx + (float)(ax * tl), ty - (float)(az * tl));
                    g.DrawString("Y", fAx, Brushes.LightGreen, tx + (float)(ax * (tl + 5)) - 3, ty - (float)(az * (tl + 5)) - 6);
                    az = 1 * cp;
                    g.DrawLine(Pens.DeepSkyBlue, tx, ty, tx, ty - (float)(az * tl));
                    g.DrawString("Z", fAx, Brushes.DeepSkyBlue, tx - 3, ty - (float)(az * (tl + 5)) - 6);
                }
            }
            else
            {
                // 2D Project + KMM
                double spanX = Math.Max(5.0, maxX - minX);
                double spanY = Math.Max(5.0, maxY - minY);
                int pad = 28;
                double scale = Math.Min((W - pad * 2) / spanX, (H - pad * 2 - 14) / spanY) * viewZoom;
                double mCx2 = (minX + maxX) * 0.5, mCy2 = (minY + maxY) * 0.5;
                double ox = pad + (W - pad * 2) * 0.5 - mCx2 * scale + viewPanX;
                double oy = pad + (H - pad * 2 - 14) * 0.5 + mCy2 * scale + viewPanY;

                float x0s = (float)ox, y0s = (float)oy;
                using (Pen axPen = new Pen(Color.FromArgb(45, 58, 76), 1F))
                {
                    g.DrawLine(axPen, x0s, 6, x0s, H - 20);
                    g.DrawLine(axPen, 6, y0s, W - 6, y0s);
                }

                if (chkShowRest != null && chkShowRest.Checked && lastGenResult != null && lastGenResult.RestBitmap != null)
                {
                    double tlx, tly, trx, try_, blx, bly;
                    CamProjectGenerator.RotateXY(lastGenResult.RestWorldX0, lastGenResult.RestWorldY1, wp.BaseX, wp.BaseY, cA, sA, rotActive, out tlx, out tly);
                    CamProjectGenerator.RotateXY(lastGenResult.RestWorldX1, lastGenResult.RestWorldY1, wp.BaseX, wp.BaseY, cA, sA, rotActive, out trx, out try_);
                    CamProjectGenerator.RotateXY(lastGenResult.RestWorldX0, lastGenResult.RestWorldY0, wp.BaseX, wp.BaseY, cA, sA, rotActive, out blx, out bly);
                    g.DrawImage(lastGenResult.RestBitmap, new PointF[] {
                        new PointF((float)(ox + tlx * scale), (float)(oy - tly * scale)),
                        new PointF((float)(ox + trx * scale), (float)(oy - try_ * scale)),
                        new PointF((float)(ox + blx * scale), (float)(oy - bly * scale))
                    });
                }

                // Workpiece 2D outline (rotated)
                using (Pen wpPen = new Pen(Color.FromArgb(145, 100, 175, 255), 1.6F))
                {
                    wpPen.DashStyle = DashStyle.Dash;
                    if (wp.Shape == 0)
                    {
                        PointF[] poly = new PointF[4];
                        for (int i = 0; i < 4; i++)
                        {
                            double rx, ry;
                            CamProjectGenerator.RotateXY(stockCorners[i, 0], stockCorners[i, 1], wp.BaseX, wp.BaseY, cA, sA, rotActive, out rx, out ry);
                            poly[i] = new PointF((float)(ox + rx * scale), (float)(oy - ry * scale));
                        }
                        g.DrawPolygon(wpPen, poly);
                    }
                    else
                    {
                        float cxp = (float)(ox + wp.BaseX * scale), cyp = (float)(oy - wp.BaseY * scale);
                        float rp = (float)(Math.Max(0.5, wp.WidthX * 0.5) * scale);
                        g.DrawEllipse(wpPen, cxp - rp, cyp - rp, rp * 2, rp * 2);
                    }
                }

                if (showKmm)
                    scanForm.DrawKmmOverlay2D(g, ox, oy, scale);

                MillForm.DrawToolpathPasses2D(g, segs, ox, oy, scale);

                using (Pen zeroPen = new Pen(Color.Gold, 2F))
                using (Font fG54 = new Font("Consolas", 7.6F, FontStyle.Bold))
                {
                    g.DrawLine(zeroPen, x0s - 7, y0s, x0s + 7, y0s);
                    g.DrawLine(zeroPen, x0s, y0s - 7, x0s, y0s + 7);
                    g.DrawString("G54 0,0", fG54, Brushes.Gold, x0s + 7, y0s - 12);
                }
            }

            using (Font fHud = new Font("Consolas", 8.0F, FontStyle.Bold))
            using (Brush bHud = new SolidBrush(Color.FromArgb(200, 225, 255)))
                g.DrawString(hud, fHud, bHud, 8, 6);
            using (Font fLeg = new Font("Segoe UI", 7.6F))
                g.DrawString("Пунктир-синий=заготовка | Синий=контур | Бирюзовый=рез | Жёлтый=заход | G54 0,0", fLeg, Brushes.LightSlateGray, 8, H - 17);
        }

        private void BtnSaveNc_Click(object sender, EventArgs e)
        {
            FlushAllPendingEdits();
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Filter = "NcStudio G-code (*.nc)|*.nc";
                sfd.InitialDirectory = main.GetAppDir();
                sfd.FileName = "project_part.nc";
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    main.SaveGCodeToFile(sfd.FileName, tbProjectCode.Text);
                    lblProjectStatus.Text = "Сохранено: " + Path.GetFileName(sfd.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Ошибка записи файла:\r\n" + ex.Message, "Сохранение G-кода", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void BtnOpenNc_Click(object sender, EventArgs e)
        {
            FlushAllPendingEdits();
            try
            {
                string full = Path.Combine(main.GetAppDir(), "project_part.nc");
                main.SaveGCodeToFile(full, tbProjectCode.Text);
                string msg;
                main.OpenFileInNcStudio(full, out msg);
                if (msg.Length > 0) lblProjectStatus.Text = msg;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка записи/открытия файла:\r\n" + ex.Message, "Открытие в NcStudio", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void BtnRunDll_Click(object sender, EventArgs e)
        {
            FlushAllPendingEdits();
            string code = tbProjectCode.Text ?? "";
            if (code.Contains("' ERROR:"))
            {
                MessageBox.Show("В программе обнаружена ошибка (' ERROR:).\r\nИсправьте параметры операций перед запуском!",
                    "Запуск заблокирован", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (lastGenResult != null && lastGenResult.EnabledOpCount == 0)
            {
                MessageBox.Show("Нет включённых операций в проекте!", "Запуск", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (lastGenResult != null && lastGenResult.AnyZeroRpm)
            {
                if (MessageBox.Show("В одной из операций обороты S = 0 (шпиндель ВЫКЛЮЧЕН)!\r\nЗапустить траекторию без вращения шпинделя?",
                    "Шпиндель выключен", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;
            }
            string statusOut;
            bool ok = main.RunMillGCodeViaBridge(code, delegate { BtnOpenNc_Click(sender, e); }, out statusOut);
            lblProjectStatus.Text = ok ? "DLL: проект запущен!" : (statusOut.Length > 0 ? statusOut : lblProjectStatus.Text);
        }
    }
}
