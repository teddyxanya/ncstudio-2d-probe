using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace NcStudioProbeGen
{
    /// <summary>
    /// Full serialization/deserialization of PartProject (+ ToolLibrary) to/from .ncproj files.
    /// Also handles auto-save on close and auto-restore on startup.
    /// </summary>
    public static class ProjectSerializer
    {
        private const int MaxProjectFileBytes = 16 * 1024 * 1024;
        private const int MaxOperations = 2000;
        private const int MaxContourVertices = 50000;

        public static string AutoSavePath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "last_project.ncproj"); }
        }

        private static string Fmt(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "0";
            return v.ToString("G17", CultureInfo.InvariantCulture);
        }

        private static double ParseDoubleValue(string s, double def)
        {
            double v;
            // Security invariant: reject NaN/Infinity so corrupted .ncproj files cannot poison G-code coordinates.
            if (!string.IsNullOrEmpty(s) && double.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v))
                return v;
            return def;
        }

        private static double ParseD(Dictionary<string, string> d, string key, double def)
        {
            string s;
            return d.TryGetValue(key, out s) ? ParseDoubleValue(s, def) : def;
        }

        private static int ParseI(Dictionary<string, string> d, string key, int def)
        {
            string s;
            int v;
            if (d.TryGetValue(key, out s) && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                return v;
            return def;
        }

        private static bool ParseB(Dictionary<string, string> d, string key, bool def)
        {
            string s;
            if (!d.TryGetValue(key, out s)) return def;
            return s == "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase);
        }

        private static string ParseS(Dictionary<string, string> d, string key, string def)
        {
            string s;
            return d.TryGetValue(key, out s) ? Unescape(s) : def;
        }

        private static string Escape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\r", "\\r").Replace("\n", "\\n");
        }

        private static string Unescape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    char n = s[i + 1];
                    if (n == 'n') { sb.Append('\n'); i++; }
                    else if (n == 'r') { sb.Append('\r'); i++; }
                    else if (n == '\\') { sb.Append('\\'); i++; }
                    else sb.Append(s[i]);
                }
                else sb.Append(s[i]);
            }
            return sb.ToString();
        }

        public static string SerializeToString(PartProject proj, ToolLibrary lib)
        {
            if (proj == null) proj = new PartProject();
            WorkpieceSpec wp = proj.Workpiece ?? new WorkpieceSpec();
            int opCount = (proj.Operations != null) ? proj.Operations.Count : 0;
            StringBuilder sb = new StringBuilder(4096 + opCount * 512);

            sb.AppendLine("[Project]");
            sb.AppendLine("FormatVersion=7.0");
            sb.AppendLine("ActiveSetupSide=" + proj.ActiveSetupSide.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("EnableSurfaceAutoLevel=" + (proj.EnableSurfaceAutoLevel ? "1" : "0"));
            sb.AppendLine("OpCount=" + opCount.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine();

            sb.AppendLine("[Workpiece]");
            sb.AppendLine("BaseX=" + Fmt(wp.BaseX));
            sb.AppendLine("BaseY=" + Fmt(wp.BaseY));
            sb.AppendLine("ZTop=" + Fmt(wp.ZTop));
            sb.AppendLine("OriginMode=" + wp.OriginMode.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("Shape=" + wp.Shape.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("WidthX=" + Fmt(wp.WidthX));
            sb.AppendLine("LengthY=" + Fmt(wp.LengthY));
            sb.AppendLine("Thickness=" + Fmt(wp.Thickness));
            sb.AppendLine("AngleDeg=" + Fmt(wp.AngleDeg));
            sb.AppendLine("ApplyRotation=" + (wp.ApplyRotation ? "1" : "0"));
            sb.AppendLine("EnableMachineLimits=" + (wp.EnableMachineLimits ? "1" : "0"));
            sb.AppendLine("MachineMaxX=" + Fmt(wp.MachineMaxX));
            sb.AppendLine("MachineMaxY=" + Fmt(wp.MachineMaxY));
            sb.AppendLine("MachineMaxZ=" + Fmt(wp.MachineMaxZ));
            sb.AppendLine("StockTopZ=" + Fmt(wp.StockTopZ));
            sb.AppendLine("StockBottomZ=" + Fmt(wp.StockBottomZ));
            sb.AppendLine("StockSideX=" + Fmt(wp.StockSideX));
            sb.AppendLine("StockSideY=" + Fmt(wp.StockSideY));
            sb.AppendLine("FlipAxis=" + wp.FlipAxis.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine();

            if (proj.Operations != null)
            {
                for (int i = 0; i < proj.Operations.Count; i++)
                {
                    CamOperation op = proj.Operations[i];
                    if (op == null) continue;
                    sb.AppendLine("[Op_" + i.ToString(CultureInfo.InvariantCulture) + "]");
                    sb.AppendLine("Id=" + op.Id.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("Name=" + Escape(op.Name));
                    sb.AppendLine("Enabled=" + (op.Enabled ? "1" : "0"));
                    sb.AppendLine("ShowToolpath=" + (op.ShowToolpath ? "1" : "0"));
                    sb.AppendLine("Kind=" + ((int)op.Kind).ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("ToolCat=" + ((int)op.ToolCat).ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("ExplicitToolCategory=" + (op.ExplicitToolCategory ? "1" : "0"));
                    sb.AppendLine("OffsetX=" + Fmt(op.OffsetX));
                    sb.AppendLine("OffsetY=" + Fmt(op.OffsetY));
                    sb.AppendLine("FeatureAnchor=" + op.FeatureAnchor.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("OriginMode=" + op.OriginMode.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("ToolNumber=" + op.ToolNumber.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("WidthX=" + Fmt(op.WidthX));
                    sb.AppendLine("WidthY=" + Fmt(op.WidthY));
                    sb.AppendLine("CornerRadius=" + Fmt(op.CornerRadius));
                    sb.AppendLine("StartZ=" + Fmt(op.StartZ));
                    sb.AppendLine("SetupSide=" + op.SetupSide.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("Depth=" + Fmt(op.Depth));
                    sb.AppendLine("PassZ=" + Fmt(op.PassZ));
                    sb.AppendLine("ToolD=" + Fmt(op.ToolD));
                    sb.AppendLine("StepPct=" + Fmt(op.StepPct));
                    sb.AppendLine("FinishWall=" + (op.FinishWall ? "1" : "0"));
                    sb.AppendLine("FinishAllowance=" + Fmt(op.FinishAllowance));
                    sb.AppendLine("SpindleRpm=" + op.SpindleRpm.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("FeedXY=" + Fmt(op.FeedXY));
                    sb.AppendLine("FeedZ=" + Fmt(op.FeedZ));
                    sb.AppendLine("FeedEntry=" + Fmt(op.FeedEntry));
                    sb.AppendLine("SafeZ=" + Fmt(op.SafeZ));
                    sb.AppendLine("ApproachZ=" + Fmt(op.ApproachZ));
                    sb.AppendLine("EntryZ=" + op.EntryZ.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("LeadType=" + op.LeadType.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("LeadSize=" + Fmt(op.LeadSize));
                    sb.AppendLine("RampDeg=" + Fmt(op.RampDeg));
                    sb.AppendLine("Overlap=" + Fmt(op.Overlap));
                    sb.AppendLine("ClimbCut=" + (op.ClimbCut ? "1" : "0"));
                    sb.AppendLine("UseG02G03=" + (op.UseG02G03 ? "1" : "0"));
                    sb.AppendLine("PauseOnToolChange=" + (op.PauseOnToolChange ? "1" : "0"));
                    sb.AppendLine("HoleMode=" + op.HoleMode.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("HoleD=" + Fmt(op.HoleD));
                    sb.AppendLine("PitchZ=" + Fmt(op.PitchZ));
                    sb.AppendLine("PeckZ=" + Fmt(op.PeckZ));
                    sb.AppendLine("SpringPass=" + (op.SpringPass ? "1" : "0"));
                    sb.AppendLine("CountX=" + op.CountX.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("CountY=" + op.CountY.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("StepX=" + Fmt(op.StepX));
                    sb.AppendLine("StepY=" + Fmt(op.StepY));
                    sb.AppendLine("CircleCount=" + op.CircleCount.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("CircleDiameter=" + Fmt(op.CircleDiameter));
                    sb.AppendLine("StartAngleDeg=" + Fmt(op.StartAngleDeg));
                    sb.AppendLine("StepAngleDeg=" + Fmt(op.StepAngleDeg));
                    sb.AppendLine("FullCircle=" + (op.FullCircle ? "1" : "0"));
                    sb.AppendLine("SlotLength=" + Fmt(op.SlotLength));
                    sb.AppendLine("SlotWidth=" + Fmt(op.SlotWidth));
                    sb.AppendLine("SlotAngleDeg=" + Fmt(op.SlotAngleDeg));
                    sb.AppendLine("SlotFinishWall=" + (op.SlotFinishWall ? "1" : "0"));
                    sb.AppendLine("OverX=" + Fmt(op.OverX));
                    sb.AppendLine("OverY=" + Fmt(op.OverY));
                    sb.AppendLine("ChamferGeom=" + op.ChamferGeom.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("ChamferEdgeDir=" + op.ChamferEdgeDir.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("ChamferSize=" + Fmt(op.ChamferSize));
                    sb.AppendLine("ChamferTipD=" + Fmt(op.ChamferTipD));
                    sb.AppendLine("ChamferExtraZ=" + Fmt(op.ChamferExtraZ));
                    sb.AppendLine("ChamferScanClosed=" + (op.ChamferScanClosed ? "1" : "0"));
                    sb.AppendLine("ChamferScanSide=" + op.ChamferScanSide.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("SelectedContourFeatureId=" + op.SelectedContourFeatureId.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("ParentOpId=" + op.ParentOpId.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("RestMachining=" + (op.RestMachining ? "1" : "0"));
                    sb.AppendLine("PrevToolD=" + Fmt(op.PrevToolD));
                    sb.AppendLine("RestSourceOpId=" + op.RestSourceOpId.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("BossShape=" + op.BossShape.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("BossClearMargin=" + Fmt(op.BossClearMargin));
                    sb.AppendLine("CutSide=" + op.CutSide.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("TabsCount=" + op.TabsCount.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("TabsWidth=" + Fmt(op.TabsWidth));
                    sb.AppendLine("TabsHeight=" + Fmt(op.TabsHeight));
                    sb.AppendLine("EngraveText=" + Escape(op.EngraveText));
                    sb.AppendLine("TextHeight=" + Fmt(op.TextHeight));
                    sb.AppendLine("TextAngleDeg=" + Fmt(op.TextAngleDeg));
                    sb.AppendLine("TextMirrorX=" + (op.TextMirrorX ? "1" : "0"));
                    sb.AppendLine("PocketStrategy=" + op.PocketStrategy.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("ContourPocketFill=" + (op.ContourPocketFill ? "1" : "0"));
                    sb.AppendLine("ThreadPitch=" + Fmt(op.ThreadPitch));
                    sb.AppendLine("ThreadRightHand=" + (op.ThreadRightHand ? "1" : "0"));
                    sb.AppendLine("ThreadInternal=" + (op.ThreadInternal ? "1" : "0"));
                    sb.AppendLine("DwellMs=" + op.DwellMs.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("VCarveEnabled=" + (op.VCarveEnabled ? "1" : "0"));
                    sb.AppendLine("VCarveAngleDeg=" + Fmt(op.VCarveAngleDeg));
                    sb.AppendLine("SourceFeatureId=" + op.SourceFeatureId.ToString(CultureInfo.InvariantCulture));

                    if (op.SelectedCmmFeatureIds != null && op.SelectedCmmFeatureIds.Count > 0)
                    {
                        StringBuilder cmmSb = new StringBuilder();
                        for (int k = 0; k < op.SelectedCmmFeatureIds.Count; k++)
                        {
                            if (k > 0) cmmSb.Append(',');
                            cmmSb.Append(op.SelectedCmmFeatureIds[k].ToString(CultureInfo.InvariantCulture));
                        }
                        sb.AppendLine("SelectedCmmFeatureIds=" + cmmSb.ToString());
                    }

                    if (op.Contour != null)
                    {
                        sb.AppendLine("ContourName=" + Escape(op.Contour.Name));
                        sb.AppendLine("ContourClosed=" + (op.Contour.Closed ? "1" : "0"));
                        int vCount = (op.Contour.Vertices != null) ? op.Contour.Vertices.Count : 0;
                        sb.AppendLine("ContourVertCount=" + vCount.ToString(CultureInfo.InvariantCulture));
                        for (int vi = 0; vi < vCount; vi++)
                        {
                            ContourVertex v = op.Contour.Vertices[vi];
                            sb.AppendLine("V_" + vi.ToString(CultureInfo.InvariantCulture) + "=" + Fmt(v.X) + ";" + Fmt(v.Y) + ";" + Fmt(v.Bulge));
                        }
                    }
                    sb.AppendLine();
                }
            }

            if (lib != null)
            {
                Dictionary<string, string> tDict = new Dictionary<string, string>();
                lib.SaveToDict(tDict);
                sb.AppendLine("[Tools]");
                foreach (KeyValuePair<string, string> kv in tDict)
                    sb.AppendLine(kv.Key + "=" + Escape(kv.Value));
                sb.AppendLine();
            }

            return sb.ToString();
        }

        public static void SaveProject(string filePath, PartProject proj, ToolLibrary lib)
        {
            string content = SerializeToString(proj, lib);
            string tmpPath = filePath + ".tmp";
            File.WriteAllText(tmpPath, content, Encoding.UTF8);
            if (File.Exists(filePath))
                File.Replace(tmpPath, filePath, null);
            else
                File.Move(tmpPath, filePath);
        }

        public static PartProject DeserializeFromString(string content, ToolLibrary libToUpdate)
        {
            // Security invariant: bound input size to prevent memory/CPU DoS in 32-bit x86 process.
            if (content != null && content.Length > MaxProjectFileBytes)
                throw new InvalidDataException("Файл проекта превышает допустимый размер (16 МБ).");

            Dictionary<string, Dictionary<string, string>> sections = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            string curSec = "";
            if (!string.IsNullOrEmpty(content))
            {
                using (StringReader sr = new StringReader(content))
                {
                    string rawLine;
                    while ((rawLine = sr.ReadLine()) != null)
                    {
                        string line = rawLine.Trim();
                        if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#")) continue;
                        if (line.StartsWith("[") && line.EndsWith("]"))
                        {
                            curSec = line.Substring(1, line.Length - 2).Trim();
                            if (!sections.ContainsKey(curSec))
                                sections[curSec] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        }
                        else if (!string.IsNullOrEmpty(curSec))
                        {
                            int eq = line.IndexOf('=');
                            if (eq > 0)
                            {
                                string k = line.Substring(0, eq).Trim();
                                string v = line.Substring(eq + 1);
                                sections[curSec][k] = v;
                            }
                        }
                    }
                }
            }

            PartProject proj = new PartProject();
            Dictionary<string, string> secProj;
            int opCount = 0;
            if (sections.TryGetValue("Project", out secProj))
            {
                proj.ActiveSetupSide = ParseI(secProj, "ActiveSetupSide", -1);
                proj.EnableSurfaceAutoLevel = ParseB(secProj, "EnableSurfaceAutoLevel", false);
                opCount = Math.Max(0, Math.Min(MaxOperations, ParseI(secProj, "OpCount", 0)));
            }

            Dictionary<string, string> secWp;
            if (sections.TryGetValue("Workpiece", out secWp))
            {
                WorkpieceSpec wp = proj.Workpiece;
                wp.BaseX = ParseD(secWp, "BaseX", 0.0);
                wp.BaseY = ParseD(secWp, "BaseY", 0.0);
                wp.ZTop = ParseD(secWp, "ZTop", 0.0);
                wp.OriginMode = ParseI(secWp, "OriginMode", 0);
                wp.Shape = ParseI(secWp, "Shape", 0);
                wp.WidthX = ParseD(secWp, "WidthX", 100.0);
                wp.LengthY = ParseD(secWp, "LengthY", 60.0);
                wp.Thickness = ParseD(secWp, "Thickness", 10.0);
                wp.AngleDeg = ParseD(secWp, "AngleDeg", 0.0);
                wp.ApplyRotation = ParseB(secWp, "ApplyRotation", false);
                wp.EnableMachineLimits = ParseB(secWp, "EnableMachineLimits", true);
                wp.MachineMaxX = ParseD(secWp, "MachineMaxX", 300.0);
                wp.MachineMaxY = ParseD(secWp, "MachineMaxY", 400.0);
                wp.MachineMaxZ = ParseD(secWp, "MachineMaxZ", 100.0);
                wp.StockTopZ = ParseD(secWp, "StockTopZ", 0.0);
                wp.StockBottomZ = ParseD(secWp, "StockBottomZ", 0.0);
                wp.StockSideX = Math.Max(0.0, ParseD(secWp, "StockSideX", 0.0));
                wp.StockSideY = Math.Max(0.0, ParseD(secWp, "StockSideY", 0.0));
                wp.FlipAxis = (ParseI(secWp, "FlipAxis", 0) == 1) ? 1 : 0;
                wp.OriginMode = (wp.OriginMode == 1) ? 1 : 0;
                wp.Shape = (wp.Shape == 1) ? 1 : 0;
                wp.WidthX = Math.Max(1.0, wp.WidthX);
                wp.LengthY = Math.Max(1.0, wp.LengthY);
                wp.Thickness = Math.Max(0.1, wp.Thickness);
                wp.StockTopZ = Math.Max(0.0, wp.StockTopZ);
                wp.StockBottomZ = Math.Max(0.0, wp.StockBottomZ);
                wp.MachineMaxX = Math.Max(10.0, wp.MachineMaxX);
                wp.MachineMaxY = Math.Max(10.0, wp.MachineMaxY);
                wp.MachineMaxZ = Math.Max(10.0, wp.MachineMaxZ);
            }

            for (int i = 0; i < opCount; i++)
            {
                Dictionary<string, string> d;
                if (!sections.TryGetValue("Op_" + i.ToString(CultureInfo.InvariantCulture), out d)) continue;
                int kindInt = ParseI(d, "Kind", 0);
                if (kindInt < 0 || kindInt > 9) kindInt = 0;
                CamOperation op = CamOperation.CreateDefault((CamOpKind)kindInt);
                op.Id = ParseI(d, "Id", 0);
                op.Name = ParseS(d, "Name", "");
                op.Enabled = ParseB(d, "Enabled", true);
                op.ShowToolpath = ParseB(d, "ShowToolpath", true);
                op.ToolCat = (ToolCategory)Math.Max(0, Math.Min(3, ParseI(d, "ToolCat", (int)op.ToolCat)));
                op.ExplicitToolCategory = ParseB(d, "ExplicitToolCategory", false);
                op.OffsetX = ParseD(d, "OffsetX", 0.0);
                op.OffsetY = ParseD(d, "OffsetY", 0.0);
                op.FeatureAnchor = ParseI(d, "FeatureAnchor", 4);
                op.OriginMode = ParseI(d, "OriginMode", 0);
                op.ToolNumber = ParseI(d, "ToolNumber", 0);
                op.WidthX = ParseD(d, "WidthX", op.WidthX);
                op.WidthY = ParseD(d, "WidthY", op.WidthY);
                op.CornerRadius = ParseD(d, "CornerRadius", 0.0);
                op.StartZ = ParseD(d, "StartZ", 0.0);
                op.SetupSide = ParseI(d, "SetupSide", 0);
                op.Depth = ParseD(d, "Depth", op.Depth);
                op.PassZ = ParseD(d, "PassZ", op.PassZ);
                op.ToolD = ParseD(d, "ToolD", op.ToolD);
                op.StepPct = ParseD(d, "StepPct", op.StepPct);
                op.FinishWall = ParseB(d, "FinishWall", op.FinishWall);
                op.FinishAllowance = ParseD(d, "FinishAllowance", op.FinishAllowance);
                op.SpindleRpm = ParseI(d, "SpindleRpm", op.SpindleRpm);
                op.FeedXY = ParseD(d, "FeedXY", op.FeedXY);
                op.FeedZ = ParseD(d, "FeedZ", op.FeedZ);
                op.FeedEntry = ParseD(d, "FeedEntry", op.FeedEntry);
                op.SafeZ = ParseD(d, "SafeZ", op.SafeZ);
                op.ApproachZ = ParseD(d, "ApproachZ", op.ApproachZ);
                op.EntryZ = ParseI(d, "EntryZ", op.EntryZ);
                op.LeadType = ParseI(d, "LeadType", op.LeadType);
                op.LeadSize = ParseD(d, "LeadSize", op.LeadSize);
                op.RampDeg = ParseD(d, "RampDeg", op.RampDeg);
                op.Overlap = ParseD(d, "Overlap", op.Overlap);
                op.ClimbCut = ParseB(d, "ClimbCut", op.ClimbCut);
                op.UseG02G03 = ParseB(d, "UseG02G03", op.UseG02G03);
                op.PauseOnToolChange = ParseB(d, "PauseOnToolChange", op.PauseOnToolChange);
                op.HoleMode = ParseI(d, "HoleMode", op.HoleMode);
                op.HoleD = ParseD(d, "HoleD", op.HoleD);
                op.PitchZ = ParseD(d, "PitchZ", op.PitchZ);
                op.PeckZ = ParseD(d, "PeckZ", op.PeckZ);
                op.SpringPass = ParseB(d, "SpringPass", op.SpringPass);
                op.CountX = ParseI(d, "CountX", op.CountX);
                op.CountY = ParseI(d, "CountY", op.CountY);
                op.StepX = ParseD(d, "StepX", op.StepX);
                op.StepY = ParseD(d, "StepY", op.StepY);
                op.CircleCount = ParseI(d, "CircleCount", op.CircleCount);
                op.CircleDiameter = ParseD(d, "CircleDiameter", op.CircleDiameter);
                op.StartAngleDeg = ParseD(d, "StartAngleDeg", op.StartAngleDeg);
                op.StepAngleDeg = ParseD(d, "StepAngleDeg", op.StepAngleDeg);
                op.FullCircle = ParseB(d, "FullCircle", op.FullCircle);
                op.SlotLength = ParseD(d, "SlotLength", op.SlotLength);
                op.SlotWidth = ParseD(d, "SlotWidth", op.SlotWidth);
                op.SlotAngleDeg = ParseD(d, "SlotAngleDeg", op.SlotAngleDeg);
                op.SlotFinishWall = ParseB(d, "SlotFinishWall", op.SlotFinishWall);
                op.OverX = ParseD(d, "OverX", op.OverX);
                op.OverY = ParseD(d, "OverY", op.OverY);
                op.ChamferGeom = ParseI(d, "ChamferGeom", op.ChamferGeom);
                op.ChamferEdgeDir = ParseI(d, "ChamferEdgeDir", op.ChamferEdgeDir);
                op.ChamferSize = ParseD(d, "ChamferSize", op.ChamferSize);
                op.ChamferTipD = ParseD(d, "ChamferTipD", op.ChamferTipD);
                op.ChamferExtraZ = ParseD(d, "ChamferExtraZ", op.ChamferExtraZ);
                op.ChamferScanClosed = ParseB(d, "ChamferScanClosed", op.ChamferScanClosed);
                op.ChamferScanSide = ParseI(d, "ChamferScanSide", op.ChamferScanSide);
                op.SelectedContourFeatureId = ParseI(d, "SelectedContourFeatureId", -1);
                op.ParentOpId = ParseI(d, "ParentOpId", -1);
                op.RestMachining = ParseB(d, "RestMachining", false);
                op.PrevToolD = ParseD(d, "PrevToolD", 0.0);
                op.RestSourceOpId = ParseI(d, "RestSourceOpId", -1);
                op.BossShape = ParseI(d, "BossShape", 0);
                op.BossClearMargin = ParseD(d, "BossClearMargin", 0.0);
                op.CutSide = ParseI(d, "CutSide", 0);
                op.TabsCount = ParseI(d, "TabsCount", 0);
                op.TabsWidth = ParseD(d, "TabsWidth", 5.0);
                op.TabsHeight = ParseD(d, "TabsHeight", 1.5);
                op.EngraveText = ParseS(d, "EngraveText", "PART-01");
                op.TextHeight = ParseD(d, "TextHeight", 8.0);
                op.TextAngleDeg = ParseD(d, "TextAngleDeg", 0.0);
                op.TextMirrorX = ParseB(d, "TextMirrorX", false);
                op.PocketStrategy = ParseI(d, "PocketStrategy", 0);
                op.ContourPocketFill = ParseB(d, "ContourPocketFill", false);
                op.ThreadPitch = ParseD(d, "ThreadPitch", 1.0);
                op.ThreadRightHand = ParseB(d, "ThreadRightHand", true);
                op.ThreadInternal = ParseB(d, "ThreadInternal", true);
                op.DwellMs = Math.Max(0, Math.Min(60000, ParseI(d, "DwellMs", 0)));
                op.VCarveEnabled = ParseB(d, "VCarveEnabled", false);
                op.VCarveAngleDeg = Math.Max(15.0, Math.Min(150.0, ParseD(d, "VCarveAngleDeg", 60.0)));
                op.SourceFeatureId = ParseI(d, "SourceFeatureId", -1);

                // Clamp deserialized operation parameters to safe physical ranges
                op.ToolD = Math.Max(0.1, op.ToolD);
                op.Depth = Math.Max(0.0, op.Depth);
                op.PassZ = Math.Max(0.05, op.PassZ);
                op.StepPct = Math.Max(5.0, Math.Min(99.0, op.StepPct));
                op.FeedXY = Math.Max(1.0, op.FeedXY);
                op.FeedZ = Math.Max(1.0, op.FeedZ);
                op.FeedEntry = Math.Max(1.0, op.FeedEntry);
                op.SafeZ = Math.Max(0.5, op.SafeZ);
                op.ApproachZ = Math.Max(0.1, op.ApproachZ);
                op.PitchZ = Math.Max(0.05, op.PitchZ);
                op.PeckZ = Math.Max(0.05, op.PeckZ);
                op.ThreadPitch = Math.Max(0.2, op.ThreadPitch);
                op.CountX = Math.Max(1, Math.Min(500, op.CountX));
                op.CountY = Math.Max(1, Math.Min(500, op.CountY));
                op.CircleCount = Math.Max(1, Math.Min(500, op.CircleCount));
                op.RampDeg = Math.Max(0.5, Math.Min(45.0, op.RampDeg));
                op.StartZ = Math.Max(0.0, op.StartZ);
                op.FinishAllowance = Math.Max(0.0, op.FinishAllowance);
                op.SpindleRpm = Math.Max(0, Math.Min(100000, op.SpindleRpm));

                string cmmStr = ParseS(d, "SelectedCmmFeatureIds", "");
                op.SelectedCmmFeatureIds.Clear();
                if (!string.IsNullOrEmpty(cmmStr))
                {
                    string[] parts = cmmStr.Split(',');
                    for (int k = 0; k < parts.Length; k++)
                    {
                        int cid;
                        if (int.TryParse(parts[k].Trim(), out cid))
                            op.SelectedCmmFeatureIds.Add(cid);
                    }
                }

                int vCount = Math.Max(0, Math.Min(MaxContourVertices, ParseI(d, "ContourVertCount", 0)));
                if (vCount > 0 || d.ContainsKey("ContourClosed"))
                {
                    op.Contour = new ContourPath();
                    op.Contour.Name = ParseS(d, "ContourName", "Контур");
                    op.Contour.Closed = ParseB(d, "ContourClosed", true);
                    for (int vi = 0; vi < vCount; vi++)
                    {
                        string vLine;
                        if (d.TryGetValue("V_" + vi.ToString(CultureInfo.InvariantCulture), out vLine))
                        {
                            string[] p = vLine.Split(';');
                            if (p.Length >= 2)
                            {
                                double vx = ParseDoubleValue(p[0], 0.0);
                                double vy = ParseDoubleValue(p[1], 0.0);
                                double vb = (p.Length >= 3) ? ParseDoubleValue(p[2], 0.0) : 0.0;
                                op.Contour.Vertices.Add(new ContourVertex(vx, vy, vb));
                            }
                        }
                    }
                }

                proj.AddOperation(op);
            }

            Dictionary<string, string> secTools;
            if (libToUpdate != null && sections.TryGetValue("Tools", out secTools) && secTools.Count > 0)
            {
                Dictionary<string, string> unesc = new Dictionary<string, string>();
                foreach (KeyValuePair<string, string> kv in secTools)
                    unesc[kv.Key] = Unescape(kv.Value);
                libToUpdate.LoadFromDict(unesc);
            }

            proj.SyncAssociativeOperations();
            return proj;
        }

        public static PartProject LoadProject(string filePath, ToolLibrary libToUpdate)
        {
            FileInfo fi = new FileInfo(filePath);
            if (fi.Length > MaxProjectFileBytes)
                throw new InvalidDataException("Файл проекта превышает допустимый размер (16 МБ).");
            string content = File.ReadAllText(filePath, Encoding.UTF8);
            return DeserializeFromString(content, libToUpdate);
        }
    }
}
