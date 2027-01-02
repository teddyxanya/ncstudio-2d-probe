using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

namespace NcStudioProbeGen
{
    /// <summary>
    /// Exports 2D part contours (workpiece, pockets with CornerRadius, bosses, holes, slots, contours, text)
    /// into valid ASCII R12 DXF format compatible with CAD/CAM tools and DxfImporter.
    /// </summary>
    public static class DxfExporter
    {
        private static string F(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) v = 0.0;
            if (Math.Abs(v) < 1e-6) v = 0.0;
            return v.ToString("0.####", CultureInfo.InvariantCulture);
        }

        private static void AppendPair(StringBuilder sb, string code, string value)
        {
            sb.AppendLine(code);
            sb.AppendLine(value);
        }

        private static void AppendEntityHeader(StringBuilder sb, string entityType, string layer)
        {
            AppendPair(sb, "0", entityType);
            AppendPair(sb, "8", layer);
        }

        private static double NormalizeDeg(double deg)
        {
            while (deg < 0.0) deg += 360.0;
            while (deg >= 360.0) deg -= 360.0;
            return deg;
        }

        private static void AddLine(StringBuilder sb, string layer, double x1, double y1, double x2, double y2)
        {
            AppendEntityHeader(sb, "LINE", layer);
            AppendPair(sb, "10", F(x1));
            AppendPair(sb, "20", F(y1));
            AppendPair(sb, "11", F(x2));
            AppendPair(sb, "21", F(y2));
        }

        private static void AddCircle(StringBuilder sb, string layer, double cx, double cy, double r)
        {
            if (r < 1e-4) return;
            AppendEntityHeader(sb, "CIRCLE", layer);
            AppendPair(sb, "10", F(cx));
            AppendPair(sb, "20", F(cy));
            AppendPair(sb, "40", F(r));
        }

        private static void AddArc(StringBuilder sb, string layer, double cx, double cy, double r, double startDeg, double endDeg)
        {
            if (r < 1e-4) return;
            startDeg = NormalizeDeg(startDeg);
            endDeg = NormalizeDeg(endDeg);
            AppendEntityHeader(sb, "ARC", layer);
            AppendPair(sb, "10", F(cx));
            AppendPair(sb, "20", F(cy));
            AppendPair(sb, "40", F(r));
            AppendPair(sb, "50", F(startDeg));
            AppendPair(sb, "51", F(endDeg));
        }

        private static void AddRoundedRect(StringBuilder sb, string layer, double cx, double cy, double wx, double wy, double cornerR)
        {
            double hx = Math.Max(0.1, wx * 0.5);
            double hy = Math.Max(0.1, wy * 0.5);
            double r = Math.Max(0.0, Math.Min(cornerR, Math.Min(hx, hy)));
            if (r < 1e-3)
            {
                AddLine(sb, layer, cx - hx, cy - hy, cx + hx, cy - hy);
                AddLine(sb, layer, cx + hx, cy - hy, cx + hx, cy + hy);
                AddLine(sb, layer, cx + hx, cy + hy, cx - hx, cy + hy);
                AddLine(sb, layer, cx - hx, cy + hy, cx - hx, cy - hy);
                return;
            }
            // Straight edges
            if (hx - r > 1e-4)
            {
                AddLine(sb, layer, cx - hx + r, cy - hy, cx + hx - r, cy - hy);
                AddLine(sb, layer, cx + hx - r, cy + hy, cx - hx + r, cy + hy);
            }
            if (hy - r > 1e-4)
            {
                AddLine(sb, layer, cx + hx, cy - hy + r, cx + hx, cy + hy - r);
                AddLine(sb, layer, cx - hx, cy + hy - r, cx - hx, cy - hy + r);
            }
            // 4 corner arcs (CCW)
            AddArc(sb, layer, cx + hx - r, cy - hy + r, r, 270.0, 360.0);
            AddArc(sb, layer, cx + hx - r, cy + hy - r, r, 0.0, 90.0);
            AddArc(sb, layer, cx - hx + r, cy + hy - r, r, 90.0, 180.0);
            AddArc(sb, layer, cx - hx + r, cy - hy + r, r, 180.0, 270.0);
        }

        private static void AddSlot(StringBuilder sb, string layer, double cx, double cy, double length, double width, double angleDeg)
        {
            double r = Math.Max(0.1, width * 0.5);
            double halfCc = Math.Max(0.0, (length - width) * 0.5);
            if (halfCc < 1e-3)
            {
                AddCircle(sb, layer, cx, cy, r);
                return;
            }
            double rad = angleDeg * Math.PI / 180.0;
            double c = Math.Cos(rad);
            double s = Math.Sin(rad);
            double c1x = cx - halfCc * c, c1y = cy - halfCc * s;
            double c2x = cx + halfCc * c, c2y = cy + halfCc * s;
            double nx = -s * r, ny = c * r;

            AddLine(sb, layer, c1x + nx, c1y + ny, c2x + nx, c2y + ny);
            AddLine(sb, layer, c2x - nx, c2y - ny, c1x - nx, c1y - ny);
            AddArc(sb, layer, c2x, c2y, r, angleDeg - 90.0, angleDeg + 90.0);
            AddArc(sb, layer, c1x, c1y, r, angleDeg + 90.0, angleDeg + 270.0);
        }

        private static void AddContourPath(StringBuilder sb, string layer, ContourPath path, double shiftX, double shiftY)
        {
            if (path == null || path.Vertices == null || path.Vertices.Count < 2) return;
            int n = path.Vertices.Count;
            int edges = path.Closed ? n : (n - 1);
            for (int i = 0; i < edges; i++)
            {
                ContourVertex a = path.Vertices[i];
                ContourVertex b = path.Vertices[(i + 1) % n];
                double ax = shiftX + a.X, ay = shiftY + a.Y;
                double bx = shiftX + b.X, by = shiftY + b.Y;
                double cx, cy, r, sa, sw;
                if (ContourVertex.TryGetArcFromBulge(ax, ay, bx, by, a.Bulge, out cx, out cy, out r, out sa, out sw))
                {
                    double saDeg = sa * 180.0 / Math.PI;
                    double eaDeg = (sa + sw) * 180.0 / Math.PI;
                    if (sw >= 0.0)
                        AddArc(sb, layer, cx, cy, r, saDeg, eaDeg);
                    else
                        AddArc(sb, layer, cx, cy, r, eaDeg, saDeg);
                }
                else
                {
                    AddLine(sb, layer, ax, ay, bx, by);
                }
            }
        }

        public static string BuildDxf(PartProject proj)
        {
            StringBuilder sb = new StringBuilder();
            WorkpieceSpec wp = (proj != null && proj.Workpiece != null) ? proj.Workpiece : new WorkpieceSpec();

            AppendPair(sb, "0", "SECTION");
            AppendPair(sb, "2", "HEADER");
            AppendPair(sb, "9", "$ACADVER");
            AppendPair(sb, "1", "AC1009");
            AppendPair(sb, "9", "$INSUNITS");
            AppendPair(sb, "70", "4");
            AppendPair(sb, "0", "ENDSEC");

            AppendPair(sb, "0", "SECTION");
            AppendPair(sb, "2", "ENTITIES");

            // 1. Workpiece outline
            double x0, y0, x1, y1;
            wp.GetLocalStockBounds(out x0, out y0, out x1, out y1);
            double wcx = (x0 + x1) * 0.5;
            double wcy = (y0 + y1) * 0.5;
            if (wp.Shape == 1)
                AddCircle(sb, "STOCK", wcx, wcy, Math.Max(0.5, wp.WidthX * 0.5));
            else
                AddRoundedRect(sb, "STOCK", wcx, wcy, x1 - x0, y1 - y0, 0.0);

            // 2. All enabled operations
            if (proj != null && proj.Operations != null)
            {
                for (int i = 0; i < proj.Operations.Count; i++)
                {
                    CamOperation op = proj.Operations[i];
                    if (op == null || !op.Enabled) continue;
                    if (proj.ActiveSetupSide >= 0 && (op.SetupSide == 1 ? 1 : 0) != proj.ActiveSetupSide) continue;
                    if (proj.ActiveSetupSide == 1 && op.SetupSide == 1)
                    {
                        op = op.Clone();
                        PartProject.MirrorOperationGeometryInPlace(op, wp, wp.FlipAxis == 1, wp.FlipAxis == 0);
                    }

                    double offCx, offCy;
                    op.GetEffectiveCenterOffset(wp, out offCx, out offCy);
                    double cx = wp.BaseX + offCx;
                    double cy = wp.BaseY + offCy;

                    if (op.Kind == CamOpKind.RectPocket)
                    {
                        AddRoundedRect(sb, "POCKET", cx, cy, op.WidthX, op.WidthY, op.CornerRadius);
                    }
                    else if (op.Kind == CamOpKind.Boss)
                    {
                        if (op.BossShape == 1)
                            AddCircle(sb, "BOSS", cx, cy, Math.Max(0.1, op.HoleD * 0.5));
                        else if (op.BossShape == 2)
                            AddSlot(sb, "BOSS", cx, cy, op.SlotLength, op.SlotWidth, op.SlotAngleDeg);
                        else
                            AddRoundedRect(sb, "BOSS", cx, cy, op.WidthX, op.WidthY, op.CornerRadius);
                    }
                    else if (op.Kind == CamOpKind.HoleSingle)
                    {
                        AddCircle(sb, "HOLE", cx, cy, Math.Max(0.1, op.HoleD * 0.5));
                    }
                    else if (op.Kind == CamOpKind.HoleGrid)
                    {
                        int nx = Math.Max(1, op.CountX);
                        int ny = Math.Max(1, op.CountY);
                        double r = Math.Max(0.1, op.HoleD * 0.5);
                        double sx = (op.FeatureAnchor == 4) ? cx : (cx - (nx - 1) * op.StepX * 0.5);
                        double sy = (op.FeatureAnchor == 4) ? cy : (cy - (ny - 1) * op.StepY * 0.5);
                        for (int gy = 0; gy < ny; gy++)
                            for (int gx = 0; gx < nx; gx++)
                                AddCircle(sb, "HOLE", sx + gx * op.StepX, sy + gy * op.StepY, r);
                    }
                    else if (op.Kind == CamOpKind.HoleCircle)
                    {
                        int cnt = Math.Max(1, op.CircleCount);
                        double rHole = Math.Max(0.1, op.HoleD * 0.5);
                        double bcdR = Math.Max(0.1, op.CircleDiameter * 0.5);
                        double stepA = op.FullCircle ? (360.0 / cnt) : op.StepAngleDeg;
                        for (int k = 0; k < cnt; k++)
                        {
                            double aRad = (op.StartAngleDeg + k * stepA) * Math.PI / 180.0;
                            AddCircle(sb, "HOLE", cx + bcdR * Math.Cos(aRad), cy + bcdR * Math.Sin(aRad), rHole);
                        }
                    }
                    else if (op.Kind == CamOpKind.Slot)
                    {
                        AddSlot(sb, "SLOT", cx, cy, op.SlotLength, op.SlotWidth, op.SlotAngleDeg);
                    }
                    else if (op.Kind == CamOpKind.Contour)
                    {
                        AddContourPath(sb, "CONTOUR", op.Contour, cx, cy);
                    }
                    else if (op.Kind == CamOpKind.TextEngrave)
                    {
                        List<List<PointF>> strokes = StrokeFontEngraver.BuildTextStrokes(
                            op.EngraveText, op.TextHeight, op.TextAngleDeg, op.TextMirrorX, cx, cy);
                        for (int si = 0; si < strokes.Count; si++)
                        {
                            List<PointF> st = strokes[si];
                            for (int pi = 0; pi < st.Count - 1; pi++)
                                AddLine(sb, "TEXT", st[pi].X, st[pi].Y, st[pi + 1].X, st[pi + 1].Y);
                        }
                    }
                }
            }

            sb.AppendLine("0");
            sb.AppendLine("ENDSEC");
            sb.AppendLine("0");
            sb.AppendLine("EOF");
            return sb.ToString();
        }

        public static void ExportToFile(string filePath, PartProject proj)
        {
            File.WriteAllText(filePath, BuildDxf(proj), Encoding.ASCII);
        }
    }
}
