using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace NcStudioProbeGen
{
    /// <summary>
    /// Generates a Shop-Floor Setup Sheet (Лист наладки) in .html and .txt formats
    /// with raw stock dimensions, G54 origin, tools list, ordered .nc files, and estimated time.
    /// </summary>
    public static class SetupSheetExporter
    {
        private static string HtmlEsc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            // Security invariant: escape all 5 HTML metacharacters including single quotes.
            return s.Replace("&", "&amp;")
                    .Replace("<", "&lt;")
                    .Replace(">", "&gt;")
                    .Replace("\"", "&quot;")
                    .Replace("'", "&#39;");
        }

        private static string OpModeBadges(CamOperation op)
        {
            if (op == null) return "";
            List<string> tags = new List<string>();
            if (op.Kind == CamOpKind.RectPocket && op.PocketStrategy == 1)
                tags.Add("[Трохоида]");
            bool isHole = (op.Kind == CamOpKind.HoleSingle || op.Kind == CamOpKind.HoleGrid || op.Kind == CamOpKind.HoleCircle);
            if (isHole && op.HoleMode == 2)
                tags.Add(string.Format(CultureInfo.InvariantCulture, "[Резьба P{0:0.##} {1}]", op.ThreadPitch, op.ThreadRightHand ? "RH" : "LH"));
            if (isHole && op.HoleMode == 1 && op.DwellMs > 0)
                tags.Add(string.Format(CultureInfo.InvariantCulture, "[G04 {0}мс]", op.DwellMs));
            if ((op.Kind == CamOpKind.TextEngrave || op.Kind == CamOpKind.Contour) && op.VCarveEnabled)
                tags.Add(string.Format(CultureInfo.InvariantCulture, "[V-Carve {0:0.#}°]", op.VCarveAngleDeg));
            if (op.Kind == CamOpKind.Contour && op.ContourPocketFill)
                tags.Add("[DXF-карман]");
            return (tags.Count > 0) ? string.Join(" ", tags.ToArray()) : "";
        }

        private static bool HasSimSegments(CamGenResult genRes)
        {
            return genRes != null && ((genRes.LocalPreviewSegs != null && genRes.LocalPreviewSegs.Count > 0)
                || (genRes.PreviewSegs != null && genRes.PreviewSegs.Count > 0));
        }

        public static string BuildTextSheet(PartProject proj, CamGenResult genRes)
        {
            if (proj == null) proj = new PartProject();
            WorkpieceSpec wp = proj.Workpiece ?? new WorkpieceSpec();
            double minX, maxX, minY, maxY, zBot, zTop;
            wp.GetStockBounds(out minX, out maxX, out minY, out maxY, out zBot, out zTop);
            double rawX = maxX - minX;
            double rawY = maxY - minY;
            double rawZ = zTop - zBot;

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("======================================================================");
            sb.AppendLine("  ЛИСТ НАЛАДКИ (SETUP SHEET) — NcStudio Probe & CAM v" + MainForm.APP_VERSION);
            sb.AppendLine("  Дата: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            sb.AppendLine("======================================================================");
            sb.AppendLine();
            sb.AppendLine("1. ЗАГОТОВКА И ПРИПУСКИ");
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "   Готовая деталь : {0} {1:0.##} x {2:0.##} x H={3:0.##} мм",
                wp.Shape == 1 ? "Цилиндр Ø" : "Прямоугольник", wp.WidthX, wp.LengthY, wp.Thickness));
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "   Сырая заготовка: {0:0.##} x {1:0.##} x H={2:0.##} мм (Припуски: Z+={3:0.##}, Z-={4:0.##}, X±={5:0.##}, Y±={6:0.##})",
                rawX, rawY, rawZ, wp.StockTopZ, wp.StockBottomZ, wp.StockSideX, wp.StockSideY));
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "   Привязка G54   : X={0:0.###}, Y={1:0.###}, Z0={2:0.###} ({3})",
                wp.BaseX, wp.BaseY, wp.ZTop, wp.OriginMode == 0 ? "Центр детали" : "Левый нижний угол"));
            if (wp.ApplyRotation && Math.Abs(wp.AngleDeg) > 1e-4)
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "   Поворот детали : {0:0.##}°", wp.AngleDeg));
            sb.AppendLine("   Ось переворота : " + (wp.FlipAxis == 1 ? "Вокруг Y (X -> -X)" : "Вокруг X (Y -> -Y)"));
            sb.AppendLine("   Авто-уровень Z : " + (proj.EnableSurfaceAutoLevel ? "ВКЛ (применяется при наличии сетки Z)" : "ВЫКЛ"));
            sb.AppendLine();

            sb.AppendLine("2. ПОРЯДОК ЗАПУСКА ПРОГРАММ (.nc) И ИНСТРУМЕНТ");
            if (genRes != null && genRes.ToolPrograms != null && genRes.ToolPrograms.Count > 0)
            {
                for (int i = 0; i < genRes.ToolPrograms.Count; i++)
                {
                    ToolProgramChunk ch = genRes.ToolPrograms[i];
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "   [{0}] {1} | {2} | Время: ~{3}",
                        ch.Index, ch.SuggestedFileName, ch.ToolLabel, CamProjectGenerator.FormatTime((int)Math.Round(ch.EstMinutes * 60.0))));
                    for (int k = 0; k < ch.OpTitles.Count; k++)
                        sb.AppendLine("       - " + ch.OpTitles[k]);
                }
            }
            else
            {
                sb.AppendLine("   (Нет активных программ по инструменту)");
            }
            sb.AppendLine();

            sb.AppendLine("3. СВОДКА ОПЕРАЦИЙ");
            if (proj.Operations != null)
            {
                for (int i = 0; i < proj.Operations.Count; i++)
                {
                    CamOperation op = proj.Operations[i];
                    if (op == null || !op.Enabled) continue;
                    if (proj.ActiveSetupSide >= 0 && (op.SetupSide == 1 ? 1 : 0) != proj.ActiveSetupSide) continue;
                    string sideStr = (op.SetupSide == 1) ? "[Установ 2/B]" : "[Установ 1/A]";
                    string badges = OpModeBadges(op);
                    string titleWithBadges = string.IsNullOrEmpty(badges) ? op.DisplayTitle() : (op.DisplayTitle() + " " + badges);
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "   #{0} {1} {2} | Фреза Ø{3:0.##} ({4}) | ВерхZ={5:0.##} Глуб={6:0.##} | S={7} Fxy={8:0.#} Fz={9:0.#}",
                        i + 1, sideStr, titleWithBadges, op.ToolD, CamOperation.ToolCategoryLabel(op.EffectiveToolCategory()),
                        op.StartZ, op.Depth, op.SpindleRpm, op.FeedXY, op.FeedZ));
                }
            }
            sb.AppendLine();

            if (genRes != null)
            {
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "4. ИТОГО: Расчётное время ~ {0} | Длина реза: {1:0.#} мм | Смен инстр.: {2} | Строк G-кода: {3}",
                    genRes.EstTimeText, genRes.CutLengthMm, genRes.ToolChanges, genRes.LineCount));
                if (HasSimSegments(genRes))
                {
                    using (StockSimulationResult sim = StockSimulator.Simulate(proj, genRes, 96))
                    {
                        sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                            "   3D-симуляция: снято ~{0:0.#} мм3 | Макс. глуб.: {1:0.##} мм | Зарезы G00: {2}",
                            sim.RemovedVolumeMm3, sim.MaxCutDepth,
                            sim.RapidGougeCount == 0 ? "НЕТ (OK)" : ("ОБНАРУЖЕНО " + sim.RapidGougeCount)));
                    }
                }
            }

            List<PreFlightIssue> issues = PreFlightChecker.Check(proj, genRes);
            sb.AppendLine();
            sb.AppendLine("5. ПРОВЕРКА БЕЗОПАСНОСТИ (PRE-FLIGHT)");
            if (issues.Count == 0)
                sb.AppendLine("   ОК — замечаний нет.");
            else
            {
                for (int i = 0; i < issues.Count; i++)
                    sb.AppendLine("   [" + issues[i].Severity + "] " + issues[i].OpName + ": " + issues[i].Message);
            }
            return sb.ToString();
        }

        public static string BuildHtmlSheet(PartProject proj, CamGenResult genRes)
        {
            if (proj == null) proj = new PartProject();
            WorkpieceSpec wp = proj.Workpiece ?? new WorkpieceSpec();
            double minX, maxX, minY, maxY, zBot, zTop;
            wp.GetStockBounds(out minX, out maxX, out minY, out maxY, out zBot, out zTop);

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html>");
            sb.AppendLine("<html lang=\"ru\"><head><meta charset=\"utf-8\">");
            sb.AppendLine("<title>Лист наладки — NcStudio CAM</title>");
            sb.AppendLine("<style>");
            sb.AppendLine("body{font-family:'Segoe UI',Arial,sans-serif;margin:24px;color:#1e2430;background:#f8fafc;}");
            sb.AppendLine("h1{font-size:20px;margin:0 0 4px 0;color:#0f294a;} h2{font-size:15px;margin:18px 0 8px 0;border-bottom:2px solid #cbd5e1;padding-bottom:3px;}");
            sb.AppendLine(".meta{color:#475569;font-size:12px;margin-bottom:14px;}");
            sb.AppendLine("table{border-collapse:collapse;width:100%;margin-bottom:12px;background:#fff;}");
            sb.AppendLine("th,td{border:1px solid #cbd5e1;padding:6px 8px;font-size:13px;text-align:left;}");
            sb.AppendLine("th{background:#e2e8f0;font-weight:600;}");
            sb.AppendLine(".ok{color:#15803d;font-weight:bold;} .warn{color:#b45309;font-weight:bold;} .err{color:#b91c1c;font-weight:bold;}");
            sb.AppendLine("@media print{body{background:#fff;margin:10px;}}");
            sb.AppendLine("</style></head><body>");

            sb.AppendLine("<h1>Лист наладки (Setup Sheet)</h1>");
            sb.AppendLine("<div class=\"meta\">NcStudio Probe &amp; CAM v" + HtmlEsc(MainForm.APP_VERSION) + " | Дата: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + "</div>");

            sb.AppendLine("<h2>1. Заготовка и точка привязки (G54)</h2>");
            sb.AppendLine("<table><tr><th>Параметр</th><th>Значение</th></tr>");
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "<tr><td>Готовая деталь</td><td>{0} {1:0.##} × {2:0.##} × H={3:0.##} мм</td></tr>",
                wp.Shape == 1 ? "Цилиндр Ø" : "Прямоугольник", wp.WidthX, wp.LengthY, wp.Thickness));
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "<tr><td>Сырая заготовка (с припусками)</td><td><b>{0:0.##} × {1:0.##} × H={2:0.##} мм</b> (Z+={3:0.##}, Z-={4:0.##}, X±={5:0.##}, Y±={6:0.##})</td></tr>",
                maxX - minX, maxY - minY, zTop - zBot, wp.StockTopZ, wp.StockBottomZ, wp.StockSideX, wp.StockSideY));
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "<tr><td>Привязка G54</td><td>X={0:0.###}, Y={1:0.###}, Z0={2:0.###} ({3})</td></tr>",
                wp.BaseX, wp.BaseY, wp.ZTop, wp.OriginMode == 0 ? "Центр детали" : "Левый нижний угол"));
            sb.AppendLine("<tr><td>Переворот (Установ 2)</td><td>" + (wp.FlipAxis == 1 ? "Вокруг оси Y (X → -X)" : "Вокруг оси X (Y → -Y)") + "</td></tr>");
            sb.AppendLine("<tr><td>Авто-уровень Z</td><td>" + (proj.EnableSurfaceAutoLevel ? "<b>ВКЛ</b> (применяется при наличии сетки Z)" : "ВЫКЛ") + "</td></tr>");
            sb.AppendLine("</table>");

            sb.AppendLine("<h2>2. Порядок запуска файлов УП (.nc) и список фрез</h2>");
            sb.AppendLine("<table><tr><th>№</th><th>Файл УП</th><th>Инструмент</th><th>Операции</th><th>Время</th></tr>");
            if (genRes != null && genRes.ToolPrograms != null)
            {
                for (int i = 0; i < genRes.ToolPrograms.Count; i++)
                {
                    ToolProgramChunk ch = genRes.ToolPrograms[i];
                    sb.AppendLine("<tr><td>" + ch.Index + "</td><td><b>" + HtmlEsc(ch.SuggestedFileName) + "</b></td><td>" + HtmlEsc(ch.ToolLabel) + "</td><td>" +
                        HtmlEsc(string.Join(", ", ch.OpTitles.ToArray())) + "</td><td>" +
                        HtmlEsc(CamProjectGenerator.FormatTime((int)Math.Round(ch.EstMinutes * 60.0))) + "</td></tr>");
                }
            }
            sb.AppendLine("</table>");

            sb.AppendLine("<h2>3. Режимы и параметры операций</h2>");
            sb.AppendLine("<table><tr><th>#</th><th>Сторона</th><th>Операция</th><th>Фреза</th><th>Верх Z</th><th>Глубина</th><th>S (об/м)</th><th>Fxy / Fz</th></tr>");
            if (proj.Operations != null)
            {
                for (int i = 0; i < proj.Operations.Count; i++)
                {
                    CamOperation op = proj.Operations[i];
                    if (op == null || !op.Enabled) continue;
                    if (proj.ActiveSetupSide >= 0 && (op.SetupSide == 1 ? 1 : 0) != proj.ActiveSetupSide) continue;
                    string badges = OpModeBadges(op);
                    string titleHtml = string.IsNullOrEmpty(badges) ? HtmlEsc(op.DisplayTitle()) : (HtmlEsc(op.DisplayTitle()) + " <b>" + HtmlEsc(badges) + "</b>");
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "<tr><td>{0}</td><td>{1}</td><td>{2}</td><td>Ø{3:0.##} {4}</td><td>{5:0.##}</td><td>{6:0.##}</td><td>{7}</td><td>{8:0.#} / {9:0.#}</td></tr>",
                        i + 1, op.SetupSide == 1 ? "B (Уст.2)" : "A (Уст.1)", titleHtml,
                        op.ToolD, HtmlEsc(CamOperation.ToolCategoryLabel(op.EffectiveToolCategory())),
                        op.StartZ, op.Depth, op.SpindleRpm, op.FeedXY, op.FeedZ));
                }
            }
            sb.AppendLine("</table>");

            if (genRes != null)
            {
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "<p><b>Общее расчётное время:</b> {0} &nbsp;|&nbsp; <b>Длина реза:</b> {1:0.#} мм &nbsp;|&nbsp; <b>Смен инструмента:</b> {2}</p>",
                    HtmlEsc(genRes.EstTimeText), genRes.CutLengthMm, genRes.ToolChanges));
                if (HasSimSegments(genRes))
                {
                    using (StockSimulationResult sim = StockSimulator.Simulate(proj, genRes, 96))
                    {
                        string gCls = sim.RapidGougeCount == 0 ? "ok" : "err";
                        string gTxt = sim.RapidGougeCount == 0 ? "НЕТ (OK)" : ("ОБНАРУЖЕНО " + sim.RapidGougeCount);
                        sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                            "<p><b>3D-симуляция съёма:</b> снято ~{0:0.#} мм³ &nbsp;|&nbsp; <b>Макс. глубина:</b> {1:0.##} мм &nbsp;|&nbsp; <b>Зарезы G00:</b> <span class=\"{2}\">{3}</span></p>",
                            sim.RemovedVolumeMm3, sim.MaxCutDepth, gCls, HtmlEsc(gTxt)));
                    }
                }
            }

            List<PreFlightIssue> issues = PreFlightChecker.Check(proj, genRes);
            sb.AppendLine("<h2>4. Проверка безопасности (Pre-flight)</h2>");
            if (issues.Count == 0)
                sb.AppendLine("<p class=\"ok\">✓ Все проверки безопасности пройдены.</p>");
            else
            {
                sb.AppendLine("<ul>");
                for (int i = 0; i < issues.Count; i++)
                {
                    string cls = (issues[i].Severity == PreFlightSeverity.Error) ? "err" : "warn";
                    sb.AppendLine("<li class=\"" + cls + "\">" + HtmlEsc(issues[i].OpName + ": " + issues[i].Message) + "</li>");
                }
                sb.AppendLine("</ul>");
            }

            sb.AppendLine("</body></html>");
            return sb.ToString();
        }

        private static void PromptAndSave(IWin32Window owner, string filter, string defaultFileName, string content)
        {
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Filter = filter;
                sfd.FileName = defaultFileName;
                if (sfd.ShowDialog(owner) == DialogResult.OK)
                {
                    File.WriteAllText(sfd.FileName, content, Encoding.UTF8);
                    MessageBox.Show(owner, "Сохранено: " + sfd.FileName, "Лист наладки", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
        }

        public static void ShowSetupSheetDialog(IWin32Window owner, PartProject proj, CamGenResult genRes)
        {
            string txt = BuildTextSheet(proj, genRes);
            string html = BuildHtmlSheet(proj, genRes);

            using (Form dlg = new Form())
            using (Font dlgFont = new Font("Segoe UI", 9.0F))
            using (Font monoFont = new Font("Consolas", 9.0F))
            using (ToolTip tip = new ToolTip())
            {
                dlg.Text = "Лист наладки (Setup Sheet)";
                dlg.Size = new Size(720, 520);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.KeyPreview = true;
                dlg.BackColor = Color.FromArgb(24, 29, 38);
                dlg.ForeColor = Color.White;
                dlg.Font = dlgFont;

                TextBox tb = new TextBox
                {
                    Dock = DockStyle.Fill,
                    Multiline = true,
                    ReadOnly = true,
                    ScrollBars = ScrollBars.Both,
                    WordWrap = false,
                    Font = monoFont,
                    BackColor = Color.FromArgb(14, 18, 24),
                    ForeColor = Color.FromArgb(215, 232, 248),
                    AccessibleName = "Текст листа наладки",
                    Text = txt
                };

                Panel pnlBtns = new Panel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(8, 6, 8, 6) };

                Button btnSaveHtml = new Button { Text = "Сохранить .html", Width = 130, Dock = DockStyle.Left, BackColor = Color.FromArgb(31, 92, 168), ForeColor = Color.White, FlatStyle = FlatStyle.Flat, AccessibleName = "Сохранить лист наладки в HTML" };
                btnSaveHtml.Click += delegate
                {
                    PromptAndSave(dlg, "HTML Лист наладки (*.html)|*.html", "setup_sheet.html", html);
                };
                tip.SetToolTip(btnSaveHtml, "Сохранить лист наладки в формате HTML для печати или просмотра");

                Button btnSaveTxt = new Button { Text = "Сохранить .txt", Width = 120, Dock = DockStyle.Left, BackColor = Color.FromArgb(46, 72, 112), ForeColor = Color.White, FlatStyle = FlatStyle.Flat, AccessibleName = "Сохранить лист наладки в TXT" };
                btnSaveTxt.Click += delegate
                {
                    PromptAndSave(dlg, "Текстовый лист наладки (*.txt)|*.txt", "setup_sheet.txt", txt);
                };
                tip.SetToolTip(btnSaveTxt, "Сохранить лист наладки как обычный текстовый файл");

                Button btnOpenBrowser = new Button { Text = "Открыть в браузере", Width = 150, Dock = DockStyle.Left, BackColor = Color.FromArgb(38, 92, 62), ForeColor = Color.White, FlatStyle = FlatStyle.Flat, AccessibleName = "Открыть лист наладки в браузере" };
                btnOpenBrowser.Click += delegate
                {
                    try
                    {
                        // Security invariant: use an unpredictable filename created exclusively (CreateNew)
                        // to avoid overwriting or following a pre-existing symlink in shared %TEMP%.
                        string tmp = Path.Combine(Path.GetTempPath(), "ncstudio_setup_" + Guid.NewGuid().ToString("N") + ".html");
                        using (FileStream fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                        using (StreamWriter sw = new StreamWriter(fs, new UTF8Encoding(false)))
                        {
                            sw.Write(html);
                        }
                        ProcessStartInfo psi = new ProcessStartInfo(tmp);
                        psi.UseShellExecute = true;
                        Process.Start(psi);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(dlg, "Не удалось открыть лист наладки: " + ex.Message,
                            "Ошибка открытия", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                };
                tip.SetToolTip(btnOpenBrowser, "Сохранить временную HTML-копию и открыть её в браузере по умолчанию");

                Button btnClose = new Button { Text = "Закрыть", Width = 95, Dock = DockStyle.Right, BackColor = Color.FromArgb(52, 62, 82), ForeColor = Color.White, FlatStyle = FlatStyle.Flat, AccessibleName = "Закрыть" };
                btnClose.Click += delegate { dlg.Close(); };
                dlg.CancelButton = btnClose;

                pnlBtns.Controls.Add(btnOpenBrowser);
                pnlBtns.Controls.Add(new Panel { Width = 6, Dock = DockStyle.Left });
                pnlBtns.Controls.Add(btnSaveTxt);
                pnlBtns.Controls.Add(new Panel { Width = 6, Dock = DockStyle.Left });
                pnlBtns.Controls.Add(btnSaveHtml);
                pnlBtns.Controls.Add(btnClose);

                dlg.Controls.Add(tb);
                dlg.Controls.Add(pnlBtns);
                dlg.ShowDialog(owner);
            }
        }
    }
}
