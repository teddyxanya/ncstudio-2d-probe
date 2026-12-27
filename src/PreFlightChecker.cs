using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

namespace NcStudioProbeGen
{
    public enum PreFlightSeverity
    {
        Info = 0,
        Warning = 1,
        Error = 2
    }

    public class PreFlightIssue
    {
        public int OpId;
        public string OpName = "";
        public string Code = "";
        public string Message = "";
        public PreFlightSeverity Severity = PreFlightSeverity.Warning;

        public PreFlightIssue(int opId, string opName, string code, string message, PreFlightSeverity severity)
        {
            OpId = opId;
            OpName = opName ?? "";
            Code = code ?? "";
            Message = message ?? "";
            Severity = severity;
        }
    }

    public static class PreFlightChecker
    {
        public static List<PreFlightIssue> Check(PartProject proj, CamGenResult genRes)
        {
            List<PreFlightIssue> issues = new List<PreFlightIssue>();
            if (proj == null || proj.Workpiece == null)
            {
                issues.Add(new PreFlightIssue(0, "Проект", "NO_PROJECT", "Проект не инициализирован.", PreFlightSeverity.Error));
                return issues;
            }

            WorkpieceSpec wp = proj.Workpiece;
            List<CamOperation> ops = proj.Operations ?? new List<CamOperation>();
            int enabledCount = 0;

            for (int i = 0; i < ops.Count; i++)
            {
                CamOperation op = ops[i];
                if (op == null || !op.Enabled) continue;
                if (proj.ActiveSetupSide >= 0 && (op.SetupSide == 1 ? 1 : 0) != proj.ActiveSetupSide) continue;
                enabledCount++;

                string title = op.DisplayTitle();
                double topStockZ = wp.ZTop + Math.Max(0.0, wp.StockTopZ);
                double opSafeAbs = wp.ZTop + op.SafeZ;

                // 1. SafeZ check vs ZTop + StockTopZ
                if (opSafeAbs <= topStockZ + 0.5)
                {
                    issues.Add(new PreFlightIssue(op.Id, title, "SAFEZ_LOW",
                        string.Format(CultureInfo.InvariantCulture,
                            "Безопасная Z ({0:0.##}) ниже или вплотную к верху сырой заготовки ({1:0.##})!",
                            opSafeAbs, topStockZ),
                        PreFlightSeverity.Error));
                }

                // 2. Through-cut / spoilboard risk
                double totalDepth = Math.Max(0.0, op.StartZ) + Math.Max(0.0, op.Depth);
                if (op.Kind != CamOpKind.Chamfer45 && totalDepth > wp.Thickness + 0.01)
                {
                    PreFlightSeverity sev = (totalDepth > wp.Thickness + Math.Max(0.0, wp.StockBottomZ) + 0.5)
                        ? PreFlightSeverity.Error
                        : PreFlightSeverity.Warning;
                    issues.Add(new PreFlightIssue(op.Id, title, "DEPTH_THROUGH",
                        string.Format(CultureInfo.InvariantCulture,
                            "Сквозной пробой / риск зареза стола: Верх Z ({0:0.##}) + Глубина ({1:0.##}) = {2:0.##} мм > Толщина детали ({3:0.##} мм).",
                            op.StartZ, op.Depth, totalDepth, wp.Thickness),
                        sev));
                }

                // 3. Tool diameter vs geometry
                if (op.Kind == CamOpKind.HoleSingle || op.Kind == CamOpKind.HoleGrid || op.Kind == CamOpKind.HoleCircle)
                {
                    if (op.HoleMode == 0 && op.ToolD >= op.HoleD - 0.01)
                    {
                        issues.Add(new PreFlightIssue(op.Id, title, "TOOL_GT_HOLE",
                            string.Format(CultureInfo.InvariantCulture,
                                "Диаметр фрезы Ø{0:0.##} ≥ диаметра отверстия Ø{1:0.##} (для расфрезеровки по спирали нужна фреза меньше отверстия).",
                                op.ToolD, op.HoleD),
                            PreFlightSeverity.Error));
                    }
                    else if (op.HoleMode == 1 && op.ToolD > op.HoleD + 0.05)
                    {
                        issues.Add(new PreFlightIssue(op.Id, title, "DRILL_GT_HOLE",
                            string.Format(CultureInfo.InvariantCulture,
                                "Диаметр сверла Ø{0:0.##} больше заданного отверстия Ø{1:0.##}.",
                                op.ToolD, op.HoleD),
                            PreFlightSeverity.Error));
                    }
                }
                else if (op.Kind == CamOpKind.Slot)
                {
                    if (op.ToolD > op.SlotWidth + 1e-4)
                    {
                        issues.Add(new PreFlightIssue(op.Id, title, "TOOL_GT_SLOT",
                            string.Format(CultureInfo.InvariantCulture,
                                "Диаметр фрезы Ø{0:0.##} больше ширины паза {1:0.##} мм!",
                                op.ToolD, op.SlotWidth),
                            PreFlightSeverity.Error));
                    }
                }
                else if (op.Kind == CamOpKind.RectPocket)
                {
                    double minSide = Math.Min(op.WidthX, op.WidthY);
                    if (op.ToolD >= minSide)
                    {
                        issues.Add(new PreFlightIssue(op.Id, title, "TOOL_GT_POCKET",
                            string.Format(CultureInfo.InvariantCulture,
                                "Диаметр фрезы Ø{0:0.##} ≥ минимальной стороны кармана {1:0.##} мм!",
                                op.ToolD, minSide),
                            PreFlightSeverity.Error));
                    }
                    else if (op.CornerRadius > 0.01 && op.ToolD * 0.5 > op.CornerRadius + 0.05)
                    {
                        issues.Add(new PreFlightIssue(op.Id, title, "TOOL_GT_CORNER_R",
                            string.Format(CultureInfo.InvariantCulture,
                                "Радиус фрезы R{0:0.##} больше радиуса угла кармана R{1:0.##} (останется недорез в углах).",
                                op.ToolD * 0.5, op.CornerRadius),
                            PreFlightSeverity.Warning));
                    }
                }

                // 4. Spindle RPM == 0
                if (op.SpindleRpm <= 0)
                {
                    issues.Add(new PreFlightIssue(op.Id, title, "ZERO_RPM",
                        "Обороты шпинделя S=0! Шпиндель не включится (M3 не будет выведен).",
                        PreFlightSeverity.Warning));
                }

                // 5. Excessive plunge feed
                if (op.FeedZ > op.FeedXY * 1.05 || op.FeedZ > 1500.0)
                {
                    issues.Add(new PreFlightIssue(op.Id, title, "HIGH_FEEDZ",
                        string.Format(CultureInfo.InvariantCulture,
                            "Завышенная подача врезания Fz={0:0.#} мм/мин (подача XY={1:0.#}).",
                            op.FeedZ, op.FeedXY),
                        PreFlightSeverity.Warning));
                }
            }

            if (enabledCount == 0)
            {
                issues.Add(new PreFlightIssue(0, "Проект", "NO_ENABLED_OPS",
                    "Нет ни одной включённой операции для генерации УП.", PreFlightSeverity.Error));
            }

            if (genRes != null && genRes.MachineLimitWarning)
            {
                issues.Add(new PreFlightIssue(0, "Станок", "MACHINE_LIMITS",
                    genRes.MachineLimitText, PreFlightSeverity.Error));
            }
            if (genRes != null && genRes.ChamferTooLarge)
            {
                issues.Add(new PreFlightIssue(0, "Фаска", "CHAMFER_TOO_LARGE",
                    "Размер фаски превышает возможности заданной фасочной фрезы!", PreFlightSeverity.Error));
            }

            return issues;
        }

        public static int CountBySeverity(List<PreFlightIssue> issues, PreFlightSeverity sev)
        {
            int c = 0;
            if (issues == null) return 0;
            for (int i = 0; i < issues.Count; i++)
                if (issues[i].Severity == sev) c++;
            return c;
        }

        public static bool ShowPreFlightDialog(IWin32Window owner, List<PreFlightIssue> issues, bool askContinue)
        {
            using (Form dlg = new Form())
            {
                dlg.Text = "Проверка безопасности (Pre-flight check)";
                dlg.Size = new Size(620, 420);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.KeyPreview = true;
                dlg.BackColor = Color.FromArgb(24, 29, 38);
                dlg.ForeColor = Color.White;
                dlg.Font = new Font("Segoe UI", 9.0F);

                int errs = CountBySeverity(issues, PreFlightSeverity.Error);
                int warns = CountBySeverity(issues, PreFlightSeverity.Warning);

                Label lblTop = new Label();
                lblTop.Dock = DockStyle.Top;
                lblTop.Height = 36;
                lblTop.TextAlign = ContentAlignment.MiddleLeft;
                lblTop.Padding = new Padding(12, 0, 12, 0);
                lblTop.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
                lblTop.AccessibleName = "Сводка проверки безопасности";
                if (errs > 0)
                {
                    lblTop.BackColor = Color.FromArgb(110, 32, 36);
                    lblTop.Text = string.Format("Обнаружено критических ошибок: {0}, предупреждений: {1}", errs, warns);
                }
                else if (warns > 0)
                {
                    lblTop.BackColor = Color.FromArgb(120, 82, 24);
                    lblTop.Text = string.Format("Обнаружено предупреждений: {0} (критических ошибок нет)", warns);
                }
                else
                {
                    lblTop.BackColor = Color.FromArgb(28, 96, 54);
                    lblTop.Text = "Проверка пройдена успешно — замечаний не найдено.";
                }

                ListView lv = new ListView();
                lv.Dock = DockStyle.Fill;
                lv.View = View.Details;
                lv.FullRowSelect = true;
                lv.GridLines = true;
                lv.ShowItemToolTips = true;
                lv.TabIndex = 0;
                lv.AccessibleName = "Список замечаний проверки безопасности";
                lv.BackColor = Color.FromArgb(17, 21, 28);
                lv.ForeColor = Color.White;
                lv.Columns.Add("Уровень", 90);
                lv.Columns.Add("Операция", 150);
                lv.Columns.Add("Описание", 345);

                if (issues != null && issues.Count > 0)
                {
                    for (int i = 0; i < issues.Count; i++)
                    {
                        PreFlightIssue it = issues[i];
                        string sLabel = (it.Severity == PreFlightSeverity.Error) ? "ОШИБКА" : (it.Severity == PreFlightSeverity.Warning ? "ВНИМАНИЕ" : "ИНФО");
                        ListViewItem lvi = new ListViewItem(sLabel);
                        lvi.SubItems.Add(it.OpName);
                        lvi.SubItems.Add(it.Message);
                        lvi.ToolTipText = it.Message;
                        lvi.ForeColor = (it.Severity == PreFlightSeverity.Error)
                            ? Color.FromArgb(255, 130, 130)
                            : (it.Severity == PreFlightSeverity.Warning ? Color.FromArgb(255, 215, 115) : Color.FromArgb(160, 215, 255));
                        lv.Items.Add(lvi);
                    }
                }
                else
                {
                    ListViewItem ok = new ListViewItem("ОК");
                    ok.SubItems.Add("Проект");
                    string okMsg = "Все проверки SafeZ, глубины, диаметров инструмента, оборотов и подач пройдены.";
                    ok.SubItems.Add(okMsg);
                    ok.ToolTipText = okMsg;
                    ok.ForeColor = Color.FromArgb(126, 231, 135);
                    lv.Items.Add(ok);
                }

                Action fitLastCol = delegate
                {
                    int w = lv.ClientSize.Width - lv.Columns[0].Width - lv.Columns[1].Width - 4;
                    if (w > 120) lv.Columns[2].Width = w;
                };
                lv.Resize += delegate { fitLastCol(); };
                dlg.Shown += delegate { fitLastCol(); };

                Panel pnlBtns = new Panel();
                pnlBtns.Dock = DockStyle.Bottom;
                pnlBtns.Height = 44;
                pnlBtns.Padding = new Padding(10, 6, 10, 6);
                pnlBtns.TabIndex = 1;

                bool proceed = false;
                Button btnClose = new Button();
                btnClose.Text = askContinue ? "Отмена" : "Закрыть";
                btnClose.Width = 100;
                btnClose.Dock = DockStyle.Right;
                btnClose.TabIndex = 0;
                btnClose.AccessibleName = btnClose.Text;
                btnClose.BackColor = Color.FromArgb(52, 62, 82);
                btnClose.ForeColor = Color.White;
                btnClose.FlatStyle = FlatStyle.Flat;
                btnClose.Click += delegate { dlg.DialogResult = DialogResult.Cancel; dlg.Close(); };
                pnlBtns.Controls.Add(btnClose);
                dlg.CancelButton = btnClose;

                if (askContinue)
                {
                    Panel spacer = new Panel { Width = 8, Dock = DockStyle.Right };
                    Button btnProceed = new Button();
                    btnProceed.Text = (errs > 0) ? "Всё равно продолжить" : "Продолжить пуск";
                    btnProceed.Width = 175;
                    btnProceed.Dock = DockStyle.Right;
                    btnProceed.TabIndex = 1;
                    btnProceed.AccessibleName = btnProceed.Text;
                    btnProceed.BackColor = (errs > 0) ? Color.FromArgb(155, 52, 42) : Color.FromArgb(35, 134, 54);
                    btnProceed.ForeColor = Color.White;
                    btnProceed.FlatStyle = FlatStyle.Flat;
                    btnProceed.Click += delegate { proceed = true; dlg.DialogResult = DialogResult.OK; dlg.Close(); };
                    pnlBtns.Controls.Add(spacer);
                    pnlBtns.Controls.Add(btnProceed);
                    dlg.AcceptButton = btnProceed;
                }

                dlg.Controls.Add(lv);
                dlg.Controls.Add(pnlBtns);
                dlg.Controls.Add(lblTop);

                dlg.ShowDialog(owner);
                return proceed;
            }
        }
    }
}
