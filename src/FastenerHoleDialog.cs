using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace NcStudioProbeGen
{
    public class FastenerSizeSpec
    {
        public string Label;
        public double ThroughD;
        public double Din912HeadD;
        public double Din912HeadDepth;
        public double Din7991HeadD;

        public FastenerSizeSpec(string label, double throughD, double din912D, double din912Depth, double din7991D)
        {
            Label = label;
            ThroughD = throughD;
            Din912HeadD = din912D;
            Din912HeadDepth = din912Depth;
            Din7991HeadD = din7991D;
        }
    }

    public static class FastenerHoleHelper
    {
        public static readonly FastenerSizeSpec[] StandardSizes = new FastenerSizeSpec[]
        {
            new FastenerSizeSpec("M3",  3.4,  6.0,  3.4,  6.4),
            new FastenerSizeSpec("M4",  4.5,  7.6,  4.4,  8.6),
            new FastenerSizeSpec("M5",  5.5,  9.2,  5.4, 10.6),
            new FastenerSizeSpec("M6",  6.6, 11.0,  6.4, 12.8),
            new FastenerSizeSpec("M8",  9.0, 14.0,  8.4, 16.8),
            new FastenerSizeSpec("M10", 11.0, 17.0, 10.4, 20.8)
        };

        /// <summary>
        /// Adds coaxial fastener operations (through-hole + DIN 912 counterbore OR DIN 7991 90 deg countersink) to proj.
        /// standardIdx: 0 = DIN 912 (cylindrical head + counterbore), 1 = DIN 7991 (90 deg countersunk).
        /// </summary>
        public static List<CamOperation> AddFastenerHoles(
            PartProject proj, int standardIdx, int sizeIdx,
            double offsetX, double offsetY, double startZ, int setupSide, double toolD)
        {
            List<CamOperation> created = new List<CamOperation>();
            if (proj == null) return created;
            if (sizeIdx < 0 || sizeIdx >= StandardSizes.Length) sizeIdx = 2; // M5 default
            FastenerSizeSpec spec = StandardSizes[sizeIdx];
            WorkpieceSpec wp = proj.Workpiece ?? new WorkpieceSpec();

            double throughDepth = Math.Max(1.0, wp.Thickness + Math.Max(0.0, wp.StockBottomZ) - Math.Max(0.0, startZ) + 0.5);
            double effToolD = Math.Max(1.0, toolD);
            bool drillThrough = (effToolD >= spec.ThroughD - 0.15);

            // 1. Coaxial through-hole
            CamOperation hole = CamOperation.CreateDefault(CamOpKind.HoleSingle);
            hole.Name = string.Format(CultureInfo.InvariantCulture, "Винт {0} отв. Ø{1:0.#}", spec.Label, spec.ThroughD);
            hole.HoleD = spec.ThroughD;
            hole.HoleMode = drillThrough ? 1 : 0; // Drill if tool >= hole, else helical
            hole.ToolD = drillThrough ? spec.ThroughD : Math.Min(effToolD, Math.Max(1.0, spec.ThroughD - 1.0));
            hole.Depth = throughDepth;
            hole.StartZ = Math.Max(0.0, startZ);
            hole.SetupSide = setupSide;
            hole.OffsetX = offsetX;
            hole.OffsetY = offsetY;
            hole.FeatureAnchor = 4;
            proj.AddOperation(hole);
            created.Add(hole);

            if (standardIdx == 0)
            {
                // DIN 912: Cylindrical counterbore (цековка)
                CamOperation cb = CamOperation.CreateDefault(CamOpKind.HoleSingle);
                cb.Name = string.Format(CultureInfo.InvariantCulture, "DIN 912 {0} цековка Ø{1:0.#}×{2:0.#}", spec.Label, spec.Din912HeadD, spec.Din912HeadDepth);
                cb.HoleD = spec.Din912HeadD;
                cb.HoleMode = 0; // Helical mill
                cb.ToolD = Math.Min(effToolD, Math.Max(1.5, spec.Din912HeadD * 0.6));
                cb.Depth = spec.Din912HeadDepth;
                cb.StartZ = Math.Max(0.0, startZ);
                cb.SetupSide = setupSide;
                cb.OffsetX = offsetX;
                cb.OffsetY = offsetY;
                cb.FeatureAnchor = 4;
                proj.AddOperation(cb);
                created.Add(cb);
            }
            else
            {
                // DIN 7991: 90 deg countersink (зенковка потай 90° — associative chamfer on through-hole)
                double cSize = Math.Max(0.5, Math.Round((spec.Din7991HeadD - spec.ThroughD) * 0.5, 2));
                CamOperation cs = proj.CreateAssociativeChamfer(hole.Id, cSize);
                cs.Name = string.Format(CultureInfo.InvariantCulture, "DIN 7991 {0} потай 90° Ø{1:0.#}", spec.Label, spec.Din7991HeadD);
                cs.ToolD = Math.Max(10.0, Math.Ceiling(spec.Din7991HeadD + 2.0));
                cs.ChamferTipD = Math.Min(2.0, spec.ThroughD * 0.4);
                cs.ChamferExtraZ = 0.5;
                created.Add(cs);
            }

            proj.SyncAssociativeOperations();
            return created;
        }

        public static bool ShowFastenerDialog(
            IWin32Window owner, PartProject proj,
            out int standardIdx, out int sizeIdx, out double offX, out double offY, out double startZ, out double toolD)
        {
            standardIdx = 0;
            sizeIdx = 2; // M5
            offX = 0.0;
            offY = 0.0;
            startZ = 0.0;
            toolD = 3.0;

            using (Form dlg = new Form())
            using (Font dlgFont = new Font("Segoe UI", 9.0F))
            using (Font monoFont = new Font("Consolas", 8.8F))
            using (Font boldFont = new Font("Segoe UI", 8.8F, FontStyle.Bold))
            using (ToolTip tip = new ToolTip())
            {
            dlg.Text = "Отверстие под стандартный винт (DIN 912 / DIN 7991)";
            dlg.Size = new Size(430, 345);
            dlg.StartPosition = FormStartPosition.CenterParent;
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.MaximizeBox = false;
            dlg.MinimizeBox = false;
            dlg.KeyPreview = true;
            dlg.BackColor = Color.FromArgb(24, 29, 38);
            dlg.ForeColor = Color.White;
            dlg.Font = dlgFont;

            int y = 14;
            Label lStd = new Label { Text = "Стандарт винта:", Location = new Point(16, y + 3), Size = new Size(135, 22) };
            ComboBox cbStd = new ComboBox
            {
                Location = new Point(156, y),
                Size = new Size(245, 24),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(17, 21, 28),
                ForeColor = Color.White
            };
            cbStd.Items.Add("DIN 912 (цилиндр. головка + цековка)");
            cbStd.Items.Add("DIN 7991 (потай 90° + зенковка)");
            cbStd.SelectedIndex = 0;
            y += 34;

            Label lSize = new Label { Text = "Резьба:", Location = new Point(16, y + 3), Size = new Size(135, 22) };
            ComboBox cbSize = new ComboBox
            {
                Location = new Point(156, y),
                Size = new Size(110, 24),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(17, 21, 28),
                ForeColor = Color.White
            };
            for (int i = 0; i < StandardSizes.Length; i++) cbSize.Items.Add(StandardSizes[i].Label);
            cbSize.SelectedIndex = 2; // M5
            y += 34;

            Label lPos = new Label { Text = "Координаты X / Y:", Location = new Point(16, y + 3), Size = new Size(135, 22) };
            TextBox tbX = new TextBox { Location = new Point(156, y), Size = new Size(110, 24), BackColor = Color.FromArgb(17, 21, 28), ForeColor = Color.White, Text = "0" };
            TextBox tbY = new TextBox { Location = new Point(276, y), Size = new Size(110, 24), BackColor = Color.FromArgb(17, 21, 28), ForeColor = Color.White, Text = "0" };
            y += 32;

            Label lSz = new Label { Text = "Верх Z / Фреза D:", Location = new Point(16, y + 3), Size = new Size(135, 22) };
            TextBox tbStartZ = new TextBox { Location = new Point(156, y), Size = new Size(110, 24), BackColor = Color.FromArgb(17, 21, 28), ForeColor = Color.White, Text = "0" };
            TextBox tbToolD = new TextBox { Location = new Point(276, y), Size = new Size(110, 24), BackColor = Color.FromArgb(17, 21, 28), ForeColor = Color.White, Text = "3" };
            tip.SetToolTip(tbX, "Смещение центра отверстия по X от центра заготовки, мм");
            tip.SetToolTip(tbY, "Смещение центра отверстия по Y от центра заготовки, мм");
            tip.SetToolTip(tbStartZ, "Уровень верха отверстия от Z0 заготовки, мм (>= 0)");
            tip.SetToolTip(tbToolD, "Диаметр фрезы или сверла, мм (минимум 0.5)");
            y += 38;

            Label lblSpec = new Label
            {
                Location = new Point(16, y),
                Size = new Size(385, 86),
                BackColor = Color.FromArgb(17, 21, 28),
                ForeColor = Color.FromArgb(146, 238, 155),
                Font = monoFont,
                Padding = new Padding(8),
                BorderStyle = BorderStyle.FixedSingle
            };

            Action updatePreview = delegate
            {
                lblSpec.ForeColor = Color.FromArgb(146, 238, 155);
                FastenerSizeSpec sp = StandardSizes[Math.Max(0, cbSize.SelectedIndex)];
                if (cbStd.SelectedIndex == 0)
                {
                    lblSpec.Text = string.Format(CultureInfo.InvariantCulture,
                        "DIN 912 {0}:\r\n" +
                        "  1) Сквозное отв.: Ø{1:0.#} мм\r\n" +
                        "  2) Цековка под головку: Ø{2:0.#} × глуб. {3:0.#} мм",
                        sp.Label, sp.ThroughD, sp.Din912HeadD, sp.Din912HeadDepth);
                }
                else
                {
                    double cSize = Math.Round((sp.Din7991HeadD - sp.ThroughD) * 0.5, 2);
                    lblSpec.Text = string.Format(CultureInfo.InvariantCulture,
                        "DIN 7991 {0} (потай 90°):\r\n" +
                        "  1) Сквозное отв.: Ø{1:0.#} мм\r\n" +
                        "  2) Ассоциативная зенковка 90°: Ø{2:0.#} (C={3:0.##} мм)",
                        sp.Label, sp.ThroughD, sp.Din7991HeadD, cSize);
                }
            };
            cbStd.SelectedIndexChanged += delegate { updatePreview(); };
            cbSize.SelectedIndexChanged += delegate { updatePreview(); };
            updatePreview();

            bool ok = false;
            Color inputBg = Color.FromArgb(17, 21, 28), errBg = Color.FromArgb(72, 28, 32);
            double px = 0.0, py = 0.0, psz = 0.0, ptd = 3.0;
            Func<TextBox, double, bool, string, double> readNum = null;
            bool validAll = true;
            readNum = delegate(TextBox tb, double minVal, bool checkMin, string name)
            {
                double v;
                if (double.TryParse(tb.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) &&
                    !double.IsNaN(v) && !double.IsInfinity(v) && (!checkMin || v >= minVal))
                { tb.BackColor = inputBg; return v; }
                validAll = false;
                tb.BackColor = errBg;
                lblSpec.ForeColor = Color.FromArgb(255, 138, 128);
                lblSpec.Text = checkMin
                    ? string.Format(CultureInfo.InvariantCulture, "Ошибка ввода: «{0}» должно быть числом ≥ {1:0.##}.", name, minVal)
                    : string.Format(CultureInfo.InvariantCulture, "Ошибка ввода: «{0}» должно быть числом.", name);
                tb.Focus(); tb.SelectAll();
                return 0.0;
            };
            EventHandler clearErr = delegate
            {
                tbX.BackColor = tbY.BackColor = tbStartZ.BackColor = tbToolD.BackColor = inputBg;
                updatePreview();
            };
            tbX.TextChanged += clearErr; tbY.TextChanged += clearErr; tbStartZ.TextChanged += clearErr; tbToolD.TextChanged += clearErr;

            Button btnOk = new Button
            {
                Text = "Добавить операции",
                Location = new Point(156, 262),
                Size = new Size(150, 30),
                BackColor = Color.FromArgb(35, 134, 54),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = boldFont
            };
            btnOk.Click += delegate
            {
                validAll = true;
                px = readNum(tbX, 0.0, false, "Координата X");
                if (validAll) py = readNum(tbY, 0.0, false, "Координата Y");
                if (validAll) psz = readNum(tbStartZ, 0.0, true, "Верх Z");
                if (validAll) ptd = readNum(tbToolD, 0.5, true, "Фреза D");
                if (!validAll) return;
                ok = true; dlg.DialogResult = DialogResult.OK; dlg.Close();
            };

            Button btnCancel = new Button
            {
                Text = "Отмена",
                DialogResult = DialogResult.Cancel,
                Location = new Point(316, 262),
                Size = new Size(85, 30),
                BackColor = Color.FromArgb(52, 62, 82),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };

            dlg.Controls.AddRange(new Control[] { lStd, cbStd, lSize, cbSize, lPos, tbX, tbY, lSz, tbStartZ, tbToolD, lblSpec, btnOk, btnCancel });
            dlg.AcceptButton = btnOk;
            dlg.CancelButton = btnCancel;
            dlg.ActiveControl = cbSize;
            dlg.ShowDialog(owner);

            if (ok) { standardIdx = cbStd.SelectedIndex; sizeIdx = cbSize.SelectedIndex; offX = px; offY = py; startZ = psz; toolD = ptd; }
            return ok;
            }
        }
    }
}
