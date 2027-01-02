using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace NcStudioProbeGen
{
    public class UnifiedWorkspaceForm : Form
    {
        private MainForm main;
        private ScanForm scanForm;
        private MillForm millForm;
        private PartProject project = new PartProject();
        private ToolLibrary toolLibrary = new ToolLibrary();
        private CamGenResult lastGenResult = null;
        private bool isCamMode = true;
        private bool isCamStageModel = false; // false = "2. Обработка", true = "1. Модель"
        private bool inspectorWorkpieceMode = false; // false = Operation editor, true = Workpiece editor
        private int activeCenterView = 0; // 0 = 2D, 1 = 3D, 2 = Z-map, 3 = G-code
        private string activeFocusParam = "";
        private int selectedOpIndex = 0;
        private bool suppressWpSync = false;
        private bool suppressOpList = false;
        private bool outerSplitInit = false;
        private bool rightSplitInit = false;
        private bool projectCodeDirty = true;
        private System.Windows.Forms.Timer regenTimer;
        private ToolTip visToolTip;
        private bool suppressToolProgCombo = false;

        // Interactive 2D hit-testing and drag/snap state
        private class CanvasOpHit
        {
            public int OpIndex;
            public RectangleF Bounds;
            public CanvasOpHit(int idx, RectangleF b) { OpIndex = idx; Bounds = b; }
        }
        private List<CanvasOpHit> canvasOpHits = new List<CanvasOpHit>();
        private bool draggingOp = false;
        private int dragOpIndex = -1;
        private double dragStartOpOffX = 0.0, dragStartOpOffY = 0.0;
        private PointF dragStartMouse;
        private double lastViewOx = 0.0, lastViewOy = 0.0, lastViewScale = 1.0;
        private bool hasSnapX = false, hasSnapY = false;
        private double snapGuideX = 0.0, snapGuideY = 0.0;
        private bool snapIsWorkpieceX = false, snapIsWorkpieceY = false;
        private bool snapBadgeActive = false;
        private double snapBadgeX = 0.0, snapBadgeY = 0.0;
        private PointF snapBadgePos;

        // Left pane controls
        private SplitContainer splitOuter;
        private SplitContainer splitCenterRight;
        private Button btnModeCmm, btnModeCam;
        private Panel pnlCmmHost, pnlCamHost;
        private Button btnTreeWorkpiece, btnTreeTools, btnProjectMenu;
        private ContextMenuStrip cmsProjectMenu;
        private Button btnStageModel, btnStageCam, btnToggleOpTp;
        private GroupBox gbWorkpiece;
        private TextBox tbWpX, tbWpY, tbWpZ, tbWpWidthX, tbWpLengthY, tbWpThick, tbWpAngle;
        private TextBox tbStockTopZ, tbStockBottomZ, tbStockSideX, tbStockSideY;
        private TextBox tbMachX, tbMachY, tbMachZ;
        private ComboBox cbWpOrigin, cbWpShape, cbWpFlipAxis, cbActiveSetupSide;
        private CheckBox chkWpRot, chkMachLimits, chkAutoLevel;
        private Button btnWpProbeAngle, btnWpProbeStockTopZ, btnPreFlight;
        private CheckedListBox lstProjectOps;
        private Panel pnlOpEditorHost;
        private Panel pnlInspectorHost;

        // Backplot simulator state & controls
        private Panel pnlBackplot;
        private Button btnBpPlay, btnBpReset;
        private TrackBar tbBackplot;
        private Label lblBpInfo;
        private System.Windows.Forms.Timer backplotTimer;
        private double backplotPct = 100.0;
        private bool backplotPlaying = false;
        private bool suppressBackplotTrack = false;

        // Undo / Redo snapshot stack
        private List<PartProject> undoStack = new List<PartProject>();
        private List<PartProject> redoStack = new List<PartProject>();
        private const int MaxUndoSteps = 50;
        private List<PreFlightIssue> lastPreFlightIssues = new List<PreFlightIssue>();

        // Center pane controls (full-height canvas + tabbed G-code)
        private ComboBox cbViewMode;
        private Button btnView2D, btnView3D, btnViewZ, btnViewCode;
        private CheckBox chkShowRest, chkShowDims, chkZExag, chkShowKmm, chkWholeProject, chkShowMachine, chkSolid3D, chkShowToolpath;
        private SolidModelRenderer solidRenderer = new SolidModelRenderer();
        private BufferedPanel pnlCanvas;
        private Panel pnlCenterFill;
        private Panel pnlCodeToolbar;
        private ComboBox cbToolProgram;
        private Button btnSaveByTool;
        private TextBox tbProjectCode;
        private Label lblProjectStatus, lblProjectStats;

        // View interaction state
        private double viewZoom = 1.0, viewPanX = 0.0, viewPanY = 0.0;
        private double viewYaw = -0.65, viewPitch = 0.58;
        private bool draggingPan = false, draggingRot = false;
        private Point dragStart, dragDown;

        // Public accessors
        public ScanForm ScanHostForm { get { return scanForm; } }
        public MillForm MillHostForm { get { return millForm; } }
        public PartProject Project { get { return project; } }
        public ToolLibrary ToolLibrary { get { return toolLibrary; } }
        public bool IsCamMode { get { return isCamMode; } }
        public bool IsWorkpieceInspectorActive { get { return inspectorWorkpieceMode; } }
        public int ActiveCenterView { get { return activeCenterView; } }
        public bool ShowDimensions { get { return chkShowDims != null && chkShowDims.Checked; } set { if (chkShowDims != null) chkShowDims.Checked = value; } }
        public double BackplotPercent { get { return backplotPct; } set { SetBackplotPercent(value); } }
        public int UndoCount { get { return undoStack.Count; } }
        public int RedoCount { get { return redoStack.Count; } }
        public List<PreFlightIssue> LastPreFlightIssues { get { return lastPreFlightIssues; } }

        public UnifiedWorkspaceForm(MainForm owner)
        {
            main = owner;
            BuildUI();

            regenTimer = new System.Windows.Forms.Timer();
            regenTimer.Interval = 110;
            regenTimer.Tick += delegate {
                regenTimer.Stop();
                RefreshProjectGeneration();
            };

            SyncWorkpieceToUi();
            if (project.Operations.Count > 0)
            {
                selectedOpIndex = 0;
                RefreshOpsList(0);
                millForm.SetToolLibrary(toolLibrary);
                millForm.LoadOperation(project.Operations[0], project.Workpiece);
            }
            SwitchSubMode(true);
            SelectInspectorMode(false);
            SetCenterView(0);
            RefreshProjectGeneration();
        }

        public void RequestStop()
        {
            if (scanForm != null && !scanForm.IsDisposed) scanForm.RequestStop();
            if (millForm != null && !millForm.IsDisposed) millForm.RequestStop();
        }

        public void StopAndDispose()
        {
            if (visToolTip != null)
            {
                try { visToolTip.Dispose(); } catch { }
                visToolTip = null;
            }
            if (solidRenderer != null)
            {
                try { solidRenderer.Dispose(); } catch { }
                solidRenderer = null;
            }
            if (regenTimer != null)
            {
                try { regenTimer.Stop(); regenTimer.Dispose(); } catch { }
                regenTimer = null;
            }
            if (backplotTimer != null)
            {
                try { backplotTimer.Stop(); backplotTimer.Dispose(); } catch { }
                backplotTimer = null;
            }
            if (lastGenResult != null && lastGenResult.RestBitmap != null)
            {
                lastGenResult.RestBitmap.Dispose();
                lastGenResult.RestBitmap = null;
            }
            if (scanForm != null && !scanForm.IsDisposed)
            {
                try { scanForm.StopAndDispose(); } catch { }
            }
            if (millForm != null && !millForm.IsDisposed)
            {
                try { millForm.StopAndDispose(); } catch { }
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            StopAndDispose();
            base.OnFormClosing(e);
        }

        public void CollectSettingsDict(Dictionary<string, string> dst)
        {
            if (dst == null) return;
            SyncUiToWorkpiece();
            toolLibrary.SaveToDict(dst);
            if (millForm != null && !millForm.IsDisposed) millForm.CollectSettingsDict(dst);
            dst["wp_w"] = project.Workpiece.WidthX.ToString("0.###", CultureInfo.InvariantCulture);
            dst["wp_l"] = project.Workpiece.LengthY.ToString("0.###", CultureInfo.InvariantCulture);
            dst["wp_h"] = project.Workpiece.Thickness.ToString("0.###", CultureInfo.InvariantCulture);
            dst["wp_origin"] = project.Workpiece.OriginMode.ToString();
            dst["wp_shape"] = project.Workpiece.Shape.ToString();
            dst["mach_lim_en"] = project.Workpiece.EnableMachineLimits ? "1" : "0";
            dst["mach_x"] = project.Workpiece.MachineMaxX.ToString("0.###", CultureInfo.InvariantCulture);
            dst["mach_y"] = project.Workpiece.MachineMaxY.ToString("0.###", CultureInfo.InvariantCulture);
            dst["mach_z"] = project.Workpiece.MachineMaxZ.ToString("0.###", CultureInfo.InvariantCulture);
            dst["ws_show_dims"] = (chkShowDims != null && chkShowDims.Checked) ? "1" : "0";
            if (chkShowMachine != null) dst["ws_show_mach"] = chkShowMachine.Checked ? "1" : "0";
            if (chkShowRest != null) dst["mill_show_rest"] = chkShowRest.Checked ? "1" : "0";
            if (chkWholeProject != null) dst["ws_whole_proj"] = chkWholeProject.Checked ? "1" : "0";
        }

        public void ApplySettingsDict(Dictionary<string, string> src)
        {
            if (src == null) return;
            toolLibrary.LoadFromDict(src);
            if (millForm != null && !millForm.IsDisposed)
            {
                millForm.SetToolLibrary(toolLibrary);
                millForm.ApplySettingsDict(src);
            }
            string v;
            double d;
            int iv;
            if (src.TryGetValue("wp_w", out v) && double.TryParse(v.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out d) && !double.IsNaN(d) && !double.IsInfinity(d) && d > 0.5)
                project.Workpiece.WidthX = d;
            if (src.TryGetValue("wp_l", out v) && double.TryParse(v.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out d) && !double.IsNaN(d) && !double.IsInfinity(d) && d > 0.5)
                project.Workpiece.LengthY = d;
            if (src.TryGetValue("wp_h", out v) && double.TryParse(v.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out d) && !double.IsNaN(d) && !double.IsInfinity(d) && d > 0.1)
                project.Workpiece.Thickness = d;
            if (src.TryGetValue("wp_origin", out v) && int.TryParse(v, out iv))
                project.Workpiece.OriginMode = (iv == 1) ? 1 : 0;
            if (src.TryGetValue("wp_shape", out v) && int.TryParse(v, out iv))
                project.Workpiece.Shape = (iv == 1) ? 1 : 0;
            if (src.TryGetValue("mach_lim_en", out v))
                project.Workpiece.EnableMachineLimits = (v != "0");
            if (src.TryGetValue("mach_x", out v) && double.TryParse(v.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out d) && !double.IsNaN(d) && !double.IsInfinity(d) && d > 1.0)
                project.Workpiece.MachineMaxX = d;
            if (src.TryGetValue("mach_y", out v) && double.TryParse(v.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out d) && !double.IsNaN(d) && !double.IsInfinity(d) && d > 1.0)
                project.Workpiece.MachineMaxY = d;
            if (src.TryGetValue("mach_z", out v) && double.TryParse(v.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out d) && !double.IsNaN(d) && !double.IsInfinity(d) && d > 1.0)
                project.Workpiece.MachineMaxZ = d;
            if (src.TryGetValue("ws_show_dims", out v) && chkShowDims != null)
                chkShowDims.Checked = (v != "0");
            if (src.TryGetValue("ws_show_mach", out v) && chkShowMachine != null)
                chkShowMachine.Checked = (v != "0");
            if (src.TryGetValue("mill_show_rest", out v) && chkShowRest != null)
                chkShowRest.Checked = (v != "0");
            if (src.TryGetValue("ws_whole_proj", out v) && chkWholeProject != null)
                chkWholeProject.Checked = (v != "0");
            if (btnTreeTools != null)
                btnTreeTools.Text = "Инструменты (" + toolLibrary.Tools.Count + ")";
            SyncWorkpieceToUi();
            RefreshProjectGeneration();
        }

        public void SwitchSubMode(bool camMode)
        {
            isCamMode = camMode;
            MainForm.SetRedraw(this, false);
            this.SuspendLayout();
            try
            {
                if (pnlCmmHost != null) pnlCmmHost.Visible = !camMode;
                if (pnlCamHost != null) pnlCamHost.Visible = camMode;
                if (splitCenterRight != null)
                    splitCenterRight.Panel2Collapsed = !camMode;

                if (btnModeCmm != null)
                {
                    btnModeCmm.BackColor = !camMode ? Color.FromArgb(35, 118, 72) : Color.FromArgb(34, 40, 52);
                    btnModeCmm.ForeColor = !camMode ? Color.White : Color.FromArgb(170, 185, 208);
                }
                if (btnModeCam != null)
                {
                    btnModeCam.BackColor = camMode ? Color.FromArgb(31, 92, 168) : Color.FromArgb(34, 40, 52);
                    btnModeCam.ForeColor = camMode ? Color.White : Color.FromArgb(170, 185, 208);
                }
                if (splitOuter != null && splitOuter.Width >= 700)
                {
                    try
                    {
                        int target = camMode ? 242 : 362;
                        int maxAllow = splitOuter.Width - splitOuter.Panel2MinSize - splitOuter.SplitterWidth;
                        int clamped = Math.Max(splitOuter.Panel1MinSize, Math.Min(target, maxAllow));
                        if (Math.Abs(splitOuter.SplitterDistance - clamped) > 1)
                            splitOuter.SplitterDistance = clamped;
                    }
                    catch { }
                }
                if (camMode && millForm != null && !millForm.IsDisposed)
                    millForm.RefreshCmmTargetsList(true);
            }
            finally
            {
                this.ResumeLayout(true);
                MainForm.SetRedraw(this, true);
            }
        }

        public void SelectInspectorMode(bool showWorkpiece)
        {
            if (inspectorWorkpieceMode == showWorkpiece &&
                gbWorkpiece != null && gbWorkpiece.Visible == showWorkpiece) return;
            inspectorWorkpieceMode = showWorkpiece;
            MainForm.SetRedraw(pnlInspectorHost, false);
            try
            {
                if (gbWorkpiece != null) gbWorkpiece.Visible = showWorkpiece;
                if (pnlOpEditorHost != null) pnlOpEditorHost.Visible = !showWorkpiece;
                if (btnTreeWorkpiece != null)
                {
                    btnTreeWorkpiece.BackColor = showWorkpiece ? Color.FromArgb(38, 92, 62) : Color.FromArgb(30, 36, 48);
                    btnTreeWorkpiece.FlatAppearance.BorderColor = showWorkpiece ? Color.FromArgb(126, 231, 135) : Color.FromArgb(58, 70, 92);
                }
                if (showWorkpiece && gbWorkpiece != null)
                    gbWorkpiece.BringToFront();
                else if (!showWorkpiece && pnlOpEditorHost != null)
                {
                    pnlOpEditorHost.BringToFront();
                    if (millForm != null && !millForm.IsDisposed) millForm.RelayoutLeftPanel();
                }
            }
            finally
            {
                MainForm.SetRedraw(pnlInspectorHost, true);
            }
        }

        public void SetCenterView(int mode)
        {
            activeCenterView = Math.Max(0, Math.Min(3, mode));
            if (cbViewMode != null && activeCenterView <= 2 && cbViewMode.SelectedIndex != activeCenterView)
                cbViewMode.SelectedIndex = activeCenterView;

            bool isCode = (activeCenterView == 3);
            if (isCode && projectCodeDirty && tbProjectCode != null)
            {
                RefreshToolProgramCombo();
                UpdateDisplayedGCode();
                projectCodeDirty = false;
            }

            MainForm.SetRedraw(pnlCenterFill, false);
            try
            {
                if (pnlCanvas != null) pnlCanvas.Visible = !isCode;
                if (pnlBackplot != null) pnlBackplot.Visible = (activeCenterView == 0 || activeCenterView == 1);
                if (pnlCodeToolbar != null) pnlCodeToolbar.Visible = isCode;
                if (tbProjectCode != null) tbProjectCode.Visible = isCode;
                if (chkZExag != null) chkZExag.Enabled = (activeCenterView == 1 || activeCenterView == 2);
                if (chkShowRest != null) chkShowRest.Enabled = (activeCenterView == 0 || activeCenterView == 1);
                if (chkShowDims != null) chkShowDims.Enabled = (activeCenterView == 0);
                if (chkSolid3D != null) chkSolid3D.Enabled = (activeCenterView == 1);
                if (chkShowToolpath != null) chkShowToolpath.Enabled = (activeCenterView == 0 || activeCenterView == 1);

                StyleViewTab(btnView2D, activeCenterView == 0, Color.FromArgb(31, 92, 168));
                StyleViewTab(btnView3D, activeCenterView == 1, Color.FromArgb(31, 92, 168));
                StyleViewTab(btnViewZ, activeCenterView == 2, Color.FromArgb(35, 118, 72));
                StyleViewTab(btnViewCode, activeCenterView == 3, Color.FromArgb(148, 92, 28));
            }
            finally
            {
                MainForm.SetRedraw(pnlCenterFill, true);
            }
        }

        private static void StyleViewTab(Button b, bool active, Color activeBg)
        {
            if (b == null) return;
            b.BackColor = active ? activeBg : Color.FromArgb(34, 40, 52);
            b.ForeColor = active ? Color.White : Color.FromArgb(172, 186, 208);
        }

        private void BuildUI()
        {
            this.Text = "Единое рабочее пространство: КИМ • Проект • Фрезеровка";
            this.DoubleBuffered = true;
            this.BackColor = Color.FromArgb(22, 26, 34);
            this.ForeColor = Color.FromArgb(230, 234, 240);
            this.Font = new Font("Segoe UI", 8.6F);

            // Outer split: [Zone 1: Tree / CMM] | [Zone 2+3: Center Canvas + Right Inspector]
            splitOuter = new SplitContainer();
            splitOuter.Size = new Size(1200, 620);
            splitOuter.Dock = DockStyle.Fill;
            splitOuter.Orientation = Orientation.Vertical;
            splitOuter.FixedPanel = FixedPanel.Panel1;
            splitOuter.SplitterWidth = 5;
            splitOuter.Panel1MinSize = 200;
            splitOuter.Panel2MinSize = 520;
            splitOuter.BackColor = Color.FromArgb(16, 20, 27);
            splitOuter.SizeChanged += delegate {
                if (!outerSplitInit && splitOuter.Width >= 820)
                {
                    outerSplitInit = true;
                    try
                    {
                        int desired = isCamMode ? 242 : 362;
                        int maxAllow = splitOuter.Width - splitOuter.Panel2MinSize - splitOuter.SplitterWidth;
                        splitOuter.SplitterDistance = Math.Max(splitOuter.Panel1MinSize, Math.Min(desired, maxAllow));
                    }
                    catch { }
                }
            };
            this.Controls.Add(splitOuter);

            // === ZONE 1: Sub-Mode Switcher + CMM / Project Tree ===
            Panel pnlSubModes = new Panel();
            pnlSubModes.Dock = DockStyle.Top;
            pnlSubModes.Height = 32;
            pnlSubModes.BackColor = Color.FromArgb(17, 21, 28);
            pnlSubModes.Padding = new Padding(4, 3, 4, 3);

            TableLayoutPanel tlpModes = new TableLayoutPanel();
            tlpModes.Dock = DockStyle.Fill;
            tlpModes.ColumnCount = 2;
            tlpModes.RowCount = 1;
            tlpModes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46F));
            tlpModes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54F));
            tlpModes.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            btnModeCmm = new Button();
            btnModeCmm.Text = "КИМ";
            btnModeCmm.Dock = DockStyle.Fill;
            btnModeCmm.Margin = new Padding(0, 0, 3, 0);
            btnModeCmm.FlatStyle = FlatStyle.Flat;
            btnModeCmm.FlatAppearance.BorderSize = 0;
            btnModeCmm.Font = new Font("Segoe UI", 8.4F, FontStyle.Bold);
            btnModeCmm.Click += delegate { SwitchSubMode(false); };

            btnModeCam = new Button();
            btnModeCam.Text = "Проект";
            btnModeCam.Dock = DockStyle.Fill;
            btnModeCam.Margin = new Padding(0);
            btnModeCam.FlatStyle = FlatStyle.Flat;
            btnModeCam.FlatAppearance.BorderSize = 0;
            btnModeCam.Font = new Font("Segoe UI", 8.4F, FontStyle.Bold);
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
                if (pnlCanvas != null && pnlCanvas.Visible) pnlCanvas.Invalidate();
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
            pnlCamHost.Padding = new Padding(4);

            // Build Zone 2 + Zone 3 first so Inspector host exists
            BuildCenterAndInspector();
            BuildProjectTree();
            BuildWorkpieceCard();
            BuildOpEditorHost();

            splitOuter.Panel1.Controls.Add(pnlCamHost);
            splitOuter.Panel1.Controls.Add(pnlCmmHost);
            splitOuter.Panel1.Controls.Add(pnlSubModes);
        }

        public void SetWorkflowStage(bool modelOnly)
        {
            isCamStageModel = modelOnly;
            if (btnStageModel != null)
            {
                btnStageModel.BackColor = modelOnly ? Color.FromArgb(35, 118, 92) : Color.FromArgb(32, 38, 50);
                btnStageModel.ForeColor = modelOnly ? Color.White : Color.FromArgb(165, 180, 204);
            }
            if (btnStageCam != null)
            {
                btnStageCam.BackColor = !modelOnly ? Color.FromArgb(31, 92, 168) : Color.FromArgb(32, 38, 50);
                btnStageCam.ForeColor = !modelOnly ? Color.White : Color.FromArgb(165, 180, 204);
            }
            if (chkShowToolpath != null)
                chkShowToolpath.Checked = !modelOnly;
            if (!modelOnly)
                RefreshProjectGeneration();
            else if (pnlCanvas != null)
                pnlCanvas.Invalidate();
        }

        private void BuildProjectTree()
        {
            // Stage switcher: 1. Модель | 2. Обработка
            Panel pnlStageBar = new Panel();
            pnlStageBar.Dock = DockStyle.Top;
            pnlStageBar.Height = 26;
            pnlStageBar.BackColor = Color.FromArgb(24, 29, 38);
            pnlStageBar.Padding = new Padding(0, 0, 0, 3);

            TableLayoutPanel tlpStage = new TableLayoutPanel();
            tlpStage.Dock = DockStyle.Fill;
            tlpStage.ColumnCount = 2;
            tlpStage.RowCount = 1;
            tlpStage.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48F));
            tlpStage.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52F));
            tlpStage.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            btnStageModel = MakeMiniActBtn("1. Модель", Color.FromArgb(32, 38, 50));
            btnStageModel.ForeColor = Color.FromArgb(165, 180, 204);
            btnStageModel.Click += delegate { SetWorkflowStage(true); };
            btnStageCam = MakeMiniActBtn("2. Обработка", Color.FromArgb(31, 92, 168));
            btnStageCam.Click += delegate { SetWorkflowStage(false); };
            if (visToolTip == null) visToolTip = new ToolTip();
            visToolTip.SetToolTip(btnStageModel, "Режим моделирования детали и фасок (без линий G-кода)");
            visToolTip.SetToolTip(btnStageCam, "Режим обработки (показать траектории и пересчитать УП)");

            tlpStage.Controls.Add(btnStageModel, 0, 0);
            tlpStage.Controls.Add(btnStageCam, 1, 0);
            pnlStageBar.Controls.Add(tlpStage);

            // Top node buttons: Workpiece & Tool Library
            Panel pnlTreeTop = new Panel();
            pnlTreeTop.Dock = DockStyle.Top;
            pnlTreeTop.Height = 68;
            pnlTreeTop.BackColor = Color.FromArgb(24, 29, 38);

            btnTreeWorkpiece = new Button();
            btnTreeWorkpiece.Dock = DockStyle.Top;
            btnTreeWorkpiece.Height = 32;
            btnTreeWorkpiece.TextAlign = ContentAlignment.MiddleLeft;
            btnTreeWorkpiece.Padding = new Padding(6, 0, 0, 0);
            btnTreeWorkpiece.FlatStyle = FlatStyle.Flat;
            btnTreeWorkpiece.FlatAppearance.BorderSize = 1;
            btnTreeWorkpiece.Font = new Font("Segoe UI", 8.2F, FontStyle.Bold);
            btnTreeWorkpiece.ForeColor = Color.FromArgb(146, 238, 155);
            btnTreeWorkpiece.Text = "Заготовка: 100×60 H10";
            btnTreeWorkpiece.Click += delegate { SelectInspectorMode(true); };

            TableLayoutPanel tlpToolsRow = new TableLayoutPanel();
            tlpToolsRow.Dock = DockStyle.Bottom;
            tlpToolsRow.Height = 30;
            tlpToolsRow.ColumnCount = 2;
            tlpToolsRow.RowCount = 1;
            tlpToolsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58F));
            tlpToolsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42F));
            tlpToolsRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            btnTreeTools = new Button();
            btnTreeTools.Dock = DockStyle.Fill;
            btnTreeTools.Margin = new Padding(0, 0, 2, 0);
            btnTreeTools.TextAlign = ContentAlignment.MiddleLeft;
            btnTreeTools.Padding = new Padding(5, 0, 0, 0);
            btnTreeTools.BackColor = Color.FromArgb(30, 36, 48);
            btnTreeTools.FlatStyle = FlatStyle.Flat;
            btnTreeTools.FlatAppearance.BorderColor = Color.FromArgb(58, 70, 92);
            btnTreeTools.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            btnTreeTools.ForeColor = Color.FromArgb(165, 210, 255);
            btnTreeTools.Text = "Инструм. (" + toolLibrary.Tools.Count + ")";
            btnTreeTools.Click += delegate { OpenToolLibraryDialog(); };

            btnProjectMenu = new Button();
            btnProjectMenu.Dock = DockStyle.Fill;
            btnProjectMenu.Margin = new Padding(0);
            btnProjectMenu.BackColor = Color.FromArgb(42, 54, 74);
            btnProjectMenu.FlatStyle = FlatStyle.Flat;
            btnProjectMenu.FlatAppearance.BorderColor = Color.FromArgb(72, 92, 124);
            btnProjectMenu.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            btnProjectMenu.ForeColor = Color.FromArgb(255, 215, 130);
            btnProjectMenu.Text = "Проект ▾";
            cmsProjectMenu = BuildProjectContextMenu();
            btnProjectMenu.Click += delegate {
                if (cmsProjectMenu != null)
                    cmsProjectMenu.Show(btnProjectMenu, new Point(0, btnProjectMenu.Height));
            };

            tlpToolsRow.Controls.Add(btnTreeTools, 0, 0);
            tlpToolsRow.Controls.Add(btnProjectMenu, 1, 0);

            pnlTreeTop.Controls.Add(tlpToolsRow);
            pnlTreeTop.Controls.Add(btnTreeWorkpiece);

            // Quick-Add grid (3x4 compact buttons)
            Panel pnlAddWrap = new Panel();
            pnlAddWrap.Dock = DockStyle.Top;
            pnlAddWrap.Height = 118;
            pnlAddWrap.Padding = new Padding(0, 6, 0, 2);

            Label lOps = new Label();
            lOps.Text = "ОПЕРАЦИИ ПРОЕКТА:";
            lOps.Dock = DockStyle.Top;
            lOps.Height = 16;
            lOps.ForeColor = Color.FromArgb(255, 209, 102);
            lOps.Font = new Font("Segoe UI", 7.4F, FontStyle.Bold);

            TableLayoutPanel tlpAdd = new TableLayoutPanel();
            tlpAdd.Dock = DockStyle.Fill;
            tlpAdd.ColumnCount = 3;
            tlpAdd.RowCount = 4;
            for (int c = 0; c < 3; c++) tlpAdd.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
            for (int r = 0; r < 4; r++) tlpAdd.RowStyles.Add(new RowStyle(SizeType.Percent, 25F));

            AddQuickOpBtn(tlpAdd, "+Отв.", CamOpKind.HoleSingle, 0, 0);
            AddQuickOpBtn(tlpAdd, "+Сетка", CamOpKind.HoleGrid, 1, 0);
            AddQuickOpBtn(tlpAdd, "+Круг", CamOpKind.HoleCircle, 2, 0);
            AddQuickOpBtn(tlpAdd, "+Паз", CamOpKind.Slot, 0, 1);
            AddQuickOpBtn(tlpAdd, "+Карм.", CamOpKind.RectPocket, 1, 1);
            AddQuickOpBtn(tlpAdd, "+Фаска", CamOpKind.Chamfer45, 2, 1);
            AddQuickOpBtn(tlpAdd, "+Торц.", CamOpKind.FaceMill, 0, 2);
            AddQuickOpBtn(tlpAdd, "+Конт.", CamOpKind.Contour, 1, 2);
            AddQuickOpBtn(tlpAdd, "+Бобышка", CamOpKind.Boss, 2, 2);

            AddQuickOpBtn(tlpAdd, "+Текст", CamOpKind.TextEngrave, 0, 3);

            Button bFastener = new Button();
            bFastener.Text = "+Винт";
            bFastener.Dock = DockStyle.Fill;
            bFastener.Margin = new Padding(1);
            bFastener.BackColor = Color.FromArgb(44, 96, 86);
            bFastener.ForeColor = Color.White;
            bFastener.FlatStyle = FlatStyle.Flat;
            bFastener.FlatAppearance.BorderSize = 0;
            bFastener.Font = new Font("Segoe UI", 7.4F, FontStyle.Bold);
            bFastener.Click += delegate { AddFastenerHoleViaDialog(); };
            visToolTip.SetToolTip(bFastener, "Добавить отверстие под стандартный винт DIN 912 / DIN 7991 (M3–M10)");
            tlpAdd.Controls.Add(bFastener, 1, 3);

            Button bDxf = new Button();
            bDxf.Text = "+DXF";
            bDxf.Dock = DockStyle.Fill;
            bDxf.Margin = new Padding(1);
            bDxf.BackColor = Color.FromArgb(72, 54, 118);
            bDxf.ForeColor = Color.White;
            bDxf.FlatStyle = FlatStyle.Flat;
            bDxf.FlatAppearance.BorderSize = 0;
            bDxf.Font = new Font("Segoe UI", 7.4F, FontStyle.Bold);
            bDxf.Click += delegate { ImportDxfViaDialog(); };
            tlpAdd.Controls.Add(bDxf, 2, 3);

            pnlAddWrap.Controls.Add(tlpAdd);
            pnlAddWrap.Controls.Add(lOps);

            // List action bar at bottom of tree (3 compact rows: assoc, mirror/group/undo, move/dup/del)
            Panel pnlOpActions = new Panel();
            pnlOpActions.Dock = DockStyle.Bottom;
            pnlOpActions.Height = 82;
            pnlOpActions.Padding = new Padding(0, 3, 0, 0);

            TableLayoutPanel tlpAssocAct = new TableLayoutPanel();
            tlpAssocAct.Dock = DockStyle.Top;
            tlpAssocAct.Height = 25;
            tlpAssocAct.ColumnCount = 3;
            tlpAssocAct.RowCount = 1;
            tlpAssocAct.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36F));
            tlpAssocAct.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34F));
            tlpAssocAct.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30F));
            tlpAssocAct.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            Button btnAssocChamfer = MakeMiniActBtn("+Фаска", Color.FromArgb(44, 92, 118));
            btnAssocChamfer.Click += delegate { AddAssociativeChamferToSelected(); };
            Button btnRestMach = MakeMiniActBtn("+Дораб.", Color.FromArgb(112, 76, 38));
            btnRestMach.Click += delegate { AddRestMachiningToSelected(); };
            btnToggleOpTp = MakeMiniActBtn("👁 Траект.", Color.FromArgb(46, 64, 86));
            btnToggleOpTp.Click += delegate { ToggleSelectedOpToolpath(); };
            if (visToolTip == null) visToolTip = new ToolTip();
            visToolTip.SetToolTip(btnAssocChamfer, "Создать ассоциативную фаску, привязанную к выбранной операции");
            visToolTip.SetToolTip(btnRestMach, "Создать операцию доработки углов меньшей фрезой");
            visToolTip.SetToolTip(btnToggleOpTp, "Показать/скрыть траекторию выбранной операции (не выключая её)");

            tlpAssocAct.Controls.Add(btnAssocChamfer, 0, 0);
            tlpAssocAct.Controls.Add(btnRestMach, 1, 0);
            tlpAssocAct.Controls.Add(btnToggleOpTp, 2, 0);

            TableLayoutPanel tlpListAct = new TableLayoutPanel();
            tlpListAct.Dock = DockStyle.Bottom;
            tlpListAct.Height = 26;
            tlpListAct.ColumnCount = 4;
            tlpListAct.RowCount = 1;
            tlpListAct.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            tlpListAct.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            tlpListAct.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30F));
            tlpListAct.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30F));
            tlpListAct.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            Button btnUp = MakeMiniActBtn("▲", Color.FromArgb(46, 56, 74));
            btnUp.AccessibleName = "Поднять операцию выше";
            btnUp.Click += delegate { MoveSelectedOperation(-1); };
            Button btnDown = MakeMiniActBtn("▼", Color.FromArgb(46, 56, 74));
            btnDown.AccessibleName = "Опустить операцию ниже";
            btnDown.Click += delegate { MoveSelectedOperation(1); };
            Button btnDup = MakeMiniActBtn("Дубл.", Color.FromArgb(46, 72, 112));
            btnDup.AccessibleName = "Дублировать операцию";
            btnDup.Click += delegate { DuplicateSelectedOperation(); };
            Button btnDel = MakeMiniActBtn("Удал.", Color.FromArgb(118, 48, 56));
            btnDel.AccessibleName = "Удалить операцию";
            btnDel.Click += delegate { DeleteSelectedOperation(); };
            visToolTip.SetToolTip(btnUp, "Переместить операцию выше по списку");
            visToolTip.SetToolTip(btnDown, "Переместить операцию ниже по списку");
            visToolTip.SetToolTip(btnDup, "Дублировать выбранную операцию (Ctrl+D)");
            visToolTip.SetToolTip(btnDel, "Удалить выбранную операцию (Delete, можно отменить Ctrl+Z)");

            TableLayoutPanel tlpMirAct = new TableLayoutPanel();
            tlpMirAct.Dock = DockStyle.Top;
            tlpMirAct.Height = 25;
            tlpMirAct.ColumnCount = 5;
            tlpMirAct.RowCount = 1;
            tlpMirAct.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22F));
            tlpMirAct.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22F));
            tlpMirAct.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28F));
            tlpMirAct.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 14F));
            tlpMirAct.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 14F));
            tlpMirAct.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            Button btnMirX = MakeMiniActBtn("Зерк.X", Color.FromArgb(52, 68, 96));
            btnMirX.Click += delegate { MirrorSelectedOperation(true, false); };
            Button btnMirY = MakeMiniActBtn("Зерк.Y", Color.FromArgb(52, 68, 96));
            btnMirY.Click += delegate { MirrorSelectedOperation(false, true); };
            Button btnGrpTools = MakeMiniActBtn("По фрез.", Color.FromArgb(42, 86, 74));
            btnGrpTools.Click += delegate { GroupProjectByTools(); };
            Button btnUndo = MakeMiniActBtn("↶", Color.FromArgb(50, 58, 72));
            btnUndo.AccessibleName = "Отменить";
            btnUndo.Click += delegate { Undo(); };
            Button btnRedo = MakeMiniActBtn("↷", Color.FromArgb(50, 58, 72));
            btnRedo.AccessibleName = "Повторить";
            btnRedo.Click += delegate { Redo(); };
            visToolTip.SetToolTip(btnMirX, "Отзеркалить выбранную операцию по X (вместе с фасками)");
            visToolTip.SetToolTip(btnMirY, "Отзеркалить выбранную операцию по Y (вместе с фасками)");
            visToolTip.SetToolTip(btnGrpTools, "Сгруппировать операции по одинаковым фрезам с сохранением технологического порядка");
            visToolTip.SetToolTip(btnUndo, "Отменить (Ctrl+Z)");
            visToolTip.SetToolTip(btnRedo, "Повторить (Ctrl+Y)");

            tlpMirAct.Controls.Add(btnMirX, 0, 0);
            tlpMirAct.Controls.Add(btnMirY, 1, 0);
            tlpMirAct.Controls.Add(btnGrpTools, 2, 0);
            tlpMirAct.Controls.Add(btnUndo, 3, 0);
            tlpMirAct.Controls.Add(btnRedo, 4, 0);

            tlpListAct.Controls.Add(btnUp, 0, 0);
            tlpListAct.Controls.Add(btnDown, 1, 0);
            tlpListAct.Controls.Add(btnDup, 2, 0);
            tlpListAct.Controls.Add(btnDel, 3, 0);
            pnlOpActions.Controls.Add(tlpListAct);
            pnlOpActions.Controls.Add(tlpMirAct);
            pnlOpActions.Controls.Add(tlpAssocAct);

            // Operations list (fills remaining tree height!)
            lstProjectOps = new CheckedListBox();
            lstProjectOps.Dock = DockStyle.Fill;
            lstProjectOps.CheckOnClick = false;
            lstProjectOps.IntegralHeight = false;
            lstProjectOps.BackColor = Color.FromArgb(17, 21, 28);
            lstProjectOps.ForeColor = Color.White;
            lstProjectOps.BorderStyle = BorderStyle.FixedSingle;
            lstProjectOps.Font = new Font("Segoe UI", 8.2F);
            lstProjectOps.SelectedIndexChanged += delegate {
                if (suppressOpList) return;
                int idx = lstProjectOps.SelectedIndex;
                if (idx >= 0 && idx < project.Operations.Count)
                {
                    if (idx != selectedOpIndex)
                    {
                        if (millForm != null && !millForm.IsDisposed) millForm.FlushPendingEdits();
                        selectedOpIndex = idx;
                        millForm.LoadOperation(project.Operations[idx], project.Workpiece);
                        if (chkWholeProject != null && !chkWholeProject.Checked)
                            RefreshProjectGeneration();
                    }
                    SelectInspectorMode(false);
                    if (pnlCanvas != null) pnlCanvas.Invalidate();
                }
            };
            lstProjectOps.ItemCheck += delegate(object s, ItemCheckEventArgs ice) {
                if (suppressOpList) return;
                int idx = ice.Index;
                int keepSel = selectedOpIndex;
                if (idx >= 0 && idx < project.Operations.Count)
                {
                    project.Operations[idx].Enabled = (ice.NewValue == CheckState.Checked);
                    ScheduleProjectRegen();
                    if (keepSel >= 0 && keepSel < lstProjectOps.Items.Count && lstProjectOps.IsHandleCreated)
                    {
                        lstProjectOps.BeginInvoke(new MethodInvoker(delegate {
                            if (lstProjectOps == null || lstProjectOps.IsDisposed) return;
                            if (keepSel >= 0 && keepSel < lstProjectOps.Items.Count && lstProjectOps.SelectedIndex != keepSel)
                            {
                                suppressOpList = true;
                                try { lstProjectOps.SelectedIndex = keepSel; selectedOpIndex = keepSel; }
                                finally { suppressOpList = false; }
                            }
                        }));
                    }
                }
            };

            // Add Dock controls in WinForms order: Fill first, then Top/Bottom
            pnlCamHost.Controls.Add(lstProjectOps);
            pnlCamHost.Controls.Add(pnlOpActions);
            pnlCamHost.Controls.Add(pnlAddWrap);
            pnlCamHost.Controls.Add(pnlTreeTop);
            pnlCamHost.Controls.Add(pnlStageBar);
        }

        private void AddQuickOpBtn(TableLayoutPanel tlp, string text, CamOpKind kind, int col, int row)
        {
            Button b = new Button();
            b.Text = text;
            b.Dock = DockStyle.Fill;
            b.Margin = new Padding(1);
            b.BackColor = Color.FromArgb(35, 82, 118);
            b.ForeColor = Color.White;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.Font = new Font("Segoe UI", 7.4F, FontStyle.Bold);
            b.Click += delegate { AddNewOperation(kind); };
            tlp.Controls.Add(b, col, row);
        }

        private Button MakeMiniActBtn(string text, Color bg)
        {
            Button b = new Button();
            b.Text = text;
            b.Dock = DockStyle.Fill;
            b.Margin = new Padding(1, 0, 1, 0);
            b.BackColor = bg;
            b.ForeColor = Color.White;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.Font = new Font("Segoe UI", 7.6F, FontStyle.Bold);
            return b;
        }

        private void BuildCenterAndInspector()
        {
            splitCenterRight = new SplitContainer();
            splitCenterRight.Size = new Size(940, 620);
            splitCenterRight.Dock = DockStyle.Fill;
            splitCenterRight.Orientation = Orientation.Vertical;
            splitCenterRight.FixedPanel = FixedPanel.Panel2;
            splitCenterRight.SplitterWidth = 5;
            splitCenterRight.Panel1MinSize = 310;
            splitCenterRight.Panel2MinSize = 328;
            splitCenterRight.BackColor = Color.FromArgb(16, 20, 27);
            splitCenterRight.SizeChanged += delegate {
                if (!rightSplitInit && splitCenterRight.Width >= 680)
                {
                    rightSplitInit = true;
                    try
                    {
                        int rightW = 344;
                        int dist = splitCenterRight.Width - rightW - splitCenterRight.SplitterWidth;
                        splitCenterRight.SplitterDistance = Math.Max(splitCenterRight.Panel1MinSize, dist);
                    }
                    catch { }
                }
            };
            splitOuter.Panel2.Controls.Add(splitCenterRight);

            // === ZONE 2: CENTER FULL-HEIGHT CANVAS + TABBED G-CODE (2 non-overlapping auto-wrapping header rows!) ===
            if (visToolTip == null) visToolTip = new ToolTip();

            Panel pnlVisHeader = new Panel();
            pnlVisHeader.Dock = DockStyle.Top;
            pnlVisHeader.Height = 56;
            pnlVisHeader.BackColor = Color.FromArgb(24, 30, 42);
            pnlVisHeader.Padding = new Padding(4, 3, 4, 2);

            Panel pnlVisRow1 = new Panel();
            pnlVisRow1.Dock = DockStyle.Top;
            pnlVisRow1.Height = 26;

            FlowLayoutPanel flpTabs = new FlowLayoutPanel();
            flpTabs.Dock = DockStyle.Left;
            flpTabs.Width = 310;
            flpTabs.FlowDirection = FlowDirection.LeftToRight;
            flpTabs.WrapContents = false;

            btnView2D = MakeViewTabBtn("2D Чертёж", 74, delegate { SetCenterView(0); });
            btnView3D = MakeViewTabBtn("3D Сборка", 74, delegate { SetCenterView(1); });
            btnViewZ = MakeViewTabBtn("Карта Z", 62, delegate { SetCenterView(2); });
            btnViewCode = MakeViewTabBtn("G-код (.nc)", 84, delegate { SetCenterView(3); });
            flpTabs.Controls.AddRange(new Control[] { btnView2D, btnView3D, btnViewZ, btnViewCode });

            Button btnResetView = new Button();
            btnResetView.Text = "1:1";
            btnResetView.Dock = DockStyle.Right;
            btnResetView.Width = 40;
            btnResetView.BackColor = Color.FromArgb(46, 56, 74);
            btnResetView.ForeColor = Color.White;
            btnResetView.FlatStyle = FlatStyle.Flat;
            btnResetView.FlatAppearance.BorderSize = 0;
            btnResetView.Font = new Font("Segoe UI", 7.6F, FontStyle.Bold);
            visToolTip.SetToolTip(btnResetView, "Сбросить масштаб и ракурс вида");
            btnResetView.Click += delegate {
                viewZoom = 1.0; viewPanX = 0.0; viewPanY = 0.0;
                viewYaw = -0.65; viewPitch = 0.58;
                if (pnlCanvas != null) pnlCanvas.Invalidate();
            };

            // Hidden synced ComboBox for compatibility with SelfTestSuite
            cbViewMode = new ComboBox();
            cbViewMode.DropDownStyle = ComboBoxStyle.DropDownList;
            cbViewMode.Items.AddRange(new object[] { "2D", "3D", "Z-map" });
            cbViewMode.SelectedIndex = 0;
            cbViewMode.Visible = false;
            cbViewMode.SelectedIndexChanged += delegate {
                if (cbViewMode.SelectedIndex >= 0 && cbViewMode.SelectedIndex <= 2 && activeCenterView != cbViewMode.SelectedIndex)
                    SetCenterView(cbViewMode.SelectedIndex);
            };
            pnlVisRow1.Controls.Add(cbViewMode);
            pnlVisRow1.Controls.Add(btnResetView);
            pnlVisRow1.Controls.Add(flpTabs);

            FlowLayoutPanel flpVisRow2 = new FlowLayoutPanel();
            flpVisRow2.Dock = DockStyle.Top;
            flpVisRow2.AutoSize = false;
            flpVisRow2.Height = 24;
            flpVisRow2.MinimumSize = new Size(0, 24);
            flpVisRow2.FlowDirection = FlowDirection.LeftToRight;
            flpVisRow2.WrapContents = true;
            flpVisRow2.Padding = new Padding(2, 1, 2, 1);

            chkShowDims = MakeHeaderChk("Размеры", true, "Показать размерные линии на 2D-чертеже", Color.FromArgb(120, 218, 255));
            chkShowRest = MakeHeaderChk("Недорез", true, "Показать карту недореза (оставшийся материал)", Color.FromArgb(255, 145, 125));
            chkShowMachine = MakeHeaderChk("Станок", true, "Показать границы рабочего поля станка", Color.FromArgb(255, 215, 130));
            chkZExag = MakeHeaderChk("Рельеф Z×3", false, "Усилить масштаб по оси Z в 3 раза в 3D и Карте Z", Color.FromArgb(200, 220, 245));
            chkSolid3D = MakeHeaderChk("Твёрдое 3D", true, "Показать твёрдотельную 3D-модель с карманами, бобышками и фасками", Color.FromArgb(180, 215, 255));
            chkShowToolpath = MakeHeaderChk("Траектории", true, "Показать линии траектории G-кода в 2D и 3D", Color.FromArgb(110, 240, 195));
            chkShowKmm = MakeHeaderChk("КИМ", true, "Показать результаты измерений КИМ", Color.FromArgb(140, 225, 180));
            chkWholeProject = MakeHeaderChk("Весь проект", true, "Генерировать и показывать все включённые операции проекта", Color.FromArgb(255, 215, 130));
            chkWholeProject.CheckedChanged += delegate { RefreshProjectGeneration(); };

            cbActiveSetupSide = new ComboBox();
            cbActiveSetupSide.DropDownStyle = ComboBoxStyle.DropDownList;
            cbActiveSetupSide.Width = 84;
            cbActiveSetupSide.Margin = new Padding(4, 0, 2, 0);
            cbActiveSetupSide.BackColor = Color.FromArgb(18, 23, 32);
            cbActiveSetupSide.ForeColor = Color.FromArgb(200, 225, 255);
            cbActiveSetupSide.Font = new Font("Segoe UI", 7.4F, FontStyle.Bold);
            cbActiveSetupSide.Items.AddRange(new object[] { "Все стор.", "Установ 1 (A)", "Установ 2 (B)" });
            cbActiveSetupSide.SelectedIndex = 0;
            cbActiveSetupSide.SelectedIndexChanged += delegate {
                int newSide = cbActiveSetupSide.SelectedIndex - 1;
                if (project.ActiveSetupSide != newSide)
                {
                    project.ActiveSetupSide = newSide;
                    RefreshProjectGeneration();
                }
            };
            visToolTip.SetToolTip(cbActiveSetupSide, "Фильтр стороны обработки (двусторонняя обработка A/B)");

            btnPreFlight = new Button();
            btnPreFlight.Text = "✓ ОК";
            btnPreFlight.AutoSize = true;
            btnPreFlight.MinimumSize = new Size(48, 20);
            btnPreFlight.Height = 20;
            btnPreFlight.Margin = new Padding(4, 0, 2, 0);
            btnPreFlight.Padding = new Padding(3, 0, 3, 0);
            btnPreFlight.BackColor = Color.FromArgb(30, 86, 52);
            btnPreFlight.ForeColor = Color.White;
            btnPreFlight.FlatStyle = FlatStyle.Flat;
            btnPreFlight.FlatAppearance.BorderSize = 0;
            btnPreFlight.Font = new Font("Segoe UI", 7.3F, FontStyle.Bold);
            btnPreFlight.Click += delegate { PreFlightChecker.ShowPreFlightDialog(this, lastPreFlightIssues, false); };
            visToolTip.SetToolTip(btnPreFlight, "Проверка безопасности перед пуском (Pre-flight check)");

            Button btnStockSim = new Button();
            btnStockSim.Text = "Симуляция";
            btnStockSim.AutoSize = true;
            btnStockSim.MinimumSize = new Size(58, 20);
            btnStockSim.Height = 20;
            btnStockSim.Margin = new Padding(3, 0, 2, 0);
            btnStockSim.Padding = new Padding(3, 0, 3, 0);
            btnStockSim.BackColor = Color.FromArgb(36, 76, 122);
            btnStockSim.ForeColor = Color.White;
            btnStockSim.FlatStyle = FlatStyle.Flat;
            btnStockSim.FlatAppearance.BorderSize = 0;
            btnStockSim.Font = new Font("Segoe UI", 7.3F, FontStyle.Bold);
            btnStockSim.Click += delegate { StockSimulator.ShowSimulationDialog(this, project, lastGenResult); };
            visToolTip.SetToolTip(btnStockSim, "3D-симуляция снятия материала (Z-буфер) с поиском зарезов G00");

            chkAutoLevel = new CheckBox();
            chkAutoLevel.Text = "Авто-Z";
            chkAutoLevel.AutoSize = true;
            chkAutoLevel.Checked = project.EnableSurfaceAutoLevel;
            chkAutoLevel.Margin = new Padding(4, 1, 2, 0);
            chkAutoLevel.ForeColor = Color.FromArgb(200, 220, 245);
            chkAutoLevel.Font = new Font("Segoe UI", 7.4F);
            chkAutoLevel.CheckedChanged += delegate {
                if (suppressWpSync) return;
                project.EnableSurfaceAutoLevel = chkAutoLevel.Checked;
                RefreshProjectGeneration();
            };
            visToolTip.SetToolTip(chkAutoLevel, "Авто-уровень Z: коррекция G-кода по сетке пробинга стола (SurfaceAutoLeveler)");

            flpVisRow2.Controls.AddRange(new Control[] { chkShowDims, chkShowRest, chkShowMachine, chkZExag, chkSolid3D, chkShowToolpath, chkShowKmm, chkWholeProject, cbActiveSetupSide, btnPreFlight, btnStockSim, chkAutoLevel });
            pnlVisHeader.Controls.Add(flpVisRow2);
            pnlVisHeader.Controls.Add(pnlVisRow1);

            bool updatingVisHeaderH = false;
            Action updateVisHeaderHeight = delegate {
                if (updatingVisHeaderH) return;
                updatingVisHeaderH = true;
                try
                {
                    int availW = Math.Max(100, pnlVisHeader.ClientSize.Width - pnlVisHeader.Padding.Horizontal);
                    Size pref = flpVisRow2.GetPreferredSize(new Size(availW, 0));
                    int row2H = Math.Max(24, pref.Height);
                    if (flpVisRow2.Height != row2H) flpVisRow2.Height = row2H;
                    int totalH = pnlVisRow1.Height + row2H + pnlVisHeader.Padding.Vertical;
                    if (pnlVisHeader.Height != totalH) pnlVisHeader.Height = totalH;
                }
                finally { updatingVisHeaderH = false; }
            };
            pnlVisHeader.SizeChanged += delegate { updateVisHeaderHeight(); };
            pnlVisHeader.Layout += delegate { updateVisHeaderHeight(); };
            flpVisRow2.SizeChanged += delegate { updateVisHeaderHeight(); };
            updateVisHeaderHeight();

            // Bottom compact status & action bar (single-line truncated labels, zero wrapping!)
            Panel pnlBottom = new Panel();
            pnlBottom.Dock = DockStyle.Bottom;
            pnlBottom.Height = 60;
            pnlBottom.BackColor = Color.FromArgb(22, 27, 36);
            pnlBottom.Padding = new Padding(6, 3, 6, 4);

            TableLayoutPanel tlpStatus = new TableLayoutPanel();
            tlpStatus.Dock = DockStyle.Top;
            tlpStatus.Height = 20;
            tlpStatus.ColumnCount = 2;
            tlpStatus.RowCount = 1;
            tlpStatus.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46F));
            tlpStatus.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54F));

            lblProjectStatus = new Label();
            lblProjectStatus.Dock = DockStyle.Fill;
            lblProjectStatus.AutoEllipsis = true;
            lblProjectStatus.ForeColor = Color.FromArgb(126, 231, 135);
            lblProjectStatus.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            lblProjectStatus.TextAlign = ContentAlignment.MiddleLeft;
            lblProjectStatus.Text = "Готово";

            lblProjectStats = new Label();
            lblProjectStats.Dock = DockStyle.Fill;
            lblProjectStats.AutoEllipsis = true;
            lblProjectStats.ForeColor = Color.FromArgb(170, 195, 225);
            lblProjectStats.Font = new Font("Consolas", 7.4F);
            lblProjectStats.TextAlign = ContentAlignment.MiddleRight;
            lblProjectStats.Text = "";

            tlpStatus.Controls.Add(lblProjectStatus, 0, 0);
            tlpStatus.Controls.Add(lblProjectStats, 1, 0);

            TableLayoutPanel tlpActions = new TableLayoutPanel();
            tlpActions.Dock = DockStyle.Bottom;
            tlpActions.Height = 29;
            tlpActions.ColumnCount = 5;
            tlpActions.RowCount = 1;
            tlpActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 21F));
            tlpActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 24F));
            tlpActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22F));
            tlpActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 17F));
            tlpActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16F));

            Button btnSave = MakeActionBtn("Сохранить .nc", Color.FromArgb(52, 62, 82));
            btnSave.Click += BtnSaveNc_Click;
            Button btnOpenNc = MakeActionBtn("Открыть в NcStudio", Color.FromArgb(31, 92, 168));
            btnOpenNc.Click += BtnOpenNc_Click;
            Button btnRunDll = MakeActionBtn("► Пуск (DLL)", Color.FromArgb(35, 134, 54));
            btnRunDll.Click += BtnRunDll_Click;
            Button btnCopyCode = MakeActionBtn("Копир. код", Color.FromArgb(52, 62, 82));
            btnCopyCode.Click += delegate {
                string sName;
                string txt = GetActiveSelectedGCode(out sName);
                if (!string.IsNullOrEmpty(txt))
                {
                    Clipboard.SetText(txt);
                    lblProjectStatus.Text = "G-код скопирован в буфер";
                }
            };
            Button btnStop = MakeActionBtn("■ СТОП", Color.FromArgb(182, 42, 42));
            btnStop.Click += delegate { if (main != null) main.TriggerEmergencyStopAll(); };

            tlpActions.Controls.Add(btnSave, 0, 0);
            tlpActions.Controls.Add(btnOpenNc, 1, 0);
            tlpActions.Controls.Add(btnRunDll, 2, 0);
            tlpActions.Controls.Add(btnCopyCode, 3, 0);
            tlpActions.Controls.Add(btnStop, 4, 0);

            pnlBottom.Controls.Add(tlpActions);
            pnlBottom.Controls.Add(tlpStatus);

            // Center fill host: swaps Canvas vs G-code
            pnlCenterFill = new Panel();
            pnlCenterFill.Dock = DockStyle.Fill;
            pnlCenterFill.BackColor = Color.FromArgb(16, 20, 27);

            pnlCanvas = new BufferedPanel();
            pnlCanvas.Dock = DockStyle.Fill;
            pnlCanvas.BackColor = Color.FromArgb(15, 19, 26);
            pnlCanvas.Paint += PnlCanvas_Paint;
            pnlCanvas.MouseEnter += delegate { if (!pnlCanvas.Focused && !(this.ActiveControl is TextBox)) pnlCanvas.Focus(); };
            pnlCanvas.MouseWheel += delegate(object s, MouseEventArgs me) {
                double factor = (me.Delta > 0) ? 1.15 : (1.0 / 1.15);
                viewZoom = Math.Max(0.2, Math.Min(25.0, viewZoom * factor));
                pnlCanvas.Invalidate();
            };
            pnlCanvas.MouseDown += delegate(object s, MouseEventArgs me) {
                dragStart = me.Location;
                dragDown = me.Location;
                if (me.Button == MouseButtons.Right || me.Button == MouseButtons.Middle)
                {
                    draggingPan = true;
                }
                else if (me.Button == MouseButtons.Left)
                {
                    if (activeCenterView == 1 || activeCenterView == 2)
                    {
                        draggingRot = true;
                    }
                    else if (activeCenterView == 0 && isCamMode)
                    {
                        int hitIdx = HitTestCanvasOp(me.Location);
                        if (hitIdx >= 0 && hitIdx < project.Operations.Count)
                        {
                            if (hitIdx != selectedOpIndex)
                            {
                                if (millForm != null && !millForm.IsDisposed) millForm.FlushPendingEdits();
                                selectedOpIndex = hitIdx;
                                suppressOpList = true;
                                if (hitIdx < lstProjectOps.Items.Count) lstProjectOps.SelectedIndex = hitIdx;
                                suppressOpList = false;
                                millForm.LoadOperation(project.Operations[hitIdx], project.Workpiece);
                                SelectInspectorMode(false);
                            }
                            draggingOp = true;
                            dragOpIndex = hitIdx;
                            dragStartOpOffX = project.Operations[hitIdx].OffsetX;
                            dragStartOpOffY = project.Operations[hitIdx].OffsetY;
                            dragStartMouse = me.Location;
                            pnlCanvas.Cursor = Cursors.SizeAll;
                            pnlCanvas.Invalidate();
                        }
                        else
                        {
                            draggingPan = true;
                        }
                    }
                    else
                    {
                        draggingPan = true;
                    }
                }
            };
            pnlCanvas.MouseMove += delegate(object s, MouseEventArgs me) {
                int dx = me.X - dragStart.X, dy = me.Y - dragStart.Y;
                dragStart = me.Location;
                if (draggingOp && dragOpIndex >= 0 && dragOpIndex < project.Operations.Count)
                {
                    UpdateOpDrag(me.Location);
                    pnlCanvas.Invalidate();
                }
                else if (draggingPan) { viewPanX += dx; viewPanY += dy; pnlCanvas.Invalidate(); }
                else if (draggingRot)
                {
                    viewYaw += dx * 0.012;
                    viewPitch = Math.Max(-1.45, Math.Min(1.45, viewPitch + dy * 0.012));
                    pnlCanvas.Invalidate();
                }
            };
            pnlCanvas.MouseUp += delegate(object s, MouseEventArgs me) {
                bool wasClick = (me.Button == MouseButtons.Left &&
                    Math.Abs(me.X - dragDown.X) <= 5 && Math.Abs(me.Y - dragDown.Y) <= 5);
                bool wasDragOp = draggingOp;
                bool wasDragView = (draggingRot || draggingPan);
                int finishedOpIdx = dragOpIndex;
                draggingOp = false;
                dragOpIndex = -1;
                draggingPan = false;
                draggingRot = false;
                hasSnapX = false;
                hasSnapY = false;
                snapBadgeActive = false;
                pnlCanvas.Cursor = Cursors.Default;
                if (wasDragOp)
                {
                    project.SyncAssociativeOperations();
                    if (finishedOpIdx >= 0 && finishedOpIdx < project.Operations.Count && millForm != null && !millForm.IsDisposed)
                        millForm.LoadOperation(project.Operations[finishedOpIdx], project.Workpiece);
                    if (!wasClick) RefreshProjectGeneration();
                    else pnlCanvas.Invalidate();
                }
                else if (wasClick && activeCenterView == 0 && isCamMode)
                {
                    HandleCanvasClickSelect(me.Location);
                }
                else if (wasDragView && activeCenterView == 1)
                {
                    pnlCanvas.Invalidate();
                }
            };
            pnlCanvas.DoubleClick += delegate {
                viewZoom = 1.0; viewPanX = 0.0; viewPanY = 0.0;
                viewYaw = -0.65; viewPitch = 0.58;
                pnlCanvas.Invalidate();
            };

            pnlCodeToolbar = new Panel();
            pnlCodeToolbar.Dock = DockStyle.Top;
            pnlCodeToolbar.Height = 30;
            pnlCodeToolbar.BackColor = Color.FromArgb(24, 30, 42);
            pnlCodeToolbar.Padding = new Padding(6, 3, 6, 3);
            pnlCodeToolbar.Visible = false;

            Label lblProg = new Label();
            lblProg.Text = "Программа:";
            lblProg.Dock = DockStyle.Left;
            lblProg.Width = 74;
            lblProg.ForeColor = Color.FromArgb(190, 210, 235);
            lblProg.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            lblProg.TextAlign = ContentAlignment.MiddleLeft;

            btnSaveByTool = new Button();
            btnSaveByTool.Text = "Сохранить по инстр.";
            btnSaveByTool.Dock = DockStyle.Right;
            btnSaveByTool.Width = 132;
            btnSaveByTool.BackColor = Color.FromArgb(38, 92, 62);
            btnSaveByTool.ForeColor = Color.White;
            btnSaveByTool.FlatStyle = FlatStyle.Flat;
            btnSaveByTool.FlatAppearance.BorderSize = 0;
            btnSaveByTool.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            btnSaveByTool.Click += BtnSaveByTool_Click;
            if (visToolTip != null)
                visToolTip.SetToolTip(btnSaveByTool, "Сохранить каждую УП по инструменту в отдельный .nc файл");

            cbToolProgram = new ComboBox();
            cbToolProgram.Dock = DockStyle.Fill;
            cbToolProgram.DropDownStyle = ComboBoxStyle.DropDownList;
            cbToolProgram.BackColor = Color.FromArgb(16, 20, 27);
            cbToolProgram.ForeColor = Color.White;
            cbToolProgram.Font = new Font("Segoe UI", 8.0F);
            cbToolProgram.Items.Add("Весь проект");
            cbToolProgram.SelectedIndex = 0;
            cbToolProgram.SelectedIndexChanged += delegate {
                if (suppressToolProgCombo) return;
                UpdateDisplayedGCode();
            };

            pnlCodeToolbar.Controls.Add(cbToolProgram);
            pnlCodeToolbar.Controls.Add(btnSaveByTool);
            pnlCodeToolbar.Controls.Add(lblProg);

            tbProjectCode = new TextBox();
            tbProjectCode.Dock = DockStyle.Fill;
            tbProjectCode.Multiline = true;
            tbProjectCode.ReadOnly = true;
            tbProjectCode.Visible = false;
            tbProjectCode.ScrollBars = ScrollBars.Both;
            tbProjectCode.WordWrap = false;
            tbProjectCode.Font = new Font("Consolas", 8.8F);
            tbProjectCode.BackColor = Color.FromArgb(13, 17, 23);
            tbProjectCode.ForeColor = Color.FromArgb(166, 227, 161);
            tbProjectCode.BorderStyle = BorderStyle.None;

            // Backplot simulator bar (0..100% scrubber + Play/Pause/Reset)
            pnlBackplot = new Panel();
            pnlBackplot.Dock = DockStyle.Bottom;
            pnlBackplot.Height = 28;
            pnlBackplot.BackColor = Color.FromArgb(20, 25, 34);
            pnlBackplot.Padding = new Padding(4, 2, 4, 2);

            btnBpPlay = new Button();
            btnBpPlay.Text = "▶";
            btnBpPlay.Dock = DockStyle.Left;
            btnBpPlay.Width = 28;
            btnBpPlay.BackColor = Color.FromArgb(35, 118, 72);
            btnBpPlay.ForeColor = Color.White;
            btnBpPlay.FlatStyle = FlatStyle.Flat;
            btnBpPlay.FlatAppearance.BorderSize = 0;
            btnBpPlay.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            visToolTip.SetToolTip(btnBpPlay, "Симулятор прохода (Backplot): Старт / Пауза");
            btnBpPlay.Click += delegate { ToggleBackplotPlay(); };

            btnBpReset = new Button();
            btnBpReset.Text = "↺";
            btnBpReset.Dock = DockStyle.Left;
            btnBpReset.Width = 26;
            btnBpReset.BackColor = Color.FromArgb(46, 56, 74);
            btnBpReset.ForeColor = Color.White;
            btnBpReset.FlatStyle = FlatStyle.Flat;
            btnBpReset.FlatAppearance.BorderSize = 0;
            btnBpReset.Font = new Font("Segoe UI", 8.2F, FontStyle.Bold);
            visToolTip.SetToolTip(btnBpReset, "Сбросить симулятор прохода на 100%");
            btnBpReset.Click += delegate { ResetBackplot(); };

            lblBpInfo = new Label();
            lblBpInfo.Dock = DockStyle.Right;
            lblBpInfo.Width = 96;
            lblBpInfo.ForeColor = Color.FromArgb(145, 225, 255);
            lblBpInfo.Font = new Font("Consolas", 7.6F, FontStyle.Bold);
            lblBpInfo.TextAlign = ContentAlignment.MiddleRight;
            lblBpInfo.Text = "100%";

            tbBackplot = new TrackBar();
            tbBackplot.Dock = DockStyle.Fill;
            tbBackplot.Minimum = 0;
            tbBackplot.Maximum = 1000;
            tbBackplot.Value = 1000;
            tbBackplot.TickStyle = TickStyle.None;
            tbBackplot.BackColor = Color.FromArgb(20, 25, 34);
            tbBackplot.ValueChanged += delegate {
                if (suppressBackplotTrack) return;
                backplotPct = tbBackplot.Value / 10.0;
                UpdateBackplotLabel();
                if (pnlCanvas != null) pnlCanvas.Invalidate();
            };

            backplotTimer = new System.Windows.Forms.Timer();
            backplotTimer.Interval = 35;
            backplotTimer.Tick += delegate {
                if (!backplotPlaying) return;
                double next = backplotPct + 0.8;
                if (next >= 100.0)
                {
                    SetBackplotPercent(100.0);
                    backplotPlaying = false;
                    backplotTimer.Stop();
                    if (btnBpPlay != null) btnBpPlay.Text = "▶";
                }
                else
                {
                    SetBackplotPercent(next);
                }
            };

            pnlBackplot.Controls.Add(tbBackplot);
            pnlBackplot.Controls.Add(lblBpInfo);
            pnlBackplot.Controls.Add(btnBpReset);
            pnlBackplot.Controls.Add(btnBpPlay);

            pnlCenterFill.Controls.Add(pnlCanvas);
            pnlCenterFill.Controls.Add(pnlBackplot);
            pnlCenterFill.Controls.Add(tbProjectCode);
            pnlCenterFill.Controls.Add(pnlCodeToolbar);

            splitCenterRight.Panel1.Controls.Add(pnlCenterFill);
            splitCenterRight.Panel1.Controls.Add(pnlBottom);
            splitCenterRight.Panel1.Controls.Add(pnlVisHeader);

            // === ZONE 3: RIGHT CONTEXT INSPECTOR ===
            pnlInspectorHost = new Panel();
            pnlInspectorHost.Dock = DockStyle.Fill;
            pnlInspectorHost.BackColor = Color.FromArgb(26, 31, 42);
            pnlInspectorHost.Padding = new Padding(4);
            splitCenterRight.Panel2.Controls.Add(pnlInspectorHost);
        }

        private int HitTestCanvasOp(Point pt)
        {
            for (int i = canvasOpHits.Count - 1; i >= 0; i--)
            {
                if (canvasOpHits[i].Bounds.Contains(pt))
                    return canvasOpHits[i].OpIndex;
            }
            return -1;
        }

        private bool IsTextInputFocused()
        {
            Control c = this.ActiveControl;
            while (c is ContainerControl)
            {
                ContainerControl cc = (ContainerControl)c;
                if (cc.ActiveControl == null) break;
                c = cc.ActiveControl;
            }
            return (c is TextBoxBase) || (c is ComboBox) || (c is NumericUpDown);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (isCamMode && !IsTextInputFocused())
            {
                if (keyData == (Keys.Control | Keys.Z))
                {
                    if (Undo()) return true;
                }
                else if (keyData == (Keys.Control | Keys.Y))
                {
                    if (Redo()) return true;
                }
                else if (keyData == (Keys.Control | Keys.D) && selectedOpIndex >= 0 && selectedOpIndex < project.Operations.Count)
                {
                    DuplicateSelectedOperation();
                    return true;
                }
                else if (keyData == Keys.Delete && selectedOpIndex >= 0 && selectedOpIndex < project.Operations.Count)
                {
                    DeleteSelectedOperation();
                    return true;
                }
            }
            if (isCamMode && activeCenterView == 0 && !inspectorWorkpieceMode &&
                selectedOpIndex >= 0 && selectedOpIndex < project.Operations.Count &&
                !IsTextInputFocused())
            {
                Keys key = keyData & Keys.KeyCode;
                if (key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down)
                {
                    double step = 1.0;
                    if ((keyData & Keys.Shift) != 0) step = 10.0;
                    else if ((keyData & Keys.Control) != 0) step = 0.1;

                    CamOperation op = project.Operations[selectedOpIndex];
                    if (key == Keys.Left) op.OffsetX -= step;
                    else if (key == Keys.Right) op.OffsetX += step;
                    else if (key == Keys.Up) op.OffsetY += step;
                    else if (key == Keys.Down) op.OffsetY -= step;

                    op.OffsetX = Math.Round(op.OffsetX, 3);
                    op.OffsetY = Math.Round(op.OffsetY, 3);
                    project.SyncAssociativeOperations();
                    if (millForm != null && !millForm.IsDisposed)
                        millForm.LoadOperation(op, project.Workpiece);
                    ScheduleProjectRegen();
                    if (pnlCanvas != null) pnlCanvas.Invalidate();
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void UpdateOpDrag(PointF mousePt)
        {
            if (dragOpIndex < 0 || dragOpIndex >= project.Operations.Count) return;
            CamOperation op = project.Operations[dragOpIndex];
            WorkpieceSpec wp = project.Workpiece;
            double scale = Math.Max(0.05, lastViewScale);

            double dwX = (mousePt.X - dragStartMouse.X) / scale;
            double dwY = -(mousePt.Y - dragStartMouse.Y) / scale;

            double rad = wp.AngleDeg * Math.PI / 180.0;
            double cA = Math.Cos(rad), sA = Math.Sin(rad);
            bool rotActive = wp.ApplyRotation && Math.Abs(wp.AngleDeg) > 1e-4;
            double ldx = dwX, ldy = dwY;
            if (rotActive)
            {
                ldx = dwX * cA + dwY * sA;
                ldy = -dwX * sA + dwY * cA;
            }

            double rawOffX = dragStartOpOffX + ldx;
            double rawOffY = dragStartOpOffY + ldy;

            hasSnapX = false;
            hasSnapY = false;
            double bestOffX = rawOffX;
            double bestOffY = rawOffY;

            bool snapEnabled = ((Control.ModifierKeys & Keys.Alt) == 0);
            if (snapEnabled)
            {
                double tol = 6.0 / scale;
                double szX, szY;
                op.GetFeatureSize(out szX, out szY);
                double prevOffX = op.OffsetX, prevOffY = op.OffsetY;
                op.OffsetX = rawOffX; op.OffsetY = rawOffY;
                double candCx, candCy;
                op.GetEffectiveCenterOffset(wp, out candCx, out candCy);
                op.OffsetX = prevOffX; op.OffsetY = prevOffY;
                double shiftToCenterX = candCx - rawOffX;
                double shiftToCenterY = candCy - rawOffY;

                double sx0, sy0, sx1, sy1;
                wp.GetLocalStockBounds(out sx0, out sy0, out sx1, out sy1);
                double wpXMin = sx0 - wp.BaseX, wpXMax = sx1 - wp.BaseX, wpXMid = (wpXMin + wpXMax) * 0.5;
                double wpYMin = sy0 - wp.BaseY, wpYMax = sy1 - wp.BaseY, wpYMid = (wpYMin + wpYMax) * 0.5;

                double[] candPtsX = new double[] { candCx, candCx - szX * 0.5, candCx + szX * 0.5 };
                double[] candPtsY = new double[] { candCy, candCy - szY * 0.5, candCy + szY * 0.5 };

                double bestDistX = tol;
                double bestDistY = tol;

                // Snap to workpiece edges & centerlines
                double[] wpTx = new double[] { wpXMid, wpXMin, wpXMax };
                for (int t = 0; t < wpTx.Length; t++)
                {
                    for (int p = 0; p < candPtsX.Length; p++)
                    {
                        double d = Math.Abs(candPtsX[p] - wpTx[t]);
                        if (d < bestDistX)
                        {
                            bestDistX = d;
                            bestOffX = (wpTx[t] - (candPtsX[p] - candCx)) - shiftToCenterX;
                            hasSnapX = true;
                            snapGuideX = wp.BaseX + wpTx[t];
                            snapIsWorkpieceX = true;
                        }
                    }
                }
                double[] wpTy = new double[] { wpYMid, wpYMin, wpYMax };
                for (int t = 0; t < wpTy.Length; t++)
                {
                    for (int p = 0; p < candPtsY.Length; p++)
                    {
                        double d = Math.Abs(candPtsY[p] - wpTy[t]);
                        if (d < bestDistY)
                        {
                            bestDistY = d;
                            bestOffY = (wpTy[t] - (candPtsY[p] - candCy)) - shiftToCenterY;
                            hasSnapY = true;
                            snapGuideY = wp.BaseY + wpTy[t];
                            snapIsWorkpieceY = true;
                        }
                    }
                }

                // Snap to other operations' centerlines & edges
                for (int oi = 0; oi < project.Operations.Count; oi++)
                {
                    if (oi == dragOpIndex) continue;
                    CamOperation other = project.Operations[oi];
                    if (!other.Enabled || other.ParentOpId == op.Id) continue;
                    double oxC, oyC, osX, osY;
                    other.GetFeatureSize(out osX, out osY);
                    other.GetEffectiveCenterOffset(wp, out oxC, out oyC);

                    double[] oTx = new double[] { oxC, oxC - osX * 0.5, oxC + osX * 0.5 };
                    for (int t = 0; t < oTx.Length; t++)
                    {
                        for (int p = 0; p < candPtsX.Length; p++)
                        {
                            double d = Math.Abs(candPtsX[p] - oTx[t]);
                            if (d < bestDistX)
                            {
                                bestDistX = d;
                                bestOffX = (oTx[t] - (candPtsX[p] - candCx)) - shiftToCenterX;
                                hasSnapX = true;
                                snapGuideX = wp.BaseX + oTx[t];
                                snapIsWorkpieceX = false;
                            }
                        }
                    }
                    double[] oTy = new double[] { oyC, oyC - osY * 0.5, oyC + osY * 0.5 };
                    for (int t = 0; t < oTy.Length; t++)
                    {
                        for (int p = 0; p < candPtsY.Length; p++)
                        {
                            double d = Math.Abs(candPtsY[p] - oTy[t]);
                            if (d < bestDistY)
                            {
                                bestDistY = d;
                                bestOffY = (oTy[t] - (candPtsY[p] - candCy)) - shiftToCenterY;
                                hasSnapY = true;
                                snapGuideY = wp.BaseY + oTy[t];
                                snapIsWorkpieceY = false;
                            }
                        }
                    }
                }
            }

            op.OffsetX = Math.Round(bestOffX, 3);
            op.OffsetY = Math.Round(bestOffY, 3);
            project.SyncAssociativeOperations();
            if (millForm != null && !millForm.IsDisposed)
                millForm.LoadOperation(op, wp);

            snapBadgeActive = true;
            snapBadgeX = op.OffsetX;
            snapBadgeY = op.OffsetY;
            snapBadgePos = new PointF(mousePt.X + 14, mousePt.Y + 14);
        }

        private void HandleCanvasClickSelect(Point pt)
        {
            int opIdx = HitTestCanvasOp(pt);
            if (opIdx >= 0 && opIdx < project.Operations.Count)
            {
                if (millForm != null && !millForm.IsDisposed) millForm.FlushPendingEdits();
                selectedOpIndex = opIdx;
                suppressOpList = true;
                if (opIdx < lstProjectOps.Items.Count) lstProjectOps.SelectedIndex = opIdx;
                suppressOpList = false;
                millForm.LoadOperation(project.Operations[opIdx], project.Workpiece);
                SelectInspectorMode(false);
                pnlCanvas.Invalidate();
            }
        }

        private Button MakeViewTabBtn(string text, int w, EventHandler onClick)
        {
            Button b = new Button();
            b.Text = text;
            b.Size = new Size(w, 24);
            b.Margin = new Padding(0, 0, 2, 0);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            b.Click += onClick;
            return b;
        }

        private CheckBox MakeHeaderChk(string txt, bool check, string tooltip, Color fg)
        {
            CheckBox cb = new CheckBox();
            cb.Text = txt;
            cb.Checked = check;
            cb.AutoSize = true;
            cb.Margin = new Padding(4, 2, 4, 2);
            cb.Padding = new Padding(0);
            cb.ForeColor = fg;
            cb.Font = new Font("Segoe UI", 7.6F, FontStyle.Bold);
            cb.CheckedChanged += delegate { if (pnlCanvas != null) pnlCanvas.Invalidate(); };
            if (visToolTip != null && !string.IsNullOrEmpty(tooltip))
                visToolTip.SetToolTip(cb, tooltip);
            return cb;
        }

        private Button MakeActionBtn(string txt, Color bg)
        {
            Button b = new Button();
            b.Text = txt;
            b.Dock = DockStyle.Fill;
            b.Margin = new Padding(1, 0, 1, 0);
            b.BackColor = bg;
            b.ForeColor = Color.White;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            return b;
        }

        private void BuildWorkpieceCard()
        {
            gbWorkpiece = new GroupBox();
            gbWorkpiece.Text = "Заготовка и база G54";
            gbWorkpiece.ForeColor = Color.FromArgb(126, 231, 135);
            gbWorkpiece.Dock = DockStyle.Fill;
            gbWorkpiece.BackColor = Color.FromArgb(30, 36, 48);
            gbWorkpiece.Visible = false;
            pnlInspectorHost.Controls.Add(gbWorkpiece);

            gbWorkpiece.Controls.Add(MakeLbl("G54 X:", 10, 27, 44));
            tbWpX = MakeWpTb("0.000", 56, 24, 62, "wpX");
            gbWorkpiece.Controls.Add(tbWpX);

            gbWorkpiece.Controls.Add(MakeLbl("Y:", 124, 27, 18));
            tbWpY = MakeWpTb("0.000", 142, 24, 62, "wpY");
            gbWorkpiece.Controls.Add(tbWpY);

            gbWorkpiece.Controls.Add(MakeLbl("Z верха:", 208, 27, 50));
            tbWpZ = MakeWpTb("0.000", 258, 24, 58, "wpZ");
            gbWorkpiece.Controls.Add(tbWpZ);

            gbWorkpiece.Controls.Add(MakeLbl("Привязка X/Y:", 10, 58, 86));
            cbWpOrigin = new ComboBox();
            cbWpOrigin.DropDownStyle = ComboBoxStyle.DropDownList;
            cbWpOrigin.Location = new Point(98, 55);
            cbWpOrigin.Size = new Size(218, 22);
            cbWpOrigin.BackColor = Color.FromArgb(20, 24, 32);
            cbWpOrigin.ForeColor = Color.White;
            cbWpOrigin.Items.AddRange(new object[] { "Центр заготовки", "Левый нижний угол" });
            cbWpOrigin.SelectedIndex = 0;
            cbWpOrigin.SelectedIndexChanged += delegate {
                if (!suppressWpSync) { SyncUiToWorkpiece(); ScheduleProjectRegen(); }
            };
            gbWorkpiece.Controls.Add(cbWpOrigin);

            gbWorkpiece.Controls.Add(MakeLbl("Форма:", 10, 90, 48));
            cbWpShape = new ComboBox();
            cbWpShape.DropDownStyle = ComboBoxStyle.DropDownList;
            cbWpShape.Location = new Point(58, 87);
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

            gbWorkpiece.Controls.Add(MakeLbl("Высота Z:", 188, 90, 68));
            tbWpThick = MakeWpTb("10.0", 258, 87, 58, "wpH");
            gbWorkpiece.Controls.Add(tbWpThick);

            gbWorkpiece.Controls.Add(MakeLbl("Ширина X / Ø:", 10, 122, 86));
            tbWpWidthX = MakeWpTb("100.0", 98, 119, 64, "wpW");
            gbWorkpiece.Controls.Add(tbWpWidthX);

            gbWorkpiece.Controls.Add(MakeLbl("Длина Y:", 172, 122, 64));
            tbWpLengthY = MakeWpTb("60.0", 238, 119, 78, "wpL");
            gbWorkpiece.Controls.Add(tbWpLengthY);

            chkWpRot = new CheckBox();
            chkWpRot.Text = "Поворот ∠ (°):";
            chkWpRot.Checked = false;
            chkWpRot.Location = new Point(10, 152);
            chkWpRot.Size = new Size(106, 22);
            chkWpRot.Font = new Font("Segoe UI", 7.8F);
            chkWpRot.ForeColor = Color.FromArgb(228, 236, 250);
            chkWpRot.CheckedChanged += delegate {
                if (!suppressWpSync) { SyncUiToWorkpiece(); ScheduleProjectRegen(); }
            };
            gbWorkpiece.Controls.Add(chkWpRot);

            tbWpAngle = MakeWpTb("0.00", 118, 152, 56, "wpAng");
            gbWorkpiece.Controls.Add(tbWpAngle);

            btnWpProbeAngle = MakeWpSmallBtn("Замер ∠", 178, 151, 70, Color.FromArgb(35, 96, 118));
            btnWpProbeAngle.Click += delegate {
                millForm.ProbeAngleInteractive(this, delegate(double ang, bool en) {
                    ApplyProbedPartAngle(ang, en);
                });
            };
            gbWorkpiece.Controls.Add(btnWpProbeAngle);

            Button btnWpReset = MakeWpSmallBtn("0,0,0", 252, 151, 64, Color.FromArgb(46, 56, 74));
            btnWpReset.Click += delegate {
                suppressWpSync = true;
                project.Workpiece.BaseX = 0.0; project.Workpiece.BaseY = 0.0; project.Workpiece.ZTop = 0.0;
                project.Workpiece.AngleDeg = 0.0; project.Workpiece.ApplyRotation = false;
                suppressWpSync = false;
                SyncWorkpieceToUi();
                ScheduleProjectRegen();
            };
            gbWorkpiece.Controls.Add(btnWpReset);

            Label lStock = new Label();
            lStock.Text = "Припуск заготовки (мм):";
            lStock.Location = new Point(10, 181);
            lStock.Size = new Size(194, 16);
            lStock.ForeColor = Color.FromArgb(230, 162, 60);
            lStock.Font = new Font("Segoe UI", 7.7F, FontStyle.Bold);
            gbWorkpiece.Controls.Add(lStock);

            btnWpProbeStockTopZ = MakeWpSmallBtn("Замер Z+ щупом", 206, 176, 110, Color.FromArgb(148, 92, 28));
            btnWpProbeStockTopZ.Height = 20;
            btnWpProbeStockTopZ.Font = new Font("Segoe UI", 7.2F, FontStyle.Bold);
            if (visToolTip != null)
                visToolTip.SetToolTip(btnWpProbeStockTopZ, "Подхватить реальный припуск Z+ со щупа (DRO / последний замер Z / КИМ)");
            btnWpProbeStockTopZ.Click += delegate {
                string msg;
                bool ok = TryApplyProbeStockTopZ(out msg);
                if (lblProjectStatus != null && !string.IsNullOrEmpty(msg)) lblProjectStatus.Text = msg;
                if (!ok)
                    MessageBox.Show(this, msg, "Замер припуска Z+ щупом", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            gbWorkpiece.Controls.Add(btnWpProbeStockTopZ);

            gbWorkpiece.Controls.Add(MakeLbl("Z+:", 10, 202, 22));
            tbStockTopZ = MakeWpTb("0", 33, 199, 44, "stockZTop");
            gbWorkpiece.Controls.Add(tbStockTopZ);
            gbWorkpiece.Controls.Add(MakeLbl("Z-:", 84, 202, 20));
            tbStockBottomZ = MakeWpTb("0", 105, 199, 44, "stockZBot");
            gbWorkpiece.Controls.Add(tbStockBottomZ);
            gbWorkpiece.Controls.Add(MakeLbl("X±:", 156, 202, 24));
            tbStockSideX = MakeWpTb("0", 181, 199, 44, "stockSideX");
            gbWorkpiece.Controls.Add(tbStockSideX);
            gbWorkpiece.Controls.Add(MakeLbl("Y±:", 232, 202, 24));
            tbStockSideY = MakeWpTb("0", 257, 199, 44, "stockSideY");
            gbWorkpiece.Controls.Add(tbStockSideY);

            Button btnWpDro = MakeWpSmallBtn("Взять DRO", 10, 228, 98, Color.FromArgb(46, 72, 112));
            btnWpDro.Click += delegate {
                double dx, dy, dz;
                if (main.TryGetLiveDro(out dx, out dy, out dz))
                {
                    project.Workpiece.BaseX = dx; project.Workpiece.BaseY = dy; project.Workpiece.ZTop = dz;
                    SyncWorkpieceToUi();
                    ScheduleProjectRegen();
                }
                else MessageBox.Show("DLL-мост не подключён — не удалось прочитать DRO.", "DRO", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            gbWorkpiece.Controls.Add(btnWpDro);

            Button btnWpCorners = MakeWpSmallBtn("По углам", 112, 228, 98, Color.FromArgb(35, 96, 118));
            btnWpCorners.Click += delegate {
                bool isInt; List<ScanPoint> cPts; MeasuredFeature feat;
                if (!ScanForm.ShowCornersDialog(this, main, false, "Применить к заготовке", out isInt, out cPts, out feat)) return;
                if (feat == null || !feat.Valid) return;
                project.Workpiece.Shape = 0;
                project.Workpiece.WidthX = feat.WidthX;
                project.Workpiece.LengthY = feat.WidthY;
                project.Workpiece.OriginMode = 0;
                project.Workpiece.BaseX = feat.CenterX;
                project.Workpiece.BaseY = feat.CenterY;
                project.Workpiece.ZTop = feat.ZTop;
                project.Workpiece.AngleDeg = feat.AngleDeg;
                project.Workpiece.ApplyRotation = (Math.Abs(feat.AngleDeg) > 0.05);
                SyncWorkpieceToUi();
                RefreshProjectGeneration();
            };
            gbWorkpiece.Controls.Add(btnWpCorners);

            Button btnWpProbe = MakeWpSmallBtn("Обмер КИМ", 214, 228, 102, Color.FromArgb(35, 118, 72));
            btnWpProbe.Click += delegate { SwitchSubMode(false); };
            gbWorkpiece.Controls.Add(btnWpProbe);

            // CNC Machine travel limits
            chkMachLimits = new CheckBox();
            chkMachLimits.Text = "Поле станка (мм):";
            chkMachLimits.Checked = true;
            chkMachLimits.Location = new Point(10, 260);
            chkMachLimits.Size = new Size(134, 22);
            chkMachLimits.Font = new Font("Segoe UI", 7.9F, FontStyle.Bold);
            chkMachLimits.ForeColor = Color.FromArgb(255, 215, 130);
            chkMachLimits.CheckedChanged += delegate {
                if (!suppressWpSync) { SyncUiToWorkpiece(); ScheduleProjectRegen(); }
            };
            gbWorkpiece.Controls.Add(chkMachLimits);

            gbWorkpiece.Controls.Add(MakeLbl("X:", 10, 287, 18));
            tbMachX = MakeWpTb("300", 28, 284, 68, "machX");
            gbWorkpiece.Controls.Add(tbMachX);
            gbWorkpiece.Controls.Add(MakeLbl("Y:", 108, 287, 18));
            tbMachY = MakeWpTb("400", 126, 284, 68, "machY");
            gbWorkpiece.Controls.Add(tbMachY);
            gbWorkpiece.Controls.Add(MakeLbl("Z:", 206, 287, 18));
            tbMachZ = MakeWpTb("100", 224, 284, 68, "machZ");
            gbWorkpiece.Controls.Add(tbMachZ);

            gbWorkpiece.Controls.Add(MakeLbl("Переворот (Уст.2):", 10, 315, 108));
            cbWpFlipAxis = new ComboBox();
            cbWpFlipAxis.DropDownStyle = ComboBoxStyle.DropDownList;
            cbWpFlipAxis.Location = new Point(120, 312);
            cbWpFlipAxis.Size = new Size(196, 22);
            cbWpFlipAxis.BackColor = Color.FromArgb(20, 24, 32);
            cbWpFlipAxis.ForeColor = Color.White;
            cbWpFlipAxis.Items.AddRange(new object[] { "По X (вокруг X: Y→-Y)", "По Y (вокруг Y: X→-X)" });
            cbWpFlipAxis.SelectedIndex = 0;
            cbWpFlipAxis.SelectedIndexChanged += delegate {
                if (!suppressWpSync) { SyncUiToWorkpiece(); ScheduleProjectRegen(); }
            };
            gbWorkpiece.Controls.Add(cbWpFlipAxis);

            Label lHelp = new Label();
            lHelp.Text = "Совет: кликните по операции в дереве слева\r\nили прямо по элементу на 2D-чертеже,\r\nчтобы редактировать её параметры здесь.";
            lHelp.Location = new Point(10, 342);
            lHelp.Size = new Size(306, 52);
            lHelp.ForeColor = Color.FromArgb(148, 170, 200);
            lHelp.Font = new Font("Segoe UI", 8.0F);
            gbWorkpiece.Controls.Add(lHelp);
        }

        private void BuildOpEditorHost()
        {
            pnlOpEditorHost = new Panel();
            pnlOpEditorHost.Dock = DockStyle.Fill;
            pnlOpEditorHost.BackColor = Color.FromArgb(31, 37, 50);
            pnlInspectorHost.Controls.Add(pnlOpEditorHost);

            millForm = new MillForm(main);
            millForm.HostedMode = true;
            millForm.TopLevel = false;
            millForm.FormBorderStyle = FormBorderStyle.None;
            millForm.Dock = DockStyle.Fill;
            millForm.SetToolLibrary(toolLibrary);
            millForm.OperationChanged += delegate {
                UpdateSelectedOpListTitle();
                ScheduleProjectRegen();
            };
            millForm.ActiveParamChanged += delegate(string pName) {
                activeFocusParam = pName ?? "";
                if (pnlCanvas != null && activeCenterView == 0) pnlCanvas.Invalidate();
            };
            millForm.ToolLibraryRequested += delegate { OpenToolLibraryDialog(); };
            pnlOpEditorHost.Controls.Add(millForm);
            millForm.Show();
        }

        private void OpenToolLibraryDialog()
        {
            using (ToolLibraryDialog dlg = new ToolLibraryDialog(toolLibrary))
            {
                dlg.ShowDialog(this);
            }
            if (btnTreeTools != null) btnTreeTools.Text = "Инструменты (" + toolLibrary.Tools.Count + ")";
            if (millForm != null && !millForm.IsDisposed) millForm.RefreshToolPresetDropdown();
            RefreshOpsList(selectedOpIndex);
        }

        private Label MakeLbl(string txt, int x, int y, int w)
        {
            Label l = new Label();
            l.Text = txt;
            l.Location = new Point(x, y);
            l.Size = new Size(w, 16);
            l.ForeColor = Color.FromArgb(200, 212, 228);
            l.Font = new Font("Segoe UI", 7.8F);
            return l;
        }

        private TextBox MakeWpTb(string def, int x, int y, int w, string focusName)
        {
            TextBox tb = new TextBox();
            tb.Text = def;
            tb.Location = new Point(x, y);
            tb.Size = new Size(w, 21);
            tb.BackColor = Color.FromArgb(16, 20, 27);
            tb.ForeColor = Color.White;
            tb.BorderStyle = BorderStyle.FixedSingle;
            tb.Font = new Font("Consolas", 8.2F);
            tb.TextChanged += delegate {
                if (!suppressWpSync) { SyncUiToWorkpiece(); ScheduleProjectRegen(); }
            };
            tb.Enter += delegate { activeFocusParam = focusName; if (pnlCanvas != null && activeCenterView == 0) pnlCanvas.Invalidate(); };
            tb.Leave += delegate { activeFocusParam = ""; if (pnlCanvas != null && activeCenterView == 0) pnlCanvas.Invalidate(); };
            return tb;
        }

        private Button MakeWpSmallBtn(string txt, int x, int y, int w, Color bg)
        {
            Button b = new Button();
            b.Text = txt;
            b.Location = new Point(x, y);
            b.Size = new Size(w, 24);
            b.BackColor = bg;
            b.ForeColor = Color.White;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            return b;
        }

        private static double ParseD(TextBox tb, double fallback)
        {
            if (tb == null) return fallback;
            string s = (tb.Text ?? "").Trim().Replace(',', '.');
            double v;
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v))
                return v;
            return fallback;
        }

        public void SyncWorkpieceToUi()
        {
            suppressWpSync = true;
            try
            {
                WorkpieceSpec wp = project.Workpiece;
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
                if (tbStockTopZ != null) tbStockTopZ.Text = wp.StockTopZ.ToString("0.###", CultureInfo.InvariantCulture);
                if (tbStockBottomZ != null) tbStockBottomZ.Text = wp.StockBottomZ.ToString("0.###", CultureInfo.InvariantCulture);
                if (tbStockSideX != null) tbStockSideX.Text = wp.StockSideX.ToString("0.###", CultureInfo.InvariantCulture);
                if (tbStockSideY != null) tbStockSideY.Text = wp.StockSideY.ToString("0.###", CultureInfo.InvariantCulture);
                if (chkMachLimits != null) chkMachLimits.Checked = wp.EnableMachineLimits;
                if (tbMachX != null) tbMachX.Text = wp.MachineMaxX.ToString("0.#", CultureInfo.InvariantCulture);
                if (tbMachY != null) tbMachY.Text = wp.MachineMaxY.ToString("0.#", CultureInfo.InvariantCulture);
                if (tbMachZ != null) tbMachZ.Text = wp.MachineMaxZ.ToString("0.#", CultureInfo.InvariantCulture);
                if (cbWpFlipAxis != null) cbWpFlipAxis.SelectedIndex = (wp.FlipAxis == 1) ? 1 : 0;
                if (cbActiveSetupSide != null)
                {
                    int targetSideIdx = Math.Max(0, Math.Min(2, project.ActiveSetupSide + 1));
                    if (cbActiveSetupSide.SelectedIndex != targetSideIdx)
                        cbActiveSetupSide.SelectedIndex = targetSideIdx;
                }
                if (chkAutoLevel != null && chkAutoLevel.Checked != project.EnableSurfaceAutoLevel)
                    chkAutoLevel.Checked = project.EnableSurfaceAutoLevel;
                UpdateTreeWorkpieceLabel();
            }
            finally { suppressWpSync = false; }
            if (millForm != null && !millForm.IsDisposed) millForm.SyncWorkpieceToControls();
        }

        private void UpdateTreeWorkpieceLabel()
        {
            if (btnTreeWorkpiece == null) return;
            WorkpieceSpec wp = project.Workpiece;
            if (wp.Shape == 1)
                btnTreeWorkpiece.Text = string.Format(CultureInfo.InvariantCulture, "Заготовка: Ø{0:0.#} H{1:0.#}", wp.WidthX, wp.Thickness);
            else
                btnTreeWorkpiece.Text = string.Format(CultureInfo.InvariantCulture, "Заготовка: {0:0.#}×{1:0.#} H{2:0.#}", wp.WidthX, wp.LengthY, wp.Thickness);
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
            wp.Thickness = Math.Max(0.1, ParseD(tbWpThick, wp.Thickness));
            wp.AngleDeg = ParseD(tbWpAngle, wp.AngleDeg);
            if (chkWpRot != null) wp.ApplyRotation = chkWpRot.Checked;
            wp.StockTopZ = Math.Max(0.0, ParseD(tbStockTopZ, wp.StockTopZ));
            wp.StockBottomZ = Math.Max(0.0, ParseD(tbStockBottomZ, wp.StockBottomZ));
            wp.StockSideX = Math.Max(0.0, ParseD(tbStockSideX, wp.StockSideX));
            wp.StockSideY = Math.Max(0.0, ParseD(tbStockSideY, wp.StockSideY));
            if (chkMachLimits != null) wp.EnableMachineLimits = chkMachLimits.Checked;
            wp.MachineMaxX = Math.Max(10.0, ParseD(tbMachX, wp.MachineMaxX));
            wp.MachineMaxY = Math.Max(10.0, ParseD(tbMachY, wp.MachineMaxY));
            wp.MachineMaxZ = Math.Max(5.0, ParseD(tbMachZ, wp.MachineMaxZ));
            if (cbWpFlipAxis != null) wp.FlipAxis = (cbWpFlipAxis.SelectedIndex == 1) ? 1 : 0;
            UpdateTreeWorkpieceLabel();
            if (millForm != null && !millForm.IsDisposed)
            {
                millForm.SetWorkpieceContext(wp);
                millForm.SyncWorkpieceToControls();
            }
        }

        private string FormatOpListItem(int index, CamOperation op)
        {
            string tBadge = (op.ToolNumber > 0) ? (" [T" + op.ToolNumber + "]") : "";
            string tpBadge = op.ShowToolpath ? "" : "[—] ";
            string sideBadge = (op.SetupSide == 1) ? "[B] " : "";
            string szBadge = (op.StartZ > 0.01) ? string.Format(CultureInfo.InvariantCulture, " (Z-{0:0.#})", op.StartZ) : "";
            return tpBadge + sideBadge + (index + 1) + ". " + op.DisplayTitle() + szBadge + tBadge;
        }

        private void ToggleSelectedOpToolpath()
        {
            if (selectedOpIndex < 0 || selectedOpIndex >= project.Operations.Count) return;
            CamOperation op = project.Operations[selectedOpIndex];
            op.ShowToolpath = !op.ShowToolpath;
            UpdateSelectedOpListTitle();
            if (pnlCanvas != null) pnlCanvas.Invalidate();
            if (lblProjectStatus != null)
                lblProjectStatus.Text = op.ShowToolpath
                    ? ("Траектория показана: " + op.DisplayTitle())
                    : ("Траектория скрыта: " + op.DisplayTitle());
        }

        private bool IsSegToolpathVisible(ToolpathSeg s)
        {
            if (s.OpId <= 0) return true;
            CamOperation op = project.FindOperationById(s.OpId);
            return (op == null || op.ShowToolpath);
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
                    lstProjectOps.Items.Add(FormatOpListItem(i, op), op.Enabled);
                }
                if (selectIdx >= 0 && selectIdx < lstProjectOps.Items.Count)
                {
                    selectedOpIndex = selectIdx;
                    lstProjectOps.SelectedIndex = selectIdx;
                }
                else selectedOpIndex = -1;
            }
            finally { suppressOpList = false; }
        }

        private void UpdateSelectedOpListTitle()
        {
            if (lstProjectOps == null || selectedOpIndex < 0 || selectedOpIndex >= project.Operations.Count) return;
            if (selectedOpIndex >= lstProjectOps.Items.Count) return;
            suppressOpList = true;
            try
            {
                CamOperation op = project.Operations[selectedOpIndex];
                lstProjectOps.Items[selectedOpIndex] = FormatOpListItem(selectedOpIndex, op);
                lstProjectOps.SetItemChecked(selectedOpIndex, op.Enabled);
            }
            finally { suppressOpList = false; }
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
            PushUndoSnapshot();
            CamOperation op = CamOperation.CreateDefault(kind);
            if (project.ActiveSetupSide >= 0) op.SetupSide = project.ActiveSetupSide;
            if (kind == CamOpKind.FaceMill || kind == CamOpKind.Chamfer45)
            {
                op.WidthX = project.Workpiece.WidthX;
                op.WidthY = project.Workpiece.LengthY;
            }
            project.AddOperation(op);
            int idx = project.Operations.Count - 1;
            RefreshOpsList(idx);
            millForm.LoadOperation(op, project.Workpiece);
            SelectInspectorMode(false);
            RefreshProjectGeneration();
        }

        private void DuplicateSelectedOperation()
        {
            if (selectedOpIndex < 0 || selectedOpIndex >= project.Operations.Count) return;
            if (millForm != null && !millForm.IsDisposed) millForm.FlushPendingEdits();
            PushUndoSnapshot();
            CamOperation copy = project.DuplicateOperationWithChamfers(selectedOpIndex);
            if (copy == null) return;
            int idx = project.Operations.IndexOf(copy);
            if (idx < 0) idx = project.Operations.Count - 1;
            RefreshOpsList(idx);
            millForm.LoadOperation(copy, project.Workpiece);
            SelectInspectorMode(false);
            RefreshProjectGeneration();
        }

        public void MirrorSelectedOperation(bool mirrorX, bool mirrorY)
        {
            if (selectedOpIndex < 0 || selectedOpIndex >= project.Operations.Count) return;
            if (millForm != null && !millForm.IsDisposed) millForm.FlushPendingEdits();
            PushUndoSnapshot();
            CamOperation copy = project.MirrorOperation(selectedOpIndex, mirrorX, mirrorY);
            if (copy == null) return;
            int idx = project.Operations.IndexOf(copy);
            if (idx < 0) idx = project.Operations.Count - 1;
            RefreshOpsList(idx);
            millForm.LoadOperation(copy, project.Workpiece);
            SelectInspectorMode(false);
            RefreshProjectGeneration();
        }

        public void GroupProjectByTools()
        {
            if (project.Operations.Count <= 1) return;
            if (millForm != null && !millForm.IsDisposed) millForm.FlushPendingEdits();
            PushUndoSnapshot();
            project.GroupOperationsByTool();
            int idx = Math.Max(0, Math.Min(selectedOpIndex, project.Operations.Count - 1));
            RefreshOpsList(idx);
            if (idx < project.Operations.Count)
                millForm.LoadOperation(project.Operations[idx], project.Workpiece);
            RefreshProjectGeneration();
            if (lblProjectStatus != null) lblProjectStatus.Text = "Операции сгруппированы по фрезам";
        }

        public void AddFastenerHoleViaDialog()
        {
            if (millForm != null && !millForm.IsDisposed) millForm.FlushPendingEdits();
            int stdIdx, sizeIdx;
            double ox, oy, sz, td;
            if (!FastenerHoleHelper.ShowFastenerDialog(this, project, out stdIdx, out sizeIdx, out ox, out oy, out sz, out td))
                return;
            PushUndoSnapshot();
            int side = (project.ActiveSetupSide == 1) ? 1 : 0;
            List<CamOperation> added = FastenerHoleHelper.AddFastenerHoles(project, stdIdx, sizeIdx, ox, oy, sz, side, td);
            if (added.Count > 0)
            {
                int idx = project.Operations.IndexOf(added[0]);
                if (idx < 0) idx = project.Operations.Count - 1;
                RefreshOpsList(idx);
                millForm.LoadOperation(project.Operations[idx], project.Workpiece);
                SelectInspectorMode(false);
                RefreshProjectGeneration();
            }
        }

        public void PushUndoSnapshot()
        {
            if (project == null) return;
            undoStack.Add(project.Clone());
            if (undoStack.Count > MaxUndoSteps) undoStack.RemoveAt(0);
            redoStack.Clear();
        }

        public bool Undo()
        {
            if (undoStack.Count == 0) return false;
            if (millForm != null && !millForm.IsDisposed) millForm.FlushPendingEdits();
            redoStack.Add(project.Clone());
            PartProject prev = undoStack[undoStack.Count - 1];
            undoStack.RemoveAt(undoStack.Count - 1);
            RestoreProjectSnapshot(prev);
            if (lblProjectStatus != null) lblProjectStatus.Text = "Отмена (Ctrl+Z)";
            return true;
        }

        public bool Redo()
        {
            if (redoStack.Count == 0) return false;
            if (millForm != null && !millForm.IsDisposed) millForm.FlushPendingEdits();
            undoStack.Add(project.Clone());
            PartProject next = redoStack[redoStack.Count - 1];
            redoStack.RemoveAt(redoStack.Count - 1);
            RestoreProjectSnapshot(next);
            if (lblProjectStatus != null) lblProjectStatus.Text = "Повтор (Ctrl+Y)";
            return true;
        }

        private void RestoreProjectSnapshot(PartProject snap)
        {
            if (snap == null) return;
            project.CopyFrom(snap);
            SyncWorkpieceToUi();
            int idx = Math.Max(0, Math.Min(selectedOpIndex, project.Operations.Count - 1));
            RefreshOpsList(project.Operations.Count > 0 ? idx : -1);
            if (project.Operations.Count > 0 && millForm != null && !millForm.IsDisposed)
                millForm.LoadOperation(project.Operations[idx], project.Workpiece);
            RefreshProjectGeneration();
        }

        private ContextMenuStrip BuildProjectContextMenu()
        {
            ContextMenuStrip cms = new ContextMenuStrip();
            cms.Items.Add("Сохранить проект (.ncproj)...", null, delegate { SaveProjectDialog(); });
            cms.Items.Add("Открыть проект (.ncproj)...", null, delegate { LoadProjectDialog(); });
            cms.Items.Add(new ToolStripSeparator());
            cms.Items.Add("Экспорт 2D-контуров в DXF...", null, delegate { ExportProjectDxfViaDialog(); });
            cms.Items.Add("Лист наладки (Setup Sheet)...", null, delegate {
                FlushAllPendingEdits();
                SetupSheetExporter.ShowSetupSheetDialog(this, project, lastGenResult);
            });
            cms.Items.Add("Проверка безопасности (Pre-flight)...", null, delegate {
                FlushAllPendingEdits();
                PreFlightChecker.ShowPreFlightDialog(this, lastPreFlightIssues, false);
            });
            cms.Items.Add(new ToolStripSeparator());
            cms.Items.Add("Сгруппировать по фрезам", null, delegate { GroupProjectByTools(); });
            cms.Items.Add("Отмена (Ctrl+Z)", null, delegate { Undo(); });
            cms.Items.Add("Повтор (Ctrl+Y)", null, delegate { Redo(); });
            return cms;
        }

        public void SaveProjectToFile(string filePath)
        {
            FlushAllPendingEdits();
            SyncUiToWorkpiece();
            ProjectSerializer.SaveProject(filePath, project, toolLibrary);
            if (lblProjectStatus != null) lblProjectStatus.Text = "Проект сохранён: " + Path.GetFileName(filePath);
        }

        public void LoadProjectFromFile(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return;
            PushUndoSnapshot();
            PartProject loaded = ProjectSerializer.LoadProject(filePath, toolLibrary);
            if (loaded == null) return;
            if (btnTreeTools != null) btnTreeTools.Text = "Инструм. (" + toolLibrary.Tools.Count + ")";
            if (millForm != null && !millForm.IsDisposed) millForm.SetToolLibrary(toolLibrary);
            RestoreProjectSnapshot(loaded);
            if (lblProjectStatus != null) lblProjectStatus.Text = "Проект открыт: " + Path.GetFileName(filePath);
        }

        public void AutoSaveLastProject()
        {
            try
            {
                if (millForm != null && !millForm.IsDisposed) millForm.FlushPendingEdits();
                SyncUiToWorkpiece();
                ProjectSerializer.SaveProject(ProjectSerializer.AutoSavePath, project, toolLibrary);
            }
            catch { }
        }

        public bool TryAutoRestoreLastProject()
        {
            try
            {
                string path = ProjectSerializer.AutoSavePath;
                if (!File.Exists(path)) return false;
                PartProject loaded = ProjectSerializer.LoadProject(path, toolLibrary);
                if (loaded == null) return false;
                if (btnTreeTools != null) btnTreeTools.Text = "Инструм. (" + toolLibrary.Tools.Count + ")";
                if (millForm != null && !millForm.IsDisposed) millForm.SetToolLibrary(toolLibrary);
                RestoreProjectSnapshot(loaded);
                undoStack.Clear();
                redoStack.Clear();
                return true;
            }
            catch { return false; }
        }

        private void SaveProjectDialog()
        {
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Filter = "Проект NcStudio CAM (*.ncproj)|*.ncproj|Все файлы (*.*)|*.*";
                sfd.FileName = "part_project.ncproj";
                if (main != null) sfd.InitialDirectory = main.GetAppDir();
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                try { SaveProjectToFile(sfd.FileName); }
                catch (Exception ex) { MessageBox.Show(this, "Ошибка сохранения проекта: " + ex.Message, "Проект", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            }
        }

        private void LoadProjectDialog()
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Filter = "Проект NcStudio CAM (*.ncproj)|*.ncproj|Все файлы (*.*)|*.*";
                if (main != null) ofd.InitialDirectory = main.GetAppDir();
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                try { LoadProjectFromFile(ofd.FileName); }
                catch (Exception ex) { MessageBox.Show(this, "Ошибка открытия проекта: " + ex.Message, "Проект", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            }
        }

        private void ExportProjectDxfViaDialog()
        {
            FlushAllPendingEdits();
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Filter = "AutoCAD ASCII DXF (*.dxf)|*.dxf";
                sfd.FileName = "part_contours.dxf";
                if (main != null) sfd.InitialDirectory = main.GetAppDir();
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    DxfExporter.ExportToFile(sfd.FileName, project);
                    if (lblProjectStatus != null) lblProjectStatus.Text = "DXF экспортирован: " + Path.GetFileName(sfd.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Ошибка экспорта DXF: " + ex.Message, "Экспорт DXF", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        public double ApplyMeasuredStockTopZ(double measuredZ)
        {
            PushUndoSnapshot();
            double allowance = Math.Max(0.0, Math.Round(measuredZ - project.Workpiece.ZTop, 3));
            project.Workpiece.StockTopZ = allowance;
            SyncWorkpieceToUi();
            RefreshProjectGeneration();
            return allowance;
        }

        public bool TryApplyProbeStockTopZ(out string statusMsg)
        {
            // 1. Check live DRO from NcStudio bridge
            double dx, dy, dz;
            if (main != null && main.TryGetLiveDro(out dx, out dy, out dz))
            {
                double a = ApplyMeasuredStockTopZ(dz);
                statusMsg = string.Format(CultureInfo.InvariantCulture, "Припуск Z+ взят с DRO щупа: {0:0.###} мм (Z={1:0.###})", a, dz);
                return true;
            }
            // 2. Check last KMM Z-plane feature or Z- scan point
            if (main != null)
            {
                List<MeasuredFeature> feats = main.GetLastFeatures();
                if (feats != null)
                {
                    for (int i = feats.Count - 1; i >= 0; i--)
                    {
                        if (feats[i] != null && feats[i].Valid && feats[i].Kind == 2)
                        {
                            double a = ApplyMeasuredStockTopZ(feats[i].ZTop);
                            statusMsg = string.Format(CultureInfo.InvariantCulture, "Припуск Z+ взят из КИМ ({0}): {1:0.###} мм", feats[i].Name, a);
                            return true;
                        }
                    }
                }
                List<ScanPoint> pts = main.GetLastScanPoints();
                if (pts != null)
                {
                    for (int i = pts.Count - 1; i >= 0; i--)
                    {
                        if (pts[i] != null && pts[i].DirTag == "Z-")
                        {
                            double a = ApplyMeasuredStockTopZ(pts[i].Z);
                            statusMsg = string.Format(CultureInfo.InvariantCulture, "Припуск Z+ взят из замера Z- щупа: {0:0.###} мм", a);
                            return true;
                        }
                    }
                }
            }
            statusMsg = "Нет активного подключения к NcStudio DLL и нет сохранённых замеров Z- в КИМ. Выполните замер поверхности Z- щупом или введите припуск Z+ вручную.";
            return false;
        }

        public void SetBackplotPercent(double pct)
        {
            backplotPct = Math.Max(0.0, Math.Min(100.0, pct));
            suppressBackplotTrack = true;
            try
            {
                if (tbBackplot != null)
                    tbBackplot.Value = Math.Max(0, Math.Min(1000, (int)Math.Round(backplotPct * 10.0)));
            }
            finally { suppressBackplotTrack = false; }
            UpdateBackplotLabel();
            if (pnlCanvas != null && pnlCanvas.Visible) pnlCanvas.Invalidate();
        }

        public void ToggleBackplotPlay()
        {
            if (backplotPlaying)
            {
                backplotPlaying = false;
                if (backplotTimer != null) backplotTimer.Stop();
                if (btnBpPlay != null) btnBpPlay.Text = "▶";
            }
            else
            {
                if (backplotPct >= 99.9) SetBackplotPercent(0.0);
                backplotPlaying = true;
                if (backplotTimer != null) backplotTimer.Start();
                if (btnBpPlay != null) btnBpPlay.Text = "⏸";
            }
        }

        public void ResetBackplot()
        {
            backplotPlaying = false;
            if (backplotTimer != null) backplotTimer.Stop();
            if (btnBpPlay != null) btnBpPlay.Text = "▶";
            SetBackplotPercent(100.0);
        }

        private void UpdateBackplotLabel()
        {
            if (lblBpInfo == null) return;
            if (backplotPct >= 99.95)
            {
                lblBpInfo.Text = "100%";
                return;
            }
            double cx, cy, cz;
            int cutIdx;
            double cutFrac;
            if (ComputeBackplotCutterPos(out cx, out cy, out cz, out cutIdx, out cutFrac))
                lblBpInfo.Text = string.Format(CultureInfo.InvariantCulture, "{0:0}% Z{1:0.#}", backplotPct, cz);
            else
                lblBpInfo.Text = string.Format(CultureInfo.InvariantCulture, "{0:0}%", backplotPct);
        }

        private bool ComputeBackplotCutterPos(out double cx, out double cy, out double cz, out int maxSegIdx, out double partialFrac)
        {
            cx = 0; cy = 0; cz = 0; maxSegIdx = -1; partialFrac = 1.0;
            if (lastGenResult == null || lastGenResult.PreviewSegs == null || lastGenResult.PreviewSegs.Count == 0)
                return false;
            List<ToolpathSeg> segs = lastGenResult.PreviewSegs;
            int motionCount = 0;
            for (int i = 0; i < segs.Count; i++)
                if (segs[i].Kind != 2 && IsSegToolpathVisible(segs[i])) motionCount++;
            if (motionCount == 0) return false;

            double target = (backplotPct / 100.0) * motionCount;
            int seen = 0;
            for (int i = 0; i < segs.Count; i++)
            {
                ToolpathSeg s = segs[i];
                if (s.Kind == 2 || !IsSegToolpathVisible(s)) continue;
                if (seen + 1 >= target)
                {
                    double frac = Math.Max(0.0, Math.Min(1.0, target - seen));
                    cx = s.X1 + (s.X2 - s.X1) * frac;
                    cy = s.Y1 + (s.Y2 - s.Y1) * frac;
                    cz = s.Z1 + (s.Z2 - s.Z1) * frac;
                    maxSegIdx = i;
                    partialFrac = frac;
                    return true;
                }
                seen++;
            }
            ToolpathSeg last = segs[segs.Count - 1];
            cx = last.X2; cy = last.Y2; cz = last.Z2;
            maxSegIdx = segs.Count - 1;
            partialFrac = 1.0;
            return true;
        }

        private void AddAssociativeChamferToSelected()
        {
            if (millForm != null && !millForm.IsDisposed) millForm.FlushPendingEdits();
            int parentId = 0; // workpiece by default if no op selected
            if (selectedOpIndex >= 0 && selectedOpIndex < project.Operations.Count)
                parentId = project.Operations[selectedOpIndex].Id;
            PushUndoSnapshot();
            CamOperation chOp = project.CreateAssociativeChamfer(parentId, 1.0);
            if (chOp == null)
            {
                MessageBox.Show("Не удалось создать ассоциативную фаску для выбранного элемента.",
                    "Ассоциативная фаска", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            int idx = project.Operations.IndexOf(chOp);
            if (idx < 0) idx = project.Operations.Count - 1;
            RefreshOpsList(idx);
            millForm.LoadOperation(chOp, project.Workpiece);
            SelectInspectorMode(false);
            RefreshProjectGeneration();
            if (lblProjectStatus != null)
                lblProjectStatus.Text = "Добавлена ассоциативная фаска: " + chOp.DisplayTitle();
        }

        private void AddRestMachiningToSelected()
        {
            if (selectedOpIndex < 0 || selectedOpIndex >= project.Operations.Count)
            {
                MessageBox.Show("Выберите исходную операцию (карман или паз) для доработки углов.",
                    "Доработка", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (millForm != null && !millForm.IsDisposed) millForm.FlushPendingEdits();
            CamOperation src = project.Operations[selectedOpIndex];
            double defaultD = Math.Max(1.0, Math.Round(Math.Max(2.0, src.ToolD * 0.5), 1));
            double newToolD = defaultD;
            using (Form dlg = new Form())
            {
                dlg.Text = "Доработка углов";
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.ClientSize = new Size(280, 118);
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.BackColor = Color.FromArgb(26, 31, 42);
                dlg.ForeColor = Color.White;
                Label lbl = new Label();
                lbl.Text = string.Format(CultureInfo.InvariantCulture,
                    "Исходная фреза Ø{0:0.##} мм.\r\nДиаметр новой фрезы для доработки (мм):", src.ToolD);
                lbl.Location = new Point(12, 12);
                lbl.Size = new Size(256, 34);
                TextBox tb = new TextBox();
                tb.Text = defaultD.ToString("0.##", CultureInfo.InvariantCulture);
                tb.Location = new Point(12, 50);
                tb.Size = new Size(100, 22);
                tb.BackColor = Color.FromArgb(16, 20, 27);
                tb.ForeColor = Color.White;
                Button bOk = new Button();
                bOk.Text = "Создать";
                bOk.DialogResult = DialogResult.OK;
                bOk.Location = new Point(108, 82);
                bOk.Size = new Size(76, 26);
                bOk.BackColor = Color.FromArgb(35, 118, 72);
                bOk.FlatStyle = FlatStyle.Flat;
                Button bCancel = new Button();
                bCancel.Text = "Отмена";
                bCancel.DialogResult = DialogResult.Cancel;
                bCancel.Location = new Point(192, 82);
                bCancel.Size = new Size(76, 26);
                bCancel.BackColor = Color.FromArgb(52, 62, 82);
                bCancel.FlatStyle = FlatStyle.Flat;
                dlg.Controls.AddRange(new Control[] { lbl, tb, bOk, bCancel });
                dlg.AcceptButton = bOk;
                dlg.CancelButton = bCancel;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                newToolD = ParseD(tb, defaultD);
            }
            if (newToolD <= 0.1 || newToolD >= src.ToolD)
            {
                MessageBox.Show("Диаметр новой фрезы должен быть больше 0 и меньше диаметра исходной фрезы.",
                    "Доработка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            PushUndoSnapshot();
            CamOperation restOp = project.CreateRestMachiningOp(src.Id, newToolD);
            if (restOp == null)
            {
                MessageBox.Show("Доработка не поддерживается для этого типа операции.",
                    "Доработка", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            int idx = project.Operations.IndexOf(restOp);
            if (idx < 0) idx = project.Operations.Count - 1;
            RefreshOpsList(idx);
            millForm.LoadOperation(restOp, project.Workpiece);
            SelectInspectorMode(false);
            RefreshProjectGeneration();
            if (lblProjectStatus != null)
                lblProjectStatus.Text = "Добавлена доработка: " + restOp.DisplayTitle();
        }

        private void RefreshToolProgramCombo()
        {
            if (cbToolProgram == null) return;
            int prevIdx = cbToolProgram.SelectedIndex;
            suppressToolProgCombo = true;
            try
            {
                cbToolProgram.Items.Clear();
                cbToolProgram.Items.Add("Весь проект");
                if (lastGenResult != null && lastGenResult.ToolPrograms != null)
                {
                    for (int i = 0; i < lastGenResult.ToolPrograms.Count; i++)
                    {
                        ToolProgramChunk ch = lastGenResult.ToolPrograms[i];
                        string label = string.Format(CultureInfo.InvariantCulture,
                            "{0} — {1} (~{2:0.0} мин)",
                            ch.SuggestedFileName, ch.ToolLabel, ch.EstMinutes);
                        cbToolProgram.Items.Add(label);
                    }
                }
                if (prevIdx >= 0 && prevIdx < cbToolProgram.Items.Count)
                    cbToolProgram.SelectedIndex = prevIdx;
                else
                    cbToolProgram.SelectedIndex = 0;
            }
            finally { suppressToolProgCombo = false; }
        }

        private string GetActiveSelectedGCode(out string suggestedFileName)
        {
            suggestedFileName = "project_part.nc";
            if (cbToolProgram != null && cbToolProgram.SelectedIndex > 0 &&
                lastGenResult != null && lastGenResult.ToolPrograms != null)
            {
                int ti = cbToolProgram.SelectedIndex - 1;
                if (ti >= 0 && ti < lastGenResult.ToolPrograms.Count)
                {
                    ToolProgramChunk ch = lastGenResult.ToolPrograms[ti];
                    suggestedFileName = string.IsNullOrEmpty(ch.SuggestedFileName) ? ("tool_" + (ti + 1) + ".nc") : ch.SuggestedFileName;
                    return ch.GCode ?? "";
                }
            }
            return (lastGenResult != null ? lastGenResult.GCode : tbProjectCode.Text) ?? "";
        }

        private void UpdateDisplayedGCode()
        {
            if (tbProjectCode == null) return;
            string sName;
            tbProjectCode.Text = GetActiveSelectedGCode(out sName);
        }

        public static string SanitizeFileNameInDir(string dir, string name, string fallback)
        {
            // Security invariant: strip directory components, reject traversal, enforce canonical root containment
            string safe = Path.GetFileName((name ?? "").Trim());
            char[] invalid = Path.GetInvalidFileNameChars();
            for (int i = 0; i < invalid.Length; i++)
                safe = safe.Replace(invalid[i], '_');
            safe = safe.Trim();
            if (safe.Length == 0 || safe == "." || safe == ".." || safe.IndexOf("..", StringComparison.Ordinal) >= 0)
                safe = string.IsNullOrEmpty(fallback) ? "program.nc" : fallback;
            string rootDir = Path.GetFullPath(string.IsNullOrEmpty(dir) ? "." : dir)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string full = Path.GetFullPath(Path.Combine(rootDir, safe));
            if (!full.StartsWith(rootDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Недопустимый путь сохранения файла.");
            return full;
        }

        private void BtnSaveByTool_Click(object sender, EventArgs e)
        {
            FlushAllPendingEdits();
            if (lastGenResult == null || lastGenResult.ToolPrograms == null || lastGenResult.ToolPrograms.Count == 0)
            {
                MessageBox.Show("Нет программ по инструментам для сохранения.",
                    "Сохранить по инстр.", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (FolderBrowserDialog fbd = new FolderBrowserDialog())
            {
                fbd.Description = "Выберите папку для сохранения УП по инструментам (.nc)";
                if (main != null) fbd.SelectedPath = main.GetAppDir();
                if (fbd.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    int saved = 0;
                    for (int i = 0; i < lastGenResult.ToolPrograms.Count; i++)
                    {
                        ToolProgramChunk ch = lastGenResult.ToolPrograms[i];
                        string fName = string.IsNullOrEmpty(ch.SuggestedFileName)
                            ? ("tool_" + (i + 1) + ".nc")
                            : ch.SuggestedFileName;
                        string full = SanitizeFileNameInDir(fbd.SelectedPath, fName, "tool_" + (i + 1) + ".nc");
                        main.SaveGCodeToFile(full, ch.GCode ?? "");
                        saved++;
                    }
                    lblProjectStatus.Text = "Сохранено файлов УП по инструментам: " + saved;
                    MessageBox.Show(string.Format(CultureInfo.InvariantCulture,
                        "Успешно сохранено {0} файл(ов) .nc в папку:\r\n{1}", saved, fbd.SelectedPath),
                        "Сохранить по инстр.", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Ошибка записи файлов: " + ex.Message, "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void MoveSelectedOperation(int dir)
        {
            if (selectedOpIndex < 0 || selectedOpIndex >= project.Operations.Count) return;
            int dst = selectedOpIndex + dir;
            if (dst < 0 || dst >= project.Operations.Count) return;
            if (millForm != null && !millForm.IsDisposed) millForm.FlushPendingEdits();
            PushUndoSnapshot();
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
            string removedTitle = project.Operations[selectedOpIndex].DisplayTitle();
            PushUndoSnapshot();
            project.Operations.RemoveAt(selectedOpIndex);
            int nextIdx = Math.Min(selectedOpIndex, project.Operations.Count - 1);
            RefreshOpsList(nextIdx);
            if (nextIdx >= 0)
            {
                millForm.LoadOperation(project.Operations[nextIdx], project.Workpiece);
                SelectInspectorMode(false);
            }
            else SelectInspectorMode(true);
            RefreshProjectGeneration();
            if (lblProjectStatus != null)
                lblProjectStatus.Text = "Удалена операция: " + removedTitle + " (Ctrl+Z для отмены)";
        }

        private void ImportDxfViaDialog()
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Filter = "AutoCAD ASCII DXF (*.dxf)|*.dxf|Все файлы (*.*)|*.*";
                if (main != null) ofd.InitialDirectory = main.GetAppDir();
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                bool shift = (MessageBox.Show("Сдвинуть контуры DXF к локальному нулю (0,0)?",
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
                op.Name = string.IsNullOrEmpty(op.Contour.Name) ? ("DXF Контур #" + (i + 1)) : op.Contour.Name;
                op.OriginMode = shifted ? 1 : 0;
                project.AddOperation(op);
            }
            RefreshOpsList(firstAdded);
            millForm.LoadOperation(project.Operations[firstAdded], project.Workpiece);
            SelectInspectorMode(false);
            RefreshProjectGeneration();
        }

        public void TransferKmmFeatureToWorkpiece(MeasuredFeature f)
        {
            if (f == null || !f.Valid) return;
            project.TransferFeatureToWorkpiece(f);
            SyncWorkpieceToUi();
            SwitchSubMode(true);
            SelectInspectorMode(true);
            RefreshProjectGeneration();
            if (lblProjectStatus != null)
                lblProjectStatus.Text = "Заготовка обновлена из КИМ: " + f.Name;
        }

        public void TransferKmmFeatureToOperation(MeasuredFeature f)
        {
            if (f == null || !f.Valid)
            {
                SwitchSubMode(true);
                RefreshProjectGeneration();
                return;
            }
            if (f.Kind == 3 && main != null)
            {
                List<ScanPoint> pts = main.GetLastScanPoints();
                CamOperation cop = CamOperation.CreateDefault(CamOpKind.Contour);
                cop.Name = f.Name + " (КИМ)";
                cop.Contour = new ContourPath();
                cop.Contour.Name = cop.Name;
                cop.Contour.Closed = false;
                for (int i = 0; i < pts.Count; i++)
                {
                    if (pts[i].FeatureId != f.Id || pts[i].DirTag == "Z-") continue;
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
                SelectInspectorMode(false);
                RefreshProjectGeneration();
                return;
            }
            if (f.Kind == 2) { TransferKmmFeatureToWorkpiece(f); return; }

            List<ScanPoint> scanPts = (main != null) ? main.GetLastScanPoints() : new List<ScanPoint>();
            CamOperation op = project.AddOrUpdateOperationFromKmm(f, scanPts);
            if (op == null) return;
            int idx = project.Operations.IndexOf(op);
            if (idx < 0) idx = project.Operations.Count - 1;
            SwitchSubMode(true);
            RefreshOpsList(idx);
            millForm.LoadOperation(op, project.Workpiece);
            SelectInspectorMode(false);
            RefreshProjectGeneration();
            if (lblProjectStatus != null)
                lblProjectStatus.Text = "Из КИМ: " + op.DisplayTitle();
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

        public void InvalidateCanvas()
        {
            if (pnlCanvas != null && !pnlCanvas.IsDisposed) pnlCanvas.Invalidate();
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
            lastPreFlightIssues = PreFlightChecker.Check(project, lastGenResult);
            if (btnPreFlight != null)
            {
                int pfErr = PreFlightChecker.CountBySeverity(lastPreFlightIssues, PreFlightSeverity.Error);
                int pfWarn = PreFlightChecker.CountBySeverity(lastPreFlightIssues, PreFlightSeverity.Warning);
                if (pfErr > 0)
                {
                    btnPreFlight.Text = "✕ " + (pfErr + pfWarn);
                    btnPreFlight.BackColor = Color.FromArgb(148, 38, 42);
                }
                else if (pfWarn > 0)
                {
                    btnPreFlight.Text = "⚠ " + pfWarn;
                    btnPreFlight.BackColor = Color.FromArgb(156, 102, 24);
                }
                else
                {
                    btnPreFlight.Text = "✓ ОК";
                    btnPreFlight.BackColor = Color.FromArgb(30, 86, 52);
                }
            }
            UpdateBackplotLabel();
            if (solidRenderer != null) solidRenderer.InvalidateModel();
            RefreshToolProgramCombo();

            if (activeCenterView == 3 && tbProjectCode != null)
            {
                UpdateDisplayedGCode();
                projectCodeDirty = false;
            }
            else
            {
                projectCodeDirty = true;
            }
            if (lblProjectStatus != null)
            {
                string st = lastGenResult.HasError ? lastGenResult.ErrorSummary : lastGenResult.StatusText;
                if (project.Workpiece.ApplyRotation && Math.Abs(project.Workpiece.AngleDeg) > 1e-4 && !st.Contains("∠="))
                    st += string.Format(CultureInfo.InvariantCulture, " | ∠={0:0.00}°", project.Workpiece.AngleDeg);
                if (lastGenResult.DepthWarning) st += " | ⚠ Рез > H!";
                if (lastGenResult.MachineLimitWarning) st += " | ⚠ >Станок!";
                lblProjectStatus.Text = st;
                lblProjectStatus.ForeColor = (lastGenResult.HasError || lastGenResult.MachineLimitWarning)
                    ? Color.FromArgb(255, 110, 110)
                    : (lastGenResult.DepthWarning ? Color.FromArgb(255, 195, 85) : Color.FromArgb(126, 231, 135));
            }
            if (lblProjectStats != null)
            {
                string warn = lastGenResult.AnyZeroRpm ? " | [!]S=0" : "";
                if (lastGenResult.DepthWarning) warn += " | ⚠ >H";
                if (lastGenResult.MachineLimitWarning) warn += " | ⚠ >Станок";
                if (lastGenResult.ArcMismatchCount > 0) warn += " | ArcErr=" + lastGenResult.ArcMismatchCount;
                string covStr = (lastGenResult.CoveragePct >= 0.0)
                    ? string.Format(CultureInfo.InvariantCulture, " | {0:0}%/{1:0}%", lastGenResult.CoveragePct, lastGenResult.RestPct)
                    : "";
                lblProjectStats.Text = string.Format(CultureInfo.InvariantCulture,
                    "{0}стр {1:0.0}КБ {2:0}мм ~{3}{4}{5}",
                    lastGenResult.LineCount, lastGenResult.SizeKb, lastGenResult.CutLengthMm, lastGenResult.EstTimeText, warn, covStr);
            }
            if (pnlCanvas != null && pnlCanvas.Visible) pnlCanvas.Invalidate();
        }

        // Cached GDI+ resources for 2D/3D overlay helpers (avoids ~20-50 native handle allocations per repaint frame).
        private static readonly Pen dimPenNorm = new Pen(Color.FromArgb(100, 210, 240), 1.0F);
        private static readonly Pen dimPenHi = new Pen(Color.FromArgb(255, 165, 38), 1.8F);
        private static readonly Brush dimBrushNorm = new SolidBrush(Color.FromArgb(100, 210, 240));
        private static readonly Brush dimBrushHi = new SolidBrush(Color.FromArgb(255, 165, 38));
        private static readonly Brush dimBgBrush = new SolidBrush(Color.FromArgb(215, 15, 19, 26));
        private static readonly Brush triadBgBrush = new SolidBrush(Color.FromArgb(160, 14, 18, 26));
        private static readonly Brush gizmoBgBrush = new SolidBrush(Color.FromArgb(165, 14, 18, 26));
        private static readonly Pen gizmoBorderPen = new Pen(Color.FromArgb(90, 90, 110, 140), 1.0F);
        private static readonly Pen axisPenX = new Pen(Color.FromArgb(245, 86, 86), 2.0F);
        private static readonly Pen axisPenY = new Pen(Color.FromArgb(82, 224, 126), 2.0F);
        private static readonly Pen axisPenZ = new Pen(Color.FromArgb(95, 175, 255), 1.8F);
        private static readonly Brush axisBrushX = new SolidBrush(Color.FromArgb(245, 86, 86));
        private static readonly Brush axisBrushY = new SolidBrush(Color.FromArgb(82, 224, 126));
        private static readonly Brush axisBrushZ = new SolidBrush(Color.FromArgb(95, 175, 255));
        private static readonly Font axisLabelFont = new Font("Consolas", 7.8F, FontStyle.Bold);
        private static readonly string[] gizmoLabels = new string[] { "X", "Y", "Z" };
        private static readonly double[,] gizmoVecs = new double[,] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
        private static readonly Pen[] gizmoAxisPens = new Pen[] { axisPenX, axisPenY, new Pen(Color.FromArgb(95, 175, 255), 2.0F) };
        private static readonly Brush[] gizmoAxisBrushes = new Brush[] { axisBrushX, axisBrushY, axisBrushZ };

        // === LIVE 2D ENGINEERING DIMENSION LINE HELPER (ShopMill style) ===
        private void DrawDimLine(Graphics g, float x1, float y1, float x2, float y2, string text, bool highlight, bool vertical, Font f)
        {
            Pen pen = highlight ? dimPenHi : dimPenNorm;
            Brush bTxt = highlight ? dimBrushHi : dimBrushNorm;
            g.DrawLine(pen, x1, y1, x2, y2);
            float sz = 5.0F;
            if (!vertical)
            {
                if (Math.Abs(x2 - x1) > 12)
                {
                    float lx = Math.Min(x1, x2), rx = Math.Max(x1, x2);
                    g.DrawLine(pen, lx, y1, lx + sz, y1 - sz * 0.45F);
                    g.DrawLine(pen, lx, y1, lx + sz, y1 + sz * 0.45F);
                    g.DrawLine(pen, rx, y2, rx - sz, y2 - sz * 0.45F);
                    g.DrawLine(pen, rx, y2, rx - sz, y2 + sz * 0.45F);
                }
                SizeF ms = g.MeasureString(text, f);
                float mx = (x1 + x2 - ms.Width) * 0.5F;
                float my = y1 - ms.Height * 0.5F;
                g.FillRectangle(dimBgBrush, mx - 2, my - 1, ms.Width + 4, ms.Height + 2);
                g.DrawString(text, f, bTxt, mx, my);
            }
            else
            {
                if (Math.Abs(y2 - y1) > 12)
                {
                    float ty = Math.Min(y1, y2), by = Math.Max(y1, y2);
                    g.DrawLine(pen, x1, ty, x1 - sz * 0.45F, ty + sz);
                    g.DrawLine(pen, x1, ty, x1 + sz * 0.45F, ty + sz);
                    g.DrawLine(pen, x2, by, x2 - sz * 0.45F, by - sz);
                    g.DrawLine(pen, x2, by, x2 + sz * 0.45F, by - sz);
                }
                SizeF ms = g.MeasureString(text, f);
                float mx = x1 - ms.Width * 0.5F;
                float my = (y1 + y2 - ms.Height) * 0.5F;
                g.FillRectangle(dimBgBrush, mx - 2, my - 1, ms.Width + 4, ms.Height + 2);
                g.DrawString(text, f, bTxt, mx, my);
            }
        }

        private void DrawTriad2D(Graphics g, int W, int H)
        {
            float cx = 32F, cy = H - 46F;
            float len = 26F;
            g.FillEllipse(triadBgBrush, cx - 22F, cy - 36F, 68F, 56F);

            // X arrow right
            g.DrawLine(axisPenX, cx, cy, cx + len, cy);
            g.DrawLine(axisPenX, cx + len, cy, cx + len - 5F, cy - 3.5F);
            g.DrawLine(axisPenX, cx + len, cy, cx + len - 5F, cy + 3.5F);
            g.DrawString("X", axisLabelFont, axisBrushX, cx + len + 2F, cy - 6.5F);

            // Y arrow up
            g.DrawLine(axisPenY, cx, cy, cx, cy - len);
            g.DrawLine(axisPenY, cx, cy - len, cx - 3.5F, cy - len + 5F);
            g.DrawLine(axisPenY, cx, cy - len, cx + 3.5F, cy - len + 5F);
            g.DrawString("Y", axisLabelFont, axisBrushY, cx - 4.5F, cy - len - 13F);

            // Z out-of-plane dot+circle
            g.DrawEllipse(axisPenZ, cx - 5.5F, cy - 5.5F, 11F, 11F);
            g.FillEllipse(axisBrushZ, cx - 2.2F, cy - 2.2F, 4.4F, 4.4F);
            g.DrawString("Z", axisLabelFont, axisBrushZ, cx - 17F, cy + 1F);
        }

        private void DrawGizmo3D(Graphics g, int W, int H)
        {
            float cx = 46F, cy = H - 54F;
            float len = 28F;
            double cyaw = Math.Cos(viewYaw), syaw = Math.Sin(viewYaw), cp = Math.Cos(viewPitch), sp = Math.Sin(viewPitch);

            g.FillEllipse(gizmoBgBrush, cx - 34F, cy - 34F, 68F, 68F);
            g.DrawEllipse(gizmoBorderPen, cx - 34F, cy - 34F, 68F, 68F);

            double[] depths = new double[3];
            int[] order = new int[] { 0, 1, 2 };
            for (int i = 0; i < 3; i++)
            {
                double ry = gizmoVecs[i, 0] * syaw + gizmoVecs[i, 1] * cyaw;
                depths[i] = ry * cp - gizmoVecs[i, 2] * sp;
            }
            Array.Sort(depths, order);

            for (int k = 0; k < 3; k++)
            {
                int i = order[k];
                double dx = gizmoVecs[i, 0], dy = gizmoVecs[i, 1], dz = gizmoVecs[i, 2];
                double rx = dx * cyaw - dy * syaw;
                double ry = dx * syaw + dy * cyaw;
                double rz = dz * cp + ry * sp;
                float ex = cx + (float)(rx * len);
                float ey = cy - (float)(rz * len);
                Pen pn = gizmoAxisPens[i];
                Brush br = gizmoAxisBrushes[i];
                g.DrawLine(pn, cx, cy, ex, ey);
                double vlen = Math.Sqrt((ex - cx) * (ex - cx) + (ey - cy) * (ey - cy));
                if (vlen > 4.0)
                {
                    float ux = (float)((ex - cx) / vlen), uy = (float)((ey - cy) / vlen);
                    g.DrawLine(pn, ex, ey, ex - ux * 5F - uy * 3F, ey - uy * 5F + ux * 3F);
                    g.DrawLine(pn, ex, ey, ex - ux * 5F + uy * 3F, ey - uy * 5F - ux * 3F);
                }
                g.DrawString(gizmoLabels[i], axisLabelFont, br, ex + (ex >= cx ? 2F : -9F), ey + (ey >= cy ? -2F : -10F));
            }
            g.FillEllipse(Brushes.White, cx - 2.2F, cy - 2.2F, 4.4F, 4.4F);
        }

        private void DrawBossOverlay2D(Graphics g, CamOperation op, WorkpieceSpec wp,
            double cxL, double cyL, double ox, double oy, double scale,
            double cA, double sA, bool rotActive)
        {
            Color edgeCol = Color.FromArgb(220, 64, 224, 185);
            Color fillCol = Color.FromArgb(65, 48, 190, 155);
            using (Pen bossPen = new Pen(edgeCol, 2.0F))
            using (HatchBrush bossBrush = new HatchBrush(HatchStyle.ForwardDiagonal, fillCol, Color.FromArgb(18, 24, 64, 58)))
            using (GraphicsPath path = new GraphicsPath())
            {
                if (op.BossShape == 1)
                {
                    double r = Math.Max(0.5, op.HoleD * 0.5);
                    double rCx, rCy;
                    CamProjectGenerator.RotateXY(cxL, cyL, wp.BaseX, wp.BaseY, cA, sA, rotActive, out rCx, out rCy);
                    float rx = (float)(ox + (rCx - r) * scale);
                    float ry = (float)(oy - (rCy + r) * scale);
                    float d = (float)(r * 2.0 * scale);
                    path.AddEllipse(rx, ry, d, d);
                }
                else if (op.BossShape == 2)
                {
                    double len = Math.Max(1.0, op.SlotLength);
                    double wid = Math.Max(1.0, op.SlotWidth);
                    double r = wid * 0.5;
                    double halfStraight = Math.Max(0.0, (len - wid) * 0.5);
                    double sa = op.SlotAngleDeg * Math.PI / 180.0;
                    double cs = Math.Cos(sa), ss = Math.Sin(sa);
                    int segsPerCap = 14;
                    List<PointF> pts = new List<PointF>();
                    for (int i = 0; i <= segsPerCap; i++)
                    {
                        double a = -Math.PI * 0.5 + Math.PI * i / segsPerCap;
                        double lx = halfStraight + r * Math.Cos(a);
                        double ly = r * Math.Sin(a);
                        double wx = cxL + lx * cs - ly * ss;
                        double wy = cyL + lx * ss + ly * cs;
                        double rxW, ryW;
                        CamProjectGenerator.RotateXY(wx, wy, wp.BaseX, wp.BaseY, cA, sA, rotActive, out rxW, out ryW);
                        pts.Add(new PointF((float)(ox + rxW * scale), (float)(oy - ryW * scale)));
                    }
                    for (int i = 0; i <= segsPerCap; i++)
                    {
                        double a = Math.PI * 0.5 + Math.PI * i / segsPerCap;
                        double lx = -halfStraight + r * Math.Cos(a);
                        double ly = r * Math.Sin(a);
                        double wx = cxL + lx * cs - ly * ss;
                        double wy = cyL + lx * ss + ly * cs;
                        double rxW, ryW;
                        CamProjectGenerator.RotateXY(wx, wy, wp.BaseX, wp.BaseY, cA, sA, rotActive, out rxW, out ryW);
                        pts.Add(new PointF((float)(ox + rxW * scale), (float)(oy - ryW * scale)));
                    }
                    if (pts.Count >= 3) path.AddPolygon(pts.ToArray());
                }
                else
                {
                    double hw = Math.Max(0.5, op.WidthX * 0.5);
                    double hh = Math.Max(0.5, op.WidthY * 0.5);
                    double r = Math.Max(0.0, Math.Min(op.CornerRadius, Math.Min(hw, hh) - 0.01));
                    List<PointF> pts = new List<PointF>();
                    if (r > 0.05)
                    {
                        int seg = 6;
                        double[] acx = new double[] { hw - r, -(hw - r), -(hw - r), hw - r };
                        double[] acy = new double[] { hh - r, hh - r, -(hh - r), -(hh - r) };
                        double[] a0 = new double[] { 0, Math.PI * 0.5, Math.PI, Math.PI * 1.5 };
                        for (int ci = 0; ci < 4; ci++)
                        {
                            for (int si = 0; si <= seg; si++)
                            {
                                double a = a0[ci] + (Math.PI * 0.5 * si / seg);
                                double wx = cxL + acx[ci] + r * Math.Cos(a);
                                double wy = cyL + acy[ci] + r * Math.Sin(a);
                                double rxW, ryW;
                                CamProjectGenerator.RotateXY(wx, wy, wp.BaseX, wp.BaseY, cA, sA, rotActive, out rxW, out ryW);
                                pts.Add(new PointF((float)(ox + rxW * scale), (float)(oy - ryW * scale)));
                            }
                        }
                    }
                    else
                    {
                        double[,] crn = new double[,] { { -hw, -hh }, { hw, -hh }, { hw, hh }, { -hw, hh } };
                        for (int i = 0; i < 4; i++)
                        {
                            double rxW, ryW;
                            CamProjectGenerator.RotateXY(cxL + crn[i, 0], cyL + crn[i, 1], wp.BaseX, wp.BaseY, cA, sA, rotActive, out rxW, out ryW);
                            pts.Add(new PointF((float)(ox + rxW * scale), (float)(oy - ryW * scale)));
                        }
                    }
                    if (pts.Count >= 3) path.AddPolygon(pts.ToArray());
                }
                g.FillPath(bossBrush, path);
                g.DrawPath(bossPen, path);
            }
        }

        private void PnlCanvas_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int W = pnlCanvas.ClientSize.Width;
            int H = pnlCanvas.ClientSize.Height;
            if (W < 40 || H < 40) return;

            if (activeCenterView == 2)
            {
                if (scanForm != null)
                    scanForm.RenderPlot(g, W, H, 2, chkZExag != null && chkZExag.Checked, viewZoom, viewPanX, viewPanY, viewYaw, viewPitch);
                DrawGizmo3D(g, W, H);
                return;
            }

            WorkpieceSpec wp = project.Workpiece;
            List<ToolpathSeg> segs = (lastGenResult != null && lastGenResult.PreviewSegs != null)
                ? lastGenResult.PreviewSegs : new List<ToolpathSeg>();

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
            if (showKmm) scanForm.ComputeKmmBounds(ref minX, ref maxX, ref minY, ref maxY, ref minZ, ref maxZ, ref hasAny);

            string hud = string.Format(CultureInfo.InvariantCulture,
                "{0:0.#}×{1:0.#} H={2:0.#} | База: ({3:0.##}, {4:0.##}, Z{5:0.##}) | Опер.: {6}",
                wp.WidthX, wp.LengthY, wp.Thickness, wp.BaseX, wp.BaseY, wp.ZTop,
                (lastGenResult != null) ? lastGenResult.EnabledOpCount : 0);
            if (rotActive) hud += string.Format(CultureInfo.InvariantCulture, " | ∠={0:0.00}°", wp.AngleDeg);
            if (lastGenResult != null && lastGenResult.CoveragePct >= 0.0)
                hud += string.Format(CultureInfo.InvariantCulture, " | Покр: {0:0.0}%", lastGenResult.CoveragePct);

            if (activeCenterView == 1)
            {
                // 3D Assembly + Toolpath
                double mCx = (minX + maxX) * 0.5, mCy = (minY + maxY) * 0.5, mCz = (minZ + maxZ) * 0.5;
                double zMul = (chkZExag != null && chkZExag.Checked) ? 3.0 : 1.5;
                double maxD = Math.Max(Math.Max(10.0, maxX - minX), Math.Max(maxY - minY, (maxZ - minZ) * zMul));
                double mScale = (Math.Min(W - 60, H - 64) / (maxD * 1.25)) * viewZoom;
                double mOx = W * 0.5 + viewPanX, mOy = H * 0.5 + viewPanY;
                double cyaw = Math.Cos(viewYaw), syaw = Math.Sin(viewYaw), cp = Math.Cos(viewPitch), sp = Math.Sin(viewPitch);

                Func<double, double, double, PointF> proj3 = delegate(double px, double py, double pz) {
                    double dx = px - mCx, dy = py - mCy, dz = (pz - mCz) * zMul;
                    double rx = dx * cyaw - dy * syaw, ry = dx * syaw + dy * cyaw, rz = dz * cp + ry * sp;
                    return new PointF((float)(mOx + rx * mScale), (float)(mOy - rz * mScale));
                };

                bool useSolid = (chkSolid3D != null && chkSolid3D.Checked && solidRenderer != null);
                if (useSolid)
                {
                    solidRenderer.Render3D(g, new Rectangle(0, 0, W, H), project,
                        viewYaw, viewPitch, viewZoom, viewPanX, viewPanY, zMul, draggingRot || draggingPan,
                        minX, maxX, minY, maxY, minZ, maxZ);
                }
                else
                {
                    if (chkShowRest != null && chkShowRest.Checked && lastGenResult != null && lastGenResult.RestBitmap != null)
                    {
                        double tlx, tly, trx, try_, blx, bly;
                        CamProjectGenerator.RotateXY(lastGenResult.RestWorldX0, lastGenResult.RestWorldY1, wp.BaseX, wp.BaseY, cA, sA, rotActive, out tlx, out tly);
                        CamProjectGenerator.RotateXY(lastGenResult.RestWorldX1, lastGenResult.RestWorldY1, wp.BaseX, wp.BaseY, cA, sA, rotActive, out trx, out try_);
                        CamProjectGenerator.RotateXY(lastGenResult.RestWorldX0, lastGenResult.RestWorldY0, wp.BaseX, wp.BaseY, cA, sA, rotActive, out blx, out bly);
                        g.DrawImage(lastGenResult.RestBitmap, new PointF[] { proj3(tlx, tly, wp.ZTop), proj3(trx, try_, wp.ZTop), proj3(blx, bly, wp.ZTop) });
                    }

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
                            PointF prevT = new PointF(), prevB = new PointF();
                            for (int si = 0; si <= 36; si++)
                            {
                                double a = (2.0 * Math.PI * si) / 36;
                                double rx, ry;
                                CamProjectGenerator.RotateXY(wp.BaseX + r * Math.Cos(a), wp.BaseY + r * Math.Sin(a), wp.BaseX, wp.BaseY, cA, sA, rotActive, out rx, out ry);
                                PointF curT = proj3(rx, ry, wp.ZTop), curB = proj3(rx, ry, zBot);
                                if (si > 0) { g.DrawLine(wpPen, prevT, curT); g.DrawLine(wpPen, prevB, curB); }
                                if (si < 36 && si % 9 == 0) g.DrawLine(wpPen, curT, curB);
                                prevT = curT; prevB = curB;
                            }
                        }
                    }
                }
                if (showKmm) scanForm.DrawKmmOverlay3D(g, proj3);
                if (chkShowToolpath == null || chkShowToolpath.Checked)
                {
                    double bpX = 0, bpY = 0, bpZ = 0, bpFrac = 1.0;
                    int bpMaxIdx = -1;
                    bool bpActive = (backplotPct < 99.95) && ComputeBackplotCutterPos(out bpX, out bpY, out bpZ, out bpMaxIdx, out bpFrac);

                    using (Pen partPen = new Pen(Color.FromArgb(95, 165, 255), 1.8F))
                    using (Pen rapidPen = new Pen(Color.FromArgb(135, 145, 165), 1.1F))
                    using (Pen leadPen = new Pen(Color.FromArgb(255, 200, 75), 1.8F))
                    using (Pen cutPen = new Pen(Color.FromArgb(80, 240, 180), 2.1F))
                    {
                        rapidPen.DashStyle = DashStyle.Dash;
                        for (int pass = 0; pass < 4; pass++)
                        {
                            int want = (pass == 0) ? 2 : (pass == 1 ? 0 : (pass == 2 ? 3 : 1));
                            Pen pn = (want == 2) ? partPen : (want == 0 ? rapidPen : (want == 3 ? leadPen : cutPen));
                            for (int i = 0; i < segs.Count; i++)
                            {
                                ToolpathSeg s = segs[i];
                                if (s.Kind != want || !IsSegToolpathVisible(s)) continue;
                                if (bpActive && s.Kind != 2)
                                {
                                    if (i > bpMaxIdx) continue;
                                    if (i == bpMaxIdx)
                                    {
                                        double ex = s.X1 + (s.X2 - s.X1) * bpFrac;
                                        double ey = s.Y1 + (s.Y2 - s.Y1) * bpFrac;
                                        double ez = s.Z1 + (s.Z2 - s.Z1) * bpFrac;
                                        g.DrawLine(pn, proj3(s.X1, s.Y1, s.Z1), proj3(ex, ey, ez));
                                        continue;
                                    }
                                }
                                g.DrawLine(pn, proj3(s.X1, s.Y1, s.Z1), proj3(s.X2, s.Y2, s.Z2));
                            }
                        }
                    }

                    if (bpActive)
                    {
                        PointF pTip = proj3(bpX, bpY, bpZ);
                        PointF pTop = proj3(bpX, bpY, bpZ + 18.0);
                        using (Pen cutToolPen = new Pen(Color.FromArgb(255, 255, 90, 90), 3.0F))
                        using (Brush tipBr = new SolidBrush(Color.FromArgb(255, 255, 220, 60)))
                        {
                            g.DrawLine(cutToolPen, pTip, pTop);
                            g.FillEllipse(tipBr, pTip.X - 4, pTip.Y - 4, 8, 8);
                        }
                    }
                }
                // Axis lines from workpiece base (wp.BaseX, wp.BaseY, wp.ZTop)
                double axLenX = Math.Max(15.0, wp.WidthX * 0.35);
                double axLenY = Math.Max(15.0, wp.LengthY * 0.35);
                double axLenZ = Math.Max(10.0, wp.Thickness * 1.1);
                PointF pBase = proj3(wp.BaseX, wp.BaseY, wp.ZTop);
                using (Pen axX = new Pen(Color.FromArgb(180, 245, 86, 86), 1.4F))
                using (Pen axY = new Pen(Color.FromArgb(180, 82, 224, 126), 1.4F))
                using (Pen axZ = new Pen(Color.FromArgb(180, 95, 175, 255), 1.4F))
                {
                    axX.DashStyle = DashStyle.Dash;
                    axY.DashStyle = DashStyle.Dash;
                    axZ.DashStyle = DashStyle.Dash;
                    g.DrawLine(axX, pBase, proj3(wp.BaseX + axLenX, wp.BaseY, wp.ZTop));
                    g.DrawLine(axY, pBase, proj3(wp.BaseX, wp.BaseY + axLenY, wp.ZTop));
                    g.DrawLine(axZ, pBase, proj3(wp.BaseX, wp.BaseY, wp.ZTop + axLenZ));
                }

                PointF pG54 = proj3(wp.BaseX, wp.BaseY, wp.ZTop);
                using (Pen zp = new Pen(Color.Gold, 2F))
                using (Font fG = new Font("Consolas", 7.6F, FontStyle.Bold))
                {
                    g.DrawLine(zp, pG54.X - 7, pG54.Y, pG54.X + 7, pG54.Y);
                    g.DrawLine(zp, pG54.X, pG54.Y - 7, pG54.X, pG54.Y + 7);
                    g.DrawString("G54 (0,0)", fG, Brushes.Gold, pG54.X + 7, pG54.Y - 12);
                }
                DrawGizmo3D(g, W, H);
                using (Font fHud = new Font("Consolas", 8.0F, FontStyle.Bold))
                using (Brush bHud = new SolidBrush(Color.FromArgb(200, 225, 255)))
                    g.DrawString(hud, fHud, bHud, 8, 6);
                return;
            }

            // === 2D INTERACTIVE BLUEPRINT + LIVE DIMENSION CALLOUTS ===
            canvasOpHits.Clear();
            double pad = 52.0;
            double spX = Math.Max(10.0, maxX - minX);
            double spY = Math.Max(10.0, maxY - minY);
            double scale = Math.Min((W - pad * 2) / spX, (H - pad * 2 - 22) / spY) * viewZoom;
            if (scale < 0.05) scale = 0.05;
            double midX = (minX + maxX) * 0.5, midY = (minY + maxY) * 0.5;
            double ox = W * 0.5 - midX * scale + viewPanX;
            double oy = (H - 18) * 0.5 + midY * scale + viewPanY;
            lastViewOx = ox;
            lastViewOy = oy;
            lastViewScale = scale;

            // Subtle coordinate grid
            using (Pen gridPen = new Pen(Color.FromArgb(24, 31, 44), 1F))
            {
                double gridStep = (scale > 6.0) ? 5.0 : (scale > 2.2 ? 10.0 : (scale > 0.8 ? 20.0 : 50.0));
                double gx0 = Math.Floor((minX - 20) / gridStep) * gridStep;
                double gx1 = Math.Ceiling((maxX + 20) / gridStep) * gridStep;
                for (double gx = gx0; gx <= gx1; gx += gridStep)
                    g.DrawLine(gridPen, (float)(ox + gx * scale), 0, (float)(ox + gx * scale), H);
                double gy0 = Math.Floor((minY - 20) / gridStep) * gridStep;
                double gy1 = Math.Ceiling((maxY + 20) / gridStep) * gridStep;
                for (double gy = gy0; gy <= gy1; gy += gridStep)
                    g.DrawLine(gridPen, 0, (float)(oy - gy * scale), W, (float)(oy - gy * scale));
            }

            // World axes
            using (Pen axPen = new Pen(Color.FromArgb(52, 66, 86), 1F))
            {
                g.DrawLine(axPen, (float)ox, 6, (float)ox, H - 20);
                g.DrawLine(axPen, 6, (float)oy, W - 6, (float)oy);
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

            // Workpiece outline
            PointF[] wpScr = new PointF[4];
            for (int i = 0; i < 4; i++)
            {
                double rx, ry;
                CamProjectGenerator.RotateXY(stockCorners[i, 0], stockCorners[i, 1], wp.BaseX, wp.BaseY, cA, sA, rotActive, out rx, out ry);
                wpScr[i] = new PointF((float)(ox + rx * scale), (float)(oy - ry * scale));
            }
            using (Pen wpPen = new Pen(Color.FromArgb(145, 100, 175, 255), 1.6F))
            {
                wpPen.DashStyle = DashStyle.Dash;
                if (wp.Shape == 0) g.DrawPolygon(wpPen, wpScr);
                else
                {
                    float rr = (float)(wp.WidthX * 0.5 * scale);
                    g.DrawEllipse(wpPen, (float)(ox + wp.BaseX * scale) - rr, (float)(oy - wp.BaseY * scale) - rr, rr * 2, rr * 2);
                }
            }
            // Raw stock allowance outline (amber dashed) when StockSideX/Y > 0
            if (wp.StockSideX > 0.01 || wp.StockSideY > 0.01)
            {
                double rx0 = sx0 - wp.StockSideX, rx1 = sx1 + wp.StockSideX;
                double ry0 = sy0 - wp.StockSideY, ry1 = sy1 + wp.StockSideY;
                double[,] rawCorners = new double[,] { { rx0, ry0 }, { rx1, ry0 }, { rx1, ry1 }, { rx0, ry1 } };
                PointF[] rawScr = new PointF[4];
                for (int i = 0; i < 4; i++)
                {
                    double rx, ry;
                    CamProjectGenerator.RotateXY(rawCorners[i, 0], rawCorners[i, 1], wp.BaseX, wp.BaseY, cA, sA, rotActive, out rx, out ry);
                    rawScr[i] = new PointF((float)(ox + rx * scale), (float)(oy - ry * scale));
                }
                using (Pen rawPen = new Pen(Color.FromArgb(200, 230, 162, 60), 1.3F))
                {
                    rawPen.DashStyle = DashStyle.Dash;
                    if (wp.Shape == 0) g.DrawPolygon(rawPen, rawScr);
                    else
                    {
                        float rr = (float)((wp.WidthX * 0.5 + Math.Max(wp.StockSideX, wp.StockSideY)) * scale);
                        g.DrawEllipse(rawPen, (float)(ox + wp.BaseX * scale) - rr, (float)(oy - wp.BaseY * scale) - rr, rr * 2, rr * 2);
                    }
                }
            }

            // Clickable operation markers (hit-test boxes using effective center & feature size)
            for (int oi = 0; oi < project.Operations.Count; oi++)
            {
                CamOperation op = project.Operations[oi];
                double effCx, effCy, fSzX, fSzY;
                op.GetEffectiveCenterOffset(wp, out effCx, out effCy);
                op.GetFeatureSize(out fSzX, out fSzY);
                double cxL = wp.BaseX + effCx;
                double cyL = wp.BaseY + effCy;
                double hw = Math.Max(4.0, fSzX * 0.5);
                double hh = Math.Max(4.0, fSzY * 0.5);
                double rCx, rCy;
                CamProjectGenerator.RotateXY(cxL, cyL, wp.BaseX, wp.BaseY, cA, sA, rotActive, out rCx, out rCy);
                RectangleF rect = new RectangleF(
                    (float)(ox + (rCx - hw) * scale) - 4,
                    (float)(oy - (rCy + hh) * scale) - 4,
                    (float)(hw * 2 * scale) + 8,
                    (float)(hh * 2 * scale) + 8);
                canvasOpHits.Add(new CanvasOpHit(oi, rect));
                if (op.Kind == CamOpKind.Boss && op.Enabled)
                {
                    DrawBossOverlay2D(g, op, wp, cxL, cyL, ox, oy, scale, cA, sA, rotActive);
                }
                else if (op.Kind == CamOpKind.Contour && op.Enabled && op.TabsCount > 0)
                {
                    List<PointF> tabs = CamProjectGenerator.ComputeContourTabMarkers(op, wp);
                    using (Brush tbBr = new SolidBrush(Color.FromArgb(225, 245, 165, 50)))
                    using (Pen tbPen = new Pen(Color.FromArgb(255, 80, 40, 10), 1.0F))
                    {
                        for (int ti = 0; ti < tabs.Count; ti++)
                        {
                            double rtx, rty;
                            CamProjectGenerator.RotateXY(tabs[ti].X, tabs[ti].Y, wp.BaseX, wp.BaseY, cA, sA, rotActive, out rtx, out rty);
                            float tx = (float)(ox + rtx * scale);
                            float ty = (float)(oy - rty * scale);
                            g.FillRectangle(tbBr, tx - 4, ty - 4, 8, 8);
                            g.DrawRectangle(tbPen, tx - 4, ty - 4, 8, 8);
                        }
                    }
                }
                else if (op.Kind == CamOpKind.TextEngrave && op.Enabled)
                {
                    List<List<PointF>> strokes = StrokeFontEngraver.BuildTextStrokes(
                        op.EngraveText, op.TextHeight, op.TextAngleDeg, op.TextMirrorX, cxL, cyL);
                    using (Pen txtPen = new Pen(Color.FromArgb(220, 255, 215, 100), 1.5F))
                    {
                        for (int si = 0; si < strokes.Count; si++)
                        {
                            List<PointF> st = strokes[si];
                            for (int pi = 0; pi < st.Count - 1; pi++)
                            {
                                double x1r, y1r, x2r, y2r;
                                CamProjectGenerator.RotateXY(st[pi].X, st[pi].Y, wp.BaseX, wp.BaseY, cA, sA, rotActive, out x1r, out y1r);
                                CamProjectGenerator.RotateXY(st[pi + 1].X, st[pi + 1].Y, wp.BaseX, wp.BaseY, cA, sA, rotActive, out x2r, out y2r);
                                g.DrawLine(txtPen, (float)(ox + x1r * scale), (float)(oy - y1r * scale),
                                                   (float)(ox + x2r * scale), (float)(oy - y2r * scale));
                            }
                        }
                    }
                }
                if (oi == selectedOpIndex && isCamMode && !inspectorWorkpieceMode)
                {
                    using (Pen selPen = new Pen(Color.FromArgb(180, 255, 195, 65), 1.4F))
                    {
                        selPen.DashStyle = DashStyle.Dot;
                        g.DrawRectangle(selPen, rect.X, rect.Y, rect.Width, rect.Height);
                    }
                }
            }

            if (showKmm)
            {
                scanForm.DrawKmmOverlay2D(g, ox, oy, scale);
            }

            // Toolpath segments (with Backplot 0..100% scrubber & live cutter circle)
            if (chkShowToolpath == null || chkShowToolpath.Checked)
            {
                double bpX = 0, bpY = 0, bpZ = 0, bpFrac = 1.0;
                int bpMaxIdx = -1;
                bool bpActive = (backplotPct < 99.95) && ComputeBackplotCutterPos(out bpX, out bpY, out bpZ, out bpMaxIdx, out bpFrac);

                using (Pen partPen = new Pen(Color.FromArgb(95, 165, 255), 1.9F))
                using (Pen rapidPen = new Pen(Color.FromArgb(135, 145, 165), 1.1F))
                using (Pen leadPen = new Pen(Color.FromArgb(255, 200, 75), 1.7F))
                using (Pen cutPen = new Pen(Color.FromArgb(80, 240, 180), 2.0F))
                {
                    rapidPen.DashStyle = DashStyle.Dash;
                    for (int pass = 0; pass < 4; pass++)
                    {
                        int want = (pass == 0) ? 2 : (pass == 1 ? 0 : (pass == 2 ? 3 : 1));
                        Pen pn = (want == 2) ? partPen : (want == 0 ? rapidPen : (want == 3 ? leadPen : cutPen));
                        for (int i = 0; i < segs.Count; i++)
                        {
                            ToolpathSeg s = segs[i];
                            if (s.Kind != want || !IsSegToolpathVisible(s)) continue;
                            if (bpActive && s.Kind != 2)
                            {
                                if (i > bpMaxIdx) continue;
                                if (i == bpMaxIdx)
                                {
                                    double ex = s.X1 + (s.X2 - s.X1) * bpFrac;
                                    double ey = s.Y1 + (s.Y2 - s.Y1) * bpFrac;
                                    g.DrawLine(pn, (float)(ox + s.X1 * scale), (float)(oy - s.Y1 * scale),
                                                   (float)(ox + ex * scale), (float)(oy - ey * scale));
                                    continue;
                                }
                            }
                            g.DrawLine(pn, (float)(ox + s.X1 * scale), (float)(oy - s.Y1 * scale),
                                           (float)(ox + s.X2 * scale), (float)(oy - s.Y2 * scale));
                        }
                    }
                }

                if (bpActive)
                {
                    float cxPx = (float)(ox + bpX * scale);
                    float cyPx = (float)(oy - bpY * scale);
                    double cutterD = (lastGenResult != null && lastGenResult.CutToolD > 0.2) ? lastGenResult.CutToolD : 6.0;
                    float rPx = Math.Max(4.0F, (float)(cutterD * 0.5 * scale));
                    using (Brush cb = new SolidBrush(Color.FromArgb(120, 255, 210, 60)))
                    using (Pen cp = new Pen(Color.FromArgb(255, 255, 95, 95), 2.0F))
                    {
                        g.FillEllipse(cb, cxPx - rPx, cyPx - rPx, rPx * 2, rPx * 2);
                        g.DrawEllipse(cp, cxPx - rPx, cyPx - rPx, rPx * 2, rPx * 2);
                    }
                }
            }

            // Live engineering dimension callouts (ShopMill style with proper extension lines outside part)
            if (chkShowDims != null && chkShowDims.Checked && !rotActive)
            {
                using (Font fDim = new Font("Consolas", 7.8F, FontStyle.Bold))
                using (Pen extPen = new Pen(Color.FromArgb(115, 100, 210, 240), 1.0F))
                {
                    extPen.DashStyle = DashStyle.Dot;
                    float wx0 = (float)(ox + sx0 * scale), wx1 = (float)(ox + sx1 * scale);
                    float wy0 = (float)(oy - sy0 * scale), wy1 = (float)(oy - sy1 * scale);

                    // Overall X below workpiece
                    g.DrawLine(extPen, wx0, wy0, wx0, wy0 + 26);
                    g.DrawLine(extPen, wx1, wy0, wx1, wy0 + 26);
                    DrawDimLine(g, wx0, wy0 + 22, wx1, wy0 + 22,
                        string.Format(CultureInfo.InvariantCulture, "X={0:0.#}", wp.WidthX), activeFocusParam == "wpW", false, fDim);

                    // Overall Y right of workpiece
                    g.DrawLine(extPen, wx1, wy1, wx1 + 32, wy1);
                    g.DrawLine(extPen, wx1, wy0, wx1 + 32, wy0);
                    DrawDimLine(g, wx1 + 26, wy1, wx1 + 26, wy0,
                        string.Format(CultureInfo.InvariantCulture, "Y={0:0.#}", wp.LengthY), activeFocusParam == "wpL", true, fDim);

                    if (selectedOpIndex >= 0 && selectedOpIndex < project.Operations.Count)
                    {
                        CamOperation sop = project.Operations[selectedOpIndex];
                        double geomCx = wp.BaseX + sop.OffsetX;
                        double geomCy = wp.BaseY + sop.OffsetY;
                        if (sop.Kind == CamOpKind.HoleGrid)
                        {
                            geomCx += Math.Max(0, (sop.CountX - 1) * sop.StepX) * 0.5;
                            geomCy += Math.Max(0, (sop.CountY - 1) * sop.StepY) * 0.5;
                        }
                        else if (sop.OriginMode == 1 && (sop.Kind == CamOpKind.RectPocket || sop.Kind == CamOpKind.FaceMill || sop.Kind == CamOpKind.Chamfer45))
                        {
                            geomCx += sop.WidthX * 0.5;
                            geomCy += sop.WidthY * 0.5;
                        }
                        else if (sop.OriginMode == 1 && sop.Kind == CamOpKind.Slot)
                        {
                            geomCx += sop.SlotLength * 0.5;
                        }

                        float sxOp = (float)(ox + geomCx * scale);
                        float syOp = (float)(oy - geomCy * scale);

                        // Crosshair at operation geometric center
                        using (Pen cpPen = new Pen(Color.FromArgb(200, 255, 195, 65), 1.2F))
                        {
                            g.DrawLine(cpPen, sxOp - 5, syOp, sxOp + 5, syOp);
                            g.DrawLine(cpPen, sxOp, syOp - 5, sxOp, syOp + 5);
                        }

                        // X distance from left edge (ABOVE top edge so it never overlaps the toolpath!)
                        if (Math.Abs(geomCx - sx0) > 0.5)
                        {
                            float yDimTop = wy1 - 22;
                            g.DrawLine(extPen, wx0, wy1, wx0, yDimTop - 4);
                            g.DrawLine(extPen, sxOp, syOp, sxOp, yDimTop - 4);
                            DrawDimLine(g, wx0, yDimTop, sxOp, yDimTop,
                                string.Format(CultureInfo.InvariantCulture, "X={0:0.#}", geomCx - sx0), activeFocusParam == "offsetX", false, fDim);
                        }
                        // Y distance from bottom edge (LEFT of left edge so it never overlaps the toolpath!)
                        if (Math.Abs(geomCy - sy0) > 0.5)
                        {
                            float xDimLeft = wx0 - 28;
                            g.DrawLine(extPen, wx0, wy0, xDimLeft - 4, wy0);
                            g.DrawLine(extPen, sxOp, syOp, xDimLeft - 4, syOp);
                            DrawDimLine(g, xDimLeft, wy0, xDimLeft, syOp,
                                string.Format(CultureInfo.InvariantCulture, "Y={0:0.#}", geomCy - sy0), activeFocusParam == "offsetY", true, fDim);
                        }
                        if (sop.Kind == CamOpKind.HoleSingle)
                        {
                            float rPx = (float)(sop.HoleD * 0.5 * scale);
                            DrawDimLine(g, sxOp - rPx, syOp + rPx + 14, sxOp + rPx, syOp + rPx + 14,
                                string.Format(CultureInfo.InvariantCulture, "Ø{0:0.#}", sop.HoleD), activeFocusParam == "diam", false, fDim);
                        }
                        else if (sop.Kind == CamOpKind.HoleGrid && sop.CountX > 1)
                        {
                            float x1p = (float)(ox + (wp.BaseX + sop.OffsetX) * scale);
                            float x2p = (float)(ox + (wp.BaseX + sop.OffsetX + sop.StepX) * scale);
                            float y1p = (float)(oy - (wp.BaseY + sop.OffsetY) * scale);
                            DrawDimLine(g, x1p, y1p + 18, x2p, y1p + 18,
                                string.Format(CultureInfo.InvariantCulture, "ΔX={0:0.#}", sop.StepX), activeFocusParam == "stepX", false, fDim);
                        }
                    }
                }
            }

            // Optional CNC Machine travel envelope overlay
            if (chkShowMachine != null && chkShowMachine.Checked && wp.EnableMachineLimits)
            {
                float mx0 = (float)(ox + 0 * scale);
                float my0 = (float)(oy - 0 * scale);
                float mw = (float)(wp.MachineMaxX * scale);
                float mh = (float)(wp.MachineMaxY * scale);
                bool over = (lastGenResult != null && lastGenResult.MachineLimitWarning);
                Color mCol = over ? Color.FromArgb(200, 255, 95, 95) : Color.FromArgb(85, 255, 215, 130);
                using (Pen mPen = new Pen(mCol, over ? 1.8F : 1.1F))
                using (Font fM = new Font("Consolas", 7.4F))
                using (Brush bM = new SolidBrush(mCol))
                {
                    mPen.DashStyle = DashStyle.DashDot;
                    g.DrawRectangle(mPen, mx0, my0 - mh, mw, mh);
                    g.DrawString(string.Format(CultureInfo.InvariantCulture, "Станок {0:0}×{1:0}", wp.MachineMaxX, wp.MachineMaxY),
                        fM, bM, mx0 + 4, my0 - mh + 3);
                }
            }

            // Snap guide lines (cyan for workpiece, magenta for other operations)
            if (hasSnapX)
            {
                Color sc = snapIsWorkpieceX ? Color.FromArgb(220, 0, 225, 255) : Color.FromArgb(220, 255, 85, 225);
                using (Pen sp = new Pen(sc, 1.4F))
                {
                    sp.DashStyle = DashStyle.Dash;
                    float sx = (float)(ox + snapGuideX * scale);
                    g.DrawLine(sp, sx, 0, sx, H - 20);
                }
            }
            if (hasSnapY)
            {
                Color sc = snapIsWorkpieceY ? Color.FromArgb(220, 0, 225, 255) : Color.FromArgb(220, 255, 85, 225);
                using (Pen sp = new Pen(sc, 1.4F))
                {
                    sp.DashStyle = DashStyle.Dash;
                    float sy = (float)(oy - snapGuideY * scale);
                    g.DrawLine(sp, 0, sy, W, sy);
                }
            }

            // G54 (0,0) crosshair at workpiece base (wp.BaseX, wp.BaseY)
            float g54x = (float)(ox + wp.BaseX * scale), g54y = (float)(oy - wp.BaseY * scale);
            using (Pen zp = new Pen(Color.Gold, 2F))
            using (Font fG = new Font("Consolas", 7.6F, FontStyle.Bold))
            {
                g.DrawLine(zp, g54x - 8, g54y, g54x + 8, g54y);
                g.DrawLine(zp, g54x, g54y - 8, g54x, g54y + 8);
                g.DrawString("G54 (0,0)", fG, Brushes.Gold, g54x + 8, g54y - 13);
            }
            if (Math.Abs(wp.BaseX) > 1e-3 || Math.Abs(wp.BaseY) > 1e-3)
            {
                float wxz = (float)ox, wyz = (float)oy;
                using (Pen wp0 = new Pen(Color.FromArgb(140, 180, 195, 215), 1.2F))
                {
                    wp0.DashStyle = DashStyle.Dot;
                    g.DrawLine(wp0, wxz - 6, wyz, wxz + 6, wyz);
                    g.DrawLine(wp0, wxz, wyz - 6, wxz, wyz + 6);
                }
            }

            // Drag coordinate badge
            if (snapBadgeActive)
            {
                string badge = string.Format(CultureInfo.InvariantCulture, "X={0:0.00}  Y={1:0.00}", snapBadgeX, snapBadgeY);
                if (hasSnapX || hasSnapY) badge += "  [Прилипание]";
                using (Font fb = new Font("Consolas", 8.0F, FontStyle.Bold))
                using (Brush bBg = new SolidBrush(Color.FromArgb(225, 16, 22, 32)))
                using (Pen pBd = new Pen((hasSnapX || hasSnapY) ? Color.Cyan : Color.Gold, 1.2F))
                {
                    SizeF bs = g.MeasureString(badge, fb);
                    float bx = Math.Min(W - bs.Width - 14, Math.Max(6, snapBadgePos.X));
                    float by = Math.Min(H - bs.Height - 26, Math.Max(22, snapBadgePos.Y));
                    g.FillRectangle(bBg, bx - 4, by - 3, bs.Width + 8, bs.Height + 6);
                    g.DrawRectangle(pBd, bx - 4, by - 3, bs.Width + 8, bs.Height + 6);
                    g.DrawString(badge, fb, Brushes.White, bx, by);
                }
            }

            // Bottom-left 2D XYZ triad
            DrawTriad2D(g, W, H);

            using (Font fHud = new Font("Consolas", 8.0F, FontStyle.Bold))
            using (Brush bHud = new SolidBrush(Color.FromArgb(200, 225, 255)))
                g.DrawString(hud, fHud, bHud, 8, 6);
            using (Font fLeg = new Font("Segoe UI", 7.4F))
                g.DrawString("ЛКМ=выбрать/тащить (Alt=без прилип.) | Стрелки=сдвиг | Колесо=зум | ПКМ=пан | 2×клик=сброс", fLeg, Brushes.LightSlateGray, 8, H - 17);
        }

        private string SaveProjectFile(string path)
        {
            FlushAllPendingEdits();
            string code = (lastGenResult != null ? lastGenResult.GCode : tbProjectCode.Text) ?? "";
            main.SaveGCodeToFile(path, code);
            lblProjectStatus.Text = "Сохранено: " + Path.GetFileName(path);
            return path;
        }

        private void BtnSaveNc_Click(object sender, EventArgs e)
        {
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Filter = "NcStudio NC (*.nc)|*.nc|Все файлы (*.*)|*.*";
                sfd.FileName = "project_cam.nc";
                if (main != null) sfd.InitialDirectory = main.GetAppDir();
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                try { SaveProjectFile(sfd.FileName); }
                catch (Exception ex) { MessageBox.Show("Ошибка записи файла: " + ex.Message, "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            }
        }

        private void BtnOpenNc_Click(object sender, EventArgs e)
        {
            try
            {
                FlushAllPendingEdits();
                string fileName;
                string code = GetActiveSelectedGCode(out fileName);
                string full = SanitizeFileNameInDir(main.GetAppDir(), fileName, "project_cam.nc");
                main.SaveGCodeToFile(full, code);
                lblProjectStatus.Text = "Сохранено: " + Path.GetFileName(full);
                string msg;
                main.OpenFileInNcStudio(full, out msg);
                if (msg.Length > 0) lblProjectStatus.Text = msg;
            }
            catch (Exception ex) { MessageBox.Show("Ошибка: " + ex.Message, "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        private void BtnRunDll_Click(object sender, EventArgs e)
        {
            FlushAllPendingEdits();
            string fileName;
            string code = GetActiveSelectedGCode(out fileName);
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
            if (lastGenResult != null && lastGenResult.MachineLimitWarning)
            {
                if (MessageBox.Show(lastGenResult.MachineLimitText + "\r\n\r\nВсё равно запустить обработку?",
                    "Выход за габариты станка", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;
            }
            if (lastGenResult != null && lastGenResult.AnyZeroRpm)
            {
                if (MessageBox.Show("В одной из операций обороты S = 0!\r\nЗапустить траекторию без вращения шпинделя?",
                    "Шпиндель выключен", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;
            }
            if (lastPreFlightIssues != null && lastPreFlightIssues.Count > 0)
            {
                if (!PreFlightChecker.ShowPreFlightDialog(this, lastPreFlightIssues, true))
                    return;
            }
            string statusOut;
            bool ok = main.RunMillGCodeViaBridge(code, delegate { BtnOpenNc_Click(sender, e); }, out statusOut);
            lblProjectStatus.Text = ok ? "DLL: проект запущен!" : (statusOut.Length > 0 ? statusOut : lblProjectStatus.Text);
        }
    }
}
