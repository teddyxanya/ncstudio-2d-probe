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

        private Panel headerBar, simBar, contentHost, pnlTabProbe, pnlTabCmm, pnlTabMill;
        private Panel leftPanel, midPanel, rightPanel, pnlMiniActions;
        private Panel indTabProbe, indTabCmm, indTabMill;
        private FlowLayoutPanel settingsFlow;
        private Button btnTabProbe, btnTabCmm, btnTabMill;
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
        private bool stateCmdSupported = true;
        private bool simToggleActive = false;
        private int activeTabIndex = 0;
        private CheckBox chkTopMost, chkAutoSimTouch;
        private System.Windows.Forms.Timer droTimer;
        private int droTickCount = 0;
        public const string APP_VERSION = "5.5.0";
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
            droTimer.Interval = 50;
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
                if (scanForm != null && !scanForm.IsDisposed) scanForm.StopAndDispose();
                if (millForm != null && !millForm.IsDisposed) millForm.StopAndDispose();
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

        private void SwitchTab(int tabIdx)
        {
            if (isMiniMode && tabIdx != 0) BtnMiniToggle_Click(this, EventArgs.Empty);
            activeTabIndex = tabIdx;

            pnlTabProbe.Visible = (tabIdx == 0);
            pnlTabCmm.Visible = (tabIdx == 1);
            pnlTabMill.Visible = (tabIdx == 2);

            Color activeBg = Color.FromArgb(26, 33, 46);
            Color idleBg = Color.FromArgb(17, 21, 28);
            btnTabProbe.BackColor = (tabIdx == 0) ? activeBg : idleBg;
            btnTabCmm.BackColor = (tabIdx == 1) ? activeBg : idleBg;
            btnTabMill.BackColor = (tabIdx == 2) ? activeBg : idleBg;

            btnTabProbe.ForeColor = (tabIdx == 0) ? Color.White : Color.FromArgb(160, 175, 200);
            btnTabCmm.ForeColor = (tabIdx == 1) ? Color.White : Color.FromArgb(160, 175, 200);
            btnTabMill.ForeColor = (tabIdx == 2) ? Color.White : Color.FromArgb(160, 175, 200);

            indTabProbe.Visible = (tabIdx == 0);
            indTabCmm.Visible = (tabIdx == 1);
            indTabMill.Visible = (tabIdx == 2);

            if (tabIdx == 1 && scanForm == null) EnsureEmbeddedScanForm();
            if (tabIdx == 2)
            {
                if (millForm == null) EnsureEmbeddedMillForm();
                else millForm.RefreshSourcesQuiet();
            }
        }

        private void EnsureEmbeddedScanForm()
        {
            if (scanForm != null && !scanForm.IsDisposed) return;
            scanForm = new ScanForm(this);
            scanForm.TopLevel = false;
            scanForm.FormBorderStyle = FormBorderStyle.None;
            scanForm.Dock = DockStyle.Fill;
            pnlTabCmm.Controls.Add(scanForm);
            scanForm.Show();
        }

        private void EnsureEmbeddedMillForm()
        {
            if (millForm != null && !millForm.IsDisposed) return;
            millForm = new MillForm(this);
            millForm.ApplySettingsDict(savedMillIni);
            millForm.TopLevel = false;
            millForm.FormBorderStyle = FormBorderStyle.None;
            millForm.Dock = DockStyle.Fill;
            pnlTabMill.Controls.Add(millForm);
            millForm.Show();
        }

        private void InitUI()
        {
            this.Text = "NcStudio 5.5.60 — 3D-Щуп • КИМ • CAM  v" + APP_VERSION;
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

            btnTabProbe = MakeTabBtn("1. 3D-Щуп", 0, 94);
            btnTabProbe.Click += delegate { SwitchTab(0); };
            indTabProbe = MakeTabIndicator(0, 94);

            btnTabCmm = MakeTabBtn("2. КИМ / Обмер", 94, 126);
            btnTabCmm.Click += delegate { SwitchTab(1); };
            indTabCmm = MakeTabIndicator(94, 126);

            btnTabMill = MakeTabBtn("3. Фрезеровка", 220, 118);
            btnTabMill.Click += delegate { SwitchTab(2); };
            indTabMill = MakeTabIndicator(220, 118);

            pnlTabsHost.Controls.AddRange(new Control[] { btnTabProbe, indTabProbe, btnTabCmm, indTabCmm, btnTabMill, indTabMill });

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

            pnlTabCmm = new Panel();
            pnlTabCmm.Dock = DockStyle.Fill;
            pnlTabCmm.BackColor = Color.FromArgb(22, 26, 34);
            pnlTabCmm.Visible = false;
            contentHost.Controls.Add(pnlTabCmm);

            pnlTabMill = new Panel();
            pnlTabMill.Dock = DockStyle.Fill;
            pnlTabMill.BackColor = Color.FromArgb(22, 26, 34);
            pnlTabMill.Visible = false;
            contentHost.Controls.Add(pnlTabMill);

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

            Button btnLoadNc = new Button();
            btnLoadNc.Text = "Открыть в NcStudio";
            btnLoadNc.Location = new Point(12, 12);
            btnLoadNc.Size = new Size(394, 38);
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
            btnRunDll.Size = new Size(394, 32);
            btnRunDll.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            btnRunDll.BackColor = Color.FromArgb(35, 134, 54);
            btnRunDll.ForeColor = Color.White;
            btnRunDll.FlatStyle = FlatStyle.Flat;
            btnRunDll.FlatAppearance.BorderSize = 0;
            btnRunDll.Font = new Font("Segoe UI", 9.0F, FontStyle.Bold);
            btnRunDll.Click += BtnRunDll_Click;

            Label lfn = MakeLabel("Файл:", 12, 98, 42);
            tbFileName = MakeTextBox("probe.nc", 56, 95, 92);
            tbFileName.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            Button btnSendMill = new Button();
            btnSendMill.Text = "→ Фрез.";
            btnSendMill.Location = new Point(152, 94);
            btnSendMill.Size = new Size(58, 24);
            btnSendMill.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnSendMill.BackColor = Color.FromArgb(46, 98, 72);
            btnSendMill.ForeColor = Color.White;
            btnSendMill.FlatStyle = FlatStyle.Flat;
            btnSendMill.FlatAppearance.BorderSize = 0;
            btnSendMill.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            btnSendMill.Click += delegate { RecordProbeFeatureFromCurrentMode(true); };
            mainTip.SetToolTip(btnSendMill, "Передать текущую базу/габариты 3D-щупа во вкладку «3. Фрезеровка».");

            Button btnSave = new Button();
            btnSave.Text = "Сохранить";
            btnSave.Location = new Point(214, 94);
            btnSave.Size = new Size(92, 24);
            btnSave.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnSave.BackColor = Color.FromArgb(46, 56, 74);
            btnSave.ForeColor = Color.White;
            btnSave.FlatStyle = FlatStyle.Flat;
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.Font = new Font("Segoe UI", 8.2F, FontStyle.Bold);
            btnSave.Click += BtnSave_Click;

            Button btnCopy = new Button();
            btnCopy.Text = "Копировать";
            btnCopy.Location = new Point(312, 94);
            btnCopy.Size = new Size(94, 24);
            btnCopy.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnCopy.BackColor = Color.FromArgb(46, 56, 74);
            btnCopy.ForeColor = Color.White;
            btnCopy.FlatStyle = FlatStyle.Flat;
            btnCopy.FlatAppearance.BorderSize = 0;
            btnCopy.Font = new Font("Segoe UI", 8.2F);
            btnCopy.Click += BtnCopy_Click;

            lblStatus = new Label();
            lblStatus.Location = new Point(12, 124);
            lblStatus.Size = new Size(394, 18);
            lblStatus.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblStatus.ForeColor = Color.FromArgb(74, 222, 128);
            lblStatus.Font = new Font("Segoe UI", 8.3F, FontStyle.Bold);

            tbCode = new TextBox();
            tbCode.Location = new Point(12, 146);
            tbCode.Size = new Size(394, 492);
            tbCode.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            tbCode.Multiline = true;
            tbCode.ReadOnly = true;
            tbCode.ScrollBars = ScrollBars.Vertical;
            tbCode.Font = new Font("Consolas", 8.8F);
            tbCode.BackColor = Color.FromArgb(14, 18, 25);
            tbCode.ForeColor = Color.FromArgb(166, 227, 161);
            tbCode.BorderStyle = BorderStyle.FixedSingle;

            rightPanel.Controls.AddRange(new Control[] { btnLoadNc, btnRunDll, lfn, tbFileName, btnSendMill, btnSave, btnCopy, lblStatus, tbCode });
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
            string esc = code.Replace("\n", "\\n");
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
                btnTabCmm.Visible = false;
                indTabCmm.Visible = false;
                btnTabMill.Visible = false;
                indTabMill.Visible = false;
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
                btnTabCmm.Visible = true;
                indTabCmm.Visible = true;
                btnTabMill.Visible = true;
                indTabMill.Visible = true;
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

        private void BtnCalib_Click(object sender, EventArgs e)
        {
            using (Form dlg = new Form())
            {
            dlg.Text = "Калибровка эффективного диаметра шарика";
            dlg.Size = new Size(410, 285);
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.MaximizeBox = false;
            dlg.MinimizeBox = false;
            dlg.StartPosition = FormStartPosition.CenterParent;
            dlg.BackColor = Color.FromArgb(34, 39, 49);
            dlg.ForeColor = Color.FromArgb(230, 234, 240);
            dlg.Font = new Font("Segoe UI", 9F);

            Label info = new Label();
            info.Text = "1) Замерьте эталонное отверстие/подшипник режимом\r\n«Замер диаметра / паза X» с текущим D.\r\n2) Введите реальный размер и показание станка:";
            info.Location = new Point(14, 12);
            info.Size = new Size(375, 52);
            info.ForeColor = Color.FromArgb(195, 215, 245);

            Label l1 = MakeLabel("Эталонный диаметр отверстия (мм):", 14, 72, 225);
            TextBox tReal = MakeTextBox("20.000", 248, 70, 134);

            Label l2 = MakeLabel("Что показал станок в NcStudio (мм):", 14, 104, 225);
            TextBox tMeas = MakeTextBox("20.000", 248, 102, 134);

            Button bTakeX = new Button();
            bTakeX.Text = "Взять |X| из NcStudio";
            bTakeX.Location = new Point(248, 130);
            bTakeX.Size = new Size(134, 24);
            bTakeX.BackColor = Color.FromArgb(46, 74, 114);
            bTakeX.ForeColor = Color.White;
            bTakeX.FlatStyle = FlatStyle.Flat;
            bTakeX.Font = new Font("Segoe UI", 8F);
            bTakeX.Click += delegate {
                double wx, wy, wz;
                if (TryReadWorkCoords(out wx, out wy, out wz))
                    tMeas.Text = Math.Abs(wx).ToString("0.000", CultureInfo.InvariantCulture);
                else
                    MessageBox.Show("NcStudio не найдена или координаты недоступны.", "DRO", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };

            Label lRes = new Label();
            lRes.Location = new Point(14, 162);
            lRes.Size = new Size(370, 24);
            lRes.ForeColor = Color.FromArgb(126, 231, 135);
            lRes.Font = new Font("Segoe UI", 9F, FontStyle.Bold);

            Button bApply = new Button();
            bApply.Text = "Рассчитать и применить";
            bApply.Location = new Point(14, 196);
            bApply.Size = new Size(220, 32);
            bApply.BackColor = Color.FromArgb(35, 134, 54);
            bApply.ForeColor = Color.White;
            bApply.FlatStyle = FlatStyle.Flat;

            Button bClose = new Button();
            bClose.Text = "Закрыть";
            bClose.Location = new Point(248, 196);
            bClose.Size = new Size(134, 32);
            bClose.BackColor = Color.FromArgb(55, 63, 80);
            bClose.ForeColor = Color.White;
            bClose.FlatStyle = FlatStyle.Flat;
            bClose.Click += delegate { dlg.Close(); };

            bApply.Click += delegate {
                double dOld = ParseD(tbBall, 2.0);
                double dReal = ParseD(tReal, 20.0);
                double dMeas = ParseD(tMeas, 20.0);
                double dEff = dOld + dReal - dMeas;
                if (dEff <= 0.1 || dEff > 20.0)
                {
                    MessageBox.Show("Получилось странное значение D = " + Fmt(dEff) + " мм. Проверьте введенные числа.", "Калибровка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                tbBall.Text = dEff.ToString("0.000", CultureInfo.InvariantCulture);
                SaveSettings();
                lRes.Text = "Новый эффективный D = " + tbBall.Text + " мм (поправка " + (dReal - dMeas).ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture) + ")";
            };

            dlg.Controls.AddRange(new Control[] { info, l1, tReal, l2, tMeas, bTakeX, lRes, bApply, bClose });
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
                        IntPtr h = CreateFileA(PIPE_NAME, 0xC0000000u, 0, IntPtr.Zero, 3, 0, IntPtr.Zero);
                        if (h == INVALID_HANDLE || h == IntPtr.Zero)
                        {
                            Thread.Sleep(35);
                            continue;
                        }
                        try
                        {
                            Encoding reqEnc = cmd.StartsWith("LOAD ") ? Encoding.UTF8 : Encoding.ASCII;
                            byte[] outBytes = reqEnc.GetBytes(cmd + "\n");
                            uint written = 0;
                            if (!WriteFile(h, outBytes, (uint)outBytes.Length, out written, IntPtr.Zero))
                            {
                                Thread.Sleep(35);
                                continue;
                            }

                            byte[] inBuf = new byte[1024];
                            uint bytesRead = 0;
                            if (!ReadFile(h, inBuf, (uint)inBuf.Length, out bytesRead, IntPtr.Zero) || bytesRead == 0)
                            {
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
                else if (k == "WX") double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out wx);
                else if (k == "WY") double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out wy);
                else if (k == "WZ") double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out wz);
                else if (k == "MX") double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out mx);
                else if (k == "MY") double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out my);
                else if (k == "MZ") double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out mz);
                else if (k == "FEED") double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out feed);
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
                            double stepL = Math.Max(1.0, ParseD(tbAlignStep, 100.0));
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
                                if (millForm != null)
                                    millForm.ApplyProbedPartAngle(angleDeg, Math.Abs(angleDeg) > 0.02);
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
                if (millForm != null && !millForm.IsDisposed)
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
            EnsureEmbeddedMillForm();
            SwitchTab(2);
            millForm.LoadContourFromScan();
        }

        public void OpenMillFormWithFeature(int featureId)
        {
            EnsureEmbeddedMillForm();
            SwitchTab(2);
            millForm.LoadFeatureFromScan(featureId);
        }

        public void RunUiSelfTest()
        {
            SwitchTab(1);
            Application.DoEvents();
            if (scanForm != null) scanForm.RunExportSelfTest();
            SwitchTab(2);
            Application.DoEvents();
            if (millForm != null) millForm.RunMillSelfTest();
            SwitchTab(0);
            Application.DoEvents();
            BtnMiniToggle_Click(this, EventArgs.Empty);
            Application.DoEvents();
            BtnMiniToggle_Click(this, EventArgs.Empty);
            Application.DoEvents();
            this.Size = new Size(980, 600);
            Application.DoEvents();
            this.Size = fullSize;
            Application.DoEvents();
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
        public ScanPoint(string label, double x, double y, double z)
        {
            Label = label; X = x; Y = y; Z = z; FeatureId = 1; DirTag = "MAN";
        }
        public ScanPoint(string label, double x, double y, double z, int featureId, string dirTag)
        {
            Label = label; X = x; Y = y; Z = z; FeatureId = featureId; DirTag = dirTag ?? "MAN";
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
            for (int i = 0; i < Corners.Count; i++) f.Corners.Add(Corners[i]);
            f.PointCount = PointCount;
            f.SourceTag = SourceTag;
            for (int i = 0; i < Slices.Count; i++) f.Slices.Add(Slices[i].Clone());
            return f;
        }

        private static bool FitCircle2D(List<ScanPoint> pts, out double cx, out double cy, out double diam, out double maxErr)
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

            // Kasa least-squares circle fit shifted by centroid
            double mx = 0, my = 0;
            for (int i = 0; i < pts.Count; i++) { mx += pts[i].X; my += pts[i].Y; }
            mx /= pts.Count; my /= pts.Count;

            double Suu = 0, Svv = 0, Suv = 0, Suuu = 0, Svvv = 0, Suvv = 0, Svuu = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                double u = pts[i].X - mx;
                double v = pts[i].Y - my;
                Suu += u * u; Svv += v * v; Suv += u * v;
                Suuu += u * u * u; Svvv += v * v * v;
                Suvv += u * v * v; Svuu += v * u * u;
            }
            double det = Suu * Svv - Suv * Suv;
            if (Math.Abs(det) > 1e-6)
            {
                double b1 = 0.5 * (Suuu + Suvv);
                double b2 = 0.5 * (Svvv + Svuu);
                double uc = (b1 * Svv - b2 * Suv) / det;
                double vc = (b2 * Suu - b1 * Suv) / det;
                double r2 = uc * uc + vc * vc + (Suu + Svv) / pts.Count;
                if (r2 > 0 && !double.IsNaN(r2) && !double.IsInfinity(r2))
                {
                    double r = Math.Sqrt(r2);
                    double candCx = mx + uc;
                    double candCy = my + vc;
                    double candDiam = 2.0 * r;
                    if (!double.IsNaN(candDiam) && !double.IsInfinity(candDiam) && candDiam > 0.05 && candDiam < 50000.0)
                    {
                        double maxE = 0;
                        for (int i = 0; i < pts.Count; i++)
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
                                if (FitCircle2D(curLayer, out scx, out scy, out sd, out se))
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
                    if (FitCircle2D(curLayer, out scx, out scy, out sd, out se))
                        Slices.Add(new CircleSlice(scx, scy, layerMeanZ, sd, se, curLayer.Count));
                }

                // Fallback: if no Z-layer had >= 2 valid points, fit all xyPts together
                if (Slices.Count == 0)
                {
                    double scx, scy, sd, se;
                    if (FitCircle2D(xyPts, out scx, out scy, out sd, out se))
                    {
                        double mz = 0;
                        for (int i = 0; i < xyPts.Count; i++) mz += xyPts[i].Z;
                        mz /= xyPts.Count;
                        Slices.Add(new CircleSlice(scx, scy, mz, sd, se, xyPts.Count));
                    }
                }

                if (Slices.Count > 0)
                {
                    CircleSlice top = Slices[Slices.Count - 1];
                    CenterX = top.CenterX;
                    CenterY = top.CenterY;
                    Diameter = top.Diameter;
                    MaxErr = top.MaxErr;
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
                MaxErr = ZTop - ZBottom;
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
        private List<ScanPoint> points = new List<ScanPoint>();
        private List<MeasuredFeature> features = new List<MeasuredFeature>();
        private int nextFeatureId = 1;
        private bool suppressFeatEvent = false;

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
        private Button btnDelFeat, btnNewFeat, btnDelPt, btnClrPts, btnSetZero, btnToMill;
        private ToolTip scanTip = new ToolTip();

        private static readonly Color[] FeatColors = new Color[] {
            Color.FromArgb(80, 220, 255),
            Color.FromArgb(126, 231, 135),
            Color.FromArgb(255, 195, 85),
            Color.FromArgb(235, 135, 255),
            Color.FromArgb(255, 120, 120),
            Color.FromArgb(165, 240, 210)
        };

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

        private void InitScanUI()
        {
            this.Text = "КИМ-обмер элементов + 2D/3D сборка детали (NcStudio 5.5.60)";
            this.Size = new Size(1160, 650);
            this.MinimumSize = new Size(940, 500);
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = Color.FromArgb(22, 26, 34);
            this.ForeColor = Color.FromArgb(230, 234, 240);
            this.Font = new Font("Segoe UI", 8.8F);

            // === SPLIT CONTAINER (Left: CMM Controls + Points + Bottom Bar | Right: VisHeader + 2D/3D/Heatmap) ===
            SplitContainer splitScan = new SplitContainer();
            splitScan.Size = new Size(1100, 580);
            splitScan.Dock = DockStyle.Fill;
            splitScan.Orientation = Orientation.Vertical;
            splitScan.SplitterWidth = 6;
            splitScan.BackColor = Color.FromArgb(22, 26, 34);
            splitScan.SizeChanged += delegate {
                if (!scanSplitterInit && splitScan.Width >= 600)
                {
                    scanSplitterInit = true;
                    try { splitScan.SplitterDistance = Math.Max(360, Math.Min(730, splitScan.Width - 300)); } catch { }
                }
                ResizeLvPointsLastColumn();
            };
            splitScan.SplitterMoved += delegate { ResizeLvPointsLastColumn(); };
            this.Controls.Add(splitScan);

            // === Group 1: Feature-Based CMM + Compass Probe Pad ===
            GroupBox gbMan = new GroupBox();
            gbMan.Text = "КИМ-обмер элементов и компас-щуп (DLL)";
            gbMan.ForeColor = Color.FromArgb(96, 165, 250);
            gbMan.Location = new Point(10, 8);
            gbMan.Size = new Size(402, 206);
            gbMan.BackColor = Color.FromArgb(31, 37, 50);
            splitScan.Panel1.Controls.Add(gbMan);

            cbFeature = new ComboBox();
            cbFeature.DropDownStyle = ComboBoxStyle.DropDownList;
            cbFeature.Location = new Point(10, 20);
            cbFeature.Size = new Size(348, 22);
            cbFeature.BackColor = Color.FromArgb(22, 25, 32);
            cbFeature.ForeColor = Color.White;
            cbFeature.SelectedIndexChanged += delegate {
                if (!suppressFeatEvent) RefreshFeatureSummary();
            };

            btnDelFeat = new Button();
            btnDelFeat.Text = "X";
            btnDelFeat.Location = new Point(362, 19);
            btnDelFeat.Size = new Size(30, 24);
            btnDelFeat.BackColor = Color.FromArgb(95, 45, 52);
            btnDelFeat.ForeColor = Color.White;
            btnDelFeat.FlatStyle = FlatStyle.Flat;
            btnDelFeat.Click += BtnDelFeature_Click;
            scanTip.SetToolTip(btnDelFeat, "Удалить выбранный элемент и все его точки.");

            cbNewFeatKind = new ComboBox();
            cbNewFeatKind.DropDownStyle = ComboBoxStyle.DropDownList;
            cbNewFeatKind.Location = new Point(10, 48);
            cbNewFeatKind.Size = new Size(168, 22);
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
            chkFeatInternal.Location = new Point(184, 50);
            chkFeatInternal.Size = new Size(68, 20);
            chkFeatInternal.ForeColor = Color.LightGray;

            btnNewFeat = new Button();
            btnNewFeat.Text = "+ Новый элемент";
            btnNewFeat.Location = new Point(256, 47);
            btnNewFeat.Size = new Size(136, 24);
            btnNewFeat.BackColor = Color.FromArgb(35, 134, 54);
            btnNewFeat.ForeColor = Color.White;
            btnNewFeat.FlatStyle = FlatStyle.Flat;
            btnNewFeat.Font = new Font("Segoe UI", 8.2F, FontStyle.Bold);
            btnNewFeat.Click += BtnNewFeature_Click;

            // Directional Compass buttons (Probe G904 OR Manual Jog G91)
            btnDirYp = MakeCompassBtn("↑ Y+", 68, 78, 58, 26, Color.FromArgb(31, 92, 168));
            btnDirYp.Click += delegate { RunDirectionalTouch("Y", 1); };

            btnDirZp = MakeCompassBtn("▲ Z+", 128, 78, 58, 26, Color.FromArgb(52, 92, 74));
            btnDirZp.Click += delegate { RunDirectionalJog("Z", 1); };

            btnDirXm = MakeCompassBtn("← X-", 10, 106, 56, 26, Color.FromArgb(31, 92, 168));
            btnDirXm.Click += delegate { RunDirectionalTouch("X", -1); };

            btnDirZm = MakeCompassBtn("▼ Z-", 68, 106, 58, 26, Color.FromArgb(148, 86, 24));
            btnDirZm.Click += delegate { RunDirectionalTouch("Z", -1); };

            btnDirXp = MakeCompassBtn("X+ →", 128, 106, 58, 26, Color.FromArgb(31, 92, 168));
            btnDirXp.Click += delegate { RunDirectionalTouch("X", 1); };

            btnCompStop = MakeCompassBtn("СТОП", 10, 134, 56, 26, Color.FromArgb(168, 42, 42));
            btnCompStop.Click += delegate {
                scanStopRequested = true;
                lblDelta.Text = "СТОП отправлен!";
                main.TriggerEmergencyStopAll();
            };

            btnDirYm = MakeCompassBtn("↓ Y-", 68, 134, 58, 26, Color.FromArgb(31, 92, 168));
            btnDirYm.Click += delegate { RunDirectionalTouch("Y", -1); };

            btnAuto4 = MakeCompassBtn("Авто 4т.", 128, 134, 68, 26, Color.FromArgb(35, 118, 72));
            btnAuto4.Click += BtnAuto4Touch_Click;

            chkJogMode = new CheckBox();
            chkJogMode.Text = "Ручн. переезд, мм:";
            chkJogMode.Checked = false;
            chkJogMode.Location = new Point(196, 77);
            chkJogMode.Size = new Size(140, 20);
            chkJogMode.ForeColor = Color.FromArgb(255, 209, 102);

            tbJogStep = new TextBox();
            tbJogStep.Text = "10";
            tbJogStep.Location = new Point(340, 76);
            tbJogStep.Size = new Size(52, 21);
            tbJogStep.BackColor = Color.FromArgb(22, 25, 32);
            tbJogStep.ForeColor = Color.White;
            tbJogStep.BorderStyle = BorderStyle.FixedSingle;

            chkCompR = new CheckBox();
            chkCompR.Text = "Учет R шарика (±D/2)";
            chkCompR.Checked = true;
            chkCompR.Location = new Point(196, 99);
            chkCompR.Size = new Size(196, 19);
            chkCompR.ForeColor = Color.FromArgb(200, 225, 255);

            btnAddCur = new Button();
            btnAddCur.Text = "+ Записать XYZ (вручную)";
            btnAddCur.Location = new Point(196, 120);
            btnAddCur.Size = new Size(196, 24);
            btnAddCur.BackColor = Color.FromArgb(46, 98, 72);
            btnAddCur.ForeColor = Color.White;
            btnAddCur.FlatStyle = FlatStyle.Flat;
            btnAddCur.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            btnAddCur.Click += BtnAddCurrent_Click;

            lblDelta = new Label();
            lblDelta.Text = "Нажмите направление";
            lblDelta.Location = new Point(196, 146);
            lblDelta.Size = new Size(198, 17);
            lblDelta.ForeColor = Color.FromArgb(180, 195, 215);
            lblDelta.Font = new Font("Segoe UI", 7.6F);

            lblFeatSummary = new Label();
            lblFeatSummary.Text = "Элемент: выберите или замерьте точки";
            lblFeatSummary.Location = new Point(10, 166);
            lblFeatSummary.Size = new Size(230, 34);
            lblFeatSummary.BackColor = Color.FromArgb(22, 26, 34);
            lblFeatSummary.ForeColor = Color.FromArgb(255, 215, 130);
            lblFeatSummary.Font = new Font("Consolas", 7.6F, FontStyle.Bold);
            lblFeatSummary.TextAlign = ContentAlignment.MiddleLeft;
            lblFeatSummary.Padding = new Padding(6, 0, 0, 0);

            btnCorners = new Button();
            btnCorners.Text = "По углам";
            btnCorners.Location = new Point(244, 170);
            btnCorners.Size = new Size(86, 26);
            btnCorners.BackColor = Color.FromArgb(35, 96, 118);
            btnCorners.ForeColor = Color.White;
            btnCorners.FlatStyle = FlatStyle.Flat;
            btnCorners.FlatAppearance.BorderColor = Color.FromArgb(58, 130, 158);
            btnCorners.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            btnCorners.Click += BtnCorners_Click;
            scanTip.SetToolTip(btnCorners, "Задать прямоугольную деталь или карман по 2 противоположным углам или по 3–4 углам с углом поворота.");

            Button btnCopySummary = new Button();
            btnCopySummary.Text = "Копир.";
            btnCopySummary.Location = new Point(334, 170);
            btnCopySummary.Size = new Size(58, 26);
            btnCopySummary.BackColor = Color.FromArgb(46, 56, 74);
            btnCopySummary.ForeColor = Color.White;
            btnCopySummary.FlatStyle = FlatStyle.Flat;
            btnCopySummary.FlatAppearance.BorderColor = Color.FromArgb(66, 80, 106);
            btnCopySummary.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            btnCopySummary.Click += delegate {
                MeasuredFeature f = GetActiveFeature();
                string txt = (f != null) ? f.SummaryText() : lblFeatSummary.Text;
                try
                {
                    if (!string.IsNullOrEmpty(txt))
                    {
                        Clipboard.SetText(txt);
                        lblDelta.Text = "Сводка КИМ скопирована";
                    }
                }
                catch { }
            };
            scanTip.SetToolTip(btnCopySummary, "Скопировать сводку активного элемента КИМ в буфер обмена.");

            gbMan.Controls.AddRange(new Control[] {
                cbFeature, btnDelFeat, cbNewFeatKind, chkFeatInternal, btnNewFeat,
                btnDirYp, btnDirZp, btnDirXm, btnDirZm, btnDirXp, btnCompStop, btnDirYm, btnAuto4,
                chkJogMode, tbJogStep, chkCompR, btnAddCur, lblDelta, lblFeatSummary, btnCorners, btnCopySummary
            });

            // === Group 2: Auto Z Grid Scan ===
            GroupBox gbGrid = new GroupBox();
            gbGrid.Text = "Карта неровности плоскости Z (сетка DLL)";
            gbGrid.ForeColor = Color.FromArgb(96, 165, 250);
            gbGrid.Location = new Point(420, 8);
            gbGrid.Size = new Size(Math.Max(260, splitScan.Panel1.ClientSize.Width - 428), 206);
            gbGrid.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            gbGrid.BackColor = Color.FromArgb(31, 37, 50);
            splitScan.Panel1.Controls.Add(gbGrid);

            Label lGridHint = new Label();
            lGridHint.Text = "Снимает рельеф поверхности Z(X,Y) змейкой для стола/заготовки";
            lGridHint.Location = new Point(10, 20);
            lGridHint.Size = new Size(320, 16);
            lGridHint.ForeColor = Color.FromArgb(170, 188, 212);
            lGridHint.Font = new Font("Segoe UI", 7.6F);
            gbGrid.Controls.Add(lGridHint);

            AddGridField(gbGrid, "Размер X (мм):", "50", out tbSizeX, 10, 42);
            AddGridField(gbGrid, "Размер Y (мм):", "50", out tbSizeY, 112, 42);
            AddGridField(gbGrid, "Безопасн. Z (+мм):", main.GetSafeZ().ToString("0.#", CultureInfo.InvariantCulture), out tbSafeZ, 214, 42);

            AddGridField(gbGrid, "Шаг X (мм):", "10", out tbStepX, 10, 86);
            AddGridField(gbGrid, "Шаг Y (мм):", "10", out tbStepY, 112, 86);

            lblGridCount = new Label();
            lblGridCount.Location = new Point(214, 104);
            lblGridCount.Size = new Size(98, 22);
            lblGridCount.ForeColor = Color.FromArgb(190, 220, 255);
            lblGridCount.Font = new Font("Segoe UI", 8.2F, FontStyle.Bold);
            gbGrid.Controls.Add(lblGridCount);

            btnGridStart = new Button();
            btnGridStart.Text = "Старт сетки Z (DLL)";
            btnGridStart.Location = new Point(10, 134);
            btnGridStart.Size = new Size(150, 28);
            btnGridStart.BackColor = Color.FromArgb(148, 86, 24);
            btnGridStart.ForeColor = Color.White;
            btnGridStart.FlatStyle = FlatStyle.Flat;
            btnGridStart.Font = new Font("Segoe UI", 8.4F, FontStyle.Bold);
            btnGridStart.Click += BtnGridStart_Click;

            btnGridStop = new Button();
            btnGridStop.Text = "СТОП";
            btnGridStop.Location = new Point(166, 134);
            btnGridStop.Size = new Size(70, 28);
            btnGridStop.BackColor = Color.FromArgb(168, 42, 42);
            btnGridStop.ForeColor = Color.White;
            btnGridStop.FlatStyle = FlatStyle.Flat;
            btnGridStop.Font = new Font("Segoe UI", 8.4F, FontStyle.Bold);
            btnGridStop.Click += delegate {
                scanStopRequested = true;
                lblProgress.Text = "Остановка...";
                main.TriggerEmergencyStopAll();
            };

            lblProgress = new Label();
            lblProgress.Text = "Готово";
            lblProgress.Location = new Point(10, 170);
            lblProgress.Size = new Size(320, 24);
            lblProgress.ForeColor = Color.FromArgb(126, 231, 135);
            lblProgress.Font = new Font("Segoe UI", 8.2F);

            gbGrid.Controls.AddRange(new Control[] { btnGridStart, btnGridStop, lblProgress });

            // === Points Table (ListView) ===
            lvPoints = new ListView();
            lvPoints.Location = new Point(10, 222);
            lvPoints.Size = new Size(Math.Max(400, splitScan.Panel1.ClientSize.Width - 18), Math.Max(150, splitScan.Panel1.ClientSize.Height - 274));
            lvPoints.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            lvPoints.View = View.Details;
            lvPoints.FullRowSelect = true;
            lvPoints.GridLines = true;
            lvPoints.MultiSelect = true;
            lvPoints.BackColor = Color.FromArgb(17, 20, 26);
            lvPoints.ForeColor = Color.FromArgb(220, 230, 240);
            lvPoints.Font = new Font("Consolas", 8.8F);
            lvPoints.OwnerDraw = true;
            lvPoints.DrawColumnHeader += delegate(object s, DrawListViewColumnHeaderEventArgs de) {
                using (Brush bg = new SolidBrush(Color.FromArgb(42, 48, 60)))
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
            lvPoints.DrawItem += delegate(object s, DrawListViewItemEventArgs de) {
                de.DrawDefault = false;
            };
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
            lvPoints.Columns.Add("#", 34);
            lvPoints.Columns.Add("Элемент", 142);
            lvPoints.Columns.Add("Напр.", 52);
            lvPoints.Columns.Add("X (мм)", 102);
            lvPoints.Columns.Add("Y (мм)", 102);
            lvPoints.Columns.Add("Z (мм)", 102);
            lvPoints.Columns.Add("Δ от пред.", 194);
            lvPoints.SizeChanged += delegate { ResizeLvPointsLastColumn(); };
            lvPoints.SelectedIndexChanged += delegate { UpdateDeltaInfo(); if (pnlScanPlot != null) pnlScanPlot.Invalidate(); };
            lvPoints.KeyDown += delegate(object s, KeyEventArgs ke) {
                if (ke.KeyCode == Keys.Delete && !isScanning) { BtnDelete_Click(s, EventArgs.Empty); }
            };
            splitScan.Panel1.Controls.Add(lvPoints);
            ResizeLvPointsLastColumn();

            // === Right Visualization Panel (Dock-based, zero overlaps) ===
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
            scanTip.SetToolTip(btnScanResetView, "Сбросить масштаб, сдвиг и углы 3D-обзора.");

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
                {
                    isDragging3D = true;
                    dragStartPt = me.Location;
                }
                else if (me.Button == MouseButtons.Right || me.Button == MouseButtons.Middle || (cbViewMode.SelectedIndex != 1 && me.Button == MouseButtons.Left))
                {
                    isPanningScan = true;
                    lastScanPanPt = me.Location;
                }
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

            // === Bottom Bar inside Panel1 ===
            Panel pnlScanBottom = new Panel();
            pnlScanBottom.Dock = DockStyle.Bottom;
            pnlScanBottom.Height = 42;
            pnlScanBottom.BackColor = Color.FromArgb(22, 26, 34);
            splitScan.Panel1.Controls.Add(pnlScanBottom);

            int by = 4;
            btnDelPt = MakeActionBtn("Удалить", 6, by, 70, Color.FromArgb(75, 50, 56));
            btnDelPt.Click += BtnDelete_Click;

            btnClrPts = MakeActionBtn("Очистить", 80, by, 72, Color.FromArgb(75, 50, 56));
            btnClrPts.Click += delegate {
                if (points.Count == 0) return;
                if (MessageBox.Show("Удалить ВСЕ записанные точки КИМ (" + points.Count + " шт.)?", "Очистка точек", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
                points.Clear();
                RefreshAllFeaturesAndUI();
            };

            btnSetZero = MakeActionBtn("0 в центр XY", 156, by, 108, Color.FromArgb(31, 118, 138));
            btnSetZero.Click += delegate {
                MeasuredFeature f = GetActiveFeature();
                if (f == null || !f.Valid)
                {
                    MessageBox.Show("Сначала замерьте элемент (минимум 2 точки), чтобы вычислить его центр!", "Обнуление X0 Y0", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                double cx = f.CenterX, cy = f.CenterY;
                if (MessageBox.Show(string.Format(CultureInfo.InvariantCulture,
                    "Перенести рабочий ноль X0 Y0 в NcStudio прямо в центр «{0}»?\r\nСдвиг: X={1:0.000}, Y={2:0.000}\r\n(Станок НЕ двигается, SetWorkcoor срабатывает мгновенно!)",
                    f.Name, cx, cy), "SetWorkcoor (G54)", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
                string err;
                if (!main.SetWorkZeroAt(3 /* XY */, cx, cy, 0.0, out err))
                {
                    MessageBox.Show(err, "SetWorkcoor", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                // Shift all recorded points so the 2D/3D blueprint stays aligned with the new NcStudio X0 Y0
                for (int i = 0; i < points.Count; i++)
                {
                    points[i].X -= cx;
                    points[i].Y -= cy;
                }
                RefreshAllFeaturesAndUI();
                lblDelta.Text = "Ноль X0 Y0 перенесён в центр!";
                lblDelta.ForeColor = Color.FromArgb(126, 231, 135);
            };

            btnToMill = MakeActionBtn("В Фрезеровку ->", 268, by, 122, Color.FromArgb(148, 86, 24));
            btnToMill.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            btnToMill.Click += delegate {
                MeasuredFeature f = GetActiveFeature();
                main.UpdateLastScanData(points, features);
                if (f != null && f.Valid)
                    main.OpenMillFormWithFeature(f.Id);
                else
                    main.OpenMillFormWithScanContour();
            };

            Button bCsv = MakeActionBtn("Экспорт CSV", 394, by, 100, Color.FromArgb(35, 134, 54));
            bCsv.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            bCsv.Click += BtnExportCsv_Click;

            Button bXyz = MakeActionBtn("Экспорт XYZ", 498, by, 100, Color.FromArgb(31, 92, 168));
            bXyz.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            bXyz.Click += BtnExportXyz_Click;

            Button bDxf = MakeActionBtn("Экспорт DXF", 602, by, 104, Color.FromArgb(118, 72, 152));
            bDxf.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            bDxf.Click += BtnExportDxf_Click;

            pnlScanBottom.Controls.AddRange(new Control[] { btnDelPt, btnClrPts, btnSetZero, btnToMill, bCsv, bXyz, bDxf });
        }

        private Button MakeCompassBtn(string text, int x, int y, int w, int h, Color bg)
        {
            Button b = new Button();
            b.Text = text; b.Location = new Point(x, y); b.Size = new Size(w, h);
            b.BackColor = bg; b.ForeColor = Color.White; b.FlatStyle = FlatStyle.Flat;
            b.Font = new Font("Segoe UI", 8.2F, FontStyle.Bold);
            return b;
        }

        private Button MakeActionBtn(string text, int x, int y, int w, Color bg)
        {
            Button b = new Button();
            b.Text = text; b.Location = new Point(x, y); b.Size = new Size(w, 34);
            b.BackColor = bg; b.ForeColor = Color.White; b.FlatStyle = FlatStyle.Flat;
            b.Font = new Font("Segoe UI", 8.6F, FontStyle.Bold);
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
            double v;
            if (double.TryParse(tb.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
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
            lvPoints.Columns[lvPoints.Columns.Count - 1].Width = Math.Max(90, rem);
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
                            SafeBeginInvoke(delegate {
                                points.Add(new ScanPoint(lbl, wx, wy, wz, fid, dTag));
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

                            SafeBeginInvoke(delegate {
                                points.Add(new ScanPoint(dirTag, px, py, pz, fid, dirTag));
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
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int W = pnlScanPlot.ClientSize.Width;
            int H = pnlScanPlot.ClientSize.Height;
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

            int viewMode = (cbViewMode != null) ? cbViewMode.SelectedIndex : 0;

            using (Font fSmall = new Font("Consolas", 7.8F))
            using (Font fBold = new Font("Segoe UI", 8.2F, FontStyle.Bold))
            {
                if (viewMode == 1)
                {
                    // === MODE 1: 3D COMBINED ASSEMBLY (e.g. multi-diameter bushing!) ===
                    double cx = (minX + maxX) * 0.5;
                    double cy = (minY + maxY) * 0.5;
                    double cz = (minZ + maxZ) * 0.5;
                    double zMul = (chkZExag != null && chkZExag.Checked) ? 3.0 : 1.0;

                    double maxDim = Math.Max(Math.Max(spanX, spanY), Math.Max(4.0, dZ * zMul));
                    double scale = (Math.Min(W - 60, H - 70) / (maxDim * 1.3)) * scanZoom;
                    double cyaw = Math.Cos(viewYaw), syaw = Math.Sin(viewYaw);
                    double cp = Math.Cos(viewPitch), sp = Math.Sin(viewPitch);

                    // Draw 3D features combined (real Z-sliced rings, tapered/stepped bushings, rectangles)
                    int segs = 36;
                    List<KeyValuePair<int, CircleSlice>> allSlices = new List<KeyValuePair<int, CircleSlice>>();
                    for (int fi = 0; fi < features.Count; fi++)
                    {
                        MeasuredFeature f = features[fi];
                        if (!f.Valid) continue;
                        Color fc = FeatColors[fi % FeatColors.Length];
                        using (Pen fp = new Pen(fc, 1.8F))
                        using (Pen fpDim = new Pen(Color.FromArgb(130, fc.R, fc.G, fc.B), 1.1F))
                        using (Brush fb = new SolidBrush(fc))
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
                                        ring[k] = Project3D(px, py, sl.Z, cx, cy, cz, zMul, scale, cyaw, syaw, cp, sp, W, H);
                                    }
                                    rings[si] = ring;
                                    for (int k = 0; k < segs; k++)
                                    {
                                        int kn = (k + 1) % segs;
                                        g.DrawLine(fp, ring[k], ring[kn]);
                                    }
                                    PointF cLbl = Project3D(sl.CenterX, sl.CenterY, sl.Z, cx, cy, cz, zMul, scale, cyaw, syaw, cp, sp, W, H);
                                    g.DrawLine(fpDim, cLbl.X - 5, cLbl.Y, cLbl.X + 5, cLbl.Y);
                                    g.DrawLine(fpDim, cLbl.X, cLbl.Y - 5, cLbl.X, cLbl.Y + 5);
                                    string lblTxt = (slList.Count == 1)
                                        ? string.Format(CultureInfo.InvariantCulture, "Ø{0:0.00} Z{1:0.0}", sl.Diameter, sl.Z)
                                        : string.Format(CultureInfo.InvariantCulture, "Ø{0:0.00}", sl.Diameter);
                                    g.DrawString(lblTxt, fBold, fb, cLbl.X - 18, cLbl.Y - 12);
                                }
                                // Connect adjacent Z-slices inside the same feature (stepped/tapered cylinder)
                                for (int si = 0; si < rings.Length - 1; si++)
                                {
                                    if (Math.Abs(slList[si + 1].Z - slList[si].Z) <= 0.05) continue;
                                    for (int k = 0; k < segs; k += 4)
                                    {
                                        g.DrawLine(fpDim, rings[si][k], rings[si + 1][k]);
                                    }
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
                                    topR[k] = Project3D(xs[k], ys[k], zTop, cx, cy, cz, zMul, scale, cyaw, syaw, cp, sp, W, H);
                                    botR[k] = Project3D(xs[k], ys[k], zBot, cx, cy, cz, zMul, scale, cyaw, syaw, cp, sp, W, H);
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

                    // Link concentric circle slices across DIFFERENT features in 3D (multi-element bushing)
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
                                CircleSlice s1 = allSlices[i].Value;
                                CircleSlice s2 = allSlices[i + 1].Value;
                                if (Math.Abs(s2.Z - s1.Z) <= 0.2) continue;
                                double r1 = s1.Diameter * 0.5;
                                double r2 = s2.Diameter * 0.5;
                                double cd = Math.Sqrt((s2.CenterX - s1.CenterX) * (s2.CenterX - s1.CenterX) + (s2.CenterY - s1.CenterY) * (s2.CenterY - s1.CenterY));
                                if (cd <= Math.Max(r1, r2) * 1.1)
                                {
                                    for (int k = 0; k < segs; k += 4)
                                    {
                                        double a = (2.0 * Math.PI * k) / segs;
                                        PointF p1 = Project3D(s1.CenterX + r1 * Math.Cos(a), s1.CenterY + r1 * Math.Sin(a), s1.Z, cx, cy, cz, zMul, scale, cyaw, syaw, cp, sp, W, H);
                                        PointF p2 = Project3D(s2.CenterX + r2 * Math.Cos(a), s2.CenterY + r2 * Math.Sin(a), s2.Z, cx, cy, cz, zMul, scale, cyaw, syaw, cp, sp, W, H);
                                        g.DrawLine(linkPen, p1, p2);
                                    }
                                }
                            }
                        }
                    }

                    // Draw raw points in 3D
                    for (int i = 0; i < points.Count; i++)
                    {
                        ScanPoint p = points[i];
                        bool isSel = (lvPoints != null && i < lvPoints.Items.Count && lvPoints.Items[i].Selected);
                        PointF pt = Project3D(p.X, p.Y, p.Z, cx, cy, cz, zMul, scale, cyaw, syaw, cp, sp, W, H);
                        using (Brush br = new SolidBrush(isSel ? Color.Yellow : GetFeatureColor(p.FeatureId)))
                            g.FillEllipse(br, pt.X - (isSel ? 5 : 3), pt.Y - (isSel ? 5 : 3), isSel ? 10 : 6, isSel ? 10 : 6);
                        if (isSel) g.DrawEllipse(Pens.White, pt.X - 6, pt.Y - 6, 12, 12);
                    }

                    // 3D XYZ axis triad in bottom-right corner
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

                // === 2D coordinate setup ===
                int padL = 28, padR = 28, padT = 26, padB = (viewMode == 2) ? 48 : 26;
                double plotW = Math.Max(20, W - padL - padR);
                double plotH = Math.Max(20, H - padT - padB);
                double scale2D = Math.Min(plotW / spanX, plotH / spanY) * scanZoom;
                double bCx2 = (minX + maxX) * 0.5;
                double bCy2 = (minY + maxY) * 0.5;
                double ox = padL + plotW * 0.5 - bCx2 * scale2D + scanPanX;
                double oy = padT + plotH * 0.5 + bCy2 * scale2D + scanPanY;

                float xZero = (float)ox, yZero = (float)oy;
                using (Pen axPen = new Pen(Color.FromArgb(45, 60, 82), 1F))
                {
                    axPen.DashStyle = DashStyle.Dot;
                    if (xZero >= 0 && xZero <= W) g.DrawLine(axPen, xZero, padT - 6, xZero, H - padB + 4);
                    if (yZero >= 0 && yZero <= H) g.DrawLine(axPen, padL - 6, yZero, W - padR + 6, yZero);
                }

                if (viewMode == 0)
                {
                    // === MODE 0: 2D CAD BLUEPRINT OF COMBINED FEATURES ===
                    MeasuredFeature active = GetActiveFeature();
                    for (int fi = 0; fi < features.Count; fi++)
                    {
                        MeasuredFeature f = features[fi];
                        if (!f.Valid) continue;
                        Color fc = FeatColors[fi % FeatColors.Length];
                        bool isAct = (active != null && active.Id == f.Id);
                        using (Pen fp = new Pen(fc, isAct ? 2.4F : 1.6F))
                        using (Brush fb = new SolidBrush(fc))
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

                    // Plot points (highlight selected rows from table)
                    for (int i = 0; i < points.Count; i++)
                    {
                        ScanPoint p = points[i];
                        bool isSel = (lvPoints != null && i < lvPoints.Items.Count && lvPoints.Items[i].Selected);
                        float sx = (float)(ox + p.X * scale2D);
                        float sy = (float)(oy - p.Y * scale2D);
                        if (isSel)
                        {
                            using (Pen selP = new Pen(Color.Yellow, 2.0F))
                                g.DrawEllipse(selP, sx - 7, sy - 7, 14, 14);
                        }
                        using (Brush br = new SolidBrush(GetFeatureColor(p.FeatureId)))
                            g.FillEllipse(br, sx - 3.5F, sy - 3.5F, 7, 7);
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
                    // === MODE 2: Z HEATMAP (GRID - prefer Z- points so XY edges don't skew scale) ===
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
                    for (int i = 0; i < hmPts.Count; i++)
                    {
                        float sx = (float)(ox + hmPts[i].X * scale2D);
                        float sy = (float)(oy - hmPts[i].Y * scale2D);
                        double t = (hmDZ > 1e-6) ? ((hmPts[i].Z - hmMinZ) / hmDZ) : 0.3;
                        using (Brush br = new SolidBrush(HeightToColor(t)))
                            g.FillEllipse(br, sx - r, sy - r, r * 2, r * 2);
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

        private PointF Project3D(double px, double py, double pz, double cx, double cy, double cz, double zMul, double scale, double cyaw, double syaw, double cp, double sp, int W, int H)
        {
            double x = px - cx;
            double y = py - cy;
            double z = (pz - cz) * zMul;
            double rx = x * cyaw - y * syaw;
            double ry = x * syaw + y * cyaw;
            double rz = z * cp + ry * sp;
            return new PointF((float)(W * 0.5 + scanPanX + rx * scale), (float)(H * 0.5 + scanPanY - rz * scale));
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

        private void WriteCsvToFile(string filePath)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("N;Feature;Dir;X;Y;Z");
            for (int i = 0; i < points.Count; i++)
            {
                ScanPoint p = points[i];
                string fn = GetFeatureNameById(p.FeatureId).Replace(";", ",").Replace("\"", "'").Replace("\r", " ").Replace("\n", " ");
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0};{1};{2};{3:0.000};{4:0.000};{5:0.000}",
                    i + 1, fn, p.DirTag, p.X, p.Y, p.Z));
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
                    double[] xs = new double[] { f.MinX, f.MaxX, f.MaxX, f.MinX };
                    double[] ys = new double[] { f.MinY, f.MinY, f.MaxY, f.MaxY };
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

    public class ToolpathSeg
    {
        public double X1, Y1, Z1, X2, Y2, Z2;
        public int Kind; // 0 = rapid, 1 = cut, 2 = part outline, 3 = lead-in/out/ramp
        public ToolpathSeg(double x1, double y1, double x2, double y2, int kind)
        {
            X1 = x1; Y1 = y1; Z1 = 0; X2 = x2; Y2 = y2; Z2 = 0; Kind = kind;
        }
        public ToolpathSeg(double x1, double y1, double z1, double x2, double y2, double z2, int kind)
        {
            X1 = x1; Y1 = y1; Z1 = z1; X2 = x2; Y2 = y2; Z2 = z2; Kind = kind;
        }
    }

    public class MillForm : Form
    {
        private MainForm main;
        private Panel pnlLeft, pnlOpChamfer, pnlOpFace, pnlOpBore, pnlOpPocket;
        private GroupBox gbSource, gbEntry, gbCommon;
        private BufferedPanel pnlToolpath;
        private SplitContainer splitMill;

        private ComboBox cbOp, cbChGeom, cbChOrigin, cbChEdgeDir, cbChScanSide, cbFaceOrigin, cbPocketOrigin;
        private ComboBox cbEntryZ, cbLeadType, cbCutDir;
        private Label lblFaceOrigin, lblPocketOrigin;
        private TextBox tbBaseX, tbBaseY, tbBaseZ, tbMillProbeF, tbMillProbeZF;
        private TextBox tbPartAngle, tbPartThick;
        private CheckBox chkApplyAngle;
        private Label lblApplyAngle;
        private Button btnMillCorners, btnProbeAngle;
        private bool activeRotActive = false;
        private double activeRotCx = 0.0, activeRotCy = 0.0, activeRotRad = 0.0, activeRotDeg = 0.0, activeRotCos = 1.0, activeRotSin = 0.0;
        private double lastCutDepth = 0.0;
        private int lastStockKind = 0; // 0=none, 1=rect, 2=circle
        private double lastStockX0 = 0, lastStockY0 = 0, lastStockX1 = 0, lastStockY1 = 0;
        private double lastStockCx = 0, lastStockCy = 0, lastStockR = 0;
        private TextBox tbPocketX, tbPocketY, tbPocketDepth, tbPocketPassZ, tbPocketToolD, tbPocketStepPct;
        private CheckBox chkPocketFinish;
        private bool lastChamferTooLarge = false;
        private Button btnQuickProbe;
        private Label lblProbeHint;
        private CheckBox chkMill3D, chkShowRest;
        private double lastCutToolD = 0.0;
        private Bitmap restBitmap = null;
        private double restWorldX0 = 0, restWorldY0 = 0, restWorldX1 = 0, restWorldY1 = 0;
        private double lastCoveragePct = -1.0;
        private double lastRestPct = -1.0;
        private int arcMismatchCount = 0;
        private string lastArcMismatch = "";
        private List<ToolpathSeg> localPreviewSegs = new List<ToolpathSeg>();
        private double millYaw = -0.65, millPitch = 0.62;
        private double millZoom = 1.0, millPanX = 0.0, millPanY = 0.0;
        private bool isDraggingMill3D = false, isPanningMill = false;
        private Point lastMillDragPt, lastMillPanPt;
        private double trackZ = 0.0;
        private volatile bool isMillProbing = false;
        private volatile bool millStopRequested = false;
        private System.Windows.Forms.Timer regenDebounceTimer;
        private Label lblCodeStats;
        private ToolTip millTip = new ToolTip();
        private Label lblChDimX, lblChDimY, lblChOrigin, lblChEdgeDir, lblChScanInfo, lblChCalc, lblMillStatus, lblUseG02G03;
        private TextBox tbChDimX, tbChDimY, tbChSize, tbChToolD, tbChTipD, tbChExtraZ;
        private CheckBox chkChClosed, chkUseG02G03;
        private Button btnChReloadScan, btnRefreshCmmTargets;
        private CheckedListBox clbCmmTargets;
        private List<int> cmmTargetIds = new List<int>();
        private bool suppressCmmCheck = false;

        private TextBox tbFaceX, tbFaceY, tbFaceToolD, tbFaceStepPct, tbFaceTotalZ, tbFacePassZ, tbFaceOver, tbFaceOverY;
        private TextBox tbBoreHoleD, tbBoreDepth, tbBoreToolD, tbBorePitchZ;
        private CheckBox chkBoreSpring;

        private TextBox tbFeedEntry, tbLeadSize, tbRampDeg, tbOverlap;
        private TextBox tbSpindle, tbFeedXY, tbFeedZ, tbSafeZ, tbApproachZ, tbMillCode;
        private List<ToolpathSeg> previewSegs = new List<ToolpathSeg>();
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
            RegenerateMillCode();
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
            dst["mill_ch_origin"] = cbChOrigin.SelectedIndex.ToString();
            dst["mill_ch_edgedir"] = cbChEdgeDir.SelectedIndex.ToString();
            dst["mill_face_origin"] = cbFaceOrigin.SelectedIndex.ToString();
            dst["mill_pocket_origin"] = cbPocketOrigin.SelectedIndex.ToString();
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
                SetComboSafe(cbChOrigin, src, "mill_ch_origin");
                SetComboSafe(cbChEdgeDir, src, "mill_ch_edgedir");
                SetComboSafe(cbFaceOrigin, src, "mill_face_origin");
                SetComboSafe(cbPocketOrigin, src, "mill_pocket_origin");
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
                SetCheckSafe(chkShowRest, src, "mill_show_rest");
                SetCheckSafe(chkApplyAngle, src, "mill_apply_angle");
                SetTextSafe(tbPartAngle, src, "mill_part_angle");
                SetTextSafe(tbPartThick, src, "mill_part_thick");
            }
            finally { suppressMillRegen = false; }
            UpdateOpVisibility();
            RegenerateMillCode();
        }

        public void RunMillSelfTest()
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

            // v5.4.0: Strict arc invariant matrix across ALL operations x entryZ x leadType x G02/G03 x rotation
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

            // v5.4.0: Verify FaceMill rest coverage (over=0 -> corners > 0%, over=0.6*D -> < 0.5%)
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

            // v5.4.0: Verify RectPocket rest coverage detects uncovered corners (> 0%)
            cbOp.SelectedIndex = 3;
            cbEntryZ.SelectedIndex = 0;
            cbLeadType.SelectedIndex = 0;
            RegenerateMillCode();
            if (lastRestPct <= 0.0)
                throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                    "RectPocket expected corner rest > 0%, got {0:0.00}%", lastRestPct));

            // v5.3.0: Verify reactive G54 base X/Y/Z
            cbOp.SelectedIndex = 0;
            cbChGeom.SelectedIndex = 2; // hole
            cbLeadType.SelectedIndex = 0;
            chkUseG02G03.Checked = true;
            chkApplyAngle.Checked = false;
            tbBaseX.Text = "0.000"; tbBaseY.Text = "0.000"; tbBaseZ.Text = "0.000";
            RegenerateMillCode();
            string base0 = tbMillCode.Text ?? "";
            tbBaseX.Text = "25.000"; tbBaseY.Text = "15.000"; tbBaseZ.Text = "2.000";
            RegenerateMillCode();
            string base1 = tbMillCode.Text ?? "";
            if (base0 == base1 || !base1.Contains("X") || !base1.Contains("Z"))
                throw new InvalidOperationException("Changing tbBaseX/Y/Z did not update G-code");

            // v5.3.0: Verify part rotation (including G02/G03 I/J)
            tbPartAngle.Text = "15.00";
            chkApplyAngle.Checked = false;
            RegenerateMillCode();
            string rotOff = tbMillCode.Text ?? "";
            chkApplyAngle.Checked = true;
            RegenerateMillCode();
            string rotOn = tbMillCode.Text ?? "";
            if (rotOff == rotOn || !rotOn.Contains("' PART ROTATION ="))
                throw new InvalidOperationException("chkApplyAngle=true (15 deg) did not rotate G-code");
            if (!rotOn.Contains("G02 ") && !rotOn.Contains("G03 "))
                throw new InvalidOperationException("Rotated G-code missing G02/G03 I/J");

            // v5.3.0: Verify oriented 3/4-corner solver (BL=Угол1, TR=Угол2, BR=Угол3, TL=Угол4)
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

            // v5.3.0: Verify tbPartThick & tbPocketDepth
            if (tbPartThick == null || !tbPartThick.Enabled)
                throw new InvalidOperationException("tbPartThick must exist and be enabled");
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

            // v5.5.0: Verify 2-point edge angle calculation for all 4 edges (+12 deg)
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
            double corrW = (60.0 / c12) * c12;
            double corrH = (40.0 / c12) * c12;
            if (Math.Abs(corrW - 60.0) > 1e-3 || Math.Abs(corrH - 40.0) > 1e-3)
                throw new InvalidOperationException("Skew-corrected width calculation mismatch");

            // Restore defaults
            tbBaseX.Text = "0.000"; tbBaseY.Text = "0.000"; tbBaseZ.Text = "0.000";
            tbPartAngle.Text = "0.00"; chkApplyAngle.Checked = false;
            tbPartThick.Text = "10.0"; tbPocketDepth.Text = "5.0";
            cbOp.SelectedIndex = 0;
            cbChGeom.SelectedIndex = 0;
            chkUseG02G03.Checked = false;
            cbLeadType.SelectedIndex = 0;
            RegenerateMillCode();
            Application.DoEvents();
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
            RegenerateMillCode();
        }

        public void LoadFeatureFromScan(int featureId)
        {
            suppressMillRegen = true;
            RefreshMeasuredSources(featureId);
            suppressMillRegen = false;
            ApplyFeatureToCurrentOp(GetSelectedSourceFeature(), true);
            UpdateOpVisibility();
            RegenerateMillCode();
        }

        private void InitMillUI()
        {
            this.Text = "Быстрая фрезеровка (Conversational CAM) — NcStudio 5.5.60";
            this.Size = new Size(1120, 720);
            this.MinimumSize = new Size(980, 620);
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

            // === 1. OPERATION FIRST (ShopMill / Manual Guide i style) ===
            Label lOp = MakeLbl("Операция фрезеровки:", 10, 8, 290);
            lOp.ForeColor = Color.FromArgb(122, 184, 255);
            lOp.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            pnlLeft.Controls.Add(lOp);

            cbOp = new ComboBox();
            cbOp.DropDownStyle = ComboBoxStyle.DropDownList;
            cbOp.Location = new Point(10, 26);
            cbOp.Size = new Size(306, 24);
            cbOp.BackColor = Color.FromArgb(22, 25, 32);
            cbOp.ForeColor = Color.White;
            cbOp.Items.AddRange(new object[] {
                "1. Фаска 45° (Chamfer)",
                "2. Торцовка плоскости (Face Mill)",
                "3. Расточка отверстия (Спираль)",
                "4. Выборка прямоуг. кармана (Pocket)"
            });
            cbOp.SelectedIndex = 0;
            cbOp.SelectedIndexChanged += delegate {
                if (!suppressMillRegen)
                {
                    millProbePoints.Clear();
                    UpdateOpVisibility();
                    RegenerateMillCode();
                }
            };
            pnlLeft.Controls.Add(cbOp);

            // === 2. BASE & CONTEXTUAL QUICK PROBE (Haas IPS style — zero noisy lists) ===
            gbSource = new GroupBox();
            gbSource.Text = "Привязка, углы и замер щупом";
            gbSource.ForeColor = Color.FromArgb(126, 231, 135);
            gbSource.Location = new Point(10, 56);
            gbSource.Size = new Size(306, 166);
            gbSource.BackColor = Color.FromArgb(35, 41, 52);
            pnlLeft.Controls.Add(gbSource);

            btnQuickProbe = new Button();
            btnQuickProbe.Text = "► Замерить щупом";
            btnQuickProbe.Location = new Point(8, 18);
            btnQuickProbe.Size = new Size(146, 26);
            btnQuickProbe.BackColor = Color.FromArgb(35, 134, 54);
            btnQuickProbe.ForeColor = Color.White;
            btnQuickProbe.FlatStyle = FlatStyle.Flat;
            btnQuickProbe.FlatAppearance.BorderSize = 0;
            btnQuickProbe.Font = new Font("Segoe UI", 8.0F, FontStyle.Bold);
            btnQuickProbe.Click += BtnQuickProbe_Click;

            btnMillCorners = new Button();
            btnMillCorners.Text = "По углам";
            btnMillCorners.Location = new Point(158, 18);
            btnMillCorners.Size = new Size(86, 26);
            btnMillCorners.BackColor = Color.FromArgb(35, 96, 118);
            btnMillCorners.ForeColor = Color.White;
            btnMillCorners.FlatStyle = FlatStyle.Flat;
            btnMillCorners.FlatAppearance.BorderColor = Color.FromArgb(58, 130, 158);
            btnMillCorners.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            btnMillCorners.Click += BtnMillCorners_Click;
            millTip.SetToolTip(btnMillCorners, "Задать базу G54, габариты и угол поворота детали по 2–4 углам (с взятием XYZ от NcStudio).");

            Button btnGrabDro = new Button();
            btnGrabDro.Text = "DRO";
            btnGrabDro.Location = new Point(248, 18);
            btnGrabDro.Size = new Size(50, 26);
            btnGrabDro.BackColor = Color.FromArgb(38, 72, 118);
            btnGrabDro.ForeColor = Color.White;
            btnGrabDro.FlatStyle = FlatStyle.Flat;
            btnGrabDro.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            btnGrabDro.Click += delegate {
                double dx, dy, dz;
                if (main.TryGetLiveDro(out dx, out dy, out dz))
                {
                    suppressMillRegen = true;
                    tbBaseX.Text = dx.ToString("0.000", CultureInfo.InvariantCulture);
                    tbBaseY.Text = dy.ToString("0.000", CultureInfo.InvariantCulture);
                    tbBaseZ.Text = dz.ToString("0.000", CultureInfo.InvariantCulture);
                    suppressMillRegen = false;
                    RegenerateMillCode();
                }
                else
                {
                    MessageBox.Show("DLL-мост не подключён — не удалось прочитать координаты DRO.", "DRO", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };

            Label lblBaseHdr = MakeLbl("База G54 (X/Y, Z верха):", 8, 51, 206);
            lblBaseHdr.ForeColor = Color.FromArgb(180, 210, 245);
            gbSource.Controls.Add(lblBaseHdr);

            Button btnSetG54 = new Button();
            btnSetG54.Text = "G54 (0,0,0)";
            btnSetG54.Location = new Point(222, 48);
            btnSetG54.Size = new Size(76, 20);
            btnSetG54.BackColor = Color.FromArgb(46, 56, 74);
            btnSetG54.ForeColor = Color.White;
            btnSetG54.FlatStyle = FlatStyle.Flat;
            btnSetG54.Font = new Font("Segoe UI", 7.4F, FontStyle.Bold);
            btnSetG54.Click += delegate {
                suppressMillRegen = true;
                tbBaseX.Text = "0.000";
                tbBaseY.Text = "0.000";
                tbBaseZ.Text = "0.000";
                suppressMillRegen = false;
                RegenerateMillCode();
            };

            gbSource.Controls.Add(MakeLbl("X:", 8, 73, 18));
            tbBaseX = MakeTb("0.000", 26, 70, 74);
            gbSource.Controls.Add(MakeLbl("Y:", 108, 73, 18));
            tbBaseY = MakeTb("0.000", 126, 70, 74);
            gbSource.Controls.Add(MakeLbl("Z:", 208, 73, 18));
            tbBaseZ = MakeTb("0.000", 226, 70, 72);
            millTip.SetToolTip(tbBaseX, "X/Y центра или угла детали в G54; Z — верхняя плоскость заготовки");
            millTip.SetToolTip(tbBaseY, "X/Y центра или угла детали в G54; Z — верхняя плоскость заготовки");
            millTip.SetToolTip(tbBaseZ, "X/Y центра или угла детали в G54; Z — верхняя плоскость заготовки");

            chkApplyAngle = new CheckBox();
            chkApplyAngle.Text = "";
            chkApplyAngle.Checked = false;
            chkApplyAngle.Location = new Point(6, 98);
            chkApplyAngle.Size = new Size(18, 18);
            chkApplyAngle.CheckedChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };

            lblApplyAngle = new Label();
            lblApplyAngle.Text = "Повор.∠:";
            lblApplyAngle.Location = new Point(23, 97);
            lblApplyAngle.Size = new Size(52, 20);
            lblApplyAngle.Font = new Font("Segoe UI", 8.0F);
            lblApplyAngle.ForeColor = Color.FromArgb(228, 236, 250);
            lblApplyAngle.TextAlign = ContentAlignment.MiddleLeft;
            lblApplyAngle.Cursor = Cursors.Hand;
            lblApplyAngle.Click += delegate { chkApplyAngle.Checked = !chkApplyAngle.Checked; };

            tbPartAngle = MakeTb("0.00", 76, 95, 42);
            millTip.SetToolTip(chkApplyAngle, "Поворачивать всю траекторию (включая G02/G03 I/J) и превью вокруг базы (X, Y).");
            millTip.SetToolTip(tbPartAngle, "Угол поворота детали в градусах (+ = против часовой стрелки).");

            btnProbeAngle = new Button();
            btnProbeAngle.Text = "∠";
            btnProbeAngle.Location = new Point(120, 95);
            btnProbeAngle.Size = new Size(24, 21);
            btnProbeAngle.BackColor = Color.FromArgb(35, 96, 118);
            btnProbeAngle.ForeColor = Color.White;
            btnProbeAngle.FlatStyle = FlatStyle.Flat;
            btnProbeAngle.FlatAppearance.BorderColor = Color.FromArgb(58, 130, 158);
            btnProbeAngle.Font = new Font("Segoe UI", 8.2F, FontStyle.Bold);
            btnProbeAngle.Click += BtnProbeAngle_Click;
            millTip.SetToolTip(btnProbeAngle, "Замерить угол поворота детали щупом (2 касания по грани).");

            gbSource.Controls.Add(MakeLbl("Толщина H:", 150, 98, 66));
            tbPartThick = MakeTb("10.0", 217, 95, 46);
            gbSource.Controls.Add(MakeLbl("мм", 265, 98, 30));
            millTip.SetToolTip(tbPartThick, "Толщина заготовки H (мм) для 3D-каркаса и проверки глубины реза.");

            gbSource.Controls.Add(MakeLbl("Fобм XY:", 8, 124, 56));
            tbMillProbeF = MakeTb(main.GetXYProbeFast().ToString("0", CultureInfo.InvariantCulture), 64, 121, 56);
            gbSource.Controls.Add(MakeLbl("Fобм Z:", 134, 124, 50));
            tbMillProbeZF = MakeTb(main.GetZProbeFast().ToString("0", CultureInfo.InvariantCulture), 184, 121, 56);

            lblProbeHint = new Label();
            lblProbeHint.Text = "4 касания внутри → центр X/Y и размеры";
            lblProbeHint.Location = new Point(8, 145);
            lblProbeHint.Size = new Size(290, 16);
            lblProbeHint.ForeColor = Color.FromArgb(165, 200, 235);
            lblProbeHint.Font = new Font("Segoe UI", 7.6F);

            gbSource.Controls.AddRange(new Control[] {
                btnQuickProbe, btnMillCorners, btnGrabDro, btnSetG54,
                tbBaseX, tbBaseY, tbBaseZ,
                chkApplyAngle, lblApplyAngle, tbPartAngle, btnProbeAngle, tbPartThick,
                tbMillProbeF, tbMillProbeZF, lblProbeHint
            });

            // === PANEL 1: CHAMFER 45 ===
            pnlOpChamfer = new Panel();
            pnlOpChamfer.Location = new Point(10, gbSource.Bottom + 6);
            pnlOpChamfer.Size = new Size(306, 292);
            pnlOpChamfer.BackColor = Color.FromArgb(44, 50, 64);
            pnlLeft.Controls.Add(pnlOpChamfer);

            pnlOpChamfer.Controls.Add(MakeLbl("Геометрия фаски:", 8, 6, 280));
            cbChGeom = new ComboBox();
            cbChGeom.DropDownStyle = ComboBoxStyle.DropDownList;
            cbChGeom.Location = new Point(8, 24);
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
                "Из КИМ (выбор элементов)"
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

            lblChOrigin = MakeLbl("Привязка от Центр X/Y:", 8, 52, 280);
            cbChOrigin = new ComboBox();
            cbChOrigin.DropDownStyle = ComboBoxStyle.DropDownList;
            cbChOrigin.Location = new Point(8, 70);
            cbChOrigin.Size = new Size(290, 22);
            cbChOrigin.BackColor = Color.FromArgb(22, 25, 32);
            cbChOrigin.ForeColor = Color.White;
            cbChOrigin.Items.AddRange(new object[] {
                "Центр детали (по полям Центр X/Y)",
                "Левый нижний угол (по полям X/Y)"
            });
            cbChOrigin.SelectedIndex = 0;
            cbChOrigin.SelectedIndexChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };
            pnlOpChamfer.Controls.Add(lblChOrigin);
            pnlOpChamfer.Controls.Add(cbChOrigin);

            lblChEdgeDir = MakeLbl("Направление кромки от X/Y:", 8, 52, 280);
            cbChEdgeDir = new ComboBox();
            cbChEdgeDir.DropDownStyle = ComboBoxStyle.DropDownList;
            cbChEdgeDir.Location = new Point(8, 70);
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
            chkChClosed.Location = new Point(8, 52);
            chkChClosed.Size = new Size(134, 22);
            chkChClosed.CheckedChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };
            pnlOpChamfer.Controls.Add(chkChClosed);

            cbChScanSide = new ComboBox();
            cbChScanSide.DropDownStyle = ComboBoxStyle.DropDownList;
            cbChScanSide.Location = new Point(146, 52);
            cbChScanSide.Size = new Size(152, 22);
            cbChScanSide.BackColor = Color.FromArgb(22, 25, 32);
            cbChScanSide.ForeColor = Color.White;
            cbChScanSide.Items.AddRange(new object[] { "Снаружи", "Внутри", "По линии" });
            cbChScanSide.SelectedIndex = 0;
            cbChScanSide.SelectedIndexChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };
            pnlOpChamfer.Controls.Add(cbChScanSide);

            btnChReloadScan = new Button();
            btnChReloadScan.Text = "Обновить точки контура из Обмера";
            btnChReloadScan.Location = new Point(8, 80);
            btnChReloadScan.Size = new Size(290, 24);
            btnChReloadScan.BackColor = Color.FromArgb(46, 98, 72);
            btnChReloadScan.ForeColor = Color.White;
            btnChReloadScan.FlatStyle = FlatStyle.Flat;
            btnChReloadScan.Click += delegate { RegenerateMillCode(); };
            pnlOpChamfer.Controls.Add(btnChReloadScan);

            lblChScanInfo = MakeLbl("Точек из обмера: 0", 8, 108, 290);
            lblChScanInfo.ForeColor = Color.FromArgb(255, 215, 130);
            pnlOpChamfer.Controls.Add(lblChScanInfo);

            clbCmmTargets = new CheckedListBox();
            clbCmmTargets.Location = new Point(8, 52);
            clbCmmTargets.Size = new Size(290, 96);
            clbCmmTargets.CheckOnClick = true;
            clbCmmTargets.BackColor = Color.FromArgb(22, 25, 32);
            clbCmmTargets.ForeColor = Color.White;
            clbCmmTargets.BorderStyle = BorderStyle.FixedSingle;
            clbCmmTargets.Font = new Font("Segoe UI", 8.0F);
            clbCmmTargets.Visible = false;
            clbCmmTargets.ItemCheck += delegate {
                if (!suppressCmmCheck && !suppressMillRegen)
                    this.BeginInvoke((MethodInvoker)delegate { RegenerateMillCode(); });
            };
            pnlOpChamfer.Controls.Add(clbCmmTargets);

            btnRefreshCmmTargets = new Button();
            btnRefreshCmmTargets.Text = "Обновить список элементов из КИМ";
            btnRefreshCmmTargets.Location = new Point(8, 122);
            btnRefreshCmmTargets.Size = new Size(290, 22);
            btnRefreshCmmTargets.BackColor = Color.FromArgb(46, 98, 72);
            btnRefreshCmmTargets.ForeColor = Color.White;
            btnRefreshCmmTargets.FlatStyle = FlatStyle.Flat;
            btnRefreshCmmTargets.Font = new Font("Segoe UI", 7.8F, FontStyle.Bold);
            btnRefreshCmmTargets.Visible = false;
            btnRefreshCmmTargets.Click += delegate { RefreshCmmTargetsList(true); RegenerateMillCode(); };
            pnlOpChamfer.Controls.Add(btnRefreshCmmTargets);

            lblChDimX = MakeLbl("Размер X (мм):", 8, 98, 140);
            tbChDimX = MakeTb("100.0", 8, 116, 138);
            lblChDimY = MakeLbl("Размер Y (мм):", 158, 98, 140);
            tbChDimY = MakeTb("60.0", 158, 116, 140);
            pnlOpChamfer.Controls.AddRange(new Control[] { lblChDimX, tbChDimX, lblChDimY, tbChDimY });

            AddMillPair(pnlOpChamfer, "Размер фаски C (мм):", "1.0", out tbChSize, "Диаметр фрезы D (мм):", "6.0", out tbChToolD, 146);
            AddMillPair(pnlOpChamfer, "Притупл. кончика d:", "0.5", out tbChTipD, "Доп. заглубление Z:", "1.0", out tbChExtraZ, 192);

            lblChCalc = new Label();
            lblChCalc.Location = new Point(8, 240);
            lblChCalc.Size = new Size(290, 44);
            lblChCalc.ForeColor = Color.FromArgb(126, 231, 135);
            lblChCalc.Font = new Font("Segoe UI", 8.0F);
            pnlOpChamfer.Controls.Add(lblChCalc);

            // === PANEL 2: FACE MILL ===
            pnlOpFace = new Panel();
            pnlOpFace.Location = new Point(10, gbSource.Bottom + 6);
            pnlOpFace.Size = new Size(306, 244);
            pnlOpFace.BackColor = Color.FromArgb(44, 50, 64);
            pnlLeft.Controls.Add(pnlOpFace);

            lblFaceOrigin = MakeLbl("Привязка: Центр заготовки (X/Y)", 8, 6, 286);
            pnlOpFace.Controls.Add(lblFaceOrigin);
            cbFaceOrigin = new ComboBox();
            cbFaceOrigin.DropDownStyle = ComboBoxStyle.DropDownList;
            cbFaceOrigin.Location = new Point(8, 24);
            cbFaceOrigin.Size = new Size(290, 22);
            cbFaceOrigin.BackColor = Color.FromArgb(22, 25, 32);
            cbFaceOrigin.ForeColor = Color.White;
            cbFaceOrigin.Items.AddRange(new object[] {
                "Центр заготовки (X/Y)",
                "Левый нижний угол (X/Y)"
            });
            cbFaceOrigin.SelectedIndex = 0;
            cbFaceOrigin.SelectedIndexChanged += delegate {
                if (lblFaceOrigin != null)
                    lblFaceOrigin.Text = (cbFaceOrigin.SelectedIndex == 0) ? "Привязка: Центр заготовки (X/Y)" : "Привязка: Левый нижний угол (X/Y)";
                if (!suppressMillRegen) RegenerateMillCode();
            };
            pnlOpFace.Controls.Add(cbFaceOrigin);

            AddMillPair(pnlOpFace, "Ширина X (мм):", "100.0", out tbFaceX, "Длина Y (мм):", "60.0", out tbFaceY, 52);
            AddMillPair(pnlOpFace, "Диаметр фрезы D (мм):", "20.0", out tbFaceToolD, "Шаг по Y (% от D):", "65", out tbFaceStepPct, 98);
            AddMillPair(pnlOpFace, "Общий съем Z (мм):", "1.0", out tbFaceTotalZ, "Съем за проход (мм):", "0.5", out tbFacePassZ, 144);
            AddMillPair(pnlOpFace, "Вылет X (0=внутри):", "0.0", out tbFaceOver, "Вылет Y (0=внутри):", "0.0", out tbFaceOverY, 190);
            millTip.SetToolTip(tbFaceOver, "Выход края фрезы за левую/правую грань детали (0 = строго внутри).");
            millTip.SetToolTip(tbFaceOverY, "Выход края фрезы за переднюю/заднюю грань детали (0 = строго внутри).");

            // === PANEL 3: HELICAL BORE ===
            pnlOpBore = new Panel();
            pnlOpBore.Location = new Point(10, gbSource.Bottom + 6);
            pnlOpBore.Size = new Size(306, 138);
            pnlOpBore.BackColor = Color.FromArgb(44, 50, 64);
            pnlLeft.Controls.Add(pnlOpBore);

            AddMillPair(pnlOpBore, "Диаметр отверстия (мм):", "20.0", out tbBoreHoleD, "Глубина Z (мм):", "10.0", out tbBoreDepth, 8);
            AddMillPair(pnlOpBore, "Диаметр фрезы D (мм):", "6.0", out tbBoreToolD, "Шаг спирали Z (мм):", "0.5", out tbBorePitchZ, 54);
            chkBoreSpring = new CheckBox();
            chkBoreSpring.Text = "Чистовой полный круг на дне";
            chkBoreSpring.Checked = true;
            chkBoreSpring.Location = new Point(8, 102);
            chkBoreSpring.Size = new Size(280, 22);
            chkBoreSpring.CheckedChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };
            pnlOpBore.Controls.Add(chkBoreSpring);

            // === PANEL 4: RECTANGULAR POCKET ===
            pnlOpPocket = new Panel();
            pnlOpPocket.Location = new Point(10, gbSource.Bottom + 6);
            pnlOpPocket.Size = new Size(306, 228);
            pnlOpPocket.BackColor = Color.FromArgb(44, 50, 64);
            pnlOpPocket.Visible = false;
            pnlLeft.Controls.Add(pnlOpPocket);

            lblPocketOrigin = MakeLbl("Привязка: Центр кармана (X/Y)", 8, 6, 286);
            pnlOpPocket.Controls.Add(lblPocketOrigin);
            cbPocketOrigin = new ComboBox();
            cbPocketOrigin.DropDownStyle = ComboBoxStyle.DropDownList;
            cbPocketOrigin.Location = new Point(8, 24);
            cbPocketOrigin.Size = new Size(290, 22);
            cbPocketOrigin.BackColor = Color.FromArgb(22, 25, 32);
            cbPocketOrigin.ForeColor = Color.White;
            cbPocketOrigin.Items.AddRange(new object[] {
                "Центр кармана (X/Y)",
                "Левый нижний угол (X/Y)"
            });
            cbPocketOrigin.SelectedIndex = 0;
            cbPocketOrigin.SelectedIndexChanged += delegate {
                if (lblPocketOrigin != null)
                    lblPocketOrigin.Text = (cbPocketOrigin.SelectedIndex == 0) ? "Привязка: Центр кармана (X/Y)" : "Привязка: Левый нижний угол (X/Y)";
                if (!suppressMillRegen) RegenerateMillCode();
            };
            pnlOpPocket.Controls.Add(cbPocketOrigin);

            AddMillPair(pnlOpPocket, "Ширина кармана X (мм):", "40.0", out tbPocketX, "Длина кармана Y (мм):", "30.0", out tbPocketY, 52);
            pnlOpPocket.Controls.Add(MakeLbl("Глубина кармана Z (мм):", 8, 98, 148));
            tbPocketDepth = MakeTb("5.0", 8, 115, 138);
            pnlOpPocket.Controls.Add(tbPocketDepth);
            pnlOpPocket.Controls.Add(MakeLbl("Съем за проход Z (мм):", 156, 98, 142));
            tbPocketPassZ = MakeTb("1.0", 156, 115, 142);
            pnlOpPocket.Controls.Add(tbPocketPassZ);
            AddMillPair(pnlOpPocket, "Диаметр фрезы D (мм):", "6.0", out tbPocketToolD, "Шаг вбок (% от D):", "60", out tbPocketStepPct, 144);
            chkPocketFinish = new CheckBox();
            chkPocketFinish.Text = "Чистовой припуск на стенку (0.15 мм)";
            chkPocketFinish.Checked = true;
            chkPocketFinish.Location = new Point(8, 194);
            chkPocketFinish.Size = new Size(288, 22);
            chkPocketFinish.ForeColor = Color.FromArgb(200, 225, 255);
            chkPocketFinish.CheckedChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };
            pnlOpPocket.Controls.Add(chkPocketFinish);

            // === ENTRY & LEAD-IN STRATEGY PANEL ===
            gbEntry = new GroupBox();
            gbEntry.Text = "Заход инструмента, рампа и подвод";
            gbEntry.ForeColor = Color.FromArgb(255, 209, 102);
            gbEntry.Location = new Point(10, 456);
            gbEntry.Size = new Size(306, 212);
            gbEntry.BackColor = Color.FromArgb(38, 43, 54);
            pnlLeft.Controls.Add(gbEntry);

            gbEntry.Controls.Add(MakeLbl("Способ врезания Z:", 8, 18, 140));
            cbEntryZ = new ComboBox();
            cbEntryZ.DropDownStyle = ComboBoxStyle.DropDownList;
            cbEntryZ.Location = new Point(8, 35);
            cbEntryZ.Size = new Size(140, 22);
            cbEntryZ.BackColor = Color.FromArgb(22, 25, 32);
            cbEntryZ.ForeColor = Color.White;
            cbEntryZ.Items.AddRange(new object[] { "Прямое (верт.)", "Рампа (под углом)", "Спираль (Helix)" });
            cbEntryZ.SelectedIndex = 1;
            cbEntryZ.SelectedIndexChanged += delegate { UpdateEntryControlsState(); if (!suppressMillRegen) RegenerateMillCode(); };

            gbEntry.Controls.Add(MakeLbl("Подвод / Отход XY:", 156, 18, 140));
            cbLeadType = new ComboBox();
            cbLeadType.DropDownStyle = ComboBoxStyle.DropDownList;
            cbLeadType.Location = new Point(156, 35);
            cbLeadType.Size = new Size(142, 22);
            cbLeadType.BackColor = Color.FromArgb(22, 25, 32);
            cbLeadType.ForeColor = Color.White;
            cbLeadType.Items.AddRange(new object[] { "По дуге (R)", "По прямой (L)", "Без подвода" });
            cbLeadType.SelectedIndex = 0;
            cbLeadType.SelectedIndexChanged += delegate { UpdateEntryControlsState(); if (!suppressMillRegen) RegenerateMillCode(); };
            gbEntry.Controls.AddRange(new Control[] { cbEntryZ, cbLeadType });

            gbEntry.Controls.Add(MakeLbl("Направление реза:", 8, 62, 140));
            cbCutDir = new ComboBox();
            cbCutDir.DropDownStyle = ComboBoxStyle.DropDownList;
            cbCutDir.Location = new Point(8, 79);
            cbCutDir.Size = new Size(140, 22);
            cbCutDir.BackColor = Color.FromArgb(22, 25, 32);
            cbCutDir.ForeColor = Color.White;
            cbCutDir.Items.AddRange(new object[] { "Попутное (Climb)", "Встречное (Conv.)" });
            cbCutDir.SelectedIndex = 0;
            cbCutDir.SelectedIndexChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };

            gbEntry.Controls.Add(MakeLbl("Подача захода F:", 156, 62, 140));
            tbFeedEntry = MakeTb("250", 156, 79, 142);
            gbEntry.Controls.AddRange(new Control[] { cbCutDir, tbFeedEntry });

            AddMillPair(gbEntry, "Радиус/длина подвода:", "2.5", out tbLeadSize, "Угол рампы (град):", "3.0", out tbRampDeg, 106);

            gbEntry.Controls.Add(MakeLbl("Перебег стыка (мм):", 8, 152, 140));
            tbOverlap = MakeTb("1.0", 8, 169, 138);
            chkUseG02G03 = new CheckBox();
            chkUseG02G03.Text = "";
            chkUseG02G03.Checked = false;
            chkUseG02G03.Location = new Point(154, 172);
            chkUseG02G03.Size = new Size(18, 18);
            chkUseG02G03.CheckedChanged += delegate { if (!suppressMillRegen) RegenerateMillCode(); };

            lblUseG02G03 = new Label();
            lblUseG02G03.Text = "G02/G03 I/J";
            lblUseG02G03.Location = new Point(172, 170);
            lblUseG02G03.Size = new Size(130, 22);
            lblUseG02G03.Font = new Font("Segoe UI", 8.0F);
            lblUseG02G03.ForeColor = Color.FromArgb(228, 236, 250);
            lblUseG02G03.TextAlign = ContentAlignment.MiddleLeft;
            lblUseG02G03.Cursor = Cursors.Hand;
            lblUseG02G03.Click += delegate {
                if (chkUseG02G03.Enabled) chkUseG02G03.Checked = !chkUseG02G03.Checked;
            };
            millTip.SetToolTip(chkUseG02G03, "Выводить полные окружности дугами G02/G03 I/J вместо отрезков G01 (доступно для расточки, круглого отверстия/бобышки и КИМ-контура).");
            millTip.SetToolTip(lblUseG02G03, "Выводить полные окружности дугами G02/G03 I/J вместо отрезков G01 (доступно для расточки, круглого отверстия/бобышки и КИМ-контура).");
            gbEntry.Controls.AddRange(new Control[] { tbOverlap, chkUseG02G03, lblUseG02G03 });

            // === COMMON CUTTING PARAMETERS ===
            gbCommon = new GroupBox();
            gbCommon.Text = "Режимы резания и высоты (NcStudio)";
            gbCommon.ForeColor = Color.FromArgb(122, 184, 255);
            gbCommon.Location = new Point(10, 676);
            gbCommon.Size = new Size(306, 166);
            gbCommon.BackColor = Color.FromArgb(38, 43, 54);
            pnlLeft.Controls.Add(gbCommon);

            AddMillPair(gbCommon, "Обороты S (0=выкл):", "12000", out tbSpindle, "Подача XY (мм/мин):", "600", out tbFeedXY, 20);
            AddMillPair(gbCommon, "Подача врезания Z:", "150", out tbFeedZ, "Безопасная Z (+мм):", "15.0", out tbSafeZ, 66);
            gbCommon.Controls.Add(MakeLbl("Подвод над деталью (+мм):", 8, 112, 200));
            tbApproachZ = MakeTb("2.0", 8, 130, 138);
            gbCommon.Controls.Add(tbApproachZ);

            // === RIGHT AREA: SPLIT CONTAINER (Top: VisHeader + Toolpath | Bottom: Actions + Status/Stats + G-code) ===
            Panel pnlRightHost = new Panel();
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

            // Panel 1: VisHeader (with 1:1 and 3D checkbox) + Toolpath Canvas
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
            millTip.SetToolTip(chkShowRest, "Показать покрытие и недорез фрезой (зелёный = обработано, красный = недорез).");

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
            millTip.SetToolTip(btnMillResetView, "Сбросить масштаб, сдвиг и углы 3D-обзора.");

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

            // Panel 2: Responsive Action Buttons Bar + Dedicated Status/Stats Row + G-code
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

            millTip.SetToolTip(tbChTipD, "Диаметр притупления (площадки) на кончике фасочной фрезы.");
            millTip.SetToolTip(tbChExtraZ, "Дополнительное опускание ниже кромки (чтобы резала рабочая часть конуса).");
            millTip.SetToolTip(tbOverlap, "Перебег после замыкания контура для устранения следа входа/выхода.");
            millTip.SetToolTip(chkUseG02G03, "Выдавать полные круги/спирали нативными G02/G03 I/J вместо отрезков G01.");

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
            {
                if (cachedFeatures[i].Id == selectedContourFeatureId) return cachedFeatures[i];
            }
            return null;
        }

        private void UpdateQuickProbeHint()
        {
            if (lblProbeHint == null || cbOp == null || cbChGeom == null) return;
            int op = cbOp.SelectedIndex;
            int g = cbChGeom.SelectedIndex;
            if (op == 2)
                lblProbeHint.Text = "4 касания внутри → центр X/Y и Ø отверстия";
            else if (op == 3)
                lblProbeHint.Text = "4 касания внутри → центр X/Y и карман X×Y";
            else if (op == 1)
                lblProbeHint.Text = "Z- + 4 стенки снаружи → X, Y, Z и Wx×Wy";
            else if (g == 0)
                lblProbeHint.Text = "Z- + 4 стенки снаружи → X, Y, Z и Wx×Wy";
            else if (g == 1)
                lblProbeHint.Text = "4 касания внутри → центр X/Y и размер X×Y";
            else if (g == 2)
                lblProbeHint.Text = "4 касания внутри → центр X/Y и Ø отверстия";
            else if (g == 3)
                lblProbeHint.Text = "Z- + 4 стенки снаружи → X, Y, Z и Ø";
            else if (g == 4)
                lblProbeHint.Text = "Z- + кромка (2 касания) → Z=0 и край";
            else if (g == 5)
                lblProbeHint.Text = "Контур берётся из вкладки «КИМ / 3D-Обмер»";
            else if (g == 6)
                lblProbeHint.Text = "Берутся все отверстия (Ø) из вкладки КИМ";
            else
                lblProbeHint.Text = "Касание Z- → запишет высоту Z верха";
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
                btnQuickProbe.Text = "► Замерить щупом";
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
                    return !millStopRequested;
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
                main.SendPipe("STOP");
                lblProbeHint.Text = "ОСТАНОВЛЕНО пользователем!";
                lblProbeHint.ForeColor = Color.FromArgb(255, 110, 110);
                return;
            }
            string ping = main.SendPipe("PING");
            if (ping == null || !ping.StartsWith("OK PONG"))
            {
                MessageBox.Show("DLL-мост не подключён. Нажмите «Подкл. DLL» вверху окна.", "DLL-мост", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
                MessageBox.Show("Не удалось прочитать координаты из NcStudio.", "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            int op = cbOp.SelectedIndex;
            int gIdx = cbChGeom.SelectedIndex;
            bool doInternal4 = (op == 2) || (op == 3) || (op == 0 && (gIdx == 1 || gIdx == 2));
            bool autoSim = (main.IsAutoSimTouchEnabled() && ping.Contains("SIMVER=1"));
            MainForm.ProbeParams pp = main.CaptureProbeParams();
            double rBall = pp.BallD * 0.5;
            double xyFeed = pp.MoveXY;
            double zFeedCap = pp.MoveZ;
            bool useCornerInt = (op == 0 && gIdx == 1 && cbChOrigin.SelectedIndex == 1)
                             || (op == 3 && cbPocketOrigin.SelectedIndex == 1);
            bool useCornerExt = (op == 1 && cbFaceOrigin.SelectedIndex == 1) || (op == 0 && gIdx == 0 && cbChOrigin.SelectedIndex == 1);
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
                pnlToolpath.Invalidate();
                SetQuickProbeButtonRunning(true);
                Thread th = new Thread(delegate() {
                    try
                    {
                        string[] axes = new string[] { "X", "X", "Y", "Y" };
                        int[] dirs = new int[] { -1, 1, -1, 1 };
                        double[] vals = new double[4];
                        double refX = startX;
                        for (int k = 0; k < 4; k++)
                        {
                            if (millStopRequested) return;
                            string dTag = axes[k] + (dirs[k] > 0 ? "+" : "-");
                            SafeBeginInvoke(delegate {
                                lblProbeHint.Text = (k + 1) + "/4 ПОИСК " + dTag + " (жду датчик!)";
                                lblProbeHint.ForeColor = Color.FromArgb(255, 215, 110);
                            });
                            string gTouch = main.BuildSingleTouchAxisCode(pp, axes[k], dirs[k]);
                            string err;
                            if (!RunMillPipeWaitIdle(gTouch, autoSim, false, out err))
                            {
                                SafeBeginInvoke(delegate {
                                    lblProbeHint.Text = "Ошибка " + dTag + ": " + err;
                                    lblProbeHint.ForeColor = Color.FromArgb(255, 120, 120);
                                });
                                return;
                            }
                            double wx, wy, wz;
                            if (!main.TryReadWorkCoords(out wx, out wy, out wz))
                            {
                                SafeBeginInvoke(delegate {
                                    lblProbeHint.Text = "Ошибка: не удалось прочитать DRO (" + dTag + ")";
                                    lblProbeHint.ForeColor = Color.FromArgb(255, 120, 120);
                                });
                                return;
                            }
                            double px = wx, py = wy;
                            if (axes[k] == "X") { px = wx + dirs[k] * rBall; vals[k] = px; }
                            else { py = wy + dirs[k] * rBall; vals[k] = py; }
                            if (k == 1) refX = (vals[0] + vals[1]) * 0.5;
                            string pTag = dTag;
                            double capX = px, capY = py, capZ = wz;
                            SafeBeginInvoke(delegate {
                                millProbePoints.Add(new ScanPoint(pTag, capX, capY, capZ, 0, pTag));
                                pnlToolpath.Invalidate();
                            });
                            if (k < 3)
                            {
                                SafeBeginInvoke(delegate {
                                    lblProbeHint.Text = (k + 1) + "/4 Возврат в центр (G01)...";
                                    lblProbeHint.ForeColor = Color.FromArgb(140, 200, 255);
                                });
                                string gRet = string.Format(CultureInfo.InvariantCulture,
                                    "G90 G01 X{0:0.000} Y{1:0.000} F{2:0}\r\nM30\r\n", refX, startY, xyFeed);
                                string rErr;
                                if (!RunMillPipeWaitIdle(gRet, false, false, out rErr)) return;
                            }
                        }
                        if (millStopRequested) return;
                        double xMin = Math.Min(vals[0], vals[1]);
                        double xMax = Math.Max(vals[0], vals[1]);
                        double yMin = Math.Min(vals[2], vals[3]);
                        double yMax = Math.Max(vals[2], vals[3]);
                        double cx = (xMin + xMax) * 0.5;
                        double cy = (yMin + yMax) * 0.5;
                        double wxSize = Math.Abs(xMax - xMin);
                        double wySize = Math.Abs(yMax - yMin);
                        bool isRectInt = !(op == 2 || gIdx == 2);
                        if (isRectInt && chkApplyAngle != null && chkApplyAngle.Checked)
                        {
                            double angA = ParseM(tbPartAngle, 0.0);
                            if (Math.Abs(angA) > 0.05 && Math.Abs(angA) < 40.0)
                            {
                                double cA = Math.Cos(angA * Math.PI / 180.0);
                                wxSize *= cA;
                                wySize *= cA;
                            }
                        }
                        double dAvg = (wxSize + wySize) * 0.5;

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
                            // Keep tbBaseZ untouched on internal probe (probe tip is below top surface!)
                            tbBoreHoleD.Text = dAvg.ToString("0.000", CultureInfo.InvariantCulture);
                            tbChDimX.Text = (op == 2 || gIdx == 2) ? dAvg.ToString("0.000", CultureInfo.InvariantCulture) : wxSize.ToString("0.000", CultureInfo.InvariantCulture);
                            tbChDimY.Text = wySize.ToString("0.000", CultureInfo.InvariantCulture);
                            tbFaceX.Text = wxSize.ToString("0.000", CultureInfo.InvariantCulture);
                            tbFaceY.Text = wySize.ToString("0.000", CultureInfo.InvariantCulture);
                            if (tbPocketX != null) tbPocketX.Text = wxSize.ToString("0.000", CultureInfo.InvariantCulture);
                            if (tbPocketY != null) tbPocketY.Text = wySize.ToString("0.000", CultureInfo.InvariantCulture);
                            suppressMillRegen = false;
                            RegenerateMillCode();
                            lblProbeHint.ForeColor = Color.FromArgb(126, 231, 135);
                            string zNote = zeroed ? " [G54 XY=0, Z сохранена]" : " [Z сохранена]";
                            lblProbeHint.Text = (op == 2 || gIdx == 2)
                                ? string.Format(CultureInfo.InvariantCulture, "Готово: Ø{0:0.00}{1}", dAvg, zNote)
                                : string.Format(CultureInfo.InvariantCulture, "Готово: {0:0.00}×{1:0.00}{2}", wxSize, wySize, zNote);
                        });
                    }
                    finally
                    {
                        SafeBeginInvoke(delegate {
                            isMillProbing = false;
                            millStopRequested = false;
                            SetQuickProbeButtonRunning(false);
                            pnlToolpath.Invalidate();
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
                double margin = 10.0;
                double safeUp = 5.0;
                double zDrop = 3.0;
                double zFeed = main.GetZMoveFeed();

                if (MessageBox.Show(string.Format(CultureInfo.InvariantCulture,
                    "Полный наружный обмер (Z + 4 стенки X/Y)?\r\n" +
                    "Щуп должен быть НАД ЦЕНТРОМ детали.\r\n" +
                    "1) Касание Z- (верх)\r\n" +
                    "2) Перепрыгивание на ±{0:0.#}×±{1:0.#} (габарит {2:0.#}×{3:0.#} + запас {4:0.#} мм)\r\n" +
                    "3) Касание 4 стенок на глубине Z-{5:0.#} мм\r\n{6}",
                    approxX * 0.5 + margin, approxY * 0.5 + margin, approxX, approxY, margin, zDrop,
                    autoSim ? "[РЕЖИМ СИМУЛЯЦИИ: авто-тык ВКЛ]\r\n" : ""),
                    "Наружный обмер 5 точек", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;

                isMillProbing = true;
                millStopRequested = false;
                millProbePoints.Clear();
                pnlToolpath.Invalidate();
                SetQuickProbeButtonRunning(true);
                Thread th = new Thread(delegate() {
                    try
                    {
                        this.BeginInvoke((MethodInvoker)delegate {
                            lblProbeHint.Text = "1/5 ПОИСК Z- (жду датчик!)";
                            lblProbeHint.ForeColor = Color.FromArgb(255, 215, 110);
                        });
                        string err;
                        string gZ = main.BuildSingleTouchZCode(startX, startY, false);
                        if (!RunMillPipeWaitIdle(gZ, autoSim, true, out err))
                        {
                            this.BeginInvoke((MethodInvoker)delegate {
                                lblProbeHint.Text = "Ошибка Z: " + err;
                                lblProbeHint.ForeColor = Color.FromArgb(255, 120, 120);
                            });
                            return;
                        }
                        if (millStopRequested) return;
                        double wx, wy, zTop;
                        if (!main.TryReadWorkCoords(out wx, out wy, out zTop)) return;
                        double capZX = wx, capZY = wy, capZZ = zTop;
                        this.BeginInvoke((MethodInvoker)delegate {
                            millProbePoints.Add(new ScanPoint("Z-", capZX, capZY, capZZ, 0, "Z-"));
                            pnlToolpath.Invalidate();
                        });

                        double zSafe = zTop + safeUp;
                        double zProbe = zTop - zDrop;
                        double xMin = startX - approxX * 0.5;
                        double xMax = startX + approxX * 0.5;
                        double yMin = startY - approxY * 0.5;
                        double yMax = startY + approxY * 0.5;

                        string[] sAxes = new string[] { "X", "X", "Y", "Y" };
                        int[] sDirs = new int[] { 1, -1, 1, -1 }; // X+ hits left wall, X- hits right wall, etc.
                        string[] sLabels = new string[] { "2/5 X левая", "3/5 X правая", "4/5 Y перед", "5/5 Y зад" };
                        string[] sTags = new string[] { "X-", "X+", "Y-", "Y+" };

                        for (int k = 0; k < 4; k++)
                        {
                            if (millStopRequested) return;
                            int stepIdx = k;
                            this.BeginInvoke((MethodInvoker)delegate {
                                lblProbeHint.Text = sLabels[stepIdx] + ": переезд (G01)...";
                                lblProbeHint.ForeColor = Color.FromArgb(140, 200, 255);
                            });

                            double tx = (k == 0) ? (startX - approxX * 0.5 - margin)
                                      : (k == 1) ? (startX + approxX * 0.5 + margin)
                                      : ((xMin + xMax) * 0.5);
                            double ty = (k == 2) ? (startY - approxY * 0.5 - margin)
                                      : (k == 3) ? (startY + approxY * 0.5 + margin)
                                      : startY;

                            string gMove = string.Format(CultureInfo.InvariantCulture,
                                "G90\r\nG01 Z{0:0.000} F{1:0}\r\nG01 X{2:0.000} Y{3:0.000} F{4:0}\r\nG01 Z{5:0.000} F{1:0}\r\nM30\r\n",
                                zSafe, zFeed, tx, ty, xyFeed, zProbe);
                            if (!RunMillPipeWaitIdle(gMove, false, false, out err))
                            {
                                this.BeginInvoke((MethodInvoker)delegate {
                                    lblProbeHint.Text = "Ошибка переезда: " + err;
                                    lblProbeHint.ForeColor = Color.FromArgb(255, 120, 120);
                                });
                                return;
                            }
                            if (millStopRequested) return;

                            this.BeginInvoke((MethodInvoker)delegate {
                                lblProbeHint.Text = sLabels[stepIdx] + ": ПОИСК (жду датчик!)";
                                lblProbeHint.ForeColor = Color.FromArgb(255, 215, 110);
                            });
                            string gTouch = main.BuildSingleTouchAxisCode(sAxes[k], sDirs[k]);
                            if (!RunMillPipeWaitIdle(gTouch, autoSim, false, out err))
                            {
                                this.BeginInvoke((MethodInvoker)delegate {
                                    lblProbeHint.Text = "Ошибка " + sLabels[stepIdx] + ": " + err;
                                    lblProbeHint.ForeColor = Color.FromArgb(255, 120, 120);
                                });
                                return;
                            }
                            if (millStopRequested) return;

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
                                SafeBeginInvoke(delegate {
                                    millProbePoints.Add(new ScanPoint(pTag, capX, capY, capZ, 0, pTag));
                                    pnlToolpath.Invalidate();
                                });
                            }

                            string gUp = string.Format(CultureInfo.InvariantCulture,
                                "G90\r\nG01 Z{0:0.000} F{1:0}\r\nM30\r\n", zSafe, zFeedCap);
                            RunMillPipeWaitIdle(gUp, false, false, out err);
                            if (millStopRequested) return;
                        }

                        double cx = (xMin + xMax) * 0.5;
                        double cy = (yMin + yMax) * 0.5;
                        double wxSize = Math.Abs(xMax - xMin);
                        double wySize = Math.Abs(yMax - yMin);
                        bool isRectExt = !(op == 0 && gIdx == 3);
                        if (isRectExt && chkApplyAngle != null && chkApplyAngle.Checked)
                        {
                            double angA = ParseM(tbPartAngle, 0.0);
                            if (Math.Abs(angA) > 0.05 && Math.Abs(angA) < 40.0)
                            {
                                double cA = Math.Cos(angA * Math.PI / 180.0);
                                wxSize *= cA;
                                wySize *= cA;
                            }
                        }
                        double dAvg = (wxSize + wySize) * 0.5;

                        double origX = useCornerExt ? xMin : cx;
                        double origY = useCornerExt ? yMin : cy;

                        string gHome = string.Format(CultureInfo.InvariantCulture,
                            "G90\r\nG01 X{0:0.000} Y{1:0.000} F{2:0}\r\nM30\r\n", origX, origY, xyFeed);
                        RunMillPipeWaitIdle(gHome, false, false, out err);
                        if (millStopRequested) return;

                        string zErr;
                        bool zeroed = main.SetWorkZeroAt(7, origX, origY, zTop, out zErr);
                        double showX = zeroed ? 0.0 : origX;
                        double showY = zeroed ? 0.0 : origY;
                        double showZ = zeroed ? 0.0 : zTop;

                        this.BeginInvoke((MethodInvoker)delegate {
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
                            if (tbPocketX != null) tbPocketX.Text = wxSize.ToString("0.000", CultureInfo.InvariantCulture);
                            if (tbPocketY != null) tbPocketY.Text = wySize.ToString("0.000", CultureInfo.InvariantCulture);
                            tbBoreHoleD.Text = dAvg.ToString("0.000", CultureInfo.InvariantCulture);
                            tbChDimX.Text = (gIdx == 3) ? dAvg.ToString("0.000", CultureInfo.InvariantCulture) : wxSize.ToString("0.000", CultureInfo.InvariantCulture);
                            tbChDimY.Text = wySize.ToString("0.000", CultureInfo.InvariantCulture);
                            suppressMillRegen = false;
                            RegenerateMillCode();
                            lblProbeHint.ForeColor = Color.FromArgb(126, 231, 135);
                            string zNote = zeroed ? (useCornerExt ? " [G54=0 УГОЛ]" : " [G54=0 ЦЕНТР]") : "";
                            lblProbeHint.Text = (gIdx == 3)
                                ? string.Format(CultureInfo.InvariantCulture, "Готово: Ø{0:0.00}{1}", dAvg, zNote)
                                : string.Format(CultureInfo.InvariantCulture, "Готово: {0:0.00}×{1:0.00}{2}", wxSize, wySize, zNote);
                        });
                    }
                    finally
                    {
                        this.BeginInvoke((MethodInvoker)delegate {
                            isMillProbing = false;
                            millStopRequested = false;
                            SetQuickProbeButtonRunning(false);
                            pnlToolpath.Invalidate();
                        });
                    }
                });
                th.IsBackground = true;
                th.Start();
            }
            else
            {
                if (MessageBox.Show(
                    "Замерить высоту Z верха детали (касание Z-)?\r\n" +
                    (autoSim ? "[РЕЖИМ СИМУЛЯЦИИ: авто-тык ВКЛ]\r\n" : ""),
                    "Замер Z", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;

                isMillProbing = true;
                millStopRequested = false;
                SetQuickProbeButtonRunning(true);
                lblProbeHint.Text = "ПОИСК Z- (жду датчик!)";
                lblProbeHint.ForeColor = Color.FromArgb(255, 215, 110);
                Thread th = new Thread(delegate() {
                    try
                    {
                        string gTouchZ = main.BuildSingleTouchZCode(startX, startY, false);
                        string err;
                        if (!RunMillPipeWaitIdle(gTouchZ, autoSim, true, out err))
                        {
                            this.BeginInvoke((MethodInvoker)delegate {
                                lblProbeHint.Text = "Ошибка Z: " + err;
                                lblProbeHint.ForeColor = Color.FromArgb(255, 120, 120);
                            });
                            return;
                        }
                        if (millStopRequested) return;
                        double wx, wy, wz;
                        if (main.TryReadWorkCoords(out wx, out wy, out wz))
                        {
                            string zErr;
                            bool zeroed = main.SetWorkZeroAt(4, 0, 0, wz, out zErr);
                            double showZ = zeroed ? 0.0 : wz;
                            this.BeginInvoke((MethodInvoker)delegate {
                                millProbePoints.Clear();
                                millProbePoints.Add(new ScanPoint("Z-", wx, wy, showZ, 0, "Z-"));
                                suppressMillRegen = true;
                                tbBaseZ.Text = showZ.ToString("0.000", CultureInfo.InvariantCulture);
                                suppressMillRegen = false;
                                RegenerateMillCode();
                                lblProbeHint.ForeColor = Color.FromArgb(126, 231, 135);
                                lblProbeHint.Text = zeroed ? "Готово: Z=0.000 [G54=0]" : string.Format(CultureInfo.InvariantCulture, "Готово: Z={0:0.000}", wz);
                            });
                        }
                    }
                    finally
                    {
                        this.BeginInvoke((MethodInvoker)delegate {
                            isMillProbing = false;
                            millStopRequested = false;
                            SetQuickProbeButtonRunning(false);
                        });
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

        private void BtnProbeAngle_Click(object sender, EventArgs e)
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

            if (dlg.ShowDialog(this) != DialogResult.OK) return;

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
            pnlToolpath.Invalidate();
            SetQuickProbeButtonRunning(true);

            Thread th = new Thread(delegate() {
                try
                {
                    SafeBeginInvoke(delegate {
                        lblProbeHint.ForeColor = Color.FromArgb(255, 215, 110);
                        lblProbeHint.Text = "Угол 1/2: ПОИСК " + pAxis + (pDir > 0 ? "+" : "-") + "...";
                    });
                    string err;
                    string gT1 = main.BuildSingleTouchAxisCode(pp, pAxis, pDir);
                    if (!RunMillPipeWaitIdle(gT1, autoSim, false, out err))
                    {
                        SafeBeginInvoke(delegate {
                            lblProbeHint.Text = "Ошибка угла (1/2): " + err;
                            lblProbeHint.ForeColor = Color.FromArgb(255, 120, 120);
                        });
                        return;
                    }
                    double x1, y1, z1;
                    if (!main.TryGetLiveDro(out x1, out y1, out z1)) return;
                    SafeBeginInvoke(delegate {
                        millProbePoints.Add(new ScanPoint("∠1", x1, y1, z1, 0, "∠1"));
                        pnlToolpath.Invalidate();
                        lblProbeHint.Text = "Угол: отвод и шаг вдоль грани...";
                    });

                    string gMove = string.Format(CultureInfo.InvariantCulture,
                        "G91\r\nG01 {0}{1:0.000} F{2:0}\r\nG01 {3}{4:0.000} F{2:0}\r\nG90\r\nM30\r\n",
                        pAxis, -pDir * retractDist, xyFeed, sAxis, stepDist);
                    if (!RunMillPipeWaitIdle(gMove, false, false, out err))
                    {
                        SafeBeginInvoke(delegate {
                            lblProbeHint.Text = "Ошибка переезда: " + err;
                            lblProbeHint.ForeColor = Color.FromArgb(255, 120, 120);
                        });
                        return;
                    }

                    SafeBeginInvoke(delegate {
                        lblProbeHint.Text = "Угол 2/2: ПОИСК " + pAxis + (pDir > 0 ? "+" : "-") + "...";
                    });
                    string gT2 = main.BuildSingleTouchAxisCode(pp, pAxis, pDir);
                    if (!RunMillPipeWaitIdle(gT2, autoSim, false, out err))
                    {
                        SafeBeginInvoke(delegate {
                            lblProbeHint.Text = "Ошибка угла (2/2): " + err;
                            lblProbeHint.ForeColor = Color.FromArgb(255, 120, 120);
                        });
                        return;
                    }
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
                        ApplyProbedPartAngle(ang, Math.Abs(ang) > 0.02);
                    });
                }
                finally
                {
                    SafeBeginInvoke(delegate {
                        isMillProbing = false;
                        SetQuickProbeButtonRunning(false);
                        pnlToolpath.Invalidate();
                    });
                }
            });
            th.IsBackground = true;
            th.Start();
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

                if (cbOp.SelectedIndex == 0 && (cbChGeom.SelectedIndex == 0 || cbChGeom.SelectedIndex == 1))
                {
                    cbChGeom.SelectedIndex = isInt ? 1 : 0;
                    cbChOrigin.SelectedIndex = 0;
                    if (nf.WidthX > 0.05) tbChDimX.Text = nf.WidthX.ToString("0.000", CultureInfo.InvariantCulture);
                    if (nf.WidthY > 0.05) tbChDimY.Text = nf.WidthY.ToString("0.000", CultureInfo.InvariantCulture);
                }
                else if (cbOp.SelectedIndex == 1)
                {
                    cbFaceOrigin.SelectedIndex = 0;
                    if (nf.WidthX > 0.05) tbFaceX.Text = nf.WidthX.ToString("0.000", CultureInfo.InvariantCulture);
                    if (nf.WidthY > 0.05) tbFaceY.Text = nf.WidthY.ToString("0.000", CultureInfo.InvariantCulture);
                }
                else if (cbOp.SelectedIndex == 3)
                {
                    cbPocketOrigin.SelectedIndex = 0;
                    if (nf.WidthX > 0.05 && tbPocketX != null) tbPocketX.Text = nf.WidthX.ToString("0.000", CultureInfo.InvariantCulture);
                    if (nf.WidthY > 0.05 && tbPocketY != null) tbPocketY.Text = nf.WidthY.ToString("0.000", CultureInfo.InvariantCulture);
                }

                if (tbPartAngle != null)
                    tbPartAngle.Text = nf.AngleDeg.ToString("0.00", CultureInfo.InvariantCulture);
                if (chkApplyAngle != null)
                    chkApplyAngle.Checked = Math.Abs(nf.AngleDeg) > 0.05;

                millProbePoints.Clear();
                for (int i = 0; i < list.Count; i++)
                {
                    ScanPoint p = list[i];
                    millProbePoints.Add(new ScanPoint(p.Label, p.X, p.Y, p.Z, 0, "CRN" + (i + 1)));
                }
            }
            finally { suppressMillRegen = false; }

            RegenerateMillCode();
            lblMillStatus.Text = string.Format(CultureInfo.InvariantCulture,
                "По углам: {0:0.00}×{1:0.00} мм, ∠={2:0.00}° ({3} угл.)",
                nf.WidthX, nf.WidthY, nf.AngleDeg, list.Count);
        }

        private void ApplyFeatureToCurrentOp(MeasuredFeature f, bool allowSwitchGeometry)
        {
            if (f == null) return;
            suppressMillRegen = true;
            tbBaseX.Text = f.CenterX.ToString("0.000", CultureInfo.InvariantCulture);
            tbBaseY.Text = f.CenterY.ToString("0.000", CultureInfo.InvariantCulture);
            tbBaseZ.Text = f.ZTop.ToString("0.000", CultureInfo.InvariantCulture);
            if (tbPartAngle != null)
                tbPartAngle.Text = f.AngleDeg.ToString("0.00", CultureInfo.InvariantCulture);
            if (chkApplyAngle != null)
                chkApplyAngle.Checked = Math.Abs(f.AngleDeg) > 0.05;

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
                    if (cbOp.SelectedIndex == 1) cbFaceOrigin.SelectedIndex = 0;
                    else
                    {
                        cbOp.SelectedIndex = 0;
                        cbChGeom.SelectedIndex = f.IsInternal ? 1 : 0;
                        cbChOrigin.SelectedIndex = 0;
                    }
                }
                else if (f.Kind == 3)
                {
                    cbOp.SelectedIndex = 0;
                    cbChGeom.SelectedIndex = 5;
                    selectedContourFeatureId = f.Id;
                }
            }

            // Fill dimensions strictly matching the active operation & geometry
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
            p.Controls.Add(MakeLbl(l2, 156, y, 142));
            tb2 = MakeTb(v2, 156, y + 17, 142);
            p.Controls.Add(tb2);
        }

        private Button MakeMillBtn(string txt, int x, int y, int w, Color bg)
        {
            Button b = new Button();
            b.Text = txt; b.Location = new Point(x, y); b.Size = new Size(w, 32);
            b.BackColor = bg; b.ForeColor = Color.White; b.FlatStyle = FlatStyle.Flat;
            b.Font = new Font("Segoe UI", 8.6F, FontStyle.Bold);
            return b;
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
            double v;
            if (double.TryParse(tb.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                return v;
            return def;
        }

        private string FmtM(double v)
        {
            return v.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private void UpdateOpVisibility()
        {
            int op = cbOp.SelectedIndex;
            pnlOpChamfer.Visible = (op == 0);
            pnlOpFace.Visible = (op == 1);
            pnlOpBore.Visible = (op == 2);
            if (pnlOpPocket != null) pnlOpPocket.Visible = (op == 3);

            Panel active = (op == 0) ? pnlOpChamfer : (op == 1 ? pnlOpFace : (op == 2 ? pnlOpBore : pnlOpPocket));
            if (op == 0) UpdateChamferSubControls();
            if (active != null)
            {
                gbEntry.Top = active.Bottom + 8;
                gbCommon.Top = gbEntry.Bottom + 8;
            }
            UpdateEntryControlsState();
            UpdateQuickProbeHint();
        }

        private void UpdateEntryControlsState()
        {
            if (cbOp == null || cbEntryZ == null || cbLeadType == null) return;
            int op = cbOp.SelectedIndex;
            int g = (cbChGeom != null) ? cbChGeom.SelectedIndex : 0;
            int entryZ = cbEntryZ.SelectedIndex;
            int leadT = cbLeadType.SelectedIndex;

            bool isFace = (op == 1);
            bool isBore = (op == 2);
            bool isPocket = (op == 3);
            bool isEdge = (op == 0 && g == 4);

            cbEntryZ.Enabled = true;
            cbLeadType.Enabled = true;
            cbCutDir.Enabled = (!isFace && !isEdge);
            tbFeedEntry.Enabled = true;
            tbLeadSize.Enabled = (leadT != 2);
            tbRampDeg.Enabled = (entryZ != 0);
            tbOverlap.Enabled = (op == 0 && !isEdge);
            chkUseG02G03.Enabled = true;
            if (lblUseG02G03 != null)
            {
                lblUseG02G03.Text = "G02/G03 I/J";
                lblUseG02G03.ForeColor = Color.FromArgb(228, 236, 250);
                lblUseG02G03.Cursor = Cursors.Hand;
            }
        }

        private void RefreshCmmTargetsList(bool preserveChecks)
        {
            if (clbCmmTargets == null) return;
            List<int> prevChecked = new List<int>();
            if (preserveChecks)
            {
                for (int i = 0; i < cmmTargetIds.Count && i < clbCmmTargets.Items.Count; i++)
                {
                    if (clbCmmTargets.GetItemChecked(i)) prevChecked.Add(cmmTargetIds[i]);
                }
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

        private void UpdateChamferSubControls()
        {
            int g = cbChGeom.SelectedIndex;
            bool isRect = (g == 0 || g == 1);
            bool isCircle = (g == 2 || g == 3);
            bool isEdge = (g == 4);
            bool isScan = (g == 5);
            bool isMulti = (g == 6);

            lblChOrigin.Visible = cbChOrigin.Visible = isRect;
            lblChEdgeDir.Visible = cbChEdgeDir.Visible = isEdge;
            chkChClosed.Visible = cbChScanSide.Visible = btnChReloadScan.Visible = lblChScanInfo.Visible = isScan;
            if (clbCmmTargets != null) clbCmmTargets.Visible = isMulti;
            if (btnRefreshCmmTargets != null) btnRefreshCmmTargets.Visible = isMulti;
            if (isMulti) RefreshCmmTargetsList(true);

            lblChDimX.Visible = tbChDimX.Visible = (!isScan && !isMulti);
            lblChDimY.Visible = tbChDimY.Visible = isRect;

            if (isRect)
            {
                lblChOrigin.Text = (cbChOrigin.SelectedIndex == 0) ? "Привязка: Центр детали (X/Y)" : "Привязка: Левый нижний угол (X/Y)";
                lblChDimX.Text = "Размер X (мм):";
                lblChDimY.Text = "Размер Y (мм):";
            }
            else if (isCircle) { lblChDimX.Text = (g == 2) ? "Диаметр отверстия (мм):" : "Диаметр бобышки (мм):"; }
            else if (isEdge) { lblChDimX.Text = "Длина кромки (мм):"; }

            // Clean dynamic vertical stacking inside pnlOpChamfer (no 52px dead gap!)
            int curY = 50;
            if (isRect)
            {
                lblChOrigin.Top = curY; curY += 17;
                cbChOrigin.Top = curY; curY += 28;
            }
            else if (isEdge)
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

            // Shift chamfer tool fields cleanly below
            Control[] toolCtrls = new Control[] { tbChSize, tbChToolD, tbChTipD, tbChExtraZ };
            int deltaY = curY - tbChSize.Top + 17;
            if (deltaY != 0)
            {
                foreach (Control c in pnlOpChamfer.Controls)
                {
                    if (c == cbChGeom || c == lblChOrigin || c == cbChOrigin || c == lblChEdgeDir || c == cbChEdgeDir
                        || c == chkChClosed || c == cbChScanSide || c == btnChReloadScan || c == lblChScanInfo
                        || c == clbCmmTargets || c == btnRefreshCmmTargets
                        || c == lblChDimX || c == tbChDimX || c == lblChDimY || c == tbChDimY
                        || (c is Label && c.Top < 20))
                        continue;
                    c.Top += deltaY;
                }
            }
            pnlOpChamfer.Height = lblChCalc.Bottom + 8;
            gbEntry.Top = pnlOpChamfer.Bottom + 8;
            gbCommon.Top = gbEntry.Bottom + 8;
            UpdateEntryControlsState();
            UpdateQuickProbeHint();
        }

        private void RegenerateMillCode()
        {
            if (tbMillCode == null) return;
            previewSegs.Clear();
            localPreviewSegs.Clear();
            arcMismatchCount = 0;
            lastArcMismatch = "";
            lastCutToolD = 0.0;
            lastCoveragePct = -1.0;
            lastRestPct = -1.0;
            StringBuilder sb = new StringBuilder();

            double baseX = ParseM(tbBaseX, 0.0);
            double baseY = ParseM(tbBaseY, 0.0);
            double zTop = ParseM(tbBaseZ, 0.0);
            double rpm = ParseM(tbSpindle, 12000);
            double feedXY = Math.Max(10, ParseM(tbFeedXY, 600));
            double feedZ = Math.Max(10, ParseM(tbFeedZ, 150));
            double feedEntry = Math.Max(10, ParseM(tbFeedEntry, 250));
            double leadSize = Math.Max(0.2, ParseM(tbLeadSize, 2.5));
            double rampDeg = Math.Max(0.5, Math.Min(30.0, ParseM(tbRampDeg, 3.0)));
            double overlap = Math.Max(0.0, ParseM(tbOverlap, 1.0));
            double safeRel = Math.Max(1.0, ParseM(tbSafeZ, 15.0));
            double appRel = Math.Max(0.5, ParseM(tbApproachZ, 2.0));
            if (appRel > safeRel) appRel = safeRel;

            double safeZ = zTop + safeRel;
            double appZ = zTop + appRel;
            double partThick = Math.Max(0.1, (tbPartThick != null) ? ParseM(tbPartThick, 10.0) : 10.0);
            double partAngleDeg = (tbPartAngle != null) ? ParseM(tbPartAngle, 0.0) : 0.0;
            activeRotActive = (chkApplyAngle != null && chkApplyAngle.Checked && Math.Abs(partAngleDeg) > 1e-4);
            activeRotCx = baseX;
            activeRotCy = baseY;
            activeRotDeg = partAngleDeg;
            activeRotRad = partAngleDeg * Math.PI / 180.0;
            activeRotCos = Math.Cos(activeRotRad);
            activeRotSin = Math.Sin(activeRotRad);
            lastCutDepth = 0.0;
            lastStockKind = 0;

            // Strict NcStudio 5.5.60 compatible header (NO %, NO G49, NO G80, NO G40, NO parentheses comments)
            sb.AppendLine("' NcStudio 5.5.60 Conversational CAM v2.1");
            if (activeRotActive)
                sb.AppendLine("' PART ROTATION = " + FmtM(partAngleDeg) + " DEG AROUND (" + FmtM(baseX) + ", " + FmtM(baseY) + ")");
            sb.AppendLine("G90 G17");
            if (rpm > 0)
            {
                sb.AppendLine("M3 S" + ((int)Math.Round(rpm)).ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("G04 P2500");
            }
            sb.AppendLine("G00 Z" + FmtM(safeZ));
            trackZ = safeZ;

            int op = cbOp.SelectedIndex;
            lastChamferTooLarge = false;
            if (op == 0) GenerateChamfer(sb, baseX, baseY, zTop, feedXY, feedZ, feedEntry, leadSize, rampDeg, overlap, safeZ, appZ);
            else if (op == 1) GenerateFaceMill(sb, baseX, baseY, zTop, feedXY, feedZ, feedEntry, rampDeg, safeZ, appZ);
            else if (op == 2) GenerateHelicalBore(sb, baseX, baseY, zTop, feedXY, feedZ, feedEntry, safeZ, appZ);
            else if (op == 3) GenerateRectPocket(sb, baseX, baseY, zTop, feedXY, feedZ, feedEntry, rampDeg, safeZ, appZ);

            sb.AppendLine("G00 Z" + FmtM(safeZ));
            if (rpm > 0) sb.AppendLine("M5");
            sb.AppendLine("M30");

            ComputeRestCoverage(zTop);

            bool depthWarn = (lastCutDepth > partThick + 1e-4);
            if (activeRotActive && lblMillStatus != null && !lblMillStatus.Text.Contains("∠="))
                lblMillStatus.Text += string.Format(CultureInfo.InvariantCulture, " | ∠={0:0.00}°", partAngleDeg);
            if (depthWarn && lblMillStatus != null)
                lblMillStatus.Text += " | ⚠ Рез глубже толщины детали H!";
            if (activeRotActive && op == 0 && lblChCalc != null && !lblChCalc.Text.Contains("∠="))
                lblChCalc.Text += string.Format(CultureInfo.InvariantCulture, " | ∠={0:0.00}°", partAngleDeg);

            string codeText = sb.ToString();
            tbMillCode.Text = codeText;
            if (lblCodeStats != null)
            {
                int lines = 0;
                for (int i = 0; i < codeText.Length; i++) if (codeText[i] == '\n') lines++;
                double kb = codeText.Length / 1024.0;
                double cutLen = 0.0;
                double estMin = (rpm > 0) ? (2.5 / 60.0) : 0.0;
                for (int i = 0; i < previewSegs.Count; i++)
                {
                    ToolpathSeg sg = previewSegs[i];
                    double dx = sg.X2 - sg.X1, dy = sg.Y2 - sg.Y1, dz = sg.Z2 - sg.Z1;
                    double len = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                    if (sg.Kind == 1) { cutLen += len; estMin += len / feedXY; }
                    else if (sg.Kind == 3) { cutLen += len; estMin += len / feedEntry; }
                    else if (sg.Kind == 0) { estMin += len / 3000.0; }
                }
                int estSec = (int)Math.Round(estMin * 60.0);
                string timeStr = (estSec >= 60) ? ((estSec / 60) + "м" + (estSec % 60).ToString("00") + "с") : (estSec + "с");
                string warn = (rpm <= 0) ? " | [!]S=0" : "";
                if (depthWarn) warn += " | ⚠ >H";
                if (activeRotActive) warn += string.Format(CultureInfo.InvariantCulture, " | ∠{0:0.0}°", partAngleDeg);
                string covStr = "";
                if (lastCoveragePct >= 0.0)
                    covStr = string.Format(CultureInfo.InvariantCulture, " | Покр: {0:0.0}% | Недор: {1:0.0}%", lastCoveragePct, lastRestPct);
                lblCodeStats.Text = string.Format(CultureInfo.InvariantCulture,
                    "{0} стр. | {1:0.0} КБ | {2:0.0} мм | ~{3}{4}{5}", lines, kb, cutLen, timeStr, warn, covStr);
                if (rpm <= 0 || depthWarn)
                    lblCodeStats.ForeColor = Color.FromArgb(255, 195, 85);
                else if (lastRestPct >= 0.5)
                    lblCodeStats.ForeColor = Color.FromArgb(255, 130, 95);
                else if (lastCoveragePct >= 0.0)
                    lblCodeStats.ForeColor = Color.FromArgb(126, 231, 135);
                else
                    lblCodeStats.ForeColor = Color.FromArgb(165, 188, 220);
            }
            if (pnlToolpath != null) pnlToolpath.Invalidate();
        }

        private void RotateXY(double x, double y, out double rx, out double ry)
        {
            if (!activeRotActive)
            {
                rx = x; ry = y;
                return;
            }
            double dx = x - activeRotCx;
            double dy = y - activeRotCy;
            rx = activeRotCx + dx * activeRotCos - dy * activeRotSin;
            ry = activeRotCy + dx * activeRotSin + dy * activeRotCos;
        }

        private void ComputeRestCoverage(double zTop)
        {
            if (restBitmap != null)
            {
                restBitmap.Dispose();
                restBitmap = null;
            }
            lastCoveragePct = -1.0;
            lastRestPct = -1.0;

            int op = (cbOp != null) ? cbOp.SelectedIndex : -1;
            if (op == 0 || lastCutToolD <= 0.1) return; // Area rest map for FaceMill, HelicalBore, RectPocket

            double tx0, ty0, tx1, ty1;
            if (lastStockKind == 1)
            {
                tx0 = lastStockX0; ty0 = lastStockY0;
                tx1 = lastStockX1; ty1 = lastStockY1;
            }
            else if (lastStockKind == 2 && lastStockR > 0.1)
            {
                tx0 = lastStockCx - lastStockR; ty0 = lastStockCy - lastStockR;
                tx1 = lastStockCx + lastStockR; ty1 = lastStockCy + lastStockR;
            }
            else return;

            double tw = tx1 - tx0;
            double th = ty1 - ty0;
            if (tw < 0.2 || th < 0.2) return;

            const int maxRes = 160;
            double scale = (maxRes - 4.0) / Math.Max(tw, th);
            int bmpW = Math.Max(12, Math.Min(maxRes, (int)Math.Ceiling(tw * scale) + 4));
            int bmpH = Math.Max(12, Math.Min(maxRes, (int)Math.Ceiling(th * scale) + 4));

            double worldW = bmpW / scale;
            double worldH = bmpH / scale;
            double cx = (tx0 + tx1) * 0.5;
            double cy = (ty0 + ty1) * 0.5;
            restWorldX0 = cx - worldW * 0.5;
            restWorldX1 = cx + worldW * 0.5;
            restWorldY0 = cy - worldH * 0.5;
            restWorldY1 = cy + worldH * 0.5;

            Bitmap targetBmp = new Bitmap(bmpW, bmpH, PixelFormat.Format32bppArgb);
            Bitmap cutBmp = new Bitmap(bmpW, bmpH, PixelFormat.Format32bppArgb);
            Bitmap outBmp = new Bitmap(bmpW, bmpH, PixelFormat.Format32bppArgb);
            try
            {
                using (Graphics gt = Graphics.FromImage(targetBmp))
                {
                    gt.Clear(Color.Transparent);
                    gt.SmoothingMode = SmoothingMode.AntiAlias;
                    float rx = (float)((tx0 - restWorldX0) * scale);
                    float ry = (float)((restWorldY1 - ty1) * scale);
                    float rw = (float)(tw * scale);
                    float rh = (float)(th * scale);
                    if (lastStockKind == 1)
                        gt.FillRectangle(Brushes.White, rx, ry, rw, rh);
                    else
                        gt.FillEllipse(Brushes.White, rx, ry, rw, rh);
                }

                using (Graphics gc = Graphics.FromImage(cutBmp))
                {
                    gc.Clear(Color.Transparent);
                    gc.SmoothingMode = SmoothingMode.AntiAlias;
                    float penW = (float)Math.Max(1.0, lastCutToolD * scale);
                    using (Pen cutPen = new Pen(Color.White, penW))
                    {
                        cutPen.StartCap = LineCap.Round;
                        cutPen.EndCap = LineCap.Round;
                        cutPen.LineJoin = LineJoin.Round;
                        for (int i = 0; i < localPreviewSegs.Count; i++)
                        {
                            ToolpathSeg s = localPreviewSegs[i];
                            if (s.Kind != 1 && s.Kind != 3) continue;
                            if (s.Z1 >= zTop - 1e-4 && s.Z2 >= zTop - 1e-4) continue;
                            float x1 = (float)((s.X1 - restWorldX0) * scale);
                            float y1 = (float)((restWorldY1 - s.Y1) * scale);
                            float x2 = (float)((s.X2 - restWorldX0) * scale);
                            float y2 = (float)((restWorldY1 - s.Y2) * scale);
                            gc.DrawLine(cutPen, x1, y1, x2, y2);
                        }
                    }
                }

                Rectangle rect = new Rectangle(0, 0, bmpW, bmpH);
                BitmapData dt = targetBmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                BitmapData dc = cutBmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                BitmapData doB = outBmp.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                int totalBytes = Math.Abs(dt.Stride) * bmpH;
                byte[] bt = new byte[totalBytes];
                byte[] bc = new byte[totalBytes];
                byte[] bo = new byte[totalBytes];
                Marshal.Copy(dt.Scan0, bt, 0, totalBytes);
                Marshal.Copy(dc.Scan0, bc, 0, totalBytes);
                targetBmp.UnlockBits(dt);
                cutBmp.UnlockBits(dc);

                long totalTarget = 0;
                long covered = 0;
                for (int i = 0; i < totalBytes; i += 4)
                {
                    if (bt[i + 3] > 128)
                    {
                        totalTarget++;
                        if (bc[i + 3] > 128)
                        {
                            covered++;
                            // Semi-transparent green: Color.FromArgb(75, 55, 190, 120)
                            bo[i + 0] = 120; bo[i + 1] = 190; bo[i + 2] = 55; bo[i + 3] = 75;
                        }
                        else
                        {
                            // Semi-transparent red: Color.FromArgb(125, 225, 65, 65)
                            bo[i + 0] = 65; bo[i + 1] = 65; bo[i + 2] = 225; bo[i + 3] = 125;
                        }
                    }
                }
                Marshal.Copy(bo, 0, doB.Scan0, totalBytes);
                outBmp.UnlockBits(doB);

                if (totalTarget > 0)
                {
                    lastCoveragePct = 100.0 * covered / totalTarget;
                    lastRestPct = 100.0 - lastCoveragePct;
                    restBitmap = outBmp;
                    outBmp = null;
                }
            }
            finally
            {
                targetBmp.Dispose();
                cutBmp.Dispose();
                if (outBmp != null) outBmp.Dispose();
            }
        }

        private void AddPreviewSeg(double x1, double y1, double z1, double x2, double y2, double z2, int kind)
        {
            localPreviewSegs.Add(new ToolpathSeg(x1, y1, z1, x2, y2, z2, kind));
            double rx1, ry1, rx2, ry2;
            RotateXY(x1, y1, out rx1, out ry1);
            RotateXY(x2, y2, out rx2, out ry2);
            previewSegs.Add(new ToolpathSeg(rx1, ry1, z1, rx2, ry2, z2, kind));
        }

        private void EmitRapidXY(StringBuilder sb, ref double cx, ref double cy, double tx, double ty)
        {
            double rtx, rty;
            RotateXY(tx, ty, out rtx, out rty);
            sb.AppendLine("G00 X" + FmtM(rtx) + " Y" + FmtM(rty));
            AddPreviewSeg(cx, cy, trackZ, tx, ty, trackZ, 0);
            cx = tx; cy = ty;
        }

        private void EmitCutXY(StringBuilder sb, ref double cx, ref double cy, double tx, double ty, double feed, int visKind)
        {
            double rtx, rty;
            RotateXY(tx, ty, out rtx, out rty);
            sb.AppendLine("G01 X" + FmtM(rtx) + " Y" + FmtM(rty) + " F" + FmtM(feed));
            AddPreviewSeg(cx, cy, trackZ, tx, ty, trackZ, visKind);
            cx = tx; cy = ty;
        }

        private void EmitCutXYZ(StringBuilder sb, ref double cx, ref double cy, double tx, double ty, double tz, double feed, int visKind)
        {
            double rtx, rty;
            RotateXY(tx, ty, out rtx, out rty);
            sb.AppendLine("G01 X" + FmtM(rtx) + " Y" + FmtM(rty) + " Z" + FmtM(tz) + " F" + FmtM(feed));
            AddPreviewSeg(cx, cy, trackZ, tx, ty, tz, visKind);
            cx = tx; cy = ty; trackZ = tz;
        }

        private void EmitArcSegments(StringBuilder sb, ref double cx, ref double cy, double arcCx, double arcCy, double r, double startRad, double sweepRad, double zStart, double zEnd, double feed, int steps, int visKind, bool allowG02G03)
        {
            // Strict arc geometry invariant check (unrotated start vs circle start)
            double expSx = arcCx + r * Math.Cos(startRad);
            double expSy = arcCy + r * Math.Sin(startRad);
            double dStart = Math.Sqrt((cx - expSx) * (cx - expSx) + (cy - expSy) * (cy - expSy));
            if (dStart > 1e-3)
            {
                arcMismatchCount++;
                if (lastArcMismatch.Length == 0)
                    lastArcMismatch = string.Format(CultureInfo.InvariantCulture,
                        "start mismatch d={0:0.0000} cur=({1:0.000},{2:0.000}) exp=({3:0.000},{4:0.000}) c=({5:0.000},{6:0.000}) r={7:0.000}",
                        dStart, cx, cy, expSx, expSy, arcCx, arcCy, r);
            }

            if (allowG02G03 && r > 1e-4 && Math.Abs(sweepRad) > 1e-4)
            {
                if (Math.Abs(sweepRad) > 2.0 * Math.PI + 1e-4)
                {
                    // Split multi-turn/overlap arcs into <= 360 deg native G02/G03 moves
                    double sign = sweepRad >= 0 ? 1.0 : -1.0;
                    double remaining = Math.Abs(sweepRad);
                    double curA = startRad;
                    double curZ = zStart;
                    double totalSweep = Math.Abs(sweepRad);
                    while (remaining > 1e-4)
                    {
                        double chunk = Math.Min(remaining, 2.0 * Math.PI);
                        double nextZ = curZ + (zEnd - zStart) * (chunk / totalSweep);
                        int subSteps = Math.Max(4, (int)Math.Ceiling(steps * (chunk / totalSweep)));
                        EmitArcSegments(sb, ref cx, ref cy, arcCx, arcCy, r, curA, sign * chunk, curZ, nextZ, feed, subSteps, visKind, true);
                        curA += sign * chunk;
                        curZ = nextZ;
                        remaining -= chunk;
                    }
                    return;
                }

                bool ccw = (sweepRad >= 0);
                double rcx, rcy, rArcCx, rArcCy;
                RotateXY(cx, cy, out rcx, out rcy);
                RotateXY(arcCx, arcCy, out rArcCx, out rArcCy);
                double rStartRad = startRad + (activeRotActive ? activeRotRad : 0.0);
                double ex = rArcCx + r * Math.Cos(rStartRad + sweepRad);
                double ey = rArcCy + r * Math.Sin(rStartRad + sweepRad);
                double iOff = rArcCx - rcx;
                double jOff = rArcCy - rcy;
                double rStartCheck = Math.Sqrt((rcx - rArcCx) * (rcx - rArcCx) + (rcy - rArcCy) * (rcy - rArcCy));
                double rEndCheck = Math.Sqrt((ex - rArcCx) * (ex - rArcCx) + (ey - rArcCy) * (ey - rArcCy));
                if (Math.Abs(rStartCheck - rEndCheck) > 1e-3 || Math.Abs(rStartCheck - r) > 1e-3)
                {
                    arcMismatchCount++;
                    if (lastArcMismatch.Length == 0)
                        lastArcMismatch = string.Format(CultureInfo.InvariantCulture,
                            "radius mismatch rS={0:0.0000} rE={1:0.0000} r={2:0.0000}", rStartCheck, rEndCheck, r);
                }
                bool isFlat = Math.Abs(zEnd - zStart) < 1e-6;
                if (isFlat)
                    sb.AppendLine((ccw ? "G03" : "G02") + " X" + FmtM(ex) + " Y" + FmtM(ey) + " I" + FmtM(iOff) + " J" + FmtM(jOff) + " F" + FmtM(feed));
                else
                    sb.AppendLine((ccw ? "G03" : "G02") + " X" + FmtM(ex) + " Y" + FmtM(ey) + " Z" + FmtM(zEnd) + " I" + FmtM(iOff) + " J" + FmtM(jOff) + " F" + FmtM(feed));

                int prevSteps = Math.Max(4, steps);
                for (int k = 1; k <= prevSteps; k++)
                {
                    double t = (double)k / prevSteps;
                    double a = startRad + sweepRad * t;
                    double nx = arcCx + r * Math.Cos(a);
                    double ny = arcCy + r * Math.Sin(a);
                    double nz = isFlat ? zStart : (zStart + (zEnd - zStart) * t);
                    AddPreviewSeg(cx, cy, trackZ, nx, ny, nz, visKind);
                    cx = nx; cy = ny; trackZ = nz;
                }
                return;
            }

            for (int k = 1; k <= steps; k++)
            {
                double t = (double)k / steps;
                double a = startRad + sweepRad * t;
                double nx = arcCx + r * Math.Cos(a);
                double ny = arcCy + r * Math.Sin(a);
                double nz = zStart + (zEnd - zStart) * t;
                if (Math.Abs(zEnd - zStart) > 1e-6)
                    EmitCutXYZ(sb, ref cx, ref cy, nx, ny, nz, feed, visKind);
                else
                    EmitCutXY(sb, ref cx, ref cy, nx, ny, feed, visKind);
            }
        }

        private void EmitRapidZ(StringBuilder sb, double cx, double cy, double tz)
        {
            sb.AppendLine("G00 Z" + FmtM(tz));
            AddPreviewSeg(cx, cy, trackZ, cx, cy, tz, 0);
            trackZ = tz;
        }

        private void EmitCutZ(StringBuilder sb, double cx, double cy, double tz, double feed, int visKind)
        {
            sb.AppendLine("G01 Z" + FmtM(tz) + " F" + FmtM(feed));
            AddPreviewSeg(cx, cy, trackZ, cx, cy, tz, visKind);
            trackZ = tz;
        }

        private void EmitPartCirclePreview(double cx0, double cy0, double r, int steps, double zLevel)
        {
            double px = cx0 + r, py = cy0;
            for (int i = 1; i <= steps; i++)
            {
                double a = (2.0 * Math.PI * i) / steps;
                double nx = cx0 + r * Math.Cos(a);
                double ny = cy0 + r * Math.Sin(a);
                AddPreviewSeg(px, py, zLevel, nx, ny, zLevel, 2);
                px = nx; py = ny;
            }
        }

        private void ExecuteClosedPolyWithStrategy(StringBuilder sb, List<PointF> poly, double zTop, double zCut, double appZ, double feedXY, double feedZ, double feedEntry, double leadSize, double rampDeg, double overlap, int entryZ, int leadType, bool ccwDir, bool isInternal, ref double curX, ref double curY)
        {
            if (poly.Count < 3) return;
            // Ensure poly signed area matches desired ccwDir while KEEPING poly[0] fixed (e.g. pocket edge midpoint!)
            double area2 = 0.0;
            for (int i = 0; i < poly.Count; i++)
            {
                PointF a = poly[i], b = poly[(i + 1) % poly.Count];
                area2 += (a.X * b.Y - b.X * a.Y);
            }
            if ((ccwDir && area2 < 0) || (!ccwDir && area2 > 0))
            {
                poly.Reverse(1, poly.Count - 1);
            }

            PointF p0 = poly[0];
            PointF p1 = poly[1];
            double dx = p1.X - p0.X, dy = p1.Y - p0.Y;
            double segLen = Math.Max(1e-6, Math.Sqrt(dx * dx + dy * dy));
            double tx = dx / segLen, ty = dy / segLen;
            // Free-space normal: ALWAYS points INTO pocket when isInternal, and AWAY from part when external!
            double inNx = ccwDir ? -ty : ty;
            double inNy = ccwDir ? tx : -tx;
            double freeNx = isInternal ? inNx : -inNx;
            double freeNy = isInternal ? inNy : -inNy;
            bool useG02 = (chkUseG02G03 != null && chkUseG02G03.Checked);

            // Compute safe lead size (clamped for internal pockets so lead stays inside pocket)
            double leadUse = Math.Max(0.2, leadSize);
            if (isInternal)
            {
                double minPx = poly[0].X, maxPx = poly[0].X, minPy = poly[0].Y, maxPy = poly[0].Y;
                for (int i = 1; i < poly.Count; i++)
                {
                    if (poly[i].X < minPx) minPx = poly[i].X;
                    if (poly[i].X > maxPx) maxPx = poly[i].X;
                    if (poly[i].Y < minPy) minPy = poly[i].Y;
                    if (poly[i].Y > maxPy) maxPy = poly[i].Y;
                }
                double maxLead = Math.Max(0.4, Math.Min(maxPx - minPx, maxPy - minPy) * 0.35);
                if (leadUse > maxLead) leadUse = maxLead;
            }

            // Tangent 90-degree lead-in arc parameters (center = p0 + freeN * rArc, start = p0 - t * rArc + freeN * rArc)
            double rArc = leadUse;
            double inCx = p0.X + freeNx * rArc;
            double inCy = p0.Y + freeNy * rArc;
            double inSx = p0.X - tx * rArc + freeNx * rArc;
            double inSy = p0.Y - ty * rArc + freeNy * rArc;
            double inStartA = Math.Atan2(inSy - inCy, inSx - inCx);
            double inEndA = Math.Atan2(p0.Y - inCy, p0.X - inCx);
            double inSweep = inEndA - inStartA;
            while (inSweep > Math.PI) inSweep -= 2.0 * Math.PI;
            while (inSweep < -Math.PI) inSweep += 2.0 * Math.PI;

            if (leadType == 2)
            {
                EmitRapidXY(sb, ref curX, ref curY, p0.X, p0.Y);
            }
            else if (leadType == 0)
            {
                EmitRapidXY(sb, ref curX, ref curY, inSx, inSy);
            }
            else
            {
                double sx = p0.X - tx * leadUse + freeNx * (leadUse * 0.5);
                double sy = p0.Y - ty * leadUse + freeNy * (leadUse * 0.5);
                EmitRapidXY(sb, ref curX, ref curY, sx, sy);
            }

            EmitRapidZ(sb, curX, curY, appZ);
            if (entryZ == 0)
            {
                EmitCutZ(sb, curX, curY, zCut, feedZ, 3);
                if (leadType == 0)
                    EmitArcSegments(sb, ref curX, ref curY, inCx, inCy, rArc, inStartA, inSweep, zCut, zCut, feedEntry, 12, 3, useG02);
                else if (leadType == 1)
                    EmitCutXY(sb, ref curX, ref curY, p0.X, p0.Y, feedEntry, 3);
            }
            else if (entryZ == 1)
            {
                // Ramp down into p0 -> p1, finish full loop AND re-cut p0 -> p1 at full zCut + overlap + lead-out
                if (leadType == 0)
                {
                    double zMid = (appZ + zCut) * 0.5;
                    EmitArcSegments(sb, ref curX, ref curY, inCx, inCy, rArc, inStartA, inSweep, appZ, zMid, feedEntry, 12, 3, useG02);
                    EmitCutXYZ(sb, ref curX, ref curY, p1.X, p1.Y, zCut, feedEntry, 3);
                }
                else if (leadType == 1)
                {
                    double zMid = (appZ + zCut) * 0.5;
                    EmitCutXYZ(sb, ref curX, ref curY, p0.X, p0.Y, zMid, feedEntry, 3);
                    EmitCutXYZ(sb, ref curX, ref curY, p1.X, p1.Y, zCut, feedEntry, 3);
                }
                else
                {
                    EmitCutZ(sb, curX, curY, appZ, feedZ, 3);
                    EmitCutXYZ(sb, ref curX, ref curY, p1.X, p1.Y, zCut, feedEntry, 3);
                }
                for (int i = 2; i < poly.Count; i++) EmitCutXY(sb, ref curX, ref curY, poly[i].X, poly[i].Y, feedXY, 1);
                EmitCutXY(sb, ref curX, ref curY, p0.X, p0.Y, feedXY, 1);
                // Re-cut first ramped segment p0 -> p1 at full depth zCut so no chamfer wedge remains!
                EmitCutXY(sb, ref curX, ref curY, p1.X, p1.Y, feedXY, 1);
                if (leadType == 0)
                {
                    double outCx = curX + freeNx * rArc;
                    double outCy = curY + freeNy * rArc;
                    double outEx = curX + tx * rArc + freeNx * rArc;
                    double outEy = curY + ty * rArc + freeNy * rArc;
                    double outSA = Math.Atan2(curY - outCy, curX - outCx);
                    double outEA = Math.Atan2(outEy - outCy, outEx - outCx);
                    double outSweep = outEA - outSA;
                    while (outSweep > Math.PI) outSweep -= 2.0 * Math.PI;
                    while (outSweep < -Math.PI) outSweep += 2.0 * Math.PI;
                    EmitArcSegments(sb, ref curX, ref curY, outCx, outCy, rArc, outSA, outSweep, zCut, zCut, feedEntry, 12, 3, useG02);
                }
                else if (leadType == 1)
                {
                    double ex = curX + tx * (leadUse * 0.5) + freeNx * Math.Max(0.5, leadUse * 0.5);
                    double ey = curY + ty * (leadUse * 0.5) + freeNy * Math.Max(0.5, leadUse * 0.5);
                    EmitCutXY(sb, ref curX, ref curY, ex, ey, feedEntry, 3);
                }
                return;
            }
            else
            {
                // Helical spiral ramp along closed contour
                double perim = 0;
                for (int i = 0; i < poly.Count; i++)
                {
                    PointF a = poly[i], b = poly[(i + 1) % poly.Count];
                    perim += Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
                }
                double dropTotal = Math.Max(0.2, appZ - zCut);
                double dzPerLoop = Math.Max(0.3, perim * Math.Tan(rampDeg * Math.PI / 180.0));
                int loops = Math.Max(1, (int)Math.Ceiling(dropTotal / dzPerLoop - 1e-6));
                if (leadType == 0)
                    EmitArcSegments(sb, ref curX, ref curY, inCx, inCy, rArc, inStartA, inSweep, appZ, appZ, feedEntry, 12, 3, useG02);
                else if (leadType == 1)
                    EmitCutXY(sb, ref curX, ref curY, p0.X, p0.Y, feedEntry, 3);
                EmitCutZ(sb, curX, curY, appZ, feedZ, 3);
                for (int lp = 1; lp <= loops; lp++)
                {
                    double zStartL = appZ - (dropTotal * (lp - 1)) / loops;
                    double zEndL = appZ - (dropTotal * lp) / loops;
                    double acc = 0.0;
                    for (int i = 0; i < poly.Count; i++)
                    {
                        PointF a = poly[i], b = poly[(i + 1) % poly.Count];
                        acc += Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
                        double zTarget = zStartL + (zEndL - zStartL) * (acc / Math.Max(1e-6, perim));
                        EmitCutXYZ(sb, ref curX, ref curY, b.X, b.Y, zTarget, feedEntry, 3);
                    }
                }
            }

            // Full contour pass at zCut
            for (int i = 1; i < poly.Count; i++) EmitCutXY(sb, ref curX, ref curY, poly[i].X, poly[i].Y, feedXY, 1);
            EmitCutXY(sb, ref curX, ref curY, p0.X, p0.Y, feedXY, 1);

            if (overlap > 0.05)
            {
                double ov = Math.Min(overlap, segLen * 0.5);
                EmitCutXY(sb, ref curX, ref curY, p0.X + tx * ov, p0.Y + ty * ov, feedXY, 1);
            }
            if (leadType == 0)
            {
                double outCx = curX + freeNx * rArc;
                double outCy = curY + freeNy * rArc;
                double outEx = curX + tx * rArc + freeNx * rArc;
                double outEy = curY + ty * rArc + freeNy * rArc;
                double outSA = Math.Atan2(curY - outCy, curX - outCx);
                double outEA = Math.Atan2(outEy - outCy, outEx - outCx);
                double outSweep = outEA - outSA;
                while (outSweep > Math.PI) outSweep -= 2.0 * Math.PI;
                while (outSweep < -Math.PI) outSweep += 2.0 * Math.PI;
                EmitArcSegments(sb, ref curX, ref curY, outCx, outCy, rArc, outSA, outSweep, zCut, zCut, feedEntry, 12, 3, useG02);
            }
            else if (leadType == 1)
            {
                double ex = curX + tx * (leadUse * 0.5) + freeNx * Math.Max(0.5, leadUse * 0.5);
                double ey = curY + ty * (leadUse * 0.5) + freeNy * Math.Max(0.5, leadUse * 0.5);
                EmitCutXY(sb, ref curX, ref curY, ex, ey, feedEntry, 3);
            }
        }

        private void GenerateChamfer(StringBuilder sb, double baseX, double baseY, double zTop, double feedXY, double feedZ, double feedEntry, double leadSize, double rampDeg, double overlap, double safeZ, double appZ)
        {
            double cSize = Math.Max(0.05, ParseM(tbChSize, 1.0));
            double toolD = Math.Max(0.5, ParseM(tbChToolD, 6.0));
            lastCutToolD = toolD;
            double tipD = Math.Max(0.0, ParseM(tbChTipD, 0.5));
            double extraZ = Math.Max(0.0, ParseM(tbChExtraZ, 1.0));

            double rTip = tipD * 0.5;
            double zCut = zTop - (cSize + extraZ);
            double offset = rTip + extraZ;
            double reqRadius = rTip + cSize + extraZ;
            double maxRadius = toolD * 0.5;

            if (reqRadius > maxRadius + 1e-6)
            {
                lastChamferTooLarge = true;
                lblChCalc.Text = string.Format(CultureInfo.InvariantCulture,
                    "ВНИМАНИЕ! Нужен радиус {0:0.00} > Rфрезы {1:0.00}!\r\nУменьшите фаску C или Доп.Z!",
                    reqRadius, maxRadius);
                lblChCalc.ForeColor = Color.FromArgb(255, 110, 110);
            }
            else
            {
                lastChamferTooLarge = false;
                lblChCalc.Text = string.Format(CultureInfo.InvariantCulture,
                    "Фаска {0:0.00}x45° | Z реза={1:0.000} (от {2:0.00})\r\nСмещение XY={3:0.000} мм",
                    cSize, zCut, zTop, offset);
                lblChCalc.ForeColor = Color.FromArgb(126, 231, 135);
            }

            int geom = cbChGeom.SelectedIndex;
            int entryZ = cbEntryZ.SelectedIndex; // 0=plunge, 1=ramp, 2=helix
            int leadType = cbLeadType.SelectedIndex; // 0=arc, 1=line, 2=none
            bool climb = (cbCutDir.SelectedIndex == 0);
            bool useG02 = chkUseG02G03.Checked;
            double curX = baseX, curY = baseY;

            sb.AppendLine("' CHAMFER 45 DEG C=" + FmtM(cSize) + " Z=" + FmtM(zCut) + " OFF=" + FmtM(offset));

            if (geom == 0 || geom == 1)
            {
                double wx = Math.Max(1.0, ParseM(tbChDimX, 100.0));
                double wy = Math.Max(1.0, ParseM(tbChDimY, 60.0));
                bool centerOrigin = (cbChOrigin.SelectedIndex == 0);
                double x0 = centerOrigin ? (baseX - wx * 0.5) : baseX;
                double x1 = centerOrigin ? (baseX + wx * 0.5) : (baseX + wx);
                double y0 = centerOrigin ? (baseY - wy * 0.5) : baseY;
                double y1 = centerOrigin ? (baseY + wy * 0.5) : (baseY + wy);

                AddPreviewSeg(x0, y0, zTop, x1, y0, zTop, 2);
                AddPreviewSeg(x1, y0, zTop, x1, y1, zTop, 2);
                AddPreviewSeg(x1, y1, zTop, x0, y1, zTop, 2);
                AddPreviewSeg(x0, y1, zTop, x0, y0, zTop, 2);
                lastStockKind = 1; lastStockX0 = x0; lastStockY0 = y0; lastStockX1 = x1; lastStockY1 = y1;
                lastCutDepth = Math.Max(lastCutDepth, cSize + extraZ);

                double rx0 = (geom == 0) ? (x0 - offset) : (x0 + offset);
                double rx1 = (geom == 0) ? (x1 + offset) : (x1 - offset);
                double ry0 = (geom == 0) ? (y0 - offset) : (y0 + offset);
                double ry1 = (geom == 0) ? (y1 + offset) : (y1 - offset);
                if (rx1 <= rx0 + 0.1 || ry1 <= ry0 + 0.1)
                {
                    sb.AppendLine("' ERROR: Pocket too small for chamfer offset");
                    lblMillStatus.Text = "Ошибка: карман слишком мал!";
                    return;
                }

                List<PointF> poly = new List<PointF>();
                if (geom == 1)
                {
                    // NX CAM safe pocket entry: start at MIDPOINT of bottom edge (never plunge/lead-in at a corner!)
                    double midX = (rx0 + rx1) * 0.5;
                    poly.Add(new PointF((float)midX, (float)ry0));
                    poly.Add(new PointF((float)rx1, (float)ry0));
                    poly.Add(new PointF((float)rx1, (float)ry1));
                    poly.Add(new PointF((float)rx0, (float)ry1));
                    poly.Add(new PointF((float)rx0, (float)ry0));
                }
                else
                {
                    poly.Add(new PointF((float)rx0, (float)ry0));
                    poly.Add(new PointF((float)rx1, (float)ry0));
                    poly.Add(new PointF((float)rx1, (float)ry1));
                    poly.Add(new PointF((float)rx0, (float)ry1));
                }
                // Climb outside = CW (false), Climb inside = CCW (true)
                bool ccw = (geom == 1) ? climb : !climb;
                ExecuteClosedPolyWithStrategy(sb, poly, zTop, zCut, appZ, feedXY, feedZ, feedEntry, leadSize, rampDeg, overlap, entryZ, leadType, ccw, (geom == 1), ref curX, ref curY);
            }
            else if (geom == 2 || geom == 3)
            {
                bool isHole = (geom == 2);
                double diam = Math.Max(1.0, ParseM(tbChDimX, 30.0));
                double rPart = diam * 0.5;
                EmitPartCirclePreview(baseX, baseY, rPart, 64, zTop);
                lastStockKind = 2; lastStockCx = baseX; lastStockCy = baseY; lastStockR = rPart;
                lastCutDepth = Math.Max(lastCutDepth, cSize + extraZ);
                double rPath = isHole ? (rPart - offset) : (rPart + offset);
                if (rPath <= 0.1)
                {
                    sb.AppendLine("' ERROR: Diameter too small for chamfer offset");
                    lblMillStatus.Text = "Ошибка: диаметр слишком мал!";
                    return;
                }

                // Climb inside = CCW (+2pi), Climb outside = CW (-2pi)
                bool ccw = isHole ? climb : !climb;
                double sweepSign = ccw ? 1.0 : -1.0;
                double overRad = (rPath > 0.5) ? Math.Min(0.35, overlap / rPath) : 0.0;

                if (leadType == 2)
                {
                    EmitRapidXY(sb, ref curX, ref curY, baseX + rPath, baseY);
                }
                else if (isHole)
                {
                    double rArc = Math.Min(leadSize, rPath * 0.45);
                    double sx = (leadType == 0) ? (baseX + rPath - rArc * 2.0) : Math.Max(baseX, baseX + rPath - leadSize);
                    EmitRapidXY(sb, ref curX, ref curY, sx, baseY);
                }
                else
                {
                    double rArc = leadSize;
                    double sx = baseX + rPath + (leadType == 0 ? rArc * 2.0 : leadSize);
                    EmitRapidXY(sb, ref curX, ref curY, sx, baseY);
                }

                EmitRapidZ(sb, curX, curY, appZ);

                if (entryZ == 0)
                    EmitCutZ(sb, curX, curY, zCut, feedZ, 3);
                else
                    EmitCutZ(sb, curX, curY, appZ, feedZ, 3);

                // Lead-in XY to (baseX + rPath, baseY)
                double zAfterLead = (entryZ == 0) ? zCut : ((entryZ == 1) ? (appZ + zCut) * 0.5 : appZ);
                if (leadType == 0)
                {
                    double rArc = isHole ? Math.Min(leadSize, rPath * 0.45) : leadSize;
                    double arcCx = isHole ? (baseX + rPath - rArc) : (baseX + rPath + rArc);
                    double startA = isHole ? Math.PI : 0.0;
                    double leadSweep = isHole ? (ccw ? Math.PI : -Math.PI) : (ccw ? -Math.PI : Math.PI);
                    EmitArcSegments(sb, ref curX, ref curY, arcCx, baseY, rArc, startA, leadSweep,
                        (entryZ == 0 ? zCut : appZ), zAfterLead, feedEntry, 18, 3, useG02);
                }
                else if (leadType == 1)
                {
                    if (entryZ == 1) EmitCutXYZ(sb, ref curX, ref curY, baseX + rPath, baseY, zAfterLead, feedEntry, 3);
                    else EmitCutXY(sb, ref curX, ref curY, baseX + rPath, baseY, feedEntry, 3);
                }

                // Ramp / Helix Z down around full circle if entryZ != 0
                if (entryZ == 1 || entryZ == 2)
                {
                    double circ = 2.0 * Math.PI * rPath;
                    double dzTurn = Math.Max(0.25, circ * Math.Tan(rampDeg * Math.PI / 180.0));
                    double dropRem = Math.Max(0.1, zAfterLead - zCut);
                    int turns = (entryZ == 1) ? 1 : Math.Max(1, (int)Math.Ceiling(dropRem / dzTurn - 1e-6));
                    for (int t = 1; t <= turns; t++)
                    {
                        double zS = zAfterLead - (dropRem * (t - 1)) / turns;
                        double zE = zAfterLead - (dropRem * t) / turns;
                        EmitArcSegments(sb, ref curX, ref curY, baseX, baseY, rPath, 0.0, sweepSign * 2.0 * Math.PI, zS, zE, feedEntry, 72, 3, useG02);
                    }
                }

                // Full finish pass at zCut + overlap
                EmitArcSegments(sb, ref curX, ref curY, baseX, baseY, rPath, 0.0, sweepSign * (2.0 * Math.PI + overRad), zCut, zCut, feedXY, 72, 1, useG02);

                // Lead-out
                double endAngle = sweepSign * overRad;
                if (leadType == 0)
                {
                    double rArc = isHole ? Math.Min(leadSize, rPath * 0.45) : leadSize;
                    double ux = Math.Cos(endAngle), uy = Math.Sin(endAngle);
                    double arcCx = baseX + (isHole ? (rPath - rArc) : (rPath + rArc)) * ux;
                    double arcCy = baseY + (isHole ? (rPath - rArc) : (rPath + rArc)) * uy;
                    double sA = isHole ? endAngle : (endAngle + Math.PI);
                    double outSweep = isHole ? (ccw ? Math.PI : -Math.PI) : (ccw ? -Math.PI : Math.PI);
                    EmitArcSegments(sb, ref curX, ref curY, arcCx, arcCy, rArc, sA, outSweep, zCut, zCut, feedEntry, 18, 3, useG02);
                }
                else if (leadType == 1)
                {
                    double ux = Math.Cos(endAngle), uy = Math.Sin(endAngle);
                    double ex = baseX + (isHole ? Math.Max(0, rPath - leadSize) : (rPath + leadSize)) * ux;
                    double ey = baseY + (isHole ? Math.Max(0, rPath - leadSize) : (rPath + leadSize)) * uy;
                    EmitCutXY(sb, ref curX, ref curY, ex, ey, feedEntry, 3);
                }
            }
            else if (geom == 4)
            {
                double len = Math.Max(1.0, ParseM(tbChDimX, 100.0));
                int dir = cbChEdgeDir.SelectedIndex;
                double px = baseX, py = baseY, peX = baseX, peY = baseY;
                double tx = 1, ty = 0, freeNx = 0, freeNy = -1;
                double ax0 = baseX, ay0 = baseY, ax1 = baseX, ay1 = baseY;
                if (dir == 0) { peX = baseX + len; tx = 1; ty = 0; freeNx = 0; freeNy = -1; ax0 = baseX; ay0 = baseY - offset; ax1 = baseX + len; ay1 = ay0; }
                else if (dir == 1) { peX = baseX + len; tx = 1; ty = 0; freeNx = 0; freeNy = 1; ax0 = baseX; ay0 = baseY + offset; ax1 = baseX + len; ay1 = ay0; }
                else if (dir == 2) { peY = baseY + len; tx = 0; ty = 1; freeNx = -1; freeNy = 0; ax0 = baseX - offset; ay0 = baseY; ax1 = ax0; ay1 = baseY + len; }
                else { peY = baseY + len; tx = 0; ty = 1; freeNx = 1; freeNy = 0; ax0 = baseX + offset; ay0 = baseY; ax1 = ax0; ay1 = baseY + len; }

                double lUse = Math.Max(0.5, leadSize);
                AddPreviewSeg(px, py, zTop, peX, peY, zTop, 2);
                lastCutDepth = Math.Max(lastCutDepth, cSize + extraZ);
                trackZ = safeZ;

                if (leadType == 0)
                {
                    double inCx = ax0 + freeNx * lUse;
                    double inCy = ay0 + freeNy * lUse;
                    double inSx = ax0 - tx * lUse + freeNx * lUse;
                    double inSy = ay0 - ty * lUse + freeNy * lUse;
                    double inSA = Math.Atan2(inSy - inCy, inSx - inCx);
                    double inEA = Math.Atan2(ay0 - inCy, ax0 - inCx);
                    double inSweep = inEA - inSA;
                    while (inSweep > Math.PI) inSweep -= 2.0 * Math.PI;
                    while (inSweep < -Math.PI) inSweep += 2.0 * Math.PI;

                    EmitRapidXY(sb, ref curX, ref curY, inSx, inSy);
                    EmitRapidZ(sb, curX, curY, appZ);
                    if (entryZ == 1)
                    {
                        double zMid = (appZ + zCut) * 0.5;
                        EmitArcSegments(sb, ref curX, ref curY, inCx, inCy, lUse, inSA, inSweep, appZ, zMid, feedEntry, 12, 3, useG02);
                        EmitCutXYZ(sb, ref curX, ref curY, ax0 + tx * Math.Min(len * 0.3, lUse), ay0 + ty * Math.Min(len * 0.3, lUse), zCut, feedEntry, 3);
                    }
                    else
                    {
                        EmitCutZ(sb, curX, curY, zCut, feedZ, 3);
                        EmitArcSegments(sb, ref curX, ref curY, inCx, inCy, lUse, inSA, inSweep, zCut, zCut, feedEntry, 12, 3, useG02);
                    }
                    EmitCutXY(sb, ref curX, ref curY, ax1, ay1, feedXY, 1);

                    double outCx = ax1 + freeNx * lUse;
                    double outCy = ay1 + freeNy * lUse;
                    double outEx = ax1 + tx * lUse + freeNx * lUse;
                    double outEy = ay1 + ty * lUse + freeNy * lUse;
                    double outSA = Math.Atan2(ay1 - outCy, ax1 - outCx);
                    double outEA = Math.Atan2(outEy - outCy, outEx - outCx);
                    double outSweep = outEA - outSA;
                    while (outSweep > Math.PI) outSweep -= 2.0 * Math.PI;
                    while (outSweep < -Math.PI) outSweep += 2.0 * Math.PI;
                    EmitArcSegments(sb, ref curX, ref curY, outCx, outCy, lUse, outSA, outSweep, zCut, zCut, feedEntry, 12, 3, useG02);
                }
                else if (leadType == 1)
                {
                    double sx = ax0 - tx * lUse;
                    double sy = ay0 - ty * lUse;
                    double ex = ax1 + tx * lUse;
                    double ey = ay1 + ty * lUse;
                    EmitRapidXY(sb, ref curX, ref curY, sx, sy);
                    EmitRapidZ(sb, curX, curY, appZ);
                    if (entryZ == 1)
                    {
                        EmitCutZ(sb, curX, curY, appZ, feedZ, 3);
                        EmitCutXYZ(sb, ref curX, ref curY, ax0, ay0, zCut, feedEntry, 3);
                    }
                    else
                    {
                        EmitCutZ(sb, curX, curY, zCut, feedZ, 3);
                        EmitCutXY(sb, ref curX, ref curY, ax0, ay0, feedEntry, 3);
                    }
                    EmitCutXY(sb, ref curX, ref curY, ax1, ay1, feedXY, 1);
                    EmitCutXY(sb, ref curX, ref curY, ex, ey, feedEntry, 3);
                }
                else
                {
                    EmitRapidXY(sb, ref curX, ref curY, ax0, ay0);
                    EmitRapidZ(sb, curX, curY, appZ);
                    if (entryZ == 1)
                    {
                        EmitCutZ(sb, curX, curY, appZ, feedZ, 3);
                        double rx = ax0 + tx * Math.Min(len * 0.3, Math.Max(1.0, lUse));
                        double ry = ay0 + ty * Math.Min(len * 0.3, Math.Max(1.0, lUse));
                        EmitCutXYZ(sb, ref curX, ref curY, rx, ry, zCut, feedEntry, 3);
                    }
                    else
                    {
                        EmitCutZ(sb, curX, curY, zCut, feedZ, 3);
                    }
                    EmitCutXY(sb, ref curX, ref curY, ax1, ay1, feedXY, 1);
                }
            }
            else if (geom == 5)
            {
                List<ScanPoint> allRaw = main.GetLastScanPoints();
                List<ScanPoint> raw = new List<ScanPoint>();
                for (int i = 0; i < allRaw.Count; i++)
                {
                    if (selectedContourFeatureId < 0 || allRaw[i].FeatureId == selectedContourFeatureId)
                        raw.Add(allRaw[i]);
                }
                List<ScanPoint> clean = new List<ScanPoint>();
                for (int i = 0; i < raw.Count; i++)
                {
                    if (clean.Count == 0) clean.Add(raw[i]);
                    else
                    {
                        ScanPoint prev = clean[clean.Count - 1];
                        double d = Math.Sqrt((raw[i].X - prev.X) * (raw[i].X - prev.X) + (raw[i].Y - prev.Y) * (raw[i].Y - prev.Y));
                        if (d > 0.01) clean.Add(raw[i]);
                    }
                }
                lblChScanInfo.Text = "Точек из обмера: " + clean.Count;
                if (clean.Count < 2)
                {
                    sb.AppendLine("' NO SCAN CONTOUR: record >= 2 points in ScanForm");
                    lblMillStatus.Text = "Нет точек контура из «Обмера» (минимум 2 точки)";
                    return;
                }

                bool closed = chkChClosed.Checked && (clean.Count >= 3);
                for (int i = 1; i < clean.Count; i++)
                    AddPreviewSeg(clean[i - 1].X, clean[i - 1].Y, zTop, clean[i].X, clean[i].Y, zTop, 2);
                if (closed)
                    AddPreviewSeg(clean[clean.Count - 1].X, clean[clean.Count - 1].Y, zTop, clean[0].X, clean[0].Y, zTop, 2);

                List<PointF> path = ComputeOffsetContour(clean, closed, cbChScanSide.SelectedIndex, offset);
                if (closed)
                {
                    bool ccw = (cbChScanSide.SelectedIndex == 1) ? climb : !climb;
                    ExecuteClosedPolyWithStrategy(sb, path, zTop, zCut, appZ, feedXY, feedZ, feedEntry, leadSize, rampDeg, overlap, entryZ, leadType, ccw, (cbChScanSide.SelectedIndex == 1), ref curX, ref curY);
                }
                else
                {
                    EmitRapidXY(sb, ref curX, ref curY, path[0].X, path[0].Y);
                    sb.AppendLine("G00 Z" + FmtM(appZ));
                    sb.AppendLine("G01 Z" + FmtM(zCut) + " F" + FmtM(feedZ));
                    for (int i = 1; i < path.Count; i++) EmitCutXY(sb, ref curX, ref curY, path[i].X, path[i].Y, feedXY, 1);
                }
            }

            else if (geom == 6)
            {
                // Multi-chamfer for USER-CHECKED elements from CMM (holes, rectangles, pockets, contours)
                List<MeasuredFeature> allF = main.GetLastFeatures();
                List<int> wantedIds = new List<int>();
                if (clbCmmTargets != null)
                {
                    for (int i = 0; i < cmmTargetIds.Count && i < clbCmmTargets.Items.Count; i++)
                    {
                        if (clbCmmTargets.GetItemChecked(i)) wantedIds.Add(cmmTargetIds[i]);
                    }
                }
                int doneCount = 0;
                for (int fi = 0; fi < allF.Count; fi++)
                {
                    MeasuredFeature hf = allF[fi];
                    if (!hf.Valid || !wantedIds.Contains(hf.Id)) continue;
                    double hzTop = hf.ZTop;
                    double hzCut = hzTop - (zTop - zCut);
                    double hzApp = hzTop + Math.Max(0.5, appZ - zTop);
                    double localSafeZ = Math.Max(safeZ, hzTop + Math.Max(1.0, safeZ - zTop));

                    if (hf.Kind == 0)
                    {
                        double rPart = hf.Diameter * 0.5;
                        double rPath = hf.IsInternal ? (rPart - offset) : (rPart + offset);
                        if (rPath <= 0.1) continue;
                        doneCount++;
                        EmitPartCirclePreview(hf.CenterX, hf.CenterY, rPart, 48, hzTop);
                        sb.AppendLine("' CIRCLE #" + hf.Id + " D=" + FmtM(hf.Diameter));
                        EmitRapidZ(sb, curX, curY, localSafeZ);

                        if (hf.IsInternal)
                        {
                            // Visible 3D lead-in from hole CENTER -> edge -> cut -> center -> retract
                            EmitRapidXY(sb, ref curX, ref curY, hf.CenterX, hf.CenterY);
                            EmitRapidZ(sb, curX, curY, hzApp);
                            EmitCutZ(sb, curX, curY, hzCut, feedZ, 3);
                            EmitCutXY(sb, ref curX, ref curY, hf.CenterX + rPath, hf.CenterY, feedEntry, 3);
                            double sweepSign = climb ? 1.0 : -1.0;
                            EmitArcSegments(sb, ref curX, ref curY, hf.CenterX, hf.CenterY, rPath, 0.0, sweepSign * 2.0 * Math.PI, hzCut, hzCut, feedXY, 48, 1, useG02);
                            EmitCutXY(sb, ref curX, ref curY, hf.CenterX, hf.CenterY, feedEntry, 3);
                        }
                        else
                        {
                            double startX = hf.CenterX + rPath + Math.Max(1.0, leadSize);
                            EmitRapidXY(sb, ref curX, ref curY, startX, hf.CenterY);
                            EmitRapidZ(sb, curX, curY, hzApp);
                            EmitCutZ(sb, curX, curY, hzCut, feedZ, 3);
                            EmitCutXY(sb, ref curX, ref curY, hf.CenterX + rPath, hf.CenterY, feedEntry, 3);
                            double sweepSign = climb ? -1.0 : 1.0;
                            EmitArcSegments(sb, ref curX, ref curY, hf.CenterX, hf.CenterY, rPath, 0.0, sweepSign * 2.0 * Math.PI, hzCut, hzCut, feedXY, 48, 1, useG02);
                            EmitCutXY(sb, ref curX, ref curY, startX, hf.CenterY, feedEntry, 3);
                        }
                        EmitRapidZ(sb, curX, curY, safeZ);
                    }
                    else if (hf.Kind == 1)
                    {
                        double x0 = hf.MinX, x1 = hf.MaxX, y0 = hf.MinY, y1 = hf.MaxY;
                        AddPreviewSeg(x0, y0, hzTop, x1, y0, hzTop, 2);
                        AddPreviewSeg(x1, y0, hzTop, x1, y1, hzTop, 2);
                        AddPreviewSeg(x1, y1, hzTop, x0, y1, hzTop, 2);
                        AddPreviewSeg(x0, y1, hzTop, x0, y0, hzTop, 2);
                        double rx0 = hf.IsInternal ? (x0 + offset) : (x0 - offset);
                        double rx1 = hf.IsInternal ? (x1 - offset) : (x1 + offset);
                        double ry0 = hf.IsInternal ? (y0 + offset) : (y0 - offset);
                        double ry1 = hf.IsInternal ? (y1 - offset) : (y1 + offset);
                        if (rx1 <= rx0 + 0.1 || ry1 <= ry0 + 0.1) continue;
                        doneCount++;
                        sb.AppendLine("' RECT #" + hf.Id + (hf.IsInternal ? " (POCKET)" : " (OUTER)"));
                        List<PointF> poly = new List<PointF>();
                        if (hf.IsInternal)
                        {
                            double midX = (rx0 + rx1) * 0.5;
                            poly.Add(new PointF((float)midX, (float)ry0));
                            poly.Add(new PointF((float)rx1, (float)ry0));
                            poly.Add(new PointF((float)rx1, (float)ry1));
                            poly.Add(new PointF((float)rx0, (float)ry1));
                            poly.Add(new PointF((float)rx0, (float)ry0));
                        }
                        else
                        {
                            poly.Add(new PointF((float)rx0, (float)ry0));
                            poly.Add(new PointF((float)rx1, (float)ry0));
                            poly.Add(new PointF((float)rx1, (float)ry1));
                            poly.Add(new PointF((float)rx0, (float)ry1));
                        }
                        bool ccw = hf.IsInternal ? climb : !climb;
                        ExecuteClosedPolyWithStrategy(sb, poly, hzTop, hzCut, hzApp, feedXY, feedZ, feedEntry, leadSize, rampDeg, overlap, entryZ, leadType, ccw, hf.IsInternal, ref curX, ref curY);
                        EmitRapidZ(sb, curX, curY, localSafeZ);
                    }
                    else if (hf.Kind == 3)
                    {
                        List<ScanPoint> allPts = main.GetLastScanPoints();
                        List<ScanPoint> raw = new List<ScanPoint>();
                        for (int pi = 0; pi < allPts.Count; pi++)
                            if (allPts[pi].FeatureId == hf.Id && allPts[pi].DirTag != "Z-")
                                raw.Add(allPts[pi]);
                        if (raw.Count < 3) continue;
                        doneCount++;
                        for (int i = 1; i < raw.Count; i++)
                            AddPreviewSeg(raw[i - 1].X, raw[i - 1].Y, hzTop, raw[i].X, raw[i].Y, hzTop, 2);
                        List<PointF> path = ComputeOffsetContour(raw, true, hf.IsInternal ? 1 : 0, offset);
                        bool ccw = hf.IsInternal ? climb : !climb;
                        EmitRapidZ(sb, curX, curY, localSafeZ);
                        ExecuteClosedPolyWithStrategy(sb, path, hzTop, hzCut, hzApp, feedXY, feedZ, feedEntry, leadSize, rampDeg, overlap, entryZ, leadType, ccw, hf.IsInternal, ref curX, ref curY);
                        EmitRapidZ(sb, curX, curY, localSafeZ);
                    }
                }
                if (doneCount == 0)
                {
                    lblMillStatus.Text = "Отметьте галочками нужные элементы из КИМ!";
                    return;
                }
                lblMillStatus.Text = "Фаска 45° из КИМ: элементов " + doneCount;
                return;
            }

            lblMillStatus.Text = "Фаска 45° готова (NcStudio G-код проверен)";
        }

        private List<PointF> ComputeOffsetContour(List<ScanPoint> pts, bool closed, int sideIdx, double offset)
        {
            List<PointF> res = new List<PointF>();
            if (sideIdx == 2 || offset < 1e-6)
            {
                for (int i = 0; i < pts.Count; i++) res.Add(new PointF((float)pts[i].X, (float)pts[i].Y));
                return res;
            }

            double area2 = 0.0;
            if (closed)
            {
                for (int i = 0; i < pts.Count; i++)
                {
                    ScanPoint a = pts[i], b = pts[(i + 1) % pts.Count];
                    area2 += (a.X * b.Y - b.X * a.Y);
                }
            }
            double ccwSign = (closed && area2 < 0) ? -1.0 : 1.0;
            double sideSign = (sideIdx == 0) ? 1.0 : -1.0;
            double s = ccwSign * sideSign;

            int n = pts.Count;
            for (int i = 0; i < n; i++)
            {
                if (!closed && (i == 0 || i == n - 1))
                {
                    int i0 = (i == 0) ? 0 : n - 2;
                    int i1 = (i == 0) ? 1 : n - 1;
                    double dx = pts[i1].X - pts[i0].X, dy = pts[i1].Y - pts[i0].Y;
                    double L = Math.Max(1e-6, Math.Sqrt(dx * dx + dy * dy));
                    double nx = (dy / L) * s, ny = (-dx / L) * s;
                    res.Add(new PointF((float)(pts[i].X + nx * offset), (float)(pts[i].Y + ny * offset)));
                    continue;
                }

                ScanPoint prev = pts[(i - 1 + n) % n];
                ScanPoint curr = pts[i];
                ScanPoint next = pts[(i + 1) % n];

                double dx1 = curr.X - prev.X, dy1 = curr.Y - prev.Y;
                double L1 = Math.Max(1e-6, Math.Sqrt(dx1 * dx1 + dy1 * dy1));
                double n1x = (dy1 / L1) * s, n1y = (-dx1 / L1) * s;

                double dx2 = next.X - curr.X, dy2 = next.Y - curr.Y;
                double L2 = Math.Max(1e-6, Math.Sqrt(dx2 * dx2 + dy2 * dy2));
                double n2x = (dy2 / L2) * s, n2y = (-dx2 / L2) * s;

                double bx = n1x + n2x, by = n1y + n2y;
                double denom = 1.0 + (n1x * n2x + n1y * n2y);
                double ox, oy;
                if (denom < 0.25)
                {
                    double bLen = Math.Max(1e-6, Math.Sqrt(bx * bx + by * by));
                    ox = (bx / bLen) * offset * 2.0;
                    oy = (by / bLen) * offset * 2.0;
                }
                else
                {
                    ox = (bx / denom) * offset;
                    oy = (by / denom) * offset;
                }
                res.Add(new PointF((float)(curr.X + ox), (float)(curr.Y + oy)));
            }
            return res;
        }

        private void GenerateFaceMill(StringBuilder sb, double baseX, double baseY, double zTop, double feedXY, double feedZ, double feedEntry, double rampDeg, double safeZ, double appZ)
        {
            double wx = Math.Max(1.0, ParseM(tbFaceX, 100.0));
            double wy = Math.Max(1.0, ParseM(tbFaceY, 60.0));
            double toolD = Math.Max(1.0, ParseM(tbFaceToolD, 20.0));
            lastCutToolD = toolD;
            double stepPct = Math.Max(10.0, Math.Min(95.0, ParseM(tbFaceStepPct, 65.0)));
            double totalZ = Math.Max(0.05, ParseM(tbFaceTotalZ, 1.0));
            double passZ = Math.Max(0.05, ParseM(tbFacePassZ, 0.5));
            double overX = Math.Max(0.0, ParseM(tbFaceOver, 0.0));
            double overY = Math.Max(0.0, ParseM(tbFaceOverY, 0.0));

            bool centerOrigin = (cbFaceOrigin.SelectedIndex == 0);
            double x0 = centerOrigin ? (baseX - wx * 0.5) : baseX;
            double x1 = centerOrigin ? (baseX + wx * 0.5) : (baseX + wx);
            double y0 = centerOrigin ? (baseY - wy * 0.5) : baseY;
            double y1 = centerOrigin ? (baseY + wy * 0.5) : (baseY + wy);

            AddPreviewSeg(x0, y0, zTop, x1, y0, zTop, 2);
            AddPreviewSeg(x1, y0, zTop, x1, y1, zTop, 2);
            AddPreviewSeg(x1, y1, zTop, x0, y1, zTop, 2);
            AddPreviewSeg(x0, y1, zTop, x0, y0, zTop, 2);
            lastStockKind = 1; lastStockX0 = x0; lastStockY0 = y0; lastStockX1 = x1; lastStockY1 = y1;
            lastCutDepth = Math.Max(lastCutDepth, totalZ);

            double stepY = Math.Max(0.5, toolD * stepPct / 100.0);
            int zPasses = Math.Max(1, (int)Math.Ceiling(totalZ / passZ - 1e-6));
            double dz = totalZ / zPasses;

            // Honest tool-radius aware bounds: overX=0, overY=0 keeps tool edge STRICTLY inside x0..x1 / y0..y1!
            double rTool = toolD * 0.5;
            double sxLeft = x0 + rTool - overX;
            double sxRight = x1 - rTool + overX;
            if (sxLeft > sxRight) { double mx = (x0 + x1) * 0.5; sxLeft = mx; sxRight = mx; }

            double syStart = y0 + rTool - overY;
            double syEnd = y1 - rTool + overY;
            List<double> ys = new List<double>();
            if (syStart >= syEnd - 1e-4)
            {
                ys.Add((y0 + y1) * 0.5);
            }
            else
            {
                double yCur = syStart;
                while (yCur < syEnd - 1e-4)
                {
                    ys.Add(yCur);
                    yCur += stepY;
                }
                ys.Add(syEnd);
            }

            double curX = baseX, curY = baseY;
            int entryZ = cbEntryZ.SelectedIndex; // 0=plunge, 1=ramp, 2=helix
            int leadType = cbLeadType.SelectedIndex; // 0=arc, 1=line, 2=none
            double leadSize = Math.Max(0.5, ParseM(tbLeadSize, 5.0));
            bool useG02 = (chkUseG02G03 != null && chkUseG02G03.Checked);

            sb.AppendLine("' FACE MILL " + FmtM(wx) + "x" + FmtM(wy) + " D=" + FmtM(toolD) + " OVERX=" + FmtM(overX) + " OVERY=" + FmtM(overY) + " ENTRY=" + entryZ + " LEAD=" + leadType);
            for (int p = 1; p <= zPasses; p++)
            {
                double curZ = zTop - dz * p;
                sb.AppendLine("' Z PASS " + p + " Z=" + FmtM(curZ));
                trackZ = safeZ;

                if (leadType == 0)
                {
                    if (entryZ == 2 && (sxRight - sxLeft) >= 1.0)
                    {
                        double rHelix = Math.Min(rTool * 0.4, Math.Max(0.5, (sxRight - sxLeft) * 0.25));
                        double hCx = Math.Min(sxRight - rHelix, sxLeft + rHelix);
                        EmitRapidXY(sb, ref curX, ref curY, hCx + rHelix, ys[0]);
                        EmitRapidZ(sb, curX, curY, appZ);
                        EmitArcSegments(sb, ref curX, ref curY, hCx, ys[0], rHelix, 0.0, 2.0 * Math.PI, appZ, curZ, feedEntry, 36, 3, useG02);
                        EmitCutXY(sb, ref curX, ref curY, sxLeft, ys[0], feedEntry, 3);
                    }
                    else
                    {
                        // Tangent 90-degree lead-in arc entering (sxLeft, ys[0]) moving +X
                        double maxInR = Math.Max(0.5, Math.Min(rTool + overX, rTool + overY));
                        double rIn = Math.Min(leadSize, maxInR);
                        double inCx = sxLeft;
                        double inCy = ys[0] - rIn;
                        double inSx = sxLeft - rIn;
                        double inSy = ys[0] - rIn;
                        EmitRapidXY(sb, ref curX, ref curY, inSx, inSy);
                        EmitRapidZ(sb, curX, curY, appZ);
                        if (entryZ == 1 && (sxRight - sxLeft) >= 2.0)
                        {
                            double zMid = (appZ + curZ) * 0.5;
                            EmitArcSegments(sb, ref curX, ref curY, inCx, inCy, rIn, Math.PI, -Math.PI * 0.5, appZ, zMid, feedEntry, 12, 3, useG02);
                            double xRow0End = sxRight;
                            if (ys.Count > 1)
                            {
                                double rNext = Math.Abs(ys[1] - ys[0]) * 0.5;
                                double shiftNext = Math.Max(0.0, rNext - overX);
                                if (sxRight - shiftNext >= sxLeft + 0.5) xRow0End = sxRight - shiftNext;
                            }
                            double maxRamp = Math.Max(0.0, xRow0End - sxLeft);
                            if (maxRamp >= 0.5)
                            {
                                double rampLen = Math.Min(maxRamp, Math.Max(1.0, (zMid - curZ) / Math.Tan(Math.Max(0.5, rampDeg) * Math.PI / 180.0)));
                                EmitCutXYZ(sb, ref curX, ref curY, sxLeft + rampLen, ys[0], curZ, feedEntry, 3);
                                EmitCutXY(sb, ref curX, ref curY, sxLeft, ys[0], feedXY, 1);
                            }
                            else
                            {
                                EmitCutZ(sb, curX, curY, curZ, feedZ, 3);
                            }
                        }
                        else
                        {
                            EmitCutZ(sb, curX, curY, curZ, feedZ, 3);
                            EmitArcSegments(sb, ref curX, ref curY, inCx, inCy, rIn, Math.PI, -Math.PI * 0.5, curZ, curZ, feedEntry, 12, 3, useG02);
                        }
                    }
                }
                else if (leadType == 1)
                {
                    if (entryZ == 2 && (sxRight - sxLeft) >= 1.0)
                    {
                        double rHelix = Math.Min(rTool * 0.4, Math.Max(0.5, (sxRight - sxLeft) * 0.25));
                        double hCx = Math.Min(sxRight - rHelix, sxLeft + rHelix);
                        EmitRapidXY(sb, ref curX, ref curY, hCx + rHelix, ys[0]);
                        EmitRapidZ(sb, curX, curY, appZ);
                        EmitArcSegments(sb, ref curX, ref curY, hCx, ys[0], rHelix, 0.0, 2.0 * Math.PI, appZ, curZ, feedEntry, 36, 3, useG02);
                        EmitCutXY(sb, ref curX, ref curY, sxLeft, ys[0], feedEntry, 3);
                    }
                    else
                    {
                        EmitRapidXY(sb, ref curX, ref curY, sxLeft - leadSize, ys[0]);
                        EmitRapidZ(sb, curX, curY, appZ);
                        if (entryZ == 1 && (sxRight - sxLeft) >= 2.0)
                        {
                            EmitCutZ(sb, curX, curY, appZ, feedZ, 3);
                            EmitCutXYZ(sb, ref curX, ref curY, sxLeft, ys[0], curZ, feedEntry, 3);
                        }
                        else
                        {
                            EmitCutZ(sb, curX, curY, curZ, feedZ, 3);
                            EmitCutXY(sb, ref curX, ref curY, sxLeft, ys[0], feedEntry, 3);
                        }
                    }
                }
                else
                {
                    EmitRapidXY(sb, ref curX, ref curY, sxLeft, ys[0]);
                    EmitRapidZ(sb, curX, curY, appZ);
                    if (entryZ == 1 && (sxRight - sxLeft) >= 2.0)
                    {
                        double rampLen = Math.Min(sxRight - sxLeft, Math.Max(2.0, (appZ - curZ) / Math.Tan(Math.Max(0.5, rampDeg) * Math.PI / 180.0)));
                        double xRampEnd = sxLeft + rampLen;
                        EmitCutXYZ(sb, ref curX, ref curY, xRampEnd, ys[0], curZ, feedEntry, 3);
                        if (overX < toolD && rampLen > 0.1)
                            EmitCutXY(sb, ref curX, ref curY, sxLeft, ys[0], feedXY, 1);
                    }
                    else if (entryZ == 2 && (sxRight - sxLeft) >= 1.0)
                    {
                        double rHelix = Math.Min(rTool * 0.4, Math.Max(0.5, (sxRight - sxLeft) * 0.25));
                        double hCx = Math.Min(sxRight - rHelix, sxLeft + rHelix);
                        double hCy = ys[0];
                        EmitRapidXY(sb, ref curX, ref curY, hCx + rHelix, hCy);
                        EmitArcSegments(sb, ref curX, ref curY, hCx, hCy, rHelix, 0.0, 2.0 * Math.PI, appZ, curZ, feedEntry, 36, 3, useG02);
                        EmitCutXY(sb, ref curX, ref curY, sxLeft, ys[0], feedEntry, 3);
                    }
                    else
                    {
                        EmitCutZ(sb, curX, curY, curZ, feedZ, 3);
                    }
                }

                for (int i = 0; i < ys.Count; i++)
                {
                    double yPos = ys[i];
                    if (i > 0)
                    {
                        double rTurn = Math.Abs(yPos - ys[i - 1]) * 0.5;
                        double shiftTurn = Math.Max(0.0, rTurn - overX);
                        if (leadType == 0 && rTurn > 0.05 && shiftTurn <= (sxRight - sxLeft) * 0.5)
                        {
                            double midY = (ys[i - 1] + yPos) * 0.5;
                            bool onRight = ((i - 1) % 2 == 0);
                            double sA = (yPos >= ys[i - 1]) ? -Math.PI * 0.5 : Math.PI * 0.5;
                            double sw = onRight
                                ? ((yPos >= ys[i - 1]) ? Math.PI : -Math.PI)
                                : ((yPos >= ys[i - 1]) ? -Math.PI : Math.PI);
                            EmitArcSegments(sb, ref curX, ref curY, curX, midY, rTurn, sA, sw, curZ, curZ, feedXY, 16, 1, useG02);
                        }
                        else
                        {
                            EmitCutXY(sb, ref curX, ref curY, curX, yPos, feedXY, 1);
                        }
                    }
                    double targetX = (i % 2 == 0) ? sxRight : sxLeft;
                    if (leadType == 0 && i < ys.Count - 1)
                    {
                        double rNextTurn = Math.Abs(ys[i + 1] - yPos) * 0.5;
                        double shiftNext = Math.Max(0.0, rNextTurn - overX);
                        if (shiftNext <= (sxRight - sxLeft) * 0.5)
                            targetX = (i % 2 == 0) ? (sxRight - shiftNext) : (sxLeft + shiftNext);
                    }
                    EmitCutXY(sb, ref curX, ref curY, targetX, yPos, feedXY, 1);
                }

                // Tangent 90-degree lead-out arc after the last row
                if (leadType == 0)
                {
                    bool endedRight = ((ys.Count - 1) % 2 == 0);
                    double dirX = endedRight ? 1.0 : -1.0;
                    double maxOutR = Math.Max(0.5, Math.Min(rTool + overX, rTool + overY));
                    double rOut = Math.Min(leadSize, maxOutR);
                    double outCx = curX;
                    double outCy = curY + rOut;
                    double outStartA = -Math.PI * 0.5;
                    double outSweep = (dirX > 0) ? (Math.PI * 0.5) : (-Math.PI * 0.5);
                    EmitArcSegments(sb, ref curX, ref curY, outCx, outCy, rOut, outStartA, outSweep, curZ, curZ, feedEntry, 12, 3, useG02);
                }
                else if (leadType == 1)
                {
                    bool endedRight = ((ys.Count - 1) % 2 == 0);
                    double dirX = endedRight ? 1.0 : -1.0;
                    EmitCutXY(sb, ref curX, ref curY, curX + dirX * leadSize, curY, feedEntry, 3);
                }

                if (p < zPasses)
                {
                    EmitRapidZ(sb, curX, curY, safeZ);
                }
            }
            EmitRapidZ(sb, curX, curY, safeZ);
            lblMillStatus.Text = string.Format(CultureInfo.InvariantCulture,
                "Торцовка: {0} проходов по Z, {1} строк по Y", zPasses, ys.Count);
        }

        private void GenerateHelicalBore(StringBuilder sb, double baseX, double baseY, double zTop, double feedXY, double feedZ, double feedEntry, double safeZ, double appZ)
        {
            double holeD = Math.Max(1.0, ParseM(tbBoreHoleD, 20.0));
            double depth = Math.Max(0.1, ParseM(tbBoreDepth, 10.0));
            double toolD = Math.Max(0.5, ParseM(tbBoreToolD, 6.0));
            lastCutToolD = toolD;
            double pitchZ = Math.Max(0.05, ParseM(tbBorePitchZ, 0.5));
            bool spring = chkBoreSpring.Checked;
            bool climb = (cbCutDir.SelectedIndex == 0);
            bool useG02 = chkUseG02G03.Checked;

            EmitPartCirclePreview(baseX, baseY, holeD * 0.5, 64, zTop);
            lastStockKind = 2; lastStockCx = baseX; lastStockCy = baseY; lastStockR = holeD * 0.5;
            lastCutDepth = Math.Max(lastCutDepth, depth);

            if (holeD <= toolD + 0.1)
            {
                sb.AppendLine("' ERROR: Hole diameter must be larger than tool diameter");
                lblMillStatus.Text = "Ошибка: диаметр отверстия должен быть больше фрезы!";
                return;
            }

            double rPath = (holeD - toolD) * 0.5;
            int entryZ = cbEntryZ.SelectedIndex; // 0=plunge layers, 1=ramp-limited helix, 2=helix
            int leadType = cbLeadType.SelectedIndex; // 0=arc, 1=line, 2=none
            double rampDeg = Math.Max(0.5, Math.Min(45.0, ParseM(tbRampDeg, 3.0)));
            double effPitch = pitchZ;
            if (entryZ == 1)
            {
                double maxDzByRamp = 2.0 * Math.PI * rPath * Math.Tan(rampDeg * Math.PI / 180.0);
                effPitch = Math.Min(pitchZ, Math.Max(0.05, maxDzByRamp));
            }
            int turns = Math.Max(1, (int)Math.Ceiling(depth / effPitch - 1e-6));
            double dz = depth / turns;
            double sweepSign = climb ? 1.0 : -1.0;

            sb.AppendLine("' HELICAL BORE D=" + FmtM(holeD) + " TOOL=" + FmtM(toolD) + " DEPTH=" + FmtM(depth) + " ENTRY=" + entryZ + " LEAD=" + leadType);
            double curX = baseX, curY = baseY;
            trackZ = safeZ;
            if (entryZ == 0)
            {
                // Layer-by-layer plunge in center -> lead-in -> 360 cut -> lead-out
                EmitRapidXY(sb, ref curX, ref curY, baseX, baseY);
                EmitRapidZ(sb, curX, curY, appZ);
                for (int t = 1; t <= turns; t++)
                {
                    double zE = zTop - dz * t;
                    if (leadType == 2 && t == 1)
                        EmitRapidXY(sb, ref curX, ref curY, baseX + rPath, baseY);
                    EmitCutZ(sb, curX, curY, zE, feedZ, 3);
                    if (leadType == 0 && rPath > 0.3)
                    {
                        double rArc = rPath * 0.5;
                        EmitArcSegments(sb, ref curX, ref curY, baseX + rArc, baseY, rArc, Math.PI, climb ? Math.PI : -Math.PI, zE, zE, feedEntry, 18, 3, useG02);
                    }
                    else if (leadType != 2)
                    {
                        EmitCutXY(sb, ref curX, ref curY, baseX + rPath, baseY, feedEntry, 3);
                    }
                    EmitArcSegments(sb, ref curX, ref curY, baseX, baseY, rPath, 0.0, sweepSign * 2.0 * Math.PI, zE, zE, feedXY, 72, 1, useG02);
                    if (leadType != 2)
                        EmitCutXY(sb, ref curX, ref curY, baseX, baseY, feedEntry, 3);
                }
            }
            else
            {
                if (leadType == 2)
                    EmitRapidXY(sb, ref curX, ref curY, baseX + rPath, baseY);
                else
                    EmitRapidXY(sb, ref curX, ref curY, baseX, baseY);

                EmitRapidZ(sb, curX, curY, appZ);
                EmitCutZ(sb, curX, curY, zTop, feedZ, 3);

                if (leadType == 0 && rPath > 0.3)
                {
                    double rArc = rPath * 0.5;
                    EmitArcSegments(sb, ref curX, ref curY, baseX + rArc, baseY, rArc, Math.PI, climb ? Math.PI : -Math.PI, zTop, zTop, feedEntry, 18, 3, useG02);
                }
                else if (leadType != 2)
                {
                    EmitCutXY(sb, ref curX, ref curY, baseX + rPath, baseY, feedEntry, 3);
                }

                for (int t = 1; t <= turns; t++)
                {
                    double zS = zTop - dz * (t - 1);
                    double zE = zTop - dz * t;
                    EmitArcSegments(sb, ref curX, ref curY, baseX, baseY, rPath, 0.0, sweepSign * 2.0 * Math.PI, zS, zE, feedXY, 72, (t == turns ? 1 : 3), useG02);
                }
                double zBot = zTop - depth;
                if (spring)
                {
                    EmitArcSegments(sb, ref curX, ref curY, baseX, baseY, rPath, 0.0, sweepSign * 2.0 * Math.PI, zBot, zBot, feedXY, 72, 1, useG02);
                }
                if (leadType != 2)
                    EmitCutXY(sb, ref curX, ref curY, baseX, baseY, feedEntry, 3);
            }
            EmitRapidZ(sb, curX, curY, safeZ);

            lblMillStatus.Text = string.Format(CultureInfo.InvariantCulture,
                "Спираль: {0} витков (шаг {1:0.000} мм), центр X={2:0.00} Y={3:0.00}", turns, dz, baseX, baseY);
        }

        private void GenerateRectPocket(StringBuilder sb, double baseX, double baseY, double zTop, double feedXY, double feedZ, double feedEntry, double rampDeg, double safeZ, double appZ)
        {
            double wx = Math.Max(1.0, ParseM(tbPocketX, 40.0));
            double wy = Math.Max(1.0, ParseM(tbPocketY, 30.0));
            double depth = Math.Max(0.1, ParseM(tbPocketDepth, 5.0));
            double passZ = Math.Max(0.05, ParseM(tbPocketPassZ, 1.0));
            double toolD = Math.Max(0.5, ParseM(tbPocketToolD, 6.0));
            lastCutToolD = toolD;
            double stepPct = Math.Max(10.0, Math.Min(95.0, ParseM(tbPocketStepPct, 60.0)));
            bool finishWall = (chkPocketFinish != null && chkPocketFinish.Checked);
            bool climb = (cbCutDir.SelectedIndex == 0);
            int entryZ = cbEntryZ.SelectedIndex;
            int leadType = cbLeadType.SelectedIndex; // 0=arc, 1=line, 2=none
            double leadSize = Math.Max(0.4, ParseM(tbLeadSize, 5.0));
            bool useG02 = (chkUseG02G03 != null && chkUseG02G03.Checked);
            double rTool = toolD * 0.5;
            double fin = finishWall ? 0.15 : 0.0;

            bool centerOrigin = (cbPocketOrigin.SelectedIndex == 0);
            double x0 = centerOrigin ? (baseX - wx * 0.5) : baseX;
            double x1 = centerOrigin ? (baseX + wx * 0.5) : (baseX + wx);
            double y0 = centerOrigin ? (baseY - wy * 0.5) : baseY;
            double y1 = centerOrigin ? (baseY + wy * 0.5) : (baseY + wy);
            double cx = (x0 + x1) * 0.5;
            double cy = (y0 + y1) * 0.5;

            AddPreviewSeg(x0, y0, zTop, x1, y0, zTop, 2);
            AddPreviewSeg(x1, y0, zTop, x1, y1, zTop, 2);
            AddPreviewSeg(x1, y1, zTop, x0, y1, zTop, 2);
            AddPreviewSeg(x0, y1, zTop, x0, y0, zTop, 2);
            lastStockKind = 1; lastStockX0 = x0; lastStockY0 = y0; lastStockX1 = x1; lastStockY1 = y1;
            lastCutDepth = Math.Max(lastCutDepth, depth);

            if (wx <= toolD + 0.2 + fin * 2.0 || wy <= toolD + 0.2 + fin * 2.0)
            {
                sb.AppendLine("' ERROR: Pocket too small for tool diameter + finish stock");
                lblMillStatus.Text = "Ошибка: карман слишком мал для выбранной фрезы!";
                return;
            }

            double stepXY = Math.Max(0.2, toolD * (stepPct / 100.0));
            double fx0 = x0 + rTool, fx1 = x1 - rTool, fy0 = y0 + rTool, fy1 = y1 - rTool;
            double rx0 = fx0 + fin, rx1 = fx1 - fin, ry0 = fy0 + fin, ry1 = fy1 - fin;
            double maxHalfX = (rx1 - rx0) * 0.5;
            double maxHalfY = (ry1 - ry0) * 0.5;
            int rings = Math.Max(1, (int)Math.Ceiling(Math.Max(maxHalfX, maxHalfY) / stepXY - 1e-6));
            int zPasses = Math.Max(1, (int)Math.Ceiling(depth / passZ - 1e-6));
            double dz = depth / zPasses;

            sb.AppendLine("' RECT POCKET " + FmtM(wx) + "x" + FmtM(wy) + " DEPTH=" + FmtM(depth) + " TOOL=" + FmtM(toolD) + " STEP=" + FmtM(stepXY));
            double curX = cx, curY = cy;
            trackZ = safeZ;

            for (int p = 1; p <= zPasses; p++)
            {
                double curZ = zTop - dz * p;
                sb.AppendLine("' POCKET Z PASS " + p + " Z=" + FmtM(curZ));
                EmitRapidZ(sb, curX, curY, safeZ);
                EmitRapidXY(sb, ref curX, ref curY, cx, cy);
                EmitRapidZ(sb, curX, curY, appZ);

                if (entryZ == 2 && Math.Min(maxHalfX, maxHalfY) >= 0.8)
                {
                    double rHelix = Math.Min(rTool * 0.5, Math.Min(maxHalfX, maxHalfY) * 0.45);
                    EmitRapidXY(sb, ref curX, ref curY, cx + rHelix, cy);
                    EmitArcSegments(sb, ref curX, ref curY, cx, cy, rHelix, 0.0, climb ? 2.0 * Math.PI : -2.0 * Math.PI, appZ, curZ, feedEntry, 36, 3, useG02);
                    EmitCutXY(sb, ref curX, ref curY, cx, cy, feedXY, 1);
                }
                else if (entryZ == 1 && maxHalfX >= 1.0)
                {
                    double rampHalf = Math.Min(maxHalfX, Math.Max(1.0, (appZ - curZ) / Math.Tan(Math.Max(0.5, rampDeg) * Math.PI / 180.0) * 0.5));
                    EmitCutXYZ(sb, ref curX, ref curY, cx + rampHalf, cy, (appZ + curZ) * 0.5, feedEntry, 3);
                    EmitCutXYZ(sb, ref curX, ref curY, cx - rampHalf, cy, curZ, feedEntry, 3);
                    EmitCutXY(sb, ref curX, ref curY, cx, cy, feedXY, 1);
                }
                else
                {
                    EmitCutZ(sb, curX, curY, curZ, feedZ, 3);
                }

                // Concentric rectangular rings from center outward
                for (int r = 1; r <= rings; r++)
                {
                    double t = (double)r / rings;
                    double hx = Math.Min(maxHalfX, t * maxHalfX);
                    double hy = Math.Min(maxHalfY, t * maxHalfY);
                    double lx0 = cx - hx, lx1 = cx + hx, ly0 = cy - hy, ly1 = cy + hy;
                    if (climb)
                    {
                        // CCW (Climb milling inside pocket)
                        EmitCutXY(sb, ref curX, ref curY, lx1, ly0, feedXY, 1);
                        EmitCutXY(sb, ref curX, ref curY, lx1, ly1, feedXY, 1);
                        EmitCutXY(sb, ref curX, ref curY, lx0, ly1, feedXY, 1);
                        EmitCutXY(sb, ref curX, ref curY, lx0, ly0, feedXY, 1);
                        EmitCutXY(sb, ref curX, ref curY, lx1, ly0, feedXY, 1);
                    }
                    else
                    {
                        // CW (Conventional inside pocket)
                        EmitCutXY(sb, ref curX, ref curY, lx0, ly1, feedXY, 1);
                        EmitCutXY(sb, ref curX, ref curY, lx1, ly1, feedXY, 1);
                        EmitCutXY(sb, ref curX, ref curY, lx1, ly0, feedXY, 1);
                        EmitCutXY(sb, ref curX, ref curY, lx0, ly0, feedXY, 1);
                        EmitCutXY(sb, ref curX, ref curY, lx0, ly1, feedXY, 1);
                    }
                }

                if (finishWall)
                {
                    double midX = (fx0 + fx1) * 0.5;
                    double rLead = Math.Min(leadSize, Math.Max(0.4, Math.Min((fx1 - fx0) * 0.25, (fy1 - fy0) * 0.25)));
                    if (leadType == 0)
                    {
                        double dirX = climb ? 1.0 : -1.0;
                        double inCx = midX;
                        double inCy = fy0 + rLead;
                        double inSx = midX - dirX * rLead;
                        double inSy = fy0 + rLead;
                        double sA = Math.Atan2(inSy - inCy, inSx - inCx);
                        double eA = Math.Atan2(fy0 - inCy, midX - inCx);
                        double sw = eA - sA;
                        while (sw > Math.PI) sw -= 2.0 * Math.PI;
                        while (sw < -Math.PI) sw += 2.0 * Math.PI;
                        EmitCutXY(sb, ref curX, ref curY, inSx, inSy, feedEntry, 3);
                        EmitArcSegments(sb, ref curX, ref curY, inCx, inCy, rLead, sA, sw, curZ, curZ, feedEntry, 12, 3, useG02);
                    }
                    else if (leadType == 1)
                    {
                        EmitCutXY(sb, ref curX, ref curY, midX, fy0 + rLead, feedEntry, 3);
                        EmitCutXY(sb, ref curX, ref curY, midX, fy0, feedEntry, 3);
                    }
                    else
                    {
                        EmitCutXY(sb, ref curX, ref curY, midX, fy0, feedEntry, 1);
                    }

                    if (climb)
                    {
                        EmitCutXY(sb, ref curX, ref curY, fx1, fy0, feedXY, 1);
                        EmitCutXY(sb, ref curX, ref curY, fx1, fy1, feedXY, 1);
                        EmitCutXY(sb, ref curX, ref curY, fx0, fy1, feedXY, 1);
                        EmitCutXY(sb, ref curX, ref curY, fx0, fy0, feedXY, 1);
                        EmitCutXY(sb, ref curX, ref curY, midX, fy0, feedXY, 1);
                    }
                    else
                    {
                        EmitCutXY(sb, ref curX, ref curY, fx0, fy0, feedXY, 1);
                        EmitCutXY(sb, ref curX, ref curY, fx0, fy1, feedXY, 1);
                        EmitCutXY(sb, ref curX, ref curY, fx1, fy1, feedXY, 1);
                        EmitCutXY(sb, ref curX, ref curY, fx1, fy0, feedXY, 1);
                        EmitCutXY(sb, ref curX, ref curY, midX, fy0, feedXY, 1);
                    }

                    if (leadType == 0)
                    {
                        double dirX = climb ? 1.0 : -1.0;
                        double outCx = midX;
                        double outCy = fy0 + rLead;
                        double outEx = midX + dirX * rLead;
                        double outEy = fy0 + rLead;
                        double sA = Math.Atan2(fy0 - outCy, midX - outCx);
                        double eA = Math.Atan2(outEy - outCy, outEx - outCx);
                        double sw = eA - sA;
                        while (sw > Math.PI) sw -= 2.0 * Math.PI;
                        while (sw < -Math.PI) sw += 2.0 * Math.PI;
                        EmitArcSegments(sb, ref curX, ref curY, outCx, outCy, rLead, sA, sw, curZ, curZ, feedEntry, 12, 3, useG02);
                    }
                    else if (leadType == 1)
                    {
                        EmitCutXY(sb, ref curX, ref curY, midX, fy0 + rLead, feedEntry, 3);
                    }
                }
            }
            EmitRapidZ(sb, curX, curY, safeZ);
            lblMillStatus.Text = string.Format(CultureInfo.InvariantCulture,
                "Карман {0:0.#}×{1:0.#}: {2} слоёв Z, {3} колец{4}", wx, wy, zPasses, rings, finishWall ? " + чистовой" : "");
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
                // Live probing mode: show ONLY actual touched points (no stale preset square/circle!)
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
                        float sx = (float)(pox + pt.X * pScale);
                        float sy = (float)(poy - pt.Y * pScale);
                        g.FillEllipse(bPt, sx - 5, sy - 5, 10, 10);
                        g.DrawEllipse(Pens.White, sx - 5, sy - 5, 10, 10);
                        g.DrawString(string.Format(CultureInfo.InvariantCulture, "{0} ({1:0.0}, {2:0.0})", pt.DirTag, pt.X, pt.Y),
                            fPt, Brushes.WhiteSmoke, sx + 8, sy - 7);
                    }
                    g.DrawString("Замер щупом: снято точек: " + millProbePoints.Count, fPt, Brushes.LightGreen, 8, H - 18);
                }
                return;
            }

            if (previewSegs.Count == 0)
            {
                using (Font f = new Font("Segoe UI", 9F))
                    g.DrawString("Нет траектории для отображения", f, Brushes.SlateGray, 16, 16);
                return;
            }

            double baseX = (tbBaseX != null) ? ParseM(tbBaseX, 0.0) : 0.0;
            double baseY = (tbBaseY != null) ? ParseM(tbBaseY, 0.0) : 0.0;
            double zTop = (tbBaseZ != null) ? ParseM(tbBaseZ, 0.0) : 0.0;
            double partThick = Math.Max(0.1, (tbPartThick != null) ? ParseM(tbPartThick, 10.0) : 10.0);
            string hudText = string.Format(CultureInfo.InvariantCulture,
                "База: X={0:0.##} Y={1:0.##} Zверх={2:0.##}  H={3:0.#}", baseX, baseY, zTop, partThick);
            if (activeRotActive)
                hudText += string.Format(CultureInfo.InvariantCulture, "  ∠={0:0.00}°", activeRotDeg);
            if (lastCoveragePct >= 0.0)
                hudText += string.Format(CultureInfo.InvariantCulture, "  Покрытие: {0:0.0}% | Недорез: {1:0.0}%", lastCoveragePct, lastRestPct);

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
                // Include G54 (0,0,0) and stock bottom in 3D bounds
                if (0 < bMinX) bMinX = 0; if (0 > bMaxX) bMaxX = 0;
                if (0 < bMinY) bMinY = 0; if (0 > bMaxY) bMaxY = 0;
                if (0 < bMinZ) bMinZ = 0; if (0 > bMaxZ) bMaxZ = 0;
                double zBotStock = zTop - partThick;
                if (lastStockKind != 0 && zBotStock < bMinZ) bMinZ = zBotStock;

                double mCx = (bMinX + bMaxX) * 0.5, mCy = (bMinY + bMaxY) * 0.5, mCz = (bMinZ + bMaxZ) * 0.5;
                double maxD = Math.Max(Math.Max(10.0, bMaxX - bMinX), Math.Max(bMaxY - bMinY, (bMaxZ - bMinZ) * 2.0));
                double mScale = (Math.Min(W - 60, H - 64) / (maxD * 1.25)) * millZoom;
                double mOx = W * 0.5 + millPanX;
                double mOy = H * 0.5 + millPanY;
                double cyaw = Math.Cos(millYaw), syaw = Math.Sin(millYaw), cp = Math.Cos(millPitch), sp = Math.Sin(millPitch);

                // Helper projection lambda for 3D
                Func<double, double, double, PointF> proj3 = delegate(double px, double py, double pz) {
                    double dx = px - mCx, dy = py - mCy, dz = (pz - mCz) * 1.5;
                    double rx = dx * cyaw - dy * syaw, ry = dx * syaw + dy * cyaw, rz = dz * cp + ry * sp;
                    return new PointF((float)(mOx + rx * mScale), (float)(mOy - rz * mScale));
                };

                // Rest / Coverage heatmap overlay on top stock plane (z = zTop)
                if (chkShowRest != null && chkShowRest.Checked && restBitmap != null)
                {
                    double tlx, tly, trx, try_, blx, bly;
                    RotateXY(restWorldX0, restWorldY1, out tlx, out tly);
                    RotateXY(restWorldX1, restWorldY1, out trx, out try_);
                    RotateXY(restWorldX0, restWorldY0, out blx, out bly);
                    PointF[] destPts3 = new PointF[] {
                        proj3(tlx, tly, zTop),
                        proj3(trx, try_, zTop),
                        proj3(blx, bly, zTop)
                    };
                    g.DrawImage(restBitmap, destPts3);
                }

                // 3D wireframe stock volume (from zTop to zTop - partThick)
                if (lastStockKind == 1)
                {
                    using (Pen stPen = new Pen(Color.FromArgb(120, 95, 165, 255), 1.2F))
                    {
                        stPen.DashStyle = DashStyle.Dot;
                        double[,] corners = new double[,] {
                            { lastStockX0, lastStockY0 },
                            { lastStockX1, lastStockY0 },
                            { lastStockX1, lastStockY1 },
                            { lastStockX0, lastStockY1 }
                        };
                        PointF[] botPts = new PointF[4];
                        PointF[] topPts = new PointF[4];
                        for (int ci = 0; ci < 4; ci++)
                        {
                            double rcx, rcy;
                            RotateXY(corners[ci, 0], corners[ci, 1], out rcx, out rcy);
                            topPts[ci] = proj3(rcx, rcy, zTop);
                            botPts[ci] = proj3(rcx, rcy, zBotStock);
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
                        int segs = 36;
                        PointF prevB = new PointF();
                        for (int si = 0; si <= segs; si++)
                        {
                            double a = (2.0 * Math.PI * si) / segs;
                            double rcx, rcy;
                            RotateXY(lastStockCx + lastStockR * Math.Cos(a), lastStockCy + lastStockR * Math.Sin(a), out rcx, out rcy);
                            PointF curB = proj3(rcx, rcy, zBotStock);
                            if (si > 0) g.DrawLine(stPen, prevB, curB);
                            if (si < segs && (si % (segs / 4) == 0))
                                g.DrawLine(stPen, proj3(rcx, rcy, zTop), curB);
                            prevB = curB;
                        }
                    }
                }

                using (Pen partPen = new Pen(Color.FromArgb(95, 165, 255), 1.8F))
                using (Pen rapidPen = new Pen(Color.FromArgb(135, 145, 165), 1.1F))
                using (Pen leadPen = new Pen(Color.FromArgb(255, 200, 75), 1.8F))
                using (Pen cutPen = new Pen(Color.FromArgb(80, 240, 180), 2.1F))
                {
                    rapidPen.DashStyle = DashStyle.Dash;
                    for (int pass = 0; pass < 4; pass++)
                    {
                        int wantKind = (pass == 0) ? 2 : (pass == 1 ? 0 : (pass == 2 ? 3 : 1));
                        Pen pn = (wantKind == 2) ? partPen : (wantKind == 0 ? rapidPen : (wantKind == 3 ? leadPen : cutPen));
                        for (int i = 0; i < previewSegs.Count; i++)
                        {
                            ToolpathSeg s = previewSegs[i];
                            if (s.Kind != wantKind) continue;
                            double x1 = s.X1 - mCx, y1 = s.Y1 - mCy, z1 = (s.Z1 - mCz) * 1.5;
                            double x2 = s.X2 - mCx, y2 = s.Y2 - mCy, z2 = (s.Z2 - mCz) * 1.5;
                            double rx1 = x1 * cyaw - y1 * syaw, ry1 = x1 * syaw + y1 * cyaw, rz1 = z1 * cp + ry1 * sp;
                            double rx2 = x2 * cyaw - y2 * syaw, ry2 = x2 * syaw + y2 * cyaw, rz2 = z2 * cp + ry2 * sp;
                            g.DrawLine(pn, (float)(mOx + rx1 * mScale), (float)(mOy - rz1 * mScale),
                                           (float)(mOx + rx2 * mScale), (float)(mOy - rz2 * mScale));
                        }
                    }
                }
                // 3D G54 (0,0,0) origin marker + offset vector to (baseX, baseY, zTop)
                PointF pG54 = proj3(0, 0, 0);
                if (Math.Abs(baseX) > 1e-3 || Math.Abs(baseY) > 1e-3 || Math.Abs(zTop) > 1e-3)
                {
                    PointF pBase = proj3(baseX, baseY, zTop);
                    using (Pen offPen = new Pen(Color.FromArgb(200, 255, 215, 100), 1.3F))
                    {
                        offPen.DashStyle = DashStyle.Dash;
                        g.DrawLine(offPen, pG54, pBase);
                    }
                    using (Brush bBase = new SolidBrush(Color.FromArgb(110, 210, 255)))
                        g.FillEllipse(bBase, pBase.X - 3.5F, pBase.Y - 3.5F, 7F, 7F);
                }
                using (Pen zp = new Pen(Color.Gold, 2F))
                using (Font fG54 = new Font("Consolas", 7.6F, FontStyle.Bold))
                {
                    g.DrawLine(zp, pG54.X - 7, pG54.Y, pG54.X + 7, pG54.Y);
                    g.DrawLine(zp, pG54.X, pG54.Y - 7, pG54.X, pG54.Y + 7);
                    g.DrawString("G54 0,0", fG54, Brushes.Gold, pG54.X + 7, pG54.Y - 12);
                }
                // Overlay probe points in 3D
                if (millProbePoints.Count > 0)
                {
                    using (Brush bPt = new SolidBrush(Color.FromArgb(255, 120, 80)))
                    {
                        for (int i = 0; i < millProbePoints.Count; i++)
                        {
                            ScanPoint pt = millProbePoints[i];
                            double px = pt.X - mCx, py = pt.Y - mCy, pz = (pt.Z - mCz) * 1.5;
                            double prx = px * cyaw - py * syaw, pry = px * syaw + py * cyaw, prz = pz * cp + pry * sp;
                            float psx = (float)(mOx + prx * mScale), psy = (float)(mOy - prz * mScale);
                            g.FillEllipse(bPt, psx - 4, psy - 4, 8, 8);
                            g.DrawEllipse(Pens.White, psx - 4, psy - 4, 8, 8);
                        }
                    }
                }
                // 3D XYZ axis triad in bottom-right corner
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
                using (Font fHud = new Font("Consolas", 8.0F, FontStyle.Bold))
                using (Brush bHud = new SolidBrush(Color.FromArgb(200, 225, 255)))
                    g.DrawString(hudText, fHud, bHud, 8, 6);
                using (Font fLeg = new Font("Segoe UI", 7.8F))
                {
                    if (chkShowRest != null && chkShowRest.Checked && restBitmap != null)
                    {
                        using (Brush bCov = new SolidBrush(Color.FromArgb(180, 55, 190, 120)))
                        using (Brush bRest = new SolidBrush(Color.FromArgb(220, 225, 65, 65)))
                        {
                            g.FillRectangle(bCov, 8, H - 32, 9, 9);
                            g.DrawString("Обработано", fLeg, Brushes.LightGreen, 20, H - 34);
                            g.FillRectangle(bRest, 96, H - 32, 9, 9);
                            g.DrawString("Недорез", fLeg, Brushes.Salmon, 108, H - 34);
                        }
                    }
                    g.DrawString("3D (Z×1.5): ЛКМ=вращ. | Колесо=зум | ПКМ=сдвиг | 2×клик=сброс", fLeg, Brushes.LightSlateGray, 8, H - 17);
                }
                return;
            }

            double minX = 0, maxX = 0, minY = 0, maxY = 0;
            bool first = true;
            for (int i = 0; i < previewSegs.Count; i++)
            {
                ToolpathSeg s = previewSegs[i];
                if (first)
                {
                    minX = Math.Min(s.X1, s.X2); maxX = Math.Max(s.X1, s.X2);
                    minY = Math.Min(s.Y1, s.Y2); maxY = Math.Max(s.Y1, s.Y2);
                    first = false;
                }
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

            double spanX = Math.Max(5.0, maxX - minX);
            double spanY = Math.Max(5.0, maxY - minY);
            int pad = 28;
            double scale = Math.Min((W - pad * 2) / spanX, (H - pad * 2 - 14) / spanY) * millZoom;
            double mCx2 = (minX + maxX) * 0.5;
            double mCy2 = (minY + maxY) * 0.5;
            double ox = pad + (W - pad * 2) * 0.5 - mCx2 * scale + millPanX;
            double oy = pad + (H - pad * 2 - 14) * 0.5 + mCy2 * scale + millPanY;

            float x0s = (float)ox, y0s = (float)oy;
            using (Pen axPen = new Pen(Color.FromArgb(45, 58, 76), 1F))
            {
                g.DrawLine(axPen, x0s, 6, x0s, H - 20);
                g.DrawLine(axPen, 6, y0s, W - 6, y0s);
            }

            // Rest / Coverage heatmap overlay (underneath toolpath lines)
            if (chkShowRest != null && chkShowRest.Checked && restBitmap != null)
            {
                double tlx, tly, trx, try_, blx, bly;
                RotateXY(restWorldX0, restWorldY1, out tlx, out tly);
                RotateXY(restWorldX1, restWorldY1, out trx, out try_);
                RotateXY(restWorldX0, restWorldY0, out blx, out bly);
                PointF[] destPts = new PointF[] {
                    new PointF((float)(ox + tlx * scale), (float)(oy - tly * scale)),
                    new PointF((float)(ox + trx * scale), (float)(oy - try_ * scale)),
                    new PointF((float)(ox + blx * scale), (float)(oy - bly * scale))
                };
                g.DrawImage(restBitmap, destPts);
            }

            // Pass 1: Part outline (blue)
            using (Pen partPen = new Pen(Color.FromArgb(95, 165, 255), 2F))
            {
                for (int i = 0; i < previewSegs.Count; i++)
                {
                    ToolpathSeg s = previewSegs[i];
                    if (s.Kind != 2) continue;
                    g.DrawLine(partPen, (float)(ox + s.X1 * scale), (float)(oy - s.Y1 * scale),
                                        (float)(ox + s.X2 * scale), (float)(oy - s.Y2 * scale));
                }
            }

            // Pass 2: Rapids (dashed gray)
            using (Pen rapidPen = new Pen(Color.FromArgb(145, 155, 170), 1.2F))
            {
                rapidPen.DashStyle = DashStyle.Dash;
                for (int i = 0; i < previewSegs.Count; i++)
                {
                    ToolpathSeg s = previewSegs[i];
                    if (s.Kind != 0) continue;
                    g.DrawLine(rapidPen, (float)(ox + s.X1 * scale), (float)(oy - s.Y1 * scale),
                                         (float)(ox + s.X2 * scale), (float)(oy - s.Y2 * scale));
                }
            }

            // Pass 3: Lead-in / Ramp / Lead-out (amber/yellow)
            using (Pen leadPen = new Pen(Color.FromArgb(255, 200, 75), 1.8F))
            {
                for (int i = 0; i < previewSegs.Count; i++)
                {
                    ToolpathSeg s = previewSegs[i];
                    if (s.Kind != 3) continue;
                    g.DrawLine(leadPen, (float)(ox + s.X1 * scale), (float)(oy - s.Y1 * scale),
                                        (float)(ox + s.X2 * scale), (float)(oy - s.Y2 * scale));
                }
            }

            // Pass 4: Cuts (bright cyan/green)
            using (Pen cutPen = new Pen(Color.FromArgb(80, 240, 180), 2.1F))
            {
                for (int i = 0; i < previewSegs.Count; i++)
                {
                    ToolpathSeg s = previewSegs[i];
                    if (s.Kind != 1) continue;
                    g.DrawLine(cutPen, (float)(ox + s.X1 * scale), (float)(oy - s.Y1 * scale),
                                       (float)(ox + s.X2 * scale), (float)(oy - s.Y2 * scale));
                }
            }

            // Overlay actual measured probe points if available
            if (millProbePoints.Count > 0)
            {
                using (Font fPt = new Font("Consolas", 7.8F, FontStyle.Bold))
                using (Brush bPt = new SolidBrush(Color.FromArgb(255, 120, 80)))
                {
                    for (int i = 0; i < millProbePoints.Count; i++)
                    {
                        ScanPoint pt = millProbePoints[i];
                        float sx = (float)(ox + pt.X * scale);
                        float sy = (float)(oy - pt.Y * scale);
                        g.FillEllipse(bPt, sx - 4, sy - 4, 8, 8);
                        g.DrawEllipse(Pens.White, sx - 4, sy - 4, 8, 8);
                        g.DrawString(pt.DirTag, fPt, Brushes.White, sx + 6, sy - 6);
                    }
                }
            }

            // Origin G54 (0,0) marker + offset vector to (baseX, baseY)
            if (Math.Abs(baseX) > 1e-3 || Math.Abs(baseY) > 1e-3)
            {
                float bxS = (float)(ox + baseX * scale);
                float byS = (float)(oy - baseY * scale);
                using (Pen offPen = new Pen(Color.FromArgb(200, 255, 215, 100), 1.3F))
                {
                    offPen.DashStyle = DashStyle.Dash;
                    g.DrawLine(offPen, x0s, y0s, bxS, byS);
                }
                using (Brush bBase = new SolidBrush(Color.FromArgb(110, 210, 255)))
                    g.FillEllipse(bBase, bxS - 3.5F, byS - 3.5F, 7F, 7F);
            }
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

            using (Font fLeg = new Font("Segoe UI", 7.8F))
            {
                string legTxt = "Синий=деталь | Бирюзовый=рез | Желтый=заход/рампа/отход | Пунктир=холостой | G54 0,0";
                g.DrawString(legTxt, fLeg, Brushes.LightSlateGray, 8, H - 17);
                if (chkShowRest != null && chkShowRest.Checked && restBitmap != null)
                {
                    float lx = W - 180;
                    if (lx > 420)
                    {
                        using (Brush bCov = new SolidBrush(Color.FromArgb(180, 55, 190, 120)))
                        using (Brush bRest = new SolidBrush(Color.FromArgb(220, 225, 65, 65)))
                        {
                            g.FillRectangle(bCov, lx, H - 15, 9, 9);
                            g.DrawString("Обработано", fLeg, Brushes.LightGreen, lx + 12, H - 17);
                            g.FillRectangle(bRest, lx + 86, H - 15, 9, 9);
                            g.DrawString("Недорез", fLeg, Brushes.Salmon, lx + 98, H - 17);
                        }
                    }
                }
            }
        }

        private void BtnMillSave_Click(object sender, EventArgs e)
        {
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Filter = "NcStudio G-code (*.nc)|*.nc";
                sfd.InitialDirectory = main.GetAppDir();
                sfd.FileName = (cbOp.SelectedIndex == 0) ? "chamfer45.nc" : (cbOp.SelectedIndex == 1 ? "facemill.nc" : (cbOp.SelectedIndex == 2 ? "helical_bore.nc" : "pocket.nc"));
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    main.SaveGCodeToFile(sfd.FileName, tbMillCode.Text);
                    lblMillStatus.Text = "Сохранено: " + Path.GetFileName(sfd.FileName);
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
                string fname = (cbOp.SelectedIndex == 0) ? "chamfer45.nc" : (cbOp.SelectedIndex == 1 ? "facemill.nc" : (cbOp.SelectedIndex == 2 ? "helical_bore.nc" : "pocket.nc"));
                string full = Path.Combine(main.GetAppDir(), fname);
                main.SaveGCodeToFile(full, tbMillCode.Text);
                string msg;
                main.OpenFileInNcStudio(full, out msg);
                if (msg.Length > 0) lblMillStatus.Text = msg;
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
                MessageBox.Show("В сгенерированной программе обнаружена ошибка (' ERROR:).\r\nИсправьте параметры операции (диаметр фрезы / размеры / контур) перед запуском!",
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
            bool runOk = main.RunMillGCodeViaBridge(
                tbMillCode.Text,
                delegate { BtnMillOpenNc_Click(sender, e); },
                out statusOut);
            lblMillStatus.Text = runOk ? "DLL: фрезеровка запущена!" : (statusOut.Length > 0 ? statusOut : lblMillStatus.Text);
        }
    }
}
