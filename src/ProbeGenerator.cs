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
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        private string currentMode = "in_xy";
        private Dictionary<string, ModeInfo> modes = new Dictionary<string, ModeInfo>();
        private Dictionary<string, Button> modeButtons = new Dictionary<string, Button>();

        private PictureBox picDiagram;
        private Label lblNote;
        private TextBox tbBall, tbPort, tbFast, tbSlow, tbMove, tbRet;
        private TextBox tbZFast, tbZSlow, tbZSafe, tbZOffset;
        private TextBox tbShift, tbWx, tbWy, tbClr, tbZdown, tbZf, tbAlignStep, tbFileName, tbCode;
        private ComboBox cbPol;
        private CheckBox chkDouble, chkNoZero, chkProbeZFirst;
        private Panel pnlShift, pnlOuter, pnlDouble, pnlNoZero, pnlAlign, pnlSurfZ;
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
        }

        private void InitModes()
        {
            AddMode("edge_xp", "Край X+ (справа)", "Edge X+ (part on RIGHT)", "Поставьте щуп на рабочую высоту Z СЛЕВА от детали (3-10 мм от кромки). Поедет в +X и обнулит X0 по кромке.");
            AddMode("edge_xm", "Край X- (слева)", "Edge X- (part on LEFT)", "Поставьте щуп на рабочую высоту Z СПРАВА от детали (3-10 мм от кромки). Поедет в -X и обнулит X0 по кромке.");
            AddMode("edge_yp", "Край Y+ (сзади)", "Edge Y+ (part in BACK)", "Поставьте щуп на рабочую высоту Z СПЕРЕДИ от детали (3-10 мм от кромки). Поедет в +Y и обнулит Y0 по кромке.");
            AddMode("edge_ym", "Край Y- (спереди)", "Edge Y- (part in FRONT)", "Поставьте щуп на рабочую высоту Z СЗАДИ от детали (3-10 мм от кромки). Поедет в -Y и обнулит Y0 по кромке.");
            AddMode("surf_z",  "Поверхность Z- (высота)", "Surface Z- (Height / Z0)", "Поставьте щуп НАД поверхностью детали (5-15 мм выше). Поедет вниз (-Z) на бережной скорости (ход щупа 1.5 мм!), коснется, выставит Z=смещение и поднимется на безопасную высоту.");

            AddMode("oc_xm_yp", "Наруж. лев. верх (X- Y+)", "Outer Corner Back-Left (X- Y+)", "Щуп СНАРУЖИ у левого верхнего угла (5-10 мм от граней) на рабочей Z. Без движений по Z! Обнулит X0 Y0 в углу.");
            AddMode("oc_xp_yp", "Наруж. прав. верх (X+ Y+)", "Outer Corner Back-Right (X+ Y+)", "Щуп СНАРУЖИ у правого верхнего угла (5-10 мм от граней) на рабочей Z. Без движений по Z! Обнулит X0 Y0 в углу.");
            AddMode("oc_xm_ym", "Наруж. лев. низ (X- Y-)", "Outer Corner Front-Left (X- Y-)", "Щуп СНАРУЖИ у левого нижнего угла (5-10 мм от граней) на рабочей Z. Без движений по Z! Обнулит X0 Y0 в углу.");
            AddMode("oc_xp_ym", "Наруж. прав. низ (X+ Y-)", "Outer Corner Front-Right (X+ Y-)", "Щуп СНАРУЖИ у правого нижнего угла (5-10 мм от граней) на рабочей Z. Без движений по Z! Обнулит X0 Y0 в углу.");

            AddMode("ic_xm_yp", "Внутр. X- Y+", "Inner Corner Back-Left (X- Y+)", "Щуп ВНУТРИ кармана/тисков у левого верхнего угла на рабочей Z. Коснется -X и +Y, обнулит X0 Y0.");
            AddMode("ic_xp_yp", "Внутр. X+ Y+", "Inner Corner Back-Right (X+ Y+)", "Щуп ВНУТРИ кармана/тисков у правого верхнего угла на рабочей Z. Коснется +X и +Y, обнулит X0 Y0.");
            AddMode("ic_xm_ym", "Внутр. X- Y-", "Inner Corner Front-Left (X- Y-)", "Щуп ВНУТРИ кармана/тисков у левого нижнего угла на рабочей Z. Коснется -X и -Y, обнулит X0 Y0.");
            AddMode("ic_xp_ym", "Внутр. X+ Y-", "Inner Corner Front-Right (X+ Y-)", "Щуп ВНУТРИ кармана/тисков у правого нижнего угла на рабочей Z. Коснется +X и -Y, обнулит X0 Y0.");

            AddMode("in_xy", "Центр отверстия / кармана (XY)", "Inner Center XY (Hole / Pocket)", "Щуп ВНУТРИ отверстия примерно по центру на рабочей Z. Без движений по Z. 2 прохода X->Y->X->Y, обнулит X0 Y0.");
            AddMode("in_x", "Центр паза по X", "Inner Center X (Slot)", "Щуп ВНУТРИ паза примерно посередине на рабочей Z. Коснется -X и +X, встанет в центр и обнулит X0.");
            AddMode("in_y", "Центр паза по Y", "Inner Center Y (Slot)", "Щуп ВНУТРИ паза примерно посередине на рабочей Z. Коснется -Y и +Y, встанет в центр и обнулит Y0.");

            AddMode("out_xy", "Центр заготовки / цилиндра (XY / XYZ)", "Outer Center XY (Workpiece / Boss)", "Щуп НАД центром заготовки (3-5 мм выше верха). Можно включить поиск Z=0 перед обмером XY — тогда найдет и верх детали, и центр!");
            AddMode("out_x", "Центр выступа по X", "Outer Center X (Web / Boss X)", "Щуп НАД центром выступа (3-5 мм выше верха). Удобно в тисках. Можно включить поиск Z=0 перед обмером X.");
            AddMode("out_y", "Центр выступа по Y", "Outer Center Y (Web / Boss Y)", "Щуп НАД центром выступа (3-5 мм выше верха). Можно включить поиск Z=0 перед обмером Y.");

            AddMode("meas_x", "Замер диаметра / паза X", "Measure Inner Width / Bore X", "Щуп ВНУТРИ отверстия/паза. Коснется -X и +X, отскочит и покажет на экране по оси X РЕАЛЬНЫЙ размер (с учетом диаметра шарика D). Удобно и для калибровки шарика!");
            AddMode("meas_y", "Замер диаметра / паза Y", "Measure Inner Width / Bore Y", "Щуп ВНУТРИ отверстия/паза. Коснется -Y и +Y, отскочит и покажет на экране по оси Y РЕАЛЬНЫЙ размер (с учетом диаметра шарика D).");
            AddMode("circ_3pt_yp", "3 точки: центр (X, +Y)", "Circle Center 3-Point (-X, +X, +Y)", "Щуп ВНУТРИ большого отверстия или дуги на рабочей Z. Коснется -X, +X и +Y (вверх), точно вычислит центр окружности, переедет туда и обнулит X0 Y0.");
            AddMode("circ_3pt_ym", "3 точки: центр (X, -Y)", "Circle Center 3-Point (-X, +X, -Y)", "Щуп ВНУТРИ большого отверстия или дуги на рабочей Z. Коснется -X, +X и -Y (вниз), точно вычислит центр окружности, переедет туда и обнулит X0 Y0.");
            AddMode("align_yp", "Перекос кромки Y+ (шаг X)", "Align Edge Y+ (step along X)", "Щуп в 3-10 мм перед кромкой/тисками. Коснется в точке 1 (Y=0), сдвинется по X на заданный шаг (можно с минусом!), коснется в точке 2 и покажет на экране по Y ЧИСТЫЙ перекос.");
            AddMode("align_xp", "Перекос кромки X+ (шаг Y)", "Align Edge X+ (step along Y)", "Щуп в 3-10 мм слева от кромки. Коснется в точке 1 (X=0), сдвинется по Y на заданный шаг (можно с минусом!), коснется в точке 2 и покажет на экране по X ЧИСТЫЙ перекос.");
        }

        private void AddMode(string id, string title, string enName, string note)
        {
            modes[id] = new ModeInfo(id, title, enName, note);
        }

        private void InitUI()
        {
            this.Text = "NcStudio 5.5.60 — Генератор 3D-поиска щупом (XY + Z) v1.4";
            this.Size = new Size(1090, 760);
            this.MinimumSize = new Size(1010, 700);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Font = new Font("Segoe UI", 8.8F);
            this.BackColor = Color.FromArgb(30, 34, 42);
            this.ForeColor = Color.FromArgb(230, 234, 240);

            // LEFT PANEL: Mode buttons
            Panel left = new Panel();
            left.Location = new Point(10, 10);
            left.Size = new Size(342, 700);
            left.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
            left.BackColor = Color.FromArgb(38, 43, 54);
            left.AutoScroll = true;
            this.Controls.Add(left);

            int y = 6;
            y = AddSectionTitle(left, "ПОИСК КРАЯ И ВЫСОТЫ Z", y);
            y = AddButtonPair(left, "edge_xp", "edge_xm", y);
            y = AddButtonPair(left, "edge_yp", "edge_ym", y);
            y = AddButtonFull(left, "surf_z", y);

            y = AddSectionTitle(left, "НАРУЖНЫЙ УГОЛ (без движения Z)", y + 3);
            y = AddButtonPair(left, "oc_xm_yp", "oc_xp_yp", y);
            y = AddButtonPair(left, "oc_xm_ym", "oc_xp_ym", y);

            y = AddSectionTitle(left, "ВНУТРЕННИЙ УГОЛ (карман / тиски)", y + 3);
            y = AddButtonPair(left, "ic_xm_yp", "ic_xp_yp", y);
            y = AddButtonPair(left, "ic_xm_ym", "ic_xp_ym", y);

            y = AddSectionTitle(left, "ЦЕНТР ВНУТРИ (отверстие / паз)", y + 3);
            y = AddButtonFull(left, "in_xy", y);
            y = AddButtonPair(left, "in_x", "in_y", y);

            y = AddSectionTitle(left, "ЦЕНТР СНАРУЖИ (заготовка / выступ)", y + 3);
            y = AddButtonFull(left, "out_xy", y);
            y = AddButtonPair(left, "out_x", "out_y", y);

            y = AddSectionTitle(left, "ЗАМЕР, 3 ТОЧКИ, ПЕРЕКОС", y + 3);
            y = AddButtonPair(left, "meas_x", "meas_y", y);
            y = AddButtonPair(left, "circ_3pt_yp", "circ_3pt_ym", y);
            y = AddButtonPair(left, "align_yp", "align_xp", y);

            // MIDDLE PANEL: Diagram + Settings
            Panel mid = new Panel();
            mid.Location = new Point(362, 10);
            mid.Size = new Size(358, 700);
            mid.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
            mid.BackColor = Color.FromArgb(38, 43, 54);
            mid.AutoScroll = true;
            this.Controls.Add(mid);

            picDiagram = new PictureBox();
            picDiagram.Location = new Point(12, 10);
            picDiagram.Size = new Size(328, 145);
            picDiagram.BackColor = Color.FromArgb(20, 24, 32);
            picDiagram.Paint += new PaintEventHandler(PicDiagram_Paint);
            mid.Controls.Add(picDiagram);

            lblNote = new Label();
            lblNote.Location = new Point(12, 160);
            lblNote.Size = new Size(328, 66);
            lblNote.ForeColor = Color.FromArgb(200, 222, 255);
            lblNote.Font = new Font("Segoe UI", 8.2F);
            mid.Controls.Add(lblNote);

            int py = 230;
            // Signal polarity + Port
            mid.Controls.Add(MakeLabel("Логика сигнала (порт):", 12, py, 220));
            mid.Controls.Add(MakeLabel("Порт (0-7):", 248, py, 92));
            cbPol = new ComboBox();
            cbPol.Location = new Point(12, py + 18);
            cbPol.Size = new Size(228, 22);
            cbPol.DropDownStyle = ComboBoxStyle.DropDownList;
            cbPol.BackColor = Color.FromArgb(22, 25, 32);
            cbPol.ForeColor = Color.White;
            cbPol.Items.Add("Касание=1, Отпуск=0 (Инверсия)");
            cbPol.Items.Add("Касание=0, Отпуск=1 (Прямой NC)");
            cbPol.SelectedIndex = 0;
            cbPol.SelectedIndexChanged += OnParamChanged;
            mid.Controls.Add(cbPol);

            tbPort = MakeTextBox("0", 248, py + 18, 92);
            mid.Controls.Add(tbPort);
            py += 46;

            // Ball diameter + Calib + Retract
            mid.Controls.Add(MakeLabel("Диаметр шарика D (мм):", 12, py, 165));
            tbBall = MakeTextBox("2.0", 12, py + 18, 90);
            mid.Controls.Add(tbBall);

            Button btnCalib = new Button();
            btnCalib.Text = "Калибр...";
            btnCalib.Location = new Point(106, py + 17);
            btnCalib.Size = new Size(68, 24);
            btnCalib.BackColor = Color.FromArgb(42, 74, 114);
            btnCalib.ForeColor = Color.White;
            btnCalib.FlatStyle = FlatStyle.Flat;
            btnCalib.Font = new Font("Segoe UI", 8F);
            btnCalib.Click += BtnCalib_Click;
            mid.Controls.Add(btnCalib);

            mid.Controls.Add(MakeLabel("Отскок от стенки (мм):", 182, py, 158));
            tbRet = MakeTextBox("2.0", 182, py + 18, 158);
            mid.Controls.Add(tbRet);
            py += 46;

            AddFieldPairText(mid, "XY быстрый (мм/мин):", "150", out tbFast, "XY точный (мм/мин):", "25", out tbSlow, py);
            py += 46;

            AddFieldPairText(mid, "Z быстрый (ход 1.5!):", "80", out tbZFast, "Z точный (мм/мин):", "15", out tbZSlow, py);
            py += 46;

            AddFieldPairText(mid, "Переезд F XY (мм/мин):", "500", out tbMove, "Безопасн. подъём Z (мм):", "5.0", out tbZSafe, py);
            py += 50;

            // Dynamic: Surface Z offset
            pnlSurfZ = new Panel();
            pnlSurfZ.Location = new Point(10, py);
            pnlSurfZ.Size = new Size(332, 48);
            Label lzoff = MakeLabel("Координата Z на поверхности (0 или толщ. подкладки, мм):", 2, 0, 326);
            tbZOffset = MakeTextBox("0.0", 2, 18, 154);
            pnlSurfZ.Controls.Add(lzoff);
            pnlSurfZ.Controls.Add(tbZOffset);
            mid.Controls.Add(pnlSurfZ);

            // Dynamic: Corner Shift
            pnlShift = new Panel();
            pnlShift.Location = new Point(10, py);
            pnlShift.Size = new Size(332, 50);
            Label ls = MakeLabel("Смещение вдоль кромки для обхода угла (мм):", 2, 0, 326);
            tbShift = MakeTextBox("15.0", 2, 18, 154);
            pnlShift.Controls.Add(ls);
            pnlShift.Controls.Add(tbShift);
            mid.Controls.Add(pnlShift);

            // Dynamic: Align Step
            pnlAlign = new Panel();
            pnlAlign.Location = new Point(10, py);
            pnlAlign.Size = new Size(332, 52);
            Label la = MakeLabel("Шаг между точками вдоль кромки (мм, можно -100):", 2, 0, 326);
            tbAlignStep = MakeTextBox("100.0", 2, 18, 154);
            pnlAlign.Controls.Add(la);
            pnlAlign.Controls.Add(tbAlignStep);
            mid.Controls.Add(pnlAlign);

            // Dynamic: Outer Dims + Probe Z First
            pnlOuter = new Panel();
            pnlOuter.Location = new Point(10, py);
            pnlOuter.Size = new Size(332, 174);
            lblWx = MakeLabel("Ширина X (мм):", 2, 0, 154);
            tbWx = MakeTextBox("40.0", 2, 18, 154);
            lblWy = MakeLabel("Ширина Y (мм):", 172, 0, 154);
            tbWy = MakeTextBox("40.0", 172, 18, 154);
            Label lclr = MakeLabel("Запас за габарит (мм):", 2, 46, 154);
            tbClr = MakeTextBox("10.0", 2, 64, 154);
            Label lzd = MakeLabel("Опускание Z вниз (мм):", 172, 46, 154);
            tbZdown = MakeTextBox("8.0", 172, 64, 154);
            Label lzf = MakeLabel("Подача по Z переезда (мм/мин):", 2, 92, 220);
            tbZf = MakeTextBox("200", 2, 110, 154);
            chkProbeZFirst = new CheckBox();
            chkProbeZFirst.Text = "Сначала найти Z=0 (верх детали, затем XY)";
            chkProbeZFirst.Checked = false;
            chkProbeZFirst.Location = new Point(2, 140);
            chkProbeZFirst.Size = new Size(326, 24);
            chkProbeZFirst.ForeColor = Color.FromArgb(255, 215, 130);
            chkProbeZFirst.CheckedChanged += OnParamChanged;
            pnlOuter.Controls.AddRange(new Control[] { lblWx, tbWx, lblWy, tbWy, lclr, tbClr, lzd, tbZdown, lzf, tbZf, chkProbeZFirst });
            mid.Controls.Add(pnlOuter);

            // Dynamic: Double pass
            pnlDouble = new Panel();
            pnlDouble.Location = new Point(10, py + 174);
            pnlDouble.Size = new Size(332, 28);
            chkDouble = new CheckBox();
            chkDouble.Text = "Двойной проход X->Y->X->Y (круглые)";
            chkDouble.Checked = true;
            chkDouble.Location = new Point(2, 2);
            chkDouble.Size = new Size(326, 22);
            chkDouble.CheckedChanged += OnParamChanged;
            pnlDouble.Controls.Add(chkDouble);
            mid.Controls.Add(pnlDouble);

            // Dynamic: No Zero (for Edge / Surface Z alignment)
            pnlNoZero = new Panel();
            pnlNoZero.Location = new Point(10, py + 48);
            pnlNoZero.Size = new Size(332, 32);
            chkNoZero = new CheckBox();
            chkNoZero.Text = "Не обнулять координаты (для выравнивания)";
            chkNoZero.Checked = false;
            chkNoZero.Location = new Point(2, 2);
            chkNoZero.Size = new Size(326, 24);
            chkNoZero.CheckedChanged += OnParamChanged;
            pnlNoZero.Controls.Add(chkNoZero);
            mid.Controls.Add(pnlNoZero);

            // RIGHT PANEL: Output & Save
            Panel right = new Panel();
            right.Location = new Point(730, 10);
            right.Size = new Size(334, 700);
            right.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            right.BackColor = Color.FromArgb(38, 43, 54);
            this.Controls.Add(right);

            Label lfn = MakeLabel("Имя файла (сохраняется рядом с программой):", 12, 10, 308);
            tbFileName = MakeTextBox("probe.nc", 12, 28, 308);
            tbFileName.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            Button btnSave = new Button();
            btnSave.Text = "Сохранить в probe.nc";
            btnSave.Location = new Point(12, 56);
            btnSave.Size = new Size(308, 34);
            btnSave.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            btnSave.BackColor = Color.FromArgb(35, 134, 54);
            btnSave.ForeColor = Color.White;
            btnSave.FlatStyle = FlatStyle.Flat;
            btnSave.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            btnSave.Click += BtnSave_Click;

            Button btnLoadNc = new Button();
            btnLoadNc.Text = "Сохранить и открыть в NcStudio";
            btnLoadNc.Location = new Point(12, 95);
            btnLoadNc.Size = new Size(308, 32);
            btnLoadNc.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            btnLoadNc.BackColor = Color.FromArgb(31, 92, 168);
            btnLoadNc.ForeColor = Color.White;
            btnLoadNc.FlatStyle = FlatStyle.Flat;
            btnLoadNc.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            btnLoadNc.Click += BtnLoadNc_Click;

            Button btnCopy = new Button();
            btnCopy.Text = "Скопировать G-код в буфер";
            btnCopy.Location = new Point(12, 132);
            btnCopy.Size = new Size(308, 26);
            btnCopy.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            btnCopy.BackColor = Color.FromArgb(50, 58, 74);
            btnCopy.ForeColor = Color.White;
            btnCopy.FlatStyle = FlatStyle.Flat;
            btnCopy.Click += BtnCopy_Click;

            lblStatus = new Label();
            lblStatus.Location = new Point(12, 162);
            lblStatus.Size = new Size(308, 20);
            lblStatus.ForeColor = Color.FromArgb(126, 231, 135);

            tbCode = new TextBox();
            tbCode.Location = new Point(12, 184);
            tbCode.Size = new Size(308, 502);
            tbCode.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            tbCode.Multiline = true;
            tbCode.ReadOnly = true;
            tbCode.ScrollBars = ScrollBars.Vertical;
            tbCode.Font = new Font("Consolas", 8.8F);
            tbCode.BackColor = Color.FromArgb(17, 20, 26);
            tbCode.ForeColor = Color.FromArgb(166, 227, 161);

            right.Controls.AddRange(new Control[] { lfn, tbFileName, btnSave, btnLoadNc, btnCopy, lblStatus, tbCode });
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
            b.Size = new Size(w, 27);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Color.FromArgb(65, 76, 98);
            b.BackColor = Color.FromArgb(46, 53, 68);
            b.ForeColor = Color.White;
            b.Font = new Font("Segoe UI", 8.0F);
            b.Click += delegate(object s, EventArgs e) { SelectMode((string)((Button)s).Tag); };
            modeButtons[id] = b;
            return b;
        }

        private int AddButtonPair(Panel p, string id1, string id2, int y)
        {
            p.Controls.Add(MakeModeBtn(id1, 8, y, 155));
            p.Controls.Add(MakeModeBtn(id2, 169, y, 155));
            return y + 30;
        }

        private int AddButtonFull(Panel p, string id, int y)
        {
            p.Controls.Add(MakeModeBtn(id, 8, y, 316));
            return y + 30;
        }

        private Label MakeLabel(string txt, int x, int y, int w)
        {
            Label l = new Label();
            l.Text = txt; l.Location = new Point(x, y); l.Size = new Size(w, 16);
            l.ForeColor = Color.FromArgb(185, 195, 212);
            l.Font = new Font("Segoe UI", 8.2F);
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
            p.Controls.Add(MakeLabel(l1, 12, y, 162));
            tb1 = MakeTextBox(v1, 12, y + 18, 162);
            p.Controls.Add(tb1);
            p.Controls.Add(MakeLabel(l2, 182, y, 158));
            tb2 = MakeTextBox(v2, 182, y + 18, 158);
            p.Controls.Add(tb2);
        }

        private void SelectMode(string mode)
        {
            currentMode = mode;
            foreach (KeyValuePair<string, Button> kv in modeButtons)
            {
                bool active = (kv.Key == mode);
                kv.Value.BackColor = active ? Color.FromArgb(31, 92, 168) : Color.FromArgb(46, 53, 68);
                kv.Value.Font = new Font("Segoe UI", 8.0F, active ? FontStyle.Bold : FontStyle.Regular);
            }
            lblNote.Text = modes[mode].Note;
            pnlShift.Visible = mode.StartsWith("oc_");
            pnlAlign.Visible = mode.StartsWith("align_");
            pnlSurfZ.Visible = (mode == "surf_z");
            bool isOuter = (mode == "out_x" || mode == "out_y" || mode == "out_xy");
            pnlOuter.Visible = isOuter;
            if (isOuter)
            {
                lblWx.Visible = tbWx.Visible = (mode != "out_y");
                lblWy.Visible = tbWy.Visible = (mode != "out_x");
            }
            pnlDouble.Visible = (mode == "in_xy" || mode == "out_xy");
            pnlNoZero.Visible = (mode.StartsWith("edge_") || mode == "surf_z");
            picDiagram.Invalidate();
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

        private string ProbeBlock(string axis, int dir, bool hitIsOne, int portNum)
        {
            string port = (axis == "X") ? "I" : ((axis == "Y") ? "J" : "K");
            string pol  = (axis == "X") ? "P" : ((axis == "Y") ? "Q" : "H");
            string fastVar = (axis == "Z") ? "#13" : "#3";
            string slowVar = (axis == "Z") ? "#14" : "#4";
            string relFinal = (axis == "Z") ? "10" : "15";
            string hit = hitIsOne ? "1" : "0";
            string rel = hitIsOne ? "0" : "1";
            string s = (dir > 0) ? "" : "-";
            string o = (dir > 0) ? "-" : "";
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("G04 P10");
            sb.AppendLine("M802 P196609");
            sb.AppendLine("G04 P10");
            sb.AppendLine("G904 " + axis + "=" + s + fastVar + " " + port + portNum + " " + pol + hit);
            sb.AppendLine("G04 P50");
            sb.AppendLine("G904 " + axis + "=" + o + slowVar + " " + port + portNum + " " + pol + rel);
            sb.AppendLine("G04 P10");
            sb.AppendLine("M802 P196608");
            sb.AppendLine("G04 P10");
            sb.AppendLine("G91 G01 " + axis + "=" + o + "#6 F=#5");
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
            return sb.ToString();
        }

        private void UpdateCode()
        {
            if (tbCode == null) return;
            bool hitIsOne = (cbPol.SelectedIndex == 0);
            int portNum = ParsePort();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("' ============================================================");
            sb.AppendLine("' NcStudio 5.5.60 - 3D Probe Macro (XY + Z, 1.5mm Z travel safe)");
            sb.AppendLine("' Mode: " + modes[currentMode].EnName);
            sb.AppendLine("' Signal: Port " + portNum + ", Hit=" + (hitIsOne ? "1" : "0") + ", Release=" + (hitIsOne ? "0" : "1"));
            sb.AppendLine("' ============================================================");
            sb.AppendLine("#1=" + Fmt(ParseD(tbBall, 2.0)) + "   ' Stylus ball diameter (mm)");
            sb.AppendLine("#2=#1/2  ' Ball radius (mm)");
            sb.AppendLine("#3=" + Fmt(ParseD(tbFast, 150)) + "   ' XY fast probe speed (mm/min)");
            sb.AppendLine("#4=" + Fmt(ParseD(tbSlow, 25)) + "    ' XY slow probe speed (mm/min)");
            sb.AppendLine("#5=" + Fmt(ParseD(tbMove, 500)) + "   ' XY travel feedrate (mm/min)");
            sb.AppendLine("#6=" + Fmt(ParseD(tbRet, 2.0)) + "   ' Retract distance after touch (mm)");
            sb.AppendLine("#13=" + Fmt(ParseD(tbZFast, 80)) + "  ' Z fast probe speed (mm/min, safe for 1.5mm stroke)");
            sb.AppendLine("#14=" + Fmt(ParseD(tbZSlow, 15)) + "  ' Z slow probe speed (mm/min)");
            sb.AppendLine("#16=" + Fmt(ParseD(tbZSafe, 5.0)) + " ' Safe Z height above surface (mm)");
            sb.AppendLine("");
            sb.AppendLine("' Safety: stop spindle if running");
            sb.AppendLine("G906");
            sb.AppendLine("IF(#SSOUTPORT24) M5; G04 P3000;");
            sb.AppendLine("G90");
            sb.AppendLine("");

            if (currentMode == "surf_z")
            {
                sb.AppendLine("#8=" + Fmt(ParseD(tbZf, 200)) + "   ' Z move feedrate (mm/min)");
                sb.AppendLine("#15=" + Fmt(ParseD(tbZOffset, 0.0)) + " ' Z surface coordinate / gauge height (mm)");
                sb.AppendLine(ProbeBlock("Z", -1, hitIsOne, portNum));
                if (!chkNoZero.Checked)
                    sb.AppendLine("G92 Z=#15");
                else
                    sb.AppendLine("' Z zeroing disabled (height check mode)");
                sb.AppendLine("G91 G01 Z=#16 F=#8");
                sb.AppendLine("G90");
            }
            else if (currentMode.StartsWith("edge_"))
            {
                string axis = (currentMode == "edge_xp" || currentMode == "edge_xm") ? "X" : "Y";
                int dir = (currentMode == "edge_xp" || currentMode == "edge_yp") ? 1 : -1;
                sb.AppendLine(ProbeBlock(axis, dir, hitIsOne, portNum));
                if (!chkNoZero.Checked)
                    sb.AppendLine("G92 " + axis + "=" + (dir > 0 ? "-#2" : "#2"));
                else
                    sb.AppendLine("' Zeroing disabled (alignment / check mode)");
                sb.AppendLine("G91 G01 " + axis + "=" + (dir > 0 ? "-#6" : "#6") + " F=#5");
                sb.AppendLine("G90");
            }
            else if (currentMode.StartsWith("oc_"))
            {
                int dx = (currentMode == "oc_xm_ym" || currentMode == "oc_xm_yp") ? 1 : -1;
                int dy = (currentMode == "oc_xm_ym" || currentMode == "oc_xp_ym") ? 1 : -1;
                string sx = dx > 0 ? "" : "-", osx = dx > 0 ? "-" : "";
                string sy = dy > 0 ? "" : "-", osy = dy > 0 ? "-" : "";
                sb.AppendLine("#8=" + Fmt(ParseD(tbShift, 15.0)) + "  ' Shift along edge (mm)");
                sb.AppendLine("");
                sb.AppendLine("G91 G01 Y=" + sy + "#8 F=#5");
                sb.AppendLine("G90");
                sb.AppendLine(ProbeBlock("X", dx, hitIsOne, portNum));
                sb.AppendLine("G92 X=" + osx + "#2");
                sb.AppendLine("G91 G01 X=" + osx + "#6 F=#5");
                sb.AppendLine("G91 G01 Y=" + osy + "#8 F=#5");
                sb.AppendLine("G90 G01 X=" + sx + "#8 F=#5");
                sb.AppendLine(ProbeBlock("Y", dy, hitIsOne, portNum));
                sb.AppendLine("G92 Y=" + osy + "#2");
                sb.AppendLine("G91 G01 Y=" + osy + "#6 F=#5");
                sb.AppendLine("G90");
            }
            else if (currentMode.StartsWith("ic_"))
            {
                int dx = (currentMode == "ic_xm_ym" || currentMode == "ic_xm_yp") ? -1 : 1;
                int dy = (currentMode == "ic_xm_ym" || currentMode == "ic_xp_ym") ? -1 : 1;
                string osx = dx > 0 ? "-" : "", osy = dy > 0 ? "-" : "";
                sb.AppendLine(ProbeBlock("X", dx, hitIsOne, portNum));
                sb.AppendLine("G92 X=" + osx + "#2");
                sb.AppendLine("G91 G01 X=" + osx + "#6 F=#5");
                sb.AppendLine("G90");
                sb.AppendLine(ProbeBlock("Y", dy, hitIsOne, portNum));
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
                        sb.AppendLine(ProbeBlock("X", -1, hitIsOne, portNum));
                        sb.AppendLine("#20=#SSCURWORKCOOR0");
                        sb.AppendLine("G91 G01 X=#6 F=#5");
                        sb.AppendLine("G90");
                        sb.AppendLine(ProbeBlock("X", 1, hitIsOne, portNum));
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
                        sb.AppendLine(ProbeBlock("Y", -1, hitIsOne, portNum));
                        sb.AppendLine("#23=#SSCURWORKCOOR1");
                        sb.AppendLine("G91 G01 Y=#6 F=#5");
                        sb.AppendLine("G90");
                        sb.AppendLine(ProbeBlock("Y", 1, hitIsOne, portNum));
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
                bool probeZ = chkProbeZFirst.Checked;
                sb.AppendLine("#7=" + Fmt(ParseD(tbZdown, 8.0)) + "   ' Z drop depth below surface/safe height (mm)");
                sb.AppendLine("#8=" + Fmt(ParseD(tbZf, 200)) + "   ' Z move feedrate (mm/min)");
                sb.AppendLine("#12=" + Fmt(ParseD(tbClr, 10.0)) + " ' Side clearance outside part (mm)");
                if (currentMode != "out_y") { sb.AppendLine("#10=" + Fmt(ParseD(tbWx, 40.0)) + " ' Approx width X"); sb.AppendLine("#30=(#10/2)+#12"); }
                if (currentMode != "out_x") { sb.AppendLine("#11=" + Fmt(ParseD(tbWy, 40.0)) + " ' Approx width Y"); sb.AppendLine("#31=(#11/2)+#12"); }
                if (currentMode == "out_xy") sb.AppendLine("G92 X0 Y0");
                else if (currentMode == "out_x") sb.AppendLine("G92 X0");
                else sb.AppendLine("G92 Y0");

                if (probeZ)
                {
                    sb.AppendLine("");
                    sb.AppendLine("' === STEP 0: Find Z=0 on top surface ===");
                    sb.AppendLine(ProbeBlock("Z", -1, hitIsOne, portNum));
                    sb.AppendLine("G92 Z0");
                    sb.AppendLine("G90 G01 Z=#16 F=#8");
                    sb.AppendLine("");
                }

                string zDropCmd = probeZ ? "G90 G01 Z=-#7 F=#8" : "G91 G01 Z=-#7 F=#8";
                string zRiseCmd = probeZ ? "G90 G01 Z=#16 F=#8" : "G91 G01 Z=#7 F=#8";

                int passes = (currentMode == "out_xy" && chkDouble.Checked) ? 2 : 1;
                for (int p = 1; p <= passes; p++)
                {
                    if (currentMode != "out_y")
                    {
                        sb.AppendLine("' === OUTER X (Pass " + p + ") ===");
                        sb.AppendLine("G90 G01 X=-#30 F=#5");
                        sb.AppendLine(zDropCmd);
                        sb.AppendLine("G90");
                        sb.AppendLine(ProbeBlock("X", 1, hitIsOne, portNum));
                        sb.AppendLine("#20=#SSCURWORKCOOR0");
                        sb.AppendLine("G91 G01 X=-#6 F=#5");
                        sb.AppendLine(zRiseCmd);
                        sb.AppendLine("G90");
                        sb.AppendLine("G90 G01 X=#30 F=#5");
                        sb.AppendLine(zDropCmd);
                        sb.AppendLine("G90");
                        sb.AppendLine(ProbeBlock("X", -1, hitIsOne, portNum));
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
                        sb.AppendLine(ProbeBlock("Y", 1, hitIsOne, portNum));
                        sb.AppendLine("#23=#SSCURWORKCOOR1");
                        sb.AppendLine("G91 G01 Y=-#6 F=#5");
                        sb.AppendLine(zRiseCmd);
                        sb.AppendLine("G90");
                        sb.AppendLine("G90 G01 Y=#31 F=#5");
                        sb.AppendLine(zDropCmd);
                        sb.AppendLine("G90");
                        sb.AppendLine(ProbeBlock("Y", -1, hitIsOne, portNum));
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
                sb.AppendLine(ProbeBlock(ax, -1, hitIsOne, portNum));
                sb.AppendLine("G92 " + ax + "=#1+#6");
                sb.AppendLine("G91 G01 " + ax + "=#6 F=#5");
                sb.AppendLine("G90");
                sb.AppendLine(ProbeBlock(ax, 1, hitIsOne, portNum));
                sb.AppendLine("G91 G01 " + ax + "=-#6 F=#5");
                sb.AppendLine("G90");
            }
            else if (currentMode == "circ_3pt_yp" || currentMode == "circ_3pt_ym")
            {
                int yDir = (currentMode == "circ_3pt_yp") ? 1 : -1;
                sb.AppendLine("' 3-Point Circle Center: P1(-X), P2(+X), P3(" + (yDir > 0 ? "+Y" : "-Y") + ")");
                sb.AppendLine("G92 X0 Y0");
                sb.AppendLine("' Point 1: -X");
                sb.AppendLine(ProbeBlock("X", -1, hitIsOne, portNum));
                sb.AppendLine("#20=#SSCURWORKCOOR0");
                sb.AppendLine("G90 G01 X0 F=#5");
                sb.AppendLine("' Point 2: +X");
                sb.AppendLine(ProbeBlock("X", 1, hitIsOne, portNum));
                sb.AppendLine("#21=#SSCURWORKCOOR0");
                sb.AppendLine("G90 G01 X0 F=#5");
                sb.AppendLine("' Point 3: " + (yDir > 0 ? "+Y" : "-Y"));
                sb.AppendLine(ProbeBlock("Y", yDir, hitIsOne, portNum));
                sb.AppendLine("#22=#SSCURWORKCOOR1");
                sb.AppendLine("G91 G01 Y=" + (yDir > 0 ? "-#6" : "#6") + " F=#5");
                sb.AppendLine("G90");
                sb.AppendLine("' Exact circumcenter: Xc=(x1+x2)/2, Yc=(y3*y3 + x1*x2)/(2*y3)");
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
                sb.AppendLine("' Point 1");
                sb.AppendLine(ProbeBlock(pAx, 1, hitIsOne, portNum));
                sb.AppendLine("G92 " + pAx + "=#6");
                sb.AppendLine("G91 G01 " + pAx + "=-#6 F=#5");
                sb.AppendLine("' Move along edge to Point 2");
                sb.AppendLine("G91 G01 " + sAx + "=#9 F=#5");
                sb.AppendLine("G90");
                sb.AppendLine("' Point 2 (no G92)");
                sb.AppendLine(ProbeBlock(pAx, 1, hitIsOne, portNum));
                sb.AppendLine("G91 G01 " + pAx + "=-#6 F=#5");
                sb.AppendLine("G90");
            }

            sb.AppendLine("M30");
            tbCode.Text = sb.ToString();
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

        private void BtnLoadNc_Click(object sender, EventArgs e)
        {
            try
            {
                string fullPath = SaveProbeFile();
                Process[] procs = Process.GetProcessesByName("NcStudio");
                if (procs == null || procs.Length == 0)
                {
                    lblStatus.Text = "Сохранено (NcStudio не запущена)";
                    MessageBox.Show("Файл сохранен:\r\n" + fullPath + "\r\n\r\nОкно NcStudio не найдено. Откройте NcStudio и загрузите файл вручную.", "NcStudio не найдена", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                IntPtr hwnd = procs[0].MainWindowHandle;
                if (hwnd == IntPtr.Zero)
                {
                    lblStatus.Text = "Сохранено (нет главного окна NcStudio)";
                    return;
                }

                if (IsIconic(hwnd)) ShowWindow(hwnd, 9); // SW_RESTORE
                SetForegroundWindow(hwnd);
                Thread.Sleep(150);

                // Put path in clipboard to avoid keyboard layout issues
                Clipboard.SetText(fullPath);
                // MFC standard ID_FILE_OPEN = 0xE101 via WM_COMMAND (0x0111) - independent of keyboard layout
                PostMessage(hwnd, 0x0111, (IntPtr)0xE101, IntPtr.Zero);
                Thread.Sleep(500);
                SendKeys.SendWait("^v");
                Thread.Sleep(150);
                SendKeys.SendWait("{ENTER}");
                lblStatus.Text = "Отправлено в NcStudio (проверьте и жмите Start)";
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
                    "move=" + tbMove.Text, "ret=" + tbRet.Text,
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

            int cx = 164, cy = 72;
            string m = currentMode;

            if (m == "surf_z")
            {
                // Side view: probe above workpiece moving down to Z=0
                g.FillRectangle(partBrush, cx - 80, 74, 160, 44);
                g.DrawRectangle(partPen, cx - 80, 74, 160, 44);
                g.DrawLine(dashPen, cx, 32, cx, 70);
                DrawProbe(g, cx, 28);
                DrawZero(g, zeroPen, cx, 74);
                g.DrawString("Вид сбоку: Z- вниз до Z0", new Font("Segoe UI", 8F, FontStyle.Bold), Brushes.Gold, cx - 72, 8);
            }
            else if (m == "edge_xp") { g.FillRectangle(partBrush, cx, 22, 100, 100); g.DrawRectangle(partPen, cx, 22, 100, 100); g.DrawLine(dashPen, cx - 55, cy, cx - 6, cy); DrawProbe(g, cx - 55, cy); DrawZero(g, zeroPen, cx, cy); }
            else if (m == "edge_xm") { g.FillRectangle(partBrush, cx - 100, 22, 100, 100); g.DrawRectangle(partPen, cx - 100, 22, 100, 100); g.DrawLine(dashPen, cx + 55, cy, cx + 6, cy); DrawProbe(g, cx + 55, cy); DrawZero(g, zeroPen, cx, cy); }
            else if (m == "edge_yp") { g.FillRectangle(partBrush, cx - 60, 16, 120, 56); g.DrawRectangle(partPen, cx - 60, 16, 120, 56); g.DrawLine(dashPen, cx, cy + 48, cx, cy + 6); DrawProbe(g, cx, cy + 48); DrawZero(g, zeroPen, cx, cy); }
            else if (m == "edge_ym") { g.FillRectangle(partBrush, cx - 60, cy, 120, 56); g.DrawRectangle(partPen, cx - 60, cy, 120, 56); g.DrawLine(dashPen, cx, cy - 48, cx, cy - 6); DrawProbe(g, cx, cy - 48); DrawZero(g, zeroPen, cx, cy); }
            else if (m.StartsWith("oc_"))
            {
                g.FillRectangle(partBrush, cx - 55, cy - 40, 110, 80); g.DrawRectangle(partPen, cx - 55, cy - 40, 110, 80);
                if (m == "oc_xm_ym") { DrawProbe(g, cx - 80, cy + 54); DrawZero(g, zeroPen, cx - 55, cy + 40); }
                if (m == "oc_xm_yp") { DrawProbe(g, cx - 80, cy - 54); DrawZero(g, zeroPen, cx - 55, cy - 40); }
                if (m == "oc_xp_ym") { DrawProbe(g, cx + 80, cy + 54); DrawZero(g, zeroPen, cx + 55, cy + 40); }
                if (m == "oc_xp_yp") { DrawProbe(g, cx + 80, cy - 54); DrawZero(g, zeroPen, cx + 55, cy - 40); }
            }
            else if (m.StartsWith("ic_"))
            {
                g.FillRectangle(partBrush, cx - 80, 14, 160, 116); g.DrawRectangle(partPen, cx - 80, 14, 160, 116);
                g.FillRectangle(bgBrush, cx - 58, 30, 116, 84); g.DrawRectangle(partPen, cx - 58, 30, 116, 84);
                if (m == "ic_xm_ym") { DrawProbe(g, cx - 34, cy + 20); DrawZero(g, zeroPen, cx - 58, cy + 42); }
                if (m == "ic_xm_yp") { DrawProbe(g, cx - 34, cy - 20); DrawZero(g, zeroPen, cx - 58, cy - 42); }
                if (m == "ic_xp_ym") { DrawProbe(g, cx + 34, cy + 20); DrawZero(g, zeroPen, cx + 58, cy + 42); }
                if (m == "ic_xp_yp") { DrawProbe(g, cx + 34, cy - 20); DrawZero(g, zeroPen, cx + 58, cy - 42); }
            }
            else if (m == "in_xy")
            {
                g.FillRectangle(partBrush, cx - 75, 14, 150, 116); g.DrawRectangle(partPen, cx - 75, 14, 150, 116);
                g.FillEllipse(bgBrush, cx - 42, cy - 42, 84, 84); g.DrawEllipse(partPen, cx - 42, cy - 42, 84, 84);
                g.DrawLine(dashPen, cx - 38, cy, cx + 38, cy); g.DrawLine(dashPen, cx, cy - 38, cx, cy + 38);
                DrawProbe(g, cx, cy); DrawZero(g, zeroPen, cx, cy);
            }
            else if (m == "in_x" || m == "meas_x")
            {
                g.FillRectangle(partBrush, cx - 85, 20, 170, 104); g.DrawRectangle(partPen, cx - 85, 20, 170, 104);
                g.FillRectangle(bgBrush, cx - 45, 20, 90, 104); g.DrawRectangle(partPen, cx - 45, 20, 90, 104);
                g.DrawLine(dashPen, cx - 40, cy, cx + 40, cy); DrawProbe(g, cx, cy);
                if (m == "in_x") DrawZero(g, zeroPen, cx, cy);
                else g.DrawString("<-- D / Width -->", new Font("Segoe UI", 8F, FontStyle.Bold), Brushes.Gold, cx - 44, cy - 24);
            }
            else if (m == "in_y" || m == "meas_y")
            {
                g.FillRectangle(partBrush, cx - 85, 20, 170, 104); g.DrawRectangle(partPen, cx - 85, 20, 170, 104);
                g.FillRectangle(bgBrush, cx - 85, cy - 32, 170, 64); g.DrawRectangle(partPen, cx - 85, cy - 32, 170, 64);
                g.DrawLine(dashPen, cx, cy - 28, cx, cy + 28); DrawProbe(g, cx, cy);
                if (m == "in_y") DrawZero(g, zeroPen, cx, cy);
                else g.DrawString("D / Width", new Font("Segoe UI", 8F, FontStyle.Bold), Brushes.Gold, cx + 10, cy - 8);
            }
            else if (m == "circ_3pt_yp" || m == "circ_3pt_ym")
            {
                g.FillRectangle(partBrush, cx - 75, 12, 150, 118); g.DrawRectangle(partPen, cx - 75, 12, 150, 118);
                g.FillEllipse(bgBrush, cx - 46, cy - 46, 92, 92); g.DrawEllipse(partPen, cx - 46, cy - 46, 92, 92);
                int py = (m == "circ_3pt_yp") ? cy + 14 : cy - 14;
                int yEnd = (m == "circ_3pt_yp") ? cy - 44 : cy + 44;
                g.DrawLine(dashPen, cx - 42, py, cx + 42, py);
                g.DrawLine(dashPen, cx, py, cx, yEnd);
                DrawProbe(g, cx, py); DrawZero(g, zeroPen, cx, cy);
            }
            else if (m == "align_yp")
            {
                g.FillRectangle(partBrush, cx - 90, 18, 180, 48); g.DrawRectangle(partPen, cx - 90, 18, 180, 48);
                g.DrawLine(dashPen, cx - 55, 104, cx - 55, 68);
                g.DrawLine(dashPen, cx - 55, 104, cx + 55, 104);
                g.DrawLine(dashPen, cx + 55, 104, cx + 55, 68);
                DrawProbe(g, cx - 55, 104);
                g.DrawString("1", new Font("Segoe UI", 8F, FontStyle.Bold), Brushes.White, cx - 68, 70);
                g.DrawString("2", new Font("Segoe UI", 8F, FontStyle.Bold), Brushes.Gold, cx + 60, 70);
            }
            else if (m == "align_xp")
            {
                g.FillRectangle(partBrush, cx + 10, 16, 80, 108); g.DrawRectangle(partPen, cx + 10, 16, 80, 108);
                g.DrawLine(dashPen, cx - 40, 102, cx + 8, 102);
                g.DrawLine(dashPen, cx - 40, 102, cx - 40, 36);
                g.DrawLine(dashPen, cx - 40, 36, cx + 8, 36);
                DrawProbe(g, cx - 40, 102);
                g.DrawString("1", new Font("Segoe UI", 8F, FontStyle.Bold), Brushes.White, cx - 20, 105);
                g.DrawString("2", new Font("Segoe UI", 8F, FontStyle.Bold), Brushes.Gold, cx - 20, 20);
            }
            else if (m == "out_xy")
            {
                g.FillRectangle(partBrush, cx - 45, cy - 36, 90, 72); g.DrawRectangle(partPen, cx - 45, cy - 36, 90, 72);
                g.DrawLine(dashPen, cx - 78, cy, cx - 48, cy); g.DrawLine(dashPen, cx + 78, cy, cx + 48, cy);
                g.DrawLine(dashPen, cx, cy - 60, cx, cy - 39); g.DrawLine(dashPen, cx, cy + 60, cx, cy + 39);
                DrawProbe(g, cx, cy); DrawZero(g, zeroPen, cx, cy);
            }
            else if (m == "out_x")
            {
                g.FillRectangle(partBrush, cx - 45, 22, 90, 100); g.DrawRectangle(partPen, cx - 45, 22, 90, 100);
                g.DrawLine(dashPen, cx - 78, cy, cx - 48, cy); g.DrawLine(dashPen, cx + 78, cy, cx + 48, cy);
                DrawProbe(g, cx, cy); DrawZero(g, zeroPen, cx, cy);
            }
            else if (m == "out_y")
            {
                g.FillRectangle(partBrush, cx - 70, cy - 32, 140, 64); g.DrawRectangle(partPen, cx - 70, cy - 32, 140, 64);
                g.DrawLine(dashPen, cx, cy - 58, cx, cy - 35); g.DrawLine(dashPen, cx, cy + 58, cx, cy + 35);
                DrawProbe(g, cx, cy); DrawZero(g, zeroPen, cx, cy);
            }

            g.DrawString("Красный = старт щупа, Синий крест = ноль", new Font("Segoe UI", 7.5F), Brushes.LightSlateGray, 6, 128);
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
