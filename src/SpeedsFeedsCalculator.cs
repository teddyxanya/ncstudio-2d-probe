using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace NcStudioProbeGen
{
    public struct SpeedsFeedsResult
    {
        public int SpindleRpm;
        public double FeedXY;
        public double FeedZ;
        public double FeedEntry;
        public double PassZ;
        public double Vc;
        public double FzPerTooth;
    }

    public static class SpeedsFeedsCalculator
    {
        public static readonly string[] MaterialNames = new string[]
        {
            "Алюминий (Д16Т / АМг)",
            "Сталь (Ст3 / 45)",
            "Пластик (Акрил / ПОМ)",
            "Фанера / Дерево",
            "Латунь / Медь",
            "Нержавейка (AISI 304)",
            "Композит / Стеклотекстолит"
        };

        public static readonly string[] ToolTypeNames = new string[]
        {
            "Твёрдый сплав (без покрытия)",
            "Тв. сплав с покрытием (TiAlN/DLC)",
            "Быстрорез (HSS)",
            "Одноперая (Alu / Пластик)"
        };

        public static readonly string[] MachineRigidityNames = new string[]
        {
            "Настольный / Хобби (мягкий)",
            "Портальный средний",
            "Жёсткий промышленный"
        };

        /// <summary>
        /// Calculates practical CNC router / milling spindle RPM, XY/Z feeds, and stepdown ap.
        /// materialIdx: 0=Alu, 1=Steel, 2=Plastic, 3=Wood/Plywood, 4=Brass/Copper, 5=Stainless, 6=Composite/FR4.
        /// </summary>
        public static SpeedsFeedsResult Calculate(int materialIdx, double toolD, int flutes, int maxRpm)
        {
            return Calculate(materialIdx, toolD, flutes, maxRpm, 50.0, 0, 1);
        }

        public static SpeedsFeedsResult Calculate(int materialIdx, double toolD, int flutes, int maxRpm, double stepPct)
        {
            return Calculate(materialIdx, toolD, flutes, maxRpm, stepPct, 0, 1);
        }

        public static SpeedsFeedsResult Calculate(int materialIdx, double toolD, int flutes, int maxRpm, double stepPct, int toolTypeIdx, int rigidityIdx)
        {
            double d = Math.Max(0.5, toolD);
            int z = Math.Max(1, Math.Min(8, flutes));
            int rpmCap = Math.Max(800, maxRpm);

            double vc;        // m/min
            double fzBase6;   // chip load at D=6mm (mm/tooth)
            double apFactor;  // PassZ = apFactor * D
            double plungeRatio;

            switch (materialIdx)
            {
                case 1: // Steel
                    vc = 55.0;
                    fzBase6 = 0.015;
                    apFactor = 0.08;
                    plungeRatio = 0.20;
                    break;
                case 2: // Plastic
                    vc = 220.0;
                    fzBase6 = 0.045;
                    apFactor = 0.45;
                    plungeRatio = 0.35;
                    break;
                case 3: // Wood / Plywood
                    vc = 320.0;
                    fzBase6 = 0.065;
                    apFactor = 0.65;
                    plungeRatio = 0.40;
                    break;
                case 4: // Brass / Copper
                    vc = 110.0;
                    fzBase6 = 0.025;
                    apFactor = 0.15;
                    plungeRatio = 0.25;
                    break;
                case 5: // Stainless steel AISI 304
                    vc = 35.0;
                    fzBase6 = 0.012;
                    apFactor = 0.06;
                    plungeRatio = 0.18;
                    break;
                case 6: // Composite / FR4 / G10
                    vc = 140.0;
                    fzBase6 = 0.022;
                    apFactor = 0.25;
                    plungeRatio = 0.25;
                    break;
                default: // 0 = Aluminum D16T / AMg
                    vc = 180.0;
                    fzBase6 = 0.030;
                    apFactor = 0.20;
                    plungeRatio = 0.25;
                    break;
            }

            // Tool coating / material multiplier
            if (toolTypeIdx == 1) { vc *= 1.25; fzBase6 *= 1.05; }      // Coated carbide
            else if (toolTypeIdx == 2) { vc *= 0.45; fzBase6 *= 0.75; } // HSS
            else if (toolTypeIdx == 3) { z = 1; vc *= 1.15; fzBase6 *= 1.35; } // Single-flute

            // Machine rigidity multiplier
            if (rigidityIdx == 0) { apFactor *= 0.55; fzBase6 *= 0.75; }      // Hobby / light
            else if (rigidityIdx == 2) { apFactor *= 1.40; fzBase6 *= 1.20; } // Heavy industrial

            // Scale chip load proportionally with tool diameter (clamped for micro/large tools)
            double dScale = Math.Max(0.25, Math.Min(2.5, d / 6.0));
            double fz = fzBase6 * dScale;

            double rawRpm = (vc * 1000.0) / (Math.PI * d);
            int rpm = (int)(Math.Round(rawRpm / 500.0) * 500.0);
            if (rpm < 800) rpm = 800;
            if (rpm > rpmCap) rpm = rpmCap;

            // Radial chip thinning factor when stepover < 50% (clamped <= 1.5x)
            double rct = 1.0;
            double aeFrac = Math.Max(0.05, Math.Min(1.0, stepPct / 100.0));
            if (aeFrac < 0.5)
                rct = Math.Min(1.5, 1.0 / Math.Sqrt(Math.Max(0.1, 4.0 * aeFrac * (1.0 - aeFrac))));
            double effFz = fz * rct;

            double rawFxy = rpm * z * effFz;
            double fxy = Math.Max(60.0, Math.Round(rawFxy / 10.0) * 10.0);
            double fzPlunge = Math.Max(30.0, Math.Round((fxy * plungeRatio) / 10.0) * 10.0);
            double fEntry = Math.Max(40.0, Math.Round((fxy * 0.5) / 10.0) * 10.0);
            double ap = Math.Max(0.1, Math.Round(d * apFactor * 20.0) / 20.0);

            SpeedsFeedsResult r = new SpeedsFeedsResult();
            r.SpindleRpm = rpm;
            r.FeedXY = fxy;
            r.FeedZ = fzPlunge;
            r.FeedEntry = fEntry;
            r.PassZ = ap;
            r.Vc = Math.Round((Math.PI * d * rpm) / 1000.0, 1);
            r.FzPerTooth = Math.Round(fz, 4);
            return r;
        }

        public static bool ShowCalculatorDialog(IWin32Window owner, double initialToolD, out SpeedsFeedsResult result)
        {
            result = Calculate(0, initialToolD, 2, 24000);

            using (Form dlg = new Form())
            using (Font dlgFont = new Font("Segoe UI", 9.0F))
            using (Font monoFont = new Font("Consolas", 9.0F))
            using (Font boldFont = new Font("Segoe UI", 8.8F, FontStyle.Bold))
            using (ToolTip tip = new ToolTip())
            {
                dlg.Text = "Калькулятор режимов резания";
                dlg.Size = new Size(420, 420);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.KeyPreview = true;
                dlg.BackColor = Color.FromArgb(24, 29, 38);
                dlg.ForeColor = Color.White;
                dlg.Font = dlgFont;

                Color inputBg = Color.FromArgb(17, 21, 28);
                Color errorBg = Color.FromArgb(80, 30, 30);

                int y = 14;
                Label lMat = new Label { Text = "Материал:", Location = new Point(16, y + 3), Size = new Size(135, 22) };
                ComboBox cbMat = new ComboBox
                {
                    Location = new Point(158, y),
                    Size = new Size(230, 24),
                    DropDownStyle = ComboBoxStyle.DropDownList,
                    BackColor = inputBg,
                    ForeColor = Color.White,
                    AccessibleName = "Материал заготовки"
                };
                cbMat.Items.AddRange(MaterialNames);
                cbMat.SelectedIndex = 0;
                tip.SetToolTip(cbMat, "Выберите материал заготовки для расчёта режимов резания");
                y += 32;

                Label lToolType = new Label { Text = "Тип инструмента:", Location = new Point(16, y + 3), Size = new Size(135, 22) };
                ComboBox cbToolType = new ComboBox
                {
                    Location = new Point(158, y),
                    Size = new Size(230, 24),
                    DropDownStyle = ComboBoxStyle.DropDownList,
                    BackColor = inputBg,
                    ForeColor = Color.White,
                    AccessibleName = "Тип и покрытие инструмента"
                };
                cbToolType.Items.AddRange(ToolTypeNames);
                cbToolType.SelectedIndex = 0;
                tip.SetToolTip(cbToolType, "Учитывает покрытие (TiAlN/DLC), HSS или одноперую геометрию");
                y += 32;

                Label lRig = new Label { Text = "Жёсткость станка:", Location = new Point(16, y + 3), Size = new Size(135, 22) };
                ComboBox cbRig = new ComboBox
                {
                    Location = new Point(158, y),
                    Size = new Size(230, 24),
                    DropDownStyle = ComboBoxStyle.DropDownList,
                    BackColor = inputBg,
                    ForeColor = Color.White,
                    AccessibleName = "Жёсткость станка"
                };
                cbRig.Items.AddRange(MachineRigidityNames);
                cbRig.SelectedIndex = 1;
                tip.SetToolTip(cbRig, "Корректирует глубину прохода ap и подачу на зуб fz");
                y += 34;

                Label lDia = new Label { Text = "Диаметр фрезы D (мм):", Location = new Point(16, y + 3), Size = new Size(140, 22) };
                TextBox tbDia = new TextBox
                {
                    Location = new Point(158, y),
                    Size = new Size(90, 24),
                    BackColor = inputBg,
                    ForeColor = Color.White,
                    Text = Math.Max(0.5, initialToolD).ToString("0.##", CultureInfo.InvariantCulture),
                    AccessibleName = "Диаметр фрезы в миллиметрах"
                };
                tip.SetToolTip(tbDia, "Диаметр инструмента в мм (минимум 0.5 мм)");
                y += 32;

                Label lFlutes = new Label { Text = "Число зубьев (z):", Location = new Point(16, y + 3), Size = new Size(140, 22) };
                NumericUpDown nudFlutes = new NumericUpDown
                {
                    Location = new Point(158, y),
                    Size = new Size(90, 24),
                    Minimum = 1,
                    Maximum = 8,
                    Value = 2,
                    BackColor = inputBg,
                    ForeColor = Color.White,
                    AccessibleName = "Число зубьев фрезы"
                };
                tip.SetToolTip(nudFlutes, "Количество режущих кромок (зубьев) инструмента");
                y += 32;

                Label lMaxRpm = new Label { Text = "Макс. обороты шп.:", Location = new Point(16, y + 3), Size = new Size(140, 22) };
                TextBox tbMaxRpm = new TextBox
                {
                    Location = new Point(158, y),
                    Size = new Size(90, 24),
                    BackColor = inputBg,
                    ForeColor = Color.White,
                    Text = "24000",
                    AccessibleName = "Максимальные обороты шпинделя"
                };
                tip.SetToolTip(tbMaxRpm, "Ограничение оборотов шпинделя (минимум 800 об/мин)");
                y += 36;

                Label lblOut = new Label
                {
                    Location = new Point(16, y),
                    Size = new Size(372, 92),
                    BackColor = inputBg,
                    ForeColor = Color.FromArgb(146, 238, 155),
                    Font = monoFont,
                    Padding = new Padding(8),
                    BorderStyle = BorderStyle.FixedSingle,
                    AccessibleName = "Рассчитанные режимы резания"
                };

                bool applied = false;
                Button btnApply = new Button
                {
                    Text = "Применить к операции",
                    Location = new Point(134, y + 102),
                    Size = new Size(162, 30),
                    BackColor = Color.FromArgb(35, 134, 54),
                    ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat,
                    Font = boldFont,
                    AccessibleName = "Применить рассчитанные режимы к операции"
                };
                btnApply.Click += delegate { applied = true; dlg.DialogResult = DialogResult.OK; dlg.Close(); };
                tip.SetToolTip(btnApply, "Подставить рассчитанные обороты, подачи и шаг Z в операцию");

                Button btnCancel = new Button
                {
                    Text = "Отмена",
                    Location = new Point(304, y + 102),
                    Size = new Size(84, 30),
                    BackColor = Color.FromArgb(52, 62, 82),
                    ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat,
                    AccessibleName = "Отмена"
                };
                btnCancel.Click += delegate { dlg.DialogResult = DialogResult.Cancel; dlg.Close(); };

                dlg.AcceptButton = btnApply;
                dlg.CancelButton = btnCancel;

                SpeedsFeedsResult liveRes = result;
                Action recalc = delegate
                {
                    double d = 0.0;
                    bool dValid = double.TryParse(tbDia.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out d)
                        && !double.IsNaN(d) && !double.IsInfinity(d) && d >= 0.5;
                    int cap = 0;
                    bool capValid = int.TryParse(tbMaxRpm.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out cap)
                        && cap >= 800;

                    tbDia.BackColor = dValid ? inputBg : errorBg;
                    tbMaxRpm.BackColor = capValid ? inputBg : errorBg;
                    bool allValid = dValid && capValid;
                    btnApply.Enabled = allValid;

                    if (!allValid)
                    {
                        lblOut.ForeColor = Color.FromArgb(255, 140, 140);
                        lblOut.Text = "Проверьте выделенные поля:\r\n" +
                            "- Диаметр фрезы D должен быть числом >= 0.5 мм\r\n" +
                            "- Макс. обороты шпинделя >= 800 об/мин";
                        return;
                    }

                    lblOut.ForeColor = Color.FromArgb(146, 238, 155);
                    liveRes = Calculate(cbMat.SelectedIndex, d, (int)nudFlutes.Value, cap, 50.0, cbToolType.SelectedIndex, cbRig.SelectedIndex);
                    lblOut.Text = string.Format(CultureInfo.InvariantCulture,
                        "Обороты S   : {0} об/мин (Vc={1:0.#} м/мин)\r\n" +
                        "Подача Fxy  : {2:0.#} мм/мин (fz={3:0.####} мм/зуб)\r\n" +
                        "Врезание Fz : {4:0.#} мм/мин | Вход: {5:0.#}\r\n" +
                        "Шаг по Z ap : {6:0.##} мм/проход",
                        liveRes.SpindleRpm, liveRes.Vc, liveRes.FeedXY, liveRes.FzPerTooth,
                        liveRes.FeedZ, liveRes.FeedEntry, liveRes.PassZ);
                };

                cbMat.SelectedIndexChanged += delegate { recalc(); };
                cbToolType.SelectedIndexChanged += delegate { recalc(); };
                cbRig.SelectedIndexChanged += delegate { recalc(); };
                tbDia.TextChanged += delegate { recalc(); };
                nudFlutes.ValueChanged += delegate { recalc(); };
                tbMaxRpm.TextChanged += delegate { recalc(); };
                recalc();

                dlg.Controls.AddRange(new Control[] { lMat, cbMat, lToolType, cbToolType, lRig, cbRig, lDia, tbDia, lFlutes, nudFlutes, lMaxRpm, tbMaxRpm, lblOut, btnApply, btnCancel });
                dlg.ShowDialog(owner);

                if (applied) result = liveRes;
                return applied;
            }
        }
    }
}
