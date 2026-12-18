using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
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

        private const string PIPE_NAME = "\\\\.\\pipe\\NcStudioProbeBridge";
        private static readonly IntPtr INVALID_HANDLE = new IntPtr(-1);

        private string currentMode = "in_xy";
        private Dictionary<string, ModeInfo> modes = new Dictionary<string, ModeInfo>();
        private Dictionary<string, Button> modeButtons = new Dictionary<string, Button>();

        private Panel topBar, leftPanel, midPanel, rightPanel, pnlMiniActions;
        private FlowLayoutPanel settingsFlow;
        private Button btnMiniToggle, btnBridgeConnect;
        private CheckBox chkTopMost;
        private Label lblBridgeStatus;
        private bool isMiniMode = false;
        private Size fullSize = new Size(1096, 795);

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
            SelectMode("in_xy");
            RefreshBridgeStatusQuiet();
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
            AddMode("align_yp", "Перекос кромки Y+ (шаг X)", "Align Edge Y+ (step along X)", "Щуп перед кромкой/тисками. Коснется в т.1 (Y=0), сдвинется по X на заданный шаг, коснется в т.2 и покажет на Y ЧИСТЫЙ перекос.");
            AddMode("align_xp", "Перекос кромки X+ (шаг Y)", "Align Edge X+ (step along Y)", "Щуп слева от кромки. Коснется в т.1 (X=0), сдвинется по Y на заданный шаг, коснется в т.2 и покажет на X ЧИСТЫЙ перекос.");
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

        private void InitUI()
        {
            this.Text = "NcStudio 5.5.60 — Генератор 3D-поиска щупом (XY + Z) v1.5.1";
            this.Size = fullSize;
            this.MinimumSize = new Size(365, 620);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Font = new Font("Segoe UI", 8.8F);
            this.BackColor = Color.FromArgb(30, 34, 42);
            this.ForeColor = Color.FromArgb(230, 234, 240);

            // TOP TOOLBAR
            topBar = new Panel();
            topBar.Location = new Point(10, 6);
            topBar.Size = new Size(1062, 32);
            topBar.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            topBar.BackColor = Color.FromArgb(35, 41, 52);
            this.Controls.Add(topBar);

            btnMiniToggle = new Button();
            btnMiniToggle.Text = "Мини-панель";
            btnMiniToggle.Location = new Point(6, 4);
            btnMiniToggle.Size = new Size(102, 24);
            btnMiniToggle.BackColor = Color.FromArgb(46, 74, 114);
            btnMiniToggle.ForeColor = Color.White;
            btnMiniToggle.FlatStyle = FlatStyle.Flat;
            btnMiniToggle.Font = new Font("Segoe UI", 8.2F, FontStyle.Bold);
            btnMiniToggle.Click += BtnMiniToggle_Click;
            topBar.Controls.Add(btnMiniToggle);

            chkTopMost = new CheckBox();
            chkTopMost.Text = "Поверх окон";
            chkTopMost.Location = new Point(116, 6);
            chkTopMost.Size = new Size(102, 20);
            chkTopMost.ForeColor = Color.FromArgb(215, 228, 248);
            chkTopMost.CheckedChanged += delegate { this.TopMost = chkTopMost.Checked; };
            topBar.Controls.Add(chkTopMost);

            btnBridgeConnect = new Button();
            btnBridgeConnect.Text = "DLL-мост к NcStudio";
            btnBridgeConnect.Location = new Point(222, 4);
            btnBridgeConnect.Size = new Size(134, 24);
            btnBridgeConnect.BackColor = Color.FromArgb(52, 64, 84);
            btnBridgeConnect.ForeColor = Color.White;
            btnBridgeConnect.FlatStyle = FlatStyle.Flat;
            btnBridgeConnect.Font = new Font("Segoe UI", 8F);
            btnBridgeConnect.Click += BtnBridgeConnect_Click;
            topBar.Controls.Add(btnBridgeConnect);

            lblBridgeStatus = new Label();
            lblBridgeStatus.Text = "Мост: не подключен";
            lblBridgeStatus.Location = new Point(364, 7);
            lblBridgeStatus.Size = new Size(340, 18);
            lblBridgeStatus.ForeColor = Color.FromArgb(160, 175, 198);
            lblBridgeStatus.Font = new Font("Segoe UI", 8.2F);
            topBar.Controls.Add(lblBridgeStatus);

            // LEFT PANEL: Mode buttons
            leftPanel = new Panel();
            leftPanel.Location = new Point(10, 44);
            leftPanel.Size = new Size(344, 704);
            leftPanel.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
            leftPanel.BackColor = Color.FromArgb(38, 43, 54);
            leftPanel.AutoScroll = true;
            this.Controls.Add(leftPanel);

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

            y = AddSectionTitle(leftPanel, "ЗАМЕР, 3 ТОЧКИ, ПЕРЕКОС / УРОВЕНЬ Z", y + 3);
            y = AddButtonPair(leftPanel, "meas_x", "meas_y", y);
            y = AddButtonPair(leftPanel, "circ_3pt_yp", "circ_3pt_ym", y);
            y = AddButtonPair(leftPanel, "align_yp", "align_xp", y);
            y = AddButtonPair(leftPanel, "align_zx", "align_zy", y);

            // Mini-mode quick action bar inside leftPanel
            pnlMiniActions = new Panel();
            pnlMiniActions.Location = new Point(8, y + 6);
            pnlMiniActions.Size = new Size(318, 92);
            pnlMiniActions.BackColor = Color.FromArgb(26, 31, 40);
            pnlMiniActions.Visible = false;

            Button bMiniLoad = new Button();
            bMiniLoad.Text = "Открыть в окне NcStudio";
            bMiniLoad.Location = new Point(4, 4);
            bMiniLoad.Size = new Size(310, 28);
            bMiniLoad.BackColor = Color.FromArgb(31, 92, 168);
            bMiniLoad.ForeColor = Color.White;
            bMiniLoad.FlatStyle = FlatStyle.Flat;
            bMiniLoad.Font = new Font("Segoe UI", 8.8F, FontStyle.Bold);
            bMiniLoad.Click += BtnLoadNc_Click;

            Button bMiniRun = new Button();
            bMiniRun.Text = "Пуск (DLL)";
            bMiniRun.Location = new Point(4, 36);
            bMiniRun.Size = new Size(152, 26);
            bMiniRun.BackColor = Color.FromArgb(35, 134, 54);
            bMiniRun.ForeColor = Color.White;
            bMiniRun.FlatStyle = FlatStyle.Flat;
            bMiniRun.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
            bMiniRun.Click += BtnRunDll_Click;

            Button bMiniStop = new Button();
            bMiniStop.Text = "СТОП (DLL)";
            bMiniStop.Location = new Point(162, 36);
            bMiniStop.Size = new Size(152, 26);
            bMiniStop.BackColor = Color.FromArgb(168, 42, 42);
            bMiniStop.ForeColor = Color.White;
            bMiniStop.FlatStyle = FlatStyle.Flat;
            bMiniStop.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
            bMiniStop.Click += BtnStopDll_Click;

            Button bMiniExpand = new Button();
            bMiniExpand.Text = "Развернуть настройки и код";
            bMiniExpand.Location = new Point(4, 65);
            bMiniExpand.Size = new Size(310, 23);
            bMiniExpand.BackColor = Color.FromArgb(50, 58, 74);
            bMiniExpand.ForeColor = Color.White;
            bMiniExpand.FlatStyle = FlatStyle.Flat;
            bMiniExpand.Click += BtnMiniToggle_Click;

            pnlMiniActions.Controls.AddRange(new Control[] { bMiniLoad, bMiniRun, bMiniStop, bMiniExpand });
            leftPanel.Controls.Add(pnlMiniActions);

            // MIDDLE PANEL: Diagram + Flow Settings
            midPanel = new Panel();
            midPanel.Location = new Point(364, 44);
            midPanel.Size = new Size(362, 704);
            midPanel.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
            midPanel.BackColor = Color.FromArgb(38, 43, 54);
            this.Controls.Add(midPanel);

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
            settingsFlow.Size = new Size(348, 484);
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
            rightPanel.Location = new Point(736, 44);
            rightPanel.Size = new Size(336, 704);
            rightPanel.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            rightPanel.BackColor = Color.FromArgb(38, 43, 54);
            this.Controls.Add(rightPanel);

            Label lfn = MakeLabel("Имя файла (сохраняется рядом с программой):", 12, 10, 310);
            tbFileName = MakeTextBox("probe.nc", 12, 28, 310);
            tbFileName.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            Button btnSave = new Button();
            btnSave.Text = "Сохранить в probe.nc";
            btnSave.Location = new Point(12, 56);
            btnSave.Size = new Size(310, 32);
            btnSave.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            btnSave.BackColor = Color.FromArgb(35, 134, 54);
            btnSave.ForeColor = Color.White;
            btnSave.FlatStyle = FlatStyle.Flat;
            btnSave.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            btnSave.Click += BtnSave_Click;

            Button btnLoadNc = new Button();
            btnLoadNc.Text = "Сохранить и открыть в NcStudio";
            btnLoadNc.Location = new Point(12, 93);
            btnLoadNc.Size = new Size(310, 30);
            btnLoadNc.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            btnLoadNc.BackColor = Color.FromArgb(31, 92, 168);
            btnLoadNc.ForeColor = Color.White;
            btnLoadNc.FlatStyle = FlatStyle.Flat;
            btnLoadNc.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            btnLoadNc.Click += BtnLoadNc_Click;

            Button btnRunDll = new Button();
            btnRunDll.Text = "Выполнить сразу (DLL-мост)";
            btnRunDll.Location = new Point(12, 128);
            btnRunDll.Size = new Size(196, 28);
            btnRunDll.BackColor = Color.FromArgb(148, 86, 24);
            btnRunDll.ForeColor = Color.White;
            btnRunDll.FlatStyle = FlatStyle.Flat;
            btnRunDll.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
            btnRunDll.Click += BtnRunDll_Click;

            Button btnStopDll = new Button();
            btnStopDll.Text = "СТОП (DLL)";
            btnStopDll.Location = new Point(214, 128);
            btnStopDll.Size = new Size(108, 28);
            btnStopDll.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnStopDll.BackColor = Color.FromArgb(168, 42, 42);
            btnStopDll.ForeColor = Color.White;
            btnStopDll.FlatStyle = FlatStyle.Flat;
            btnStopDll.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
            btnStopDll.Click += BtnStopDll_Click;

            Button btnCopy = new Button();
            btnCopy.Text = "Скопировать G-код в буфер";
            btnCopy.Location = new Point(12, 161);
            btnCopy.Size = new Size(310, 26);
            btnCopy.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            btnCopy.BackColor = Color.FromArgb(50, 58, 74);
            btnCopy.ForeColor = Color.White;
            btnCopy.FlatStyle = FlatStyle.Flat;
            btnCopy.Click += BtnCopy_Click;

            lblStatus = new Label();
            lblStatus.Location = new Point(12, 191);
            lblStatus.Size = new Size(310, 20);
            lblStatus.ForeColor = Color.FromArgb(126, 231, 135);

            tbCode = new TextBox();
            tbCode.Location = new Point(12, 213);
            tbCode.Size = new Size(310, 478);
            tbCode.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            tbCode.Multiline = true;
            tbCode.ReadOnly = true;
            tbCode.ScrollBars = ScrollBars.Vertical;
            tbCode.Font = new Font("Consolas", 8.8F);
            tbCode.BackColor = Color.FromArgb(17, 20, 26);
            tbCode.ForeColor = Color.FromArgb(166, 227, 161);

            rightPanel.Controls.AddRange(new Control[] { lfn, tbFileName, btnSave, btnLoadNc, btnRunDll, btnStopDll, btnCopy, lblStatus, tbCode });
        }

        private void BtnMiniToggle_Click(object sender, EventArgs e)
        {
            isMiniMode = !isMiniMode;
            if (isMiniMode)
            {
                fullSize = this.Size;
                midPanel.Visible = false;
                rightPanel.Visible = false;
                pnlMiniActions.Visible = true;
                btnMiniToggle.Text = "Полный вид";
                chkTopMost.Checked = true;
                this.TopMost = true;
                this.Size = new Size(372, this.Height);
            }
            else
            {
                pnlMiniActions.Visible = false;
                midPanel.Visible = true;
                rightPanel.Visible = true;
                btnMiniToggle.Text = "Мини-панель";
                this.Size = fullSize;
            }
        }

        private void BtnCalib_Click(object sender, EventArgs e)
        {
            Form dlg = new Form();
            dlg.Text = "Калибровка эффективного диаметра шарика";
            dlg.Size = new Size(390, 250);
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
            info.Size = new Size(355, 52);
            info.ForeColor = Color.FromArgb(195, 215, 245);

            Label l1 = MakeLabel("Эталонный диаметр отверстия (мм):", 14, 72, 220);
            TextBox tReal = MakeTextBox("20.000", 240, 70, 120);

            Label l2 = MakeLabel("Что показал станок в NcStudio (мм):", 14, 104, 220);
            TextBox tMeas = MakeTextBox("20.000", 240, 102, 120);

            Label lRes = new Label();
            lRes.Location = new Point(14, 138);
            lRes.Size = new Size(350, 24);
            lRes.ForeColor = Color.FromArgb(126, 231, 135);
            lRes.Font = new Font("Segoe UI", 9F, FontStyle.Bold);

            Button bApply = new Button();
            bApply.Text = "Рассчитать и применить";
            bApply.Location = new Point(14, 170);
            bApply.Size = new Size(210, 32);
            bApply.BackColor = Color.FromArgb(35, 134, 54);
            bApply.ForeColor = Color.White;
            bApply.FlatStyle = FlatStyle.Flat;

            Button bClose = new Button();
            bClose.Text = "Закрыть";
            bClose.Location = new Point(236, 170);
            bClose.Size = new Size(124, 32);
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

            dlg.Controls.AddRange(new Control[] { info, l1, tReal, l2, tMeas, lRes, bApply, bClose });
            dlg.ShowDialog(this);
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
                kv.Value.Font = new Font("Segoe UI", 7.9F, active ? FontStyle.Bold : FontStyle.Regular);
            }
            lblNote.Text = modes[mode].Note;
            UpdateDynamicVisibility();
            picDiagram.Invalidate();
            UpdateCode();
        }

        private void OnDynamicCheckChanged(object sender, EventArgs e)
        {
            UpdateDynamicVisibility();
            UpdateCode();
        }

        private void OnParamChanged(object sender, EventArgs e)
        {
            UpdateCode();
        }

        private double ParseD(TextBox tb, double def)
        {
            double v;
            string s = tb.Text.Trim().Replace(',', '.');
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            return def;
        }

        private int ParsePort()
        {
            int p = 0;
            if (int.TryParse(tbPort.Text.Trim(), out p) && p >= 0 && p <= 7) return p;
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
                sb.AppendLine("#1=" + Fmt(ParseD(tbBall, 2.0)) + "   ' Stylus ball diameter (mm)");
                sb.AppendLine("#2=#1/2  ' Ball radius (mm)");
            }
            if (usesXYProbe)
            {
                sb.AppendLine("#3=" + Fmt(ParseD(tbFast, 150)) + "   ' XY fast probe speed (mm/min)");
                sb.AppendLine("#4=" + Fmt(ParseD(tbSlow, 25)) + "    ' XY slow probe speed (mm/min)");
            }
            if (usesXYMove)
                sb.AppendLine("#5=" + Fmt(ParseD(tbMove, 500)) + "   ' XY travel feedrate (mm/min)");
            sb.AppendLine("#6=" + Fmt(ParseD(tbRet, 2.0)) + "   ' Retract distance after touch (mm)");
            if (usesZProbe)
            {
                sb.AppendLine("#13=" + Fmt(ParseD(tbZFast, 80)) + "  ' Z fast probe speed (mm/min, safe for 1.5mm stroke)");
                sb.AppendLine("#14=" + Fmt(ParseD(tbZSlow, 15)) + "  ' Z slow probe speed (mm/min)");
                sb.AppendLine("#16=" + Fmt(ParseD(tbZSafe, 5.0)) + " ' Safe Z height above surface (mm)");
            }
            if (usesZMove)
                sb.AppendLine("#17=" + Fmt(ParseD(tbZf, 200)) + "  ' Z travel feedrate (mm/min)");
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
                    sb.AppendLine("G92 Z0");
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
                    sb.AppendLine("G92 Z0");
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
                    sb.AppendLine("G92 Z0");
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

            sb.AppendLine("M801 \"|M|Probe OK\"");
            sb.AppendLine("M30");
            tbCode.Text = sb.ToString();
        }

        // === DLL BRIDGE & NAMED PIPE ===
        private string SendPipeCmd(string cmd)
        {
            try
            {
                if (!WaitNamedPipeA(PIPE_NAME, 300)) return null;
                IntPtr h = CreateFileA(PIPE_NAME, 0xC0000000u, 0, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (h == INVALID_HANDLE || h == IntPtr.Zero) return null;
                try
                {
                    byte[] outBytes = Encoding.ASCII.GetBytes(cmd + "\n");
                    uint written = 0;
                    if (!WriteFile(h, outBytes, (uint)outBytes.Length, out written, IntPtr.Zero)) return null;

                    byte[] inBuf = new byte[1024];
                    uint bytesRead = 0;
                    if (!ReadFile(h, inBuf, (uint)inBuf.Length, out bytesRead, IntPtr.Zero) || bytesRead == 0) return null;
                    return Encoding.ASCII.GetString(inBuf, 0, (int)bytesRead).Trim();
                }
                finally
                {
                    CloseHandle(h);
                }
            }
            catch
            {
                return null;
            }
        }

        private void RefreshBridgeStatusQuiet()
        {
            string resp = SendPipeCmd("PING");
            if (resp != null && resp.StartsWith("OK PONG"))
            {
                bool idle = resp.Contains("IDLE=1");
                lblBridgeStatus.Text = "Мост: подключен (" + (idle ? "Свободен" : "Занят") + ")";
                lblBridgeStatus.ForeColor = Color.FromArgb(126, 231, 135);
            }
            else
            {
                lblBridgeStatus.Text = "Мост: не подключен (работает WM_COMMAND)";
                lblBridgeStatus.ForeColor = Color.FromArgb(160, 175, 198);
            }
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
                MessageBox.Show("Сначала запустите NcStudio, затем нажмите «DLL-мост».", "NcStudio не найдена", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            IntPtr hProc = IntPtr.Zero;
            IntPtr remoteMem = IntPtr.Zero;
            IntPtr hThread = IntPtr.Zero;
            try
            {
                hProc = OpenProcess(0x043Au, false, procs[0].Id);
                if (hProc == IntPtr.Zero)
                {
                    MessageBox.Show("Не удалось открыть процесс NcStudio (WinError=" + Marshal.GetLastWin32Error() + ").\r\nНа Windows 7 с ограничениями прав используйте кнопку «Сохранить и открыть в NcStudio».", "Нет доступа", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                byte[] pathBytes = Encoding.Default.GetBytes(dllPath + "\0");
                remoteMem = VirtualAllocEx(hProc, IntPtr.Zero, (uint)pathBytes.Length, 0x3000u, 0x04u);
                if (remoteMem == IntPtr.Zero)
                    throw new Exception("VirtualAllocEx failed: " + Marshal.GetLastWin32Error());

                uint written = 0;
                if (!WriteProcessMemory(hProc, remoteMem, pathBytes, (uint)pathBytes.Length, out written))
                    throw new Exception("WriteProcessMemory failed: " + Marshal.GetLastWin32Error());

                IntPtr hK32 = GetModuleHandleA("kernel32.dll");
                IntPtr pLoadLib = GetProcAddress(hK32, "LoadLibraryA");
                if (pLoadLib == IntPtr.Zero) throw new Exception("GetProcAddress(LoadLibraryA) failed");

                uint tid = 0;
                hThread = CreateRemoteThread(hProc, IntPtr.Zero, 0, pLoadLib, remoteMem, 0, out tid);
                if (hThread == IntPtr.Zero)
                    throw new Exception("CreateRemoteThread failed: " + Marshal.GetLastWin32Error());

                WaitForSingleObject(hThread, 3000);
                Thread.Sleep(250);
                RefreshBridgeStatusQuiet();
                string afterPing = SendPipeCmd("PING");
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
                if (remoteMem != IntPtr.Zero && hProc != IntPtr.Zero) VirtualFreeEx(hProc, remoteMem, 0, 0x8000u);
                if (hProc != IntPtr.Zero) CloseHandle(hProc);
            }
        }

        private void BtnRunDll_Click(object sender, EventArgs e)
        {
            SaveSettings();
            string ping = SendPipeCmd("PING");
            if (ping == null || !ping.StartsWith("OK PONG"))
            {
                MessageBox.Show("DLL-мост не подключен. Нажмите вверху «DLL-мост к NcStudio» или используйте «Сохранить и открыть в NcStudio».", "DLL-мост", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (MessageBox.Show("Запустить этот поиск ПРЯМО СЕЙЧАС на станке?\r\nУбедитесь, что щуп стоит на стартовой позиции!", "Подтверждение запуска (DLL)", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            string escaped = tbCode.Text.Replace("\\", "\\\\").Replace("\r\n", "\\n").Replace("\n", "\\n");
            string resp = SendPipeCmd("RUN " + escaped);
            lblStatus.Text = (resp != null && resp.StartsWith("OK")) ? "DLL: поиск запущен!" : ("DLL ошибка: " + (resp ?? "нет ответа"));
            RefreshBridgeStatusQuiet();
        }

        private void BtnStopDll_Click(object sender, EventArgs e)
        {
            string resp = SendPipeCmd("STOP");
            lblStatus.Text = (resp != null && resp.StartsWith("OK")) ? "DLL: СТОП отправлен!" : "DLL-мост не подключен";
            RefreshBridgeStatusQuiet();
        }

        private string SaveProbeFile()
        {
            SaveSettings();
            string fname = tbFileName.Text.Trim();
            if (fname.Length == 0) fname = "probe.nc";
            string full = Path.Combine(appDir, fname);
            File.WriteAllText(full, tbCode.Text, Encoding.ASCII);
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

        private void BtnLoadNc_Click(object sender, EventArgs e)
        {
            try
            {
                string fullPath = SaveProbeFile();

                // Check busy via DLL bridge if connected (do NOT call LOAD silently since it bypasses UI document view)
                string ping = SendPipeCmd("PING");
                if (ping != null && ping.StartsWith("OK PONG") && ping.Contains("IDLE=0"))
                {
                    MessageBox.Show("NcStudio сейчас выполняет задачу. Дождитесь остановки.", "Занято", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                Process[] procs = Process.GetProcessesByName("NcStudio");
                if (procs == null || procs.Length == 0)
                {
                    lblStatus.Text = "Сохранено (NcStudio не запущена)";
                    MessageBox.Show("Файл сохранен:\r\n" + fullPath + "\r\n\r\nОкно NcStudio не найдено. Откройте NcStudio и загрузите файл вручную.", "NcStudio не найдена", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                int ncPid = procs[0].Id;
                IntPtr hwnd = procs[0].MainWindowHandle;
                if (hwnd == IntPtr.Zero)
                {
                    lblStatus.Text = "Сохранено (нет главного окна NcStudio)";
                    return;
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
                        lblStatus.Text = "Открыто в NcStudio (проверьте и жмите Start)";
                        return;
                    }
                }

                // Fallback if dialog control wasn't found directly
                Clipboard.SetText(fullPath);
                Thread.Sleep(250);
                SendKeys.SendWait("^v");
                Thread.Sleep(150);
                SendKeys.SendWait("{ENTER}");
                lblStatus.Text = "Отправлено в диалог NcStudio";
            }
            catch (Exception ex)
            {
                MessageBox.Show("Файл сохранен, но не удалось автоматически открыть в NcStudio:\r\n" + ex.Message, "Автозагрузка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
                string[] lines = new string[] {
                    "ball=" + tbBall.Text, "pol=" + cbPol.SelectedIndex, "port=" + tbPort.Text,
                    "fast=" + tbFast.Text, "slow=" + tbSlow.Text,
                    "zfast=" + tbZFast.Text, "zslow=" + tbZSlow.Text, "zsafe=" + tbZSafe.Text, "zoffset=" + tbZOffset.Text,
                    "move=" + tbMove.Text, "ret=" + tbRet.Text, "maxdist=" + tbMaxDist.Text,
                    "shift=" + tbShift.Text, "wx=" + tbWx.Text, "wy=" + tbWy.Text,
                    "clr=" + tbClr.Text, "zdown=" + tbZdown.Text, "zf=" + tbZf.Text,
                    "probezfirst=" + (chkProbeZFirst.Checked ? "1" : "0"),
                    "alignstep=" + tbAlignStep.Text
                };
                File.WriteAllLines(iniPath, lines, Encoding.ASCII);
            }
            catch { }
        }

        private void LoadSettings()
        {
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
                    else if (k == "alignstep") tbAlignStep.Text = v;
                }
            }
            catch { }
        }

        private void PicDiagram_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Brush partBrush = new SolidBrush(Color.FromArgb(47, 72, 109));
            Pen partPen = new Pen(Color.FromArgb(122, 184, 255), 2);
            Brush bgBrush = new SolidBrush(Color.FromArgb(20, 24, 32));
            Pen dashPen = new Pen(Color.FromArgb(255, 209, 102), 2);
            dashPen.DashStyle = DashStyle.Dash;
            Pen zeroPen = new Pen(Color.FromArgb(88, 166, 255), 2);

            int cx = 169, cy = 68;
            string m = currentMode;

            if (m == "surf_z")
            {
                g.FillRectangle(partBrush, cx - 80, 72, 160, 42);
                g.DrawRectangle(partPen, cx - 80, 72, 160, 42);
                g.DrawLine(dashPen, cx, 30, cx, 68);
                DrawProbe(g, cx, 26);
                DrawZero(g, zeroPen, cx, 72);
                g.DrawString("Вид сбоку: Z- вниз до Z0", new Font("Segoe UI", 8F, FontStyle.Bold), Brushes.Gold, cx - 72, 6);
            }
            else if (m == "align_zx" || m == "align_zy")
            {
                g.FillRectangle(partBrush, cx - 90, 74, 180, 38);
                g.DrawRectangle(partPen, cx - 90, 74, 180, 38);
                g.DrawLine(dashPen, cx - 55, 32, cx - 55, 70);
                g.DrawLine(dashPen, cx - 55, 32, cx + 55, 32);
                g.DrawLine(dashPen, cx + 55, 32, cx + 55, 70);
                DrawProbe(g, cx - 55, 32);
                g.DrawString("1 (Z=0)", new Font("Segoe UI", 7.8F, FontStyle.Bold), Brushes.White, cx - 84, 14);
                g.DrawString("2 (Перепад Z)", new Font("Segoe UI", 7.8F, FontStyle.Bold), Brushes.Gold, cx + 18, 14);
            }
            else if (m == "edge_xp") { g.FillRectangle(partBrush, cx, 18, 100, 96); g.DrawRectangle(partPen, cx, 18, 100, 96); g.DrawLine(dashPen, cx - 55, cy, cx - 6, cy); DrawProbe(g, cx - 55, cy); DrawZero(g, zeroPen, cx, cy); }
            else if (m == "edge_xm") { g.FillRectangle(partBrush, cx - 100, 18, 100, 96); g.DrawRectangle(partPen, cx - 100, 18, 100, 96); g.DrawLine(dashPen, cx + 55, cy, cx + 6, cy); DrawProbe(g, cx + 55, cy); DrawZero(g, zeroPen, cx, cy); }
            else if (m == "edge_yp") { g.FillRectangle(partBrush, cx - 60, 12, 120, 56); g.DrawRectangle(partPen, cx - 60, 12, 120, 56); g.DrawLine(dashPen, cx, cy + 48, cx, cy + 6); DrawProbe(g, cx, cy + 48); DrawZero(g, zeroPen, cx, cy); }
            else if (m == "edge_ym") { g.FillRectangle(partBrush, cx - 60, cy, 120, 56); g.DrawRectangle(partPen, cx - 60, cy, 120, 56); g.DrawLine(dashPen, cx, cy - 48, cx, cy - 6); DrawProbe(g, cx, cy - 48); DrawZero(g, zeroPen, cx, cy); }
            else if (m.StartsWith("oc_"))
            {
                g.FillRectangle(partBrush, cx - 55, cy - 38, 110, 76); g.DrawRectangle(partPen, cx - 55, cy - 38, 110, 76);
                if (m == "oc_xm_ym") { DrawProbe(g, cx - 80, cy + 48); DrawZero(g, zeroPen, cx - 55, cy + 38); }
                if (m == "oc_xm_yp") { DrawProbe(g, cx - 80, cy - 48); DrawZero(g, zeroPen, cx - 55, cy - 38); }
                if (m == "oc_xp_ym") { DrawProbe(g, cx + 80, cy + 48); DrawZero(g, zeroPen, cx + 55, cy + 38); }
                if (m == "oc_xp_yp") { DrawProbe(g, cx + 80, cy - 48); DrawZero(g, zeroPen, cx + 55, cy - 38); }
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
                else g.DrawString("<-- D / Width -->", new Font("Segoe UI", 8F, FontStyle.Bold), Brushes.Gold, cx - 44, cy - 24);
            }
            else if (m == "in_y" || m == "meas_y")
            {
                g.FillRectangle(partBrush, cx - 85, 16, 170, 98); g.DrawRectangle(partPen, cx - 85, 16, 170, 98);
                g.FillRectangle(bgBrush, cx - 85, cy - 30, 170, 60); g.DrawRectangle(partPen, cx - 85, cy - 30, 170, 60);
                g.DrawLine(dashPen, cx, cy - 26, cx, cy + 26); DrawProbe(g, cx, cy);
                if (m == "in_y") DrawZero(g, zeroPen, cx, cy);
                else g.DrawString("D / Width", new Font("Segoe UI", 8F, FontStyle.Bold), Brushes.Gold, cx + 10, cy - 8);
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
                g.DrawString("1", new Font("Segoe UI", 8F, FontStyle.Bold), Brushes.White, cx - 68, 66);
                g.DrawString("2", new Font("Segoe UI", 8F, FontStyle.Bold), Brushes.Gold, cx + 60, 66);
            }
            else if (m == "align_xp")
            {
                g.FillRectangle(partBrush, cx + 10, 12, 80, 102); g.DrawRectangle(partPen, cx + 10, 12, 80, 102);
                g.DrawLine(dashPen, cx - 40, 96, cx + 8, 96);
                g.DrawLine(dashPen, cx - 40, 96, cx - 40, 32);
                g.DrawLine(dashPen, cx - 40, 32, cx + 8, 32);
                DrawProbe(g, cx - 40, 96);
                g.DrawString("1", new Font("Segoe UI", 8F, FontStyle.Bold), Brushes.White, cx - 20, 98);
                g.DrawString("2", new Font("Segoe UI", 8F, FontStyle.Bold), Brushes.Gold, cx - 20, 16);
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

            g.DrawString("Красный = старт щупа, Синий крест = ноль", new Font("Segoe UI", 7.5F), Brushes.LightSlateGray, 6, 122);
            partBrush.Dispose(); partPen.Dispose(); bgBrush.Dispose(); dashPen.Dispose(); zeroPen.Dispose();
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

        [STAThread]
        public static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
