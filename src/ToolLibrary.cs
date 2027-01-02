using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

namespace NcStudioProbeGen
{
    public class ToolPreset
    {
        public int Number = 1;
        public string Name = "Фреза Ø6";
        public ToolCategory Category = ToolCategory.FlatEndMill;
        public double Diameter = 6.0;
        public double TipDiameter = 0.0;
        public double Rpm = 12000.0;
        public double FeedXY = 600.0;
        public double FeedZ = 200.0;
        public double FeedEntry = 300.0;
        public double PassZ = 1.0;
        public double StepPct = 60.0;

        public ToolPreset Clone()
        {
            ToolPreset t = new ToolPreset();
            t.Number = Number;
            t.Name = Name;
            t.Category = Category;
            t.Diameter = Diameter;
            t.TipDiameter = TipDiameter;
            t.Rpm = Rpm;
            t.FeedXY = FeedXY;
            t.FeedZ = FeedZ;
            t.FeedEntry = FeedEntry;
            t.PassZ = PassZ;
            t.StepPct = StepPct;
            return t;
        }

        public string DisplayLabel()
        {
            return string.Format(CultureInfo.InvariantCulture, "T{0}: {1} (Ø{2:0.#})", Number, Name, Diameter);
        }

        public string Serialize()
        {
            string safeName = (Name ?? "").Replace("|", "/").Replace(";", ",").Replace("\r", " ").Replace("\n", " ");
            return string.Format(CultureInfo.InvariantCulture,
                "{0}|{1}|{2}|{3:0.###}|{4:0.###}|{5:0.#}|{6:0.#}|{7:0.#}|{8:0.#}|{9:0.###}|{10:0.#}",
                Number, safeName, (int)Category, Diameter, TipDiameter, Rpm, FeedXY, FeedZ, FeedEntry, PassZ, StepPct);
        }

        private static bool IsFinite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }

        public static ToolPreset Deserialize(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            string[] p = raw.Split('|');
            if (p.Length < 11) return null;
            ToolPreset t = new ToolPreset();
            int n;
            if (int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) t.Number = Math.Max(1, n);
            t.Name = p[1];
            int cat;
            if (int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out cat))
            {
                if (cat >= 0 && cat <= 3) t.Category = (ToolCategory)cat;
            }
            double v;
            if (double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out v) && IsFinite(v) && v > 0.05 && v <= 500.0) t.Diameter = v;
            if (double.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out v) && IsFinite(v) && v >= 0.0 && v <= 500.0) t.TipDiameter = v;
            if (double.TryParse(p[5], NumberStyles.Float, CultureInfo.InvariantCulture, out v) && IsFinite(v) && v >= 0.0 && v <= 100000.0) t.Rpm = v;
            if (double.TryParse(p[6], NumberStyles.Float, CultureInfo.InvariantCulture, out v) && IsFinite(v) && v > 0.0 && v <= 50000.0) t.FeedXY = v;
            if (double.TryParse(p[7], NumberStyles.Float, CultureInfo.InvariantCulture, out v) && IsFinite(v) && v > 0.0 && v <= 50000.0) t.FeedZ = v;
            if (double.TryParse(p[8], NumberStyles.Float, CultureInfo.InvariantCulture, out v) && IsFinite(v) && v > 0.0 && v <= 50000.0) t.FeedEntry = v;
            if (double.TryParse(p[9], NumberStyles.Float, CultureInfo.InvariantCulture, out v) && IsFinite(v) && v > 0.01 && v <= 500.0) t.PassZ = v;
            if (double.TryParse(p[10], NumberStyles.Float, CultureInfo.InvariantCulture, out v) && IsFinite(v) && v >= 5.0 && v <= 95.0) t.StepPct = v;
            return t;
        }
    }

    public class ToolLibrary
    {
        public List<ToolPreset> Tools = new List<ToolPreset>();

        public ToolLibrary()
        {
            ResetDefaults();
        }

        public void ResetDefaults()
        {
            Tools.Clear();
            Tools.Add(new ToolPreset { Number = 1, Name = "Концевая Ø6 (Al)", Category = ToolCategory.FlatEndMill, Diameter = 6.0, TipDiameter = 0.0, Rpm = 14000, FeedXY = 700, FeedZ = 220, FeedEntry = 350, PassZ = 1.0, StepPct = 60 });
            Tools.Add(new ToolPreset { Number = 2, Name = "Концевая Ø3 (чист.)", Category = ToolCategory.FlatEndMill, Diameter = 3.0, TipDiameter = 0.0, Rpm = 18000, FeedXY = 450, FeedZ = 150, FeedEntry = 220, PassZ = 0.5, StepPct = 45 });
            Tools.Add(new ToolPreset { Number = 3, Name = "Торцовая Ø20", Category = ToolCategory.FaceMill, Diameter = 20.0, TipDiameter = 0.0, Rpm = 9000, FeedXY = 900, FeedZ = 200, FeedEntry = 350, PassZ = 0.5, StepPct = 65 });
            Tools.Add(new ToolPreset { Number = 4, Name = "Фасочная 90° Ø6", Category = ToolCategory.ChamferMill90, Diameter = 6.0, TipDiameter = 0.5, Rpm = 14000, FeedXY = 500, FeedZ = 180, FeedEntry = 260, PassZ = 1.0, StepPct = 50 });
            Tools.Add(new ToolPreset { Number = 5, Name = "Сверло Ø5", Category = ToolCategory.Drill, Diameter = 5.0, TipDiameter = 0.0, Rpm = 4500, FeedXY = 300, FeedZ = 140, FeedEntry = 140, PassZ = 2.0, StepPct = 50 });
        }

        public ToolPreset FindByNumber(int num)
        {
            for (int i = 0; i < Tools.Count; i++)
                if (Tools[i].Number == num) return Tools[i];
            return null;
        }

        public int NextFreeNumber()
        {
            int max = 0;
            for (int i = 0; i < Tools.Count; i++)
                if (Tools[i].Number > max) max = Tools[i].Number;
            return max + 1;
        }

        public void SaveToDict(Dictionary<string, string> dst)
        {
            if (dst == null) return;
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < Tools.Count; i++)
            {
                if (i > 0) sb.Append(";");
                sb.Append(Tools[i].Serialize());
            }
            dst["tool_lib_v1"] = sb.ToString();
        }

        public void LoadFromDict(Dictionary<string, string> src)
        {
            if (src == null) return;
            string raw;
            if (!src.TryGetValue("tool_lib_v1", out raw) || string.IsNullOrEmpty(raw)) return;
            string[] items = raw.Split(';');
            List<ToolPreset> parsed = new List<ToolPreset>();
            for (int i = 0; i < items.Length; i++)
            {
                ToolPreset tp = ToolPreset.Deserialize(items[i]);
                if (tp != null) parsed.Add(tp);
            }
            if (parsed.Count > 0)
            {
                Tools.Clear();
                Tools.AddRange(parsed);
            }
        }
    }

    public class ToolLibraryDialog : Form
    {
        private ToolLibrary library;
        private ListBox lstTools;
        private GroupBox gb;
        private Button btnDel;
        private TextBox tbNum, tbName, tbD, tbTipD, tbRpm, tbFxy, tbFz, tbFent, tbPassZ, tbStepPct;
        private ComboBox cbCat;
        private Label lHint;
        private ToolTip tip;
        private Font dlgFont, hintFont, btnFont;
        private bool suppress = false;
        private static readonly Color InputBg = Color.FromArgb(16, 20, 27);
        private static readonly Color ErrorBg = Color.FromArgb(72, 28, 32);

        public ToolLibraryDialog(ToolLibrary lib)
        {
            library = lib;
            tip = new ToolTip();
            BuildUI();
            RefreshList(0);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (tip != null) { tip.Dispose(); tip = null; }
                if (dlgFont != null) { dlgFont.Dispose(); dlgFont = null; }
                if (hintFont != null) { hintFont.Dispose(); hintFont = null; }
                if (btnFont != null) { btnFont.Dispose(); btnFont = null; }
            }
            base.Dispose(disposing);
        }

        private void BuildUI()
        {
            this.Text = "Библиотека инструментов (фрезы и свёрла)";
            this.Size = new Size(640, 390);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.KeyPreview = true;
            this.BackColor = Color.FromArgb(22, 26, 34);
            this.ForeColor = Color.FromArgb(230, 236, 245);
            dlgFont = new Font("Segoe UI", 8.6F);
            hintFont = new Font("Segoe UI", 7.8F);
            btnFont = new Font("Segoe UI", 8.2F, FontStyle.Bold);
            this.Font = dlgFont;

            lstTools = new ListBox();
            lstTools.Location = new Point(12, 12);
            lstTools.Size = new Size(238, 286);
            lstTools.BackColor = Color.FromArgb(16, 20, 27);
            lstTools.ForeColor = Color.White;
            lstTools.BorderStyle = BorderStyle.FixedSingle;
            lstTools.AccessibleName = "Список инструментов";
            lstTools.SelectedIndexChanged += delegate {
                if (suppress) return;
                LoadSelectedToFields();
            };
            lstTools.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.KeyCode == Keys.Delete)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    DeleteSelectedTool();
                }
            };
            this.Controls.Add(lstTools);

            Button btnAdd = MakeBtn("+ Добавить", 12, 306, 86, Color.FromArgb(35, 118, 72));
            btnAdd.AccessibleName = "Добавить инструмент";
            btnAdd.Click += delegate {
                ToolPreset t = new ToolPreset();
                t.Number = library.NextFreeNumber();
                t.Name = "Новая фреза Ø6";
                library.Tools.Add(t);
                RefreshList(library.Tools.Count - 1);
            };
            btnDel = MakeBtn("Удалить", 104, 306, 74, Color.FromArgb(128, 46, 52));
            btnDel.AccessibleName = "Удалить выбранный инструмент";
            btnDel.Click += delegate { DeleteSelectedTool(); };
            Button btnReset = MakeBtn("Сброс", 184, 306, 66, Color.FromArgb(52, 62, 80));
            btnReset.AccessibleName = "Сбросить библиотеку к заводским настройкам";
            btnReset.Click += delegate {
                if (MessageBox.Show(this, "Сбросить библиотеку инструментов к заводским настройкам?\r\nВсе пользовательские правки будут потеряны.",
                    "Сброс библиотеки", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                library.ResetDefaults();
                RefreshList(0);
            };
            tip.SetToolTip(btnAdd, "Добавить новый инструмент в библиотеку");
            tip.SetToolTip(btnDel, "Удалить выбранный инструмент (Delete)");
            tip.SetToolTip(btnReset, "Восстановить стандартный набор фрез и свёрл");
            this.Controls.AddRange(new Control[] { btnAdd, btnDel, btnReset });

            gb = new GroupBox();
            gb.Text = "Параметры инструмента";
            gb.ForeColor = Color.FromArgb(135, 205, 255);
            gb.Location = new Point(262, 10);
            gb.Size = new Size(354, 288);
            gb.BackColor = Color.FromArgb(30, 36, 48);
            gb.AccessibleName = "Параметры выбранного инструмента";
            this.Controls.Add(gb);

            gb.Controls.Add(MakeLbl("Номер T:", 12, 26, 72));
            tbNum = MakeTb(88, 23, 60);
            gb.Controls.Add(MakeLbl("Название:", 12, 56, 72));
            tbName = MakeTb(88, 53, 250);

            gb.Controls.Add(MakeLbl("Тип:", 12, 86, 72));
            cbCat = new ComboBox();
            cbCat.DropDownStyle = ComboBoxStyle.DropDownList;
            cbCat.Location = new Point(88, 83);
            cbCat.Size = new Size(250, 22);
            cbCat.BackColor = Color.FromArgb(18, 22, 29);
            cbCat.ForeColor = Color.White;
            cbCat.Items.AddRange(new object[] { "Концевая", "Фасочная 90°", "Сверло", "Торцовая" });
            cbCat.SelectedIndexChanged += delegate { ApplyFieldsToSelected(); };
            gb.Controls.Add(cbCat);

            gb.Controls.Add(MakeLbl("Диаметр D:", 12, 120, 88));
            tbD = MakeTb(102, 117, 68);
            gb.Controls.Add(MakeLbl("Кончик d0:", 184, 120, 82));
            tbTipD = MakeTb(268, 117, 70);

            gb.Controls.Add(MakeLbl("Обороты S:", 12, 152, 88));
            tbRpm = MakeTb(102, 149, 68);
            gb.Controls.Add(MakeLbl("Подача Fxy:", 184, 152, 82));
            tbFxy = MakeTb(268, 149, 70);

            gb.Controls.Add(MakeLbl("Врезание Fz:", 12, 184, 88));
            tbFz = MakeTb(102, 181, 68);
            gb.Controls.Add(MakeLbl("Подвод F:", 184, 184, 82));
            tbFent = MakeTb(268, 181, 70);

            gb.Controls.Add(MakeLbl("Съём ap (Z):", 12, 216, 88));
            tbPassZ = MakeTb(102, 213, 68);
            gb.Controls.Add(MakeLbl("Шаг (% D):", 184, 216, 82));
            tbStepPct = MakeTb(268, 213, 70);

            lHint = new Label();
            lHint.Text = "Изменения сохраняются автоматически при вводе.\r\nПри выборе инструмента в операции режимы подставятся сами.";
            lHint.Location = new Point(12, 246);
            lHint.Size = new Size(328, 34);
            lHint.ForeColor = Color.FromArgb(155, 178, 208);
            lHint.Font = hintFont;
            gb.Controls.Add(lHint);

            tip.SetToolTip(tbTipD, "Диаметр плоского кончика (для фасочной/гравёра), мм");
            tip.SetToolTip(tbFent, "Подача плавного подвода/входа, мм/мин");
            tip.SetToolTip(tbPassZ, "Глубина съёма за один проход по Z (ap), мм");
            tip.SetToolTip(tbStepPct, "Боковой шаг перекрытия (% от диаметра D, 5..95%)");

            gb.Controls.AddRange(new Control[] { tbNum, tbName, tbD, tbTipD, tbRpm, tbFxy, tbFz, tbFent, tbPassZ, tbStepPct });

            Button btnOk = MakeBtn("Готово", 516, 306, 100, Color.FromArgb(31, 92, 168));
            btnOk.DialogResult = DialogResult.OK;
            this.Controls.Add(btnOk);
            this.AcceptButton = btnOk;
            this.CancelButton = btnOk;
        }

        private Label MakeLbl(string txt, int x, int y, int w)
        {
            Label l = new Label();
            l.Text = txt;
            l.Location = new Point(x, y);
            l.Size = new Size(w, 18);
            l.ForeColor = Color.FromArgb(205, 218, 236);
            return l;
        }

        private TextBox MakeTb(int x, int y, int w)
        {
            TextBox tb = new TextBox();
            tb.Location = new Point(x, y);
            tb.Size = new Size(w, 21);
            tb.BackColor = Color.FromArgb(16, 20, 27);
            tb.ForeColor = Color.White;
            tb.BorderStyle = BorderStyle.FixedSingle;
            tb.TextChanged += delegate { ApplyFieldsToSelected(); };
            return tb;
        }

        private Button MakeBtn(string txt, int x, int y, int w, Color bg)
        {
            Button b = new Button();
            b.Text = txt;
            b.Location = new Point(x, y);
            b.Size = new Size(w, 28);
            b.BackColor = bg;
            b.ForeColor = Color.White;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.Font = btnFont;
            return b;
        }

        private void RefreshList(int selectIdx)
        {
            suppress = true;
            lstTools.Items.Clear();
            for (int i = 0; i < library.Tools.Count; i++)
                lstTools.Items.Add(library.Tools[i].DisplayLabel());
            if (selectIdx >= 0 && selectIdx < lstTools.Items.Count)
                lstTools.SelectedIndex = selectIdx;
            suppress = false;
            LoadSelectedToFields();
        }

        private void DeleteSelectedTool()
        {
            int idx = lstTools.SelectedIndex;
            if (idx >= 0 && idx < library.Tools.Count)
            {
                library.Tools.RemoveAt(idx);
                RefreshList(Math.Min(idx, library.Tools.Count - 1));
            }
        }

        private void LoadSelectedToFields()
        {
            int idx = lstTools.SelectedIndex;
            if (idx < 0 || idx >= library.Tools.Count)
            {
                suppress = true;
                tbNum.Text = "";
                tbName.Text = "";
                cbCat.SelectedIndex = -1;
                tbD.Text = "";
                tbTipD.Text = "";
                tbRpm.Text = "";
                tbFxy.Text = "";
                tbFz.Text = "";
                tbFent.Text = "";
                tbPassZ.Text = "";
                tbStepPct.Text = "";
                tbNum.BackColor = InputBg;
                tbD.BackColor = InputBg;
                tbTipD.BackColor = InputBg;
                tbRpm.BackColor = InputBg;
                tbFxy.BackColor = InputBg;
                tbFz.BackColor = InputBg;
                tbFent.BackColor = InputBg;
                tbPassZ.BackColor = InputBg;
                tbStepPct.BackColor = InputBg;
                suppress = false;
                if (gb != null) gb.Enabled = false;
                if (btnDel != null) btnDel.Enabled = false;
                return;
            }
            if (gb != null) gb.Enabled = true;
            if (btnDel != null) btnDel.Enabled = true;
            ToolPreset t = library.Tools[idx];
            suppress = true;
            tbNum.Text = t.Number.ToString(CultureInfo.InvariantCulture);
            tbName.Text = t.Name;
            cbCat.SelectedIndex = Math.Max(0, Math.Min(3, (int)t.Category));
            tbD.Text = t.Diameter.ToString("0.###", CultureInfo.InvariantCulture);
            tbTipD.Text = t.TipDiameter.ToString("0.###", CultureInfo.InvariantCulture);
            tbRpm.Text = t.Rpm.ToString("0.#", CultureInfo.InvariantCulture);
            tbFxy.Text = t.FeedXY.ToString("0.#", CultureInfo.InvariantCulture);
            tbFz.Text = t.FeedZ.ToString("0.#", CultureInfo.InvariantCulture);
            tbFent.Text = t.FeedEntry.ToString("0.#", CultureInfo.InvariantCulture);
            tbPassZ.Text = t.PassZ.ToString("0.###", CultureInfo.InvariantCulture);
            tbStepPct.Text = t.StepPct.ToString("0.#", CultureInfo.InvariantCulture);
            suppress = false;
        }

        private void ApplyFieldsToSelected()
        {
            if (suppress) return;
            int idx = lstTools.SelectedIndex;
            if (idx < 0 || idx >= library.Tools.Count) return;
            ToolPreset t = library.Tools[idx];
            bool hasErr = false;
            int n;
            if (int.TryParse(tbNum.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n >= 1) { t.Number = n; tbNum.BackColor = InputBg; }
            else { tbNum.BackColor = ErrorBg; hasErr = true; }
            t.Name = tbName.Text.Trim();
            if (cbCat.SelectedIndex >= 0 && cbCat.SelectedIndex <= 3) t.Category = (ToolCategory)cbCat.SelectedIndex;
            t.Diameter = Math.Max(0.1, ParseD(tbD, t.Diameter, ref hasErr));
            t.TipDiameter = Math.Max(0.0, ParseD(tbTipD, t.TipDiameter, ref hasErr));
            t.Rpm = Math.Max(0.0, ParseD(tbRpm, t.Rpm, ref hasErr));
            t.FeedXY = Math.Max(1.0, ParseD(tbFxy, t.FeedXY, ref hasErr));
            t.FeedZ = Math.Max(1.0, ParseD(tbFz, t.FeedZ, ref hasErr));
            t.FeedEntry = Math.Max(1.0, ParseD(tbFent, t.FeedEntry, ref hasErr));
            t.PassZ = Math.Max(0.05, ParseD(tbPassZ, t.PassZ, ref hasErr));
            t.StepPct = Math.Max(5.0, Math.Min(95.0, ParseD(tbStepPct, t.StepPct, ref hasErr)));
            if (lHint != null)
            {
                lHint.ForeColor = hasErr ? Color.FromArgb(255, 138, 128) : Color.FromArgb(155, 178, 208);
                lHint.Text = hasErr
                    ? "Проверьте подсвеченные поля: введите корректное число."
                    : "Изменения сохраняются автоматически при вводе.\r\nПри выборе инструмента в операции режимы подставятся сами.";
            }

            suppress = true;
            lstTools.Items[idx] = t.DisplayLabel();
            suppress = false;
        }

        private static double ParseD(TextBox tb, double fallback, ref bool hasErr)
        {
            if (tb == null) return fallback;
            string s = (tb.Text ?? "").Trim().Replace(',', '.');
            double v;
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v))
            {
                tb.BackColor = InputBg;
                return v;
            }
            tb.BackColor = ErrorBg;
            hasErr = true;
            return fallback;
        }
    }
}
