using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace NcStudioProbeGen
{
    public class ModeInfo
    {
        public string Id;
        public string Title;
        public string EnName;
        public string Note;
        public ModeInfo(string id, string title, string enName, string note)
        {
            Id = id; Title = title; EnName = enName; Note = note;
        }
    }

    public class MainForm : Form
    {
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int GetDlgCtrlID(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern int GetWindowTextA(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern IntPtr SendMessageA(IntPtr hWnd, uint Msg, IntPtr wParam, string lParam);
        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendMessagePtr(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out int lpdwProcessId);

        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern int GetClassNameA(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        // Win32 Named Pipe & DLL Injection P/Invoke (.NET 2.0 compatible)
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Ansi)]
        private static extern IntPtr CreateFileA(string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteFile(IntPtr hFile, byte[] lpBuffer, uint nNumberOfBytesToWrite, out uint lpNumberOfBytesWritten, IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadFile(IntPtr hFile, byte[] lpBuffer, uint nNumberOfBytesToRead, out uint lpNumberOfBytesRead, IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Ansi)]
        private static extern bool WaitNamedPipeA(string lpNamedPipeName, uint nTimeOut);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr VirtualAllocEx(IntPtr hProcess, IntPtr lpAddress, uint dwSize, uint flAllocationType, uint flProtect);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool VirtualFreeEx(IntPtr hProcess, IntPtr lpAddress, uint dwSize, uint dwFreeType);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, uint nSize, out uint lpNumberOfBytesWritten);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Ansi)]
        private static extern IntPtr GetModuleHandleA(string lpModuleName);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Ansi)]
        private static extern IntPtr GetProcAddress(IntPtr hModule, string lpProcName);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr CreateRemoteThread(IntPtr hProcess, IntPtr lpThreadAttributes, uint dwStackSize, IntPtr lpStartAddress, IntPtr lpParameter, uint dwCreationFlags, out uint lpThreadId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

        public struct ProbeParams
        {
            public bool HitIsOne;
            public int PortNum;
            public double MaxDist;
            public double FastXY;
            public double SlowXY;
            public double MoveXY;
            public double RetDist;
            public double FastZ;
            public double SlowZ;
            public double MoveZ;
            public double SafeZ;
            public double BallD;
            public bool DoubleTouch;
        }

        private const string PIPE_NAME = "\\\\.\\pipe\\NcStudioProbeBridge";
        private static readonly IntPtr INVALID_HANDLE = new IntPtr(-1);
        private readonly object pipeLock = new object();
        private volatile bool bridgePollBusy = false;
        private int ncProcScanTick = 0;
        private bool suppressParamUpdate = false;
        private int savedTabBeforeMini = 0;
        private bool savedTopMostBeforeMini = false;
        private Font fontModeRegular = new Font("Segoe UI", 7.9F, FontStyle.Regular);
        private Font fontModeBold = new Font("Segoe UI", 7.9F, FontStyle.Bold);
        private ToolTip mainTip = new ToolTip();
        private Panel pnlRightPills;

        private string currentMode = "in_xy";
        private Dictionary<string, ModeInfo> modes = new Dictionary<string, ModeInfo>();
        private Dictionary<string, Button> modeButtons = new Dictionary<string, Button>();

        private Panel headerBar, simBar, contentHost, pnlTabProbe, pnlTabWorkspace;
        private Panel leftPanel, midPanel, rightPanel, pnlMiniActions;
        private Panel indTabProbe, indTabWorkspace;
        private FlowLayoutPanel settingsFlow;
        private Button btnTabProbe, btnTabWorkspace;
        private Button btnMiniToggle, btnTopMostToggle, btnBridgePill, btnSimBarToggle, btnProbeLed;
        private Button btnSimPulse, btnSimDblPulse, btnSimHold, btnSimToggle, btnSimReset;
        private Label lblSimState, lblDroX, lblDroY, lblDroZ, lblDroOffline, lblLiveActivity;
        private Label lblWcsBadge, lblSpindleLed, lblFeedLive;
        private Panel pnlDroStrip, pnlActivityStrip, pnlDroCenterHost, pnlQuickCtrl, pnlHeaderTop;
        private TableLayoutPanel tlpDro;
        private readonly object stateLock = new object();
        private bool hasKernelState = false;
        private DateTime lastKernelStateUtc = DateTime.MinValue;
        private bool kIdle = true, kSimu = false, kSimVer = false;
        private int kWcs = 0;
        private double kWx = 0, kWy = 0, kWz = 0, kMx = 0, kMy = 0, kMz = 0, kFeed = 0;
        private ulong kInRaw = 0, kPol = 0, kOutMask = 0;
        private int lastAutoInjectedPid = 0;
        private DateTime lastNcProcScanUtc = DateTime.MinValue;
        private bool stateCmdSupported = true;
        private bool simToggleActive = false;
        private int activeTabIndex = 0;
        private CheckBox chkTopMost, chkAutoSimTouch;
        private System.Windows.Forms.Timer droTimer;
        private int droTickCount = 0;
        public const string APP_VERSION = "7.9.0";
        public static bool IsSelfTestRunning = false;
        private bool isUserResizing = false;
        private const int WM_SETREDRAW = 0x000B;

        public static void SetRedraw(Control c, bool allow)
        {
            if (c == null || c.IsDisposed || !c.IsHandleCreated) return;
            try
            {
                SendMessagePtr(c.Handle, WM_SETREDRAW, allow ? (IntPtr)1 : IntPtr.Zero, IntPtr.Zero);
                if (allow)
                {
                    c.Invalidate(true);
                    c.Update();
                }
            }
            catch { }
        }
        private class ProbeHistoryEntry
        {
            public DateTime Timestamp;
            public string Action;
            public double WX, WY, WZ;
            public double MX, MY, MZ;
            public double DX, DY, DZ;
            public bool HasDelta;
            public string MeasuredSize;
        }
        private readonly List<ProbeHistoryEntry> probeHistory = new List<ProbeHistoryEntry>();
        private Button btnHistory;
        private enum ActiveAction { None, Probe, QuickMove, Mill }
        private ActiveAction activeAction = ActiveAction.None;
        private Dictionary<string, string> savedMillIni = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private bool hasPrevDro = false, runHasBounds = false;
        private double prevMx = 0, prevMy = 0, prevMz = 0, runMinX = 0, runMaxX = 0, runMinY = 0, runMaxY = 0;
        private DateTime prevDroTime = DateTime.MinValue;
        private DateTime actionStartedAt = DateTime.MinValue;
        private string runModeSnap = "";
        private IntPtr cachedNcRoot = IntPtr.Zero;
        private IntPtr hWx = IntPtr.Zero, hWy = IntPtr.Zero, hWz = IntPtr.Zero;
        private IntPtr hMx = IntPtr.Zero, hMy = IntPtr.Zero, hMz = IntPtr.Zero;
        private UnifiedWorkspaceForm workspaceForm = null;
        private ScanForm scanForm = null;
        private MillForm millForm = null;
        private List<ScanPoint> lastScanPoints = new List<ScanPoint>();
        private List<MeasuredFeature> lastFeatures = new List<MeasuredFeature>();
        private bool isMiniMode = false;
        private Size fullSize = new Size(1180, 760);

        private PictureBox picDiagram;
        private Label lblNote;
        private TextBox tbBall, tbPort, tbFast, tbSlow, tbMove, tbRet, tbMaxDist;
        private TextBox tbZFast, tbZSlow, tbZSafe, tbZOffset;
        private TextBox tbShift, tbWx, tbWy, tbClr, tbZdown, tbZf, tbAlignStep, tbFileName, tbCode;
        private ComboBox cbPol;
        private CheckBox chkDouble, chkNoZero, chkProbeZFirst;
        private Panel pnlSignal, pnlBall, pnlXYProbeSpeeds, pnlXYMoveSpeed, pnlZProbeSpeeds, pnlZMoveSpeed;
        private Panel pnlShift, pnlOuter, pnlDouble, pnlNoZero, pnlAlign, pnlSurfZ, pnlProbeZFirst, pnlZDrop;
        private Label lblWx, lblWy, lblStatus;
        private string appDir;
        private string iniPath;

        public MainForm()
        {
            appDir = AppDomain.CurrentDomain.BaseDirectory;
            iniPath = Path.Combine(appDir, "probe_settings.ini");
            InitModes();
            InitUI();
            LoadSettings();
            if (!modes.ContainsKey(currentMode)) currentMode = "in_xy";
            SelectMode(currentMode);
            SwitchTab(0);
            StartBridgePollAsync();
            droTimer = new System.Windows.Forms.Timer();
            droTimer.Interval = 120;
            droTimer.Tick += DroTimer_Tick;
            droTimer.Start();
            UpdateDroDisplay();
        }

        private void SafeBeginInvoke(MethodInvoker action)
        {
            if (this.IsDisposed || !this.IsHandleCreated) return;
            try
            {
                this.BeginInvoke(action);
            }
            catch { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            try
            {
                SaveSettings();
                if (droTimer != null)
                {
                    droTimer.Stop();
                    droTimer.Dispose();
                    droTimer = null;
                }
                if (workspaceForm != null && !workspaceForm.IsDisposed)
                {
                    if (!IsSelfTestRunning) workspaceForm.AutoSaveLastProject();
                    workspaceForm.StopAndDispose();
                }
                else
                {
                    if (scanForm != null && !scanForm.IsDisposed) scanForm.StopAndDispose();
                    if (millForm != null && !millForm.IsDisposed) millForm.StopAndDispose();
                }
                if (fontModeRegular != null) { fontModeRegular.Dispose(); fontModeRegular = null; }
                if (fontModeBold != null) { fontModeBold.Dispose(); fontModeBold = null; }
                if (mainTip != null) { mainTip.Dispose(); mainTip = null; }
            }
            catch { }
            base.OnFormClosing(e);
        }

        private void InitModes()
        {
            AddMode("edge_xp", "Край X+ (справа)", "Edge X+ (part on RIGHT)", "Обычный 2D: старт слева от детали на рабочей Z. С галочкой «Сначала Z=0»: старт НАД деталью у кромки — сам найдет Z=0, отъедет за край и коснется X+.");
            AddMode("edge_xm", "Край X- (слева)", "Edge X- (part on LEFT)", "Обычный 2D: старт справа от детали на рабочей Z. С галочкой «Сначала Z=0»: старт НАД деталью у кромки — найдет Z=0 и коснется X-.");
            AddMode("edge_yp", "Край Y+ (сзади)", "Edge Y+ (part in BACK)", "Обычный 2D: старт спереди от детали на рабочей Z. С галочкой «Сначала Z=0»: старт НАД деталью у кромки — найдет Z=0 и коснется Y+.");
            AddMode("edge_ym", "Край Y- (спереди)", "Edge Y- (part in FRONT)", "Обычный 2D: старт сзади от детали на рабочей Z. С галочкой «Сначала Z=0»: старт НАД деталью у кромки — найдет Z=0 и коснется Y-.");
            AddMode("surf_z",  "Поверхность Z- (высота)", "Surface Z- (Height / Z0)", "Поставьте щуп НАД поверхностью детали (5-15 мм выше). Поедет вниз (-Z) на бережной скорости (ход щупа 1.5 мм!), коснется, выставит Z=смещение и поднимется.");

            AddMode("oc_xm_yp", "Наруж. лев. верх (X- Y+)", "Outer Corner Back-Left (X- Y+)", "2D: старт СНАРУЖИ угла на рабочей Z. С галочкой «Сначала Z=0»: старт НАД деталью у угла (5-15 мм от краев) — найдет Z=0, X0, Y0 и встанет над углом!");
            AddMode("oc_xp_yp", "Наруж. прав. верх (X+ Y+)", "Outer Corner Back-Right (X+ Y+)", "2D: старт СНАРУЖИ угла на рабочей Z. С галочкой «Сначала Z=0»: старт НАД деталью у угла — найдет Z=0, X0, Y0 и встанет над углом!");
            AddMode("oc_xm_ym", "Наруж. лев. низ (X- Y-)", "Outer Corner Front-Left (X- Y-)", "2D: старт СНАРУЖИ угла на рабочей Z. С галочкой «Сначала Z=0»: старт НАД деталью у угла — найдет Z=0, X0, Y0 и встанет над углом!");
            AddMode("oc_xp_ym", "Наруж. прав. низ (X+ Y-)", "Outer Corner Front-Right (X+ Y-)", "2D: старт СНАРУЖИ угла на рабочей Z. С галочкой «Сначала Z=0»: старт НАД деталью у угла — найдет Z=0, X0, Y0 и встанет над углом!");

            AddMode("ic_xm_yp", "Внутр. X- Y+", "Inner Corner Back-Left (X- Y+)", "Щуп ВНУТРИ кармана/тисков у левого верхнего угла на рабочей Z. Коснется -X и +Y, обнулит X0 Y0.");
            AddMode("ic_xp_yp", "Внутр. X+ Y+", "Inner Corner Back-Right (X+ Y+)", "Щуп ВНУТРИ кармана/тисков у правого верхнего угла на рабочей Z. Коснется +X и +Y, обнулит X0 Y0.");
            AddMode("ic_xm_ym", "Внутр. X- Y-", "Inner Corner Front-Left (X- Y-)", "Щуп ВНУТРИ кармана/тисков у левого нижнего угла на рабочей Z. Коснется -X и -Y, обнулит X0 Y0.");
            AddMode("ic_xp_ym", "Внутр. X+ Y-", "Inner Corner Front-Right (X+ Y-)", "Щуп ВНУТРИ кармана/тисков у правого нижнего угла на рабочей Z. Коснется +X и -Y, обнулит X0 Y0.");

            AddMode("in_xy", "Центр отверстия / кармана (XY)", "Inner Center XY (Hole / Pocket)", "Щуп ВНУТРИ отверстия примерно по центру на рабочей Z. Без движений по Z. 2 прохода X->Y->X->Y, обнулит X0 Y0.");
            AddMode("in_x", "Центр паза по X", "Inner Center X (Slot)", "Щуп ВНУТРИ паза примерно посередине на рабочей Z. Коснется -X и +X, встанет в центр и обнулит X0.");
            AddMode("in_y", "Центр паза по Y", "Inner Center Y (Slot)", "Щуп ВНУТРИ паза примерно посередине на рабочей Z. Коснется -Y и +Y, встанет в центр и обнулит Y0.");

            AddMode("out_xy", "Центр заготовки / цилиндра (XY / XYZ)", "Outer Center XY (Workpiece / Boss)", "Щуп НАД центром заготовки (3-5 мм выше верха). С галочкой «Сначала Z=0» найдет и верх Z=0, и центр X0 Y0!");
            AddMode("out_x", "Центр выступа по X", "Outer Center X (Web / Boss X)", "Щуп НАД центром выступа (3-5 мм выше верха). Удобно в тисках. Можно включить поиск Z=0 перед обмером X.");
            AddMode("out_y", "Центр выступа по Y", "Outer Center Y (Web / Boss Y)", "Щуп НАД центром выступа (3-5 мм выше верха). Можно включить поиск Z=0 перед обмером Y.");

            AddMode("meas_x", "Замер диаметра / паза X", "Measure Inner Width / Bore X", "Щуп ВНУТРИ отверстия/паза. Коснется -X и +X, отскочит и покажет на экране по оси X РЕАЛЬНЫЙ размер (с учетом диаметра шарика D).");
            AddMode("meas_y", "Замер диаметра / паза Y", "Measure Inner Width / Bore Y", "Щуп ВНУТРИ отверстия/паза. Коснется -Y и +Y, отскочит и покажет на экране по оси Y РЕАЛЬНЫЙ размер (с учетом диаметра шарика D).");
            AddMode("circ_3pt_yp", "3 точки: центр (X, +Y)", "Circle Center 3-Point (-X, +X, +Y)", "Щуп ВНУТРИ большого отверстия или дуги на рабочей Z. Коснется -X, +X и +Y (вверх), вычислит центр и обнулит X0 Y0.");
            AddMode("circ_3pt_ym", "3 точки: центр (X, -Y)", "Circle Center 3-Point (-X, +X, -Y)", "Щуп ВНУТРИ большого отверстия или дуги на рабочей Z. Коснется -X, +X и -Y (вниз), вычислит центр и обнулит X0 Y0.");
            AddMode("align_yp", "Перекос Y+ (шаг X)", "Align Edge Y+ (step along X)", "Щуп перед кромкой/тисками. Коснется в т.1 (Y=0), сдвинется по X на заданный шаг, коснется в т.2 и покажет на Y ЧИСТЫЙ перекос.");
            AddMode("align_xp", "Перекос X+ (шаг Y)", "Align Edge X+ (step along Y)", "Щуп слева от кромки. Коснется в т.1 (X=0), сдвинется по Y на заданный шаг, коснется в т.2 и покажет на X ЧИСТЫЙ перекос.");
            AddMode("align_zx", "Перепад Z вдоль X (2 т.)", "Level Z along X (2 points)", "Щуп НАД столом/деталью (5-10 мм выше). Коснется Z в т.1 (Z=0), переедет по X на заданный шаг, коснется в т.2 и покажет на Z перепад высоты.");
            AddMode("align_zy", "Перепад Z вдоль Y (2 т.)", "Level Z along Y (2 points)", "Щуп НАД столом/деталью (5-10 мм выше). Коснется Z в т.1 (Z=0), переедет по Y на заданный шаг, коснется в т.2 и покажет на Z перепад высоты.");
        }

        private void AddMode(string id, string title, string enName, string note)
        {
            modes[id] = new ModeInfo(id, title, enName, note);
        }

        private Panel MakeFlowBlock(int height)
        {
            Panel p = new Panel();
            p.Size = new Size(334, height);
            p.Margin = new Padding(0, 0, 0, 2);
            return p;
        }

        private Button MakeTabBtn(string text, int x, int w)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = new Point(x, 0);
            b.Size = new Size(w, 46);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = Color.FromArgb(17, 21, 28);
            b.ForeColor = Color.FromArgb(175, 188, 210);
            b.Font = new Font("Segoe UI", 9.3F, FontStyle.Bold);
            b.Cursor = Cursors.Hand;
            return b;
        }

        private Panel MakeTabIndicator(int x, int w)
        {
            Panel p = new Panel();
            p.Location = new Point(x, 46);
            p.Size = new Size(w, 4);
            p.BackColor = Color.FromArgb(37, 99, 235);
            return p;
        }

        public UnifiedWorkspaceForm WorkspaceForm { get { return workspaceForm; } }
        public int ActiveTabIndex { get { return activeTabIndex; } }

        public void SwitchTab(int tabIdx)
        {
            if (isMiniMode && tabIdx != 0) BtnMiniToggle_Click(this, EventArgs.Empty);
            int normTab = (tabIdx == 0) ? 0 : 1;
            if (normTab == activeTabIndex && tabIdx != 2 && !(normTab == 1 && (workspaceForm == null || workspaceForm.IsDisposed)))
                return;
            activeTabIndex = normTab;

            SetRedraw(contentHost, false);
            try
            {
                if (normTab == 1)
                {
                    EnsureEmbeddedWorkspaceForm();
                    if (tabIdx == 2) workspaceForm.SwitchSubMode(true);
                }

                pnlTabProbe.Visible = (normTab == 0);
                pnlTabWorkspace.Visible = (normTab == 1);

                Color activeBg = Color.FromArgb(26, 33, 46);
                Color idleBg = Color.FromArgb(17, 21, 28);
                btnTabProbe.BackColor = (normTab == 0) ? activeBg : idleBg;
                btnTabWorkspace.BackColor = (normTab == 1) ? activeBg : idleBg;

                btnTabProbe.ForeColor = (normTab == 0) ? Color.White : Color.FromArgb(160, 175, 200);
                btnTabWorkspace.ForeColor = (normTab == 1) ? Color.White : Color.FromArgb(160, 175, 200);

                indTabProbe.Visible = (normTab == 0);
                indTabWorkspace.Visible = (normTab == 1);
            }
            finally
            {
                SetRedraw(contentHost, true);
            }
        }

        private void EnsureEmbeddedWorkspaceForm()
        {
            if (workspaceForm != null && !workspaceForm.IsDisposed) return;
            workspaceForm = new UnifiedWorkspaceForm(this);
            workspaceForm.ApplySettingsDict(savedMillIni);
            if (!IsSelfTestRunning) workspaceForm.TryAutoRestoreLastProject();
            workspaceForm.TopLevel = false;
            workspaceForm.FormBorderStyle = FormBorderStyle.None;
            workspaceForm.Dock = DockStyle.Fill;
            pnlTabWorkspace.Controls.Add(workspaceForm);
            workspaceForm.Show();
            scanForm = workspaceForm.ScanHostForm;
            millForm = workspaceForm.MillHostForm;
        }

        private void InitUI()
        {
            this.Text = "NcStudio 5.5.60 — 3D-Щуп • КИМ • CAM  v" + APP_VERSION;
            this.DoubleBuffered = true;
            this.ResizeBegin += delegate { isUserResizing = true; };
            this.ResizeEnd += delegate {
                isUserResizing = false;
                if (workspaceForm != null) workspaceForm.InvalidateCanvas();
            };
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            fullSize = new Size(
                Math.Min(1240, Math.Max(980, wa.Width - 16)),
                Math.Min(750, Math.Max(600, wa.Height - 16)));
            this.Size = fullSize;
            this.MinimumSize = new Size(980, 600);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.KeyPreview = true;
            this.KeyDown += MainForm_KeyDown;
            this.Font = new Font("Segoe UI", 8.8F);
            this.BackColor = Color.FromArgb(22, 26, 34);
            this.ForeColor = Color.FromArgb(230, 234, 240);

            // Hidden compatibility checkbox kept for mini-mode TopMost sync
            chkTopMost = new CheckBox();
            chkTopMost.Checked = false;
            chkTopMost.Visible = false;
            chkTopMost.CheckedChanged += delegate {
                this.TopMost = chkTopMost.Checked;
                if (btnTopMostToggle != null)
                {
                    btnTopMostToggle.BackColor = chkTopMost.Checked ? Color.FromArgb(37, 99, 235) : Color.FromArgb(36, 44, 58);
                    btnTopMostToggle.ForeColor = chkTopMost.Checked ? Color.White : Color.FromArgb(190, 202, 222);
                }
            };
            this.Controls.Add(chkTopMost);

            // === UNIFIED TOP CNC CONSOLE (2-row Dock layout, zero overlaps) ===
            headerBar = new Panel();
            headerBar.Dock = DockStyle.Top;
            headerBar.Height = 82;
            headerBar.BackColor = Color.FromArgb(17, 21, 28);
            this.Controls.Add(headerBar);

            // Row 1: Tabs (Left) | DRO + Quick Axis Zero (Fill) | Probe LED & System Pills (Right)
            pnlHeaderTop = new Panel();
            pnlHeaderTop.Dock = DockStyle.Top;
            pnlHeaderTop.Height = 50;
            pnlHeaderTop.BackColor = Color.FromArgb(17, 21, 28);
            headerBar.Controls.Add(pnlHeaderTop);

            Panel pnlTabsHost = new Panel();
            pnlTabsHost.Dock = DockStyle.Left;
            pnlTabsHost.Width = 338;
            pnlTabsHost.BackColor = Color.FromArgb(17, 21, 28);

            btnTabProbe = MakeTabBtn("1. 3D-Щуп", 0, 104);
            btnTabProbe.Click += delegate { SwitchTab(0); };
            indTabProbe = MakeTabIndicator(0, 104);

            btnTabWorkspace = MakeTabBtn("2. КИМ • Проект • Фрезеровка", 104, 234);
            btnTabWorkspace.Click += delegate { SwitchTab(1); };
            indTabWorkspace = MakeTabIndicator(104, 234);

            pnlTabsHost.Controls.AddRange(new Control[] { btnTabProbe, indTabProbe, btnTabWorkspace, indTabWorkspace });

            // Right System Pills + Live Probe LED
            pnlRightPills = new Panel();
            pnlRightPills.Dock = DockStyle.Right;
            pnlRightPills.Width = 404;
            pnlRightPills.BackColor = Color.FromArgb(17, 21, 28);

            btnProbeLed = new Button();
            btnProbeLed.Text = "○ ЩУП: ---";
            btnProbeLed.BackColor = Color.FromArgb(30, 36, 48);
            btnProbeLed.ForeColor = Color.FromArgb(160, 175, 198);
            btnProbeLed.FlatStyle = FlatStyle.Flat;
            btnProbeLed.FlatAppearance.BorderColor = Color.FromArgb(52, 64, 86);
            btnProbeLed.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            btnProbeLed.Click += delegate {
                if (hasKernelState && kSimVer) TriggerDemoPulse(1);
                else StartBridgePollAsync();
            };
            mainTip.SetToolTip(btnProbeLed, "Живой статус датчика 3D-щупа из ядра NcStudio. В симуляторе клик подаёт тестовый импульс.");

            btnBridgePill = new Button();
            btnBridgePill.Text = "○ Подкл. DLL";
            btnBridgePill.BackColor = Color.FromArgb(36, 44, 58);
            btnBridgePill.ForeColor = Color.FromArgb(200, 212, 232);
            btnBridgePill.FlatStyle = FlatStyle.Flat;
            btnBridgePill.FlatAppearance.BorderColor = Color.FromArgb(52, 64, 86);
            btnBridgePill.Font = new Font("Segoe UI", 7.9F, FontStyle.Bold);
            btnBridgePill.Click += BtnBridgeConnect_Click;
            mainTip.SetToolTip(btnBridgePill, "Подключить нативный мост NcProbeBridge.dll к NcStudio (автоподключается при старте).");

            btnSimBarToggle = new Button();
            btnSimBarToggle.Text = "SIM";
            btnSimBarToggle.BackColor = Color.FromArgb(36, 44, 58);
            btnSimBarToggle.ForeColor = Color.FromArgb(255, 209, 102);
            btnSimBarToggle.FlatStyle = FlatStyle.Flat;
            btnSimBarToggle.FlatAppearance.BorderColor = Color.FromArgb(72, 60, 38);
            btnSimBarToggle.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            btnSimBarToggle.Click += delegate {
                simBar.Visible = !simBar.Visible;
                btnSimBarToggle.BackColor = simBar.Visible ? Color.FromArgb(148, 86, 24) : Color.FromArgb(36, 44, 58);
            };
            mainTip.SetToolTip(btnSimBarToggle, "Показать / скрыть панель имитации сигнала датчика и статуса аварий.");

            btnMiniToggle = new Button();
            btnMiniToggle.Text = "Мини";
            btnMiniToggle.BackColor = Color.FromArgb(36, 44, 58);
            btnMiniToggle.ForeColor = Color.FromArgb(215, 226, 245);
            btnMiniToggle.FlatStyle = FlatStyle.Flat;
            btnMiniToggle.FlatAppearance.BorderColor = Color.FromArgb(52, 64, 86);
            btnMiniToggle.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            btnMiniToggle.Click += BtnMiniToggle_Click;
            mainTip.SetToolTip(btnMiniToggle, "Компактная панель поверх окон NcStudio.");

            btnTopMostToggle = new Button();
            btnTopMostToggle.Text = "Поверх";
            btnTopMostToggle.BackColor = Color.FromArgb(36, 44, 58);
            btnTopMostToggle.ForeColor = Color.FromArgb(190, 202, 222);
            btnTopMostToggle.FlatStyle = FlatStyle.Flat;
            btnTopMostToggle.FlatAppearance.BorderColor = Color.FromArgb(52, 64, 86);
            btnTopMostToggle.Font = new Font("Segoe UI", 7.8F);
            btnTopMostToggle.Click += delegate { chkTopMost.Checked = !chkTopMost.Checked; };
            mainTip.SetToolTip(btnTopMostToggle, "Закрепить окно поверх всех остальных окон.");

            pnlRightPills.Controls.AddRange(new Control[] { btnProbeLed, btnBridgePill, btnSimBarToggle, btnMiniToggle, btnTopMostToggle });
            ApplyHeaderPillsLayout(false);

            // Center Industrial Digital DRO Strip with WCS badge & per-axis quick zero [0]
            pnlDroCenterHost = new Panel();
            pnlDroCenterHost.Dock = DockStyle.Fill;
            pnlDroCenterHost.Padding = new Padding(6, 7, 6, 7);
            pnlDroCenterHost.BackColor = Color.FromArgb(17, 21, 28);

            pnlDroStrip = new Panel();
            pnlDroStrip.Dock = DockStyle.Fill;
            pnlDroStrip.BackColor = Color.FromArgb(12, 15, 21);
            pnlDroStrip.BorderStyle = BorderStyle.FixedSingle;

            tlpDro = new TableLayoutPanel();
            tlpDro.Dock = DockStyle.Fill;
            tlpDro.ColumnCount = 4;
            tlpDro.RowCount = 1;
            tlpDro.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42F));
            tlpDro.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
            tlpDro.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
            tlpDro.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34F));
            tlpDro.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            tlpDro.Margin = new Padding(0);
            tlpDro.Padding = new Padding(0);

            lblWcsBadge = new Label();
            lblWcsBadge.Text = "G54";
            lblWcsBadge.Dock = DockStyle.Fill;
            lblWcsBadge.ForeColor = Color.FromArgb(255, 209, 102);
            lblWcsBadge.Font = new Font("Consolas", 8.5F, FontStyle.Bold);
            lblWcsBadge.TextAlign = ContentAlignment.MiddleCenter;
            lblWcsBadge.Margin = new Padding(0);
            lblWcsBadge.Cursor = Cursors.Hand;
            lblWcsBadge.Click += delegate {
                bool shift = (Control.ModifierKeys & Keys.Shift) == Keys.Shift;
                if (!shift && MessageBox.Show("Обнулить сразу обе рабочие оси X = 0.000 и Y = 0.000 в NcStudio?",
                    "Обнуление X0 Y0", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
                string err;
                if (ZeroCurrentAxis(3, out err))
                {
                    SetLiveActivity("● Оси X и Y обнулены (X0 Y0)", Color.FromArgb(126, 231, 135));
                    StartBridgePollAsync();
                }
                else
                {
                    MessageBox.Show(err, "Обнуление X0 Y0", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };
            mainTip.SetToolTip(lblWcsBadge, "Клик — обнулить сразу X=0 и Y=0 в текущей СК (Shift+клик — без вопроса).");
            tlpDro.Controls.Add(lblWcsBadge, 0, 0);

            tlpDro.Controls.Add(MakeDroCell("X", Color.FromArgb(248, 113, 113), 1, out lblDroX), 1, 0);
            tlpDro.Controls.Add(MakeDroCell("Y", Color.FromArgb(74, 222, 128), 2, out lblDroY), 2, 0);
            tlpDro.Controls.Add(MakeDroCell("Z", Color.FromArgb(96, 165, 250), 4, out lblDroZ), 3, 0);

            lblDroOffline = new Label();
            lblDroOffline.Text = "NcStudio не запущена";
            lblDroOffline.Dock = DockStyle.Fill;
            lblDroOffline.ForeColor = Color.FromArgb(130, 145, 170);
            lblDroOffline.Font = new Font("Segoe UI", 8.6F);
            lblDroOffline.TextAlign = ContentAlignment.MiddleCenter;
            lblDroOffline.Visible = false;

            pnlDroStrip.Controls.Add(tlpDro);
            pnlDroStrip.Controls.Add(lblDroOffline);
            pnlDroCenterHost.Controls.Add(pnlDroStrip);

            // Order matters for Dock in WinForms: Fill goes first (BroughtToFront last)
            pnlHeaderTop.Controls.Add(pnlDroCenterHost);
            pnlHeaderTop.Controls.Add(pnlRightPills);
            pnlHeaderTop.Controls.Add(pnlTabsHost);

            // Row 2: Live Activity Strip + Quick CNC Control Bar (Pause/Resume/Feed%/Home/STOP)
            pnlActivityStrip = new Panel();
            pnlActivityStrip.Dock = DockStyle.Fill;
            pnlActivityStrip.BackColor = Color.FromArgb(13, 17, 23);
            pnlActivityStrip.Padding = new Padding(8, 2, 6, 2);

            pnlQuickCtrl = new Panel();
            pnlQuickCtrl.Dock = DockStyle.Right;
            pnlQuickCtrl.Width = 492;
            pnlQuickCtrl.BackColor = Color.FromArgb(13, 17, 23);

            lblSpindleLed = new Label();
            lblSpindleLed.Text = "S: ВЫКЛ";
            lblSpindleLed.Location = new Point(2, 4);
            lblSpindleLed.Size = new Size(68, 20);
            lblSpindleLed.ForeColor = Color.FromArgb(145, 158, 178);
            lblSpindleLed.Font = new Font("Consolas", 7.8F, FontStyle.Bold);
            lblSpindleLed.TextAlign = ContentAlignment.MiddleCenter;
            lblSpindleLed.BackColor = Color.FromArgb(24, 29, 38);

            lblFeedLive = new Label();
            lblFeedLive.Text = "F 0";
            lblFeedLive.Location = new Point(74, 4);
            lblFeedLive.Size = new Size(56, 20);
            lblFeedLive.ForeColor = Color.FromArgb(165, 210, 255);
            lblFeedLive.Font = new Font("Consolas", 7.8F, FontStyle.Bold);
            lblFeedLive.TextAlign = ContentAlignment.MiddleCenter;
            lblFeedLive.BackColor = Color.FromArgb(24, 29, 38);

            Button bPause = MakeQuickCtrlBtn("||", 136, 30, Color.FromArgb(52, 60, 76), "Пауза (PAUSE)");
            bPause.Click += delegate { SendQuickKernelCmd("PAUSE", "|| Пауза отправлена", Color.FromArgb(255, 209, 102)); };

            Button bResume = MakeQuickCtrlBtn("►", 169, 30, Color.FromArgb(35, 118, 62), "Продолжить (RESUME)");
            bResume.Click += delegate { SendQuickKernelCmd("RESUME", "► Продолжение отправлено", Color.FromArgb(126, 231, 135)); };

            Button bF25 = MakeQuickCtrlBtn("25%", 203, 42, Color.FromArgb(40, 48, 64), "Подача 25%");
            bF25.Click += delegate { SendQuickKernelCmd("FEEDOVR 25", "Подача: 25%", Color.FromArgb(140, 200, 255)); };

            Button bF50 = MakeQuickCtrlBtn("50%", 248, 42, Color.FromArgb(40, 48, 64), "Подача 50%");
            bF50.Click += delegate { SendQuickKernelCmd("FEEDOVR 50", "Подача: 50%", Color.FromArgb(140, 200, 255)); };

            Button bF100 = MakeQuickCtrlBtn("100%", 293, 48, Color.FromArgb(40, 48, 64), "Подача 100%");
            bF100.Click += delegate { SendQuickKernelCmd("FEEDOVR 100", "Подача: 100%", Color.FromArgb(126, 231, 135)); };

            Button bHome = MakeQuickCtrlBtn("В X0Y0", 345, 64, Color.FromArgb(36, 72, 118), "Поднять Z на безопасную высоту и переехать в X0 Y0");
            bHome.Click += BtnQuickHomeXY_Click;

            Button bEStop = MakeQuickCtrlBtn("■ СТОП", 412, 76, Color.FromArgb(196, 38, 38), "Аварийный СТОП станка (F12)");
            bEStop.Click += delegate { TriggerEmergencyStopAll(); };

            pnlQuickCtrl.Controls.AddRange(new Control[] { lblSpindleLed, lblFeedLive, bPause, bResume, bF25, bF50, bF100, bHome, bEStop });

            btnHistory = new Button();
            btnHistory.Text = "Журнал (0)";
            btnHistory.Dock = DockStyle.Right;
            btnHistory.Width = 84;
            btnHistory.BackColor = Color.FromArgb(34, 44, 62);
            btnHistory.ForeColor = Color.FromArgb(200, 222, 250);
            btnHistory.FlatStyle = FlatStyle.Flat;
            btnHistory.FlatAppearance.BorderColor = Color.FromArgb(56, 72, 100);
            btnHistory.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            btnHistory.Margin = new Padding(0, 2, 4, 2);
            btnHistory.Cursor = Cursors.Hand;
            btnHistory.Click += delegate { ShowProbeHistoryDialog(); };
            mainTip.SetToolTip(btnHistory, "Журнал последних замеров 3D-щупа и обнулений осей (дельты по машинным координатам).");

            lblLiveActivity = new Label();
            lblLiveActivity.Text = "● Готов";
            lblLiveActivity.Dock = DockStyle.Fill;
            lblLiveActivity.ForeColor = Color.FromArgb(126, 231, 135);
            lblLiveActivity.Font = new Font("Segoe UI", 8.3F, FontStyle.Bold);
            lblLiveActivity.TextAlign = ContentAlignment.MiddleLeft;
            lblLiveActivity.AutoEllipsis = true;

            pnlActivityStrip.Controls.Add(lblLiveActivity);
            pnlActivityStrip.Controls.Add(btnHistory);
            pnlActivityStrip.Controls.Add(pnlQuickCtrl);

            headerBar.Controls.Add(pnlActivityStrip);
            pnlActivityStrip.BringToFront();

            // === COLLAPSIBLE BOTTOM DEMO SENSOR & ALARM BAR ===
            simBar = new Panel();
            simBar.Dock = DockStyle.Bottom;
            simBar.Height = 36;
            simBar.BackColor = Color.FromArgb(36, 30, 22);
            simBar.Visible = false;
            this.Controls.Add(simBar);

            Label lblSimTitle = new Label();
            lblSimTitle.Text = "ДЕМО-ЩУП (SIM):";
            lblSimTitle.Location = new Point(12, 10);
            lblSimTitle.Size = new Size(118, 16);
            lblSimTitle.ForeColor = Color.FromArgb(255, 209, 102);
            lblSimTitle.Font = new Font("Segoe UI", 8.1F, FontStyle.Bold);
            simBar.Controls.Add(lblSimTitle);

            btnSimPulse = new Button();
            btnSimPulse.Text = "Тык (300 мс)";
            btnSimPulse.Location = new Point(136, 6);
            btnSimPulse.Size = new Size(102, 24);
            btnSimPulse.BackColor = Color.FromArgb(180, 96, 18);
            btnSimPulse.ForeColor = Color.White;
            btnSimPulse.FlatStyle = FlatStyle.Flat;
            btnSimPulse.FlatAppearance.BorderSize = 0;
            btnSimPulse.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            btnSimPulse.Click += delegate { TriggerDemoPulse(1); };
            simBar.Controls.Add(btnSimPulse);

            btnSimDblPulse = new Button();
            btnSimDblPulse.Text = "2-ступ. (G904)";
            btnSimDblPulse.Location = new Point(244, 6);
            btnSimDblPulse.Size = new Size(116, 24);
            btnSimDblPulse.BackColor = Color.FromArgb(37, 99, 235);
            btnSimDblPulse.ForeColor = Color.White;
            btnSimDblPulse.FlatStyle = FlatStyle.Flat;
            btnSimDblPulse.FlatAppearance.BorderSize = 0;
            btnSimDblPulse.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            btnSimDblPulse.Click += delegate { TriggerDemoPulse(2); };
            simBar.Controls.Add(btnSimDblPulse);

            btnSimHold = new Button();
            btnSimHold.Text = "Зажать";
            btnSimHold.Location = new Point(366, 6);
            btnSimHold.Size = new Size(80, 24);
            btnSimHold.BackColor = Color.FromArgb(106, 62, 140);
            btnSimHold.ForeColor = Color.White;
            btnSimHold.FlatStyle = FlatStyle.Flat;
            btnSimHold.FlatAppearance.BorderSize = 0;
            btnSimHold.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            btnSimHold.MouseDown += delegate { SetDemoSensorHold(true); };
            btnSimHold.MouseUp += delegate { SetDemoSensorHold(false); };
            btnSimHold.MouseLeave += delegate { if (MouseButtons == MouseButtons.Left) SetDemoSensorHold(false); };
            simBar.Controls.Add(btnSimHold);

            btnSimToggle = new Button();
            btnSimToggle.Text = "Залип: ВЫКЛ";
            btnSimToggle.Location = new Point(452, 6);
            btnSimToggle.Size = new Size(116, 24);
            btnSimToggle.BackColor = Color.FromArgb(52, 60, 76);
            btnSimToggle.ForeColor = Color.White;
            btnSimToggle.FlatStyle = FlatStyle.Flat;
            btnSimToggle.FlatAppearance.BorderSize = 0;
            btnSimToggle.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            btnSimToggle.Click += delegate { ToggleDemoSensor(); };
            simBar.Controls.Add(btnSimToggle);

            btnSimReset = new Button();
            btnSimReset.Text = "Сброс";
            btnSimReset.Location = new Point(574, 6);
            btnSimReset.Size = new Size(64, 24);
            btnSimReset.BackColor = Color.FromArgb(88, 48, 54);
            btnSimReset.ForeColor = Color.White;
            btnSimReset.FlatStyle = FlatStyle.Flat;
            btnSimReset.FlatAppearance.BorderSize = 0;
            btnSimReset.Font = new Font("Segoe UI", 8.0F);
            btnSimReset.Click += delegate { ResetDemoSensor(); };
            simBar.Controls.Add(btnSimReset);

            chkAutoSimTouch = new CheckBox();
            chkAutoSimTouch.Text = "Авто-тык (симул.)";
            chkAutoSimTouch.Checked = false;
            chkAutoSimTouch.Location = new Point(644, 8);
            chkAutoSimTouch.Size = new Size(128, 20);
            chkAutoSimTouch.ForeColor = Color.FromArgb(126, 231, 135);
            chkAutoSimTouch.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            simBar.Controls.Add(chkAutoSimTouch);

            lblSimState = new Label();
            lblSimState.Text = "Готов (нужен DLL-мост)";
            lblSimState.Location = new Point(774, 4);
            lblSimState.Size = new Size(390, 28);
            lblSimState.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblSimState.ForeColor = Color.FromArgb(205, 195, 165);
            lblSimState.Font = new Font("Segoe UI", 8.0F);
            lblSimState.TextAlign = ContentAlignment.MiddleLeft;
            simBar.Controls.Add(lblSimState);

            // === UNIFIED CONTENT HOST (3 Tabs) ===
            contentHost = new Panel();
            contentHost.Dock = DockStyle.Fill;
            contentHost.BackColor = Color.FromArgb(22, 26, 34);
            this.Controls.Add(contentHost);
            contentHost.BringToFront();

            pnlTabProbe = new Panel();
            pnlTabProbe.Dock = DockStyle.Fill;
            pnlTabProbe.BackColor = Color.FromArgb(22, 26, 34);
            contentHost.Controls.Add(pnlTabProbe);

            pnlTabWorkspace = new Panel();
            pnlTabWorkspace.Dock = DockStyle.Fill;
            pnlTabWorkspace.BackColor = Color.FromArgb(22, 26, 34);
            pnlTabWorkspace.Visible = false;
            contentHost.Controls.Add(pnlTabWorkspace);

            // LEFT PANEL: Mode buttons (inside pnlTabProbe)
            Panel leftHost = new Panel();
            leftHost.Location = new Point(10, 10);
            leftHost.Size = new Size(344, Math.Max(400, contentHost.ClientSize.Height - 20));
            leftHost.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
            leftHost.BackColor = Color.FromArgb(31, 37, 50);
            pnlTabProbe.Controls.Add(leftHost);

            leftPanel = new Panel();
            leftPanel.Dock = DockStyle.Fill;
            leftPanel.BackColor = Color.FromArgb(31, 37, 50);
            leftPanel.AutoScroll = true;
            leftHost.Controls.Add(leftPanel);

            int y = 6;
            y = AddSectionTitle(leftPanel, "ПОИСК КРАЯ И ВЫСОТЫ Z", y);
            y = AddButtonPair(leftPanel, "edge_xp", "edge_xm", y);
            y = AddButtonPair(leftPanel, "edge_yp", "edge_ym", y);
            y = AddButtonFull(leftPanel, "surf_z", y);

            y = AddSectionTitle(leftPanel, "НАРУЖНЫЙ УГОЛ (2D или 3D с Z=0)", y + 3);
            y = AddButtonPair(leftPanel, "oc_xm_yp", "oc_xp_yp", y);
            y = AddButtonPair(leftPanel, "oc_xm_ym", "oc_xp_ym", y);

            y = AddSectionTitle(leftPanel, "ВНУТРЕННИЙ УГОЛ (карман / тиски)", y + 3);
            y = AddButtonPair(leftPanel, "ic_xm_yp", "ic_xp_yp", y);
            y = AddButtonPair(leftPanel, "ic_xm_ym", "ic_xp_ym", y);

            y = AddSectionTitle(leftPanel, "ЦЕНТР ВНУТРИ (отверстие / паз)", y + 3);
            y = AddButtonFull(leftPanel, "in_xy", y);
            y = AddButtonPair(leftPanel, "in_x", "in_y", y);
            y = AddButtonPair(leftPanel, "meas_x", "meas_y", y);

            y = AddSectionTitle(leftPanel, "ЦЕНТР СНАРУЖИ (заготовка / выступ)", y + 3);
            y = AddButtonFull(leftPanel, "out_xy", y);
            y = AddButtonPair(leftPanel, "out_x", "out_y", y);

            y = AddSectionTitle(leftPanel, "3 ТОЧКИ, ПЕРЕКОС / УРОВЕНЬ Z", y + 3);
            y = AddButtonPair(leftPanel, "circ_3pt_yp", "circ_3pt_ym", y);
            y = AddButtonPair(leftPanel, "align_yp", "align_xp", y);
            y = AddButtonPair(leftPanel, "align_zx", "align_zy", y);

            // Mini-mode quick action bar pinned at bottom of leftHost (STOP is always visible without scroll!)
            pnlMiniActions = new Panel();
            pnlMiniActions.Dock = DockStyle.Bottom;
            pnlMiniActions.Height = 70;
            pnlMiniActions.BackColor = Color.FromArgb(24, 29, 38);
            pnlMiniActions.Visible = false;

            Button bMiniLoad = new Button();
            bMiniLoad.Text = "Открыть в окне NcStudio";
            bMiniLoad.Location = new Point(8, 6);
            bMiniLoad.Size = new Size(328, 28);
            bMiniLoad.BackColor = Color.FromArgb(31, 92, 168);
            bMiniLoad.ForeColor = Color.White;
            bMiniLoad.FlatStyle = FlatStyle.Flat;
            bMiniLoad.Font = new Font("Segoe UI", 8.8F, FontStyle.Bold);
            bMiniLoad.Click += BtnLoadNc_Click;

            Button bMiniRun = new Button();
            bMiniRun.Text = "► Пуск (DLL)";
            bMiniRun.Location = new Point(8, 38);
            bMiniRun.Size = new Size(160, 26);
            bMiniRun.BackColor = Color.FromArgb(35, 134, 54);
            bMiniRun.ForeColor = Color.White;
            bMiniRun.FlatStyle = FlatStyle.Flat;
            bMiniRun.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
            bMiniRun.Click += BtnRunDll_Click;

            Button bMiniStop = new Button();
            bMiniStop.Text = "■ СТОП (DLL)";
            bMiniStop.Location = new Point(176, 38);
            bMiniStop.Size = new Size(160, 26);
            bMiniStop.BackColor = Color.FromArgb(196, 40, 40);
            bMiniStop.ForeColor = Color.White;
            bMiniStop.FlatStyle = FlatStyle.Flat;
            bMiniStop.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
            bMiniStop.Click += delegate { TriggerEmergencyStopAll(); };

            pnlMiniActions.Controls.AddRange(new Control[] { bMiniLoad, bMiniRun, bMiniStop });
            leftHost.Controls.Add(pnlMiniActions);

            // MIDDLE PANEL: Diagram + Flow Settings
            int tabH = Math.Max(400, contentHost.ClientSize.Height - 20);
            midPanel = new Panel();
            midPanel.Location = new Point(364, 10);
            midPanel.Size = new Size(362, tabH);
            midPanel.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
            midPanel.BackColor = Color.FromArgb(31, 37, 50);
            pnlTabProbe.Controls.Add(midPanel);

            picDiagram = new PictureBox();
            picDiagram.Location = new Point(12, 10);
            picDiagram.Size = new Size(338, 138);
            picDiagram.BackColor = Color.FromArgb(20, 24, 32);
            picDiagram.Paint += new PaintEventHandler(PicDiagram_Paint);
            midPanel.Controls.Add(picDiagram);

            lblNote = new Label();
            lblNote.Location = new Point(12, 152);
            lblNote.Size = new Size(338, 56);
            lblNote.ForeColor = Color.FromArgb(200, 222, 255);
            lblNote.Font = new Font("Segoe UI", 8.2F);
            midPanel.Controls.Add(lblNote);

            settingsFlow = new FlowLayoutPanel();
            settingsFlow.Location = new Point(8, 212);
            settingsFlow.Size = new Size(346, Math.Max(120, midPanel.Height - 220));
            settingsFlow.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            settingsFlow.FlowDirection = FlowDirection.TopDown;
            settingsFlow.WrapContents = false;
            settingsFlow.AutoScroll = true;
            midPanel.Controls.Add(settingsFlow);

            // 1. Signal + Port + Retract + MaxDist (always visible)
            pnlSignal = MakeFlowBlock(90);
            pnlSignal.Controls.Add(MakeLabel("Логика сигнала (порт):", 4, 0, 224));
            pnlSignal.Controls.Add(MakeLabel("Порт (0-7):", 238, 0, 92));
            cbPol = new ComboBox();
            cbPol.Location = new Point(4, 18);
            cbPol.Size = new Size(226, 22);
            cbPol.DropDownStyle = ComboBoxStyle.DropDownList;
            cbPol.BackColor = Color.FromArgb(22, 25, 32);
            cbPol.ForeColor = Color.White;
            cbPol.Items.Add("Касание=1, Отпуск=0 (Инверсия)");
            cbPol.Items.Add("Касание=0, Отпуск=1 (Прямой NC)");
            cbPol.SelectedIndex = 0;
            cbPol.SelectedIndexChanged += OnParamChanged;
            pnlSignal.Controls.Add(cbPol);

            tbPort = MakeTextBox("0", 238, 18, 92);
            pnlSignal.Controls.Add(tbPort);

            pnlSignal.Controls.Add(MakeLabel("Отскок от стенки (мм):", 4, 46, 158));
            tbRet = MakeTextBox("2.0", 4, 64, 158);
            pnlSignal.Controls.Add(tbRet);

            pnlSignal.Controls.Add(MakeLabel("Макс. ход поиска (0=выкл):", 172, 46, 158));
            tbMaxDist = MakeTextBox("30", 172, 64, 158);
            pnlSignal.Controls.Add(tbMaxDist);
            settingsFlow.Controls.Add(pnlSignal);

            // 2. Ball diameter (only edge, oc, ic, meas)
            pnlBall = MakeFlowBlock(46);
            pnlBall.Controls.Add(MakeLabel("Диаметр шарика D (мм) — для краёв/углов/замеров:", 4, 0, 326));
            tbBall = MakeTextBox("2.0", 4, 18, 158);
            pnlBall.Controls.Add(tbBall);

            Button btnCalib = new Button();
            btnCalib.Text = "Калибр. шарика...";
            btnCalib.Location = new Point(172, 17);
            btnCalib.Size = new Size(158, 24);
            btnCalib.BackColor = Color.FromArgb(42, 74, 114);
            btnCalib.ForeColor = Color.White;
            btnCalib.FlatStyle = FlatStyle.Flat;
            btnCalib.Font = new Font("Segoe UI", 8.2F);
            btnCalib.Click += BtnCalib_Click;
            pnlBall.Controls.Add(btnCalib);
            settingsFlow.Controls.Add(pnlBall);

            // 3. XY Probe Speeds (hidden in surf_z, align_zx, align_zy)
            pnlXYProbeSpeeds = MakeFlowBlock(46);
            AddFieldPairText(pnlXYProbeSpeeds, "XY быстрый (мм/мин):", "150", out tbFast, "XY точный (мм/мин):", "25", out tbSlow, 0);
            settingsFlow.Controls.Add(pnlXYProbeSpeeds);

            // 4. XY Travel Speed (hidden in surf_z)
            pnlXYMoveSpeed = MakeFlowBlock(46);
            pnlXYMoveSpeed.Controls.Add(MakeLabel("Переезд F XY (мм/мин):", 4, 0, 320));
            tbMove = MakeTextBox("500", 4, 18, 158);
            pnlXYMoveSpeed.Controls.Add(tbMove);
            settingsFlow.Controls.Add(pnlXYMoveSpeed);

            // 5. Z Probe Speeds + Safe Z (only when Z probing is used)
            pnlZProbeSpeeds = MakeFlowBlock(90);
            AddFieldPairText(pnlZProbeSpeeds, "Z быстрый (ход 1.5!):", "80", out tbZFast, "Z точный (мм/мин):", "15", out tbZSlow, 0);
            pnlZProbeSpeeds.Controls.Add(MakeLabel("Безопасн. подъём Z (мм):", 4, 46, 220));
            tbZSafe = MakeTextBox("5.0", 4, 64, 158);
            pnlZProbeSpeeds.Controls.Add(tbZSafe);
            settingsFlow.Controls.Add(pnlZProbeSpeeds);

            // 6. Z Move Speed (when Z probing or out_*)
            pnlZMoveSpeed = MakeFlowBlock(46);
            pnlZMoveSpeed.Controls.Add(MakeLabel("Подача Z переезда (мм/мин):", 4, 0, 220));
            tbZf = MakeTextBox("200", 4, 18, 158);
            pnlZMoveSpeed.Controls.Add(tbZf);
            settingsFlow.Controls.Add(pnlZMoveSpeed);

            // 7. Dynamic: Probe Z First checkbox
            pnlProbeZFirst = MakeFlowBlock(28);
            chkProbeZFirst = new CheckBox();
            chkProbeZFirst.Text = "Сначала найти Z=0 (верх детали, затем XY)";
            chkProbeZFirst.Checked = false;
            chkProbeZFirst.Location = new Point(4, 3);
            chkProbeZFirst.Size = new Size(326, 22);
            chkProbeZFirst.ForeColor = Color.FromArgb(255, 215, 130);
            chkProbeZFirst.CheckedChanged += OnDynamicCheckChanged;
            pnlProbeZFirst.Controls.Add(chkProbeZFirst);
            settingsFlow.Controls.Add(pnlProbeZFirst);

            // 8. Dynamic: Z drop depth
            pnlZDrop = MakeFlowBlock(46);
            pnlZDrop.Controls.Add(MakeLabel("Опускание Z ниже верха детали (мм):", 4, 0, 326));
            tbZdown = MakeTextBox("8.0", 4, 18, 158);
            pnlZDrop.Controls.Add(tbZdown);
            settingsFlow.Controls.Add(pnlZDrop);

            // 9. Dynamic: Corner / Edge Shift
            pnlShift = MakeFlowBlock(46);
            pnlShift.Controls.Add(MakeLabel("Смещение за край / вдоль угла (мм):", 4, 0, 326));
            tbShift = MakeTextBox("15.0", 4, 18, 158);
            pnlShift.Controls.Add(tbShift);
            settingsFlow.Controls.Add(pnlShift);

            // 10. Dynamic: Surface Z offset
            pnlSurfZ = MakeFlowBlock(46);
            pnlSurfZ.Controls.Add(MakeLabel("Координата Z на поверхности (0 или подкладка, мм):", 4, 0, 326));
            tbZOffset = MakeTextBox("0.0", 4, 18, 158);
            pnlSurfZ.Controls.Add(tbZOffset);
            settingsFlow.Controls.Add(pnlSurfZ);

            // 11. Dynamic: Align Step
            pnlAlign = MakeFlowBlock(46);
            pnlAlign.Controls.Add(MakeLabel("Шаг между точками (мм, можно -100):", 4, 0, 326));
            tbAlignStep = MakeTextBox("100.0", 4, 18, 158);
            pnlAlign.Controls.Add(tbAlignStep);
            settingsFlow.Controls.Add(pnlAlign);

            // 12. Dynamic: Outer Dims
            pnlOuter = MakeFlowBlock(90);
            lblWx = MakeLabel("Ширина X (мм):", 4, 0, 158);
            tbWx = MakeTextBox("40.0", 4, 18, 158);
            lblWy = MakeLabel("Ширина Y (мм):", 172, 0, 158);
            tbWy = MakeTextBox("40.0", 172, 18, 158);
            Label lclr = MakeLabel("Запас за габарит (мм):", 4, 46, 158);
            tbClr = MakeTextBox("10.0", 4, 64, 158);
            pnlOuter.Controls.AddRange(new Control[] { lblWx, tbWx, lblWy, tbWy, lclr, tbClr });
            settingsFlow.Controls.Add(pnlOuter);

            // 13. Dynamic: Double pass
            pnlDouble = MakeFlowBlock(26);
            chkDouble = new CheckBox();
            chkDouble.Text = "Двойной проход X->Y->X->Y (круглые)";
            chkDouble.Checked = true;
            chkDouble.Location = new Point(4, 2);
            chkDouble.Size = new Size(326, 22);
            chkDouble.CheckedChanged += OnParamChanged;
            pnlDouble.Controls.Add(chkDouble);
            settingsFlow.Controls.Add(pnlDouble);

            // 14. Dynamic: No Zero
            pnlNoZero = MakeFlowBlock(28);
            chkNoZero = new CheckBox();
            chkNoZero.Text = "Не обнулять координаты (для выравнивания)";
            chkNoZero.Checked = false;
            chkNoZero.Location = new Point(4, 2);
            chkNoZero.Size = new Size(326, 24);
            chkNoZero.CheckedChanged += OnParamChanged;
            pnlNoZero.Controls.Add(chkNoZero);
            settingsFlow.Controls.Add(pnlNoZero);

            // RIGHT PANEL: Output & Save
            rightPanel = new Panel();
            rightPanel.Location = new Point(736, 10);
            rightPanel.Size = new Size(Math.Max(300, contentHost.ClientSize.Width - 746), tabH);
            rightPanel.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            rightPanel.BackColor = Color.FromArgb(31, 37, 50);
            pnlTabProbe.Controls.Add(rightPanel);

            int rw = Math.Max(180, rightPanel.ClientSize.Width - 24);
            Button btnLoadNc = new Button();
            btnLoadNc.Text = "Открыть в NcStudio";
            btnLoadNc.Location = new Point(12, 12);
            btnLoadNc.Size = new Size(rw, 38);
            btnLoadNc.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            btnLoadNc.BackColor = Color.FromArgb(37, 99, 235);
            btnLoadNc.ForeColor = Color.White;
            btnLoadNc.FlatStyle = FlatStyle.Flat;
            btnLoadNc.FlatAppearance.BorderSize = 0;
            btnLoadNc.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
            btnLoadNc.Click += BtnLoadNc_Click;

            Button btnRunDll = new Button();
            btnRunDll.Text = "► Пуск (DLL)";
            btnRunDll.Location = new Point(12, 56);
            btnRunDll.Size = new Size(rw, 32);
            btnRunDll.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            btnRunDll.BackColor = Color.FromArgb(35, 134, 54);
            btnRunDll.ForeColor = Color.White;
            btnRunDll.FlatStyle = FlatStyle.Flat;
            btnRunDll.FlatAppearance.BorderSize = 0;
            btnRunDll.Font = new Font("Segoe UI", 9.0F, FontStyle.Bold);
            btnRunDll.Click += BtnRunDll_Click;

            Label lfn = MakeLabel("Файл:", 12, 97, 42);
            tbFileName = MakeTextBox("probe.nc", 56, 94, Math.Max(100, rw - 44));
            tbFileName.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            TableLayoutPanel tlpRightBtns = new TableLayoutPanel();
            tlpRightBtns.Location = new Point(12, 122);
            tlpRightBtns.Size = new Size(rw, 24);
            tlpRightBtns.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            tlpRightBtns.ColumnCount = 3;
            tlpRightBtns.RowCount = 1;
            tlpRightBtns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30F));
            tlpRightBtns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35F));
            tlpRightBtns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35F));
            tlpRightBtns.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            tlpRightBtns.Margin = new Padding(0);
            tlpRightBtns.Padding = new Padding(0);

            Button btnSendMill = new Button();
            btnSendMill.Text = "→ В проект";
            btnSendMill.Dock = DockStyle.Fill;
            btnSendMill.Margin = new Padding(0, 0, 3, 0);
            btnSendMill.BackColor = Color.FromArgb(46, 98, 72);
            btnSendMill.ForeColor = Color.White;
            btnSendMill.FlatStyle = FlatStyle.Flat;
            btnSendMill.FlatAppearance.BorderSize = 0;
            btnSendMill.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            btnSendMill.Click += delegate { RecordProbeFeatureFromCurrentMode(true); };
            mainTip.SetToolTip(btnSendMill, "Передать текущую базу/габариты 3D-щупа в Проект и Фрезеровку.");

            Button btnSave = new Button();
            btnSave.Text = "Сохранить";
            btnSave.Dock = DockStyle.Fill;
            btnSave.Margin = new Padding(0, 0, 3, 0);
            btnSave.BackColor = Color.FromArgb(46, 56, 74);
            btnSave.ForeColor = Color.White;
            btnSave.FlatStyle = FlatStyle.Flat;
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            btnSave.Click += BtnSave_Click;

            Button btnCopy = new Button();
            btnCopy.Text = "Копировать";
            btnCopy.Dock = DockStyle.Fill;
            btnCopy.Margin = new Padding(0);
            btnCopy.BackColor = Color.FromArgb(46, 56, 74);
            btnCopy.ForeColor = Color.White;
            btnCopy.FlatStyle = FlatStyle.Flat;
            btnCopy.FlatAppearance.BorderSize = 0;
            btnCopy.Font = new Font("Segoe UI", 7.8F);
            btnCopy.Click += BtnCopy_Click;

            tlpRightBtns.Controls.Add(btnSendMill, 0, 0);
            tlpRightBtns.Controls.Add(btnSave, 1, 0);
            tlpRightBtns.Controls.Add(btnCopy, 2, 0);

            lblStatus = new Label();
            lblStatus.Location = new Point(12, 150);
            lblStatus.Size = new Size(rw, 18);
            lblStatus.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblStatus.ForeColor = Color.FromArgb(74, 222, 128);
            lblStatus.Font = new Font("Segoe UI", 8.2F, FontStyle.Bold);

            tbCode = new TextBox();
            tbCode.Location = new Point(12, 172);
            tbCode.Size = new Size(rw, Math.Max(80, rightPanel.ClientSize.Height - 182));
            tbCode.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            tbCode.Multiline = true;
            tbCode.ReadOnly = true;
            tbCode.ScrollBars = ScrollBars.Vertical;
            tbCode.Font = new Font("Consolas", 8.8F);
            tbCode.BackColor = Color.FromArgb(14, 18, 25);
            tbCode.ForeColor = Color.FromArgb(166, 227, 161);
            tbCode.BorderStyle = BorderStyle.FixedSingle;

            rightPanel.Controls.AddRange(new Control[] { btnLoadNc, btnRunDll, lfn, tbFileName, tlpRightBtns, lblStatus, tbCode });
        }

        private Panel MakeDroCell(string axisName, Color axisColor, int axisMask, out Label lblCoord)
        {
            Panel cell = new Panel();
            cell.Dock = DockStyle.Fill;
            cell.Margin = new Padding(0);
            cell.Padding = new Padding(2, 2, 2, 2);
            cell.BackColor = Color.FromArgb(12, 15, 21);

            Button bZero = new Button();
            bZero.Text = "0";
            bZero.Dock = DockStyle.Right;
            bZero.Width = 22;
            bZero.BackColor = Color.FromArgb(30, 38, 52);
            bZero.ForeColor = axisColor;
            bZero.FlatStyle = FlatStyle.Flat;
            bZero.FlatAppearance.BorderColor = Color.FromArgb(46, 56, 74);
            bZero.Font = new Font("Consolas", 7.8F, FontStyle.Bold);
            bZero.Click += delegate {
                bool shift = (Control.ModifierKeys & Keys.Shift) == Keys.Shift;
                if (!shift && MessageBox.Show("Обнулить рабочую ось " + axisName + " = 0.000 в NcStudio?",
                    "Обнуление " + axisName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
                string err;
                if (ZeroCurrentAxis(axisMask, out err))
                {
                    SetLiveActivity("● Ось " + axisName + " обнулена (0.000)", Color.FromArgb(126, 231, 135));
                    StartBridgePollAsync();
                }
                else
                {
                    MessageBox.Show(err, "Обнуление " + axisName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };
            mainTip.SetToolTip(bZero, "Обнулить " + axisName + "=0 в текущей рабочей СК (Shift+клик — без вопроса).");

            lblCoord = new Label();
            lblCoord.Text = axisName + "  ---.---";
            lblCoord.Dock = DockStyle.Fill;
            lblCoord.ForeColor = axisColor;
            lblCoord.Font = new Font("Consolas", 10.2F, FontStyle.Bold);
            lblCoord.TextAlign = ContentAlignment.MiddleLeft;

            cell.Controls.Add(lblCoord);
            cell.Controls.Add(bZero);
            return cell;
        }

        private Button MakeQuickCtrlBtn(string text, int x, int w, Color bg, string tip)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = new Point(x, 3);
            b.Size = new Size(w, 22);
            b.BackColor = bg;
            b.ForeColor = Color.White;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.Font = new Font("Segoe UI", 7.6F, FontStyle.Bold);
            mainTip.SetToolTip(b, tip);
            return b;
        }

        private void SendQuickKernelCmd(string cmd, string okMsg, Color col)
        {
            SendQuickKernelCmd(cmd, okMsg, col, null);
        }

        private void SendQuickKernelCmd(string cmd, string okMsg, Color col, Action onOk)
        {
            ThreadPool.QueueUserWorkItem(delegate {
                string r = SendPipeCmd(cmd);
                SafeBeginInvoke(delegate {
                    if (r != null && r.StartsWith("OK"))
                    {
                        if (onOk != null) onOk();
                        SetLiveActivity(okMsg, col);
                    }
                    else
                    {
                        SetLiveActivity("[!] " + cmd + ": " + (r ?? "нет связи с DLL"), Color.FromArgb(255, 110, 110));
                    }
                });
            });
        }

        private void BtnQuickHomeXY_Click(object sender, EventArgs e)
        {
            double safeZ = GetSafeZ();
            if (MessageBox.Show(string.Format(CultureInfo.InvariantCulture,
                "Поднять Z на безопасную высоту (+{0:0.0} мм) и переехать в X0 Y0?", safeZ),
                "Переезд в X0 Y0", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            string code = string.Format(CultureInfo.InvariantCulture,
                "G90\nG00 Z{0:0.###}\nG00 X0 Y0\nM30\n", safeZ);
            string esc = code.Replace("\\", "\\\\").Replace("\r", "").Replace("\n", "\\n");
            SendQuickKernelCmd("RUN " + esc, "► Переезд в X0 Y0...", Color.FromArgb(140, 200, 255), delegate {
                activeAction = ActiveAction.QuickMove;
                actionStartedAt = DateTime.UtcNow;
            });
        }

        public void NotifyMillStarted()
        {
            activeAction = ActiveAction.Mill;
            actionStartedAt = DateTime.UtcNow;
        }

        private void ApplyHeaderPillsLayout(bool mini)
        {
            if (pnlRightPills == null) return;
            if (mini)
            {
                pnlRightPills.Width = 286;
                btnProbeLed.Location = new Point(2, 10);
                btnProbeLed.Size = new Size(102, 30);
                btnProbeLed.Visible = true;
                btnBridgePill.Location = new Point(108, 10);
                btnBridgePill.Size = new Size(118, 30);
                btnBridgePill.Visible = true;
                btnSimBarToggle.Visible = false;
                btnTopMostToggle.Visible = false;
                btnMiniToggle.Location = new Point(230, 10);
                btnMiniToggle.Size = new Size(52, 30);
                btnMiniToggle.Text = "Полн.";
                btnMiniToggle.Visible = true;
            }
            else
            {
                pnlRightPills.Width = 382;
                btnProbeLed.Location = new Point(4, 10);
                btnProbeLed.Size = new Size(98, 30);
                btnProbeLed.Visible = true;
                btnBridgePill.Location = new Point(106, 10);
                btnBridgePill.Size = new Size(112, 30);
                btnBridgePill.Visible = true;
                btnSimBarToggle.Location = new Point(222, 10);
                btnSimBarToggle.Size = new Size(40, 30);
                btnSimBarToggle.Visible = true;
                btnMiniToggle.Location = new Point(266, 10);
                btnMiniToggle.Size = new Size(50, 30);
                btnMiniToggle.Text = "Мини";
                btnMiniToggle.Visible = true;
                btnTopMostToggle.Location = new Point(320, 10);
                btnTopMostToggle.Size = new Size(58, 30);
                btnTopMostToggle.Visible = true;
            }
        }

        private void BtnMiniToggle_Click(object sender, EventArgs e)
        {
            isMiniMode = !isMiniMode;
            if (isMiniMode)
            {
                savedTabBeforeMini = activeTabIndex;
                savedTopMostBeforeMini = chkTopMost.Checked;
                fullSize = this.Size;
                SwitchTab(0);
                midPanel.Visible = false;
                rightPanel.Visible = false;
                pnlMiniActions.Visible = true;
                btnTabWorkspace.Visible = false;
                indTabWorkspace.Visible = false;
                pnlDroCenterHost.Visible = false;
                pnlQuickCtrl.Visible = false;
                ApplyHeaderPillsLayout(true);
                chkTopMost.Checked = true;
                this.TopMost = true;
                this.MinimumSize = new Size(412, 620);
                this.Size = new Size(412, Math.Max(680, this.Height));
            }
            else
            {
                pnlMiniActions.Visible = false;
                midPanel.Visible = true;
                rightPanel.Visible = true;
                btnTabWorkspace.Visible = true;
                indTabWorkspace.Visible = (savedTabBeforeMini != 0);
                pnlDroCenterHost.Visible = true;
                pnlQuickCtrl.Visible = true;
                ApplyHeaderPillsLayout(false);
                if (tlpDro != null && lblDroOffline != null)
                {
                    bool droOnline = hasKernelState || (cachedNcRoot != IntPtr.Zero);
                    tlpDro.Visible = droOnline;
                    lblDroOffline.Visible = !droOnline;
                }
                chkTopMost.Checked = savedTopMostBeforeMini;
                this.TopMost = savedTopMostBeforeMini;
                this.MinimumSize = new Size(980, 600);
                SwitchTab(savedTabBeforeMini);
                this.Size = fullSize;
                pnlDroCenterHost.Invalidate(true);
            }
        }

        private void MainForm_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F12)
            {
                e.Handled = true;
                TriggerEmergencyStopAll();
            }
            else if (e.KeyCode == Keys.Escape && !(this.ActiveControl is ComboBox))
            {
                if (activeAction != ActiveAction.None)
                {
                    e.Handled = true;
                    TriggerEmergencyStopAll();
                }
            }
        }

        public void TriggerEmergencyStopAll()
        {
            activeAction = ActiveAction.None;
            if (workspaceForm != null && !workspaceForm.IsDisposed) workspaceForm.RequestStop();
            if (scanForm != null && !scanForm.IsDisposed) scanForm.RequestStop();
            if (millForm != null && !millForm.IsDisposed) millForm.RequestStop();
            ThreadPool.QueueUserWorkItem(delegate {
                string resp = SendPipeCmd("STOP");
                SafeBeginInvoke(delegate {
                    if (resp != null && resp.StartsWith("OK"))
                    {
                        if (lblStatus != null) lblStatus.Text = "DLL: СТОП отправлен! (F12)";
                        SetLiveActivity("■ СТОП отправлен (F12)", Color.FromArgb(255, 110, 110));
                    }
                    else
                    {
                        if (lblStatus != null) lblStatus.Text = "DLL-мост не подключен";
                        SetLiveActivity("● DLL-мост не подключён", Color.FromArgb(255, 110, 110));
                    }
                    RefreshBridgeStatusQuiet();
                });
            });
        }

        public static double ComputeCalibratedBallD(double currentBallD, double ringRealD, double measuredX, double measuredY)
        {
            bool hasX = measuredX > 0.05;
            bool hasY = measuredY > 0.05;
            double avgMeas = (hasX && hasY) ? ((measuredX + measuredY) * 0.5) : (hasY ? measuredY : measuredX);
            return currentBallD + (ringRealD - avgMeas);
        }

        private void BtnCalib_Click(object sender, EventArgs e)
        {
            double origBallD = ParseD(tbBall, 2.0);
            using (Form dlg = new Form())
            using (Font dlgFont = new Font("Segoe UI", 9F))
            using (Font btnSmallFont = new Font("Segoe UI", 8F))
            using (Font resFont = new Font("Segoe UI", 8.8F, FontStyle.Bold))
            {
            dlg.Text = "Калибровка эффективного диаметра шарика (XY)";
            dlg.Size = new Size(425, 338);
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.MaximizeBox = false;
            dlg.MinimizeBox = false;
            dlg.StartPosition = FormStartPosition.CenterParent;
            dlg.BackColor = Color.FromArgb(34, 39, 49);
            dlg.ForeColor = Color.FromArgb(230, 234, 240);
            dlg.Font = dlgFont;

            Label info = new Label();
            info.Text = "1) Замерьте эталонное кольцо режимами «Замер X» и «Замер Y».\r\n2) Введите реальный Ø кольца и показания станка по X / Y:";
            info.Location = new Point(14, 12);
            info.Size = new Size(392, 40);
            info.ForeColor = Color.FromArgb(195, 215, 245);

            Label l1 = MakeLabel("Эталонный Ø кольца (мм):", 14, 62, 225);
            TextBox tReal = MakeTextBox("20.000", 248, 60, 150);

            Label l2 = MakeLabel("Замер станка по X (мм):", 14, 94, 225);
            TextBox tMeasX = MakeTextBox("20.000", 248, 92, 150);

            Label l3 = MakeLabel("Замер станка по Y (мм, 0=пропуск):", 14, 126, 225);
            TextBox tMeasY = MakeTextBox("0.000", 248, 124, 150);

            Button bTakeXY = new Button();
            bTakeXY.Text = "Взять |X| и |Y| из NcStudio";
            bTakeXY.Location = new Point(14, 156);
            bTakeXY.Size = new Size(190, 25);
            bTakeXY.BackColor = Color.FromArgb(46, 74, 114);
            bTakeXY.ForeColor = Color.White;
            bTakeXY.FlatStyle = FlatStyle.Flat;
            bTakeXY.Font = btnSmallFont;
            bTakeXY.Click += delegate {
                double wx, wy, wz;
                if (TryReadWorkCoords(out wx, out wy, out wz))
                {
                    tMeasX.Text = Math.Abs(wx).ToString("0.000", CultureInfo.InvariantCulture);
                    if (Math.Abs(wy) > 0.05)
                        tMeasY.Text = Math.Abs(wy).ToString("0.000", CultureInfo.InvariantCulture);
                }
                else
                    MessageBox.Show("NcStudio не найдена или координаты недоступны.", "DRO", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };

            Button bGenCycle = new Button();
            bGenCycle.Text = "Сгенерировать цикл meas_x";
            bGenCycle.Location = new Point(214, 156);
            bGenCycle.Size = new Size(184, 25);
            bGenCycle.BackColor = Color.FromArgb(62, 78, 108);
            bGenCycle.ForeColor = Color.White;
            bGenCycle.FlatStyle = FlatStyle.Flat;
            bGenCycle.Font = btnSmallFont;
            bGenCycle.Click += delegate {
                SelectMode("meas_x");
                dlg.Close();
            };

            Label lRes = new Label();
            lRes.Location = new Point(14, 192);
            lRes.Size = new Size(388, 36);
            lRes.ForeColor = Color.FromArgb(126, 231, 135);
            lRes.Font = resFont;

            Button bApply = new Button();
            bApply.Text = "Рассчитать и применить Ø";
            bApply.Location = new Point(14, 240);
            bApply.Size = new Size(235, 32);
            bApply.BackColor = Color.FromArgb(35, 134, 54);
            bApply.ForeColor = Color.White;
            bApply.FlatStyle = FlatStyle.Flat;

            Button bClose = new Button();
            bClose.Text = "Закрыть";
            bClose.Location = new Point(260, 240);
            bClose.Size = new Size(138, 32);
            bClose.BackColor = Color.FromArgb(55, 63, 80);
            bClose.ForeColor = Color.White;
            bClose.FlatStyle = FlatStyle.Flat;
            bClose.Click += delegate { dlg.Close(); };

            bApply.Click += delegate {
                double dReal = ParseD(tReal, 20.0);
                double dMeasX = ParseD(tMeasX, 20.0);
                double dMeasY = ParseD(tMeasY, 0.0);
                double dEff = ComputeCalibratedBallD(origBallD, dReal, dMeasX, dMeasY);
                if (dEff <= 0.1 || dEff > 20.0)
                {
                    MessageBox.Show("Получилось странное значение D = " + Fmt(dEff) + " мм. Проверьте введенные числа.", "Калибровка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                tbBall.Text = dEff.ToString("0.000", CultureInfo.InvariantCulture);
                SaveSettings();
                string diffText = (dEff - origBallD).ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture);
                lRes.Text = "Новый эффективный D = " + tbBall.Text + " мм\r\n(поправка " + diffText + " мм)";
            };

            dlg.Controls.AddRange(new Control[] { info, l1, tReal, l2, tMeasX, l3, tMeasY, bTakeXY, bGenCycle, lRes, bApply, bClose });
            dlg.ShowDialog(this);
            }
        }

        private int AddSectionTitle(Panel p, string text, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.Location = new Point(10, y);
            l.Size = new Size(315, 16);
            l.ForeColor = Color.FromArgb(122, 184, 255);
            l.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            p.Controls.Add(l);
            return y + 18;
        }

        private Button MakeModeBtn(string id, int x, int y, int w)
        {
            Button b = new Button();
            b.Text = modes[id].Title;
            b.Tag = id;
            b.Location = new Point(x, y);
            b.Size = new Size(w, 26);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Color.FromArgb(65, 76, 98);
            b.BackColor = Color.FromArgb(46, 53, 68);
            b.ForeColor = Color.White;
            b.Font = new Font("Segoe UI", 7.9F);
            b.Click += delegate(object s, EventArgs e) { SelectMode((string)((Button)s).Tag); };
            modeButtons[id] = b;
            return b;
        }

        private int AddButtonPair(Panel p, string id1, string id2, int y)
        {
            p.Controls.Add(MakeModeBtn(id1, 8, y, 155));
            p.Controls.Add(MakeModeBtn(id2, 169, y, 155));
            return y + 29;
        }

        private int AddButtonFull(Panel p, string id, int y)
        {
            p.Controls.Add(MakeModeBtn(id, 8, y, 316));
            return y + 29;
        }

        private Label MakeLabel(string txt, int x, int y, int w)
        {
            Label l = new Label();
            l.Text = txt; l.Location = new Point(x, y); l.Size = new Size(w, 16);
            l.ForeColor = Color.FromArgb(185, 195, 212);
            l.Font = new Font("Segoe UI", 8.1F);
            return l;
        }

        private TextBox MakeTextBox(string val, int x, int y, int w)
        {
            TextBox t = new TextBox();
            t.Text = val; t.Location = new Point(x, y); t.Size = new Size(w, 22);
            t.BackColor = Color.FromArgb(22, 25, 32);
            t.ForeColor = Color.White;
            t.BorderStyle = BorderStyle.FixedSingle;
            t.TextChanged += OnParamChanged;
            return t;
        }

        private void AddFieldPairText(Panel p, string l1, string v1, out TextBox tb1, string l2, string v2, out TextBox tb2, int y)
        {
            p.Controls.Add(MakeLabel(l1, 4, y, 158));
            tb1 = MakeTextBox(v1, 4, y + 18, 158);
            p.Controls.Add(tb1);
            p.Controls.Add(MakeLabel(l2, 172, y, 158));
            tb2 = MakeTextBox(v2, 172, y + 18, 158);
            p.Controls.Add(tb2);
        }

        private bool ModeUsesBall(string m)
        {
            return m.StartsWith("edge_") || m.StartsWith("oc_") || m.StartsWith("ic_") || m.StartsWith("meas_");
        }

        private bool ModeUsesXYProbe(string m)
        {
            return m != "surf_z" && m != "align_zx" && m != "align_zy";
        }

        private bool ModeUsesXYMove(string m)
        {
            return m != "surf_z";
        }

        private bool ModeUsesZProbe(string m, bool zFirst)
        {
            if (m == "surf_z" || m == "align_zx" || m == "align_zy") return true;
            if (zFirst && (m.StartsWith("edge_") || m.StartsWith("oc_") || m.StartsWith("out_"))) return true;
            return false;
        }

        private bool ModeUsesZMove(string m, bool zFirst)
        {
            return ModeUsesZProbe(m, zFirst) || m.StartsWith("out_");
        }

        private void UpdateDynamicVisibility()
        {
            bool isEdge = currentMode.StartsWith("edge_");
            bool isOc   = currentMode.StartsWith("oc_");
            bool isOuter = (currentMode == "out_x" || currentMode == "out_y" || currentMode == "out_xy");
            bool zFirst = chkProbeZFirst.Checked;

            settingsFlow.SuspendLayout();
            pnlBall.Visible = ModeUsesBall(currentMode);
            pnlXYProbeSpeeds.Visible = ModeUsesXYProbe(currentMode);
            pnlXYMoveSpeed.Visible = ModeUsesXYMove(currentMode);
            pnlZProbeSpeeds.Visible = ModeUsesZProbe(currentMode, zFirst);
            pnlZMoveSpeed.Visible = ModeUsesZMove(currentMode, zFirst);

            pnlProbeZFirst.Visible = (isEdge || isOc || isOuter);
            pnlZDrop.Visible = (isOuter || ((isEdge || isOc) && zFirst));
            pnlShift.Visible = (isOc || (isEdge && zFirst));
            pnlSurfZ.Visible = (currentMode == "surf_z");
            pnlAlign.Visible = currentMode.StartsWith("align_");
            pnlOuter.Visible = isOuter;
            if (isOuter)
            {
                lblWx.Visible = tbWx.Visible = (currentMode != "out_y");
                lblWy.Visible = tbWy.Visible = (currentMode != "out_x");
            }
            pnlDouble.Visible = (currentMode == "in_xy" || currentMode == "out_xy");
            pnlNoZero.Visible = (isEdge || currentMode == "surf_z");
            settingsFlow.ResumeLayout();
        }

        private void SelectMode(string mode)
        {
            currentMode = mode;
            foreach (KeyValuePair<string, Button> kv in modeButtons)
            {
                bool active = (kv.Key == mode);
                kv.Value.BackColor = active ? Color.FromArgb(31, 92, 168) : Color.FromArgb(46, 53, 68);
                kv.Value.Font = active ? fontModeBold : fontModeRegular;
            }
            lblNote.Text = modes[mode].Note;
            UpdateDynamicVisibility();
            picDiagram.Invalidate();
            UpdateCode();
        }

        private void OnDynamicCheckChanged(object sender, EventArgs e)
        {
            if (suppressParamUpdate) return;
            UpdateDynamicVisibility();
            picDiagram.Invalidate();
            UpdateCode();
        }

        private void OnParamChanged(object sender, EventArgs e)
        {
            if (suppressParamUpdate) return;
            UpdateCode();
        }

        private static readonly Color BgInputNormal = Color.FromArgb(22, 25, 32);
        private static readonly Color BgInputError  = Color.FromArgb(84, 28, 34);

        private double ParseD(TextBox tb, double def)
        {
            if (tb == null) return def;
            double v;
            string s = tb.Text.Trim().Replace(',', '.');
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)
                && !double.IsNaN(v) && !double.IsInfinity(v))
            {
                if (tb.BackColor == BgInputError) tb.BackColor = BgInputNormal;
                return v;
            }
            tb.BackColor = BgInputError;
            return def;
        }

        private double ParsePosD(TextBox tb, double def, double minVal)
        {
            double v = ParseD(tb, def);
            if (v < minVal || double.IsNaN(v) || double.IsInfinity(v))
            {
                if (tb != null) tb.BackColor = BgInputError;
                return def;
            }
            return v;
        }

        private int ParsePort()
        {
            int p = 0;
            if (tbPort != null && int.TryParse(tbPort.Text.Trim(), out p) && p >= 0 && p <= 7)
            {
                if (tbPort.BackColor == BgInputError) tbPort.BackColor = BgInputNormal;
                return p;
            }
            if (tbPort != null) tbPort.BackColor = BgInputError;
            return 0;
        }

        private string Fmt(double v)
        {
            return v.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private string ProbeBlock(string axis, int dir, bool hitIsOne, int portNum, double maxDist)
        {
            string port = (axis == "X") ? "I" : ((axis == "Y") ? "J" : "K");
            string pol  = (axis == "X") ? "P" : ((axis == "Y") ? "Q" : "H");
            string coorVar = (axis == "X") ? "#SSCURWORKCOOR0" : ((axis == "Y") ? "#SSCURWORKCOOR1" : "#SSCURWORKCOOR2");
            string fastVar  = (axis == "Z") ? "#13" : "#3";
            string slowVar  = (axis == "Z") ? "#14" : "#4";
            string retFeed  = (axis == "Z") ? "#17" : "#5";
            string relFinal = (axis == "Z") ? "10" : "15";
            string hit = hitIsOne ? "1" : "0";
            string rel = hitIsOne ? "0" : "1";
            string s = (dir > 0) ? "" : "-";
            string o = (dir > 0) ? "-" : "";
            StringBuilder sb = new StringBuilder();
            if (maxDist > 0.0)
            {
                sb.AppendLine("G906");
                sb.AppendLine("#40=" + coorVar);
            }
            sb.AppendLine("G04 P10");
            sb.AppendLine("M802 P196609");
            sb.AppendLine("G04 P10");
            sb.AppendLine("G904 " + axis + "=" + s + fastVar + " " + port + portNum + " " + pol + hit);
            sb.AppendLine("G04 P50");
            sb.AppendLine("G904 " + axis + "=" + o + slowVar + " " + port + portNum + " " + pol + rel);
            sb.AppendLine("G04 P10");
            sb.AppendLine("M802 P196608");
            sb.AppendLine("G04 P10");
            sb.AppendLine("G91 G01 " + axis + "=" + o + "#6 F=" + retFeed);
            sb.AppendLine("G04 P10");
            sb.AppendLine("M802 P196609");
            sb.AppendLine("G04 P10");
            sb.AppendLine("G904 " + axis + "=" + s + slowVar + " " + port + portNum + " " + pol + hit);
            sb.AppendLine("G04 P50");
            sb.AppendLine("G904 " + axis + "=" + o + relFinal + " " + port + portNum + " " + pol + rel);
            sb.AppendLine("G04 P10");
            sb.AppendLine("M802 P196608");
            sb.AppendLine("G04 P10");
            sb.Append("G906");
            if (maxDist > 0.0)
            {
                sb.AppendLine();
                sb.Append("IF(ABS(" + coorVar + "-#40)>#41) M801 \"|E|PROBE OUT OF RANGE!\"; M00;");
            }
            return sb.ToString();
        }

        private void UpdateCode()
        {
            if (tbCode == null) return;
            bool hitIsOne = (cbPol.SelectedIndex == 0);
            int portNum = ParsePort();
            double maxDist = ParseD(tbMaxDist, 30.0);
            bool zFirst = chkProbeZFirst.Checked;

            bool usesBall    = ModeUsesBall(currentMode);
            bool usesXYProbe = ModeUsesXYProbe(currentMode);
            bool usesXYMove  = ModeUsesXYMove(currentMode);
            bool usesZProbe  = ModeUsesZProbe(currentMode, zFirst);
            bool usesZMove   = ModeUsesZMove(currentMode, zFirst);

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("' ============================================================");
            sb.AppendLine("' NcStudio 5.5.60 - Probe Macro");
            sb.AppendLine("' Mode: " + modes[currentMode].EnName);
            sb.AppendLine("' Signal: Port " + portNum + ", Hit=" + (hitIsOne ? "1" : "0") + ", Release=" + (hitIsOne ? "0" : "1"));
            sb.AppendLine("' ============================================================");
            if (usesBall)
            {
                sb.AppendLine("#1=" + Fmt(ParsePosD(tbBall, 2.0, 0.1)) + "   ' Stylus ball diameter (mm)");
                sb.AppendLine("#2=#1/2  ' Ball radius (mm)");
            }
            if (usesXYProbe)
            {
                sb.AppendLine("#3=" + Fmt(ParsePosD(tbFast, 150, 1.0)) + "   ' XY fast probe speed (mm/min)");
                sb.AppendLine("#4=" + Fmt(ParsePosD(tbSlow, 25, 1.0)) + "    ' XY slow probe speed (mm/min)");
            }
            if (usesXYMove)
                sb.AppendLine("#5=" + Fmt(ParsePosD(tbMove, 500, 1.0)) + "   ' XY travel feedrate (mm/min)");
            sb.AppendLine("#6=" + Fmt(ParsePosD(tbRet, 2.0, 0.1)) + "   ' Retract distance after touch (mm)");
            if (usesZProbe)
            {
                sb.AppendLine("#13=" + Fmt(ParsePosD(tbZFast, 80, 1.0)) + "  ' Z fast probe speed (mm/min, safe for 1.5mm stroke)");
                sb.AppendLine("#14=" + Fmt(ParsePosD(tbZSlow, 15, 1.0)) + "  ' Z slow probe speed (mm/min)");
                sb.AppendLine("#16=" + Fmt(ParsePosD(tbZSafe, 5.0, 0.5)) + " ' Safe Z height above surface (mm)");
            }
            if (usesZMove)
                sb.AppendLine("#17=" + Fmt(ParsePosD(tbZf, 200, 1.0)) + "  ' Z travel feedrate (mm/min)");
            if (maxDist > 0.0)
                sb.AppendLine("#41=" + Fmt(maxDist) + "  ' Max allowed probe stroke before M00 alarm (mm)");
            sb.AppendLine("");
            sb.AppendLine("' Safety: stop spindle if running");
            sb.AppendLine("G906");
            sb.AppendLine("IF(#SSOUTPORT24) M5; G04 P3000;");
            sb.AppendLine("M801 \"|M|Probe start: " + modes[currentMode].EnName + "\"");
            sb.AppendLine("G90");
            sb.AppendLine("");

            if (currentMode == "surf_z")
            {
                sb.AppendLine("#15=" + Fmt(ParseD(tbZOffset, 0.0)) + " ' Z surface coordinate / gauge height (mm)");
                sb.AppendLine(ProbeBlock("Z", -1, hitIsOne, portNum, maxDist));
                if (!chkNoZero.Checked)
                    sb.AppendLine("G92 Z=#15");
                else
                    sb.AppendLine("' Z zeroing disabled (height check mode)");
                sb.AppendLine("G91 G01 Z=#16 F=#17");
                sb.AppendLine("G90");
            }
            else if (currentMode.StartsWith("edge_"))
            {
                string axis = (currentMode == "edge_xp" || currentMode == "edge_xm") ? "X" : "Y";
                int dir = (currentMode == "edge_xp" || currentMode == "edge_yp") ? 1 : -1;
                string opp = (dir > 0) ? "-" : "";
                if (zFirst)
                {
                    sb.AppendLine("#7=" + Fmt(ParseD(tbZdown, 8.0)) + "   ' Z drop depth below surface Z=0 (mm)");
                    sb.AppendLine("#8=" + Fmt(ParseD(tbShift, 15.0)) + "  ' Step off edge into air (mm)");
                    sb.AppendLine("' === STEP 1: Find Z=0 on top surface ===");
                    sb.AppendLine(ProbeBlock("Z", -1, hitIsOne, portNum, maxDist));
                    if (!chkNoZero.Checked) sb.AppendLine("G92 Z0");
                    else sb.AppendLine("' Z zeroing disabled (check mode)");
                    sb.AppendLine("G90 G01 Z=#16 F=#17");
                    sb.AppendLine("' === STEP 2: Step off edge & drop ===");
                    sb.AppendLine("G91 G01 " + axis + "=" + opp + "#8 F=#5");
                    sb.AppendLine("G90 G01 Z=-#7 F=#17");
                }
                sb.AppendLine(ProbeBlock(axis, dir, hitIsOne, portNum, maxDist));
                if (!chkNoZero.Checked)
                    sb.AppendLine("G92 " + axis + "=" + (dir > 0 ? "-#2" : "#2"));
                else
                    sb.AppendLine("' Zeroing disabled (alignment / check mode)");
                sb.AppendLine("G91 G01 " + axis + "=" + opp + "#6 F=#5");
                if (zFirst) sb.AppendLine("G90 G01 Z=#16 F=#17");
                sb.AppendLine("G90");
            }
            else if (currentMode.StartsWith("oc_"))
            {
                int dx = (currentMode == "oc_xm_ym" || currentMode == "oc_xm_yp") ? 1 : -1;
                int dy = (currentMode == "oc_xm_ym" || currentMode == "oc_xp_ym") ? 1 : -1;
                string sx = dx > 0 ? "" : "-", osx = dx > 0 ? "-" : "";
                string sy = dy > 0 ? "" : "-", osy = dy > 0 ? "-" : "";
                sb.AppendLine("#8=" + Fmt(ParseD(tbShift, 15.0)) + "  ' Shift along edge (mm)");
                if (zFirst)
                {
                    sb.AppendLine("#7=" + Fmt(ParseD(tbZdown, 8.0)) + "   ' Z drop depth below Z=0 (mm)");
                    sb.AppendLine("G92 X0 Y0");
                    sb.AppendLine("' === STEP 1: Find Z=0 on top near corner ===");
                    sb.AppendLine(ProbeBlock("Z", -1, hitIsOne, portNum, maxDist));
                    if (!chkNoZero.Checked) sb.AppendLine("G92 Z0");
                    else sb.AppendLine("' Z zeroing disabled (check mode)");
                    sb.AppendLine("G90 G01 Z=#16 F=#17");
                    sb.AppendLine("' === STEP 2: Step off X edge & probe X ===");
                    sb.AppendLine("G91 G01 X=" + osx + "(#8+10) F=#5");
                    sb.AppendLine("G90 G01 Z=-#7 F=#17");
                    sb.AppendLine(ProbeBlock("X", dx, hitIsOne, portNum, maxDist));
                    sb.AppendLine("G92 X=" + osx + "#2");
                    sb.AppendLine("G91 G01 X=" + osx + "#6 F=#5");
                    sb.AppendLine("G90 G01 Z=#16 F=#17");
                    sb.AppendLine("' === STEP 3: Move past Y edge & probe Y ===");
                    sb.AppendLine("G90 G01 X=" + sx + "#8 F=#5");
                    sb.AppendLine("G91 G01 Y=" + osy + "(#8+10) F=#5");
                    sb.AppendLine("G90 G01 Z=-#7 F=#17");
                    sb.AppendLine(ProbeBlock("Y", dy, hitIsOne, portNum, maxDist));
                    sb.AppendLine("G92 Y=" + osy + "#2");
                    sb.AppendLine("G91 G01 Y=" + osy + "#6 F=#5");
                    sb.AppendLine("G90 G01 Z=#16 F=#17");
                    sb.AppendLine("G90 G01 X0 Y0 F=#5");
                }
                else
                {
                    sb.AppendLine("");
                    sb.AppendLine("G91 G01 Y=" + sy + "#8 F=#5");
                    sb.AppendLine("G90");
                    sb.AppendLine(ProbeBlock("X", dx, hitIsOne, portNum, maxDist));
                    sb.AppendLine("G92 X=" + osx + "#2");
                    sb.AppendLine("G91 G01 X=" + osx + "#6 F=#5");
                    sb.AppendLine("G91 G01 Y=" + osy + "#8 F=#5");
                    sb.AppendLine("G90 G01 X=" + sx + "#8 F=#5");
                    sb.AppendLine(ProbeBlock("Y", dy, hitIsOne, portNum, maxDist));
                    sb.AppendLine("G92 Y=" + osy + "#2");
                    sb.AppendLine("G91 G01 Y=" + osy + "#6 F=#5");
                    sb.AppendLine("G90");
                }
            }
            else if (currentMode.StartsWith("ic_"))
            {
                int dx = (currentMode == "ic_xm_ym" || currentMode == "ic_xm_yp") ? -1 : 1;
                int dy = (currentMode == "ic_xm_ym" || currentMode == "ic_xp_ym") ? -1 : 1;
                string osx = dx > 0 ? "-" : "", osy = dy > 0 ? "-" : "";
                sb.AppendLine(ProbeBlock("X", dx, hitIsOne, portNum, maxDist));
                sb.AppendLine("G92 X=" + osx + "#2");
                sb.AppendLine("G91 G01 X=" + osx + "#6 F=#5");
                sb.AppendLine("G90");
                sb.AppendLine(ProbeBlock("Y", dy, hitIsOne, portNum, maxDist));
                sb.AppendLine("G92 Y=" + osy + "#2");
                sb.AppendLine("G91 G01 Y=" + osy + "#6 F=#5");
                sb.AppendLine("G90");
            }
            else if (currentMode == "in_x" || currentMode == "in_y" || currentMode == "in_xy")
            {
                int passes = (currentMode == "in_xy" && chkDouble.Checked) ? 2 : 1;
                if (currentMode == "in_xy") sb.AppendLine("G92 X0 Y0");
                else if (currentMode == "in_x") sb.AppendLine("G92 X0");
                else sb.AppendLine("G92 Y0");

                for (int p = 1; p <= passes; p++)
                {
                    if (currentMode == "in_x" || currentMode == "in_xy")
                    {
                        sb.AppendLine("' === PASS " + p + ": X ===");
                        sb.AppendLine(ProbeBlock("X", -1, hitIsOne, portNum, maxDist));
                        sb.AppendLine("#20=#SSCURWORKCOOR0");
                        sb.AppendLine("G91 G01 X=#6 F=#5");
                        sb.AppendLine("G90");
                        sb.AppendLine(ProbeBlock("X", 1, hitIsOne, portNum, maxDist));
                        sb.AppendLine("#21=#SSCURWORKCOOR0");
                        sb.AppendLine("G91 G01 X=-#6 F=#5");
                        sb.AppendLine("G90");
                        sb.AppendLine("#22=(#20+#21)/2");
                        sb.AppendLine("G90 G01 X=#22 F=#5");
                        sb.AppendLine("G92 X0");
                    }
                    if (currentMode == "in_y" || currentMode == "in_xy")
                    {
                        sb.AppendLine("' === PASS " + p + ": Y ===");
                        sb.AppendLine(ProbeBlock("Y", -1, hitIsOne, portNum, maxDist));
                        sb.AppendLine("#23=#SSCURWORKCOOR1");
                        sb.AppendLine("G91 G01 Y=#6 F=#5");
                        sb.AppendLine("G90");
                        sb.AppendLine(ProbeBlock("Y", 1, hitIsOne, portNum, maxDist));
                        sb.AppendLine("#24=#SSCURWORKCOOR1");
                        sb.AppendLine("G91 G01 Y=-#6 F=#5");
                        sb.AppendLine("G90");
                        sb.AppendLine("#25=(#23+#24)/2");
                        sb.AppendLine("G90 G01 Y=#25 F=#5");
                        sb.AppendLine("G92 Y0");
                    }
                }
            }
            else if (currentMode == "out_x" || currentMode == "out_y" || currentMode == "out_xy")
            {
                sb.AppendLine("#7=" + Fmt(ParseD(tbZdown, 8.0)) + "   ' Z drop depth below surface/safe height (mm)");
                sb.AppendLine("#12=" + Fmt(ParseD(tbClr, 10.0)) + " ' Side clearance outside part (mm)");
                if (currentMode != "out_y") { sb.AppendLine("#10=" + Fmt(ParseD(tbWx, 40.0)) + " ' Approx width X"); sb.AppendLine("#30=(#10/2)+#12"); }
                if (currentMode != "out_x") { sb.AppendLine("#11=" + Fmt(ParseD(tbWy, 40.0)) + " ' Approx width Y"); sb.AppendLine("#31=(#11/2)+#12"); }
                if (currentMode == "out_xy") sb.AppendLine("G92 X0 Y0");
                else if (currentMode == "out_x") sb.AppendLine("G92 X0");
                else sb.AppendLine("G92 Y0");

                if (zFirst)
                {
                    sb.AppendLine("");
                    sb.AppendLine("' === STEP 0: Find Z=0 on top surface ===");
                    sb.AppendLine(ProbeBlock("Z", -1, hitIsOne, portNum, maxDist));
                    if (!chkNoZero.Checked) sb.AppendLine("G92 Z0");
                    else sb.AppendLine("' Z zeroing disabled (check mode)");
                    sb.AppendLine("G90 G01 Z=#16 F=#17");
                    sb.AppendLine("");
                }

                string zDropCmd = zFirst ? "G90 G01 Z=-#7 F=#17" : "G91 G01 Z=-#7 F=#17";
                string zRiseCmd = zFirst ? "G90 G01 Z=#16 F=#17" : "G91 G01 Z=#7 F=#17";

                int passes = (currentMode == "out_xy" && chkDouble.Checked) ? 2 : 1;
                for (int p = 1; p <= passes; p++)
                {
                    if (currentMode != "out_y")
                    {
                        sb.AppendLine("' === OUTER X (Pass " + p + ") ===");
                        sb.AppendLine("G90 G01 X=-#30 F=#5");
                        sb.AppendLine(zDropCmd);
                        sb.AppendLine("G90");
                        sb.AppendLine(ProbeBlock("X", 1, hitIsOne, portNum, maxDist));
                        sb.AppendLine("#20=#SSCURWORKCOOR0");
                        sb.AppendLine("G91 G01 X=-#6 F=#5");
                        sb.AppendLine(zRiseCmd);
                        sb.AppendLine("G90");
                        sb.AppendLine("G90 G01 X=#30 F=#5");
                        sb.AppendLine(zDropCmd);
                        sb.AppendLine("G90");
                        sb.AppendLine(ProbeBlock("X", -1, hitIsOne, portNum, maxDist));
                        sb.AppendLine("#21=#SSCURWORKCOOR0");
                        sb.AppendLine("G91 G01 X=#6 F=#5");
                        sb.AppendLine(zRiseCmd);
                        sb.AppendLine("G90");
                        sb.AppendLine("#22=(#20+#21)/2");
                        sb.AppendLine("G90 G01 X=#22 F=#5");
                        sb.AppendLine("G92 X0");
                    }
                    if (currentMode != "out_x")
                    {
                        sb.AppendLine("' === OUTER Y (Pass " + p + ") ===");
                        sb.AppendLine("G90 G01 Y=-#31 F=#5");
                        sb.AppendLine(zDropCmd);
                        sb.AppendLine("G90");
                        sb.AppendLine(ProbeBlock("Y", 1, hitIsOne, portNum, maxDist));
                        sb.AppendLine("#23=#SSCURWORKCOOR1");
                        sb.AppendLine("G91 G01 Y=-#6 F=#5");
                        sb.AppendLine(zRiseCmd);
                        sb.AppendLine("G90");
                        sb.AppendLine("G90 G01 Y=#31 F=#5");
                        sb.AppendLine(zDropCmd);
                        sb.AppendLine("G90");
                        sb.AppendLine(ProbeBlock("Y", -1, hitIsOne, portNum, maxDist));
                        sb.AppendLine("#24=#SSCURWORKCOOR1");
                        sb.AppendLine("G91 G01 Y=#6 F=#5");
                        sb.AppendLine(zRiseCmd);
                        sb.AppendLine("G90");
                        sb.AppendLine("#25=(#23+#24)/2");
                        sb.AppendLine("G90 G01 Y=#25 F=#5");
                        sb.AppendLine("G92 Y0");
                    }
                }
            }
            else if (currentMode == "meas_x" || currentMode == "meas_y")
            {
                string ax = (currentMode == "meas_x") ? "X" : "Y";
                sb.AppendLine("' Result: after finish, " + ax + " coordinate on screen = REAL width/diameter (mm)");
                sb.AppendLine(ProbeBlock(ax, -1, hitIsOne, portNum, maxDist));
                sb.AppendLine("G92 " + ax + "=#1+#6");
                sb.AppendLine("G91 G01 " + ax + "=#6 F=#5");
                sb.AppendLine("G90");
                sb.AppendLine(ProbeBlock(ax, 1, hitIsOne, portNum, maxDist));
                sb.AppendLine("G91 G01 " + ax + "=-#6 F=#5");
                sb.AppendLine("G90");
            }
            else if (currentMode == "circ_3pt_yp" || currentMode == "circ_3pt_ym")
            {
                int yDir = (currentMode == "circ_3pt_yp") ? 1 : -1;
                sb.AppendLine("' 3-Point Circle Center: P1(-X), P2(+X), P3(" + (yDir > 0 ? "+Y" : "-Y") + ")");
                sb.AppendLine("G92 X0 Y0");
                sb.AppendLine(ProbeBlock("X", -1, hitIsOne, portNum, maxDist));
                sb.AppendLine("#20=#SSCURWORKCOOR0");
                sb.AppendLine("G90 G01 X0 F=#5");
                sb.AppendLine(ProbeBlock("X", 1, hitIsOne, portNum, maxDist));
                sb.AppendLine("#21=#SSCURWORKCOOR0");
                sb.AppendLine("G90 G01 X0 F=#5");
                sb.AppendLine(ProbeBlock("Y", yDir, hitIsOne, portNum, maxDist));
                sb.AppendLine("#22=#SSCURWORKCOOR1");
                sb.AppendLine("G91 G01 Y=" + (yDir > 0 ? "-#6" : "#6") + " F=#5");
                sb.AppendLine("G90");
                sb.AppendLine("#26=(#20+#21)/2");
                sb.AppendLine("IF(ABS(#22)<0.001) M801 \"|E|PROBE Y DELTA ZERO!\";");
                sb.AppendLine("IF(ABS(#22)<0.001) M00;");
                sb.AppendLine("#27=((#22*#22)+(#20*#21))/(2*#22)");
                sb.AppendLine("G90 G01 X=#26 Y=#27 F=#5");
                sb.AppendLine("G92 X0 Y0");
            }
            else if (currentMode == "align_yp" || currentMode == "align_xp")
            {
                string pAx = (currentMode == "align_yp") ? "Y" : "X";
                string sAx = (currentMode == "align_yp") ? "X" : "Y";
                sb.AppendLine("#9=" + Fmt(ParseD(tbAlignStep, 100.0)) + "  ' Step along edge between point 1 and point 2 (mm)");
                sb.AppendLine("' Result: after finish, " + pAx + " coordinate on screen = PURE SKEW over step #9");
                sb.AppendLine(ProbeBlock(pAx, 1, hitIsOne, portNum, maxDist));
                sb.AppendLine("G92 " + pAx + "=#6");
                sb.AppendLine("G91 G01 " + pAx + "=-#6 F=#5");
                sb.AppendLine("G91 G01 " + sAx + "=#9 F=#5");
                sb.AppendLine("G90");
                sb.AppendLine(ProbeBlock(pAx, 1, hitIsOne, portNum, maxDist));
                sb.AppendLine("G91 G01 " + pAx + "=-#6 F=#5");
                sb.AppendLine("G90");
            }
            else if (currentMode == "align_zx" || currentMode == "align_zy")
            {
                string sAx = (currentMode == "align_zx") ? "X" : "Y";
                sb.AppendLine("#9=" + Fmt(ParseD(tbAlignStep, 100.0)) + "  ' Step along " + sAx + " between point 1 and point 2 (mm)");
                sb.AppendLine("' Result: after finish, Z coordinate on screen = HEIGHT DIFFERENCE over step #9");
                sb.AppendLine("' Point 1");
                sb.AppendLine(ProbeBlock("Z", -1, hitIsOne, portNum, maxDist));
                sb.AppendLine("G92 Z=-#16");
                sb.AppendLine("G91 G01 Z=#16 F=#17");
                sb.AppendLine("' Move along " + sAx + " to Point 2");
                sb.AppendLine("G91 G01 " + sAx + "=#9 F=#5");
                sb.AppendLine("G90");
                sb.AppendLine("' Point 2 (no G92)");
                sb.AppendLine(ProbeBlock("Z", -1, hitIsOne, portNum, maxDist));
                sb.AppendLine("G91 G01 Z=#16 F=#17");
                sb.AppendLine("G90");
            }

            sb.AppendLine("G90");
            sb.AppendLine("M801 \"|M|Probe OK\"");
            sb.AppendLine("M30");
            tbCode.Text = sb.ToString();
        }

        // === DLL BRIDGE & NAMED PIPE ===
        private string SendPipeCmd(string cmd)
        {
            if (cmd == null) return null;
            bool isIdempotent = (cmd == "STATE" || cmd == "PING" || cmd == "ALARM" || cmd == "STOP" || cmd == "SIMOFF" || cmd.StartsWith("FEEDOVR "));
            Encoding reqEnc = cmd.StartsWith("LOAD ") ? Encoding.UTF8 : Encoding.ASCII;
            byte[] outBytes = reqEnc.GetBytes(cmd + "\n");
            if (outBytes.Length > 524200)
                return "ERR PAYLOAD_TOO_LARGE";

            lock (pipeLock)
            {
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    try
                    {
                        if (!WaitNamedPipeA(PIPE_NAME, 250))
                        {
                            Thread.Sleep(35);
                            continue;
                        }
                        // Security invariant: SECURITY_SQOS_PRESENT | SECURITY_IDENTIFICATION (0x00110000) prevents impersonation
                        IntPtr h = CreateFileA(PIPE_NAME, 0xC0000000u, 0, IntPtr.Zero, 3, 0x00110000u, IntPtr.Zero);
                        if (h == INVALID_HANDLE || h == IntPtr.Zero)
                        {
                            Thread.Sleep(35);
                            continue;
                        }
                        try
                        {
                            uint written = 0;
                            if (!WriteFile(h, outBytes, (uint)outBytes.Length, out written, IntPtr.Zero) || written != (uint)outBytes.Length)
                            {
                                Thread.Sleep(35);
                                continue;
                            }

                            byte[] inBuf = new byte[1024];
                            uint bytesRead = 0;
                            if (!ReadFile(h, inBuf, (uint)inBuf.Length, out bytesRead, IntPtr.Zero) || bytesRead == 0)
                            {
                                // Critical safety: never blindly retry non-idempotent commands (RUN/LOAD/SETWORK/PAUSE/RESUME/SIMPULSE)
                                // after WriteFile succeeded — the CNC core may have already executed them.
                                if (!isIdempotent) return null;
                                Thread.Sleep(35);
                                continue;
                            }
                            return Encoding.UTF8.GetString(inBuf, 0, (int)bytesRead).Trim();
                        }
                        finally
                        {
                            CloseHandle(h);
                        }
                    }
                    catch
                    {
                        Thread.Sleep(35);
                    }
                }
                return null;
            }
        }

        private string lastAlarmShown = "";

        private string TranslateNcAlarm(string raw)
        {
            if (raw == null || raw.Length == 0) return "";
            string s = raw;
            if (s.Contains("急停")) s = "Аварийный стоп (E-Stop)!";
            else if (s.Contains("限位") && s.Contains("正")) s = "Сработал (+) концевик! (" + raw + ")";
            else if (s.Contains("限位") && s.Contains("负")) s = "Сработал (-) концевик! (" + raw + ")";
            else if (s.Contains("限位")) s = "Сработал концевик оси! (" + raw + ")";
            else if (s.Contains("伺服")) s = "Авария серводвигателя! (" + raw + ")";
            else if (s.Contains("变频") || s.Contains("主轴")) s = "Авария шпинделя/частотника! (" + raw + ")";
            else if (s.Contains("中断")) s = "Выполнение прервано (" + raw + ")";
            else if (s.Contains("报警")) s = "Авария порта: " + raw;
            return s;
        }

        private void StartBridgePollAsync()
        {
            if (bridgePollBusy) return;
            bridgePollBusy = true;
            bool pollAlarm = (droTickCount % 20 == 0);
            ThreadPool.QueueUserWorkItem(delegate {
                try
                {
                    string resp = stateCmdSupported ? SendPipeCmd("STATE") : SendPipeCmd("PING");
                    if (resp != null && resp.StartsWith("ERR UNKNOWN_CMD"))
                    {
                        stateCmdSupported = false;
                        resp = SendPipeCmd("PING");
                    }
                    string alm = null;
                    if (resp != null && (resp.StartsWith("OK STATE ") || (resp.StartsWith("OK PONG") && resp.Contains("WCS=1") && resp.Contains("SIMIO=1"))))
                    {
                        if (pollAlarm) alm = SendPipeCmd("ALARM");
                    }
                    else if (resp == null)
                    {
                        // Throttle NcStudio process enumeration to every 2.5s while disconnected (not every 240ms).
                        DateTime nowUtc = DateTime.UtcNow;
                        if ((nowUtc - lastNcProcScanUtc).TotalMilliseconds >= 2500.0)
                        {
                            lastNcProcScanUtc = nowUtc;
                            // Auto-inject bridge once per newly discovered NcStudio PID
                            Process[] procs = Process.GetProcessesByName("NcStudio");
                            try
                            {
                                if (procs != null && procs.Length > 0)
                                {
                                    int pid = procs[0].Id;
                                    if (pid != lastAutoInjectedPid)
                                    {
                                        lastAutoInjectedPid = pid;
                                        string dllPath = Path.Combine(appDir, "NcProbeBridge.dll");
                                        if (File.Exists(dllPath) && TryInjectBridgeSilent(pid, dllPath))
                                        {
                                            Thread.Sleep(200);
                                            stateCmdSupported = true;
                                            resp = SendPipeCmd("STATE");
                                        }
                                    }
                                }
                                else
                                {
                                    lastAutoInjectedPid = 0;
                                }
                            }
                            finally
                            {
                                if (procs != null) { for (int i = 0; i < procs.Length; i++) procs[i].Dispose(); }
                            }
                        }
                    }
                    SafeBeginInvoke(delegate { ApplyBridgeStatusResponse(resp, alm); });
                }
                catch { }
                finally { bridgePollBusy = false; }
            });
        }

        private bool TryInjectBridgeSilent(int ncPid, string dllPath)
        {
            IntPtr hProc = IntPtr.Zero, remoteMem = IntPtr.Zero, hThread = IntPtr.Zero;
            bool finished = false;
            try
            {
                hProc = OpenProcess(0x043Au, false, ncPid);
                if (hProc == IntPtr.Zero) return false;
                byte[] pathBytes = Encoding.Unicode.GetBytes(dllPath + "\0");
                remoteMem = VirtualAllocEx(hProc, IntPtr.Zero, (uint)pathBytes.Length, 0x3000u, 0x04u);
                if (remoteMem == IntPtr.Zero) return false;
                uint written = 0;
                if (!WriteProcessMemory(hProc, remoteMem, pathBytes, (uint)pathBytes.Length, out written)) return false;
                IntPtr pLoadLib = GetProcAddress(GetModuleHandleA("kernel32.dll"), "LoadLibraryW");
                if (pLoadLib == IntPtr.Zero) return false;
                uint tid = 0;
                hThread = CreateRemoteThread(hProc, IntPtr.Zero, 0, pLoadLib, remoteMem, 0, out tid);
                if (hThread == IntPtr.Zero) return false;
                finished = (WaitForSingleObject(hThread, 2500) == 0);
                return finished;
            }
            catch { return false; }
            finally
            {
                if (hThread != IntPtr.Zero) CloseHandle(hThread);
                if (finished && remoteMem != IntPtr.Zero && hProc != IntPtr.Zero) VirtualFreeEx(hProc, remoteMem, 0, 0x8000u);
                if (hProc != IntPtr.Zero) CloseHandle(hProc);
            }
        }

        private bool ParseKernelState(string resp)
        {
            if (resp == null || !resp.StartsWith("OK STATE ")) return false;
            string[] parts = resp.Substring(9).Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            bool idle = true, simu = false, simVer = false;
            int wcs = 0;
            double wx = 0, wy = 0, wz = 0, mx = 0, my = 0, mz = 0, feed = 0;
            ulong inRaw = 0, pol = 0, outMask = 0;
            for (int i = 0; i < parts.Length; i++)
            {
                int eq = parts[i].IndexOf('=');
                if (eq <= 0) continue;
                string k = parts[i].Substring(0, eq), v = parts[i].Substring(eq + 1);
                if (k == "IDLE") idle = (v == "1");
                else if (k == "SIMU") simu = (v == "1");
                else if (k == "SIMVER") simVer = (v == "1");
                else if (k == "WCS") int.TryParse(v, out wcs);
                else if (k == "WX") { double pv; if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out pv) && !double.IsNaN(pv) && !double.IsInfinity(pv)) wx = pv; }
                else if (k == "WY") { double pv; if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out pv) && !double.IsNaN(pv) && !double.IsInfinity(pv)) wy = pv; }
                else if (k == "WZ") { double pv; if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out pv) && !double.IsNaN(pv) && !double.IsInfinity(pv)) wz = pv; }
                else if (k == "MX") { double pv; if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out pv) && !double.IsNaN(pv) && !double.IsInfinity(pv)) mx = pv; }
                else if (k == "MY") { double pv; if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out pv) && !double.IsNaN(pv) && !double.IsInfinity(pv)) my = pv; }
                else if (k == "MZ") { double pv; if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out pv) && !double.IsNaN(pv) && !double.IsInfinity(pv)) mz = pv; }
                else if (k == "FEED") { double pv; if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out pv) && !double.IsNaN(pv) && !double.IsInfinity(pv)) feed = pv; }
                else if (k == "INRAW") ulong.TryParse(v, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out inRaw);
                else if (k == "POL") ulong.TryParse(v, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out pol);
                else if (k == "OUT") ulong.TryParse(v, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out outMask);
            }
            lock (stateLock)
            {
                kIdle = idle; kSimu = simu; kSimVer = simVer; kWcs = wcs;
                kWx = wx; kWy = wy; kWz = wz; kMx = mx; kMy = my; kMz = mz; kFeed = feed;
                kInRaw = inRaw; kPol = pol; kOutMask = outMask;
                hasKernelState = true;
                lastKernelStateUtc = DateTime.UtcNow;
            }
            return true;
        }

        private void RefreshBridgeStatusQuiet()
        {
            StartBridgePollAsync();
        }

        private void ApplyBridgeStatusResponse(string resp, string alm)
        {
            bool isState = ParseKernelState(resp);
            if (isState || (resp != null && resp.StartsWith("OK PONG")))
            {
                bool idle = isState ? kIdle : resp.Contains("IDLE=1");
                bool hasSim = isState ? true : resp.Contains("SIMIO=1");
                bool isSimu = isState ? (kSimu || kSimVer) : (resp.Contains("SIMU=1") || resp.Contains("SIMVER=1"));
                bool hasHook = (!isState && resp.Contains("HOOK=1"));
                string newPill = "● DLL: " + (idle ? "Своб." : "Занят") + (isSimu ? " SIM" : "") + (hasHook ? " H" : "");
                if (btnBridgePill.Text != newPill) btnBridgePill.Text = newPill;

                if (isState && btnProbeLed != null)
                {
                    int p = ParsePort();
                    bool hitIsOne = (cbPol.SelectedIndex == 0);
                    int logicBit = (int)(((kInRaw ^ kPol) >> p) & 1UL);
                    bool triggered = (logicBit == (hitIsOne ? 1 : 0));
                    string ledTxt = triggered ? "● ЩУП: КАСАНИЕ!" : "● ЩУП: СВОБ.";
                    if (btnProbeLed.Text != ledTxt) btnProbeLed.Text = ledTxt;
                    btnProbeLed.BackColor = triggered ? Color.FromArgb(180, 38, 38) : Color.FromArgb(20, 46, 32);
                    btnProbeLed.ForeColor = triggered ? Color.White : Color.FromArgb(74, 222, 128);
                    btnProbeLed.FlatAppearance.BorderColor = triggered ? Color.FromArgb(255, 110, 110) : Color.FromArgb(46, 134, 72);

                    if (lblWcsBadge != null)
                    {
                        string wcsTxt = "G" + (54 + Math.Max(0, Math.Min(5, kWcs)));
                        if (lblWcsBadge.Text != wcsTxt) lblWcsBadge.Text = wcsTxt;
                    }
                    if (lblSpindleLed != null)
                    {
                        bool spOn = ((kOutMask & (1UL << 24)) != 0UL);
                        string spTxt = spOn ? "● S: ВКЛ!" : "S: ВЫКЛ";
                        if (lblSpindleLed.Text != spTxt) lblSpindleLed.Text = spTxt;
                        lblSpindleLed.ForeColor = spOn ? Color.FromArgb(255, 209, 102) : Color.FromArgb(145, 158, 178);
                        lblSpindleLed.BackColor = spOn ? Color.FromArgb(92, 52, 14) : Color.FromArgb(24, 29, 38);
                    }
                    if (lblFeedLive != null)
                    {
                        string fTxt = string.Format(CultureInfo.InvariantCulture, "F {0:0}", kFeed);
                        if (lblFeedLive.Text != fTxt) lblFeedLive.Text = fTxt;
                    }
                }

                if (activeAction != ActiveAction.None && idle)
                {
                    double elapsedMs = (DateTime.UtcNow - actionStartedAt).TotalMilliseconds;
                    if (activeAction == ActiveAction.Probe && elapsedMs >= 800)
                    {
                        activeAction = ActiveAction.None;
                        string doneText = "● Готово: поиск 3D-щупа завершён";
                        string sizeText = "";
                        if (runHasBounds && (runModeSnap == "in_x" || runModeSnap == "in_y" || runModeSnap == "in_xy"))
                        {
                            double dBall = GetBallDiameter();
                            double spanX = Math.Max(0.0, (runMaxX - runMinX) + dBall);
                            double spanY = Math.Max(0.0, (runMaxY - runMinY) + dBall);
                            if (runModeSnap == "in_x")
                            {
                                sizeText = string.Format(CultureInfo.InvariantCulture, "X={0:0.000}", spanX);
                                doneText = string.Format(CultureInfo.InvariantCulture, "● Готово (X0): размер X = {0:0.000} мм (с шариком D={1:0.0})", spanX, dBall);
                            }
                            else if (runModeSnap == "in_y")
                            {
                                sizeText = string.Format(CultureInfo.InvariantCulture, "Y={0:0.000}", spanY);
                                doneText = string.Format(CultureInfo.InvariantCulture, "● Готово (Y0): размер Y = {0:0.000} мм (с шариком D={1:0.0})", spanY, dBall);
                            }
                            else
                            {
                                sizeText = string.Format(CultureInfo.InvariantCulture, "{0:0.000}×{1:0.000}", spanX, spanY);
                                doneText = string.Format(CultureInfo.InvariantCulture, "● Готово (центр X0 Y0): X = {0:0.000} мм, Y = {1:0.000} мм", spanX, spanY);
                            }
                        }
                        string actLabel = "Щуп: " + (string.IsNullOrEmpty(runModeSnap) ? "поиск" : runModeSnap);
                        double rWx, rWy, rWz, rMx, rMy, rMz;
                        lock (stateLock)
                        {
                            rWx = kWx; rWy = kWy; rWz = kWz;
                            rMx = kMx; rMy = kMy; rMz = kMz;
                        }
                        if (runModeSnap == "align_yp" || runModeSnap == "align_xp")
                        {
                            double rawStep = ParseD(tbAlignStep, 100.0);
                            double stepL = (Math.Abs(rawStep) < 1.0) ? (rawStep < 0.0 ? -1.0 : 1.0) : rawStep;
                            double skewVal = (runModeSnap == "align_yp") ? rWy : rWx;
                            double angleDeg = (runModeSnap == "align_yp")
                                ? MillForm.ComputeEdgeAngleDeg(0, 0, 0, stepL, skewVal)
                                : MillForm.ComputeEdgeAngleDeg(2, 0, 0, skewVal, stepL);
                            if (!double.IsNaN(angleDeg) && !double.IsInfinity(angleDeg) && Math.Abs(angleDeg) <= 45.0)
                            {
                                sizeText = string.Format(CultureInfo.InvariantCulture, "∠={0:+0.000;-0.000;0.000}°", angleDeg);
                                doneText = string.Format(CultureInfo.InvariantCulture,
                                    "● Готово: перекос = {0:+0.000;-0.000;0.000} мм → ∠ = {1:+0.000;-0.000;0.000}° (передано во Фрезеровку)",
                                    skewVal, angleDeg);
                                if (workspaceForm != null && !workspaceForm.IsDisposed)
                                    workspaceForm.ApplyProbedPartAngle(angleDeg, Math.Abs(angleDeg) > 0.02);
                                else if (millForm != null && !millForm.IsDisposed)
                                    millForm.ApplyProbedPartAngle(angleDeg, Math.Abs(angleDeg) > 0.02);
                                else
                                {
                                    savedMillIni["mill_part_angle"] = angleDeg.ToString("0.000", CultureInfo.InvariantCulture);
                                    savedMillIni["mill_apply_angle"] = (Math.Abs(angleDeg) > 0.02) ? "1" : "0";
                                }
                            }
                        }
                        RecordProbeHistory(actLabel, rWx, rWy, rWz, rMx, rMy, rMz, sizeText);
                        lblStatus.Text = doneText;
                        SetLiveActivity(doneText, Color.FromArgb(126, 231, 135));
                    }
                    else if (activeAction == ActiveAction.QuickMove && elapsedMs >= 600)
                    {
                        activeAction = ActiveAction.None;
                        SetLiveActivity("● Переезд в X0 Y0 завершён", Color.FromArgb(126, 231, 135));
                    }
                    else if (activeAction == ActiveAction.Mill && elapsedMs >= 600)
                    {
                        activeAction = ActiveAction.None;
                        SetLiveActivity("● Фрезеровка завершена", Color.FromArgb(126, 231, 135));
                    }
                }
                btnBridgePill.ForeColor = Color.FromArgb(74, 222, 128);
                btnBridgePill.BackColor = Color.FromArgb(20, 46, 32);
                btnBridgePill.FlatAppearance.BorderColor = Color.FromArgb(46, 134, 72);
                if (!hasSim && lblSimState != null)
                {
                    lblSimState.Text = "Перезапустите NcStudio (старая DLL)";
                    lblSimState.ForeColor = Color.FromArgb(255, 160, 120);
                }
                else if (alm != null && alm.StartsWith("OK ALARM "))
                {
                    string msg = TranslateNcAlarm(alm.Substring(9).Trim());
                    if (msg != lastAlarmShown && lblSimState != null)
                    {
                        lastAlarmShown = msg;
                        lblSimState.Text = "АВАРИЯ: " + msg;
                        lblSimState.ForeColor = Color.FromArgb(255, 105, 105);
                        if (!simBar.Visible)
                        {
                            simBar.Visible = true;
                            btnSimBarToggle.BackColor = Color.FromArgb(180, 42, 42);
                        }
                    }
                }
                else if (alm != null && alm.StartsWith("OK NONE") && lastAlarmShown.Length > 0)
                {
                    lastAlarmShown = "";
                    if (lblSimState != null)
                    {
                        lblSimState.Text = "Аварий нет (DLL подключена)";
                        lblSimState.ForeColor = Color.FromArgb(74, 222, 128);
                    }
                }
            }
            else
            {
                lock (stateLock) { hasKernelState = false; }
                if (btnBridgePill.Text != "○ Подкл. DLL") btnBridgePill.Text = "○ Подкл. DLL";
                btnBridgePill.ForeColor = Color.FromArgb(200, 212, 232);
                btnBridgePill.BackColor = Color.FromArgb(36, 44, 58);
                btnBridgePill.FlatAppearance.BorderColor = Color.FromArgb(52, 64, 86);
                if (btnProbeLed != null)
                {
                    if (btnProbeLed.Text != "○ ЩУП: ---") btnProbeLed.Text = "○ ЩУП: ---";
                    btnProbeLed.BackColor = Color.FromArgb(30, 36, 48);
                    btnProbeLed.ForeColor = Color.FromArgb(160, 175, 198);
                    btnProbeLed.FlatAppearance.BorderColor = Color.FromArgb(52, 64, 86);
                }
                if (lblSpindleLed != null)
                {
                    lblSpindleLed.Text = "S: ВЫКЛ";
                    lblSpindleLed.ForeColor = Color.FromArgb(145, 158, 178);
                    lblSpindleLed.BackColor = Color.FromArgb(24, 29, 38);
                }
                if (lblFeedLive != null) lblFeedLive.Text = "F 0";
            }
        }

        public bool ZeroCurrentAxis(int axisMask, out string err)
        {
            err = "";
            string ping = SendPipeCmd("PING");
            if (ping == null || !ping.StartsWith("OK PONG"))
            {
                err = "DLL-мост не подключен (запустите NcStudio и нажмите «Подкл. DLL»)!";
                return false;
            }
            if (!ping.Contains("WCS=1"))
            {
                err = "Перезапустите NcStudio, чтобы подгрузить новую NcProbeBridge.dll!";
                return false;
            }
            string cmd = string.Format(CultureInfo.InvariantCulture, "SETWORK {0} 0.0000 0.0000 0.0000", axisMask);
            string resp = SendPipeCmd(cmd);
            if (resp != null && resp.StartsWith("OK SETWORK"))
            {
                string st = SendPipeCmd("STATE");
                if (st != null && st.StartsWith("OK STATE "))
                    ParseKernelState(st);
                string axisLbl = (axisMask == 7) ? "XYZ" : (axisMask == 3) ? "XY" : (axisMask == 1) ? "X" : (axisMask == 2) ? "Y" : (axisMask == 4) ? "Z" : ("M" + axisMask);
                double rWx, rWy, rWz, rMx, rMy, rMz;
                lock (stateLock)
                {
                    rWx = kWx; rWy = kWy; rWz = kWz;
                    rMx = kMx; rMy = kMy; rMz = kMz;
                }
                RecordProbeHistory("Обнуление " + axisLbl, rWx, rWy, rWz, rMx, rMy, rMz, "");
                if (this.InvokeRequired)
                    SafeBeginInvoke(delegate { UpdateDroDisplay(); });
                else
                    UpdateDroDisplay();
                return true;
            }
            if (resp != null && resp.Contains("BUSY"))
                err = "Станок сейчас выполняет движение (BUSY). Дождитесь остановки перед обнулением оси!";
            else
                err = "Ошибка SETWORK: " + (resp ?? "нет ответа от DLL");
            return false;
        }

        public void RecordProbeHistory(string action, double wx, double wy, double wz, double mx, double my, double mz, string measuredSize)
        {
            ProbeHistoryEntry entry = new ProbeHistoryEntry();
            entry.Timestamp = DateTime.Now;
            entry.Action = action ?? "";
            entry.WX = wx; entry.WY = wy; entry.WZ = wz;
            entry.MX = mx; entry.MY = my; entry.MZ = mz;
            entry.MeasuredSize = measuredSize ?? "";
            lock (probeHistory)
            {
                if (probeHistory.Count > 0)
                {
                    ProbeHistoryEntry prev = probeHistory[0];
                    entry.DX = mx - prev.MX;
                    entry.DY = my - prev.MY;
                    entry.DZ = mz - prev.MZ;
                    entry.HasDelta = true;
                }
                probeHistory.Insert(0, entry);
                if (probeHistory.Count > 20) probeHistory.RemoveRange(20, probeHistory.Count - 20);
            }
            if (btnHistory != null)
            {
                int cnt;
                lock (probeHistory) cnt = probeHistory.Count;
                string txt = "Журнал (" + cnt + ")";
                if (this.InvokeRequired)
                    SafeBeginInvoke(delegate { if (btnHistory != null) btnHistory.Text = txt; });
                else
                    btnHistory.Text = txt;
            }
        }

        private void ShowProbeHistoryDialog()
        {
            Form dlg = new Form();
            dlg.Text = "Журнал замеров и смещений (до 20 записей)";
            dlg.Size = new Size(860, 420);
            dlg.MinimumSize = new Size(680, 300);
            dlg.StartPosition = FormStartPosition.CenterParent;
            dlg.BackColor = Color.FromArgb(20, 24, 32);
            dlg.ForeColor = Color.FromArgb(228, 236, 248);
            dlg.Font = new Font("Segoe UI", 8.6F);

            ListView lv = new ListView();
            lv.Dock = DockStyle.Fill;
            lv.View = View.Details;
            lv.FullRowSelect = true;
            lv.GridLines = true;
            lv.BackColor = Color.FromArgb(16, 19, 25);
            lv.ForeColor = Color.FromArgb(220, 230, 242);
            lv.Font = new Font("Consolas", 8.6F);
            lv.OwnerDraw = true;
            lv.DrawColumnHeader += delegate(object s, DrawListViewColumnHeaderEventArgs de) {
                using (Brush bg = new SolidBrush(Color.FromArgb(38, 45, 58)))
                using (Pen border = new Pen(Color.FromArgb(62, 72, 92)))
                using (Font fh = new Font("Segoe UI", 8.2F, FontStyle.Bold))
                {
                    de.Graphics.FillRectangle(bg, de.Bounds);
                    de.Graphics.DrawLine(border, de.Bounds.Right - 1, de.Bounds.Top + 2, de.Bounds.Right - 1, de.Bounds.Bottom - 3);
                    de.Graphics.DrawLine(border, de.Bounds.Left, de.Bounds.Bottom - 1, de.Bounds.Right, de.Bounds.Bottom - 1);
                    Rectangle tr = new Rectangle(de.Bounds.X + 4, de.Bounds.Y, Math.Max(0, de.Bounds.Width - 6), de.Bounds.Height);
                    TextRenderer.DrawText(de.Graphics, de.Header.Text, fh, tr, Color.FromArgb(215, 226, 242),
                        TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
                }
            };
            lv.DrawItem += delegate(object s, DrawListViewItemEventArgs de) { de.DrawDefault = false; };
            lv.DrawSubItem += delegate(object s, DrawListViewSubItemEventArgs de) {
                bool sel = de.Item.Selected;
                Color bgCol = sel ? Color.FromArgb(37, 77, 126) : ((de.ItemIndex % 2 == 0) ? Color.FromArgb(16, 19, 25) : Color.FromArgb(22, 26, 34));
                Color fgCol = sel ? Color.White : Color.FromArgb(220, 230, 242);
                using (Brush bg = new SolidBrush(bgCol))
                using (Pen grid = new Pen(Color.FromArgb(36, 42, 56)))
                {
                    de.Graphics.FillRectangle(bg, de.Bounds);
                    de.Graphics.DrawLine(grid, de.Bounds.Right - 1, de.Bounds.Top, de.Bounds.Right - 1, de.Bounds.Bottom);
                    de.Graphics.DrawLine(grid, de.Bounds.Left, de.Bounds.Bottom - 1, de.Bounds.Right, de.Bounds.Bottom - 1);
                }
                Rectangle tr = new Rectangle(de.Bounds.X + 4, de.Bounds.Y, Math.Max(0, de.Bounds.Width - 6), de.Bounds.Height);
                TextRenderer.DrawText(de.Graphics, de.SubItem.Text, lv.Font, tr, fgCol,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            lv.Columns.Add("Время", 74);
            lv.Columns.Add("Режим", 148);
            lv.Columns.Add("X", 80);
            lv.Columns.Add("Y", 80);
            lv.Columns.Add("Z", 80);
            lv.Columns.Add("ΔX", 78);
            lv.Columns.Add("ΔY", 78);
            lv.Columns.Add("ΔZ", 78);
            lv.Columns.Add("Размер", 120);

            Action fillHistory = delegate {
                lv.BeginUpdate();
                lv.Items.Clear();
                lock (probeHistory)
                {
                    for (int i = 0; i < probeHistory.Count; i++)
                    {
                        ProbeHistoryEntry e = probeHistory[i];
                        ListViewItem it = new ListViewItem(e.Timestamp.ToString("HH:mm:ss"));
                        it.SubItems.Add(e.Action);
                        it.SubItems.Add(e.WX.ToString("0.000", CultureInfo.InvariantCulture));
                        it.SubItems.Add(e.WY.ToString("0.000", CultureInfo.InvariantCulture));
                        it.SubItems.Add(e.WZ.ToString("0.000", CultureInfo.InvariantCulture));
                        it.SubItems.Add(e.HasDelta ? e.DX.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture) : "—");
                        it.SubItems.Add(e.HasDelta ? e.DY.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture) : "—");
                        it.SubItems.Add(e.HasDelta ? e.DZ.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture) : "—");
                        it.SubItems.Add(e.MeasuredSize);
                        lv.Items.Add(it);
                    }
                }
                lv.EndUpdate();
            };

            Action fitLast = delegate {
                if (lv.Columns.Count == 0) return;
                int used = 0;
                for (int i = 0; i < lv.Columns.Count - 1; i++) used += lv.Columns[i].Width;
                int rem = lv.ClientSize.Width - used - 4;
                lv.Columns[lv.Columns.Count - 1].Width = Math.Max(90, rem);
            };
            lv.SizeChanged += delegate { fitLast(); };

            Panel pnlBot = new Panel();
            pnlBot.Dock = DockStyle.Bottom;
            pnlBot.Height = 42;
            pnlBot.BackColor = Color.FromArgb(26, 31, 42);
            pnlBot.Padding = new Padding(8, 6, 8, 6);

            Button btnCopy = new Button();
            btnCopy.Text = "Копировать";
            btnCopy.Size = new Size(106, 28);
            btnCopy.Location = new Point(8, 7);
            btnCopy.BackColor = Color.FromArgb(36, 72, 118);
            btnCopy.ForeColor = Color.White;
            btnCopy.FlatStyle = FlatStyle.Flat;
            btnCopy.Font = new Font("Segoe UI", 8.4F, FontStyle.Bold);
            btnCopy.Click += delegate {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("Время\tРежим\tX\tY\tZ\tΔX\tΔY\tΔZ\tРазмер");
                for (int i = 0; i < lv.Items.Count; i++)
                {
                    ListViewItem it = lv.Items[i];
                    for (int c = 0; c < it.SubItems.Count; c++)
                    {
                        if (c > 0) sb.Append('\t');
                        sb.Append(it.SubItems[c].Text);
                    }
                    sb.AppendLine();
                }
                try { Clipboard.SetText(sb.ToString()); } catch { }
            };

            Button btnClear = new Button();
            btnClear.Text = "Очистить";
            btnClear.Size = new Size(96, 28);
            btnClear.Location = new Point(122, 7);
            btnClear.BackColor = Color.FromArgb(118, 42, 46);
            btnClear.ForeColor = Color.White;
            btnClear.FlatStyle = FlatStyle.Flat;
            btnClear.Font = new Font("Segoe UI", 8.4F, FontStyle.Bold);
            btnClear.Click += delegate {
                lock (probeHistory) probeHistory.Clear();
                if (btnHistory != null) btnHistory.Text = "Журнал (0)";
                fillHistory();
            };

            pnlBot.Controls.AddRange(new Control[] { btnCopy, btnClear });
            dlg.Controls.Add(lv);
            dlg.Controls.Add(pnlBot);
            fillHistory();
            dlg.Shown += delegate { fitLast(); };
            dlg.ShowDialog(this);
        }

        public bool SetWorkZeroAt(int axisMask, double originX, double originY, double originZ, out string err)
        {
            err = "";
            string ping = SendPipeCmd("PING");
            if (ping == null || !ping.StartsWith("OK PONG"))
            {
                err = "DLL-мост не подключен!";
                return false;
            }
            if (!ping.Contains("WCS=1"))
            {
                err = "Перезапустите NcStudio, чтобы подгрузить новую NcProbeBridge.dll!";
                return false;
            }
            string stBefore = SendPipeCmd("STATE");
            if (stBefore != null && stBefore.StartsWith("OK STATE "))
                ParseKernelState(stBefore);
            double wx, wy, wz;
            if (!TryReadWorkCoords(out wx, out wy, out wz))
            {
                err = "Не удалось прочитать текущие координаты из NcStudio!";
                return false;
            }
            double nx = wx - originX;
            double ny = wy - originY;
            double nz = wz - originZ;
            string cmd = string.Format(CultureInfo.InvariantCulture,
                "SETWORK {0} {1:0.0000} {2:0.0000} {3:0.0000}", axisMask, nx, ny, nz);
            string resp = SendPipeCmd(cmd);
            if (resp != null && resp.StartsWith("OK SETWORK"))
            {
                string stAfter = SendPipeCmd("STATE");
                if (stAfter != null && stAfter.StartsWith("OK STATE "))
                    ParseKernelState(stAfter);
                string axisLbl = (axisMask == 7) ? "XYZ" : (axisMask == 3) ? "XY" : (axisMask == 1) ? "X" : (axisMask == 2) ? "Y" : (axisMask == 4) ? "Z" : ("M" + axisMask);
                double rWx, rWy, rWz, rMx, rMy, rMz;
                lock (stateLock)
                {
                    rWx = kWx; rWy = kWy; rWz = kWz;
                    rMx = kMx; rMy = kMy; rMz = kMz;
                }
                RecordProbeHistory("Ноль " + axisLbl + " (смещ.)", rWx, rWy, rWz, rMx, rMy, rMz,
                    string.Format(CultureInfo.InvariantCulture, "O({0:0.##},{1:0.##},{2:0.##})", originX, originY, originZ));
                if (this.InvokeRequired)
                    SafeBeginInvoke(delegate { UpdateDroDisplay(); });
                else
                    UpdateDroDisplay();
                return true;
            }
            if (resp != null && resp.Contains("BUSY"))
                err = "Станок сейчас выполняет движение (BUSY). Дождитесь остановки перед сменой координат!";
            else
                err = "Ошибка SETWORK: " + (resp ?? "нет ответа");
            return false;
        }

        public int GetProbePort() { return ParsePort(); }
        public int GetHitLogicValue() { return (cbPol.SelectedIndex == 0) ? 1 : 0; }

        private bool CheckSimBridgeReady(out string errMsg)
        {
            errMsg = "";
            string ping = SendPipeCmd("PING");
            if (ping == null || !ping.StartsWith("OK PONG"))
            {
                errMsg = "DLL-мост не подключен (нажмите «○ Подкл. DLL»)";
                return false;
            }
            if (!ping.Contains("SIMIO=1"))
            {
                errMsg = "Перезапустите NcStudio, чтобы загрузить новую NcProbeBridge.dll!";
                return false;
            }
            return true;
        }

        public void TriggerDemoPulse(int count)
        {
            string err;
            if (!CheckSimBridgeReady(out err))
            {
                lblSimState.Text = err;
                lblSimState.ForeColor = Color.FromArgb(255, 140, 140);
                MessageBox.Show(err, "Демо-датчик", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            int port = ParsePort();
            int hit = GetHitLogicValue();
            int gap = GetAutoSimGapMs(false);
            string resp = SendPipeCmd("SIMPULSE " + port + " " + hit + " 300 " + count + " " + gap);
            if (resp != null && resp.StartsWith("OK"))
            {
                lblSimState.Text = (count == 2)
                    ? ("Порт " + port + ": 2-ступ. импульс (Hit=" + hit + ")")
                    : ("Порт " + port + ": импульс 300 мс (Hit=" + hit + ")");
                lblSimState.ForeColor = Color.FromArgb(255, 215, 110);
            }
            else
            {
                lblSimState.Text = "Ошибка: " + (resp ?? "нет ответа");
                lblSimState.ForeColor = Color.FromArgb(255, 120, 120);
            }
        }

        public void SetDemoSensorHold(bool hit)
        {
            string ping = SendPipeCmd("PING");
            if (ping == null || !ping.Contains("SIMIO=1"))
            {
                if (hit)
                {
                    lblSimState.Text = "Нужен DLL-мост v2.1 (перезапустите NcStudio)";
                    lblSimState.ForeColor = Color.FromArgb(255, 140, 140);
                }
                return;
            }
            int port = ParsePort();
            int hitVal = GetHitLogicValue();
            int val = hit ? hitVal : (hitVal == 1 ? 0 : 1);
            SendPipeCmd("SIMIO " + port + " " + val);
            lblSimState.Text = "Порт " + port + " = " + val + (hit ? " (КАСАНИЕ!)" : " (отпущен)");
            lblSimState.ForeColor = hit ? Color.FromArgb(255, 110, 110) : Color.FromArgb(126, 231, 135);
        }

        private void ToggleDemoSensor()
        {
            string err;
            if (!CheckSimBridgeReady(out err))
            {
                lblSimState.Text = err;
                MessageBox.Show(err, "Демо-датчик", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            simToggleActive = !simToggleActive;
            int port = ParsePort();
            int hitVal = GetHitLogicValue();
            int val = simToggleActive ? hitVal : (hitVal == 1 ? 0 : 1);
            SendPipeCmd("SIMIO " + port + " " + val);
            btnSimToggle.Text = simToggleActive ? "Залип: КАСАНИЕ!" : "Залип: ВЫКЛ";
            btnSimToggle.BackColor = simToggleActive ? Color.FromArgb(175, 42, 42) : Color.FromArgb(52, 60, 76);
            lblSimState.Text = "Порт " + port + " = " + val + (simToggleActive ? " (ЗАЛИП КАСАНИЕ)" : " (отпущен)");
            lblSimState.ForeColor = simToggleActive ? Color.FromArgb(255, 110, 110) : Color.FromArgb(126, 231, 135);
        }

        public void ResetDemoSensor()
        {
            simToggleActive = false;
            btnSimToggle.Text = "Залип: ВЫКЛ";
            btnSimToggle.BackColor = Color.FromArgb(52, 60, 76);
            string resp = SendPipeCmd("SIMRESET");
            if (resp != null && resp.StartsWith("OK"))
            {
                lblSimState.Text = "Входы сброшены к полярности";
                lblSimState.ForeColor = Color.FromArgb(126, 231, 135);
            }
            else
            {
                lblSimState.Text = "Сброс: нет ответа DLL-моста";
                lblSimState.ForeColor = Color.FromArgb(255, 160, 120);
            }
        }

        public bool IsAutoSimTouchEnabled()
        {
            return chkAutoSimTouch != null && chkAutoSimTouch.Checked;
        }

        private void BtnBridgeConnect_Click(object sender, EventArgs e)
        {
            string ping = SendPipeCmd("PING");
            if (ping != null && ping.StartsWith("OK PONG"))
            {
                RefreshBridgeStatusQuiet();
                MessageBox.Show("DLL-мост уже подключен!\r\nОтвет: " + ping, "DLL-мост", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string dllPath = Path.Combine(appDir, "NcProbeBridge.dll");
            if (!File.Exists(dllPath))
            {
                MessageBox.Show("Файл NcProbeBridge.dll не найден рядом с программой:\r\n" + dllPath, "DLL-мост", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            Process[] procs = Process.GetProcessesByName("NcStudio");
            if (procs == null || procs.Length == 0)
            {
                MessageBox.Show("Сначала запустите NcStudio, затем нажмите «○ Подкл. DLL».", "NcStudio не найдена", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            int ncPid = procs[0].Id;
            for (int pi = 0; pi < procs.Length; pi++) procs[pi].Dispose();

            IntPtr hProc = IntPtr.Zero;
            IntPtr remoteMem = IntPtr.Zero;
            IntPtr hThread = IntPtr.Zero;
            bool threadFinished = false;
            try
            {
                hProc = OpenProcess(0x043Au, false, ncPid);
                if (hProc == IntPtr.Zero)
                {
                    MessageBox.Show("Не удалось открыть процесс NcStudio (WinError=" + Marshal.GetLastWin32Error() + ").\r\nНа Windows 7 с ограничениями прав используйте кнопку «Открыть в NcStudio».", "Нет доступа", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                byte[] pathBytes = Encoding.Unicode.GetBytes(dllPath + "\0");
                remoteMem = VirtualAllocEx(hProc, IntPtr.Zero, (uint)pathBytes.Length, 0x3000u, 0x04u);
                if (remoteMem == IntPtr.Zero)
                    throw new Exception("VirtualAllocEx failed: " + Marshal.GetLastWin32Error());

                uint written = 0;
                if (!WriteProcessMemory(hProc, remoteMem, pathBytes, (uint)pathBytes.Length, out written))
                    throw new Exception("WriteProcessMemory failed: " + Marshal.GetLastWin32Error());

                IntPtr hK32 = GetModuleHandleA("kernel32.dll");
                IntPtr pLoadLib = GetProcAddress(hK32, "LoadLibraryW");
                if (pLoadLib == IntPtr.Zero) throw new Exception("GetProcAddress(LoadLibraryW) failed");

                uint tid = 0;
                hThread = CreateRemoteThread(hProc, IntPtr.Zero, 0, pLoadLib, remoteMem, 0, out tid);
                if (hThread == IntPtr.Zero)
                    throw new Exception("CreateRemoteThread failed: " + Marshal.GetLastWin32Error());

                uint waitRc = WaitForSingleObject(hThread, 3000);
                threadFinished = (waitRc == 0);
                Thread.Sleep(250);
                string afterPing = SendPipeCmd("PING");
                ApplyBridgeStatusResponse(afterPing, null);
                if (afterPing != null && afterPing.StartsWith("OK PONG"))
                    lblStatus.Text = "DLL-мост подключен!";
                else
                    MessageBox.Show("DLL загружена, но канал не ответил. Проверьте разрядность (должна быть x86) и права.", "DLL-мост", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось подключить DLL-мост:\r\n" + ex.Message, "DLL-мост", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                if (hThread != IntPtr.Zero) CloseHandle(hThread);
                if (threadFinished && remoteMem != IntPtr.Zero && hProc != IntPtr.Zero) VirtualFreeEx(hProc, remoteMem, 0, 0x8000u);
                if (hProc != IntPtr.Zero) CloseHandle(hProc);
            }
        }

        public string ExplainRunError(string resp)
        {
            if (resp == null || resp.Length == 0) return "нет связи с DLL-мостом";
            if (resp.Contains("ERR BUSY"))
            {
                if (resp.Contains("PARSE=0")) return "парсер G-кода ещё занят (повторите через секунду)";
                return "станок занят или на паузе (проверьте/Reset в NcStudio)";
            }
            if (resp.Contains("RUN_FAIL (0)"))
            {
                if (resp.Contains("PARSE=0")) return "парсер G-кода NcStudio занят";
                if (resp.Contains("MS=03")) return "запрещённый режим NcStudio (выключите Симуляцию/Home)";
                return "NcStudio отклонила старт (нажмите Reset / выйдите из паузы/Симуляции) [" + resp + "]";
            }
            return resp;
        }

        public void SetLiveActivity(string text, Color color)
        {
            if (lblLiveActivity == null || lblLiveActivity.IsDisposed) return;
            if (this.InvokeRequired)
            {
                try
                {
                    this.BeginInvoke((MethodInvoker)delegate {
                        lblLiveActivity.Text = text;
                        lblLiveActivity.ForeColor = color;
                    });
                }
                catch { }
            }
            else
            {
                lblLiveActivity.Text = text;
                lblLiveActivity.ForeColor = color;
            }
        }

        private bool RunGCodeViaBridge(string gcode, string confirmTitle, string confirmPrompt, MessageBoxIcon confirmIcon,
            string liveStartMsg, string liveErrPrefix, ActiveAction actionType, Action onTooLargeFallback, Action onSuccessBeforeStatus, out string statusOut)
        {
            statusOut = "";
            string ping = SendPipeCmd("PING");
            if (ping == null || !ping.StartsWith("OK PONG"))
            {
                MessageBox.Show("DLL-мост не подключен. Нажмите в главном окне «○ Подкл. DLL» или используйте «Открыть в NcStudio».", "DLL-мост", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }

            string escaped = (gcode ?? "").Replace("\\", "\\\\").Replace("\r\n", "\\n").Replace("\n", "\\n");
            if (escaped.Length > 480000)
            {
                if (onTooLargeFallback != null &&
                    MessageBox.Show("Программа слишком большая для прямой отправки через DLL (" + (escaped.Length / 1024) + " КБ > 468 КБ).\r\nОткрыть её как файл в NcStudio?",
                        "Большой G-код", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    onTooLargeFallback();
                }
                return false;
            }

            if (MessageBox.Show(confirmPrompt, confirmTitle, MessageBoxButtons.YesNo, confirmIcon) != DialogResult.Yes)
                return false;

            string resp = SendPipeCmd("RUN " + escaped);
            if (resp != null && resp.Contains("ERR TOO_LARGE"))
            {
                if (onTooLargeFallback != null &&
                    MessageBox.Show("Программа слишком большая для прямой отправки через DLL.\r\nОткрыть её как файл в NcStudio?",
                        "Большой G-код", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    onTooLargeFallback();
                }
                return false;
            }

            bool ok = (resp != null && resp.StartsWith("OK"));
            if (ok)
            {
                if (onSuccessBeforeStatus != null) onSuccessBeforeStatus();
                activeAction = actionType;
                actionStartedAt = DateTime.UtcNow;
                SetLiveActivity(liveStartMsg, Color.FromArgb(255, 209, 102));
                statusOut = "OK";
            }
            else
            {
                string errText = ExplainRunError(resp);
                statusOut = "DLL ошибка: " + errText;
                SetLiveActivity(liveErrPrefix + errText, Color.FromArgb(255, 110, 110));
            }
            RefreshBridgeStatusQuiet();
            return ok;
        }

        public bool RunMillGCodeViaBridge(string gcode, Action onTooLargeFallback, out string statusOut)
        {
            return RunGCodeViaBridge(
                gcode,
                "ОСТОРОЖНО: Запуск фрезеровки (DLL)",
                "ЗАПУСТИТЬ ФРЕЗЕРОВКУ ПРЯМО СЕЙЧАС НА СТАНКЕ?\r\n\r\n" +
                "Проверьте:\r\n" +
                "1) Щуп снят, установлена нужная фреза!\r\n" +
                "2) Задан верный ноль детали X0 Y0 Z0!\r\n" +
                "3) Траектория на схеме не задевает прижимы!",
                MessageBoxIcon.Warning,
                "► Фрезеровка запущена (DLL)...",
                "[!] Фрезеровка: ",
                ActiveAction.Mill,
                onTooLargeFallback,
                null,
                out statusOut);
        }

        private void BtnRunDll_Click(object sender, EventArgs e)
        {
            SaveSettings();
            string statusOut;
            bool ok = RunGCodeViaBridge(
                tbCode.Text,
                "Подтверждение запуска (DLL)",
                "Запустить этот поиск ПРЯМО СЕЙЧАС на станке?\r\nУбедитесь, что щуп стоит на стартовой позиции!",
                MessageBoxIcon.Question,
                "► 3D-Щуп (" + currentMode + "): старт, жду движения осей...",
                "[!] 3D-Щуп: ошибка запуска — ",
                ActiveAction.Probe,
                delegate { BtnLoadNc_Click(sender, e); },
                delegate {
                    RecordProbeFeatureFromCurrentMode(false);
                    runHasBounds = false;
                    runModeSnap = currentMode;
                },
                out statusOut);
            lblStatus.Text = ok ? "DLL: поиск запущен! (передано в Фрез.)" : (statusOut.Length > 0 ? statusOut : lblStatus.Text);
        }

        public static string TransliterateCyrillicToAscii(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            StringBuilder sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c < 128) { sb.Append(c); continue; }
                string rep = null;
                switch (c)
                {
                    case 'А': rep = "A"; break; case 'а': rep = "a"; break;
                    case 'Б': rep = "B"; break; case 'б': rep = "b"; break;
                    case 'В': rep = "V"; break; case 'в': rep = "v"; break;
                    case 'Г': rep = "G"; break; case 'г': rep = "g"; break;
                    case 'Д': rep = "D"; break; case 'д': rep = "d"; break;
                    case 'Е': rep = "E"; break; case 'е': rep = "e"; break;
                    case 'Ё': rep = "Yo"; break; case 'ё': rep = "yo"; break;
                    case 'Ж': rep = "Zh"; break; case 'ж': rep = "zh"; break;
                    case 'З': rep = "Z"; break; case 'з': rep = "z"; break;
                    case 'И': rep = "I"; break; case 'и': rep = "i"; break;
                    case 'Й': rep = "Y"; break; case 'й': rep = "y"; break;
                    case 'К': rep = "K"; break; case 'к': rep = "k"; break;
                    case 'Л': rep = "L"; break; case 'л': rep = "l"; break;
                    case 'М': rep = "M"; break; case 'м': rep = "m"; break;
                    case 'Н': rep = "N"; break; case 'н': rep = "n"; break;
                    case 'О': rep = "O"; break; case 'о': rep = "o"; break;
                    case 'П': rep = "P"; break; case 'п': rep = "p"; break;
                    case 'Р': rep = "R"; break; case 'р': rep = "r"; break;
                    case 'С': rep = "S"; break; case 'с': rep = "s"; break;
                    case 'Т': rep = "T"; break; case 'т': rep = "t"; break;
                    case 'У': rep = "U"; break; case 'у': rep = "u"; break;
                    case 'Ф': rep = "F"; break; case 'ф': rep = "f"; break;
                    case 'Х': rep = "Kh"; break; case 'х': rep = "kh"; break;
                    case 'Ц': rep = "Ts"; break; case 'ц': rep = "ts"; break;
                    case 'Ч': rep = "Ch"; break; case 'ч': rep = "ch"; break;
                    case 'Ш': rep = "Sh"; break; case 'ш': rep = "sh"; break;
                    case 'Щ': rep = "Sch"; break; case 'щ': rep = "sch"; break;
                    case 'Ъ': case 'ъ': case 'Ь': case 'ь': rep = ""; break;
                    case 'Ы': rep = "Y"; break; case 'ы': rep = "y"; break;
                    case 'Э': rep = "E"; break; case 'э': rep = "e"; break;
                    case 'Ю': rep = "Yu"; break; case 'ю': rep = "yu"; break;
                    case 'Я': rep = "Ya"; break; case 'я': rep = "ya"; break;
                    case '—': case '–': rep = "-"; break;
                    case '×': rep = "x"; break;
                    case '°': rep = "deg"; break;
                    case '±': rep = "+/-"; break;
                    case '№': rep = "#"; break;
                    case '«': case '»': rep = "\""; break;
                    case 'Δ': rep = "d"; break;
                    default: rep = "?"; break;
                }
                sb.Append(rep);
            }
            return sb.ToString();
        }

        public void SaveGCodeToFile(string fullPath, string gcode)
        {
            string asciiSafe = TransliterateCyrillicToAscii(gcode);
            File.WriteAllText(fullPath, asciiSafe, Encoding.ASCII);
        }

        private string SanitizeFileName(string raw)
        {
            string f = Path.GetFileName((raw ?? "").Trim().Replace("..", ""));
            foreach (char c in Path.GetInvalidFileNameChars())
                f = f.Replace(c.ToString(), "_");
            f = f.TrimEnd('.', ' ');
            if (f.Length == 0) return "probe.nc";
            string baseName = Path.GetFileNameWithoutExtension(f).ToUpperInvariant();
            if (baseName == "CON" || baseName == "PRN" || baseName == "AUX" || baseName == "NUL" ||
                (baseName.Length == 4 && (baseName.StartsWith("COM") || baseName.StartsWith("LPT")) && baseName[3] >= '1' && baseName[3] <= '9'))
                f = "_" + f;
            if (!Path.HasExtension(f)) f += ".nc";
            return f;
        }

        private string SaveProbeFile()
        {
            SaveSettings();
            string fname = SanitizeFileName(tbFileName.Text);
            if (tbFileName.Text != fname) tbFileName.Text = fname;
            string full = Path.Combine(appDir, fname);
            SaveGCodeToFile(full, tbCode.Text);
            lblStatus.Text = "Сохранено: " + fname;
            return full;
        }

        private void BtnSave_Click(object sender, EventArgs e)
        {
            try
            {
                SaveProbeFile();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка записи файла: " + ex.Message, "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private IntPtr FindOpenFileDialogForPid(int pid)
        {
            IntPtr found = IntPtr.Zero;
            EnumWindows(delegate(IntPtr hWnd, IntPtr lParam) {
                if (!IsWindowVisible(hWnd)) return true;
                int wPid = 0;
                GetWindowThreadProcessId(hWnd, out wPid);
                if (wPid != pid) return true;
                StringBuilder cls = new StringBuilder(64);
                GetClassNameA(hWnd, cls, cls.Capacity);
                if (cls.ToString() == "#32770")
                {
                    found = hWnd;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        private IntPtr FindFileNameEditInDialog(IntPtr hDlg)
        {
            IntPtr foundEdit = IntPtr.Zero;
            EnumChildWindows(hDlg, delegate(IntPtr hChild, IntPtr lParam) {
                if (!IsWindowVisible(hChild)) return true;
                StringBuilder cls = new StringBuilder(64);
                GetClassNameA(hChild, cls, cls.Capacity);
                if (cls.ToString().Equals("Edit", StringComparison.OrdinalIgnoreCase))
                {
                    foundEdit = hChild;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return foundEdit;
        }

        public bool OpenFileInNcStudio(string fullPath, out string statusMsg)
        {
            statusMsg = "";
            try
            {
                string ping = SendPipeCmd("PING");
                if (ping != null && ping.StartsWith("OK PONG") && ping.Contains("IDLE=0"))
                {
                    MessageBox.Show("NcStudio сейчас выполняет задачу. Дождитесь остановки.", "Занято", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    statusMsg = "NcStudio занята";
                    return false;
                }

                Process[] procs = Process.GetProcessesByName("NcStudio");
                if (procs == null || procs.Length == 0)
                {
                    statusMsg = "Сохранено (NcStudio не запущена)";
                    MessageBox.Show("Файл сохранен:\r\n" + fullPath + "\r\n\r\nОкно NcStudio не найдено. Откройте NcStudio и загрузите файл вручную.", "NcStudio не найдена", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return false;
                }

                int ncPid = procs[0].Id;
                IntPtr hwnd = procs[0].MainWindowHandle;
                if (hwnd == IntPtr.Zero)
                {
                    statusMsg = "Сохранено (нет главного окна NcStudio)";
                    return false;
                }

                if (IsIconic(hwnd)) ShowWindow(hwnd, 9); // SW_RESTORE
                SetForegroundWindow(hwnd);
                Thread.Sleep(150);

                // Trigger standard MFC ID_FILE_OPEN (0xE101) so NcStudio UI loads CNcDoc & displays the code!
                PostMessage(hwnd, 0x0111, (IntPtr)0xE101, IntPtr.Zero);

                IntPtr hDlg = IntPtr.Zero;
                for (int i = 0; i < 15; i++)
                {
                    Thread.Sleep(100);
                    hDlg = FindOpenFileDialogForPid(ncPid);
                    if (hDlg != IntPtr.Zero) break;
                }

                if (hDlg != IntPtr.Zero)
                {
                    IntPtr hEdit = FindFileNameEditInDialog(hDlg);
                    if (hEdit != IntPtr.Zero)
                    {
                        SendMessageA(hEdit, 0x000Cu, IntPtr.Zero, fullPath); // WM_SETTEXT
                        Thread.Sleep(80);
                        PostMessage(hDlg, 0x0111, (IntPtr)1, IntPtr.Zero); // IDOK
                        statusMsg = "Открыто в NcStudio (проверьте и жмите Start)";
                        return true;
                    }
                }

                Clipboard.SetText(fullPath);
                Thread.Sleep(250);
                SendKeys.SendWait("^v");
                Thread.Sleep(150);
                SendKeys.SendWait("{ENTER}");
                statusMsg = "Отправлено в диалог NcStudio";
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Файл сохранен, но не удалось автоматически открыть в NcStudio:\r\n" + ex.Message, "Автозагрузка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                statusMsg = "Ошибка автозагрузки";
                return false;
            }
        }

        private void BtnLoadNc_Click(object sender, EventArgs e)
        {
            try
            {
                string fullPath = SaveProbeFile();
                string msg;
                OpenFileInNcStudio(fullPath, out msg);
                if (msg.Length > 0) lblStatus.Text = msg;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка записи файла: " + ex.Message, "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void BtnCopy_Click(object sender, EventArgs e)
        {
            try
            {
                Clipboard.SetText(tbCode.Text);
                lblStatus.Text = "Скопировано в буфер обмена!";
            }
            catch { }
        }

        private void SaveSettings()
        {
            try
            {
                List<string> lines = new List<string>() {
                    "ball=" + tbBall.Text, "pol=" + cbPol.SelectedIndex, "port=" + tbPort.Text,
                    "fast=" + tbFast.Text, "slow=" + tbSlow.Text,
                    "zfast=" + tbZFast.Text, "zslow=" + tbZSlow.Text, "zsafe=" + tbZSafe.Text, "zoffset=" + tbZOffset.Text,
                    "move=" + tbMove.Text, "ret=" + tbRet.Text, "maxdist=" + tbMaxDist.Text,
                    "shift=" + tbShift.Text, "wx=" + tbWx.Text, "wy=" + tbWy.Text,
                    "clr=" + tbClr.Text, "zdown=" + tbZdown.Text, "zf=" + tbZf.Text,
                    "probezfirst=" + (chkProbeZFirst.Checked ? "1" : "0"),
                    "double=" + (chkDouble.Checked ? "1" : "0"),
                    "nozero=" + (chkNoZero.Checked ? "1" : "0"),
                    "alignstep=" + tbAlignStep.Text,
                    "mode=" + currentMode,
                    "fname=" + tbFileName.Text
                };
                if (workspaceForm != null && !workspaceForm.IsDisposed)
                {
                    workspaceForm.CollectSettingsDict(savedMillIni);
                }
                else if (millForm != null && !millForm.IsDisposed)
                {
                    millForm.CollectSettingsDict(savedMillIni);
                }
                foreach (KeyValuePair<string, string> kv in savedMillIni)
                {
                    lines.Add(kv.Key + "=" + kv.Value);
                }
                File.WriteAllLines(iniPath, lines.ToArray(), Encoding.ASCII);
            }
            catch { }
        }

        private void LoadSettings()
        {
            suppressParamUpdate = true;
            try
            {
                if (!File.Exists(iniPath)) return;
                foreach (string line in File.ReadAllLines(iniPath))
                {
                    int idx = line.IndexOf('=');
                    if (idx <= 0) continue;
                    string k = line.Substring(0, idx), v = line.Substring(idx + 1);
                    if (k == "ball") tbBall.Text = v;
                    else if (k == "pol") { int pi; if (int.TryParse(v, out pi) && pi >= 0 && pi < cbPol.Items.Count) cbPol.SelectedIndex = pi; }
                    else if (k == "port") tbPort.Text = v;
                    else if (k == "fast") tbFast.Text = v;
                    else if (k == "slow") tbSlow.Text = v;
                    else if (k == "zfast") tbZFast.Text = v;
                    else if (k == "zslow") tbZSlow.Text = v;
                    else if (k == "zsafe") tbZSafe.Text = v;
                    else if (k == "zoffset") tbZOffset.Text = v;
                    else if (k == "move") tbMove.Text = v;
                    else if (k == "ret") tbRet.Text = v;
                    else if (k == "maxdist") tbMaxDist.Text = v;
                    else if (k == "shift") tbShift.Text = v;
                    else if (k == "wx") tbWx.Text = v;
                    else if (k == "wy") tbWy.Text = v;
                    else if (k == "clr") tbClr.Text = v;
                    else if (k == "zdown") tbZdown.Text = v;
                    else if (k == "zf") tbZf.Text = v;
                    else if (k == "probezfirst") chkProbeZFirst.Checked = (v == "1");
                    else if (k == "double") chkDouble.Checked = (v == "1");
                    else if (k == "nozero") chkNoZero.Checked = (v == "1");
                    else if (k == "alignstep") tbAlignStep.Text = v;
                    else if (k == "mode" && modes.ContainsKey(v)) currentMode = v;
                    else if (k == "fname" && v.Trim().Length > 0) tbFileName.Text = v.Trim();
                    else if (k.StartsWith("mill_")) savedMillIni[k] = v;
                }
            }
            catch { }
            finally { suppressParamUpdate = false; }
        }

        private void PicDiagram_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Brush partBrush = new SolidBrush(Color.FromArgb(47, 72, 109)))
            using (Pen partPen = new Pen(Color.FromArgb(122, 184, 255), 2))
            using (Brush bgBrush = new SolidBrush(Color.FromArgb(20, 24, 32)))
            using (Pen dashPen = new Pen(Color.FromArgb(255, 209, 102), 2))
            using (Pen zeroPen = new Pen(Color.FromArgb(88, 166, 255), 2))
            using (Font fBold8 = new Font("Segoe UI", 8F, FontStyle.Bold))
            using (Font fBold78 = new Font("Segoe UI", 7.8F, FontStyle.Bold))
            using (Font fLeg = new Font("Segoe UI", 7.5F))
            {
                dashPen.DashStyle = DashStyle.Dash;
                int cx = 169, cy = 68;
                string m = currentMode;
                bool zFirst = (chkProbeZFirst != null && chkProbeZFirst.Checked);

                if (m == "surf_z")
                {
                    g.FillRectangle(partBrush, cx - 80, 72, 160, 42);
                    g.DrawRectangle(partPen, cx - 80, 72, 160, 42);
                    g.DrawLine(dashPen, cx, 30, cx, 68);
                    DrawProbe(g, cx, 26);
                    DrawZero(g, zeroPen, cx, 72);
                    g.DrawString("Вид сбоку: Z- вниз до Z0", fBold8, Brushes.Gold, cx - 72, 6);
                }
                else if (m == "align_zx" || m == "align_zy")
                {
                    g.FillRectangle(partBrush, cx - 90, 74, 180, 38);
                    g.DrawRectangle(partPen, cx - 90, 74, 180, 38);
                    g.DrawLine(dashPen, cx - 55, 32, cx - 55, 70);
                    g.DrawLine(dashPen, cx - 55, 32, cx + 55, 32);
                    g.DrawLine(dashPen, cx + 55, 32, cx + 55, 70);
                    DrawProbe(g, cx - 55, 32);
                    g.DrawString("1 (Z=0)", fBold78, Brushes.White, cx - 84, 14);
                    g.DrawString("2 (Перепад Z)", fBold78, Brushes.Gold, cx + 18, 14);
                }
                else if (m == "edge_xp")
                {
                    g.FillRectangle(partBrush, cx, 18, 100, 96); g.DrawRectangle(partPen, cx, 18, 100, 96);
                    g.DrawLine(dashPen, cx - 55, cy, cx - 6, cy);
                    DrawProbe(g, zFirst ? (cx + 28) : (cx - 55), cy);
                    DrawZero(g, zeroPen, cx, cy);
                    if (zFirst) g.DrawString("3D: старт НАД деталью (Z→X)", fBold78, Brushes.Gold, 8, 4);
                }
                else if (m == "edge_xm")
                {
                    g.FillRectangle(partBrush, cx - 100, 18, 100, 96); g.DrawRectangle(partPen, cx - 100, 18, 100, 96);
                    g.DrawLine(dashPen, cx + 55, cy, cx + 6, cy);
                    DrawProbe(g, zFirst ? (cx - 28) : (cx + 55), cy);
                    DrawZero(g, zeroPen, cx, cy);
                    if (zFirst) g.DrawString("3D: старт НАД деталью (Z→X)", fBold78, Brushes.Gold, 8, 4);
                }
                else if (m == "edge_yp")
                {
                    g.FillRectangle(partBrush, cx - 60, 12, 120, 56); g.DrawRectangle(partPen, cx - 60, 12, 120, 56);
                    g.DrawLine(dashPen, cx, cy + 48, cx, cy + 6);
                    DrawProbe(g, cx, zFirst ? (cy - 26) : (cy + 48));
                    DrawZero(g, zeroPen, cx, cy);
                    if (zFirst) g.DrawString("3D: старт НАД деталью (Z→Y)", fBold78, Brushes.Gold, 8, 4);
                }
                else if (m == "edge_ym")
                {
                    g.FillRectangle(partBrush, cx - 60, cy, 120, 56); g.DrawRectangle(partPen, cx - 60, cy, 120, 56);
                    g.DrawLine(dashPen, cx, cy - 48, cx, cy - 6);
                    DrawProbe(g, cx, zFirst ? (cy + 26) : (cy - 48));
                    DrawZero(g, zeroPen, cx, cy);
                    if (zFirst) g.DrawString("3D: старт НАД деталью (Z→Y)", fBold78, Brushes.Gold, 8, 4);
                }
                else if (m.StartsWith("oc_"))
                {
                    g.FillRectangle(partBrush, cx - 55, cy - 38, 110, 76); g.DrawRectangle(partPen, cx - 55, cy - 38, 110, 76);
                    if (m == "oc_xm_ym") { DrawProbe(g, zFirst ? (cx - 34) : (cx - 80), zFirst ? (cy + 18) : (cy + 48)); DrawZero(g, zeroPen, cx - 55, cy + 38); }
                    if (m == "oc_xm_yp") { DrawProbe(g, zFirst ? (cx - 34) : (cx - 80), zFirst ? (cy - 18) : (cy - 48)); DrawZero(g, zeroPen, cx - 55, cy - 38); }
                    if (m == "oc_xp_ym") { DrawProbe(g, zFirst ? (cx + 34) : (cx + 80), zFirst ? (cy + 18) : (cy + 48)); DrawZero(g, zeroPen, cx + 55, cy + 38); }
                    if (m == "oc_xp_yp") { DrawProbe(g, zFirst ? (cx + 34) : (cx + 80), zFirst ? (cy - 18) : (cy - 48)); DrawZero(g, zeroPen, cx + 55, cy - 38); }
                    if (zFirst) g.DrawString("3D: старт НАД углом (Z→XY)", fBold78, Brushes.Gold, 8, 4);
                }
                else if (m.StartsWith("ic_"))
                {
                    g.FillRectangle(partBrush, cx - 80, 10, 160, 110); g.DrawRectangle(partPen, cx - 80, 10, 160, 110);
                    g.FillRectangle(bgBrush, cx - 58, 26, 116, 78); g.DrawRectangle(partPen, cx - 58, 26, 116, 78);
                    if (m == "ic_xm_ym") { DrawProbe(g, cx - 34, cy + 18); DrawZero(g, zeroPen, cx - 58, cy + 36); }
                    if (m == "ic_xm_yp") { DrawProbe(g, cx - 34, cy - 20); DrawZero(g, zeroPen, cx - 58, cy - 42); }
                    if (m == "ic_xp_ym") { DrawProbe(g, cx + 34, cy + 18); DrawZero(g, zeroPen, cx + 58, cy + 36); }
                    if (m == "ic_xp_yp") { DrawProbe(g, cx + 34, cy - 20); DrawZero(g, zeroPen, cx + 58, cy - 42); }
                }
                else if (m == "in_xy")
                {
                    g.FillRectangle(partBrush, cx - 75, 12, 150, 108); g.DrawRectangle(partPen, cx - 75, 12, 150, 108);
                    g.FillEllipse(bgBrush, cx - 40, cy - 40, 80, 80); g.DrawEllipse(partPen, cx - 40, cy - 40, 80, 80);
                    g.DrawLine(dashPen, cx - 36, cy, cx + 36, cy); g.DrawLine(dashPen, cx, cy - 36, cx, cy + 36);
                    DrawProbe(g, cx, cy); DrawZero(g, zeroPen, cx, cy);
                }
                else if (m == "in_x" || m == "meas_x")
                {
                    g.FillRectangle(partBrush, cx - 85, 16, 170, 98); g.DrawRectangle(partPen, cx - 85, 16, 170, 98);
                    g.FillRectangle(bgBrush, cx - 45, 16, 90, 98); g.DrawRectangle(partPen, cx - 45, 16, 90, 98);
                    g.DrawLine(dashPen, cx - 40, cy, cx + 40, cy); DrawProbe(g, cx, cy);
                    if (m == "in_x") DrawZero(g, zeroPen, cx, cy);
                    else g.DrawString("<-- D / Width -->", fBold8, Brushes.Gold, cx - 44, cy - 24);
                }
                else if (m == "in_y" || m == "meas_y")
                {
                    g.FillRectangle(partBrush, cx - 85, 16, 170, 98); g.DrawRectangle(partPen, cx - 85, 16, 170, 98);
                    g.FillRectangle(bgBrush, cx - 85, cy - 30, 170, 60); g.DrawRectangle(partPen, cx - 85, cy - 30, 170, 60);
                    g.DrawLine(dashPen, cx, cy - 26, cx, cy + 26); DrawProbe(g, cx, cy);
                    if (m == "in_y") DrawZero(g, zeroPen, cx, cy);
                    else g.DrawString("D / Width", fBold8, Brushes.Gold, cx + 10, cy - 8);
                }
                else if (m == "circ_3pt_yp" || m == "circ_3pt_ym")
                {
                    g.FillRectangle(partBrush, cx - 75, 10, 150, 110); g.DrawRectangle(partPen, cx - 75, 10, 150, 110);
                    g.FillEllipse(bgBrush, cx - 44, cy - 44, 88, 88); g.DrawEllipse(partPen, cx - 44, cy - 44, 88, 88);
                    int py = (m == "circ_3pt_yp") ? cy + 14 : cy - 14;
                    int yEnd = (m == "circ_3pt_yp") ? cy - 42 : cy + 42;
                    g.DrawLine(dashPen, cx - 40, py, cx + 40, py);
                    g.DrawLine(dashPen, cx, py, cx, yEnd);
                    DrawProbe(g, cx, py); DrawZero(g, zeroPen, cx, cy);
                }
                else if (m == "align_yp")
                {
                    g.FillRectangle(partBrush, cx - 90, 14, 180, 46); g.DrawRectangle(partPen, cx - 90, 14, 180, 46);
                    g.DrawLine(dashPen, cx - 55, 98, cx - 55, 62);
                    g.DrawLine(dashPen, cx - 55, 98, cx + 55, 98);
                    g.DrawLine(dashPen, cx + 55, 98, cx + 55, 62);
                    DrawProbe(g, cx - 55, 98);
                    g.DrawString("1", fBold8, Brushes.White, cx - 68, 66);
                    g.DrawString("2", fBold8, Brushes.Gold, cx + 60, 66);
                }
                else if (m == "align_xp")
                {
                    g.FillRectangle(partBrush, cx + 10, 12, 80, 102); g.DrawRectangle(partPen, cx + 10, 12, 80, 102);
                    g.DrawLine(dashPen, cx - 40, 96, cx + 8, 96);
                    g.DrawLine(dashPen, cx - 40, 96, cx - 40, 32);
                    g.DrawLine(dashPen, cx - 40, 32, cx + 8, 32);
                    DrawProbe(g, cx - 40, 96);
                    g.DrawString("1", fBold8, Brushes.White, cx - 20, 98);
                    g.DrawString("2", fBold8, Brushes.Gold, cx - 20, 16);
                }
                else if (m == "out_xy")
                {
                    g.FillRectangle(partBrush, cx - 45, cy - 34, 90, 68); g.DrawRectangle(partPen, cx - 45, cy - 34, 90, 68);
                    g.DrawLine(dashPen, cx - 78, cy, cx - 48, cy); g.DrawLine(dashPen, cx + 78, cy, cx + 48, cy);
                    g.DrawLine(dashPen, cx, cy - 56, cx, cy - 37); g.DrawLine(dashPen, cx, cy + 56, cx, cy + 37);
                    DrawProbe(g, cx, cy); DrawZero(g, zeroPen, cx, cy);
                }
                else if (m == "out_x")
                {
                    g.FillRectangle(partBrush, cx - 45, 18, 90, 96); g.DrawRectangle(partPen, cx - 45, 18, 90, 96);
                    g.DrawLine(dashPen, cx - 78, cy, cx - 48, cy); g.DrawLine(dashPen, cx + 78, cy, cx + 48, cy);
                    DrawProbe(g, cx, cy); DrawZero(g, zeroPen, cx, cy);
                }
                else if (m == "out_y")
                {
                    g.FillRectangle(partBrush, cx - 70, cy - 30, 140, 60); g.DrawRectangle(partPen, cx - 70, cy - 30, 140, 60);
                    g.DrawLine(dashPen, cx, cy - 54, cx, cy - 33); g.DrawLine(dashPen, cx, cy + 54, cx, cy + 33);
                    DrawProbe(g, cx, cy); DrawZero(g, zeroPen, cx, cy);
                }

                g.DrawString("Красный = старт щупа, Синий крест = ноль", fLeg, Brushes.LightSlateGray, 6, 122);
            }
        }

        private void DrawProbe(Graphics g, int x, int y)
        {
            g.FillEllipse(Brushes.Crimson, x - 6, y - 6, 12, 12);
            g.DrawEllipse(Pens.White, x - 6, y - 6, 12, 12);
        }

        private void DrawZero(Graphics g, Pen p, int x, int y)
        {
            g.DrawLine(p, x - 8, y, x + 8, y);
            g.DrawLine(p, x, y - 8, x, y + 8);
        }

        // === LIVE DRO SYNC FROM NCSTUDIO ===
        private void DroTimer_Tick(object sender, EventArgs e)
        {
            if (isUserResizing) return;
            UpdateDroDisplay();
            droTickCount++;
            if (droTickCount % 2 == 0)
            {
                StartBridgePollAsync();
            }
        }

        private void UpdateDroDisplay()
        {
            double wx, wy, wz, mx, my, mz;
            if (TryReadNcStudioCoords(out wx, out wy, out wz, out mx, out my, out mz))
            {
                if (lblDroOffline.Visible) lblDroOffline.Visible = false;
                if (!tlpDro.Visible) tlpDro.Visible = true;
                string sx = string.Format(CultureInfo.InvariantCulture, "X {0,8:0.000}", wx);
                string sy = string.Format(CultureInfo.InvariantCulture, "Y {0,8:0.000}", wy);
                string sz = string.Format(CultureInfo.InvariantCulture, "Z {0,8:0.000}", wz);
                if (lblDroX.Text != sx) lblDroX.Text = sx;
                if (lblDroY.Text != sy) lblDroY.Text = sy;
                if (lblDroZ.Text != sz) lblDroZ.Text = sz;

                DateTime now = DateTime.UtcNow;
                if (activeAction == ActiveAction.Probe)
                {
                    if (!runHasBounds)
                    {
                        runMinX = runMaxX = mx;
                        runMinY = runMaxY = my;
                        runHasBounds = true;
                    }
                    else
                    {
                        if (mx < runMinX) runMinX = mx;
                        if (mx > runMaxX) runMaxX = mx;
                        if (my < runMinY) runMinY = my;
                        if (my > runMaxY) runMaxY = my;
                    }

                    if (!hasPrevDro)
                    {
                        prevMx = mx; prevMy = my; prevMz = mz;
                        prevDroTime = now;
                        hasPrevDro = true;
                    }
                    else
                    {
                        double dt = (now - prevDroTime).TotalSeconds;
                        if (dt >= 0.30)
                        {
                            double dx = mx - prevMx, dy = my - prevMy, dz = mz - prevMz;
                            double dist = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                            prevMx = mx; prevMy = my; prevMz = mz;
                            prevDroTime = now;
                            if (dist > 0.01)
                            {
                                double speed = (dist / dt) * 60.0;
                                double speedDisp = Math.Round(speed / 5.0) * 5.0;
                                string dir = "XY";
                                double ax = Math.Abs(dx), ay = Math.Abs(dy), az = Math.Abs(dz);
                                if (az >= ax && az >= ay) dir = (dz >= 0) ? "Z+" : "Z-";
                                else if (ax >= ay) dir = (dx >= 0) ? "X+" : "X-";
                                else dir = (dy >= 0) ? "Y+" : "Y-";

                                double slowRef = (dir.StartsWith("Z") ? ParsePosD(tbZSlow, 15.0, 1.0) : ParsePosD(tbSlow, 25.0, 1.0));
                                double moveRef = (dir.StartsWith("Z") ? ParseD(tbZf, 200.0) : ParseD(tbMove, 500.0));
                                string phase = (speed <= slowRef * 1.45) ? "чистовое касание"
                                             : (speed >= moveRef * 0.72) ? "переезд"
                                             : "быстрый поиск";
                                Color col = (phase == "переезд") ? Color.FromArgb(140, 200, 255) : Color.FromArgb(255, 209, 102);
                                string newTxt = string.Format(CultureInfo.InvariantCulture,
                                    "► 3D-Щуп: {0} {1} (~{2:0} мм/мин)", phase, dir, speedDisp);
                                if (lblLiveActivity != null && lblLiveActivity.Text != newTxt)
                                    SetLiveActivity(newTxt, col);
                            }
                        }
                    }
                }
                else
                {
                    prevMx = mx; prevMy = my; prevMz = mz;
                    prevDroTime = now;
                    hasPrevDro = true;
                }
            }
            else
            {
                if (tlpDro.Visible) tlpDro.Visible = false;
                if (!lblDroOffline.Visible) lblDroOffline.Visible = true;
            }
        }

        private bool TryReadCtrlDouble(IntPtr hCtrl, out double val)
        {
            val = 0.0;
            if (hCtrl == IntPtr.Zero) return false;
            StringBuilder sb = new StringBuilder(64);
            if (GetWindowTextA(hCtrl, sb, sb.Capacity) <= 0) return false;
            double v;
            if (double.TryParse(sb.ToString().Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)
                && !double.IsNaN(v) && !double.IsInfinity(v))
            {
                val = v;
                return true;
            }
            return false;
        }

        public bool TryReadWorkCoords(out double wx, out double wy, out double wz)
        {
            double mx, my, mz;
            return TryReadNcStudioCoords(out wx, out wy, out wz, out mx, out my, out mz);
        }

        public bool TryReadNcStudioCoords(out double wx, out double wy, out double wz, out double mx, out double my, out double mz)
        {
            wx = wy = wz = mx = my = mz = 0.0;
            lock (stateLock)
            {
                if (hasKernelState && (DateTime.UtcNow - lastKernelStateUtc).TotalMilliseconds < 1500.0)
                {
                    wx = kWx; wy = kWy; wz = kWz;
                    mx = kMx; my = kMy; mz = kMz;
                    return true;
                }
            }
            try
            {
                if (cachedNcRoot == IntPtr.Zero || !IsWindow(cachedNcRoot) || !IsWindow(hWx))
                {
                    ncProcScanTick++;
                    if (cachedNcRoot == IntPtr.Zero && (ncProcScanTick % 25) != 1) return false;

                    Process[] procs = Process.GetProcessesByName("NcStudio");
                    try
                    {
                        if (procs == null || procs.Length == 0 || procs[0].MainWindowHandle == IntPtr.Zero)
                        {
                            cachedNcRoot = IntPtr.Zero;
                            hWx = hWy = hWz = hMx = hMy = hMz = IntPtr.Zero;
                            return false;
                        }
                        cachedNcRoot = procs[0].MainWindowHandle;
                    }
                    finally
                    {
                        if (procs != null)
                        {
                            for (int i = 0; i < procs.Length; i++) procs[i].Dispose();
                        }
                    }

                    hWx = hWy = hWz = hMx = hMy = hMz = IntPtr.Zero;
                    EnumChildWindows(cachedNcRoot, delegate(IntPtr hChild, IntPtr lParam) {
                        int cid = GetDlgCtrlID(hChild);
                        if (cid == 11232) hWx = hChild;
                        else if (cid == 11233) hWy = hChild;
                        else if (cid == 11234) hWz = hChild;
                        else if (cid == 11213) hMx = hChild;
                        else if (cid == 11214) hMy = hChild;
                        else if (cid == 11215) hMz = hChild;
                        return true;
                    }, IntPtr.Zero);
                }

                if (hWx == IntPtr.Zero || hWy == IntPtr.Zero || hWz == IntPtr.Zero) return false;
                if (!TryReadCtrlDouble(hWx, out wx)) return false;
                if (!TryReadCtrlDouble(hWy, out wy)) return false;
                if (!TryReadCtrlDouble(hWz, out wz)) return false;
                if (!TryReadCtrlDouble(hMx, out mx)) mx = 0.0;
                if (!TryReadCtrlDouble(hMy, out my)) my = 0.0;
                if (!TryReadCtrlDouble(hMz, out mz)) mz = 0.0;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public ProbeParams CaptureProbeParams()
        {
            ProbeParams p = new ProbeParams();
            p.HitIsOne = (cbPol.SelectedIndex == 0);
            p.PortNum = ParsePort();
            p.MaxDist = ParseD(tbMaxDist, 30.0);
            p.FastXY = ParsePosD(tbFast, 150.0, 1.0);
            p.SlowXY = ParsePosD(tbSlow, 25.0, 1.0);
            p.MoveXY = ParsePosD(tbMove, 500.0, 1.0);
            p.RetDist = ParsePosD(tbRet, 2.0, 0.1);
            p.FastZ = ParsePosD(tbZFast, 80.0, 1.0);
            p.SlowZ = ParsePosD(tbZSlow, 15.0, 1.0);
            p.MoveZ = ParsePosD(tbZf, 200.0, 1.0);
            p.SafeZ = ParsePosD(tbZSafe, 5.0, 0.5);
            p.BallD = ParsePosD(tbBall, 2.0, 0.1);
            p.DoubleTouch = IsDoubleTouchEnabled();
            return p;
        }

        public int GetAutoSimGapMs(ProbeParams p, bool isZ)
        {
            double ret = Math.Max(0.2, p.RetDist);
            double feed = isZ ? Math.Max(10.0, p.MoveZ) : Math.Max(10.0, p.MoveXY);
            int retractMs = (int)((ret / (feed / 60.0)) * 1000.0);
            int gap = retractMs + 650;
            if (gap < 900) gap = 900;
            if (gap > 5000) gap = 5000;
            return gap;
        }

        public string BuildSingleTouchAxisCode(ProbeParams p, string axis, int dir)
        {
            string hit = p.HitIsOne ? "1" : "0";
            string rel = p.HitIsOne ? "0" : "1";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("#3=" + Fmt(p.FastXY));
            sb.AppendLine("#4=" + Fmt(p.SlowXY));
            sb.AppendLine("#5=" + Fmt(p.MoveXY));
            sb.AppendLine("#6=" + Fmt(p.RetDist));
            sb.AppendLine("#13=" + Fmt(p.FastZ));
            sb.AppendLine("#14=" + Fmt(p.SlowZ));
            sb.AppendLine("#17=" + Fmt(p.MoveZ));
            if (p.MaxDist > 0.0) sb.AppendLine("#41=" + Fmt(p.MaxDist));
            sb.AppendLine("G906");
            sb.AppendLine("IF(#SSOUTPORT24) M5; G04 P3000;");
            sb.AppendLine("G90");

            string portKey = "I", sigKey = "P", fastVar = "#3", slowVar = "#4", retFeedVar = "#5", curCoor = "#SSCURWORKCOOR0";
            if (axis == "Y") { portKey = "J"; sigKey = "Q"; curCoor = "#SSCURWORKCOOR1"; }
            else if (axis == "Z") { portKey = "K"; sigKey = "H"; fastVar = "#13"; slowVar = "#14"; retFeedVar = "#17"; curCoor = "#SSCURWORKCOOR2"; dir = -1; }

            string fSign = (dir > 0) ? "" : "-";
            string bSign = (dir > 0) ? "-" : "";

            if (p.MaxDist > 0.0) sb.AppendLine("#40=" + curCoor);
            sb.AppendLine("G04 P10");
            sb.AppendLine("M802 P196609");
            sb.AppendLine("G04 P10");
            sb.AppendLine("G904 " + axis + "=" + fSign + fastVar + " " + portKey + p.PortNum + " " + sigKey + hit);
            sb.AppendLine("G04 P50");
            sb.AppendLine("G904 " + axis + "=" + bSign + slowVar + " " + portKey + p.PortNum + " " + sigKey + rel);
            sb.AppendLine("G04 P10");
            sb.AppendLine("M802 P196608");
            sb.AppendLine("G04 P10");
            if (p.DoubleTouch)
            {
                sb.AppendLine("G91 G01 " + axis + "=" + bSign + "#6 F=" + retFeedVar);
                sb.AppendLine("G04 P10");
                sb.AppendLine("M802 P196609");
                sb.AppendLine("G04 P10");
                sb.AppendLine("G904 " + axis + "=" + fSign + slowVar + " " + portKey + p.PortNum + " " + sigKey + hit);
                sb.AppendLine("G04 P50");
                sb.AppendLine("G904 " + axis + "=" + bSign + "10 " + portKey + p.PortNum + " " + sigKey + rel);
                sb.AppendLine("G04 P10");
                sb.AppendLine("M802 P196608");
                sb.AppendLine("G04 P10");
            }
            sb.AppendLine("G906");
            if (p.MaxDist > 0.0) sb.AppendLine("IF(ABS(" + curCoor + "-#40)>#41) M801 \"|E|PROBE OUT OF RANGE!\"; M00;");
            sb.AppendLine("G90");
            sb.AppendLine("M30");
            return sb.ToString();
        }

        public string BuildAxisRetractCode(ProbeParams p, string axis, double relDist)
        {
            double feed = (axis == "Z") ? p.MoveZ : p.MoveXY;
            return "G91\r\nG01 " + axis + "=" + Fmt(relDist) + " F=" + Fmt(feed) + "\r\nG90\r\nM30\r\n";
        }

        public string BuildJogMoveCode(ProbeParams p, string axis, double relDist)
        {
            double feed = (axis == "Z") ? p.MoveZ : p.MoveXY;
            return "G91\r\nG01 " + axis + "=" + Fmt(relDist) + " F=" + Fmt(feed) + "\r\nG90\r\nM30\r\n";
        }

        public string BuildSingleTouchZCode(ProbeParams p, double targetX, double targetY, bool moveXYFirst)
        {
            if (!moveXYFirst) return BuildSingleTouchAxisCode(p, "Z", -1);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("#5=" + Fmt(p.MoveXY));
            sb.AppendLine("#6=" + Fmt(p.RetDist));
            sb.AppendLine("#13=" + Fmt(p.FastZ));
            sb.AppendLine("#14=" + Fmt(p.SlowZ));
            sb.AppendLine("#17=" + Fmt(p.MoveZ));
            if (p.MaxDist > 0.0) sb.AppendLine("#41=" + Fmt(p.MaxDist));
            sb.AppendLine("G906");
            sb.AppendLine("IF(#SSOUTPORT24) M5; G04 P3000;");
            sb.AppendLine("G90");
            sb.AppendLine("G00 X=" + Fmt(targetX) + " Y=" + Fmt(targetY));
            string hit = p.HitIsOne ? "1" : "0";
            string rel = p.HitIsOne ? "0" : "1";
            if (p.MaxDist > 0.0) sb.AppendLine("#40=#SSCURWORKCOOR2");
            sb.AppendLine("G04 P10");
            sb.AppendLine("M802 P196609");
            sb.AppendLine("G04 P10");
            sb.AppendLine("G904 Z=-#13 K" + p.PortNum + " H" + hit);
            sb.AppendLine("G04 P50");
            sb.AppendLine("G904 Z=#14 K" + p.PortNum + " H" + rel);
            sb.AppendLine("G04 P10");
            sb.AppendLine("M802 P196608");
            sb.AppendLine("G04 P10");
            if (p.DoubleTouch)
            {
                sb.AppendLine("G91 G01 Z=#6 F=#17");
                sb.AppendLine("G04 P10");
                sb.AppendLine("M802 P196609");
                sb.AppendLine("G04 P10");
                sb.AppendLine("G904 Z=-#14 K" + p.PortNum + " H" + hit);
                sb.AppendLine("G04 P50");
                sb.AppendLine("G904 Z=10 K" + p.PortNum + " H" + rel);
                sb.AppendLine("G04 P10");
                sb.AppendLine("M802 P196608");
                sb.AppendLine("G04 P10");
            }
            sb.AppendLine("G906");
            if (p.MaxDist > 0.0) sb.AppendLine("IF(ABS(#SSCURWORKCOOR2-#40)>#41) M801 \"|E|PROBE OUT OF RANGE!\"; M00;");
            sb.AppendLine("G90");
            sb.AppendLine("M30");
            return sb.ToString();
        }

        public string BuildMoveZCode(ProbeParams p, double zTarget)
        {
            return "G90\r\nG01 Z=" + Fmt(zTarget) + " F=" + Fmt(p.MoveZ) + "\r\nM30\r\n";
        }

        public string SendPipe(string cmd) { return SendPipeCmd(cmd); }
        public double GetSafeZ() { return ParseD(tbZSafe, 5.0); }
        public double GetZMoveFeed() { return ParseD(tbZf, 200.0); }
        public double GetXYMoveFeed() { return ParseD(tbMove, 500.0); }
        public double GetBallDiameter() { return ParseD(tbBall, 2.0); }
        public double GetRetractDist() { return ParseD(tbRet, 2.0); }
        public double GetXYProbeFast() { return ParseD(tbFast, 150.0); }
        public double GetZProbeFast() { return ParseD(tbZFast, 80.0); }
        public void SetProbeFeeds(double xyFast, double zFast)
        {
            if (xyFast > 1.0 && tbFast != null) tbFast.Text = Fmt(xyFast);
            if (zFast > 1.0 && tbZFast != null) tbZFast.Text = Fmt(zFast);
        }
        public bool IsDoubleTouchEnabled() { return chkDouble == null || chkDouble.Checked; }
        public int GetAutoSimGapMs(bool isZ)
        {
            double ret = Math.Max(0.2, ParseD(tbRet, 2.0));
            double feed = isZ ? Math.Max(10.0, ParseD(tbZf, 200.0)) : Math.Max(10.0, ParseD(tbMove, 500.0));
            int retractMs = (int)((ret / (feed / 60.0)) * 1000.0);
            int gap = retractMs + 650;
            if (gap < 900) gap = 900;
            if (gap > 5000) gap = 5000;
            return gap;
        }

        public string BuildSingleTouchAxisCode(string axis, int dir)
        {
            bool hitIsOne = (cbPol.SelectedIndex == 0);
            int portNum = ParsePort();
            double maxDist = ParseD(tbMaxDist, 30.0);
            string hit = hitIsOne ? "1" : "0";
            string rel = hitIsOne ? "0" : "1";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("#3=" + Fmt(ParseD(tbFast, 150)));
            sb.AppendLine("#4=" + Fmt(ParseD(tbSlow, 30)));
            sb.AppendLine("#5=" + Fmt(ParseD(tbMove, 500)));
            sb.AppendLine("#6=" + Fmt(ParseD(tbRet, 2.0)));
            sb.AppendLine("#13=" + Fmt(ParseD(tbZFast, 80)));
            sb.AppendLine("#14=" + Fmt(ParseD(tbZSlow, 15)));
            sb.AppendLine("#17=" + Fmt(ParseD(tbZf, 200)));
            if (maxDist > 0.0) sb.AppendLine("#41=" + Fmt(maxDist));
            sb.AppendLine("G906");
            sb.AppendLine("IF(#SSOUTPORT24) M5; G04 P3000;");
            sb.AppendLine("G90");

            string portKey = "I";
            string sigKey = "P";
            string fastVar = "#3";
            string slowVar = "#4";
            string retFeedVar = "#5";
            string curCoor = "#SSCURWORKCOOR0";
            if (axis == "Y")
            {
                portKey = "J"; sigKey = "Q"; curCoor = "#SSCURWORKCOOR1";
            }
            else if (axis == "Z")
            {
                portKey = "K"; sigKey = "H";
                fastVar = "#13"; slowVar = "#14"; retFeedVar = "#17";
                curCoor = "#SSCURWORKCOOR2";
                dir = -1;
            }

            string fSign = (dir > 0) ? "" : "-";
            string bSign = (dir > 0) ? "-" : "";

            bool dbl = IsDoubleTouchEnabled();
            if (maxDist > 0.0) sb.AppendLine("#40=" + curCoor);
            sb.AppendLine("G04 P10");
            sb.AppendLine("M802 P196609");
            sb.AppendLine("G04 P10");
            sb.AppendLine("G904 " + axis + "=" + fSign + fastVar + " " + portKey + portNum + " " + sigKey + hit);
            sb.AppendLine("G04 P50");
            sb.AppendLine("G904 " + axis + "=" + bSign + slowVar + " " + portKey + portNum + " " + sigKey + rel);
            sb.AppendLine("G04 P10");
            sb.AppendLine("M802 P196608");
            sb.AppendLine("G04 P10");
            if (dbl)
            {
                sb.AppendLine("G91 G01 " + axis + "=" + bSign + "#6 F=" + retFeedVar);
                sb.AppendLine("G04 P10");
                sb.AppendLine("M802 P196609");
                sb.AppendLine("G04 P10");
                sb.AppendLine("G904 " + axis + "=" + fSign + slowVar + " " + portKey + portNum + " " + sigKey + hit);
                sb.AppendLine("G04 P50");
                sb.AppendLine("G904 " + axis + "=" + bSign + "10 " + portKey + portNum + " " + sigKey + rel);
                sb.AppendLine("G04 P10");
                sb.AppendLine("M802 P196608");
                sb.AppendLine("G04 P10");
            }
            sb.AppendLine("G906");
            if (maxDist > 0.0) sb.AppendLine("IF(ABS(" + curCoor + "-#40)>#41) M801 \"|E|PROBE OUT OF RANGE!\"; M00;");
            sb.AppendLine("G90");
            sb.AppendLine("M30");
            return sb.ToString();
        }

        public string BuildAxisRetractCode(string axis, double relDist)
        {
            double feed = (axis == "Z") ? ParseD(tbZf, 200.0) : ParseD(tbMove, 500.0);
            return "G91\r\nG01 " + axis + "=" + Fmt(relDist) + " F=" + Fmt(feed) + "\r\nG90\r\nM30\r\n";
        }

        public string BuildJogMoveCode(string axis, double relDist)
        {
            double feed = (axis == "Z") ? ParseD(tbZf, 200.0) : ParseD(tbMove, 500.0);
            return "G91\r\nG01 " + axis + "=" + Fmt(relDist) + " F=" + Fmt(feed) + "\r\nG90\r\nM30\r\n";
        }

        public string BuildSingleTouchZCode(double targetX, double targetY, bool moveXYFirst)
        {
            if (!moveXYFirst) return BuildSingleTouchAxisCode("Z", -1);
            bool hitIsOne = (cbPol.SelectedIndex == 0);
            int portNum = ParsePort();
            double maxDist = ParseD(tbMaxDist, 30.0);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("#5=" + Fmt(ParseD(tbMove, 500)));
            sb.AppendLine("#6=" + Fmt(ParseD(tbRet, 2.0)));
            sb.AppendLine("#13=" + Fmt(ParseD(tbZFast, 80)));
            sb.AppendLine("#14=" + Fmt(ParseD(tbZSlow, 15)));
            sb.AppendLine("#17=" + Fmt(ParseD(tbZf, 200)));
            if (maxDist > 0.0) sb.AppendLine("#41=" + Fmt(maxDist));
            sb.AppendLine("G906");
            sb.AppendLine("IF(#SSOUTPORT24) M5; G04 P3000;");
            sb.AppendLine("G90");
            sb.AppendLine("G00 X=" + Fmt(targetX) + " Y=" + Fmt(targetY));
            bool dbl = IsDoubleTouchEnabled();
            string hit = hitIsOne ? "1" : "0";
            string rel = hitIsOne ? "0" : "1";
            if (maxDist > 0.0) sb.AppendLine("#40=#SSCURWORKCOOR2");
            sb.AppendLine("G04 P10");
            sb.AppendLine("M802 P196609");
            sb.AppendLine("G04 P10");
            sb.AppendLine("G904 Z=-#13 K" + portNum + " H" + hit);
            sb.AppendLine("G04 P50");
            sb.AppendLine("G904 Z=#14 K" + portNum + " H" + rel);
            sb.AppendLine("G04 P10");
            sb.AppendLine("M802 P196608");
            sb.AppendLine("G04 P10");
            if (dbl)
            {
                sb.AppendLine("G91 G01 Z=#6 F=#17");
                sb.AppendLine("G04 P10");
                sb.AppendLine("M802 P196609");
                sb.AppendLine("G04 P10");
                sb.AppendLine("G904 Z=-#14 K" + portNum + " H" + hit);
                sb.AppendLine("G04 P50");
                sb.AppendLine("G904 Z=10 K" + portNum + " H" + rel);
                sb.AppendLine("G04 P10");
                sb.AppendLine("M802 P196608");
                sb.AppendLine("G04 P10");
            }
            sb.AppendLine("G906");
            if (maxDist > 0.0) sb.AppendLine("IF(ABS(#SSCURWORKCOOR2-#40)>#41) M801 \"|E|PROBE OUT OF RANGE!\"; M00;");
            sb.AppendLine("G90");
            sb.AppendLine("M30");
            return sb.ToString();
        }

        public string BuildMoveZCode(double zTarget)
        {
            return "G90\r\nG01 Z=" + Fmt(zTarget) + " F=" + Fmt(ParseD(tbZf, 200)) + "\r\nM30\r\n";
        }

        public string GetAppDir() { return appDir; }

        public void UpdateLastScanPoints(List<ScanPoint> pts)
        {
            lastScanPoints.Clear();
            if (pts == null) return;
            for (int i = 0; i < pts.Count; i++)
            {
                ScanPoint p = pts[i];
                lastScanPoints.Add(new ScanPoint(p.Label, p.X, p.Y, p.Z, p.FeatureId, p.DirTag));
            }
        }

        public void UpdateLastScanData(List<ScanPoint> pts, List<MeasuredFeature> feats)
        {
            UpdateLastScanPoints(pts);
            List<MeasuredFeature> probeFeats = new List<MeasuredFeature>();
            for (int i = 0; i < lastFeatures.Count; i++)
            {
                if (lastFeatures[i].SourceTag == "3D-Щуп")
                    probeFeats.Add(lastFeatures[i].Clone());
            }
            lastFeatures.Clear();
            if (feats != null)
            {
                for (int i = 0; i < feats.Count; i++)
                {
                    lastFeatures.Add(feats[i].Clone());
                }
            }
            for (int i = 0; i < probeFeats.Count; i++)
            {
                lastFeatures.Add(probeFeats[i]);
            }
        }

        public List<ScanPoint> GetLastScanPoints()
        {
            List<ScanPoint> copy = new List<ScanPoint>();
            for (int i = 0; i < lastScanPoints.Count; i++)
            {
                ScanPoint p = lastScanPoints[i];
                copy.Add(new ScanPoint(p.Label, p.X, p.Y, p.Z, p.FeatureId, p.DirTag));
            }
            return copy;
        }

        public bool TryGetLiveDro(out double dx, out double dy, out double dz)
        {
            return TryReadWorkCoords(out dx, out dy, out dz);
        }

        private void RecordProbeFeatureFromCurrentMode(bool openInMill)
        {
            double dx = 0, dy = 0, dz = 0;
            bool hasDro = TryReadWorkCoords(out dx, out dy, out dz);
            double wx = Math.Abs(ParseD(tbWx, 20.0));
            double wy = Math.Abs(ParseD(tbWy, wx));
            if (wx < 0.1) wx = 20.0;
            if (wy < 0.1) wy = wx;

            bool noZeroEdge = (currentMode.StartsWith("edge_") && chkNoZero != null && chkNoZero.Checked);
            double baseX = noZeroEdge ? (hasDro ? dx : 0.0) : 0.0;
            double baseY = noZeroEdge ? (hasDro ? dy : 0.0) : 0.0;
            double baseZ = (currentMode == "surf_z" || (chkProbeZFirst != null && chkProbeZFirst.Checked)) ? 0.0 : (hasDro ? dz : 0.0);

            int kind = 0;
            bool isInt = true;
            string name = "3D-Щуп: " + currentMode;
            double cx = baseX, cy = baseY, diam = 0;
            double minX = baseX, maxX = baseX, minY = baseY, maxY = baseY;

            if (currentMode == "in_xy" || currentMode == "in_x" || currentMode == "in_y")
            {
                // For internal modes tbWx/tbWy are hidden — do NOT pass stale dimensions, only base XYZ
                kind = 2;
                isInt = true;
                name = "Центр " + currentMode;
                diam = 0;
                minX = baseX; maxX = baseX;
                minY = baseY; maxY = baseY;
            }
            else if (currentMode == "out_xy" || currentMode == "out_x" || currentMode == "out_y")
            {
                isInt = false;
                if (currentMode == "out_xy" && Math.Abs(wx - wy) > 0.05)
                {
                    kind = 1;
                    name = "Заготовка " + Fmt(wx) + "x" + Fmt(wy);
                    minX = baseX - wx * 0.5; maxX = baseX + wx * 0.5;
                    minY = baseY - wy * 0.5; maxY = baseY + wy * 0.5;
                }
                else
                {
                    kind = 0;
                    diam = (currentMode == "out_y") ? wy : wx;
                    name = "Вал/бобышка Ø" + Fmt(diam);
                    minX = baseX - diam * 0.5; maxX = baseX + diam * 0.5;
                    minY = baseY - diam * 0.5; maxY = baseY + diam * 0.5;
                }
            }
            else if (currentMode == "oc_xm_yp" || currentMode == "oc_xp_yp" || currentMode == "oc_xm_ym" || currentMode == "oc_xp_ym")
            {
                kind = 1;
                isInt = false;
                name = "Угол " + currentMode.Substring(3).ToUpper() + " " + Fmt(wx) + "x" + Fmt(wy);
                if (currentMode == "oc_xm_ym") { minX = 0; maxX = wx; minY = 0; maxY = wy; }
                else if (currentMode == "oc_xp_ym") { minX = -wx; maxX = 0; minY = 0; maxY = wy; }
                else if (currentMode == "oc_xm_yp") { minX = 0; maxX = wx; minY = -wy; maxY = 0; }
                else { minX = -wx; maxX = 0; minY = -wy; maxY = 0; }
                cx = (minX + maxX) * 0.5;
                cy = (minY + maxY) * 0.5;
            }
            else
            {
                kind = 2;
                isInt = false;
                name = (currentMode == "surf_z") ? "Плоскость Z" : ("База " + currentMode);
            }

            int existingIdx = -1;
            int targetId = 900;
            for (int i = 0; i < lastFeatures.Count; i++)
            {
                if (lastFeatures[i].SourceTag == "3D-Щуп" && lastFeatures[i].Id >= 900)
                {
                    if (lastFeatures[i].Id >= targetId) targetId = lastFeatures[i].Id + 1;
                    if (lastFeatures[i].Name == name && lastFeatures[i].Kind == kind)
                    {
                        existingIdx = i;
                        targetId = lastFeatures[i].Id;
                        break;
                    }
                }
            }

            MeasuredFeature f = new MeasuredFeature(targetId, name, kind, isInt);
            f.SourceTag = "3D-Щуп";
            f.Valid = true;
            f.CenterX = cx;
            f.CenterY = cy;
            f.ZTop = baseZ;
            f.ZBottom = baseZ;
            f.MinX = minX; f.MaxX = maxX;
            f.MinY = minY; f.MaxY = maxY;
            if (currentMode == "out_xy")
            {
                f.WidthX = wx;
                f.WidthY = wy;
                f.Diameter = (diam > 0.05) ? diam : wx;
            }
            else
            {
                f.WidthX = (kind == 1) ? (maxX - minX) : (kind == 0 ? diam : 0);
                f.WidthY = (kind == 1) ? (maxY - minY) : (kind == 0 ? diam : 0);
                f.Diameter = diam;
            }
            f.MaxErr = 0;
            f.PointCount = (kind == 0) ? 4 : (kind == 1 ? 4 : 1);
            if (kind == 0 && diam > 0.05)
            {
                f.Slices.Add(new CircleSlice(cx, cy, baseZ, diam, 0, 4));
            }

            if (existingIdx >= 0) lastFeatures[existingIdx] = f;
            else lastFeatures.Add(f);

            lblStatus.Text = "Передано в Фрезеровку: " + name;
            if (openInMill) OpenMillFormWithFeature(f.Id);
            else if (millForm != null && !millForm.IsDisposed) millForm.RefreshSourcesQuiet();
        }

        public List<MeasuredFeature> GetLastFeatures()
        {
            List<MeasuredFeature> copy = new List<MeasuredFeature>();
            for (int i = 0; i < lastFeatures.Count; i++)
            {
                copy.Add(lastFeatures[i].Clone());
            }
            return copy;
        }

        public void OpenMillFormWithScanContour()
        {
            EnsureEmbeddedWorkspaceForm();
            SwitchTab(2);
            workspaceForm.TransferKmmFeatureToOperation(null);
        }

        public void OpenMillFormWithFeature(int featureId)
        {
            EnsureEmbeddedWorkspaceForm();
            SwitchTab(2);
            MeasuredFeature found = null;
            for (int i = 0; i < lastFeatures.Count; i++)
            {
                if (lastFeatures[i].Id == featureId) { found = lastFeatures[i]; break; }
            }
            if (found != null)
                workspaceForm.TransferKmmFeatureToOperation(found);
            else
                workspaceForm.TransferKmmFeatureToOperation(null);
        }

        public void RunUiSelfTest()
        {
            SwitchTab(1);
            Application.DoEvents();
            SelfTestSuite.RunAll(this, workspaceForm, scanForm, millForm);
        }

        [STAThread]
        public static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool selfTest = false;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--selftest-ui", StringComparison.OrdinalIgnoreCase))
                        selfTest = true;
                }
            }
            IsSelfTestRunning = selfTest;
            MainForm form = new MainForm();
            if (selfTest)
            {
                form.Shown += delegate {
                    System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
                    t.Interval = 120;
                    t.Tick += delegate {
                        t.Stop();
                        t.Dispose();
                        try
                        {
                            form.RunUiSelfTest();
                            Environment.Exit(0);
                        }
                        catch (Exception ex)
                        {
                            try
                            {
                                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "selftest_error.log"), ex.ToString(), Encoding.UTF8);
                            }
                            catch { }
                            Environment.Exit(2);
                        }
                    };
                    t.Start();
                };
            }
            Application.Run(form);
        }
    }

    public class BufferedPanel : Panel
    {
        public BufferedPanel()
        {
            this.DoubleBuffered = true;
            this.ResizeRedraw = true;
        }
    }

    public class ScanPoint
    {
        public string Label;
        public double X;
        public double Y;
        public double Z;
        public int FeatureId;
        public string DirTag;
        public double CompBallR;
        public ScanPoint(string label, double x, double y, double z)
        {
            Label = label; X = x; Y = y; Z = z; FeatureId = 1; DirTag = "MAN"; CompBallR = 0.0;
        }
        public ScanPoint(string label, double x, double y, double z, int featureId, string dirTag)
        {
            Label = label; X = x; Y = y; Z = z; FeatureId = featureId; DirTag = dirTag ?? "MAN"; CompBallR = 0.0;
        }
        public ScanPoint(string label, double x, double y, double z, int featureId, string dirTag, double compBallR)
        {
            Label = label; X = x; Y = y; Z = z; FeatureId = featureId; DirTag = dirTag ?? "MAN"; CompBallR = compBallR;
        }
    }

    public class CircleSlice
    {
        public double CenterX, CenterY, Z, Diameter, MaxErr;
        public int PointCount;

        public CircleSlice(double cx, double cy, double z, double diam, double maxErr, int pointCount)
        {
            CenterX = cx; CenterY = cy; Z = z; Diameter = diam; MaxErr = maxErr; PointCount = pointCount;
        }

        public CircleSlice Clone()
        {
            return new CircleSlice(CenterX, CenterY, Z, Diameter, MaxErr, PointCount);
        }
    }

    public class MeasuredFeature
    {
        public int Id;
        public string Name;
        public int Kind; // 0=Circle/Cylinder, 1=Rect/Edges, 2=Plane Z, 3=Contour
        public bool IsInternal;
        public bool Valid;
        public double CenterX, CenterY, ZTop, ZBottom;
        public double Diameter, WidthX, WidthY, MaxErr;
        public double MinX, MaxX, MinY, MaxY;
        public double AngleDeg = 0.0;
        public double PlaneTiltXDeg = 0.0;
        public double PlaneTiltYDeg = 0.0;
        public List<PointF> Corners = new List<PointF>();
        public int PointCount;
        public string SourceTag = "КИМ";
        public List<CircleSlice> Slices = new List<CircleSlice>();

        public MeasuredFeature(int id, string name, int kind, bool isInternal)
        {
            Id = id; Name = name; Kind = kind; IsInternal = isInternal;
        }

        public MeasuredFeature Clone()
        {
            MeasuredFeature f = new MeasuredFeature(Id, Name, Kind, IsInternal);
            f.Valid = Valid; f.CenterX = CenterX; f.CenterY = CenterY;
            f.ZTop = ZTop; f.ZBottom = ZBottom; f.Diameter = Diameter;
            f.WidthX = WidthX; f.WidthY = WidthY; f.MaxErr = MaxErr;
            f.MinX = MinX; f.MaxX = MaxX; f.MinY = MinY; f.MaxY = MaxY;
            f.AngleDeg = AngleDeg;
            f.PlaneTiltXDeg = PlaneTiltXDeg;
            f.PlaneTiltYDeg = PlaneTiltYDeg;
            for (int i = 0; i < Corners.Count; i++) f.Corners.Add(Corners[i]);
            f.PointCount = PointCount;
            f.SourceTag = SourceTag;
            for (int i = 0; i < Slices.Count; i++) f.Slices.Add(Slices[i].Clone());
            return f;
        }

        public static bool FitCircle2D(List<ScanPoint> pts, out double cx, out double cy, out double diam, out double maxErr)
        {
            cx = 0; cy = 0; diam = 0; maxErr = 0;
            if (pts == null || pts.Count < 2) return false;

            if (pts.Count == 2)
            {
                cx = (pts[0].X + pts[1].X) * 0.5;
                cy = (pts[0].Y + pts[1].Y) * 0.5;
                double dx = pts[1].X - pts[0].X;
                double dy = pts[1].Y - pts[0].Y;
                diam = Math.Sqrt(dx * dx + dy * dy);
                return (diam > 0.05);
            }

            // Taubin algebraic circle fit (unbiased on small arcs) shifted by centroid
            int n = pts.Count;
            double mx = 0, my = 0;
            for (int i = 0; i < n; i++) { mx += pts[i].X; my += pts[i].Y; }
            mx /= n; my /= n;

            double Mxx = 0, Myy = 0, Mxy = 0, Mxz = 0, Myz = 0, Mzz = 0;
            for (int i = 0; i < n; i++)
            {
                double u = pts[i].X - mx;
                double v = pts[i].Y - my;
                double z = u * u + v * v;
                Mxy += u * v;
                Mxx += u * u;
                Myy += v * v;
                Mxz += u * z;
                Myz += v * z;
                Mzz += z * z;
            }
            Mxx /= n; Myy /= n; Mxy /= n; Mxz /= n; Myz /= n; Mzz /= n;
            double Mz = Mxx + Myy;
            double Cov_xy = Mxx * Myy - Mxy * Mxy;
            if (Math.Abs(Cov_xy) > 1e-12)
            {
                double A3 = 4.0 * Mz;
                double A2 = -3.0 * Mz * Mz - Mzz;
                double A1 = Mzz * Mz + 4.0 * Cov_xy * Mz - Mxz * Mxz - Myz * Myz - Mz * Mz * Mz;
                double A0 = Mxz * Mxz * Myy + Myz * Myz * Mxx - Mzz * Cov_xy - 2.0 * Mxz * Myz * Mxy + Mz * Mz * Cov_xy;
                double A22 = A2 + A2;
                double A33 = A3 + A3 + A3;

                double xnew = 0.0;
                double ynew = 1e+20;
                bool converged = false;
                for (int iter = 0; iter < 20; iter++)
                {
                    double yold = ynew;
                    ynew = A0 + xnew * (A1 + xnew * (A2 + xnew * A3));
                    if (Math.Abs(ynew) > Math.Abs(yold))
                    {
                        xnew = 0.0;
                        break;
                    }
                    double Dy = A1 + xnew * (A22 + xnew * A33);
                    if (Math.Abs(Dy) < 1e-15) break;
                    double xold = xnew;
                    xnew = xold - ynew / Dy;
                    if (Math.Abs((xnew - xold) / (Math.Abs(xnew) + 1e-12)) < 1e-12)
                    {
                        converged = true;
                        break;
                    }
                    if (xnew < 0.0) xnew = 0.0;
                }
                double det = xnew * xnew - xnew * Mz + Cov_xy;
                if (converged && Math.Abs(det) > 1e-12)
                {
                    double uc = (Mxz * (Myy - xnew) - Myz * Mxy) / (2.0 * det);
                    double vc = (Myz * (Mxx - xnew) - Mxz * Mxy) / (2.0 * det);
                    double r2 = uc * uc + vc * vc + Mz;
                    if (r2 > 0 && !double.IsNaN(r2) && !double.IsInfinity(r2))
                    {
                        double r = Math.Sqrt(r2);
                        double candCx = mx + uc;
                        double candCy = my + vc;
                        double candDiam = 2.0 * r;
                        if (!double.IsNaN(candDiam) && !double.IsInfinity(candDiam) && candDiam > 0.05 && candDiam < 50000.0)
                        {
                            double maxE = 0;
                            for (int i = 0; i < n; i++)
                            {
                                double ri = Math.Sqrt((pts[i].X - candCx) * (pts[i].X - candCx) + (pts[i].Y - candCy) * (pts[i].Y - candCy));
                                double err = Math.Abs(ri - r);
                                if (err > maxE) maxE = err;
                            }
                            cx = candCx; cy = candCy; diam = candDiam; maxErr = maxE;
                            return true;
                        }
                    }
                }
            }

            // Fallback: Kasa least-squares circle fit
            double Suu = 0, Svv = 0, Suv = 0, Suuu = 0, Svvv = 0, Suvv = 0, Svuu = 0;
            for (int i = 0; i < n; i++)
            {
                double u = pts[i].X - mx;
                double v = pts[i].Y - my;
                Suu += u * u; Svv += v * v; Suv += u * v;
                Suuu += u * u * u; Svvv += v * v * v;
                Suvv += u * v * v; Svuu += v * u * u;
            }
            double kDet = Suu * Svv - Suv * Suv;
            if (Math.Abs(kDet) > 1e-6)
            {
                double b1 = 0.5 * (Suuu + Suvv);
                double b2 = 0.5 * (Svvv + Svuu);
                double uc = (b1 * Svv - b2 * Suv) / kDet;
                double vc = (b2 * Suu - b1 * Suv) / kDet;
                double r2 = uc * uc + vc * vc + (Suu + Svv) / n;
                if (r2 > 0 && !double.IsNaN(r2) && !double.IsInfinity(r2))
                {
                    double r = Math.Sqrt(r2);
                    double candCx = mx + uc;
                    double candCy = my + vc;
                    double candDiam = 2.0 * r;
                    if (!double.IsNaN(candDiam) && !double.IsInfinity(candDiam) && candDiam > 0.05 && candDiam < 50000.0)
                    {
                        double maxE = 0;
                        for (int i = 0; i < n; i++)
                        {
                            double ri = Math.Sqrt((pts[i].X - candCx) * (pts[i].X - candCx) + (pts[i].Y - candCy) * (pts[i].Y - candCy));
                            double err = Math.Abs(ri - r);
                            if (err > maxE) maxE = err;
                        }
                        cx = candCx; cy = candCy; diam = candDiam; maxErr = maxE;
                        return true;
                    }
                }
            }

            // Fallback for collinear points: farthest pair defines diameter
            double bestD2 = 0;
            int bi = 0, bj = 1;
            for (int i = 0; i < pts.Count; i++)
            {
                for (int j = i + 1; j < pts.Count; j++)
                {
                    double dx = pts[j].X - pts[i].X;
                    double dy = pts[j].Y - pts[i].Y;
                    double d2 = dx * dx + dy * dy;
                    if (d2 > bestD2) { bestD2 = d2; bi = i; bj = j; }
                }
            }
            if (bestD2 > 0.0025)
            {
                cx = (pts[bi].X + pts[bj].X) * 0.5;
                cy = (pts[bi].Y + pts[bj].Y) * 0.5;
                diam = Math.Sqrt(bestD2);
                maxErr = 0;
                return (diam > 0.05);
            }
            return false;
        }

        private static bool FitCircleWithRadialComp(List<ScanPoint> pts, bool isInternal, out double cx, out double cy, out double diam, out double maxErr)
        {
            cx = 0; cy = 0; diam = 0; maxErr = 0;
            if (pts == null || pts.Count < 2) return false;
            double compRSum = 0.0;
            int compCount = 0;
            List<ScanPoint> ballPts = new List<ScanPoint>(pts.Count);
            for (int i = 0; i < pts.Count; i++)
            {
                ScanPoint p = pts[i];
                double r = p.CompBallR;
                if (r > 1e-6 && (p.DirTag == "X+" || p.DirTag == "X-" || p.DirTag == "Y+" || p.DirTag == "Y-"))
                {
                    double bx = p.X, by = p.Y;
                    if (p.DirTag == "X+") bx -= r;
                    else if (p.DirTag == "X-") bx += r;
                    else if (p.DirTag == "Y+") by -= r;
                    else if (p.DirTag == "Y-") by += r;
                    ballPts.Add(new ScanPoint(p.Label, bx, by, p.Z, p.FeatureId, p.DirTag, 0.0));
                    compRSum += r;
                    compCount++;
                }
                else
                {
                    ballPts.Add(p);
                }
            }
            if (compCount == pts.Count && compCount > 0)
            {
                double avgR = compRSum / compCount;
                double bcx, bcy, bdiam, berr;
                if (!FitCircle2D(ballPts, out bcx, out bcy, out bdiam, out berr)) return false;
                double finalDiam = isInternal ? (bdiam + 2.0 * avgR) : (bdiam - 2.0 * avgR);
                if (finalDiam <= 0.05) return false;
                cx = bcx; cy = bcy; diam = finalDiam; maxErr = berr;
                return true;
            }
            return FitCircle2D(pts, out cx, out cy, out diam, out maxErr);
        }

        private static bool FitPlaneLSQ(List<ScanPoint> pts, out double a, out double b, out double c, out double flatness)
        {
            a = 0; b = 0; c = 0; flatness = 0;
            if (pts == null || pts.Count < 3) return false;
            int n = pts.Count;
            double mx = 0, my = 0, mz = 0;
            for (int i = 0; i < n; i++) { mx += pts[i].X; my += pts[i].Y; mz += pts[i].Z; }
            mx /= n; my /= n; mz /= n;

            double Sxx = 0, Sxy = 0, Syy = 0, Sxz = 0, Syz = 0;
            for (int i = 0; i < n; i++)
            {
                double u = pts[i].X - mx;
                double v = pts[i].Y - my;
                double w = pts[i].Z - mz;
                Sxx += u * u; Sxy += u * v; Syy += v * v;
                Sxz += u * w; Syz += v * w;
            }
            double det = Sxx * Syy - Sxy * Sxy;
            if (Math.Abs(det) < 1e-8) return false;
            a = (Sxz * Syy - Syz * Sxy) / det;
            b = (Sxx * Syz - Sxy * Sxz) / det;
            c = mz - a * mx - b * my;

            double rMin = double.MaxValue, rMax = double.MinValue;
            double norm = Math.Sqrt(1.0 + a * a + b * b);
            for (int i = 0; i < n; i++)
            {
                double resid = (pts[i].Z - (a * pts[i].X + b * pts[i].Y + c)) / norm;
                if (resid < rMin) rMin = resid;
                if (resid > rMax) rMax = resid;
            }
            flatness = rMax - rMin;
            return true;
        }

        public void Recalculate(List<ScanPoint> allPts)
        {
            List<ScanPoint> pts = new List<ScanPoint>();
            if (allPts != null)
            {
                for (int i = 0; i < allPts.Count; i++)
                {
                    if (allPts[i].FeatureId == Id) pts.Add(allPts[i]);
                }
            }

            PointCount = pts.Count;
            Valid = false;
            Slices.Clear();
            CenterX = 0; CenterY = 0; ZTop = 0; ZBottom = 0;
            Diameter = 0; WidthX = 0; WidthY = 0; MaxErr = 0;
            MinX = 0; MaxX = 0; MinY = 0; MaxY = 0;
            AngleDeg = 0.0;
            PlaneTiltXDeg = 0.0;
            PlaneTiltYDeg = 0.0;
            Corners.Clear();
            if (pts.Count == 0) return;

            MinX = MaxX = pts[0].X;
            MinY = MaxY = pts[0].Y;
            ZTop = ZBottom = pts[0].Z;
            double sumX = pts[0].X, sumY = pts[0].Y, sumZ = pts[0].Z;
            for (int i = 1; i < pts.Count; i++)
            {
                ScanPoint p = pts[i];
                if (p.X < MinX) MinX = p.X; if (p.X > MaxX) MaxX = p.X;
                if (p.Y < MinY) MinY = p.Y; if (p.Y > MaxY) MaxY = p.Y;
                if (p.Z > ZTop) ZTop = p.Z; if (p.Z < ZBottom) ZBottom = p.Z;
                sumX += p.X; sumY += p.Y; sumZ += p.Z;
            }
            WidthX = MaxX - MinX;
            WidthY = MaxY - MinY;

            if (Kind == 0)
            {
                List<ScanPoint> xyPts = new List<ScanPoint>();
                for (int i = 0; i < pts.Count; i++)
                {
                    if (pts[i].DirTag != "Z-") xyPts.Add(pts[i]);
                }
                if (xyPts.Count == 0) xyPts = pts;

                // Cluster XY points by Z level (0.5 mm tolerance)
                List<ScanPoint> sorted = new List<ScanPoint>(xyPts);
                sorted.Sort(delegate(ScanPoint a, ScanPoint b) { return a.Z.CompareTo(b.Z); });

                List<ScanPoint> curLayer = new List<ScanPoint>();
                double layerZSum = 0;
                for (int i = 0; i < sorted.Count; i++)
                {
                    ScanPoint p = sorted[i];
                    if (curLayer.Count == 0)
                    {
                        curLayer.Add(p);
                        layerZSum = p.Z;
                    }
                    else
                    {
                        double layerMeanZ = layerZSum / curLayer.Count;
                        if (Math.Abs(p.Z - layerMeanZ) <= 0.5)
                        {
                            curLayer.Add(p);
                            layerZSum += p.Z;
                        }
                        else
                        {
                            if (curLayer.Count >= 2)
                            {
                                double scx, scy, sd, se;
                                if (FitCircleWithRadialComp(curLayer, IsInternal, out scx, out scy, out sd, out se))
                                    Slices.Add(new CircleSlice(scx, scy, layerMeanZ, sd, se, curLayer.Count));
                            }
                            curLayer.Clear();
                            curLayer.Add(p);
                            layerZSum = p.Z;
                        }
                    }
                }
                if (curLayer.Count >= 2)
                {
                    double layerMeanZ = layerZSum / curLayer.Count;
                    double scx, scy, sd, se;
                    if (FitCircleWithRadialComp(curLayer, IsInternal, out scx, out scy, out sd, out se))
                        Slices.Add(new CircleSlice(scx, scy, layerMeanZ, sd, se, curLayer.Count));
                }

                // Fallback: if no Z-layer had >= 2 valid points, fit all xyPts together
                if (Slices.Count == 0)
                {
                    double scx, scy, sd, se;
                    if (FitCircleWithRadialComp(xyPts, IsInternal, out scx, out scy, out sd, out se))
                    {
                        double mz = 0;
                        for (int i = 0; i < xyPts.Count; i++) mz += xyPts[i].Z;
                        mz /= xyPts.Count;
                        Slices.Add(new CircleSlice(scx, scy, mz, sd, se, xyPts.Count));
                    }
                }

                if (Slices.Count > 0)
                {
                    double sCx = 0, sCy = 0, sD = 0, maxE = 0;
                    double minD = Slices[0].Diameter, maxD = Slices[0].Diameter;
                    for (int i = 0; i < Slices.Count; i++)
                    {
                        sCx += Slices[i].CenterX;
                        sCy += Slices[i].CenterY;
                        sD += Slices[i].Diameter;
                        if (Slices[i].MaxErr > maxE) maxE = Slices[i].MaxErr;
                        if (Slices[i].Diameter < minD) minD = Slices[i].Diameter;
                        if (Slices[i].Diameter > maxD) maxD = Slices[i].Diameter;
                    }
                    CenterX = sCx / Slices.Count;
                    CenterY = sCy / Slices.Count;
                    Diameter = sD / Slices.Count;
                    MaxErr = Math.Max(maxE, (maxD - minD) * 0.5);
                    Valid = true;
                }
            }
            else if (Kind == 1)
            {
                List<ScanPoint> xyPts = new List<ScanPoint>();
                List<ScanPoint> crnPts = new List<ScanPoint>();
                for (int i = 0; i < pts.Count; i++)
                {
                    if (pts[i].DirTag != "Z-")
                    {
                        xyPts.Add(pts[i]);
                        if (pts[i].DirTag == "CRN") crnPts.Add(pts[i]);
                    }
                }
                if (crnPts.Count >= 3)
                {
                    // Identify corners by explicit dialog labels: Угол1=BL(X-Y-), Угол2=TR(X+Y+), Угол3=BR(X+Y-), Угол4=TL(X-Y+)
                    ScanPoint c1 = null, c2 = null, c3 = null, c4 = null;
                    for (int i = 0; i < crnPts.Count; i++)
                    {
                        string lbl = crnPts[i].Label ?? "";
                        if (lbl == "Угол1") c1 = crnPts[i];
                        else if (lbl == "Угол2") c2 = crnPts[i];
                        else if (lbl == "Угол3") c3 = crnPts[i];
                        else if (lbl == "Угол4") c4 = crnPts[i];
                    }
                    double ux = 0, uy = 0, vx = 0, vy = 0;
                    double cxSum = 0, cySum = 0;
                    bool solvedByLabels = false;

                    if (c1 != null && c2 != null && c3 != null && c4 != null)
                    {
                        ux = ((c3.X - c1.X) + (c2.X - c4.X)) * 0.5;
                        uy = ((c3.Y - c1.Y) + (c2.Y - c4.Y)) * 0.5;
                        vx = ((c2.X - c3.X) + (c4.X - c1.X)) * 0.5;
                        vy = ((c2.Y - c3.Y) + (c4.Y - c1.Y)) * 0.5;
                        cxSum = (c1.X + c2.X + c3.X + c4.X) * 0.25;
                        cySum = (c1.Y + c2.Y + c3.Y + c4.Y) * 0.25;
                        solvedByLabels = true;
                    }
                    else if (c1 != null && c2 != null && c3 != null)
                    {
                        ux = c3.X - c1.X; uy = c3.Y - c1.Y;
                        vx = c2.X - c3.X; vy = c2.Y - c3.Y;
                        cxSum = (c1.X + c2.X) * 0.5;
                        cySum = (c1.Y + c2.Y) * 0.5;
                        solvedByLabels = true;
                    }
                    else if (c1 != null && c2 != null && c4 != null)
                    {
                        ux = c2.X - c4.X; uy = c2.Y - c4.Y;
                        vx = c4.X - c1.X; vy = c4.Y - c1.Y;
                        cxSum = (c1.X + c2.X) * 0.5;
                        cySum = (c1.Y + c2.Y) * 0.5;
                        solvedByLabels = true;
                    }
                    else if (c1 != null && c3 != null && c4 != null)
                    {
                        ux = c3.X - c1.X; uy = c3.Y - c1.Y;
                        vx = c4.X - c1.X; vy = c4.Y - c1.Y;
                        cxSum = (c3.X + c4.X) * 0.5;
                        cySum = (c3.Y + c4.Y) * 0.5;
                        solvedByLabels = true;
                    }
                    else if (c2 != null && c3 != null && c4 != null)
                    {
                        ux = c2.X - c4.X; uy = c2.Y - c4.Y;
                        vx = c2.X - c3.X; vy = c2.Y - c3.Y;
                        cxSum = (c3.X + c4.X) * 0.5;
                        cySum = (c3.Y + c4.Y) * 0.5;
                        solvedByLabels = true;
                    }

                    if (solvedByLabels)
                    {
                        double wxLen = Math.Sqrt(ux * ux + uy * uy);
                        double wyLen = Math.Sqrt(vx * vx + vy * vy);
                        double ang = (wxLen > 1e-4) ? Math.Atan2(uy, ux) : 0.0;
                        WidthX = wxLen;
                        WidthY = wyLen;
                        CenterX = cxSum;
                        CenterY = cySum;
                        AngleDeg = ang * 180.0 / Math.PI;
                        double ca = Math.Cos(ang), sa = Math.Sin(ang);
                        double hx = WidthX * 0.5, hy = WidthY * 0.5;
                        double[] lx = new double[] { -hx, hx, hx, -hx };
                        double[] ly = new double[] { -hy, -hy, hy, hy };
                        MinX = double.MaxValue; MaxX = double.MinValue;
                        MinY = double.MaxValue; MaxY = double.MinValue;
                        for (int k = 0; k < 4; k++)
                        {
                            double wx = CenterX + lx[k] * ca - ly[k] * sa;
                            double wy = CenterY + lx[k] * sa + ly[k] * ca;
                            Corners.Add(new PointF((float)wx, (float)wy));
                            if (wx < MinX) MinX = wx; if (wx > MaxX) MaxX = wx;
                            if (wy < MinY) MinY = wy; if (wy > MaxY) MaxY = wy;
                        }
                        Valid = (WidthX > 0.01 && WidthY > 0.01);
                    }
                    else
                    {
                        // Fallback for unlabeled CRN points: use edge p0 -> p1 direction
                        double dx = crnPts[1].X - crnPts[0].X;
                        double dy = crnPts[1].Y - crnPts[0].Y;
                        double len = Math.Sqrt(dx * dx + dy * dy);
                        double ang = (len > 1e-4) ? Math.Atan2(dy, dx) : 0.0;
                        double ca = Math.Cos(-ang), sa = Math.Sin(-ang);
                        double uMin = double.MaxValue, uMax = double.MinValue;
                        double vMin = double.MaxValue, vMax = double.MinValue;
                        for (int i = 0; i < crnPts.Count; i++)
                        {
                            double u = crnPts[i].X * ca - crnPts[i].Y * sa;
                            double v = crnPts[i].X * sa + crnPts[i].Y * ca;
                            if (u < uMin) uMin = u; if (u > uMax) uMax = u;
                            if (v < vMin) vMin = v; if (v > vMax) vMax = v;
                        }
                        WidthX = uMax - uMin;
                        WidthY = vMax - vMin;
                        double cu = (uMin + uMax) * 0.5;
                        double cv = (vMin + vMax) * 0.5;
                        double ca2 = Math.Cos(ang), sa2 = Math.Sin(ang);
                        CenterX = cu * ca2 - cv * sa2;
                        CenterY = cu * sa2 + cv * ca2;
                        AngleDeg = ang * 180.0 / Math.PI;
                        double[] us = new double[] { uMin, uMax, uMax, uMin };
                        double[] vs = new double[] { vMin, vMin, vMax, vMax };
                        MinX = double.MaxValue; MaxX = double.MinValue;
                        MinY = double.MaxValue; MaxY = double.MinValue;
                        for (int k = 0; k < 4; k++)
                        {
                            double wx = us[k] * ca2 - vs[k] * sa2;
                            double wy = us[k] * sa2 + vs[k] * ca2;
                            Corners.Add(new PointF((float)wx, (float)wy));
                            if (wx < MinX) MinX = wx; if (wx > MaxX) MaxX = wx;
                            if (wy < MinY) MinY = wy; if (wy > MaxY) MaxY = wy;
                        }
                        Valid = (WidthX > 0.01 && WidthY > 0.01);
                    }
                }
                else if (xyPts.Count >= 2)
                {
                    MinX = MaxX = xyPts[0].X;
                    MinY = MaxY = xyPts[0].Y;
                    for (int i = 1; i < xyPts.Count; i++)
                    {
                        if (xyPts[i].X < MinX) MinX = xyPts[i].X;
                        if (xyPts[i].X > MaxX) MaxX = xyPts[i].X;
                        if (xyPts[i].Y < MinY) MinY = xyPts[i].Y;
                        if (xyPts[i].Y > MaxY) MaxY = xyPts[i].Y;
                    }
                    WidthX = MaxX - MinX;
                    WidthY = MaxY - MinY;
                    CenterX = (MinX + MaxX) * 0.5;
                    CenterY = (MinY + MaxY) * 0.5;
                    AngleDeg = 0.0;
                    Corners.Add(new PointF((float)MinX, (float)MinY));
                    Corners.Add(new PointF((float)MaxX, (float)MinY));
                    Corners.Add(new PointF((float)MaxX, (float)MaxY));
                    Corners.Add(new PointF((float)MinX, (float)MaxY));
                    Valid = (WidthX > 0.01 && WidthY > 0.01);
                }
                else
                {
                    CenterX = (MinX + MaxX) * 0.5;
                    CenterY = (MinY + MaxY) * 0.5;
                    Valid = false;
                }
            }
            else if (Kind == 2)
            {
                CenterX = sumX / pts.Count;
                CenterY = sumY / pts.Count;
                double avgZ = sumZ / pts.Count;
                double pa, pb, pc, flat;
                if (pts.Count >= 3 && FitPlaneLSQ(pts, out pa, out pb, out pc, out flat))
                {
                    MaxErr = flat;
                    PlaneTiltXDeg = Math.Atan(pa) * 180.0 / Math.PI;
                    PlaneTiltYDeg = Math.Atan(pb) * 180.0 / Math.PI;
                }
                else
                {
                    MaxErr = ZTop - ZBottom;
                    PlaneTiltXDeg = 0.0;
                    PlaneTiltYDeg = 0.0;
                }
                ZTop = avgZ;
                Valid = true;
            }
            else if (Kind == 3)
            {
                CenterX = (MinX + MaxX) * 0.5;
                CenterY = (MinY + MaxY) * 0.5;
                Valid = (pts.Count >= 2);
            }
        }

        public string KindShort()
        {
            if (Kind == 0) return IsInternal ? "Отв." : "Вал";
            if (Kind == 1) return IsInternal ? "Карман" : "Прям.";
            if (Kind == 2) return "Плоск.Z";
            return "Контур";
        }

        public string SummaryText()
        {
            if (PointCount == 0) return Name + ": нет точек";
            if (!Valid) return Name + ": нужно больше точек (" + PointCount + ")";
            if (Kind == 0)
            {
                if (Slices.Count > 1)
                {
                    double minD = Slices[0].Diameter, maxD = Slices[0].Diameter;
                    for (int i = 1; i < Slices.Count; i++)
                    {
                        if (Slices[i].Diameter < minD) minD = Slices[i].Diameter;
                        if (Slices[i].Diameter > maxD) maxD = Slices[i].Diameter;
                    }
                    return string.Format(CultureInfo.InvariantCulture,
                        "{0} ур. Z: Ø{1:0.00}..Ø{2:0.00} @ X{3:0.00} Y{4:0.00}",
                        Slices.Count, minD, maxD, CenterX, CenterY);
                }
                return string.Format(CultureInfo.InvariantCulture,
                    "Ø{0:0.00} @ X{1:0.00} Y{2:0.00} Z{3:0.0}..{4:0.0} (e={5:0.00})",
                    Diameter, CenterX, CenterY, ZTop, ZBottom, MaxErr);
            }
            if (Kind == 1)
            {
                if (Math.Abs(AngleDeg) > 0.05)
                    return string.Format(CultureInfo.InvariantCulture,
                        "{0:0.00}x{1:0.00} @ X{2:0.00} Y{3:0.00} ∠{4:0.0}°",
                        WidthX, WidthY, CenterX, CenterY, AngleDeg);
                return string.Format(CultureInfo.InvariantCulture,
                    "{0:0.00}x{1:0.00} @ X{2:0.00} Y{3:0.00}",
                    WidthX, WidthY, CenterX, CenterY);
            }
            if (Kind == 2)
            {
                if (Math.Abs(PlaneTiltXDeg) > 0.01 || Math.Abs(PlaneTiltYDeg) > 0.01)
                    return string.Format(CultureInfo.InvariantCulture,
                        "Z={0:0.000} (плоск.={1:0.000}, ∠X={2:+0.00;-0.00;0}°, ∠Y={3:+0.00;-0.00;0}°)",
                        ZTop, MaxErr, PlaneTiltXDeg, PlaneTiltYDeg);
                return string.Format(CultureInfo.InvariantCulture,
                    "Z={0:0.000} (dZ={1:0.000})", ZTop, MaxErr);
            }
            return string.Format(CultureInfo.InvariantCulture,
                "{0} т. @ {1:0.0}x{2:0.0}", PointCount, WidthX, WidthY);
        }
    }

    public class ScanForm : Form
    {
        private MainForm main;
        private bool hostedMode = false;
        private List<ScanPoint> points = new List<ScanPoint>();
        private List<MeasuredFeature> features = new List<MeasuredFeature>();
        private int nextFeatureId = 1;
        private bool suppressFeatEvent = false;

        public event EventHandler ScanDataChanged;
        public event Action<MeasuredFeature> TransferToWorkpieceRequested;
        public event Action<MeasuredFeature> TransferToProjectRequested;

        private SplitContainer splitScan;
        private Panel pnlLeftScroll;
        private FlowLayoutPanel pnlScanBottom;
        private GroupBox gbMan, gbGrid;
        private Label lblDelta, lblGridCount, lblProgress, lblFeatSummary;
        private TextBox tbSizeX, tbSizeY, tbStepX, tbStepY, tbSafeZ, tbJogStep;
        private ComboBox cbFeature, cbNewFeatKind, cbViewMode;
        private CheckBox chkFeatInternal, chkCompR, chkZExag, chkJogMode;
        private ListView lvPoints;
        private Button btnDirYp, btnDirYm, btnDirXm, btnDirXp, btnDirZm, btnDirZp, btnCompStop, btnAddCur, btnAuto4, btnCorners;
        private Button btnGridStart, btnGridStop;
        private BufferedPanel pnlScanPlot;

        private double viewYaw = -0.65;
        private double viewPitch = 0.50;
        private double scanZoom = 1.0, scanPanX = 0.0, scanPanY = 0.0;
        private bool isDragging3D = false, isPanningScan = false;
        private bool scanSplitterInit = false;
        private Point dragStartPt, lastScanPanPt;
        private System.Windows.Forms.Timer uiTimer;
        private volatile bool scanStopRequested = false;
        private volatile bool isScanning = false;
        private Button btnDelFeat, btnNewFeat, btnDelPt, btnClrPts, btnSetZero, btnToMill, btnToWorkpiece, btnToProject;
        private ToolTip scanTip = new ToolTip();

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

        public MeasuredFeature ActiveFeature { get { return GetActiveFeature(); } }
        public List<ScanPoint> Points { get { return points; } }
        public List<MeasuredFeature> Features { get { return features; } }

        private static readonly Color[] FeatColors = new Color[] {
            Color.FromArgb(80, 220, 255),
            Color.FromArgb(126, 231, 135),
            Color.FromArgb(255, 195, 85),
            Color.FromArgb(235, 135, 255),
            Color.FromArgb(255, 120, 120),
            Color.FromArgb(165, 240, 210)
        };
        // Cached GDI brushes for FeatColors to avoid allocating/disposing a SolidBrush per point/feature on redraw.
        private static readonly Brush[] FeatBrushes = CreateFeatBrushes();

        private static Brush[] CreateFeatBrushes()
        {
            Brush[] arr = new Brush[FeatColors.Length];
            for (int i = 0; i < FeatColors.Length; i++)
                arr[i] = new SolidBrush(FeatColors[i]);
            return arr;
        }

        public ScanForm(MainForm owner)
        {
            main = owner;
            List<ScanPoint> prevPts = main.GetLastScanPoints();
            List<MeasuredFeature> prevFeats = main.GetLastFeatures();
            if (prevPts != null && prevPts.Count > 0) points = prevPts;
            if (prevFeats != null && prevFeats.Count > 0)
            {
                for (int i = 0; i < prevFeats.Count; i++)
                {
                    if (prevFeats[i].SourceTag != "3D-Щуп")
                        features.Add(prevFeats[i]);
                }
            }

            if (features.Count == 0)
            {
                features.Add(new MeasuredFeature(1, "Элемент #1 (Отв.)", 0, true));
                nextFeatureId = 2;
            }
            else
            {
                int maxId = 0;
                for (int i = 0; i < features.Count; i++) if (features[i].Id > maxId) maxId = features[i].Id;
                nextFeatureId = maxId + 1;
            }

            InitScanUI();
            UpdateGridCount();
            RefreshAllFeaturesAndUI();
        }

        private void SafeBeginInvoke(MethodInvoker action)
        {
            if (this.IsDisposed || !this.IsHandleCreated) return;
            try { this.BeginInvoke(action); } catch { }
        }

        public void RequestStop()
        {
            scanStopRequested = true;
        }

        public void StopAndDispose()
        {
            scanStopRequested = true;
            if (uiTimer != null)
            {
                uiTimer.Stop();
                uiTimer.Dispose();
                uiTimer = null;
            }
            if (scanTip != null)
            {
                scanTip.Dispose();
                scanTip = null;
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            StopAndDispose();
            base.OnFormClosing(e);
        }

        private void ApplyHostedModeLayout()
        {
            if (splitScan == null) return;
            splitScan.Panel2Collapsed = hostedMode;
            if (btnToMill != null) btnToMill.Visible = !hostedMode;
            if (btnToWorkpiece != null) btnToWorkpiece.Visible = hostedMode;
            if (btnToProject != null) btnToProject.Visible = hostedMode;

            if (hostedMode)
            {
                int cw = Math.Max(318, (pnlLeftScroll != null ? pnlLeftScroll.ClientSize.Width : 346) - 18);
                if (gbMan != null) { gbMan.Location = new Point(8, 6); gbMan.Size = new Size(cw, 208); gbMan.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; }
                if (gbGrid != null) { gbGrid.Location = new Point(8, 220); gbGrid.Size = new Size(cw, 196); gbGrid.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; }
                if (lvPoints != null)
                {
                    lvPoints.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
                    lvPoints.Location = new Point(8, 422);
                    int lh = (pnlLeftScroll != null ? pnlLeftScroll.ClientSize.Height : 600) - 430;
                    lvPoints.Size = new Size(cw, Math.Max(140, lh));
                }
                if (pnlScanBottom != null) pnlScanBottom.Height = 76;
            }
            else
            {
                if (gbMan != null) { gbMan.Location = new Point(8, 8); gbMan.Size = new Size(330, 208); }
                if (gbGrid != null) { gbGrid.Location = new Point(344, 8); gbGrid.Size = new Size(330, 208); gbGrid.Anchor = AnchorStyles.Top | AnchorStyles.Left; }
                if (lvPoints != null)
                {
                    lvPoints.Location = new Point(8, 224);
                    lvPoints.Size = new Size(Math.Max(330, splitScan.Panel1.ClientSize.Width - 16), Math.Max(140, splitScan.Panel1.ClientSize.Height - 280));
                    lvPoints.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
                }
                if (pnlScanBottom != null) pnlScanBottom.Height = 46;
            }
            ResizeLvPointsLastColumn();
        }

        private void InitScanUI()
        {
            this.Text = "КИМ-обмер элементов + 2D/3D сборка детали (NcStudio 5.5.60)";
            this.Size = new Size(1160, 650);
            this.MinimumSize = new Size(340, 320);
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = Color.FromArgb(22, 26, 34);
            this.ForeColor = Color.FromArgb(230, 234, 240);
            this.Font = new Font("Segoe UI", 8.8F);

            // === SPLIT CONTAINER ===
            splitScan = new SplitContainer();
            splitScan.Size = new Size(1100, 580);
            splitScan.Dock = DockStyle.Fill;
            splitScan.Orientation = Orientation.Vertical;
            splitScan.SplitterWidth = 6;
            splitScan.BackColor = Color.FromArgb(22, 26, 34);
            splitScan.SizeChanged += delegate {
                if (!hostedMode && !scanSplitterInit && splitScan.Width >= 600)
                {
                    scanSplitterInit = true;
                    try { splitScan.SplitterDistance = Math.Max(360, Math.Min(730, splitScan.Width - 300)); } catch { }
                }
                ResizeLvPointsLastColumn();
            };
            splitScan.SplitterMoved += delegate { ResizeLvPointsLastColumn(); };
            this.Controls.Add(splitScan);

            pnlLeftScroll = new Panel();
            pnlLeftScroll.Dock = DockStyle.Fill;
            pnlLeftScroll.AutoScroll = true;
            pnlLeftScroll.BackColor = Color.FromArgb(22, 26, 34);
            pnlLeftScroll.Padding = new Padding(0, 0, 0, 8);

            // === Group 1: Feature-Based CMM + Compass Probe Pad (330 px clean layout) ===
            gbMan = new GroupBox();
            gbMan.Text = "КИМ-обмер элементов и компас-щуп (DLL)";
            gbMan.ForeColor = Color.FromArgb(96, 165, 250);
            gbMan.Location = new Point(8, 6);
            gbMan.Size = new Size(330, 208);
            gbMan.BackColor = Color.FromArgb(31, 37, 50);
            pnlLeftScroll.Controls.Add(gbMan);

            cbFeature = new ComboBox();
            cbFeature.DropDownStyle = ComboBoxStyle.DropDownList;
            cbFeature.Location = new Point(8, 20);
            cbFeature.Size = new Size(282, 22);
            cbFeature.BackColor = Color.FromArgb(22, 25, 32);
            cbFeature.ForeColor = Color.White;
            cbFeature.SelectedIndexChanged += delegate {
                if (!suppressFeatEvent) RefreshFeatureSummary();
            };

            btnDelFeat = new Button();
            btnDelFeat.Text = "X";
            btnDelFeat.AccessibleName = "Удалить элемент КИМ";
            btnDelFeat.Location = new Point(294, 19);
            btnDelFeat.Size = new Size(28, 24);
            btnDelFeat.BackColor = Color.FromArgb(95, 45, 52);
            btnDelFeat.ForeColor = Color.White;
            btnDelFeat.FlatStyle = FlatStyle.Flat;
            btnDelFeat.Click += BtnDelFeature_Click;
            scanTip.SetToolTip(btnDelFeat, "Удалить выбранный элемент и все его точки.");

            cbNewFeatKind = new ComboBox();
            cbNewFeatKind.DropDownStyle = ComboBoxStyle.DropDownList;
            cbNewFeatKind.Location = new Point(8, 48);
            cbNewFeatKind.Size = new Size(142, 22);
            cbNewFeatKind.BackColor = Color.FromArgb(22, 25, 32);
            cbNewFeatKind.ForeColor = Color.White;
            cbNewFeatKind.Items.AddRange(new object[] {
                "Окружность / Цилиндр",
                "Прямоугольник / Кромки",
                "Плоскость Z",
                "Контур XY"
            });
            cbNewFeatKind.SelectedIndex = 0;

            chkFeatInternal = new CheckBox();
            chkFeatInternal.Text = "Внутр.";
            chkFeatInternal.Checked = true;
            chkFeatInternal.Location = new Point(154, 50);
            chkFeatInternal.Size = new Size(62, 20);
            chkFeatInternal.ForeColor = Color.LightGray;

            btnNewFeat = new Button();
            btnNewFeat.Text = "+ Новый эл.";
            btnNewFeat.Location = new Point(218, 47);
            btnNewFeat.Size = new Size(104, 24);
            btnNewFeat.BackColor = Color.FromArgb(35, 134, 54);
            btnNewFeat.ForeColor = Color.White;
            btnNewFeat.FlatStyle = FlatStyle.Flat;
            btnNewFeat.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            btnNewFeat.Click += BtnNewFeature_Click;

            btnDirYp = MakeCompassBtn("↑ Y+", 66, 78, 56, 25, Color.FromArgb(31, 92, 168));
            btnDirYp.Click += delegate { RunDirectionalTouch("Y", 1); };

            btnDirZp = MakeCompassBtn("▲ Z+", 126, 78, 56, 25, Color.FromArgb(52, 92, 74));
            btnDirZp.Click += delegate { RunDirectionalJog("Z", 1); };

            btnDirXm = MakeCompassBtn("← X-", 8, 106, 54, 25, Color.FromArgb(31, 92, 168));
            btnDirXm.Click += delegate { RunDirectionalTouch("X", -1); };

            btnDirZm = MakeCompassBtn("▼ Z-", 66, 106, 56, 25, Color.FromArgb(148, 86, 24));
            btnDirZm.Click += delegate { RunDirectionalTouch("Z", -1); };

            btnDirXp = MakeCompassBtn("X+ →", 126, 106, 56, 25, Color.FromArgb(31, 92, 168));
            btnDirXp.Click += delegate { RunDirectionalTouch("X", 1); };

            btnCompStop = MakeCompassBtn("СТОП", 8, 134, 54, 25, Color.FromArgb(168, 42, 42));
            btnCompStop.Click += delegate {
                scanStopRequested = true;
                lblDelta.Text = "СТОП отправлен!";
                main.TriggerEmergencyStopAll();
            };

            btnDirYm = MakeCompassBtn("↓ Y-", 66, 134, 56, 25, Color.FromArgb(31, 92, 168));
            btnDirYm.Click += delegate { RunDirectionalTouch("Y", -1); };

            btnAuto4 = MakeCompassBtn("Авто 4т.", 126, 134, 56, 25, Color.FromArgb(35, 118, 72));
            btnAuto4.Font = new Font("Segoe UI", 7.6F, FontStyle.Bold);
            btnAuto4.Click += BtnAuto4Touch_Click;

            btnDirYp.AccessibleName = "Касание или переезд Y плюс";
            btnDirYm.AccessibleName = "Касание или переезд Y минус";
            btnDirXm.AccessibleName = "Касание или переезд X минус";
            btnDirXp.AccessibleName = "Касание или переезд X плюс";
            btnDirZp.AccessibleName = "Поднять Z вверх";
            btnDirZm.AccessibleName = "Касание Z вниз";
            btnCompStop.AccessibleName = "Экстренный стоп щупа";
            btnAuto4.AccessibleName = "Автоматический обмер по 4 точкам";
            scanTip.SetToolTip(btnDirYp, "Касание по Y+ (или переезд, если включён флажок «Переезд»)");
            scanTip.SetToolTip(btnDirYm, "Касание по Y- (или переезд, если включён флажок «Переезд»)");
            scanTip.SetToolTip(btnDirXm, "Касание по X- (или переезд, если включён флажок «Переезд»)");
            scanTip.SetToolTip(btnDirXp, "Касание по X+ (или переезд, если включён флажок «Переезд»)");
            scanTip.SetToolTip(btnDirZp, "Поднять щуп по Z+");
            scanTip.SetToolTip(btnDirZm, "Касание поверхности по Z-");
            scanTip.SetToolTip(btnCompStop, "Немедленно остановить движение и цикл щупа");
            scanTip.SetToolTip(btnAuto4, "Автоматически замерить 4 точки элемента (±X, ±Y)");
            scanTip.SetToolTip(chkFeatInternal, "Внутренний элемент (отверстие/карман) или наружный (вал/бобышка)");
            scanTip.SetToolTip(btnNewFeat, "Создать новый измеряемый элемент КИМ");

            chkJogMode = new CheckBox();
            chkJogMode.Text = "Переезд, мм:";
            chkJogMode.Checked = false;
            chkJogMode.Location = new Point(188, 77);
            chkJogMode.Size = new Size(92, 20);
            chkJogMode.Font = new Font("Segoe UI", 7.6F);
            chkJogMode.ForeColor = Color.FromArgb(255, 209, 102);

            tbJogStep = new TextBox();
            tbJogStep.Text = "10";
            tbJogStep.Location = new Point(282, 76);
            tbJogStep.Size = new Size(40, 21);
            tbJogStep.BackColor = Color.FromArgb(22, 25, 32);
            tbJogStep.ForeColor = Color.White;
            tbJogStep.BorderStyle = BorderStyle.FixedSingle;

            chkCompR = new CheckBox();
            chkCompR.Text = "Учет R (±D/2)";
            chkCompR.Checked = true;
            chkCompR.Location = new Point(188, 99);
            chkCompR.Size = new Size(134, 19);
            chkCompR.Font = new Font("Segoe UI", 7.8F);
            chkCompR.ForeColor = Color.FromArgb(200, 225, 255);

            btnAddCur = new Button();
            btnAddCur.Text = "+ Записать XYZ";
            btnAddCur.Location = new Point(188, 120);
            btnAddCur.Size = new Size(134, 24);
            btnAddCur.BackColor = Color.FromArgb(46, 98, 72);
            btnAddCur.ForeColor = Color.White;
            btnAddCur.FlatStyle = FlatStyle.Flat;
            btnAddCur.Font = new Font("Segoe UI", 7.9F, FontStyle.Bold);
            btnAddCur.Click += BtnAddCurrent_Click;
            scanTip.SetToolTip(chkJogMode, "Режим шагового переезда вместо касания щупом");
            scanTip.SetToolTip(tbJogStep, "Величина шага переезда по осям, мм");
            scanTip.SetToolTip(chkCompR, "Учитывать радиус шарика щупа (±D/2) в координатах точек");
            scanTip.SetToolTip(btnAddCur, "Записать текущие координаты DRO в активный элемент");

            lblDelta = new Label();
            lblDelta.Text = "Нажмите направление";
            lblDelta.Location = new Point(188, 146);
            lblDelta.Size = new Size(134, 17);
            lblDelta.ForeColor = Color.FromArgb(180, 195, 215);
            lblDelta.Font = new Font("Segoe UI", 7.4F);

            lblFeatSummary = new Label();
            lblFeatSummary.Text = "Элемент: выберите или замерьте точки";
            lblFeatSummary.Location = new Point(8, 168);
            lblFeatSummary.Size = new Size(174, 32);
            lblFeatSummary.BackColor = Color.FromArgb(22, 26, 34);
            lblFeatSummary.ForeColor = Color.FromArgb(255, 215, 130);
            lblFeatSummary.Font = new Font("Consolas", 7.5F, FontStyle.Bold);
            lblFeatSummary.TextAlign = ContentAlignment.MiddleLeft;
            lblFeatSummary.Padding = new Padding(4, 0, 0, 0);

            btnCorners = new Button();
            btnCorners.Text = "По углам";
            btnCorners.Location = new Point(186, 170);
            btnCorners.Size = new Size(74, 26);
            btnCorners.BackColor = Color.FromArgb(35, 96, 118);
            btnCorners.ForeColor = Color.White;
            btnCorners.FlatStyle = FlatStyle.Flat;
            btnCorners.FlatAppearance.BorderColor = Color.FromArgb(58, 130, 158);
            btnCorners.Font = new Font("Segoe UI", 7.6F, FontStyle.Bold);
            btnCorners.Click += BtnCorners_Click;
            scanTip.SetToolTip(btnCorners, "Задать прямоугольную деталь или карман по 2–4 углам.");

            Button btnCopySummary = new Button();
            btnCopySummary.Text = "Копир.";
            btnCopySummary.Location = new Point(264, 170);
            btnCopySummary.Size = new Size(58, 26);
            btnCopySummary.BackColor = Color.FromArgb(46, 56, 74);
            btnCopySummary.ForeColor = Color.White;
            btnCopySummary.FlatStyle = FlatStyle.Flat;
            btnCopySummary.FlatAppearance.BorderColor = Color.FromArgb(66, 80, 106);
            btnCopySummary.Font = new Font("Segoe UI", 7.6F, FontStyle.Bold);
            btnCopySummary.Click += delegate {
                MeasuredFeature f = GetActiveFeature();
                string txt = (f != null) ? f.SummaryText() : lblFeatSummary.Text;
                try { if (!string.IsNullOrEmpty(txt)) { Clipboard.SetText(txt); lblDelta.Text = "Сводка КИМ скопирована"; } } catch { }
            };

            gbMan.Controls.AddRange(new Control[] {
                cbFeature, btnDelFeat, cbNewFeatKind, chkFeatInternal, btnNewFeat,
                btnDirYp, btnDirZp, btnDirXm, btnDirZm, btnDirXp, btnCompStop, btnDirYm, btnAuto4,
                chkJogMode, tbJogStep, chkCompR, btnAddCur, lblDelta, lblFeatSummary, btnCorners, btnCopySummary
            });

            // === Group 2: Auto Z Grid Scan (330 px clean layout) ===
            gbGrid = new GroupBox();
            gbGrid.Text = "Карта неровности плоскости Z (сетка DLL)";
            gbGrid.ForeColor = Color.FromArgb(96, 165, 250);
            gbGrid.Location = new Point(8, 220);
            gbGrid.Size = new Size(330, 196);
            gbGrid.BackColor = Color.FromArgb(31, 37, 50);
            pnlLeftScroll.Controls.Add(gbGrid);

            Label lGridHint = new Label();
            lGridHint.Text = "Рельеф поверхности Z(X,Y) змейкой для стола/заготовки";
            lGridHint.Location = new Point(8, 18);
            lGridHint.Size = new Size(314, 16);
            lGridHint.ForeColor = Color.FromArgb(170, 188, 212);
            lGridHint.Font = new Font("Segoe UI", 7.4F);
            gbGrid.Controls.Add(lGridHint);

            AddGridField(gbGrid, "Размер X (мм):", "50", out tbSizeX, 8, 38);
            AddGridField(gbGrid, "Размер Y (мм):", "50", out tbSizeY, 112, 38);
            AddGridField(gbGrid, "Безопасн. Z (+мм):", main.GetSafeZ().ToString("0.#", CultureInfo.InvariantCulture), out tbSafeZ, 216, 38);

            AddGridField(gbGrid, "Шаг X (мм):", "10", out tbStepX, 8, 82);
            AddGridField(gbGrid, "Шаг Y (мм):", "10", out tbStepY, 112, 82);

            lblGridCount = new Label();
            lblGridCount.Location = new Point(216, 100);
            lblGridCount.Size = new Size(106, 22);
            lblGridCount.ForeColor = Color.FromArgb(190, 220, 255);
            lblGridCount.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            gbGrid.Controls.Add(lblGridCount);

            btnGridStart = new Button();
            btnGridStart.Text = "Старт сетки Z (DLL)";
            btnGridStart.Location = new Point(8, 128);
            btnGridStart.Size = new Size(156, 28);
            btnGridStart.BackColor = Color.FromArgb(148, 86, 24);
            btnGridStart.ForeColor = Color.White;
            btnGridStart.FlatStyle = FlatStyle.Flat;
            btnGridStart.Font = new Font("Segoe UI", 8.2F, FontStyle.Bold);
            btnGridStart.Click += BtnGridStart_Click;

            btnGridStop = new Button();
            btnGridStop.Text = "СТОП";
            btnGridStop.Location = new Point(170, 128);
            btnGridStop.Size = new Size(76, 28);
            btnGridStop.BackColor = Color.FromArgb(168, 42, 42);
            btnGridStop.ForeColor = Color.White;
            btnGridStop.FlatStyle = FlatStyle.Flat;
            btnGridStop.Font = new Font("Segoe UI", 8.2F, FontStyle.Bold);
            btnGridStop.Click += delegate {
                scanStopRequested = true;
                lblProgress.Text = "Остановка...";
                main.TriggerEmergencyStopAll();
            };

            lblProgress = new Label();
            lblProgress.Text = "Готово";
            lblProgress.Location = new Point(8, 162);
            lblProgress.Size = new Size(314, 24);
            lblProgress.ForeColor = Color.FromArgb(126, 231, 135);
            lblProgress.Font = new Font("Segoe UI", 8.0F);

            gbGrid.Controls.AddRange(new Control[] { btnGridStart, btnGridStop, lblProgress });

            // === Points Table (ListView) ===
            lvPoints = new ListView();
            lvPoints.Location = new Point(8, 422);
            lvPoints.Size = new Size(330, 175);
            lvPoints.View = View.Details;
            lvPoints.FullRowSelect = true;
            lvPoints.GridLines = true;
            lvPoints.MultiSelect = true;
            lvPoints.BackColor = Color.FromArgb(17, 20, 26);
            lvPoints.ForeColor = Color.FromArgb(220, 230, 240);
            lvPoints.Font = new Font("Consolas", 8.4F);
            lvPoints.OwnerDraw = true;
            lvPoints.DrawColumnHeader += delegate(object s, DrawListViewColumnHeaderEventArgs de) {
                using (Brush bg = new SolidBrush(Color.FromArgb(42, 48, 60)))
                using (Pen border = new Pen(Color.FromArgb(62, 72, 92)))
                using (Font fh = new Font("Segoe UI", 8.0F, FontStyle.Bold))
                {
                    de.Graphics.FillRectangle(bg, de.Bounds);
                    de.Graphics.DrawLine(border, de.Bounds.Right - 1, de.Bounds.Top + 2, de.Bounds.Right - 1, de.Bounds.Bottom - 3);
                    de.Graphics.DrawLine(border, de.Bounds.Left, de.Bounds.Bottom - 1, de.Bounds.Right, de.Bounds.Bottom - 1);
                    Rectangle tr = new Rectangle(de.Bounds.X + 4, de.Bounds.Y, Math.Max(0, de.Bounds.Width - 6), de.Bounds.Height);
                    TextRenderer.DrawText(de.Graphics, de.Header.Text, fh, tr, Color.FromArgb(215, 226, 242),
                        TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
                }
            };
            lvPoints.DrawItem += delegate(object s, DrawListViewItemEventArgs de) { de.DrawDefault = false; };
            lvPoints.DrawSubItem += delegate(object s, DrawListViewSubItemEventArgs de) {
                bool sel = de.Item.Selected;
                Color bgCol = sel ? Color.FromArgb(37, 77, 126) : ((de.ItemIndex % 2 == 0) ? Color.FromArgb(17, 20, 26) : Color.FromArgb(22, 26, 34));
                Color fgCol = sel ? Color.White : de.Item.ForeColor;
                if (!sel && fgCol.IsEmpty) fgCol = Color.FromArgb(220, 230, 240);
                using (Brush bg = new SolidBrush(bgCol))
                using (Pen grid = new Pen(Color.FromArgb(38, 44, 58)))
                {
                    de.Graphics.FillRectangle(bg, de.Bounds);
                    de.Graphics.DrawLine(grid, de.Bounds.Right - 1, de.Bounds.Top, de.Bounds.Right - 1, de.Bounds.Bottom);
                    de.Graphics.DrawLine(grid, de.Bounds.Left, de.Bounds.Bottom - 1, de.Bounds.Right, de.Bounds.Bottom - 1);
                }
                Rectangle tr = new Rectangle(de.Bounds.X + 4, de.Bounds.Y, Math.Max(0, de.Bounds.Width - 6), de.Bounds.Height);
                TextRenderer.DrawText(de.Graphics, de.SubItem.Text, lvPoints.Font, tr, fgCol,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            lvPoints.Columns.Add("#", 30);
            lvPoints.Columns.Add("Элемент", 96);
            lvPoints.Columns.Add("Напр.", 44);
            lvPoints.Columns.Add("X", 64);
            lvPoints.Columns.Add("Y", 64);
            lvPoints.Columns.Add("Z", 64);
            lvPoints.Columns.Add("Δ", 110);
            lvPoints.SizeChanged += delegate { ResizeLvPointsLastColumn(); };
            lvPoints.SelectedIndexChanged += delegate { UpdateDeltaInfo(); if (pnlScanPlot != null) pnlScanPlot.Invalidate(); };
            lvPoints.KeyDown += delegate(object s, KeyEventArgs ke) {
                if (ke.KeyCode == Keys.Delete && !isScanning) { BtnDelete_Click(s, EventArgs.Empty); }
            };
            pnlLeftScroll.Controls.Add(lvPoints);

            // === Bottom Bar inside Panel1 (2-row responsive FlowLayoutPanel) ===
            pnlScanBottom = new FlowLayoutPanel();
            pnlScanBottom.Dock = DockStyle.Bottom;
            pnlScanBottom.Height = 76;
            pnlScanBottom.FlowDirection = FlowDirection.LeftToRight;
            pnlScanBottom.WrapContents = true;
            pnlScanBottom.BackColor = Color.FromArgb(22, 26, 34);
            pnlScanBottom.Padding = new Padding(4, 4, 4, 4);

            btnDelPt = MakeFlowBtn("Удалить", 64, Color.FromArgb(75, 50, 56));
            btnDelPt.Click += BtnDelete_Click;

            btnClrPts = MakeFlowBtn("Очистить", 68, Color.FromArgb(75, 50, 56));
            btnClrPts.Click += delegate {
                if (points.Count == 0) return;
                if (MessageBox.Show("Удалить ВСЕ записанные точки КИМ (" + points.Count + " шт.)?", "Очистка точек", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
                points.Clear();
                RefreshAllFeaturesAndUI();
            };

            btnSetZero = MakeFlowBtn("0 в центр", 78, Color.FromArgb(31, 118, 138));
            btnSetZero.Click += delegate {
                MeasuredFeature f = GetActiveFeature();
                if (f == null || !f.Valid)
                {
                    MessageBox.Show("Сначала замерьте элемент (минимум 2 точки), чтобы вычислить его центр!", "Обнуление X0 Y0", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                double cx = f.CenterX, cy = f.CenterY;
                if (MessageBox.Show(string.Format(CultureInfo.InvariantCulture,
                    "Перенести рабочий ноль X0 Y0 в NcStudio прямо в центр «{0}»?\r\nСдвиг: X={1:0.000}, Y={2:0.000}",
                    f.Name, cx, cy), "SetWorkcoor (G54)", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
                string err;
                if (!main.SetWorkZeroAt(3, cx, cy, 0.0, out err))
                {
                    MessageBox.Show(err, "SetWorkcoor", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                for (int i = 0; i < points.Count; i++) { points[i].X -= cx; points[i].Y -= cy; }
                RefreshAllFeaturesAndUI();
                lblDelta.Text = "Ноль X0 Y0 перенесён!";
                lblDelta.ForeColor = Color.FromArgb(126, 231, 135);
            };

            btnToWorkpiece = MakeFlowBtn("→ В заготовку", 104, Color.FromArgb(46, 98, 72));
            btnToWorkpiece.Visible = hostedMode;
            btnToWorkpiece.Click += delegate {
                MeasuredFeature f = GetActiveFeature();
                main.UpdateLastScanData(points, features);
                if (f != null && f.Valid && TransferToWorkpieceRequested != null)
                    TransferToWorkpieceRequested(f);
            };

            btnToProject = MakeFlowBtn("→ В проект", 90, Color.FromArgb(148, 86, 24));
            btnToProject.Visible = hostedMode;
            btnToProject.Click += delegate {
                MeasuredFeature f = GetActiveFeature();
                main.UpdateLastScanData(points, features);
                if (TransferToProjectRequested != null)
                    TransferToProjectRequested((f != null && f.Valid) ? f : null);
            };

            btnToMill = MakeFlowBtn("В Фрезеровку →", 112, Color.FromArgb(148, 86, 24));
            btnToMill.Visible = !hostedMode;
            btnToMill.Click += delegate {
                MeasuredFeature f = GetActiveFeature();
                main.UpdateLastScanData(points, features);
                if (f != null && f.Valid) main.OpenMillFormWithFeature(f.Id);
                else main.OpenMillFormWithScanContour();
            };

            Button bCsv = MakeFlowBtn("CSV", 54, Color.FromArgb(35, 134, 54));
            bCsv.Click += BtnExportCsv_Click;

            Button bXyz = MakeFlowBtn("XYZ", 54, Color.FromArgb(31, 92, 168));
            bXyz.Click += BtnExportXyz_Click;

            Button bDxf = MakeFlowBtn("DXF", 54, Color.FromArgb(118, 72, 152));
            bDxf.Click += BtnExportDxf_Click;

            pnlScanBottom.Controls.AddRange(new Control[] {
                btnDelPt, btnClrPts, btnSetZero, btnToWorkpiece, btnToProject, btnToMill, bCsv, bXyz, bDxf
            });

            splitScan.Panel1.Controls.Add(pnlLeftScroll);
            splitScan.Panel1.Controls.Add(pnlScanBottom);
            pnlLeftScroll.BringToFront();

            // === Right Visualization Panel (used when HostedMode == false) ===
            splitScan.Panel2.Padding = new Padding(2, 8, 10, 10);
            Panel pnlVisHeader = new Panel();
            pnlVisHeader.Dock = DockStyle.Top;
            pnlVisHeader.Height = 28;
            pnlVisHeader.BackColor = Color.FromArgb(26, 32, 44);
            pnlVisHeader.Padding = new Padding(2, 2, 2, 2);

            cbViewMode = new ComboBox();
            cbViewMode.DropDownStyle = ComboBoxStyle.DropDownList;
            cbViewMode.Dock = DockStyle.Fill;
            cbViewMode.BackColor = Color.FromArgb(22, 25, 32);
            cbViewMode.ForeColor = Color.White;
            cbViewMode.Items.AddRange(new object[] {
                "2D Чертёж детали (КИМ)",
                "3D Сборка детали (крутить мышью)",
                "Тепловая карта Z (сетка)"
            });
            cbViewMode.SelectedIndex = 0;
            cbViewMode.SelectedIndexChanged += delegate {
                chkZExag.Enabled = (cbViewMode.SelectedIndex == 1);
                pnlScanPlot.Invalidate();
            };

            chkZExag = new CheckBox();
            chkZExag.Text = "Z x3";
            chkZExag.Checked = false;
            chkZExag.Enabled = false;
            chkZExag.Dock = DockStyle.Right;
            chkZExag.Width = 54;
            chkZExag.ForeColor = Color.FromArgb(215, 228, 248);
            chkZExag.CheckedChanged += delegate { pnlScanPlot.Invalidate(); };

            Button btnScanResetView = new Button();
            btnScanResetView.Text = "1:1";
            btnScanResetView.Dock = DockStyle.Right;
            btnScanResetView.Width = 46;
            btnScanResetView.BackColor = Color.FromArgb(46, 56, 74);
            btnScanResetView.ForeColor = Color.White;
            btnScanResetView.FlatStyle = FlatStyle.Flat;
            btnScanResetView.FlatAppearance.BorderSize = 0;
            btnScanResetView.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            btnScanResetView.Click += delegate {
                scanZoom = 1.0; scanPanX = 0.0; scanPanY = 0.0;
                viewYaw = -0.65; viewPitch = 0.50;
                pnlScanPlot.Invalidate();
            };

            pnlVisHeader.Controls.Add(cbViewMode);
            pnlVisHeader.Controls.Add(chkZExag);
            pnlVisHeader.Controls.Add(btnScanResetView);

            pnlScanPlot = new BufferedPanel();
            pnlScanPlot.Dock = DockStyle.Fill;
            pnlScanPlot.BackColor = Color.FromArgb(16, 20, 27);
            pnlScanPlot.BorderStyle = BorderStyle.FixedSingle;
            pnlScanPlot.Paint += PnlScanPlot_Paint;
            pnlScanPlot.MouseEnter += delegate { if (!pnlScanPlot.Focused && !(this.ActiveControl is TextBox)) pnlScanPlot.Focus(); };
            pnlScanPlot.MouseWheel += delegate(object s, MouseEventArgs me) {
                double factor = (me.Delta > 0) ? 1.15 : (1.0 / 1.15);
                scanZoom *= factor;
                if (scanZoom < 0.2) scanZoom = 0.2;
                if (scanZoom > 25.0) scanZoom = 25.0;
                pnlScanPlot.Invalidate();
            };
            pnlScanPlot.MouseDown += delegate(object s, MouseEventArgs me) {
                if (!pnlScanPlot.Focused) pnlScanPlot.Focus();
                if (cbViewMode.SelectedIndex == 1 && me.Button == MouseButtons.Left)
                { isDragging3D = true; dragStartPt = me.Location; }
                else if (me.Button == MouseButtons.Right || me.Button == MouseButtons.Middle || (cbViewMode.SelectedIndex != 1 && me.Button == MouseButtons.Left))
                { isPanningScan = true; lastScanPanPt = me.Location; }
            };
            pnlScanPlot.MouseMove += delegate(object s, MouseEventArgs me) {
                if (isDragging3D)
                {
                    viewYaw += (me.X - dragStartPt.X) * 0.012;
                    viewPitch += (me.Y - dragStartPt.Y) * 0.012;
                    if (viewPitch > 1.48) viewPitch = 1.48;
                    if (viewPitch < -1.48) viewPitch = -1.48;
                    dragStartPt = me.Location;
                    pnlScanPlot.Invalidate();
                }
                else if (isPanningScan)
                {
                    scanPanX += (me.X - lastScanPanPt.X);
                    scanPanY += (me.Y - lastScanPanPt.Y);
                    lastScanPanPt = me.Location;
                    pnlScanPlot.Invalidate();
                }
            };
            pnlScanPlot.MouseUp += delegate { isDragging3D = false; isPanningScan = false; };
            pnlScanPlot.MouseDoubleClick += delegate {
                scanZoom = 1.0; scanPanX = 0.0; scanPanY = 0.0;
                viewYaw = -0.65; viewPitch = 0.50;
                pnlScanPlot.Invalidate();
            };
            splitScan.Panel2.Controls.Add(pnlScanPlot);
            splitScan.Panel2.Controls.Add(pnlVisHeader);
            ApplyHostedModeLayout();
        }

        private Button MakeFlowBtn(string text, int w, Color bg)
        {
            Button b = new Button();
            b.Text = text;
            b.Size = new Size(w, 30);
            b.Margin = new Padding(0, 2, 4, 2);
            b.BackColor = bg;
            b.ForeColor = Color.White;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            return b;
        }

        private Button MakeCompassBtn(string text, int x, int y, int w, int h, Color bg)
        {
            Button b = new Button();
            b.Text = text; b.Location = new Point(x, y); b.Size = new Size(w, h);
            b.BackColor = bg; b.ForeColor = Color.White; b.FlatStyle = FlatStyle.Flat;
            b.Font = new Font("Segoe UI", 8.2F, FontStyle.Bold);
            return b;
        }

        private void AddGridField(Control parent, string lbl, string def, out TextBox tb, int x, int y)
        {
            Label l = new Label(); l.Text = lbl; l.Location = new Point(x, y); l.Size = new Size(100, 16);
            l.ForeColor = Color.LightGray; l.Font = new Font("Segoe UI", 7.4F);
            tb = new TextBox(); tb.Text = def; tb.Location = new Point(x, y + 17); tb.Size = new Size(92, 21);
            tb.BackColor = Color.FromArgb(22, 25, 32); tb.ForeColor = Color.White; tb.BorderStyle = BorderStyle.FixedSingle;
            tb.TextChanged += delegate { UpdateGridCount(); };
            parent.Controls.Add(l); parent.Controls.Add(tb);
        }

        private double ParseVal(TextBox tb, double def)
        {
            if (tb == null) return def;
            double v;
            if (double.TryParse(tb.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)
                && !double.IsNaN(v) && !double.IsInfinity(v))
                return v;
            return def;
        }

        private void UpdateGridCount()
        {
            if (lblGridCount == null) return;
            double sx = Math.Abs(ParseVal(tbSizeX, 50));
            double sy = Math.Abs(ParseVal(tbSizeY, 50));
            double stx = Math.Max(0.2, Math.Abs(ParseVal(tbStepX, 10)));
            double sty = Math.Max(0.2, Math.Abs(ParseVal(tbStepY, 10)));
            int nx = (int)Math.Floor(sx / stx + 1e-6) + 1;
            int ny = (int)Math.Floor(sy / sty + 1e-6) + 1;
            lblGridCount.Text = nx + "x" + ny + " = " + (nx * ny) + " т.";
        }

        private MeasuredFeature GetActiveFeature()
        {
            int idx = (cbFeature != null) ? cbFeature.SelectedIndex : -1;
            if (idx >= 0 && idx < features.Count) return features[idx];
            if (features.Count > 0) return features[0];
            return null;
        }

        private string GetFeatureNameById(int id)
        {
            for (int i = 0; i < features.Count; i++)
            {
                if (features[i].Id == id) return features[i].Name;
            }
            return "#" + id;
        }

        private Color GetFeatureColor(int id)
        {
            for (int i = 0; i < features.Count; i++)
            {
                if (features[i].Id == id) return FeatColors[i % FeatColors.Length];
            }
            return FeatColors[0];
        }

        private Brush GetFeatureBrush(int id)
        {
            for (int i = 0; i < features.Count; i++)
            {
                if (features[i].Id == id) return FeatBrushes[i % FeatBrushes.Length];
            }
            return FeatBrushes[0];
        }

        private HashSet<int> SnapshotSelectedPointIndices()
        {
            HashSet<int> set = new HashSet<int>();
            if (lvPoints != null && lvPoints.SelectedIndices.Count > 0)
            {
                foreach (int idx in lvPoints.SelectedIndices)
                    set.Add(idx);
            }
            return set;
        }

        private void BtnNewFeature_Click(object sender, EventArgs e)
        {
            int kind = cbNewFeatKind.SelectedIndex;
            bool isInt = chkFeatInternal.Checked;
            int id = nextFeatureId++;
            string prefix = "Контур";
            if (kind == 0) prefix = isInt ? "Отверстие" : "Цилиндр";
            else if (kind == 1) prefix = isInt ? "Карман" : "Прямоугольник";
            else if (kind == 2) prefix = "Плоскость Z";
            string name = "Эл.#" + id + " (" + prefix + ")";
            features.Add(new MeasuredFeature(id, name, kind, isInt));
            RefreshAllFeaturesAndUI();
            cbFeature.SelectedIndex = features.Count - 1;
        }

        private void BtnDelFeature_Click(object sender, EventArgs e)
        {
            if (features.Count <= 1)
            {
                MessageBox.Show("Должен оставаться хотя бы один элемент. Чтобы очистить точки, нажмите «Очистить».", "Элементы", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            MeasuredFeature cur = GetActiveFeature();
            if (cur == null) return;
            if (cur.PointCount > 0 && MessageBox.Show("Удалить элемент «" + cur.Name + "» и его точки (" + cur.PointCount + " шт.)?", "Удаление элемента", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            for (int i = points.Count - 1; i >= 0; i--)
            {
                if (points[i].FeatureId == cur.Id) points.RemoveAt(i);
            }
            features.Remove(cur);
            RefreshAllFeaturesAndUI();
        }

        private MeasuredFeature EnsurePlaneZFeature()
        {
            for (int i = 0; i < features.Count; i++)
            {
                if (features[i].Kind == 2 && features[i].Name.Contains("Сетка")) return features[i];
            }
            int id = nextFeatureId++;
            MeasuredFeature f = new MeasuredFeature(id, "Эл.#" + id + " (Сетка Z)", 2, false);
            features.Add(f);
            return f;
        }

        private void RefreshAllFeaturesAndUI()
        {
            for (int i = 0; i < features.Count; i++)
            {
                features[i].Recalculate(points);
            }

            int prevIdx = cbFeature.SelectedIndex;
            suppressFeatEvent = true;
            cbFeature.Items.Clear();
            for (int i = 0; i < features.Count; i++)
            {
                cbFeature.Items.Add(features[i].Name + " — " + features[i].SummaryText());
            }
            if (prevIdx >= 0 && prevIdx < cbFeature.Items.Count) cbFeature.SelectedIndex = prevIdx;
            else if (cbFeature.Items.Count > 0) cbFeature.SelectedIndex = 0;
            suppressFeatEvent = false;

            RefreshFeatureSummary();
            RefreshTable();
            main.UpdateLastScanData(points, features);
            if (ScanDataChanged != null) ScanDataChanged(this, EventArgs.Empty);
        }

        private void RefreshFeatureSummary()
        {
            MeasuredFeature f = GetActiveFeature();
            if (f == null)
            {
                lblFeatSummary.Text = "Нет активного элемента";
                return;
            }
            lblFeatSummary.Text = f.SummaryText();
            lblFeatSummary.ForeColor = f.Valid ? Color.FromArgb(126, 231, 135) : Color.FromArgb(255, 215, 130);
        }

        private void RefreshTable()
        {
            lvPoints.BeginUpdate();
            lvPoints.Items.Clear();
            for (int i = 0; i < points.Count; i++)
            {
                ScanPoint p = points[i];
                string deltaStr = "-";
                if (i > 0)
                {
                    ScanPoint prev = points[i - 1];
                    double dx = p.X - prev.X, dy = p.Y - prev.Y, dz = p.Z - prev.Z;
                    double d3 = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                    deltaStr = string.Format(CultureInfo.InvariantCulture,
                        "dX={0:+0.00;-0.00;0} dY={1:+0.00;-0.00;0} L={2:0.00}", dx, dy, d3);
                }
                ListViewItem it = new ListViewItem((i + 1).ToString());
                it.SubItems.Add(GetFeatureNameById(p.FeatureId));
                it.SubItems.Add(p.DirTag);
                it.SubItems.Add(p.X.ToString("0.000", CultureInfo.InvariantCulture));
                it.SubItems.Add(p.Y.ToString("0.000", CultureInfo.InvariantCulture));
                it.SubItems.Add(p.Z.ToString("0.000", CultureInfo.InvariantCulture));
                it.SubItems.Add(deltaStr);
                lvPoints.Items.Add(it);
            }
            if (lvPoints.Items.Count > 0)
            {
                lvPoints.EnsureVisible(lvPoints.Items.Count - 1);
            }
            lvPoints.EndUpdate();
            UpdateDeltaInfo();
            if (pnlScanPlot != null) pnlScanPlot.Invalidate();
        }

        private void UpdateDeltaInfo()
        {
            if (points.Count < 2)
            {
                lblDelta.Text = (points.Count == 1) ? "1 точка (нужна ещё)" : "Нажмите направление";
                return;
            }
            ScanPoint a, b;
            if (lvPoints.SelectedIndices.Count >= 2)
            {
                a = points[lvPoints.SelectedIndices[0]];
                b = points[lvPoints.SelectedIndices[lvPoints.SelectedIndices.Count - 1]];
            }
            else
            {
                a = points[points.Count - 2];
                b = points[points.Count - 1];
            }
            double dx = b.X - a.X, dy = b.Y - a.Y, dz = b.Z - a.Z;
            double d2 = Math.Sqrt(dx * dx + dy * dy);
            lblDelta.Text = string.Format(CultureInfo.InvariantCulture,
                "dX={0:0.00} dY={1:0.00} dZ={2:0.00} 2D={3:0.00}", dx, dy, dz, d2);
        }

        private void SetCompassEnabled(bool en)
        {
            btnDirYp.Enabled = en;
            btnDirZp.Enabled = en;
            btnDirYm.Enabled = en;
            btnDirXm.Enabled = en;
            btnDirXp.Enabled = en;
            btnDirZm.Enabled = en;
            if (btnAuto4 != null) btnAuto4.Enabled = en;
            if (btnCorners != null) btnCorners.Enabled = en;
            btnGridStart.Enabled = en;
            if (btnAddCur != null) btnAddCur.Enabled = en;
            if (btnDelPt != null) btnDelPt.Enabled = en;
            if (btnClrPts != null) btnClrPts.Enabled = en;
            if (btnSetZero != null) btnSetZero.Enabled = en;
            if (btnDelFeat != null) btnDelFeat.Enabled = en;
            if (btnNewFeat != null) btnNewFeat.Enabled = en;
            if (cbFeature != null) cbFeature.Enabled = en;
            if (btnToMill != null) btnToMill.Enabled = en;
        }

        private void BtnAddCurrent_Click(object sender, EventArgs e)
        {
            double wx, wy, wz;
            if (!main.TryReadWorkCoords(out wx, out wy, out wz))
            {
                MessageBox.Show("Не удалось прочитать координаты из NcStudio.", "DRO", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            MeasuredFeature f = GetActiveFeature();
            int fid = (f != null) ? f.Id : 1;
            points.Add(new ScanPoint("P" + (points.Count + 1), wx, wy, wz, fid, "MAN"));
            RefreshAllFeaturesAndUI();
        }

        private bool RunAndWaitIdle(string gcode, bool autoSimPulse, out string errMsg)
        {
            errMsg = "";
            string escaped = gcode.Replace("\\", "\\\\").Replace("\r\n", "\\n").Replace("\n", "\\n");
            string resp = null;
            for (int r = 0; r < 8; r++)
            {
                if (scanStopRequested) { errMsg = "Остановлено"; return false; }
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
                int gap = main.GetAutoSimGapMs(gcode.Contains(" K"));
                Thread thSim = new Thread(delegate() {
                    Thread.Sleep(550);
                    if (!scanStopRequested)
                        main.SendPipe("SIMPULSE " + port + " " + hit + " 300 " + count + " " + gap);
                });
                thSim.IsBackground = true;
                thSim.Start();
            }

            Thread.Sleep(250);
            for (int i = 0; i < 600; i++)
            {
                if (scanStopRequested) { errMsg = "Остановлено"; return false; }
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

        private void ResizeLvPointsLastColumn()
        {
            if (lvPoints == null || lvPoints.Columns.Count == 0) return;
            int used = 0;
            for (int i = 0; i < lvPoints.Columns.Count - 1; i++) used += lvPoints.Columns[i].Width;
            int rem = lvPoints.ClientSize.Width - used - 2;
            int targetW = Math.Max(90, rem);
            ColumnHeader lastCol = lvPoints.Columns[lvPoints.Columns.Count - 1];
            if (Math.Abs(lastCol.Width - targetW) <= 1) return;
            lastCol.Width = targetW;
        }

        public static bool ShowCornersDialog(IWin32Window owner, MainForm main, bool defaultInternal, string okButtonText, out bool isInternal, out List<ScanPoint> cornerPoints, out MeasuredFeature computedFeature)
        {
            isInternal = defaultInternal;
            cornerPoints = null;
            computedFeature = null;

            Form dlg = new Form();
            dlg.Text = "Геометрия прямоугольника / кармана по углам";
            dlg.Size = new Size(540, 316);
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.MaximizeBox = false;
            dlg.MinimizeBox = false;
            dlg.StartPosition = FormStartPosition.CenterParent;
            dlg.BackColor = Color.FromArgb(22, 26, 34);
            dlg.ForeColor = Color.FromArgb(228, 236, 248);
            dlg.Font = new Font("Segoe UI", 8.6F);

            Label lblHint = new Label();
            lblHint.Text = "Задайте 2 противоположных угла (оси X/Y) или 3–4 угла (с расчётом поворота ∠).";
            lblHint.Location = new Point(12, 10);
            lblHint.Size = new Size(512, 20);
            lblHint.ForeColor = Color.FromArgb(165, 200, 245);

            CheckBox chkInt = new CheckBox();
            chkInt.Text = "Внутренний карман (снять галочку = наружная деталь)";
            chkInt.Checked = defaultInternal;
            chkInt.Location = new Point(12, 33);
            chkInt.Size = new Size(390, 20);
            chkInt.ForeColor = Color.FromArgb(220, 230, 240);

            Label lHdr = new Label();
            lHdr.Text = "Угол";
            lHdr.Location = new Point(12, 58);
            lHdr.Size = new Size(150, 16);
            lHdr.ForeColor = Color.FromArgb(150, 168, 195);
            lHdr.Font = new Font("Consolas", 8.0F, FontStyle.Bold);

            Label lHdrX = new Label();
            lHdrX.Text = "X (мм)";
            lHdrX.Location = new Point(168, 58);
            lHdrX.Size = new Size(70, 16);
            lHdrX.ForeColor = Color.FromArgb(150, 168, 195);
            lHdrX.Font = new Font("Consolas", 8.0F, FontStyle.Bold);

            Label lHdrY = new Label();
            lHdrY.Text = "Y (мм)";
            lHdrY.Location = new Point(244, 58);
            lHdrY.Size = new Size(70, 16);
            lHdrY.ForeColor = Color.FromArgb(150, 168, 195);
            lHdrY.Font = new Font("Consolas", 8.0F, FontStyle.Bold);

            Label lHdrZ = new Label();
            lHdrZ.Text = "Z (мм)";
            lHdrZ.Location = new Point(320, 58);
            lHdrZ.Size = new Size(70, 16);
            lHdrZ.ForeColor = Color.FromArgb(150, 168, 195);
            lHdrZ.Font = new Font("Consolas", 8.0F, FontStyle.Bold);

            TextBox[,] tbs = new TextBox[4, 3];
            string[] names = new string[] {
                "Угол 1 (X- Y- / Лев.низ)",
                "Угол 2 (X+ Y+ / Прав.верх)",
                "Угол 3 (X+ Y- / Прав.низ)",
                "Угол 4 (X- Y+ / Лев.верх)"
            };
            Label lblPrev = new Label();
            lblPrev.Location = new Point(12, 200);
            lblPrev.Size = new Size(512, 24);
            lblPrev.ForeColor = Color.FromArgb(126, 231, 135);
            lblPrev.Font = new Font("Consolas", 8.2F, FontStyle.Bold);

            Func<List<ScanPoint>> parseCornerPts = delegate {
                List<ScanPoint> list = new List<ScanPoint>();
                for (int r = 0; r < 4; r++)
                {
                    string sx = tbs[r, 0].Text.Trim().Replace(',', '.');
                    string sy = tbs[r, 1].Text.Trim().Replace(',', '.');
                    string sz = tbs[r, 2].Text.Trim().Replace(',', '.');
                    if (sx.Length == 0 && sy.Length == 0) continue;
                    double vx, vy, vz = 0.0;
                    if (double.TryParse(sx, NumberStyles.Float, CultureInfo.InvariantCulture, out vx) &&
                        double.TryParse(sy, NumberStyles.Float, CultureInfo.InvariantCulture, out vy))
                    {
                        double.TryParse(sz, NumberStyles.Float, CultureInfo.InvariantCulture, out vz);
                        list.Add(new ScanPoint("Угол" + (r + 1), vx, vy, vz, 0, "CRN"));
                    }
                }
                return list;
            };

            Action updatePreview = delegate {
                List<ScanPoint> list = parseCornerPts();
                if (list.Count < 2)
                {
                    lblPrev.Text = "Введите минимум 2 угла (Угол 1 и Угол 2).";
                    lblPrev.ForeColor = Color.FromArgb(255, 209, 102);
                    return;
                }
                MeasuredFeature tmp = new MeasuredFeature(0, "tmp", 1, chkInt.Checked);
                for (int i = 0; i < list.Count; i++) list[i].FeatureId = 0;
                tmp.Recalculate(list);
                lblPrev.Text = tmp.Valid
                    ? ("Расчёт: " + tmp.SummaryText() + string.Format(CultureInfo.InvariantCulture, " Z={0:0.00}", tmp.ZTop))
                    : "Углы совпадают — проверьте координаты.";
                lblPrev.ForeColor = tmp.Valid ? Color.FromArgb(126, 231, 135) : Color.FromArgb(255, 110, 110);
            };

            chkInt.CheckedChanged += delegate { updatePreview(); };

            for (int r = 0; r < 4; r++)
            {
                int row = r;
                int y = 78 + r * 28;
                Label lr = new Label();
                lr.Text = names[r];
                lr.Location = new Point(12, y + 3);
                lr.Size = new Size(154, 18);
                lr.Font = new Font("Segoe UI", 8.0F, (r < 2) ? FontStyle.Bold : FontStyle.Regular);
                lr.ForeColor = (r < 2) ? Color.White : Color.FromArgb(165, 180, 200);
                dlg.Controls.Add(lr);

                for (int c = 0; c < 3; c++)
                {
                    TextBox tb = new TextBox();
                    tb.Location = new Point(168 + c * 76, y);
                    tb.Size = new Size(70, 21);
                    tb.BackColor = Color.FromArgb(16, 19, 25);
                    tb.ForeColor = Color.White;
                    tb.BorderStyle = BorderStyle.FixedSingle;
                    tb.TextChanged += delegate { updatePreview(); };
                    tbs[r, c] = tb;
                    dlg.Controls.Add(tb);
                }

                Button bTake = new Button();
                bTake.Text = "Взять XYZ";
                bTake.Location = new Point(398, y - 1);
                bTake.Size = new Size(116, 23);
                bTake.BackColor = Color.FromArgb(36, 72, 118);
                bTake.ForeColor = Color.White;
                bTake.FlatStyle = FlatStyle.Flat;
                bTake.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
                bTake.Click += delegate {
                    double wx, wy, wz;
                    if (main != null && main.TryGetLiveDro(out wx, out wy, out wz))
                    {
                        tbs[row, 0].Text = wx.ToString("0.000", CultureInfo.InvariantCulture);
                        tbs[row, 1].Text = wy.ToString("0.000", CultureInfo.InvariantCulture);
                        tbs[row, 2].Text = wz.ToString("0.000", CultureInfo.InvariantCulture);
                    }
                    else
                    {
                        MessageBox.Show("Нет живых координат от NcStudio. Введите координаты вручную или подключите DLL-мост.", "По углам", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                };
                dlg.Controls.Add(bTake);
            }

            List<ScanPoint> resultPts = null;
            MeasuredFeature resultFeat = null;

            Button btnOk = new Button();
            btnOk.Text = string.IsNullOrEmpty(okButtonText) ? "Создать элемент" : okButtonText;
            btnOk.Location = new Point(226, 236);
            btnOk.Size = new Size(190, 30);
            btnOk.BackColor = Color.FromArgb(35, 134, 54);
            btnOk.ForeColor = Color.White;
            btnOk.FlatStyle = FlatStyle.Flat;
            btnOk.Font = new Font("Segoe UI", 8.6F, FontStyle.Bold);
            btnOk.Click += delegate {
                List<ScanPoint> list = parseCornerPts();
                if (list.Count < 2)
                {
                    MessageBox.Show("Задайте минимум 2 угла!", "По углам", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                MeasuredFeature tmp = new MeasuredFeature(0, "tmp", 1, chkInt.Checked);
                for (int i = 0; i < list.Count; i++) list[i].FeatureId = 0;
                tmp.Recalculate(list);
                if (!tmp.Valid)
                {
                    MessageBox.Show("Углы совпадают — проверьте координаты!", "По углам", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                resultPts = list;
                resultFeat = tmp;
                dlg.DialogResult = DialogResult.OK;
                dlg.Close();
            };

            Button btnCancel = new Button();
            btnCancel.Text = "Отмена";
            btnCancel.Location = new Point(426, 236);
            btnCancel.Size = new Size(88, 30);
            btnCancel.BackColor = Color.FromArgb(52, 60, 74);
            btnCancel.ForeColor = Color.White;
            btnCancel.FlatStyle = FlatStyle.Flat;
            btnCancel.Click += delegate { dlg.Close(); };

            dlg.Controls.AddRange(new Control[] { lblHint, chkInt, lHdr, lHdrX, lHdrY, lHdrZ, lblPrev, btnOk, btnCancel });
            updatePreview();
            if (dlg.ShowDialog(owner) == DialogResult.OK && resultPts != null && resultFeat != null)
            {
                isInternal = chkInt.Checked;
                cornerPoints = resultPts;
                computedFeature = resultFeat;
                return true;
            }
            return false;
        }

        private void BtnCorners_Click(object sender, EventArgs e)
        {
            if (isScanning) return;
            bool isInt;
            List<ScanPoint> list;
            MeasuredFeature computed;
            if (!ShowCornersDialog(this, main, (chkFeatInternal != null && chkFeatInternal.Checked), "Создать элемент", out isInt, out list, out computed))
                return;

            int id = nextFeatureId++;
            string fName = (isInt ? "Карман " : "Деталь ") + "по углам #" + id;
            MeasuredFeature nf = new MeasuredFeature(id, fName, 1, isInt);
            nf.SourceTag = "Углы";
            features.Add(nf);
            for (int i = 0; i < list.Count; i++)
            {
                ScanPoint p = list[i];
                points.Add(new ScanPoint(p.Label, p.X, p.Y, p.Z, id, "CRN"));
            }
            RefreshAllFeaturesAndUI();
            cbFeature.SelectedIndex = features.Count - 1;
            RefreshFeatureSummary();
            lblDelta.Text = "Создано: " + nf.SummaryText();
        }

        private void BtnAuto4Touch_Click(object sender, EventArgs e)
        {
            if (isScanning) return;
            string ping = main.SendPipe("PING");
            if (ping == null || !ping.StartsWith("OK PONG"))
            {
                MessageBox.Show("DLL-мост не подключен. Нажмите «Подкл. DLL» в главном окне.", "DLL-мост", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!ping.Contains("IDLE=1"))
            {
                MessageBox.Show("Станок сейчас занят.", "Занято", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            double startX, startY, startZ;
            if (!main.TryGetLiveDro(out startX, out startY, out startZ))
            {
                MessageBox.Show("Не удалось прочитать стартовые координаты.", "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            MeasuredFeature feat = GetActiveFeature();
            if (feat == null) return;
            if (!feat.IsInternal)
            {
                MessageBox.Show("«Авто 4т.» работает только для ВНУТРЕННИХ элементов (отверстие / карман).\r\nДля наружного вала/заготовки используйте стрелки компаса с отъездом или вкладку «3D-Щуп».", "Защита щупа", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            int fid = feat.Id;
            bool compR = chkCompR.Checked;
            MainForm.ProbeParams pp = main.CaptureProbeParams();
            double rBall = compR ? (pp.BallD * 0.5) : 0.0;
            bool autoSim = (main.IsAutoSimTouchEnabled() && ping.Contains("SIMVER=1"));

            if (MessageBox.Show(
                "Запустить авто-обмер 4 точек (X-, X+, Y-, Y+) от центра (" +
                startX.ToString("0.00", CultureInfo.InvariantCulture) + ", " +
                startY.ToString("0.00", CultureInfo.InvariantCulture) + ")?\r\n" +
                (autoSim ? "[РЕЖИМ СИМУЛЯЦИИ: авто-тык ВКЛ]\r\n" : "") +
                "Убедитесь, что щуп находится ВНУТРИ отверстия/кармана на рабочей высоте Z!",
                "Авто 4 точки", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            // Re-read start coordinates right before running
            main.TryGetLiveDro(out startX, out startY, out startZ);

            string[] axes = new string[] { "X", "X", "Y", "Y" };
            int[] dirs = new int[] { -1, 1, -1, 1 };

            isScanning = true;
            scanStopRequested = false;
            SetCompassEnabled(false);

            Thread th = new Thread(delegate() {
                bool hadError = false;
                string errText = "";
                try
                {
                    for (int k = 0; k < 4; k++)
                    {
                        if (scanStopRequested) break;
                        string ax = axes[k];
                        int dr = dirs[k];
                        string dTag = ax + (dr > 0 ? "+" : "-");
                        SafeBeginInvoke(delegate {
                            lblDelta.Text = "Авто 4т.: " + (k + 1) + "/4 (" + dTag + ")...";
                            main.SetLiveActivity("► КИМ: Авто 4т. " + (k + 1) + "/4 — ПОИСК " + dTag + " (жду датчик!)", Color.FromArgb(255, 209, 102));
                        });

                        string gTouch = main.BuildSingleTouchAxisCode(pp, ax, dr);
                        string err;
                        if (!RunAndWaitIdle(gTouch, autoSim, out err))
                        {
                            hadError = true;
                            errText = "Ошибка " + dTag + ": " + err;
                            SafeBeginInvoke(delegate { lblDelta.Text = errText; });
                            break;
                        }
                        double wx, wy, wz;
                        if (main.TryReadWorkCoords(out wx, out wy, out wz))
                        {
                            if (compR)
                            {
                                if (ax == "X") wx += dr * rBall;
                                else if (ax == "Y") wy += dr * rBall;
                            }
                            string lbl = "A4-" + dTag;
                            double compUsed = compR ? rBall : 0.0;
                            SafeBeginInvoke(delegate {
                                points.Add(new ScanPoint(lbl, wx, wy, wz, fid, dTag, compUsed));
                                RefreshAllFeaturesAndUI();
                            });
                        }

                        // Return to start XY before next touch
                        if (k < 3 && !scanStopRequested)
                        {
                            string gRet = string.Format(CultureInfo.InvariantCulture,
                                "G90 G01 X{0:0.000} Y{1:0.000} F{2:0}\r\nM30\r\n", startX, startY, pp.MoveXY);
                            string rErr;
                            if (!RunAndWaitIdle(gRet, false, out rErr)) { hadError = true; errText = rErr; break; }
                        }
                    }

                    // Final return to start center
                    if (!scanStopRequested && !hadError)
                    {
                        string gHome = string.Format(CultureInfo.InvariantCulture,
                            "G90 G01 X{0:0.000} Y{1:0.000} F{2:0}\r\nM30\r\n", startX, startY, pp.MoveXY);
                        string hErr;
                        RunAndWaitIdle(gHome, false, out hErr);
                    }

                    SafeBeginInvoke(delegate {
                        if (hadError)
                        {
                            lblDelta.Text = errText;
                            main.SetLiveActivity("[!] КИМ: " + errText, Color.FromArgb(255, 110, 110));
                            return;
                        }
                        MeasuredFeature doneF = GetActiveFeature();
                        if (doneF != null && doneF.Valid)
                        {
                            lblDelta.Text = "Готово: " + doneF.SummaryText();
                            main.SetLiveActivity("● КИМ готово: " + doneF.SummaryText(), Color.FromArgb(126, 231, 135));
                        }
                        else
                        {
                            lblDelta.Text = scanStopRequested ? "Остановлено" : "Авто 4т. завершён";
                            main.SetLiveActivity(scanStopRequested ? "■ КИМ: остановлено" : "● Готов", scanStopRequested ? Color.FromArgb(255, 110, 110) : Color.FromArgb(126, 231, 135));
                        }
                    });
                }
                finally
                {
                    SafeBeginInvoke(delegate {
                        isScanning = false;
                        SetCompassEnabled(true);
                    });
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        private void RunDirectionalJog(string axis, int dir)
        {
            if (isScanning) return;
            string ping = main.SendPipe("PING");
            if (ping == null || !ping.StartsWith("OK PONG"))
            {
                MessageBox.Show("DLL-мост не подключен. Нажмите «DLL-мост к NcStudio» в главном окне.", "DLL-мост", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!ping.Contains("IDLE=1"))
            {
                MessageBox.Show("Станок сейчас занят (если щуп ждёт касания — нажмите СТОП).", "Занято", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            double step = Math.Max(0.05, Math.Abs(ParseVal(tbJogStep, 10.0)));
            double rel = dir * step;
            MainForm.ProbeParams pp = main.CaptureProbeParams();
            string tag = axis + (dir > 0 ? "+" : "-") + step.ToString("0.##", CultureInfo.InvariantCulture);
            isScanning = true;
            scanStopRequested = false;
            SetCompassEnabled(false);
            lblDelta.Text = "Переезд " + tag + "...";
            main.SetLiveActivity("► КИМ: переезд " + tag + " (G01)...", Color.FromArgb(140, 200, 255));
            Thread th = new Thread(delegate() {
                string err = "";
                try
                {
                    bool ok = RunAndWaitIdle(main.BuildJogMoveCode(pp, axis, rel), false, out err);
                    SafeBeginInvoke(delegate {
                        lblDelta.Text = ok ? ("Готово: " + tag) : err;
                        main.SetLiveActivity(ok ? ("● КИМ: переезд " + tag + " готов") : ("[!] КИМ: " + err), ok ? Color.FromArgb(126, 231, 135) : Color.FromArgb(255, 110, 110));
                    });
                }
                finally
                {
                    SafeBeginInvoke(delegate {
                        isScanning = false;
                        SetCompassEnabled(true);
                    });
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        private void RunDirectionalTouch(string axis, int dir)
        {
            if (chkJogMode != null && chkJogMode.Checked)
            {
                RunDirectionalJog(axis, dir);
                return;
            }
            if (isScanning) return;
            string ping = main.SendPipe("PING");
            if (ping == null || !ping.StartsWith("OK PONG"))
            {
                MessageBox.Show("DLL-мост не подключен. Нажмите «DLL-мост к NcStudio» в главном окне.", "DLL-мост", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!ping.Contains("IDLE=1"))
            {
                MessageBox.Show("Станок сейчас занят (если щуп ждёт касания — нажмите СТОП).", "Занято", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            MeasuredFeature feat = GetActiveFeature();
            int fid = (feat != null) ? feat.Id : 1;
            bool compR = chkCompR.Checked;
            MainForm.ProbeParams pp = main.CaptureProbeParams();
            double rBall = compR ? (pp.BallD * 0.5) : 0.0;
            double retDist = Math.Max(0.5, pp.RetDist);
            double safeRaise = Math.Max(1.0, ParseVal(tbSafeZ, 5.0));
            bool autoSim = (main.IsAutoSimTouchEnabled() && ping.Contains("SIMVER=1"));
            string dirTag = axis + ((axis == "Z") ? "-" : (dir > 0 ? "+" : "-"));

            isScanning = true;
            scanStopRequested = false;
            SetCompassEnabled(false);
            lblDelta.Text = "Еду " + dirTag + " до касания...";
            main.SetLiveActivity("► КИМ: ПОИСК " + dirTag + " (жду датчик!)", Color.FromArgb(255, 209, 102));

            Thread th = new Thread(delegate() {
                string err = "";
                try
                {
                    string gTouch = main.BuildSingleTouchAxisCode(pp, axis, dir);
                    if (RunAndWaitIdle(gTouch, autoSim, out err))
                    {
                        double wx = 0, wy = 0, wz = 0;
                        if (main.TryReadWorkCoords(out wx, out wy, out wz))
                        {
                            double px = wx, py = wy, pz = wz;
                            if (axis == "X") px += dir * rBall;
                            else if (axis == "Y") py += dir * rBall;

                            double compUsed = compR ? rBall : 0.0;
                            SafeBeginInvoke(delegate {
                                points.Add(new ScanPoint(dirTag, px, py, pz, fid, dirTag, compUsed));
                                RefreshAllFeaturesAndUI();
                                lblDelta.Text = string.Format(CultureInfo.InvariantCulture,
                                    "OK {0}: {1:0.00}, {2:0.00}, {3:0.00}", dirTag, px, py, pz);
                                main.SetLiveActivity("● КИМ: касание " + dirTag + " записано", Color.FromArgb(126, 231, 135));
                            });

                            if (!scanStopRequested)
                            {
                                string retErr;
                                if (axis == "Z")
                                    RunAndWaitIdle(main.BuildMoveZCode(pp, wz + safeRaise), false, out retErr);
                                else
                                    RunAndWaitIdle(main.BuildAxisRetractCode(pp, axis, -dir * retDist), false, out retErr);
                            }
                        }
                    }
                    else
                    {
                        string showErr = err;
                        SafeBeginInvoke(delegate {
                            lblDelta.Text = showErr;
                            main.SetLiveActivity("[!] КИМ: " + showErr, Color.FromArgb(255, 110, 110));
                        });
                    }
                }
                finally
                {
                    SafeBeginInvoke(delegate {
                        isScanning = false;
                        SetCompassEnabled(true);
                    });
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        private void BtnGridStart_Click(object sender, EventArgs e)
        {
            if (isScanning) return;
            string ping = main.SendPipe("PING");
            if (ping == null || !ping.StartsWith("OK PONG"))
            {
                MessageBox.Show("DLL-мост не подключен. Нажмите «DLL-мост к NcStudio» в главном окне.", "DLL-мост", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!ping.Contains("IDLE=1"))
            {
                MessageBox.Show("Станок сейчас занят (нажмите СТОП, если висит прошлый поиск).", "Занято", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            double startX, startY, startZ;
            if (!main.TryReadWorkCoords(out startX, out startY, out startZ))
            {
                MessageBox.Show("Не удалось прочитать стартовые координаты из NcStudio.", "DRO", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            double sizeX = Math.Abs(ParseVal(tbSizeX, 50));
            double sizeY = Math.Abs(ParseVal(tbSizeY, 50));
            double stepX = Math.Max(0.2, Math.Abs(ParseVal(tbStepX, 10)));
            double stepY = Math.Max(0.2, Math.Abs(ParseVal(tbStepY, 10)));
            double safeClr = Math.Max(1.0, ParseVal(tbSafeZ, 5.0));
            bool autoSim = (main.IsAutoSimTouchEnabled() && ping.Contains("SIMVER=1"));

            int nx = (int)Math.Floor(sizeX / stepX + 1e-6) + 1;
            int ny = (int)Math.Floor(sizeY / stepY + 1e-6) + 1;
            int total = nx * ny;

            if (MessageBox.Show(string.Format(CultureInfo.InvariantCulture,
                "Запустить сканирование неровности Z по сетке {0}x{1} ({2} точек) от ({3:0.00}, {4:0.00})?\r\n{5}Убедитесь, что текущая высота Z={6:0.00} безопасна для переездов!",
                nx, ny, total, startX, startY,
                autoSim ? "[РЕЖИМ СИМУЛЯЦИИ: авто-тык ВКЛ]\r\n" : "",
                startZ),
                "Старт сканирования сетки Z", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            MeasuredFeature gridFeat = EnsurePlaneZFeature();
            int fid = gridFeat.Id;
            MainForm.ProbeParams pp = main.CaptureProbeParams();
            RefreshAllFeaturesAndUI();
            int gIdx = features.IndexOf(gridFeat);
            if (gIdx >= 0 && gIdx < cbFeature.Items.Count) cbFeature.SelectedIndex = gIdx;
            cbViewMode.SelectedIndex = 2; // Switch to Z Heatmap

            isScanning = true;
            scanStopRequested = false;
            SetCompassEnabled(false);

            Thread th = new Thread(delegate() {
                int done = 0;
                string lastErr = "";
                try
                {
                    for (int iy = 0; iy < ny; iy++)
                    {
                        for (int ixStep = 0; ixStep < nx; ixStep++)
                        {
                            if (scanStopRequested) break;
                            int ix = (iy % 2 == 0) ? ixStep : (nx - 1 - ixStep);
                            double tx = startX + ix * stepX;
                            double ty = startY + iy * stepY;
                            int curIdx = done + 1;
                            SafeBeginInvoke(delegate {
                                lblProgress.Text = "Точка " + curIdx + " / " + total;
                                main.SetLiveActivity("► КИМ: Сетка Z " + curIdx + "/" + total + " (жду датчик!)", Color.FromArgb(255, 209, 102));
                            });

                            string gProbe = main.BuildSingleTouchZCode(pp, tx, ty, true);
                            if (!RunAndWaitIdle(gProbe, autoSim, out lastErr) || scanStopRequested) break;

                            double wx = 0, wy = 0, wz = 0;
                            if (!main.TryReadWorkCoords(out wx, out wy, out wz))
                            {
                                lastErr = "DRO недоступен";
                                break;
                            }

                            done++;
                            string ptLbl = "G" + done;
                            SafeBeginInvoke(delegate {
                                points.Add(new ScanPoint(ptLbl, wx, wy, wz, fid, "Z-"));
                                RefreshAllFeaturesAndUI();
                            });

                            double safeTargetZ = Math.Max(startZ, wz + safeClr);
                            if (!RunAndWaitIdle(main.BuildMoveZCode(pp, safeTargetZ), false, out lastErr) || scanStopRequested) break;
                        }
                        if (scanStopRequested || lastErr.Length > 0) break;
                    }
                }
                finally
                {
                    string finErr = lastErr;
                    SafeBeginInvoke(delegate {
                        isScanning = false;
                        SetCompassEnabled(true);
                        if (scanStopRequested)
                        {
                            lblProgress.Text = "Остановлено (" + done + "/" + total + ")";
                            main.SetLiveActivity("■ КИМ: Сетка Z остановлена (" + done + "/" + total + ")", Color.FromArgb(255, 110, 110));
                        }
                        else if (finErr.Length > 0)
                        {
                            lblProgress.Text = "Сбой на " + done + "/" + total + ": " + finErr;
                            main.SetLiveActivity("[!] КИМ: Сетка Z сбой — " + finErr, Color.FromArgb(255, 110, 110));
                        }
                        else
                        {
                            lblProgress.Text = "Готово (" + done + " т.)";
                            main.SetLiveActivity("● КИМ: Сетка Z готова (" + done + " т.)", Color.FromArgb(126, 231, 135));
                        }
                    });
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        private Color HeightToColor(double t)
        {
            if (t < 0.0) t = 0.0;
            if (t > 1.0) t = 1.0;
            int r = 0, g = 0, b = 0;
            if (t < 0.25) { double k = t / 0.25; r = 40; g = (int)(100 + 155 * k); b = 255; }
            else if (t < 0.5) { double k = (t - 0.25) / 0.25; r = (int)(40 + 40 * k); g = 255; b = (int)(255 - 175 * k); }
            else if (t < 0.75) { double k = (t - 0.5) / 0.25; r = (int)(80 + 175 * k); g = 255; b = (int)(80 - 80 * k); }
            else { double k = (t - 0.75) / 0.25; r = 255; g = (int)(255 - 185 * k); b = 40; }
            return Color.FromArgb(r, g, b);
        }

        private void ComputeSceneBounds(out double minX, out double maxX, out double minY, out double maxY, out double minZ, out double maxZ)
        {
            minX = maxX = minY = maxY = minZ = maxZ = 0.0;
            bool first = true;
            for (int i = 0; i < points.Count; i++)
            {
                ScanPoint p = points[i];
                if (first) { minX = maxX = p.X; minY = maxY = p.Y; minZ = maxZ = p.Z; first = false; }
                else
                {
                    if (p.X < minX) minX = p.X; if (p.X > maxX) maxX = p.X;
                    if (p.Y < minY) minY = p.Y; if (p.Y > maxY) maxY = p.Y;
                    if (p.Z < minZ) minZ = p.Z; if (p.Z > maxZ) maxZ = p.Z;
                }
            }
            for (int i = 0; i < features.Count; i++)
            {
                MeasuredFeature f = features[i];
                if (!f.Valid) continue;
                if (f.Kind == 0)
                {
                    if (f.Slices.Count > 0)
                    {
                        for (int si = 0; si < f.Slices.Count; si++)
                        {
                            CircleSlice sl = f.Slices[si];
                            double sr = sl.Diameter * 0.5;
                            if (sl.CenterX - sr < minX) minX = sl.CenterX - sr;
                            if (sl.CenterX + sr > maxX) maxX = sl.CenterX + sr;
                            if (sl.CenterY - sr < minY) minY = sl.CenterY - sr;
                            if (sl.CenterY + sr > maxY) maxY = sl.CenterY + sr;
                            if (sl.Z < minZ) minZ = sl.Z;
                            if (sl.Z > maxZ) maxZ = sl.Z;
                        }
                    }
                    else
                    {
                        double r = f.Diameter * 0.5;
                        if (f.CenterX - r < minX) minX = f.CenterX - r;
                        if (f.CenterX + r > maxX) maxX = f.CenterX + r;
                        if (f.CenterY - r < minY) minY = f.CenterY - r;
                        if (f.CenterY + r > maxY) maxY = f.CenterY + r;
                    }
                }
                if (f.ZTop > maxZ) maxZ = f.ZTop;
                if (f.ZBottom < minZ) minZ = f.ZBottom;
            }
        }

        private void PnlScanPlot_Paint(object sender, PaintEventArgs e)
        {
            int W = pnlScanPlot.ClientSize.Width;
            int H = pnlScanPlot.ClientSize.Height;
            int viewMode = (cbViewMode != null) ? cbViewMode.SelectedIndex : 0;
            bool zExag = (chkZExag != null && chkZExag.Checked);
            RenderPlot(e.Graphics, W, H, viewMode, zExag, scanZoom, scanPanX, scanPanY, viewYaw, viewPitch);
        }

        public void ComputeKmmBounds(ref double minX, ref double maxX, ref double minY, ref double maxY, ref double minZ, ref double maxZ, ref bool hasAny)
        {
            for (int i = 0; i < points.Count; i++)
            {
                ScanPoint p = points[i];
                if (!hasAny) { minX = maxX = p.X; minY = maxY = p.Y; minZ = maxZ = p.Z; hasAny = true; }
                else
                {
                    if (p.X < minX) minX = p.X; if (p.X > maxX) maxX = p.X;
                    if (p.Y < minY) minY = p.Y; if (p.Y > maxY) maxY = p.Y;
                    if (p.Z < minZ) minZ = p.Z; if (p.Z > maxZ) maxZ = p.Z;
                }
            }
            for (int i = 0; i < features.Count; i++)
            {
                MeasuredFeature f = features[i];
                if (!f.Valid) continue;
                if (f.Kind == 0)
                {
                    double r = f.Diameter * 0.5;
                    if (!hasAny) { minX = f.CenterX - r; maxX = f.CenterX + r; minY = f.CenterY - r; maxY = f.CenterY + r; minZ = f.ZBottom; maxZ = f.ZTop; hasAny = true; }
                    else
                    {
                        if (f.CenterX - r < minX) minX = f.CenterX - r;
                        if (f.CenterX + r > maxX) maxX = f.CenterX + r;
                        if (f.CenterY - r < minY) minY = f.CenterY - r;
                        if (f.CenterY + r > maxY) maxY = f.CenterY + r;
                    }
                }
                else if (f.Kind == 1)
                {
                    if (!hasAny) { minX = f.MinX; maxX = f.MaxX; minY = f.MinY; maxY = f.MaxY; minZ = f.ZBottom; maxZ = f.ZTop; hasAny = true; }
                    else
                    {
                        if (f.MinX < minX) minX = f.MinX; if (f.MaxX > maxX) maxX = f.MaxX;
                        if (f.MinY < minY) minY = f.MinY; if (f.MaxY > maxY) maxY = f.MaxY;
                    }
                }
                if (hasAny)
                {
                    if (f.ZTop > maxZ) maxZ = f.ZTop;
                    if (f.ZBottom < minZ) minZ = f.ZBottom;
                }
            }
        }

        public void DrawKmmOverlay2D(Graphics g, double ox, double oy, double scale2D)
        {
            if (points.Count == 0 && features.Count == 0) return;
            using (Font fSmall = new Font("Consolas", 7.6F))
            {
                MeasuredFeature active = GetActiveFeature();
                for (int fi = 0; fi < features.Count; fi++)
                {
                    MeasuredFeature f = features[fi];
                    if (!f.Valid) continue;
                    Color fc = FeatColors[fi % FeatColors.Length];
                    Brush fb = FeatBrushes[fi % FeatBrushes.Length];
                    bool isAct = (active != null && active.Id == f.Id);
                    using (Pen fp = new Pen(fc, isAct ? 2.2F : 1.5F))
                    {
                        if (f.Kind == 0)
                        {
                            if (f.IsInternal) fp.DashStyle = DashStyle.Dash;
                            float cx2 = (float)(ox + f.CenterX * scale2D);
                            float cy2 = (float)(oy - f.CenterY * scale2D);
                            float rPx = (float)(f.Diameter * 0.5 * scale2D);
                            g.DrawEllipse(fp, cx2 - rPx, cy2 - rPx, rPx * 2, rPx * 2);
                            g.DrawLine(fp, cx2 - 6, cy2, cx2 + 6, cy2);
                            g.DrawLine(fp, cx2, cy2 - 6, cx2, cy2 + 6);
                            g.DrawString(string.Format(CultureInfo.InvariantCulture, "КИМ#{0} Ø{1:0.0}", f.Id, f.Diameter), fSmall, fb, cx2 + 5, cy2 - 11);
                        }
                        else if (f.Kind == 1)
                        {
                            if (f.IsInternal) fp.DashStyle = DashStyle.Dash;
                            if (f.Corners != null && f.Corners.Count == 4)
                            {
                                PointF[] poly = new PointF[4];
                                for (int k = 0; k < 4; k++)
                                    poly[k] = new PointF((float)(ox + f.Corners[k].X * scale2D), (float)(oy - f.Corners[k].Y * scale2D));
                                g.DrawPolygon(fp, poly);
                            }
                            else
                            {
                                float rx1 = (float)(ox + f.MinX * scale2D), rx2 = (float)(ox + f.MaxX * scale2D);
                                float ry1 = (float)(oy - f.MaxY * scale2D), ry2 = (float)(oy - f.MinY * scale2D);
                                g.DrawRectangle(fp, rx1, ry1, Math.Max(1, rx2 - rx1), Math.Max(1, ry2 - ry1));
                            }
                        }
                        else if (f.Kind == 3)
                        {
                            List<PointF> poly = new List<PointF>();
                            for (int pi = 0; pi < points.Count; pi++)
                                if (points[pi].FeatureId == f.Id)
                                    poly.Add(new PointF((float)(ox + points[pi].X * scale2D), (float)(oy - points[pi].Y * scale2D)));
                            for (int k = 1; k < poly.Count; k++) g.DrawLine(fp, poly[k - 1], poly[k]);
                        }
                    }
                }
                for (int i = 0; i < points.Count; i++)
                {
                    ScanPoint p = points[i];
                    float sx = (float)(ox + p.X * scale2D), sy = (float)(oy - p.Y * scale2D);
                    g.FillEllipse(GetFeatureBrush(p.FeatureId), sx - 3F, sy - 3F, 6, 6);
                    g.DrawEllipse(Pens.White, sx - 3F, sy - 3F, 6, 6);
                }
            }
        }

        public void DrawKmmOverlay3D(Graphics g, Func<double, double, double, PointF> proj3)
        {
            if (points.Count == 0 && features.Count == 0) return;
            int segs = 36;
            for (int fi = 0; fi < features.Count; fi++)
            {
                MeasuredFeature f = features[fi];
                if (!f.Valid) continue;
                Color fc = FeatColors[fi % FeatColors.Length];
                using (Pen fp = new Pen(fc, 1.6F))
                {
                    if (f.Kind == 0)
                    {
                        List<CircleSlice> slList = f.Slices;
                        if (slList.Count == 0)
                        {
                            slList = new List<CircleSlice>();
                            slList.Add(new CircleSlice(f.CenterX, f.CenterY, f.ZTop, f.Diameter, f.MaxErr, f.PointCount));
                        }
                        for (int si = 0; si < slList.Count; si++)
                        {
                            CircleSlice sl = slList[si];
                            double r = sl.Diameter * 0.5;
                            PointF[] ring = new PointF[segs];
                            for (int k = 0; k < segs; k++)
                            {
                                double a = (2.0 * Math.PI * k) / segs;
                                ring[k] = proj3(sl.CenterX + r * Math.Cos(a), sl.CenterY + r * Math.Sin(a), sl.Z);
                            }
                            for (int k = 0; k < segs; k++)
                                g.DrawLine(fp, ring[k], ring[(k + 1) % segs]);
                        }
                    }
                    else if (f.Kind == 1)
                    {
                        double[] xs = (f.Corners != null && f.Corners.Count == 4)
                            ? new double[] { f.Corners[0].X, f.Corners[1].X, f.Corners[2].X, f.Corners[3].X }
                            : new double[] { f.MinX, f.MaxX, f.MaxX, f.MinX };
                        double[] ys = (f.Corners != null && f.Corners.Count == 4)
                            ? new double[] { f.Corners[0].Y, f.Corners[1].Y, f.Corners[2].Y, f.Corners[3].Y }
                            : new double[] { f.MinY, f.MinY, f.MaxY, f.MaxY };
                        PointF[] topR = new PointF[4];
                        for (int k = 0; k < 4; k++) topR[k] = proj3(xs[k], ys[k], f.ZTop);
                        for (int k = 0; k < 4; k++) g.DrawLine(fp, topR[k], topR[(k + 1) % 4]);
                    }
                }
            }
            for (int i = 0; i < points.Count; i++)
            {
                ScanPoint p = points[i];
                PointF pt = proj3(p.X, p.Y, p.Z);
                g.FillEllipse(GetFeatureBrush(p.FeatureId), pt.X - 3, pt.Y - 3, 6, 6);
            }
        }

        public void RenderPlot(Graphics g, int W, int H, int viewMode, bool zExag, double zoom, double panX, double panY, double yaw, double pitch)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (W < 40 || H < 40) return;

            if (points.Count == 0)
            {
                using (Font fHint = new Font("Segoe UI", 9.0F))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString("Создайте элемент (отверстие / вал / контур)\r\nи снимите точки компасом X+/X-/Y+/Y-/Z-\r\n— здесь построится 2D/3D чертёж детали!",
                        fHint, Brushes.SlateGray, new RectangleF(10, 10, W - 20, H - 20), sf);
                }
                return;
            }

            double minX, maxX, minY, maxY, minZ, maxZ;
            ComputeSceneBounds(out minX, out maxX, out minY, out maxY, out minZ, out maxZ);
            double spanX = Math.Max(2.0, maxX - minX);
            double spanY = Math.Max(2.0, maxY - minY);
            double dZ = maxZ - minZ;

            using (Font fSmall = new Font("Consolas", 7.8F))
            using (Font fBold = new Font("Segoe UI", 8.2F, FontStyle.Bold))
            {
                if (viewMode == 1)
                {
                    double cx = (minX + maxX) * 0.5;
                    double cy = (minY + maxY) * 0.5;
                    double cz = (minZ + maxZ) * 0.5;
                    double zMul = zExag ? 3.0 : 1.0;

                    double maxDim = Math.Max(Math.Max(spanX, spanY), Math.Max(4.0, dZ * zMul));
                    double scale = (Math.Min(W - 60, H - 70) / (maxDim * 1.3)) * zoom;
                    double cyaw = Math.Cos(yaw), syaw = Math.Sin(yaw);
                    double cp = Math.Cos(pitch), sp = Math.Sin(pitch);

                    int segs = 36;
                    List<KeyValuePair<int, CircleSlice>> allSlices = new List<KeyValuePair<int, CircleSlice>>();
                    for (int fi = 0; fi < features.Count; fi++)
                    {
                        MeasuredFeature f = features[fi];
                        if (!f.Valid) continue;
                        Color fc = FeatColors[fi % FeatColors.Length];
                        Brush fb = FeatBrushes[fi % FeatBrushes.Length];
                        using (Pen fp = new Pen(fc, 1.8F))
                        using (Pen fpDim = new Pen(Color.FromArgb(130, fc.R, fc.G, fc.B), 1.1F))
                        {
                            if (f.Kind == 0)
                            {
                                List<CircleSlice> slList = f.Slices;
                                if (slList.Count == 0)
                                {
                                    slList = new List<CircleSlice>();
                                    slList.Add(new CircleSlice(f.CenterX, f.CenterY, f.ZTop, f.Diameter, f.MaxErr, f.PointCount));
                                }

                                PointF[][] rings = new PointF[slList.Count][];
                                for (int si = 0; si < slList.Count; si++)
                                {
                                    CircleSlice sl = slList[si];
                                    allSlices.Add(new KeyValuePair<int, CircleSlice>(f.Id, sl));
                                    double r = sl.Diameter * 0.5;
                                    PointF[] ring = new PointF[segs];
                                    for (int k = 0; k < segs; k++)
                                    {
                                        double a = (2.0 * Math.PI * k) / segs;
                                        double px = sl.CenterX + r * Math.Cos(a);
                                        double py = sl.CenterY + r * Math.Sin(a);
                                        ring[k] = Project3DWith(px, py, sl.Z, cx, cy, cz, zMul, scale, cyaw, syaw, cp, sp, W, H, panX, panY);
                                    }
                                    rings[si] = ring;
                                    for (int k = 0; k < segs; k++)
                                    {
                                        int kn = (k + 1) % segs;
                                        g.DrawLine(fp, ring[k], ring[kn]);
                                    }
                                    PointF cLbl = Project3DWith(sl.CenterX, sl.CenterY, sl.Z, cx, cy, cz, zMul, scale, cyaw, syaw, cp, sp, W, H, panX, panY);
                                    g.DrawLine(fpDim, cLbl.X - 5, cLbl.Y, cLbl.X + 5, cLbl.Y);
                                    g.DrawLine(fpDim, cLbl.X, cLbl.Y - 5, cLbl.X, cLbl.Y + 5);
                                    string lblTxt = (slList.Count == 1)
                                        ? string.Format(CultureInfo.InvariantCulture, "Ø{0:0.00} Z{1:0.0}", sl.Diameter, sl.Z)
                                        : string.Format(CultureInfo.InvariantCulture, "Ø{0:0.00}", sl.Diameter);
                                    g.DrawString(lblTxt, fBold, fb, cLbl.X - 18, cLbl.Y - 12);
                                }
                                for (int si = 0; si < rings.Length - 1; si++)
                                {
                                    if (Math.Abs(slList[si + 1].Z - slList[si].Z) <= 0.05) continue;
                                    for (int k = 0; k < segs; k += 4)
                                        g.DrawLine(fpDim, rings[si][k], rings[si + 1][k]);
                                }
                            }
                            else if (f.Kind == 1)
                            {
                                double zTop = f.ZTop;
                                double zBot = (Math.Abs(f.ZTop - f.ZBottom) > 0.2) ? f.ZBottom : (f.ZTop - Math.Max(4.0, maxDim * 0.15));
                                double[] xs = (f.Corners != null && f.Corners.Count == 4)
                                    ? new double[] { f.Corners[0].X, f.Corners[1].X, f.Corners[2].X, f.Corners[3].X }
                                    : new double[] { f.MinX, f.MaxX, f.MaxX, f.MinX };
                                double[] ys = (f.Corners != null && f.Corners.Count == 4)
                                    ? new double[] { f.Corners[0].Y, f.Corners[1].Y, f.Corners[2].Y, f.Corners[3].Y }
                                    : new double[] { f.MinY, f.MinY, f.MaxY, f.MaxY };
                                PointF[] topR = new PointF[4];
                                PointF[] botR = new PointF[4];
                                for (int k = 0; k < 4; k++)
                                {
                                    topR[k] = Project3DWith(xs[k], ys[k], zTop, cx, cy, cz, zMul, scale, cyaw, syaw, cp, sp, W, H, panX, panY);
                                    botR[k] = Project3DWith(xs[k], ys[k], zBot, cx, cy, cz, zMul, scale, cyaw, syaw, cp, sp, W, H, panX, panY);
                                }
                                for (int k = 0; k < 4; k++)
                                {
                                    int kn = (k + 1) % 4;
                                    g.DrawLine(fp, topR[k], topR[kn]);
                                    g.DrawLine(fpDim, botR[k], botR[kn]);
                                    g.DrawLine(fpDim, topR[k], botR[k]);
                                }
                            }
                        }
                    }

                    if (allSlices.Count >= 2)
                    {
                        allSlices.Sort(delegate(KeyValuePair<int, CircleSlice> a, KeyValuePair<int, CircleSlice> b) {
                            return a.Value.Z.CompareTo(b.Value.Z);
                        });
                        using (Pen linkPen = new Pen(Color.FromArgb(115, 130, 200, 255), 1.0F))
                        {
                            linkPen.DashStyle = DashStyle.Dot;
                            for (int i = 0; i < allSlices.Count - 1; i++)
                            {
                                if (allSlices[i].Key == allSlices[i + 1].Key) continue;
                                CircleSlice s1 = allSlices[i].Value, s2 = allSlices[i + 1].Value;
                                if (Math.Abs(s2.Z - s1.Z) <= 0.2) continue;
                                double r1 = s1.Diameter * 0.5, r2 = s2.Diameter * 0.5;
                                double cd = Math.Sqrt((s2.CenterX - s1.CenterX) * (s2.CenterX - s1.CenterX) + (s2.CenterY - s1.CenterY) * (s2.CenterY - s1.CenterY));
                                if (cd <= Math.Max(r1, r2) * 1.1)
                                {
                                    for (int k = 0; k < segs; k += 4)
                                    {
                                        double a = (2.0 * Math.PI * k) / segs;
                                        PointF p1 = Project3DWith(s1.CenterX + r1 * Math.Cos(a), s1.CenterY + r1 * Math.Sin(a), s1.Z, cx, cy, cz, zMul, scale, cyaw, syaw, cp, sp, W, H, panX, panY);
                                        PointF p2 = Project3DWith(s2.CenterX + r2 * Math.Cos(a), s2.CenterY + r2 * Math.Sin(a), s2.Z, cx, cy, cz, zMul, scale, cyaw, syaw, cp, sp, W, H, panX, panY);
                                        g.DrawLine(linkPen, p1, p2);
                                    }
                                }
                            }
                        }
                    }

                    HashSet<int> selIdx3 = SnapshotSelectedPointIndices();
                    for (int i = 0; i < points.Count; i++)
                    {
                        ScanPoint p = points[i];
                        bool isSel = selIdx3.Contains(i);
                        PointF pt = Project3DWith(p.X, p.Y, p.Z, cx, cy, cz, zMul, scale, cyaw, syaw, cp, sp, W, H, panX, panY);
                        Brush br = isSel ? Brushes.Yellow : GetFeatureBrush(p.FeatureId);
                        g.FillEllipse(br, pt.X - (isSel ? 5 : 3), pt.Y - (isSel ? 5 : 3), isSel ? 10 : 6, isSel ? 10 : 6);
                        if (isSel) g.DrawEllipse(Pens.White, pt.X - 6, pt.Y - 6, 12, 12);
                    }

                    {
                        float tx = W - 44, ty = H - 44, tl = 22;
                        double rx = 1 * cyaw, ry = 1 * syaw, rz = ry * sp;
                        g.DrawLine(Pens.IndianRed, tx, ty, tx + (float)(rx * tl), ty - (float)(rz * tl));
                        g.DrawString("X", fSmall, Brushes.IndianRed, tx + (float)(rx * (tl + 4)) - 3, ty - (float)(rz * (tl + 4)) - 6);
                        rx = -1 * syaw; ry = 1 * cyaw; rz = ry * sp;
                        g.DrawLine(Pens.LightGreen, tx, ty, tx + (float)(rx * tl), ty - (float)(rz * tl));
                        g.DrawString("Y", fSmall, Brushes.LightGreen, tx + (float)(rx * (tl + 4)) - 3, ty - (float)(rz * (tl + 4)) - 6);
                        rz = 1 * cp;
                        g.DrawLine(Pens.DeepSkyBlue, tx, ty, tx, ty - (float)(rz * tl));
                        g.DrawString("Z", fSmall, Brushes.DeepSkyBlue, tx - 3, ty - (float)(rz * (tl + 4)) - 6);
                    }

                    g.DrawString(string.Format(CultureInfo.InvariantCulture,
                        "3D Сборка ({0} эл.) | Колесо=зум ЛКМ=вращ. ПКМ=сдвиг 2xклик=сброс | dZ={1:0.00}", features.Count, dZ),
                        fSmall, Brushes.LightSkyBlue, 8, H - 18);
                    return;
                }

                int padL = 28, padR = 28, padT = 26, padB = (viewMode == 2) ? 48 : 26;
                double plotW = Math.Max(20, W - padL - padR);
                double plotH = Math.Max(20, H - padT - padB);
                double scale2D = Math.Min(plotW / spanX, plotH / spanY) * zoom;
                double bCx2 = (minX + maxX) * 0.5;
                double bCy2 = (minY + maxY) * 0.5;
                double ox = padL + plotW * 0.5 - bCx2 * scale2D + panX;
                double oy = padT + plotH * 0.5 + bCy2 * scale2D + panY;

                float xZero = (float)ox, yZero = (float)oy;
                using (Pen axPen = new Pen(Color.FromArgb(45, 60, 82), 1F))
                {
                    axPen.DashStyle = DashStyle.Dot;
                    if (xZero >= 0 && xZero <= W) g.DrawLine(axPen, xZero, padT - 6, xZero, H - padB + 4);
                    if (yZero >= 0 && yZero <= H) g.DrawLine(axPen, padL - 6, yZero, W - padR + 6, yZero);
                }

                if (viewMode == 0)
                {
                    MeasuredFeature active = GetActiveFeature();
                    for (int fi = 0; fi < features.Count; fi++)
                    {
                        MeasuredFeature f = features[fi];
                        if (!f.Valid) continue;
                        Color fc = FeatColors[fi % FeatColors.Length];
                        Brush fb = FeatBrushes[fi % FeatBrushes.Length];
                        bool isAct = (active != null && active.Id == f.Id);
                        using (Pen fp = new Pen(fc, isAct ? 2.4F : 1.6F))
                        {
                            if (f.Kind == 0)
                            {
                                if (f.IsInternal) fp.DashStyle = DashStyle.Dash;
                                if (f.Slices.Count > 0)
                                {
                                    for (int si = 0; si < f.Slices.Count; si++)
                                    {
                                        CircleSlice sl = f.Slices[si];
                                        float cx2 = (float)(ox + sl.CenterX * scale2D);
                                        float cy2 = (float)(oy - sl.CenterY * scale2D);
                                        float rPx = (float)(sl.Diameter * 0.5 * scale2D);
                                        g.DrawEllipse(fp, cx2 - rPx, cy2 - rPx, rPx * 2, rPx * 2);
                                        g.DrawLine(fp, cx2 - 7, cy2, cx2 + 7, cy2);
                                        g.DrawLine(fp, cx2, cy2 - 7, cx2, cy2 + 7);
                                        g.DrawString(string.Format(CultureInfo.InvariantCulture, "#{0} Ø{1:0.00}", f.Id, sl.Diameter),
                                            fSmall, fb, cx2 + 6, cy2 - 12 - si * 12);
                                    }
                                }
                                else
                                {
                                    float cx2 = (float)(ox + f.CenterX * scale2D);
                                    float cy2 = (float)(oy - f.CenterY * scale2D);
                                    float rPx = (float)(f.Diameter * 0.5 * scale2D);
                                    g.DrawEllipse(fp, cx2 - rPx, cy2 - rPx, rPx * 2, rPx * 2);
                                    g.DrawLine(fp, cx2 - 7, cy2, cx2 + 7, cy2);
                                    g.DrawLine(fp, cx2, cy2 - 7, cx2, cy2 + 7);
                                    g.DrawString(string.Format(CultureInfo.InvariantCulture, "#{0} Ø{1:0.00}", f.Id, f.Diameter),
                                        fSmall, fb, cx2 + 6, cy2 - 12);
                                }
                            }
                            else if (f.Kind == 1)
                            {
                                if (f.IsInternal) fp.DashStyle = DashStyle.Dash;
                                if (f.Corners != null && f.Corners.Count == 4)
                                {
                                    PointF[] poly = new PointF[4];
                                    for (int k = 0; k < 4; k++)
                                        poly[k] = new PointF((float)(ox + f.Corners[k].X * scale2D), (float)(oy - f.Corners[k].Y * scale2D));
                                    g.DrawPolygon(fp, poly);
                                }
                                else
                                {
                                    float rx1 = (float)(ox + f.MinX * scale2D);
                                    float rx2 = (float)(ox + f.MaxX * scale2D);
                                    float ry1 = (float)(oy - f.MaxY * scale2D);
                                    float ry2 = (float)(oy - f.MinY * scale2D);
                                    g.DrawRectangle(fp, rx1, ry1, Math.Max(1, rx2 - rx1), Math.Max(1, ry2 - ry1));
                                }
                                float cx2 = (float)(ox + f.CenterX * scale2D);
                                float cy2 = (float)(oy - f.CenterY * scale2D);
                                g.DrawLine(fp, cx2 - 6, cy2, cx2 + 6, cy2);
                                g.DrawLine(fp, cx2, cy2 - 6, cx2, cy2 + 6);
                                string rLbl = Math.Abs(f.AngleDeg) > 0.05
                                    ? string.Format(CultureInfo.InvariantCulture, "#{0} {1:0.0}x{2:0.0} ∠{3:0.0}°", f.Id, f.WidthX, f.WidthY, f.AngleDeg)
                                    : string.Format(CultureInfo.InvariantCulture, "#{0} {1:0.0}x{2:0.0}", f.Id, f.WidthX, f.WidthY);
                                g.DrawString(rLbl, fSmall, fb, cx2 + 6, cy2 - 14);
                            }
                            else if (f.Kind == 3)
                            {
                                List<PointF> poly = new List<PointF>();
                                for (int pi = 0; pi < points.Count; pi++)
                                {
                                    if (points[pi].FeatureId == f.Id)
                                        poly.Add(new PointF((float)(ox + points[pi].X * scale2D), (float)(oy - points[pi].Y * scale2D)));
                                }
                                for (int k = 1; k < poly.Count; k++) g.DrawLine(fp, poly[k - 1], poly[k]);
                            }
                        }
                    }

                    HashSet<int> selIdx2 = SnapshotSelectedPointIndices();
                    for (int i = 0; i < points.Count; i++)
                    {
                        ScanPoint p = points[i];
                        bool isSel = selIdx2.Contains(i);
                        float sx = (float)(ox + p.X * scale2D);
                        float sy = (float)(oy - p.Y * scale2D);
                        if (isSel)
                        {
                            using (Pen selP = new Pen(Color.Yellow, 2.0F))
                                g.DrawEllipse(selP, sx - 7, sy - 7, 14, 14);
                        }
                        g.FillEllipse(GetFeatureBrush(p.FeatureId), sx - 3.5F, sy - 3.5F, 7, 7);
                        g.DrawEllipse(Pens.White, sx - 3.5F, sy - 3.5F, 7, 7);
                        if (isSel || points.Count <= 30)
                            g.DrawString(isSel ? ("#" + (i + 1) + " " + p.DirTag) : p.DirTag, fSmall, isSel ? Brushes.Yellow : Brushes.WhiteSmoke, sx + 6, sy - 6);
                    }

                    g.DrawString(string.Format(CultureInfo.InvariantCulture,
                        "2D Чертёж: {0} эл., {1} т. | Колесо=зум ЛКМ/ПКМ=сдвиг 2xклик=сброс", features.Count, points.Count),
                        fSmall, Brushes.LightGreen, 8, 6);
                }
                else
                {
                    List<ScanPoint> hmPts = new List<ScanPoint>();
                    for (int i = 0; i < points.Count; i++)
                        if (points[i].DirTag == "Z-") hmPts.Add(points[i]);
                    if (hmPts.Count == 0) hmPts = points;

                    double hmMinZ = hmPts[0].Z, hmMaxZ = hmPts[0].Z;
                    for (int i = 1; i < hmPts.Count; i++)
                    {
                        if (hmPts[i].Z < hmMinZ) hmMinZ = hmPts[i].Z;
                        if (hmPts[i].Z > hmMaxZ) hmMaxZ = hmPts[i].Z;
                    }
                    double hmDZ = hmMaxZ - hmMinZ;

                    int r = (hmPts.Count > 80) ? 5 : (hmPts.Count > 30 ? 7 : 9);
                    using (SolidBrush hmBr = new SolidBrush(Color.White))
                    {
                        for (int i = 0; i < hmPts.Count; i++)
                        {
                            float sx = (float)(ox + hmPts[i].X * scale2D);
                            float sy = (float)(oy - hmPts[i].Y * scale2D);
                            double t = (hmDZ > 1e-6) ? ((hmPts[i].Z - hmMinZ) / hmDZ) : 0.3;
                            hmBr.Color = HeightToColor(t);
                            g.FillEllipse(hmBr, sx - r, sy - r, r * 2, r * 2);
                        }
                    }
                    g.DrawString(string.Format(CultureInfo.InvariantCulture,
                        "Карта Z ({0} т.): Zmin={1:0.000} Zmax={2:0.000} dZ={3:0.000}", hmPts.Count, hmMinZ, hmMaxZ, hmDZ),
                        fSmall, Brushes.Gold, 8, 6);

                    int barX = 14, barY = H - 28, barW = W - 28, barH = 10;
                    if (barW > 40)
                    {
                        using (LinearGradientBrush lgb = new LinearGradientBrush(
                            new Rectangle(barX, barY, barW, barH), Color.Blue, Color.Red, LinearGradientMode.Horizontal))
                        {
                            ColorBlend cb = new ColorBlend(3);
                            cb.Positions = new float[] { 0.0f, 0.5f, 1.0f };
                            cb.Colors = new Color[] { HeightToColor(0.0), HeightToColor(0.5), HeightToColor(1.0) };
                            lgb.InterpolationColors = cb;
                            g.FillRectangle(lgb, barX, barY, barW, barH);
                        }
                        g.DrawRectangle(Pens.DimGray, barX, barY, barW, barH);
                        g.DrawString(hmMinZ.ToString("0.000", CultureInfo.InvariantCulture), fSmall, Brushes.LightSkyBlue, barX, barY - 14);
                        string maxS = hmMaxZ.ToString("0.000", CultureInfo.InvariantCulture);
                        SizeF sz = g.MeasureString(maxS, fSmall);
                        g.DrawString(maxS, fSmall, Brushes.LightSalmon, barX + barW - sz.Width, barY - 14);
                    }
                }
            }
        }

        private PointF Project3DWith(double px, double py, double pz, double cx, double cy, double cz, double zMul, double scale, double cyaw, double syaw, double cp, double sp, int W, int H, double panX, double panY)
        {
            double x = px - cx;
            double y = py - cy;
            double z = (pz - cz) * zMul;
            double rx = x * cyaw - y * syaw;
            double ry = x * syaw + y * cyaw;
            double rz = z * cp + ry * sp;
            return new PointF((float)(W * 0.5 + panX + rx * scale), (float)(H * 0.5 + panY - rz * scale));
        }

        private void BtnDelete_Click(object sender, EventArgs e)
        {
            if (lvPoints.SelectedIndices.Count == 0) return;
            List<int> idxs = new List<int>();
            foreach (int idx in lvPoints.SelectedIndices) idxs.Add(idx);
            idxs.Sort();
            for (int i = idxs.Count - 1; i >= 0; i--)
            {
                points.RemoveAt(idxs[i]);
            }
            RefreshAllFeaturesAndUI();
        }

        /// <summary>
        /// Neutralizes CSV formula injection (CWE-1236) and strips delimiter/newline characters
        /// for untrusted text fields exported to CSV measurement reports.
        /// </summary>
        public static string SanitizeCsvField(string raw)
        {
            string s = (raw ?? "").Replace(";", ",").Replace("\"", "'").Replace("\r", " ").Replace("\n", " ");
            if (s.Length > 0)
            {
                char c0 = s[0];
                if (c0 == '=' || c0 == '+' || c0 == '-' || c0 == '@' || c0 == '\t')
                    s = "'" + s;
            }
            return s;
        }

        private void WriteCsvToFile(string filePath)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("N;Feature;Dir;X;Y;Z");
            for (int i = 0; i < points.Count; i++)
            {
                ScanPoint p = points[i];
                string fn = SanitizeCsvField(GetFeatureNameById(p.FeatureId));
                string dir = SanitizeCsvField(p.DirTag);
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0};{1};{2};{3:0.000};{4:0.000};{5:0.000}",
                    i + 1, fn, dir, p.X, p.Y, p.Z));
            }
            File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(true));
        }

        private void WriteXyzToFile(string filePath)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < points.Count; i++)
            {
                ScanPoint p = points[i];
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0:0.000} {1:0.000} {2:0.000}", p.X, p.Y, p.Z));
            }
            File.WriteAllText(filePath, sb.ToString(), Encoding.ASCII);
        }

        private void WriteDxfToFile(string filePath)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("0"); sb.AppendLine("SECTION");
            sb.AppendLine("2"); sb.AppendLine("HEADER");
            sb.AppendLine("9"); sb.AppendLine("$ACADVER");
            sb.AppendLine("1"); sb.AppendLine("AC1009");
            sb.AppendLine("9"); sb.AppendLine("$INSUNITS");
            sb.AppendLine("70"); sb.AppendLine("4");
            sb.AppendLine("0"); sb.AppendLine("ENDSEC");
            sb.AppendLine("0"); sb.AppendLine("SECTION");
            sb.AppendLine("2"); sb.AppendLine("ENTITIES");

            // Export fitted features (CIRCLE / RECT LINEs / CONTOUR LINEs) + raw POINTs
            for (int fi = 0; fi < features.Count; fi++)
            {
                MeasuredFeature f = features[fi];
                if (!f.Valid) continue;
                if (f.Kind == 0)
                {
                    if (f.Slices.Count > 0)
                    {
                        for (int si = 0; si < f.Slices.Count; si++)
                        {
                            CircleSlice sl = f.Slices[si];
                            sb.AppendLine("0"); sb.AppendLine("CIRCLE");
                            sb.AppendLine("8"); sb.AppendLine("CMM_FEATURES");
                            sb.AppendLine("10"); sb.AppendLine(sl.CenterX.ToString("0.0000", CultureInfo.InvariantCulture));
                            sb.AppendLine("20"); sb.AppendLine(sl.CenterY.ToString("0.0000", CultureInfo.InvariantCulture));
                            sb.AppendLine("30"); sb.AppendLine(sl.Z.ToString("0.0000", CultureInfo.InvariantCulture));
                            sb.AppendLine("40"); sb.AppendLine((sl.Diameter * 0.5).ToString("0.0000", CultureInfo.InvariantCulture));
                        }
                    }
                    else
                    {
                        sb.AppendLine("0"); sb.AppendLine("CIRCLE");
                        sb.AppendLine("8"); sb.AppendLine("CMM_FEATURES");
                        sb.AppendLine("10"); sb.AppendLine(f.CenterX.ToString("0.0000", CultureInfo.InvariantCulture));
                        sb.AppendLine("20"); sb.AppendLine(f.CenterY.ToString("0.0000", CultureInfo.InvariantCulture));
                        sb.AppendLine("30"); sb.AppendLine(f.ZTop.ToString("0.0000", CultureInfo.InvariantCulture));
                        sb.AppendLine("40"); sb.AppendLine((f.Diameter * 0.5).ToString("0.0000", CultureInfo.InvariantCulture));
                    }
                }
                else if (f.Kind == 1)
                {
                    double[] xs;
                    double[] ys;
                    if (f.Corners != null && f.Corners.Count == 4)
                    {
                        xs = new double[] { f.Corners[0].X, f.Corners[1].X, f.Corners[2].X, f.Corners[3].X };
                        ys = new double[] { f.Corners[0].Y, f.Corners[1].Y, f.Corners[2].Y, f.Corners[3].Y };
                    }
                    else
                    {
                        xs = new double[] { f.MinX, f.MaxX, f.MaxX, f.MinX };
                        ys = new double[] { f.MinY, f.MinY, f.MaxY, f.MaxY };
                    }
                    for (int k = 0; k < 4; k++)
                    {
                        int kn = (k + 1) % 4;
                        sb.AppendLine("0"); sb.AppendLine("LINE");
                        sb.AppendLine("8"); sb.AppendLine("CMM_FEATURES");
                        sb.AppendLine("10"); sb.AppendLine(xs[k].ToString("0.0000", CultureInfo.InvariantCulture));
                        sb.AppendLine("20"); sb.AppendLine(ys[k].ToString("0.0000", CultureInfo.InvariantCulture));
                        sb.AppendLine("30"); sb.AppendLine(f.ZTop.ToString("0.0000", CultureInfo.InvariantCulture));
                        sb.AppendLine("11"); sb.AppendLine(xs[kn].ToString("0.0000", CultureInfo.InvariantCulture));
                        sb.AppendLine("21"); sb.AppendLine(ys[kn].ToString("0.0000", CultureInfo.InvariantCulture));
                        sb.AppendLine("31"); sb.AppendLine(f.ZTop.ToString("0.0000", CultureInfo.InvariantCulture));
                    }
                }
                else if (f.Kind == 3)
                {
                    List<ScanPoint> cp = new List<ScanPoint>();
                    for (int pi = 0; pi < points.Count; pi++)
                        if (points[pi].FeatureId == f.Id && points[pi].DirTag != "Z-") cp.Add(points[pi]);
                    for (int k = 1; k < cp.Count; k++)
                    {
                        sb.AppendLine("0"); sb.AppendLine("LINE");
                        sb.AppendLine("8"); sb.AppendLine("CMM_FEATURES");
                        sb.AppendLine("10"); sb.AppendLine(cp[k - 1].X.ToString("0.0000", CultureInfo.InvariantCulture));
                        sb.AppendLine("20"); sb.AppendLine(cp[k - 1].Y.ToString("0.0000", CultureInfo.InvariantCulture));
                        sb.AppendLine("30"); sb.AppendLine(cp[k - 1].Z.ToString("0.0000", CultureInfo.InvariantCulture));
                        sb.AppendLine("11"); sb.AppendLine(cp[k].X.ToString("0.0000", CultureInfo.InvariantCulture));
                        sb.AppendLine("21"); sb.AppendLine(cp[k].Y.ToString("0.0000", CultureInfo.InvariantCulture));
                        sb.AppendLine("31"); sb.AppendLine(cp[k].Z.ToString("0.0000", CultureInfo.InvariantCulture));
                    }
                    if (cp.Count >= 3)
                    {
                        sb.AppendLine("0"); sb.AppendLine("LINE");
                        sb.AppendLine("8"); sb.AppendLine("CMM_FEATURES");
                        sb.AppendLine("10"); sb.AppendLine(cp[cp.Count - 1].X.ToString("0.0000", CultureInfo.InvariantCulture));
                        sb.AppendLine("20"); sb.AppendLine(cp[cp.Count - 1].Y.ToString("0.0000", CultureInfo.InvariantCulture));
                        sb.AppendLine("30"); sb.AppendLine(cp[cp.Count - 1].Z.ToString("0.0000", CultureInfo.InvariantCulture));
                        sb.AppendLine("11"); sb.AppendLine(cp[0].X.ToString("0.0000", CultureInfo.InvariantCulture));
                        sb.AppendLine("21"); sb.AppendLine(cp[0].Y.ToString("0.0000", CultureInfo.InvariantCulture));
                        sb.AppendLine("31"); sb.AppendLine(cp[0].Z.ToString("0.0000", CultureInfo.InvariantCulture));
                    }
                }
            }

            for (int i = 0; i < points.Count; i++)
            {
                ScanPoint p = points[i];
                sb.AppendLine("0"); sb.AppendLine("POINT");
                sb.AppendLine("8"); sb.AppendLine("PROBE_POINTS");
                sb.AppendLine("10"); sb.AppendLine(p.X.ToString("0.0000", CultureInfo.InvariantCulture));
                sb.AppendLine("20"); sb.AppendLine(p.Y.ToString("0.0000", CultureInfo.InvariantCulture));
                sb.AppendLine("30"); sb.AppendLine(p.Z.ToString("0.0000", CultureInfo.InvariantCulture));
            }
            sb.AppendLine("0"); sb.AppendLine("ENDSEC");
            sb.AppendLine("0"); sb.AppendLine("EOF");
            File.WriteAllText(filePath, sb.ToString(), Encoding.ASCII);
        }

        public void RunExportSelfTest()
        {
            List<ScanPoint> backupPts = new List<ScanPoint>(points);
            List<MeasuredFeature> backupFeats = new List<MeasuredFeature>(features);
            string tmpDir = Path.Combine(Path.GetTempPath(), "ncprobe_selftest_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tmpDir);
                points.Clear();
                features.Clear();
                MeasuredFeature f = new MeasuredFeature(999, "SelfTestCircle", 0, true);
                f.Valid = true; f.CenterX = 10.0; f.CenterY = 20.0; f.ZTop = -2.0; f.Diameter = 12.0;
                f.Slices.Add(new CircleSlice(10.0, 20.0, -2.0, 12.0, 0.01, 4));
                features.Add(f);
                points.Add(new ScanPoint("P1", 16.0, 20.0, -2.0, 999, "X+"));
                points.Add(new ScanPoint("P2", 4.0, 20.0, -2.0, 999, "X-"));
                points.Add(new ScanPoint("P3", 10.0, 26.0, -2.0, 999, "Y+"));
                points.Add(new ScanPoint("P4", 10.0, 14.0, -2.0, 999, "Y-"));

                string csvPath = Path.Combine(tmpDir, "test.csv");
                string xyzPath = Path.Combine(tmpDir, "test.xyz");
                string dxfPath = Path.Combine(tmpDir, "test.dxf");
                WriteCsvToFile(csvPath);
                WriteXyzToFile(xyzPath);
                WriteDxfToFile(dxfPath);

                string csv = File.ReadAllText(csvPath, Encoding.UTF8);
                string xyz = File.ReadAllText(xyzPath, Encoding.ASCII);
                string dxf = File.ReadAllText(dxfPath, Encoding.ASCII);
                if (!csv.Contains("N;Feature;Dir;X;Y;Z") || !csv.Contains("SelfTestCircle"))
                    throw new InvalidOperationException("CSV selftest failed");
                if (xyz.Trim().Length == 0 || !xyz.Contains("16.000 20.000 -2.000"))
                    throw new InvalidOperationException("XYZ selftest failed");
                if (!dxf.Contains("$ACADVER") || !dxf.Contains("CIRCLE") || !dxf.Contains("EOF"))
                    throw new InvalidOperationException("DXF selftest failed");
            }
            finally
            {
                points.Clear(); points.AddRange(backupPts);
                features.Clear(); features.AddRange(backupFeats);
                try { if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { }
            }
        }

        private void BtnExportCsv_Click(object sender, EventArgs e)
        {
            if (points.Count == 0) { MessageBox.Show("Список точек пуст."); return; }
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Filter = "CSV (Excel)|*.csv";
                sfd.FileName = "probe_cmm.csv";
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    WriteCsvToFile(sfd.FileName);
                    lblProgress.Text = "CSV сохранен";
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Ошибка записи CSV:\r\n" + ex.Message, "Экспорт CSV", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void BtnExportXyz_Click(object sender, EventArgs e)
        {
            if (points.Count == 0) { MessageBox.Show("Список точек пуст."); return; }
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Filter = "XYZ Point Cloud|*.xyz;*.txt";
                sfd.FileName = "probe_cloud.xyz";
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    WriteXyzToFile(sfd.FileName);
                    lblProgress.Text = "XYZ сохранен";
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Ошибка записи XYZ:\r\n" + ex.Message, "Экспорт XYZ", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void BtnExportDxf_Click(object sender, EventArgs e)
        {
            if (points.Count == 0) { MessageBox.Show("Список точек пуст."); return; }
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Filter = "AutoCAD DXF R12|*.dxf";
                sfd.FileName = "probe_part.dxf";
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    WriteDxfToFile(sfd.FileName);
                    lblProgress.Text = "DXF сохранен (с геометрией)";
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Ошибка записи DXF:\r\n" + ex.Message, "Экспорт DXF", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }
}
