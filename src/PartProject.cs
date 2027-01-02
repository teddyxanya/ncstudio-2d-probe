using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace NcStudioProbeGen
{
    public enum ToolCategory
    {
        FlatEndMill = 0,
        ChamferMill90 = 1,
        Drill = 2,
        FaceMill = 3
    }

    public enum CamOpKind
    {
        HoleSingle = 0,
        HoleGrid = 1,
        HoleCircle = 2,
        Slot = 3,
        RectPocket = 4,
        Chamfer45 = 5,
        FaceMill = 6,
        Contour = 7,
        Boss = 8,
        TextEngrave = 9
    }

    public class WorkpieceSpec
    {
        public double BaseX = 0.0;
        public double BaseY = 0.0;
        public double ZTop = 0.0;
        public int OriginMode = 0; // 0 = Центр заготовки, 1 = Левый нижний угол
        public int Shape = 0;      // 0 = Прямоугольник, 1 = Цилиндр/Круг
        public double WidthX = 100.0;
        public double LengthY = 60.0;
        public double Thickness = 10.0;
        public double AngleDeg = 0.0;
        public bool ApplyRotation = false;
        public bool EnableMachineLimits = true;
        public double MachineMaxX = 300.0;
        public double MachineMaxY = 400.0;
        public double MachineMaxZ = 100.0;
        public double StockTopZ = 0.0;
        public double StockBottomZ = 0.0;
        public double StockSideX = 0.0;
        public double StockSideY = 0.0;
        public int FlipAxis = 0; // 0 = Переворот вокруг оси X (Y -> -Y), 1 = вокруг оси Y (X -> -X)

        public WorkpieceSpec Clone()
        {
            WorkpieceSpec w = new WorkpieceSpec();
            w.BaseX = BaseX;
            w.BaseY = BaseY;
            w.ZTop = ZTop;
            w.OriginMode = OriginMode;
            w.Shape = Shape;
            w.WidthX = WidthX;
            w.LengthY = LengthY;
            w.Thickness = Thickness;
            w.AngleDeg = AngleDeg;
            w.ApplyRotation = ApplyRotation;
            w.EnableMachineLimits = EnableMachineLimits;
            w.MachineMaxX = MachineMaxX;
            w.MachineMaxY = MachineMaxY;
            w.MachineMaxZ = MachineMaxZ;
            w.StockTopZ = StockTopZ;
            w.StockBottomZ = StockBottomZ;
            w.StockSideX = StockSideX;
            w.StockSideY = StockSideY;
            w.FlipAxis = FlipAxis;
            return w;
        }

        public void GetStockBounds(out double minX, out double maxX, out double minY, out double maxY, out double zBot, out double zTop)
        {
            double x0, y0, x1, y1;
            GetLocalStockBounds(out x0, out y0, out x1, out y1);
            double sx = Math.Max(0.0, StockSideX);
            double sy = Math.Max(0.0, StockSideY);
            double topA = Math.Max(0.0, StockTopZ);
            double botA = Math.Max(0.0, StockBottomZ);
            minX = x0 - sx;
            maxX = x1 + sx;
            minY = y0 - sy;
            maxY = y1 + sy;
            zTop = ZTop + topA;
            zBot = ZTop - Math.Max(0.1, Thickness) - botA;
        }

        public void GetLocalStockBounds(out double x0, out double y0, out double x1, out double y1)
        {
            if (Shape == 1)
            {
                double r = Math.Max(0.5, WidthX * 0.5);
                x0 = BaseX - r; x1 = BaseX + r;
                y0 = BaseY - r; y1 = BaseY + r;
            }
            else if (OriginMode == 0)
            {
                double hx = Math.Max(0.5, WidthX * 0.5);
                double hy = Math.Max(0.5, LengthY * 0.5);
                x0 = BaseX - hx; x1 = BaseX + hx;
                y0 = BaseY - hy; y1 = BaseY + hy;
            }
            else
            {
                x0 = BaseX; x1 = BaseX + Math.Max(1.0, WidthX);
                y0 = BaseY; y1 = BaseY + Math.Max(1.0, LengthY);
            }
        }
    }

    public class ContourVertex
    {
        public double X;
        public double Y;
        public double Bulge;

        public ContourVertex() { }

        public ContourVertex(double x, double y)
        {
            X = x; Y = y; Bulge = 0.0;
        }

        public ContourVertex(double x, double y, double bulge)
        {
            X = x; Y = y; Bulge = bulge;
        }

        public ContourVertex Clone()
        {
            return new ContourVertex(X, Y, Bulge);
        }

        public static bool TryGetArcFromBulge(
            double x0, double y0, double x1, double y1, double bulge,
            out double cx, out double cy, out double r, out double startRad, out double sweepRad)
        {
            cx = 0.0; cy = 0.0; r = 0.0; startRad = 0.0; sweepRad = 0.0;
            if (Math.Abs(bulge) < 1e-6) return false;
            double dx = x1 - x0;
            double dy = y1 - y0;
            double chord = Math.Sqrt(dx * dx + dy * dy);
            if (chord < 1e-6) return false;

            double b2 = bulge * bulge;
            double cotHalf = (1.0 - b2) / (2.0 * bulge);
            double mx = 0.5 * (x0 + x1);
            double my = 0.5 * (y0 + y1);

            cx = mx - 0.5 * dy * cotHalf;
            cy = my + 0.5 * dx * cotHalf;
            r = Math.Sqrt((x0 - cx) * (x0 - cx) + (y0 - cy) * (y0 - cy));
            if (double.IsNaN(r) || double.IsInfinity(r) || r < 1e-5 || r > 1e6)
                return false;

            startRad = Math.Atan2(y0 - cy, x0 - cx);
            sweepRad = 4.0 * Math.Atan(bulge);
            if (Math.Abs(sweepRad) < 1e-6) return false;
            return true;
        }
    }

    public class ContourPath
    {
        public string Name = "Контур";
        public bool Closed = true;
        public List<ContourVertex> Vertices = new List<ContourVertex>();

        public ContourPath Clone()
        {
            ContourPath cp = new ContourPath();
            cp.Name = Name;
            cp.Closed = Closed;
            for (int i = 0; i < Vertices.Count; i++)
                cp.Vertices.Add(Vertices[i].Clone());
            return cp;
        }

        public void StripDuplicateVertices(double eps)
        {
            if (Vertices == null || Vertices.Count < 2) return;
            List<ContourVertex> clean = new List<ContourVertex>(Vertices.Count);
            for (int i = 0; i < Vertices.Count; i++)
            {
                ContourVertex v = Vertices[i];
                if (clean.Count == 0)
                {
                    clean.Add(v.Clone());
                }
                else
                {
                    ContourVertex prev = clean[clean.Count - 1];
                    double d = Math.Sqrt((v.X - prev.X) * (v.X - prev.X) + (v.Y - prev.Y) * (v.Y - prev.Y));
                    if (d >= eps) clean.Add(v.Clone());
                    else prev.Bulge = v.Bulge;
                }
            }
            if (Closed && clean.Count >= 3)
            {
                ContourVertex f = clean[0];
                ContourVertex l = clean[clean.Count - 1];
                double dClose = Math.Sqrt((l.X - f.X) * (l.X - f.X) + (l.Y - f.Y) * (l.Y - f.Y));
                if (dClose < eps) clean.RemoveAt(clean.Count - 1);
            }
            Vertices = clean;
        }

        public List<PointF> ToDiscretizedPoints(double maxArcStepDeg)
        {
            List<PointF> pts = new List<PointF>();
            if (Vertices == null || Vertices.Count == 0) return pts;
            double maxStepRad = Math.Max(0.5, maxArcStepDeg) * Math.PI / 180.0;
            int n = Vertices.Count;
            int edgeCount = Closed ? n : (n - 1);
            pts.Add(new PointF((float)Vertices[0].X, (float)Vertices[0].Y));

            for (int i = 0; i < edgeCount; i++)
            {
                ContourVertex a = Vertices[i];
                ContourVertex b = Vertices[(i + 1) % n];
                double cx, cy, r, sa, sw;
                if (ContourVertex.TryGetArcFromBulge(a.X, a.Y, b.X, b.Y, a.Bulge, out cx, out cy, out r, out sa, out sw))
                {
                    int steps = Math.Max(4, (int)Math.Ceiling(Math.Abs(sw) / maxStepRad));
                    for (int k = 1; k < steps; k++)
                    {
                        double ang = sa + sw * ((double)k / steps);
                        pts.Add(new PointF((float)(cx + r * Math.Cos(ang)), (float)(cy + r * Math.Sin(ang))));
                    }
                }
                if (i + 1 < n)
                    pts.Add(new PointF((float)b.X, (float)b.Y));
            }
            return pts;
        }

        public double ComputeSignedArea2()
        {
            if (Vertices == null || Vertices.Count < 2) return 0.0;
            List<PointF> pts = ToDiscretizedPoints(5.0);
            if (pts.Count < 3) return 0.0;
            double area2 = 0.0;
            for (int i = 0; i < pts.Count; i++)
            {
                PointF a = pts[i];
                PointF b = pts[(i + 1) % pts.Count];
                area2 += (double)a.X * b.Y - (double)b.X * a.Y;
            }
            return area2;
        }

        public void ReverseInPlaceKeepStart()
        {
            if (Vertices == null || Vertices.Count < 2) return;
            int n = Vertices.Count;
            List<ContourVertex> rev = new List<ContourVertex>(n);
            if (Closed)
            {
                // Keep Vertices[0] as start, reverse edges: edge (oldStart -> oldEnd) becomes (oldEnd -> oldStart) with bulge = -oldStart.Bulge
                rev.Add(new ContourVertex(Vertices[0].X, Vertices[0].Y, -Vertices[n - 1].Bulge));
                for (int k = 1; k < n; k++)
                {
                    ContourVertex pos = Vertices[n - k];
                    ContourVertex oldStart = Vertices[n - k - 1];
                    rev.Add(new ContourVertex(pos.X, pos.Y, -oldStart.Bulge));
                }
            }
            else
            {
                for (int k = 0; k < n; k++)
                {
                    ContourVertex pos = Vertices[n - 1 - k];
                    double newBulge = (k < n - 1) ? -Vertices[n - 2 - k].Bulge : 0.0;
                    rev.Add(new ContourVertex(pos.X, pos.Y, newBulge));
                }
            }
            Vertices = rev;
        }
    }

    public class CamOperation
    {
        public int Id = 0;
        public string Name = "";
        public bool Enabled = true;
        public bool ShowToolpath = true;
        public CamOpKind Kind = CamOpKind.Chamfer45;
        public ToolCategory ToolCat = ToolCategory.ChamferMill90;
        public bool ExplicitToolCategory = false;

        // Workpiece-local position & dims
        public double OffsetX = 0.0;
        public double OffsetY = 0.0;
        public int FeatureAnchor = 4; // 0=TL, 1=TC, 2=TR, 3=ML, 4=Center, 5=MR, 6=BL, 7=BC, 8=BR
        public int OriginMode = 0; // 0 = center, 1 = bottom-left
        public int ToolNumber = 0; // 0 = manual, >0 = ToolLibrary preset number
        public double WidthX = 100.0;
        public double WidthY = 60.0;
        public double CornerRadius = 0.0;

        // Cut depth & tool
        public double StartZ = 0.0; // Уровень верха операции (глубина уступа от ZTop, мм >= 0)
        public int SetupSide = 0;   // 0 = Установ 1 (Сторона A), 1 = Установ 2 (Сторона B)
        public double Depth = 5.0;
        public double PassZ = 1.0;
        public double ToolD = 6.0;
        public double StepPct = 60.0;
        public bool FinishWall = true;
        public double FinishAllowance = 0.15;

        // Cutting feeds & heights
        public int SpindleRpm = 12000;
        public double FeedXY = 600.0;
        public double FeedZ = 150.0;
        public double FeedEntry = 250.0;
        public double SafeZ = 15.0;
        public double ApproachZ = 2.0;

        // Lead-in / entry / arc options
        public int EntryZ = 1;      // 0 = plunge, 1 = ramp, 2 = helix
        public int LeadType = 0;    // 0 = arc, 1 = line, 2 = none
        public double LeadSize = 2.5;
        public double RampDeg = 3.0;
        public double Overlap = 1.0;
        public bool ClimbCut = true;
        public bool UseG02G03 = false;
        public bool PauseOnToolChange = false;

        // Holes (Single / Grid / Circle)
        public int HoleMode = 0;    // 0 = Helical, 1 = Peck Drill
        public double HoleD = 20.0;
        public double PitchZ = 0.5;
        public double PeckZ = 3.0;
        public bool SpringPass = true;
        public int CountX = 3;
        public int CountY = 2;
        public double StepX = 25.0;
        public double StepY = 20.0;
        public int CircleCount = 6;
        public double CircleDiameter = 50.0;
        public double StartAngleDeg = 0.0;
        public double StepAngleDeg = 60.0;
        public bool FullCircle = true;

        // Slot
        public double SlotLength = 40.0;
        public double SlotWidth = 10.0;
        public double SlotAngleDeg = 0.0;
        public bool SlotFinishWall = true;

        // FaceMill
        public double OverX = 0.0;
        public double OverY = 0.0;

        // Chamfer45
        public int ChamferGeom = 0;      // 0=rect ext, 1=rect int, 2=hole int, 3=boss ext, 4=edge, 5=scan, 6=multi-CMM, 7=slot int, 8=slot ext
        public int ChamferEdgeDir = 0;   // 0..3
        public double ChamferSize = 1.0;
        public double ChamferTipD = 0.5;
        public double ChamferExtraZ = 1.0;
        public bool ChamferScanClosed = true;
        public int ChamferScanSide = 0;  // 0=outside, 1=inside, 2=on-line
        public int SelectedContourFeatureId = -1;
        public List<int> SelectedCmmFeatureIds = new List<int>();
        public int ParentOpId = -1;      // -1 = independent, 0 = workpiece stock, >0 = parent op Id

        // Rest Machining
        public bool RestMachining = false;
        public double PrevToolD = 0.0;
        public int RestSourceOpId = -1;

        // Boss / Extrude
        public int BossShape = 0;            // 0=Rect (with CornerRadius), 1=Circle (HoleD), 2=Slot/Oval (SlotLength x SlotWidth x SlotAngleDeg)
        public double BossClearMargin = 0.0; // <= 0: clear to workpiece bounds; > 0: clear zone width around boss in mm

        // Contour
        public int CutSide = 0;          // 0=outside, 1=inside, 2=on-line
        public int TabsCount = 0;        // 0..8 holding tabs / bridges
        public double TabsWidth = 5.0;   // mm
        public double TabsHeight = 1.5;  // mm
        public ContourPath Contour = new ContourPath();

        // Text Engraving
        public string EngraveText = "PART-01";
        public double TextHeight = 8.0;
        public double TextAngleDeg = 0.0;
        public bool TextMirrorX = false;

        // v7.0.0 Roadmap fields
        public int PocketStrategy = 0;       // 0=Concentric rings, 1=Adaptive / Trochoidal
        public bool ContourPocketFill = false; // Area clearing for closed DXF Contour
        public double ThreadPitch = 1.0;     // Thread pitch (mm) for HoleMode == 2
        public bool ThreadRightHand = true;  // Right-hand (true) / Left-hand (false)
        public bool ThreadInternal = true;   // Internal (true) / External (false)
        public int DwellMs = 0;              // Dwell at bottom (G04 P<ms>) for Drill/Countersink
        public bool VCarveEnabled = false;   // Variable-depth V-Carving
        public double VCarveAngleDeg = 60.0; // V-bit included angle (deg)

        // KMM link
        public int SourceFeatureId = -1;

        public void GetFeatureSize(out double sizeX, out double sizeY)
        {
            sizeX = 0.0;
            sizeY = 0.0;
            if (Kind == CamOpKind.HoleSingle)
            {
                double d = Math.Max(0.1, HoleD);
                sizeX = d;
                sizeY = d;
            }
            else if (Kind == CamOpKind.HoleGrid)
            {
                double d = Math.Max(0.1, HoleD);
                int nx = Math.Max(1, CountX);
                int ny = Math.Max(1, CountY);
                sizeX = (nx - 1) * Math.Abs(StepX) + d;
                sizeY = (ny - 1) * Math.Abs(StepY) + d;
            }
            else if (Kind == CamOpKind.HoleCircle)
            {
                double total = Math.Max(0.1, Math.Abs(CircleDiameter) + Math.Max(0.1, HoleD));
                sizeX = total;
                sizeY = total;
            }
            else if (Kind == CamOpKind.Slot)
            {
                double l = Math.Max(0.1, SlotLength);
                double w = Math.Max(0.1, SlotWidth);
                double lCc = Math.Max(0.0, l - w);
                double rad = SlotAngleDeg * Math.PI / 180.0;
                sizeX = lCc * Math.Abs(Math.Cos(rad)) + w;
                sizeY = lCc * Math.Abs(Math.Sin(rad)) + w;
            }
            else if (Kind == CamOpKind.RectPocket || Kind == CamOpKind.FaceMill)
            {
                sizeX = Math.Max(0.1, WidthX);
                sizeY = Math.Max(0.1, WidthY);
            }
            else if (Kind == CamOpKind.Chamfer45)
            {
                if (ChamferGeom == 0 || ChamferGeom == 1)
                {
                    sizeX = Math.Max(0.1, WidthX);
                    sizeY = Math.Max(0.1, WidthY);
                }
                else if (ChamferGeom == 2 || ChamferGeom == 3)
                {
                    double d = (WidthX > 0.05) ? WidthX : Math.Max(0.1, HoleD);
                    sizeX = d;
                    sizeY = d;
                }
                else if (ChamferGeom == 7 || ChamferGeom == 8)
                {
                    double l = Math.Max(0.1, SlotLength);
                    double w = Math.Max(0.1, SlotWidth);
                    double lCc = Math.Max(0.0, l - w);
                    double rad = SlotAngleDeg * Math.PI / 180.0;
                    sizeX = lCc * Math.Abs(Math.Cos(rad)) + w;
                    sizeY = lCc * Math.Abs(Math.Sin(rad)) + w;
                }
                else if (ChamferGeom == 4)
                {
                    double len = Math.Max(0.1, WidthX);
                    if (ChamferEdgeDir == 2 || ChamferEdgeDir == 3)
                    {
                        sizeX = 0.0;
                        sizeY = len;
                    }
                    else
                    {
                        sizeX = len;
                        sizeY = 0.0;
                    }
                }
                else if (ChamferGeom == 5 && Contour != null && Contour.Vertices != null && Contour.Vertices.Count > 0)
                {
                    List<PointF> pts = Contour.ToDiscretizedPoints(15.0);
                    if (pts.Count > 0)
                    {
                        double minX = pts[0].X, maxX = pts[0].X, minY = pts[0].Y, maxY = pts[0].Y;
                        for (int i = 1; i < pts.Count; i++)
                        {
                            if (pts[i].X < minX) minX = pts[i].X;
                            if (pts[i].X > maxX) maxX = pts[i].X;
                            if (pts[i].Y < minY) minY = pts[i].Y;
                            if (pts[i].Y > maxY) maxY = pts[i].Y;
                        }
                        sizeX = Math.Max(0.0, maxX - minX);
                        sizeY = Math.Max(0.0, maxY - minY);
                    }
                }
            }
            else if (Kind == CamOpKind.Boss)
            {
                if (BossShape == 1)
                {
                    double d = Math.Max(0.1, HoleD);
                    sizeX = d;
                    sizeY = d;
                }
                else if (BossShape == 2)
                {
                    double l = Math.Max(0.1, SlotLength);
                    double w = Math.Max(0.1, SlotWidth);
                    double lCc = Math.Max(0.0, l - w);
                    double rad = SlotAngleDeg * Math.PI / 180.0;
                    sizeX = lCc * Math.Abs(Math.Cos(rad)) + w;
                    sizeY = lCc * Math.Abs(Math.Sin(rad)) + w;
                }
                else
                {
                    sizeX = Math.Max(0.1, WidthX);
                    sizeY = Math.Max(0.1, WidthY);
                }
            }
            else if (Kind == CamOpKind.Contour)
            {
                if (Contour != null && Contour.Vertices != null && Contour.Vertices.Count > 0)
                {
                    List<PointF> pts = Contour.ToDiscretizedPoints(15.0);
                    if (pts.Count > 0)
                    {
                        double minX = pts[0].X, maxX = pts[0].X, minY = pts[0].Y, maxY = pts[0].Y;
                        for (int i = 1; i < pts.Count; i++)
                        {
                            if (pts[i].X < minX) minX = pts[i].X;
                            if (pts[i].X > maxX) maxX = pts[i].X;
                            if (pts[i].Y < minY) minY = pts[i].Y;
                            if (pts[i].Y > maxY) maxY = pts[i].Y;
                        }
                        sizeX = Math.Max(0.0, maxX - minX);
                        sizeY = Math.Max(0.0, maxY - minY);
                    }
                }
            }
            else if (Kind == CamOpKind.TextEngrave)
            {
                double tw, th;
                StrokeFontEngraver.MeasureText(EngraveText, TextHeight, out tw, out th);
                double rad = TextAngleDeg * Math.PI / 180.0;
                double c = Math.Abs(Math.Cos(rad));
                double s = Math.Abs(Math.Sin(rad));
                sizeX = tw * c + th * s;
                sizeY = tw * s + th * c;
            }
        }

        public void GetEffectiveCenterOffset(WorkpieceSpec wp, out double cx, out double cy)
        {
            double sizeX, sizeY;
            GetFeatureSize(out sizeX, out sizeY);
            int a = FeatureAnchor;
            if (a < 0 || a > 8) a = 4;
            int col = (a % 3) - 1;  // -1, 0, +1
            int row = 1 - (a / 3);  // +1, 0, -1
            cx = OffsetX - col * sizeX * 0.5;
            cy = OffsetY - row * sizeY * 0.5;
        }

        public ToolCategory EffectiveToolCategory()
        {
            if (ExplicitToolCategory) return ToolCat;
            if (Kind == CamOpKind.Chamfer45) return ToolCategory.ChamferMill90;
            if (Kind == CamOpKind.FaceMill) return ToolCategory.FaceMill;
            if (Kind == CamOpKind.HoleSingle || Kind == CamOpKind.HoleGrid || Kind == CamOpKind.HoleCircle)
                return (HoleMode == 1) ? ToolCategory.Drill : ToolCategory.FlatEndMill;
            return ToolCategory.FlatEndMill;
        }

        public static string ToolCategoryLabel(ToolCategory cat)
        {
            if (cat == ToolCategory.ChamferMill90) return "CHAMFER 90";
            if (cat == ToolCategory.Drill) return "DRILL";
            if (cat == ToolCategory.FaceMill) return "FACEMILL";
            return "ENDMILL";
        }

        public string DisplayTitle()
        {
            if (!string.IsNullOrEmpty(Name)) return Name;
            if (Kind == CamOpKind.HoleSingle)
                return string.Format(CultureInfo.InvariantCulture, "Отверстие Ø{0:0.#}", HoleD);
            if (Kind == CamOpKind.HoleGrid)
                return string.Format(CultureInfo.InvariantCulture, "Сетка отв. {0}×{1} Ø{2:0.#}", CountX, CountY, HoleD);
            if (Kind == CamOpKind.HoleCircle)
                return string.Format(CultureInfo.InvariantCulture, "Отв. по кругу {0}×Ø{1:0.#}", CircleCount, HoleD);
            if (Kind == CamOpKind.Slot)
                return string.Format(CultureInfo.InvariantCulture, "Паз {0:0.#}×{1:0.#}", SlotLength, SlotWidth);
            if (Kind == CamOpKind.RectPocket)
                return string.Format(CultureInfo.InvariantCulture, "Карман {0:0.#}×{1:0.#}", WidthX, WidthY);
            if (Kind == CamOpKind.Chamfer45)
                return string.Format(CultureInfo.InvariantCulture, "Фаска 45° C={0:0.##}", ChamferSize);
            if (Kind == CamOpKind.FaceMill)
                return string.Format(CultureInfo.InvariantCulture, "Торцовка {0:0.#}×{1:0.#}", WidthX, WidthY);
            if (Kind == CamOpKind.Boss)
            {
                if (BossShape == 1)
                    return string.Format(CultureInfo.InvariantCulture, "Бобышка Ø{0:0.#}", HoleD);
                if (BossShape == 2)
                    return string.Format(CultureInfo.InvariantCulture, "Бобышка паз {0:0.#}×{1:0.#}", SlotLength, SlotWidth);
                return string.Format(CultureInfo.InvariantCulture, "Бобышка {0:0.#}×{1:0.#}", WidthX, WidthY);
            }
            if (Kind == CamOpKind.TextEngrave)
            {
                string t = string.IsNullOrEmpty(EngraveText) ? "ТЕКСТ" : EngraveText;
                if (t.Length > 14) t = t.Substring(0, 14) + "…";
                return "Гравировка \"" + t + "\"";
            }
            int pts = (Contour != null && Contour.Vertices != null) ? Contour.Vertices.Count : 0;
            return string.Format(CultureInfo.InvariantCulture, "Контур ({0} т.)", pts);
        }

        public static CamOperation CreateDefault(CamOpKind kind)
        {
            CamOperation op = new CamOperation();
            op.Kind = kind;
            if (kind == CamOpKind.Chamfer45)
            {
                op.ToolCat = ToolCategory.ChamferMill90;
                op.ToolD = 6.0;
                op.ChamferSize = 1.0;
                op.ChamferTipD = 0.5;
                op.ChamferExtraZ = 1.0;
                op.WidthX = 100.0;
                op.WidthY = 60.0;
                op.LeadSize = 2.5;
            }
            else if (kind == CamOpKind.FaceMill)
            {
                op.ToolCat = ToolCategory.FaceMill;
                op.ToolD = 20.0;
                op.StepPct = 65.0;
                op.Depth = 1.0;
                op.PassZ = 0.5;
                op.WidthX = 100.0;
                op.WidthY = 60.0;
                op.LeadSize = 5.0;
            }
            else if (kind == CamOpKind.HoleSingle)
            {
                op.ToolCat = ToolCategory.FlatEndMill;
                op.HoleMode = 0;
                op.HoleD = 20.0;
                op.Depth = 10.0;
                op.ToolD = 6.0;
                op.PitchZ = 0.5;
                op.PeckZ = 3.0;
                op.SpringPass = true;
            }
            else if (kind == CamOpKind.HoleGrid)
            {
                op.ToolCat = ToolCategory.Drill;
                op.HoleMode = 1;
                op.HoleD = 6.0;
                op.ToolD = 6.0;
                op.Depth = 10.0;
                op.PeckZ = 3.0;
                op.CountX = 3;
                op.CountY = 2;
                op.StepX = 25.0;
                op.StepY = 20.0;
            }
            else if (kind == CamOpKind.HoleCircle)
            {
                op.ToolCat = ToolCategory.FlatEndMill;
                op.HoleMode = 0;
                op.HoleD = 10.0;
                op.ToolD = 6.0;
                op.Depth = 10.0;
                op.PitchZ = 0.5;
                op.PeckZ = 3.0;
                op.CircleCount = 6;
                op.CircleDiameter = 50.0;
                op.StartAngleDeg = 0.0;
                op.StepAngleDeg = 60.0;
                op.FullCircle = true;
            }
            else if (kind == CamOpKind.Slot)
            {
                op.ToolCat = ToolCategory.FlatEndMill;
                op.ToolD = 6.0;
                op.SlotLength = 40.0;
                op.SlotWidth = 10.0;
                op.SlotAngleDeg = 0.0;
                op.Depth = 5.0;
                op.PassZ = 1.0;
                op.StepPct = 60.0;
                op.SlotFinishWall = true;
            }
            else if (kind == CamOpKind.RectPocket)
            {
                op.ToolCat = ToolCategory.FlatEndMill;
                op.ToolD = 6.0;
                op.WidthX = 40.0;
                op.WidthY = 30.0;
                op.Depth = 5.0;
                op.PassZ = 1.0;
                op.StepPct = 60.0;
                op.FinishWall = true;
                op.FinishAllowance = 0.15;
                op.LeadSize = 5.0;
            }
            else if (kind == CamOpKind.Boss)
            {
                op.ToolCat = ToolCategory.FlatEndMill;
                op.BossShape = 0;
                op.BossClearMargin = 0.0;
                op.ToolD = 6.0;
                op.WidthX = 40.0;
                op.WidthY = 30.0;
                op.CornerRadius = 3.0;
                op.HoleD = 30.0;
                op.SlotLength = 40.0;
                op.SlotWidth = 16.0;
                op.SlotAngleDeg = 0.0;
                op.Depth = 4.0;
                op.PassZ = 1.0;
                op.StepPct = 60.0;
                op.FinishWall = true;
                op.FinishAllowance = 0.15;
                op.LeadSize = 3.0;
            }
            else if (kind == CamOpKind.Contour)
            {
                op.ToolCat = ToolCategory.FlatEndMill;
                op.ToolD = 6.0;
                op.Depth = 5.0;
                op.PassZ = 1.5;
                op.CutSide = 0;
                op.TabsCount = 0;
                op.TabsWidth = 5.0;
                op.TabsHeight = 1.5;
                op.Contour = new ContourPath();
                op.Contour.Name = "Прямоугольник";
                op.Contour.Closed = true;
                op.Contour.Vertices.Add(new ContourVertex(-20.0, -15.0, 0.0));
                op.Contour.Vertices.Add(new ContourVertex(20.0, -15.0, 0.0));
                op.Contour.Vertices.Add(new ContourVertex(20.0, 15.0, 0.0));
                op.Contour.Vertices.Add(new ContourVertex(-20.0, 15.0, 0.0));
            }
            else if (kind == CamOpKind.TextEngrave)
            {
                op.ToolCat = ToolCategory.ChamferMill90;
                op.ToolD = 3.0;
                op.Depth = 0.3;
                op.PassZ = 0.3;
                op.FeedXY = 300.0;
                op.FeedZ = 100.0;
                op.SpindleRpm = 16000;
                op.EngraveText = "PART-01";
                op.TextHeight = 8.0;
                op.TextAngleDeg = 0.0;
                op.TextMirrorX = false;
            }
            return op;
        }

        public CamOperation Clone()
        {
            CamOperation c = new CamOperation();
            c.Id = Id;
            c.Name = Name;
            c.Enabled = Enabled;
            c.ShowToolpath = ShowToolpath;
            c.Kind = Kind;
            c.ToolCat = ToolCat;
            c.ExplicitToolCategory = ExplicitToolCategory;
            c.OffsetX = OffsetX;
            c.OffsetY = OffsetY;
            c.FeatureAnchor = FeatureAnchor;
            c.OriginMode = OriginMode;
            c.ToolNumber = ToolNumber;
            c.WidthX = WidthX;
            c.WidthY = WidthY;
            c.CornerRadius = CornerRadius;
            c.StartZ = StartZ;
            c.SetupSide = SetupSide;
            c.Depth = Depth;
            c.PassZ = PassZ;
            c.ToolD = ToolD;
            c.StepPct = StepPct;
            c.FinishWall = FinishWall;
            c.FinishAllowance = FinishAllowance;
            c.SpindleRpm = SpindleRpm;
            c.FeedXY = FeedXY;
            c.FeedZ = FeedZ;
            c.FeedEntry = FeedEntry;
            c.SafeZ = SafeZ;
            c.ApproachZ = ApproachZ;
            c.EntryZ = EntryZ;
            c.LeadType = LeadType;
            c.LeadSize = LeadSize;
            c.RampDeg = RampDeg;
            c.Overlap = Overlap;
            c.ClimbCut = ClimbCut;
            c.UseG02G03 = UseG02G03;
            c.PauseOnToolChange = PauseOnToolChange;
            c.HoleMode = HoleMode;
            c.HoleD = HoleD;
            c.PitchZ = PitchZ;
            c.PeckZ = PeckZ;
            c.SpringPass = SpringPass;
            c.CountX = CountX;
            c.CountY = CountY;
            c.StepX = StepX;
            c.StepY = StepY;
            c.CircleCount = CircleCount;
            c.CircleDiameter = CircleDiameter;
            c.StartAngleDeg = StartAngleDeg;
            c.StepAngleDeg = StepAngleDeg;
            c.FullCircle = FullCircle;
            c.SlotLength = SlotLength;
            c.SlotWidth = SlotWidth;
            c.SlotAngleDeg = SlotAngleDeg;
            c.SlotFinishWall = SlotFinishWall;
            c.OverX = OverX;
            c.OverY = OverY;
            c.ChamferGeom = ChamferGeom;
            c.ChamferEdgeDir = ChamferEdgeDir;
            c.ChamferSize = ChamferSize;
            c.ChamferTipD = ChamferTipD;
            c.ChamferExtraZ = ChamferExtraZ;
            c.ChamferScanClosed = ChamferScanClosed;
            c.ChamferScanSide = ChamferScanSide;
            c.SelectedContourFeatureId = SelectedContourFeatureId;
            for (int i = 0; i < SelectedCmmFeatureIds.Count; i++)
                c.SelectedCmmFeatureIds.Add(SelectedCmmFeatureIds[i]);
            c.ParentOpId = ParentOpId;
            c.RestMachining = RestMachining;
            c.PrevToolD = PrevToolD;
            c.RestSourceOpId = RestSourceOpId;
            c.BossShape = BossShape;
            c.BossClearMargin = BossClearMargin;
            c.CutSide = CutSide;
            c.TabsCount = TabsCount;
            c.TabsWidth = TabsWidth;
            c.TabsHeight = TabsHeight;
            c.Contour = (Contour != null) ? Contour.Clone() : new ContourPath();
            c.EngraveText = EngraveText;
            c.TextHeight = TextHeight;
            c.TextAngleDeg = TextAngleDeg;
            c.TextMirrorX = TextMirrorX;
            c.PocketStrategy = PocketStrategy;
            c.ContourPocketFill = ContourPocketFill;
            c.ThreadPitch = ThreadPitch;
            c.ThreadRightHand = ThreadRightHand;
            c.ThreadInternal = ThreadInternal;
            c.DwellMs = DwellMs;
            c.VCarveEnabled = VCarveEnabled;
            c.VCarveAngleDeg = VCarveAngleDeg;
            c.SourceFeatureId = SourceFeatureId;
            return c;
        }
    }

    public class PartProject
    {
        public WorkpieceSpec Workpiece = new WorkpieceSpec();
        public List<CamOperation> Operations = new List<CamOperation>();
        public int ActiveSetupSide = -1; // -1 = Все стороны, 0 = Установ 1 (A), 1 = Установ 2 (B)
        public bool EnableSurfaceAutoLevel = false;
        private int nextOpId = 1;

        public PartProject Clone()
        {
            PartProject p = new PartProject();
            p.Workpiece = (Workpiece != null) ? Workpiece.Clone() : new WorkpieceSpec();
            p.ActiveSetupSide = ActiveSetupSide;
            p.EnableSurfaceAutoLevel = EnableSurfaceAutoLevel;
            p.nextOpId = nextOpId;
            for (int i = 0; i < Operations.Count; i++)
            {
                if (Operations[i] != null)
                    p.Operations.Add(Operations[i].Clone());
            }
            return p;
        }

        public void CopyFrom(PartProject src)
        {
            if (src == null) return;
            Workpiece = (src.Workpiece != null) ? src.Workpiece.Clone() : new WorkpieceSpec();
            ActiveSetupSide = src.ActiveSetupSide;
            EnableSurfaceAutoLevel = src.EnableSurfaceAutoLevel;
            Operations.Clear();
            int maxId = 0;
            if (src.Operations != null)
            {
                for (int i = 0; i < src.Operations.Count; i++)
                {
                    if (src.Operations[i] == null) continue;
                    CamOperation c = src.Operations[i].Clone();
                    if (c.Id > maxId) maxId = c.Id;
                    Operations.Add(c);
                }
            }
            nextOpId = Math.Max(src.nextOpId, maxId + 1);
        }

        public int AllocateOpId()
        {
            return nextOpId++;
        }

        public void AddOperation(CamOperation op)
        {
            if (op == null) return;
            if (op.Id <= 0 || FindOperationById(op.Id) != null) op.Id = AllocateOpId();
            else if (op.Id >= nextOpId) nextOpId = op.Id + 1;
            Operations.Add(op);
        }

        public CamOperation FindOperationById(int id)
        {
            if (Operations == null || id <= 0) return null;
            for (int i = 0; i < Operations.Count; i++)
            {
                if (Operations[i] != null && Operations[i].Id == id)
                    return Operations[i];
            }
            return null;
        }

        public void SyncAssociativeOperations()
        {
            if (Operations == null) return;
            WorkpieceSpec wp = Workpiece ?? new WorkpieceSpec();
            for (int i = 0; i < Operations.Count; i++)
            {
                CamOperation op = Operations[i];
                if (op == null || op.Kind != CamOpKind.Chamfer45 || op.ParentOpId < 0)
                    continue;

                if (op.ParentOpId == 0)
                {
                    op.ChamferGeom = 0;
                    op.WidthX = wp.WidthX;
                    op.WidthY = wp.LengthY;
                    op.CornerRadius = 0.0;
                    op.FeatureAnchor = 4;
                    op.OriginMode = 0;
                    op.StartZ = 0.0;
                    if (wp.OriginMode == 0 || wp.Shape == 1)
                    {
                        op.OffsetX = 0.0;
                        op.OffsetY = 0.0;
                    }
                    else
                    {
                        op.OffsetX = wp.WidthX * 0.5;
                        op.OffsetY = wp.LengthY * 0.5;
                    }
                }
                else
                {
                    CamOperation parent = FindOperationById(op.ParentOpId);
                    if (parent == null) continue;
                    op.OffsetX = parent.OffsetX;
                    op.OffsetY = parent.OffsetY;
                    op.FeatureAnchor = parent.FeatureAnchor;
                    op.OriginMode = parent.OriginMode;
                    op.StartZ = parent.StartZ;
                    op.SetupSide = parent.SetupSide;

                    if (parent.Kind == CamOpKind.RectPocket)
                    {
                        op.ChamferGeom = 1;
                        op.WidthX = parent.WidthX;
                        op.WidthY = parent.WidthY;
                        op.CornerRadius = parent.CornerRadius;
                    }
                    else if (parent.Kind == CamOpKind.Slot)
                    {
                        op.ChamferGeom = 7;
                        op.SlotLength = parent.SlotLength;
                        op.SlotWidth = parent.SlotWidth;
                        op.SlotAngleDeg = parent.SlotAngleDeg;
                    }
                    else if (parent.Kind == CamOpKind.HoleSingle)
                    {
                        op.ChamferGeom = 2;
                        op.HoleD = parent.HoleD;
                        op.WidthX = parent.HoleD;
                    }
                    else if (parent.Kind == CamOpKind.FaceMill)
                    {
                        op.ChamferGeom = 0;
                        op.WidthX = parent.WidthX;
                        op.WidthY = parent.WidthY;
                        op.CornerRadius = 0.0;
                    }
                    else if (parent.Kind == CamOpKind.Contour)
                    {
                        op.ChamferGeom = 5;
                        op.Contour = (parent.Contour != null) ? parent.Contour.Clone() : new ContourPath();
                        op.ChamferScanClosed = (parent.Contour != null) ? parent.Contour.Closed : true;
                        op.ChamferScanSide = parent.CutSide;
                    }
                    else if (parent.Kind == CamOpKind.Boss)
                    {
                        if (parent.BossShape == 1)
                        {
                            op.ChamferGeom = 3;
                            op.HoleD = parent.HoleD;
                            op.WidthX = parent.HoleD;
                        }
                        else if (parent.BossShape == 2)
                        {
                            op.ChamferGeom = 8;
                            op.SlotLength = parent.SlotLength;
                            op.SlotWidth = parent.SlotWidth;
                            op.SlotAngleDeg = parent.SlotAngleDeg;
                        }
                        else
                        {
                            op.ChamferGeom = 0;
                            op.WidthX = parent.WidthX;
                            op.WidthY = parent.WidthY;
                            op.CornerRadius = parent.CornerRadius;
                        }
                    }
                }
            }
        }

        public CamOperation CreateAssociativeChamfer(int parentOpId, double chamferSize)
        {
            CamOperation op = CamOperation.CreateDefault(CamOpKind.Chamfer45);
            op.ParentOpId = parentOpId;
            op.ChamferSize = Math.Max(0.05, chamferSize);
            if (parentOpId == 0)
            {
                op.Name = string.Format(CultureInfo.InvariantCulture, "Фаска 45° C={0:0.##} [заготовка]", op.ChamferSize);
            }
            else
            {
                CamOperation parent = FindOperationById(parentOpId);
                string pTitle = (parent != null) ? parent.DisplayTitle() : ("#" + parentOpId);
                op.Name = string.Format(CultureInfo.InvariantCulture, "Фаска 45° C={0:0.##} [{1}]", op.ChamferSize, pTitle);
            }
            AddOperation(op);
            SyncAssociativeOperations();
            return op;
        }

        public CamOperation CreateRestMachiningOp(int sourceOpId, double newToolD)
        {
            CamOperation src = FindOperationById(sourceOpId);
            if (src == null) return null;
            if (src.Kind != CamOpKind.RectPocket && src.Kind != CamOpKind.Boss && src.Kind != CamOpKind.Slot && src.Kind != CamOpKind.Contour)
                return null;
            CamOperation op = src.Clone();
            op.Id = 0;
            op.RestMachining = true;
            op.PocketStrategy = 0;
            op.ContourPocketFill = false;
            op.VCarveEnabled = false;
            op.RestSourceOpId = sourceOpId;
            op.PrevToolD = src.ToolD;
            op.ToolD = Math.Max(0.5, newToolD);
            op.ToolNumber = 0;
            op.Name = string.Format(CultureInfo.InvariantCulture, "Доработка {0} (Ø{1:0.##})", src.DisplayTitle(), op.ToolD);
            AddOperation(op);
            return op;
        }

        public static int MirrorAnchor(int anchor, bool mirrorX, bool mirrorY)
        {
            if (anchor < 0 || anchor > 8) anchor = 4;
            int col = anchor % 3;
            int row = anchor / 3;
            if (mirrorX) col = 2 - col;
            if (mirrorY) row = 2 - row;
            return row * 3 + col;
        }

        public static void MirrorOperationGeometryInPlace(CamOperation op, WorkpieceSpec wp, bool mirrorX, bool mirrorY)
        {
            if (op == null || (!mirrorX && !mirrorY)) return;
            WorkpieceSpec w = wp ?? new WorkpieceSpec();
            double x0, y0, x1, y1;
            w.GetLocalStockBounds(out x0, out y0, out x1, out y1);
            double wcx = (x0 + x1) * 0.5 - w.BaseX;
            double wcy = (y0 + y1) * 0.5 - w.BaseY;

            if (mirrorX) op.OffsetX = Math.Round(2.0 * wcx - op.OffsetX, 3);
            if (mirrorY) op.OffsetY = Math.Round(2.0 * wcy - op.OffsetY, 3);
            op.FeatureAnchor = MirrorAnchor(op.FeatureAnchor, mirrorX, mirrorY);

            if (op.Kind == CamOpKind.Slot || (op.Kind == CamOpKind.Boss && op.BossShape == 2) ||
                (op.Kind == CamOpKind.Chamfer45 && (op.ChamferGeom == 7 || op.ChamferGeom == 8)))
            {
                if (mirrorX && !mirrorY) op.SlotAngleDeg = Math.Round(180.0 - op.SlotAngleDeg, 3);
                else if (!mirrorX && mirrorY) op.SlotAngleDeg = Math.Round(-op.SlotAngleDeg, 3);
                else if (mirrorX && mirrorY) op.SlotAngleDeg = Math.Round(op.SlotAngleDeg + 180.0, 3);
            }
            if (op.Kind == CamOpKind.HoleGrid && op.FeatureAnchor == 4)
            {
                if (mirrorX) op.StepX = -op.StepX;
                if (mirrorY) op.StepY = -op.StepY;
            }
            if (op.Kind == CamOpKind.Chamfer45 && op.ChamferGeom == 4)
            {
                if (mirrorX)
                {
                    if (op.ChamferEdgeDir == 2) op.ChamferEdgeDir = 3;
                    else if (op.ChamferEdgeDir == 3) op.ChamferEdgeDir = 2;
                }
                if (mirrorY)
                {
                    if (op.ChamferEdgeDir == 0) op.ChamferEdgeDir = 1;
                    else if (op.ChamferEdgeDir == 1) op.ChamferEdgeDir = 0;
                }
            }
            if (op.Kind == CamOpKind.HoleCircle)
            {
                if (mirrorX && !mirrorY) op.StartAngleDeg = Math.Round(180.0 - op.StartAngleDeg, 3);
                else if (!mirrorX && mirrorY) op.StartAngleDeg = Math.Round(-op.StartAngleDeg, 3);
                else if (mirrorX && mirrorY) op.StartAngleDeg = Math.Round(op.StartAngleDeg + 180.0, 3);
                if (mirrorX ^ mirrorY) op.StepAngleDeg = Math.Round(-op.StepAngleDeg, 3);
            }
            if (op.Kind == CamOpKind.TextEngrave)
            {
                if (mirrorX ^ mirrorY) op.TextMirrorX = !op.TextMirrorX;
                if (mirrorX && !mirrorY) op.TextAngleDeg = Math.Round(-op.TextAngleDeg, 3);
                else if (!mirrorX && mirrorY) op.TextAngleDeg = Math.Round(180.0 - op.TextAngleDeg, 3);
                else if (mirrorX && mirrorY) op.TextAngleDeg = Math.Round(op.TextAngleDeg + 180.0, 3);
            }
            if ((op.Kind == CamOpKind.Contour || (op.Kind == CamOpKind.Chamfer45 && op.ChamferGeom == 5)) &&
                op.Contour != null && op.Contour.Vertices != null && op.Contour.Vertices.Count > 0)
            {
                bool flipBulge = (mirrorX ^ mirrorY);
                for (int i = 0; i < op.Contour.Vertices.Count; i++)
                {
                    ContourVertex v = op.Contour.Vertices[i];
                    if (mirrorX) v.X = -v.X;
                    if (mirrorY) v.Y = -v.Y;
                    if (flipBulge) v.Bulge = -v.Bulge;
                }
            }
        }

        public CamOperation DuplicateOperationWithChamfers(int opIndex)
        {
            if (opIndex < 0 || opIndex >= Operations.Count) return null;
            CamOperation src = Operations[opIndex];
            CamOperation copy = src.Clone();
            copy.Id = AllocateOpId();
            copy.Name = src.DisplayTitle() + " (копия)";
            int insertIdx = opIndex + 1;
            Operations.Insert(insertIdx, copy);

            // Also clone any associative chamfers attached to src
            List<CamOperation> childChamfers = new List<CamOperation>();
            for (int i = 0; i < Operations.Count; i++)
            {
                CamOperation ch = Operations[i];
                if (ch != null && ch.Kind == CamOpKind.Chamfer45 && ch.ParentOpId == src.Id)
                    childChamfers.Add(ch);
            }
            for (int i = 0; i < childChamfers.Count; i++)
            {
                CamOperation chCopy = childChamfers[i].Clone();
                chCopy.Id = AllocateOpId();
                chCopy.ParentOpId = copy.Id;
                chCopy.Name = string.Format(CultureInfo.InvariantCulture, "Фаска 45° C={0:0.##} [{1}]", chCopy.ChamferSize, copy.DisplayTitle());
                Operations.Insert(++insertIdx, chCopy);
            }
            SyncAssociativeOperations();
            return copy;
        }

        public CamOperation MirrorOperation(int opIndex, bool mirrorX, bool mirrorY)
        {
            if (opIndex < 0 || opIndex >= Operations.Count) return null;
            if (!mirrorX && !mirrorY) return null;
            CamOperation src = Operations[opIndex];
            CamOperation copy = src.Clone();
            copy.Id = AllocateOpId();
            if (copy.Kind == CamOpKind.Chamfer45 && copy.ParentOpId >= 0)
                copy.ParentOpId = -1; // Detach mirrored chamfer copy from original parent so SyncAssociativeOperations doesn't revert it
            string tag = (mirrorX && mirrorY) ? "Зерк.XY" : (mirrorX ? "Зерк.X" : "Зерк.Y");
            copy.Name = src.DisplayTitle() + " (" + tag + ")";
            MirrorOperationGeometryInPlace(copy, Workpiece, mirrorX, mirrorY);

            int insertIdx = opIndex + 1;
            Operations.Insert(insertIdx, copy);

            // Also mirror/duplicate attached associative chamfers
            List<CamOperation> childChamfers = new List<CamOperation>();
            for (int i = 0; i < Operations.Count; i++)
            {
                CamOperation ch = Operations[i];
                if (ch != null && ch.Kind == CamOpKind.Chamfer45 && ch.ParentOpId == src.Id)
                    childChamfers.Add(ch);
            }
            for (int i = 0; i < childChamfers.Count; i++)
            {
                CamOperation chCopy = childChamfers[i].Clone();
                chCopy.Id = AllocateOpId();
                chCopy.ParentOpId = copy.Id;
                chCopy.Name = string.Format(CultureInfo.InvariantCulture, "Фаска 45° C={0:0.##} [{1}]", chCopy.ChamferSize, copy.DisplayTitle());
                Operations.Insert(++insertIdx, chCopy);
            }
            SyncAssociativeOperations();
            return copy;
        }

        private static int GetTechStageOrder(CamOperation op)
        {
            if (op == null) return 99;
            if (op.Kind == CamOpKind.FaceMill) return 0;
            if (op.Kind == CamOpKind.Chamfer45) return 4;
            if (op.Kind == CamOpKind.TextEngrave) return 3;
            if (op.RestMachining) return 2;
            return 1;
        }

        public void GroupOperationsByTool()
        {
            if (Operations == null || Operations.Count <= 1) return;
            // Group by (SetupSide, TechStage) first, then within each bucket cluster identical tools consecutively
            List<CamOperation> sorted = new List<CamOperation>(Operations.Count);
            int[] sides = new int[] { 0, 1 };
            for (int si = 0; si < sides.Length; si++)
            {
                int side = sides[si];
                for (int stage = 0; stage <= 4; stage++)
                {
                    // O(n) grouping by tool key while preserving first-seen cluster order.
                    Dictionary<string, List<CamOperation>> clusterMap = new Dictionary<string, List<CamOperation>>(StringComparer.Ordinal);
                    List<List<CamOperation>> clusters = new List<List<CamOperation>>();
                    for (int i = 0; i < Operations.Count; i++)
                    {
                        CamOperation op = Operations[i];
                        if (op == null) continue;
                        int opSide = (op.SetupSide == 1) ? 1 : 0;
                        if (opSide != side) continue;
                        if (GetTechStageOrder(op) != stage) continue;

                        ToolCategory cat = op.EffectiveToolCategory();
                        double dRound = Math.Round(Math.Max(0.1, op.ToolD), 2);
                        string key = op.ToolNumber.ToString(CultureInfo.InvariantCulture) + "|" + ((int)cat).ToString(CultureInfo.InvariantCulture) + "|" + dRound.ToString("0.00", CultureInfo.InvariantCulture);
                        List<CamOperation> cl;
                        if (!clusterMap.TryGetValue(key, out cl))
                        {
                            cl = new List<CamOperation>();
                            clusterMap[key] = cl;
                            clusters.Add(cl);
                        }
                        cl.Add(op);
                    }
                    for (int ci = 0; ci < clusters.Count; ci++)
                        sorted.AddRange(clusters[ci]);
                }
            }
            if (sorted.Count == Operations.Count)
            {
                Operations.Clear();
                Operations.AddRange(sorted);
            }
        }

        public void ToWorkpieceLocal(double gx, double gy, out double lx, out double ly)
        {
            double dx = gx - Workpiece.BaseX;
            double dy = gy - Workpiece.BaseY;
            if (Workpiece.ApplyRotation && Math.Abs(Workpiece.AngleDeg) > 1e-4)
            {
                double rad = -Workpiece.AngleDeg * Math.PI / 180.0;
                double c = Math.Cos(rad);
                double s = Math.Sin(rad);
                lx = dx * c - dy * s;
                ly = dx * s + dy * c;
            }
            else
            {
                lx = dx;
                ly = dy;
            }
        }

        public void TransferFeatureToWorkpiece(MeasuredFeature f)
        {
            if (f == null || !f.Valid) return;

            if (f.Kind == 2)
            {
                // Плоскость Z: updates ONLY ZTop (never overwrites WidthX/LengthY)
                Workpiece.ZTop = f.ZTop;
                return;
            }

            if (f.Kind == 1)
            {
                Workpiece.Shape = 0;
                if (f.WidthX > 0.05) Workpiece.WidthX = f.WidthX;
                if (f.WidthY > 0.05) Workpiece.LengthY = f.WidthY;
                Workpiece.ZTop = f.ZTop;
                if (Workpiece.OriginMode == 0)
                {
                    Workpiece.BaseX = f.CenterX;
                    Workpiece.BaseY = f.CenterY;
                }
                else
                {
                    if (f.Corners != null && f.Corners.Count == 4)
                    {
                        Workpiece.BaseX = f.Corners[0].X;
                        Workpiece.BaseY = f.Corners[0].Y;
                    }
                    else
                    {
                        Workpiece.BaseX = f.MinX;
                        Workpiece.BaseY = f.MinY;
                    }
                }
                Workpiece.AngleDeg = f.AngleDeg;
                Workpiece.ApplyRotation = (Math.Abs(f.AngleDeg) > 0.05);
                return;
            }

            if (f.Kind == 0)
            {
                Workpiece.Shape = 1;
                double d = (f.Diameter > 0.05) ? f.Diameter : f.WidthX;
                if (d > 0.05)
                {
                    Workpiece.WidthX = d;
                    Workpiece.LengthY = d;
                }
                Workpiece.BaseX = f.CenterX;
                Workpiece.BaseY = f.CenterY;
                Workpiece.ZTop = f.ZTop;
            }
        }

        public CamOperation AddOrUpdateOperationFromKmm(MeasuredFeature f, List<ScanPoint> allScanPoints)
        {
            if (f == null || !f.Valid) return null;
            if (f.Kind == 2)
            {
                Workpiece.ZTop = f.ZTop;
                return null;
            }

            CamOperation existing = null;
            for (int i = 0; i < Operations.Count; i++)
            {
                if (Operations[i].SourceFeatureId == f.Id)
                {
                    existing = Operations[i];
                    break;
                }
            }

            double lx, ly;
            ToWorkpieceLocal(f.CenterX, f.CenterY, out lx, out ly);

            if (f.Kind == 0)
            {
                double d = (f.Diameter > 0.05) ? f.Diameter : Math.Max(1.0, f.WidthX);
                if (f.IsInternal)
                {
                    CamOperation op = existing ?? CamOperation.CreateDefault(CamOpKind.HoleSingle);
                    op.Kind = CamOpKind.HoleSingle;
                    op.HoleMode = 0;
                    op.HoleD = d;
                    op.OffsetX = lx;
                    op.OffsetY = ly;
                    op.SourceFeatureId = f.Id;
                    if (string.IsNullOrEmpty(op.Name))
                        op.Name = "КИМ #" + f.Id + " Отв. Ø" + d.ToString("0.#", CultureInfo.InvariantCulture);
                    if (existing == null) AddOperation(op);
                    return op;
                }
                else
                {
                    CamOperation op = existing ?? CamOperation.CreateDefault(CamOpKind.Chamfer45);
                    op.Kind = CamOpKind.Chamfer45;
                    op.ChamferGeom = 3; // boss outer
                    op.WidthX = d;
                    op.OffsetX = lx;
                    op.OffsetY = ly;
                    op.SourceFeatureId = f.Id;
                    if (string.IsNullOrEmpty(op.Name))
                        op.Name = "КИМ #" + f.Id + " Фаска Ø" + d.ToString("0.#", CultureInfo.InvariantCulture);
                    if (existing == null) AddOperation(op);
                    return op;
                }
            }
            else if (f.Kind == 1)
            {
                double wx = (f.WidthX > 0.05) ? f.WidthX : 40.0;
                double wy = (f.WidthY > 0.05) ? f.WidthY : 30.0;
                if (f.IsInternal)
                {
                    CamOperation op = existing ?? CamOperation.CreateDefault(CamOpKind.RectPocket);
                    op.Kind = CamOpKind.RectPocket;
                    op.OriginMode = 0;
                    op.WidthX = wx;
                    op.WidthY = wy;
                    op.OffsetX = lx;
                    op.OffsetY = ly;
                    op.SourceFeatureId = f.Id;
                    if (string.IsNullOrEmpty(op.Name))
                        op.Name = "КИМ #" + f.Id + " Карман";
                    if (existing == null) AddOperation(op);
                    return op;
                }
                else
                {
                    CamOperation op = existing ?? CamOperation.CreateDefault(CamOpKind.FaceMill);
                    op.Kind = CamOpKind.FaceMill;
                    op.OriginMode = 0;
                    op.WidthX = wx;
                    op.WidthY = wy;
                    op.OffsetX = lx;
                    op.OffsetY = ly;
                    op.SourceFeatureId = f.Id;
                    if (string.IsNullOrEmpty(op.Name))
                        op.Name = "КИМ #" + f.Id + " Торцовка";
                    if (existing == null) AddOperation(op);
                    return op;
                }
            }
            else if (f.Kind == 3)
            {
                CamOperation op = existing ?? CamOperation.CreateDefault(CamOpKind.Contour);
                op.Kind = CamOpKind.Contour;
                op.OffsetX = 0.0;
                op.OffsetY = 0.0;
                op.CutSide = f.IsInternal ? 1 : 0;
                op.SourceFeatureId = f.Id;
                op.Contour = new ContourPath();
                op.Contour.Name = "КИМ Контур #" + f.Id;
                op.Contour.Closed = true;
                if (allScanPoints != null)
                {
                    for (int i = 0; i < allScanPoints.Count; i++)
                    {
                        ScanPoint sp = allScanPoints[i];
                        if (sp.FeatureId == f.Id && sp.DirTag != "Z-")
                        {
                            double plx, ply;
                            ToWorkpieceLocal(sp.X, sp.Y, out plx, out ply);
                            op.Contour.Vertices.Add(new ContourVertex(plx, ply, 0.0));
                        }
                    }
                }
                op.Contour.StripDuplicateVertices(1e-4);
                if (string.IsNullOrEmpty(op.Name))
                    op.Name = "КИМ #" + f.Id + " Контур";
                if (existing == null) AddOperation(op);
                return op;
            }
            return null;
        }
    }

    public class ToolProgramChunk
    {
        public int Index;
        public int ToolNumber;
        public ToolCategory ToolCat;
        public double ToolD;
        public string ToolLabel = "";
        public string SuggestedFileName = "";
        public List<string> OpTitles = new List<string>();
        public string GCode = "";
        public double EstMinutes = 0.0;
    }

    public class CamGenResult
    {
        public string GCode = "";
        public List<ToolpathSeg> PreviewSegs = new List<ToolpathSeg>();
        public List<ToolpathSeg> LocalPreviewSegs = new List<ToolpathSeg>();
        public Bitmap RestBitmap = null;
        public double RestWorldX0 = 0.0;
        public double RestWorldY0 = 0.0;
        public double RestWorldX1 = 0.0;
        public double RestWorldY1 = 0.0;
        public double CoveragePct = -1.0;
        public double RestPct = -1.0;
        public int ArcMismatchCount = 0;
        public string LastArcMismatch = "";
        public double MaxCutDepth = 0.0;
        public bool DepthWarning = false;
        public double PathMinX = 0.0, PathMaxX = 0.0, PathMinY = 0.0, PathMaxY = 0.0, PathMinZ = 0.0, PathMaxZ = 0.0;
        public bool MachineLimitWarning = false;
        public string MachineLimitText = "";
        public bool ChamferTooLarge = false;
        public string ChamferCalcText = "";
        public string StatusText = "Готово";
        public double CutLengthMm = 0.0;
        public int EstSeconds = 0;
        public string EstTimeText = "0с";
        public int LineCount = 0;
        public double SizeKb = 0.0;
        public int ToolChanges = 0;
        public bool HasError = false;
        public string ErrorSummary = "";
        public int EnabledOpCount = 0;
        public int StockKind = 0;
        public double StockX0 = 0.0, StockY0 = 0.0, StockX1 = 0.0, StockY1 = 0.0;
        public double StockCx = 0.0, StockCy = 0.0, StockR = 0.0;
        public double CutToolD = 0.0;
        public bool AnyZeroRpm = false;
        public List<ToolProgramChunk> ToolPrograms = new List<ToolProgramChunk>();
    }

    public static class CamProjectGenerator
    {
        private class GenContext
        {
            public WorkpieceSpec Wp;
            public List<MeasuredFeature> Features;
            public List<ScanPoint> ScanPoints;
            public StringBuilder Sb = new StringBuilder();
            public List<ToolpathSeg> PreviewSegs = new List<ToolpathSeg>();
            public List<ToolpathSeg> LocalPreviewSegs = new List<ToolpathSeg>();
            public bool RotActive;
            public double RotCx, RotCy, RotDeg, RotRad, RotCos, RotSin;
            public double TrackZ;
            public double CurX, CurY;
            public int ArcMismatchCount;
            public string LastArcMismatch = "";
            public double MaxCutDepth;
            public bool ChamferTooLarge;
            public string ChamferCalcText = "";
            public string StatusText = "Готово";
            public int StockKind;
            public double StockX0, StockY0, StockX1, StockY1;
            public double StockCx, StockCy, StockR;
            public double CutToolD;
            public bool EnableRestMap;
            public double EstMinutes;
            public double CutLengthMm;
        }

        public static string FmtM(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) v = 0.0;
            if (Math.Abs(v) < 5e-4) v = 0.0;
            return v.ToString("0.###", CultureInfo.InvariantCulture);
        }

        public static string FormatTime(int sec)
        {
            if (sec < 0) sec = 0;
            if (sec >= 3600)
            {
                int h = sec / 3600;
                int m = (sec % 3600) / 60;
                int s = sec % 60;
                return h + "ч" + m.ToString("00") + "м" + s.ToString("00") + "с";
            }
            if (sec >= 60)
                return (sec / 60) + "м" + (sec % 60).ToString("00") + "с";
            return sec + "с";
        }

        private static string ToAsciiSafe(string text)
        {
            string s = MainForm.TransliterateCyrillicToAscii(text ?? "");
            if (s.IndexOf('(') >= 0) s = s.Replace('(', '[');
            if (s.IndexOf(')') >= 0) s = s.Replace(')', ']');
            if (s.IndexOf('%') >= 0) s = s.Replace('%', ' ');
            // Security invariant: strip CR/LF and ASCII control chars so untrusted text
            // (e.g. op.Name / op.EngraveText from .ncproj) cannot break out of G-code comments
            // and inject executable machine commands on a new line.
            StringBuilder clean = null;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c < 32 || c == 127)
                {
                    if (clean == null) clean = new StringBuilder(s, 0, i, s.Length);
                    clean.Append(' ');
                }
                else if (clean != null)
                {
                    clean.Append(c);
                }
            }
            return (clean != null) ? clean.ToString() : s;
        }

        private static void AppendLineSafe(StringBuilder sb, string line)
        {
            sb.AppendLine(ToAsciiSafe(line));
        }

        public static void RotateXY(double x, double y, double cx, double cy, double cosA, double sinA, bool active, out double rx, out double ry)
        {
            if (!active)
            {
                rx = x; ry = y;
                return;
            }
            double dx = x - cx;
            double dy = y - cy;
            rx = cx + dx * cosA - dy * sinA;
            ry = cy + dx * sinA + dy * cosA;
        }

        private static void RotateXY(GenContext ctx, double x, double y, out double rx, out double ry)
        {
            RotateXY(x, y, ctx.RotCx, ctx.RotCy, ctx.RotCos, ctx.RotSin, ctx.RotActive, out rx, out ry);
        }

        private static void InverseRotateXY(GenContext ctx, double gx, double gy, out double lx, out double ly)
        {
            if (!ctx.RotActive)
            {
                lx = gx; ly = gy;
                return;
            }
            double dx = gx - ctx.RotCx;
            double dy = gy - ctx.RotCy;
            lx = ctx.RotCx + dx * ctx.RotCos + dy * ctx.RotSin;
            ly = ctx.RotCy - dx * ctx.RotSin + dy * ctx.RotCos;
        }

        public static CamGenResult GenerateSingle(WorkpieceSpec wp, CamOperation op, List<MeasuredFeature> features, List<ScanPoint> points)
        {
            PartProject tmp = new PartProject();
            tmp.Workpiece = (wp != null) ? wp.Clone() : new WorkpieceSpec();
            if (op != null)
            {
                CamOperation copy = op.Clone();
                copy.Enabled = true;
                tmp.Operations.Add(copy);
            }
            return Generate(tmp, features, points, 0);
        }

        public static CamGenResult Generate(PartProject proj, List<MeasuredFeature> features, List<ScanPoint> points)
        {
            return Generate(proj, features, points, -1);
        }

        public static CamGenResult Generate(PartProject proj, List<MeasuredFeature> features, List<ScanPoint> points, int singleOpIndex)
        {
            return GenerateInternal(proj, features, points, singleOpIndex, true);
        }

        private static CamGenResult GenerateInternal(PartProject proj, List<MeasuredFeature> features, List<ScanPoint> points, int singleOpIndex, bool buildToolChunks)
        {
            CamGenResult res = new CamGenResult();
            if (proj != null)
                proj.SyncAssociativeOperations();
            WorkpieceSpec wp = (proj != null && proj.Workpiece != null) ? proj.Workpiece : new WorkpieceSpec();

            List<CamOperation> activeOps = new List<CamOperation>();
            if (proj != null && proj.Operations != null)
            {
                if (singleOpIndex >= 0 && singleOpIndex < proj.Operations.Count)
                {
                    if (proj.Operations[singleOpIndex] != null)
                        activeOps.Add(proj.Operations[singleOpIndex]);
                }
                else
                {
                    for (int i = 0; i < proj.Operations.Count; i++)
                    {
                        CamOperation o = proj.Operations[i];
                        if (o != null && o.Enabled)
                        {
                            if (proj.ActiveSetupSide >= 0 && (o.SetupSide == 1 ? 1 : 0) != proj.ActiveSetupSide)
                                continue;
                            activeOps.Add(o);
                        }
                    }
                }
            }
            res.EnabledOpCount = activeOps.Count;

            GenContext ctx = new GenContext();
            ctx.Wp = wp;
            ctx.Features = features ?? new List<MeasuredFeature>();
            ctx.ScanPoints = points ?? new List<ScanPoint>();

            double partAngleDeg = wp.AngleDeg;
            ctx.RotActive = (wp.ApplyRotation && Math.Abs(partAngleDeg) > 1e-4);
            ctx.RotCx = wp.BaseX;
            ctx.RotCy = wp.BaseY;
            ctx.RotDeg = partAngleDeg;
            ctx.RotRad = partAngleDeg * Math.PI / 180.0;
            ctx.RotCos = Math.Cos(ctx.RotRad);
            ctx.RotSin = Math.Sin(ctx.RotRad);

            double zTop = wp.ZTop;
            double partThick = Math.Max(0.1, wp.Thickness);

            // Header (NcStudio 5.5.60 strict dialect: G90 G17, NO %, NO G40/G49/G80/G81/G83, NO parentheses)
            AppendLineSafe(ctx.Sb, "' NcStudio 5.5.60 Conversational CAM v2.1");
            if (ctx.RotActive)
                AppendLineSafe(ctx.Sb, "' PART ROTATION = " + FmtM(partAngleDeg) + " DEG AROUND [" + FmtM(wp.BaseX) + ", " + FmtM(wp.BaseY) + "]");
            ctx.Sb.AppendLine("G90 G17");

            if (activeOps.Count == 0)
            {
                AppendLineSafe(ctx.Sb, "' NO ENABLED OPERATIONS");
                ctx.Sb.AppendLine("M30");
                res.GCode = ctx.Sb.ToString();
                res.StatusText = "Нет активных операций";
                FinalizeStats(res, ctx, partThick);
                return res;
            }

            double topClearRef = Math.Max(zTop, zTop + Math.Max(0.0, wp.StockTopZ));
            double firstSafeRel = Math.Max(1.0, activeOps[0].SafeZ);
            double firstSafeZ = topClearRef + firstSafeRel;
            bool spindleRunning = false;
            int currentRpm = 0;
            ToolCategory prevCat = activeOps[0].EffectiveToolCategory();
            double prevToolD = activeOps[0].ToolD;
            int prevToolNum = activeOps[0].ToolNumber;
            double prevTipD = activeOps[0].ChamferTipD;
            bool hasPrevTool = false;

            ctx.CurX = wp.BaseX;
            ctx.CurY = wp.BaseY;
            ctx.TrackZ = firstSafeZ;

            for (int oi = 0; oi < activeOps.Count; oi++)
            {
                CamOperation origOp = activeOps[oi];
                CamOperation op = origOp;
                if (origOp.SetupSide == 1)
                {
                    op = origOp.Clone();
                    bool mirrorX = (wp.FlipAxis == 1);
                    bool mirrorY = (wp.FlipAxis == 0);
                    PartProject.MirrorOperationGeometryInPlace(op, wp, mirrorX, mirrorY);
                    AppendLineSafe(ctx.Sb, "' SETUP 2 (SIDE B) FLIP=" + (wp.FlipAxis == 1 ? "Y-AXIS(X->-X)" : "X-AXIS(Y->-Y)"));
                }
                ToolCategory curCat = op.EffectiveToolCategory();
                double curToolD = Math.Max(0.1, op.ToolD);
                double safeRel = Math.Max(1.0, op.SafeZ);
                double appRel = Math.Max(0.5, op.ApproachZ);
                if (appRel > safeRel) appRel = safeRel;
                double opStartZ = Math.Max(0.0, op.StartZ);
                double opZTop = zTop - opStartZ;
                double safeZ = topClearRef + safeRel;
                double appZ = Math.Min(safeZ, opZTop + appRel);
                double feedXY = Math.Max(10.0, op.FeedXY);
                double feedZ = Math.Max(10.0, op.FeedZ);
                double feedEntry = Math.Max(10.0, op.FeedEntry);
                double leadSize = Math.Max(0.2, op.LeadSize);
                double rampDeg = Math.Max(0.5, Math.Min(45.0, op.RampDeg));
                double overlap = Math.Max(0.0, op.Overlap);
                int rpm = op.SpindleRpm;
                if (rpm <= 0) res.AnyZeroRpm = true;

                if (!hasPrevTool)
                {
                    if (rpm > 0)
                    {
                        ctx.Sb.AppendLine("M3 S" + rpm.ToString(CultureInfo.InvariantCulture));
                        ctx.Sb.AppendLine("G04 P2500");
                        ctx.EstMinutes += 2.5 / 60.0;
                        spindleRunning = true;
                        currentRpm = rpm;
                    }
                    else
                    {
                        AppendLineSafe(ctx.Sb, "' WARNING: S=0 [SPINDLE OFF]");
                    }
                    ctx.Sb.AppendLine("G00 Z" + FmtM(safeZ));
                    ctx.TrackZ = safeZ;
                    hasPrevTool = true;
                    prevCat = curCat;
                    prevToolD = curToolD;
                    prevToolNum = op.ToolNumber;
                    prevTipD = op.ChamferTipD;
                }
                else
                {
                    bool toolChanged = (curCat != prevCat) || (Math.Abs(curToolD - prevToolD) > 0.01) ||
                                       (op.ToolNumber != prevToolNum) ||
                                       (curCat == ToolCategory.ChamferMill90 && Math.Abs(op.ChamferTipD - prevTipD) > 0.01);
                    if (toolChanged)
                    {
                        res.ToolChanges++;
                        EmitRapidZ(ctx, safeZ);
                        if (op.PauseOnToolChange)
                        {
                            if (spindleRunning)
                            {
                                ctx.Sb.AppendLine("M5");
                                spindleRunning = false;
                                currentRpm = 0;
                            }
                            string catStr = CamOperation.ToolCategoryLabel(curCat);
                            string dStr = FmtM(curToolD);
                            AppendLineSafe(ctx.Sb, "' TOOL CHANGE: " + catStr + " D=" + dStr + "mm");
                            AppendLineSafe(ctx.Sb, "M801 \"|I|CHANGE TOOL D=" + dStr + "mm\"");
                            ctx.Sb.AppendLine("M00");
                            if (rpm > 0)
                            {
                                ctx.Sb.AppendLine("M3 S" + rpm.ToString(CultureInfo.InvariantCulture));
                                ctx.Sb.AppendLine("G04 P2500");
                                ctx.EstMinutes += 2.5 / 60.0;
                                spindleRunning = true;
                                currentRpm = rpm;
                            }
                            else
                            {
                                AppendLineSafe(ctx.Sb, "' WARNING: S=0 [SPINDLE OFF]");
                            }
                            ctx.Sb.AppendLine("G00 Z" + FmtM(safeZ));
                            ctx.TrackZ = safeZ;
                        }
                        else if (rpm > 0 && (!spindleRunning || rpm != currentRpm))
                        {
                            ctx.Sb.AppendLine("M3 S" + rpm.ToString(CultureInfo.InvariantCulture));
                            ctx.Sb.AppendLine(spindleRunning ? "G04 P1500" : "G04 P2500");
                            ctx.EstMinutes += (spindleRunning ? 1.5 : 2.5) / 60.0;
                            spindleRunning = true;
                            currentRpm = rpm;
                        }
                        else if (rpm <= 0 && spindleRunning)
                        {
                            ctx.Sb.AppendLine("M5");
                            spindleRunning = false;
                            currentRpm = 0;
                            AppendLineSafe(ctx.Sb, "' WARNING: S=0 [SPINDLE OFF]");
                        }
                        prevCat = curCat;
                        prevToolD = curToolD;
                        prevToolNum = op.ToolNumber;
                        prevTipD = op.ChamferTipD;
                    }
                    else
                    {
                        if (rpm > 0 && (!spindleRunning || rpm != currentRpm))
                        {
                            ctx.Sb.AppendLine("M3 S" + rpm.ToString(CultureInfo.InvariantCulture));
                            ctx.Sb.AppendLine(spindleRunning ? "G04 P1500" : "G04 P2500");
                            ctx.EstMinutes += (spindleRunning ? 1.5 : 2.5) / 60.0;
                            spindleRunning = true;
                            currentRpm = rpm;
                        }
                        else if (rpm <= 0 && spindleRunning)
                        {
                            ctx.Sb.AppendLine("M5");
                            spindleRunning = false;
                            currentRpm = 0;
                            AppendLineSafe(ctx.Sb, "' WARNING: S=0 [SPINDLE OFF]");
                        }
                    }
                }

                if (activeOps.Count > 1)
                    AppendLineSafe(ctx.Sb, "' === OP " + (oi + 1) + ": " + op.DisplayTitle() + " ===");

                int segBefore = ctx.PreviewSegs.Count;
                int localSegBefore = ctx.LocalPreviewSegs.Count;

                if (op.Kind == CamOpKind.Chamfer45)
                {
                    GenerateChamfer(ctx, op, wp.BaseX, wp.BaseY, opZTop, feedXY, feedZ, feedEntry, leadSize, Math.Min(30.0, rampDeg), overlap, safeZ, appZ);
                }
                else if (op.Kind == CamOpKind.FaceMill)
                {
                    ctx.EnableRestMap = (activeOps.Count == 1);
                    double fmZTop = (wp.StockTopZ > 0.01 && opStartZ < 1e-6) ? (zTop + wp.StockTopZ) : opZTop;
                    double fmSafeZ = Math.Max(safeZ, fmZTop + safeRel);
                    double fmAppZ = Math.Min(fmSafeZ, fmZTop + appRel);
                    GenerateFaceMill(ctx, op, wp.BaseX, wp.BaseY, fmZTop, feedXY, feedZ, feedEntry, rampDeg, fmSafeZ, fmAppZ);
                }
                else if (op.Kind == CamOpKind.RectPocket)
                {
                    ctx.EnableRestMap = (activeOps.Count == 1);
                    GenerateRectPocket(ctx, op, wp.BaseX, wp.BaseY, opZTop, feedXY, feedZ, feedEntry, rampDeg, safeZ, appZ);
                }
                else if (op.Kind == CamOpKind.HoleSingle || op.Kind == CamOpKind.HoleGrid || op.Kind == CamOpKind.HoleCircle)
                {
                    ctx.EnableRestMap = (activeOps.Count == 1 && op.Kind == CamOpKind.HoleSingle && op.HoleMode == 0);
                    GenerateHoles(ctx, op, wp.BaseX, wp.BaseY, opZTop, feedXY, feedZ, feedEntry, safeZ, appZ);
                }
                else if (op.Kind == CamOpKind.Slot)
                {
                    GenerateSlot(ctx, op, wp.BaseX, wp.BaseY, opZTop, feedXY, feedZ, feedEntry, rampDeg, safeZ, appZ);
                }
                else if (op.Kind == CamOpKind.Boss)
                {
                    GenerateBoss(ctx, op, wp.BaseX, wp.BaseY, opZTop, feedXY, feedZ, feedEntry, leadSize, rampDeg, safeZ, appZ);
                }
                else if (op.Kind == CamOpKind.Contour)
                {
                    GenerateContour(ctx, op, wp.BaseX, wp.BaseY, opZTop, feedXY, feedZ, feedEntry, leadSize, Math.Min(30.0, rampDeg), overlap, safeZ, appZ);
                }
                else if (op.Kind == CamOpKind.TextEngrave)
                {
                    GenerateTextEngrave(ctx, op, wp.BaseX, wp.BaseY, opZTop, feedXY, feedZ, safeZ, appZ);
                }

                if (oi < activeOps.Count - 1)
                    EmitRapidZ(ctx, safeZ);

                // Stamp OpId and accumulate distance & time for this operation using actual segment feeds
                for (int si = localSegBefore; si < ctx.LocalPreviewSegs.Count; si++)
                    ctx.LocalPreviewSegs[si].OpId = origOp.Id;
                for (int si = segBefore; si < ctx.PreviewSegs.Count; si++)
                {
                    ToolpathSeg sg = ctx.PreviewSegs[si];
                    sg.OpId = origOp.Id;
                    if (sg.Kind == 1 || sg.Kind == 3)
                    {
                        double minSegZ = Math.Min(sg.Z1, sg.Z2);
                        if (minSegZ < zTop)
                            ctx.MaxCutDepth = Math.Max(ctx.MaxCutDepth, zTop - minSegZ);
                    }
                    double dx = sg.X2 - sg.X1, dy = sg.Y2 - sg.Y1, dz = sg.Z2 - sg.Z1;
                    double len = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                    if (sg.Kind == 1)
                    {
                        double f = (sg.Feed > 1.0) ? sg.Feed : feedXY;
                        ctx.CutLengthMm += len;
                        ctx.EstMinutes += len / f;
                    }
                    else if (sg.Kind == 3)
                    {
                        double f = (sg.Feed > 1.0) ? sg.Feed : feedEntry;
                        ctx.CutLengthMm += len;
                        ctx.EstMinutes += len / f;
                    }
                    else if (sg.Kind == 0)
                    {
                        ctx.EstMinutes += len / 3000.0;
                    }
                }
            }

            double lastSafeZ = topClearRef + Math.Max(1.0, activeOps[activeOps.Count - 1].SafeZ);
            ctx.Sb.AppendLine("G00 Z" + FmtM(lastSafeZ));
            if (spindleRunning) ctx.Sb.AppendLine("M5");
            ctx.Sb.AppendLine("M30");

            res.GCode = ctx.Sb.ToString();
            if (proj != null && proj.EnableSurfaceAutoLevel && ctx.ScanPoints != null && ctx.ScanPoints.Count >= 3)
            {
                res.GCode = SurfaceAutoLeveler.ApplyZMapToGCode(res.GCode, ctx.ScanPoints, 5.0);
            }
            res.PreviewSegs = ctx.PreviewSegs;
            res.LocalPreviewSegs = ctx.LocalPreviewSegs;
            res.ArcMismatchCount = ctx.ArcMismatchCount;
            res.LastArcMismatch = ctx.LastArcMismatch;
            res.MaxCutDepth = ctx.MaxCutDepth;
            res.DepthWarning = (ctx.MaxCutDepth > partThick + 1e-4);

            // Compute toolpath envelope & check CNC machine travel limits
            double pMinX = 0, pMaxX = 0, pMinY = 0, pMaxY = 0, pMinZ = 0, pMaxZ = 0;
            bool hasSeg = false;
            for (int si = 0; si < ctx.PreviewSegs.Count; si++)
            {
                ToolpathSeg sg = ctx.PreviewSegs[si];
                if (!hasSeg)
                {
                    pMinX = Math.Min(sg.X1, sg.X2); pMaxX = Math.Max(sg.X1, sg.X2);
                    pMinY = Math.Min(sg.Y1, sg.Y2); pMaxY = Math.Max(sg.Y1, sg.Y2);
                    pMinZ = Math.Min(sg.Z1, sg.Z2); pMaxZ = Math.Max(sg.Z1, sg.Z2);
                    hasSeg = true;
                }
                else
                {
                    if (sg.X1 < pMinX) pMinX = sg.X1; if (sg.X1 > pMaxX) pMaxX = sg.X1;
                    if (sg.X2 < pMinX) pMinX = sg.X2; if (sg.X2 > pMaxX) pMaxX = sg.X2;
                    if (sg.Y1 < pMinY) pMinY = sg.Y1; if (sg.Y1 > pMaxY) pMaxY = sg.Y1;
                    if (sg.Y2 < pMinY) pMinY = sg.Y2; if (sg.Y2 > pMaxY) pMaxY = sg.Y2;
                    if (sg.Z1 < pMinZ) pMinZ = sg.Z1; if (sg.Z1 > pMaxZ) pMaxZ = sg.Z1;
                    if (sg.Z2 < pMinZ) pMinZ = sg.Z2; if (sg.Z2 > pMaxZ) pMaxZ = sg.Z2;
                }
            }
            res.PathMinX = pMinX; res.PathMaxX = pMaxX;
            res.PathMinY = pMinY; res.PathMaxY = pMaxY;
            res.PathMinZ = pMinZ; res.PathMaxZ = pMaxZ;
            if (wp.EnableMachineLimits)
            {
                double spanX = Math.Max(pMaxX - pMinX, wp.WidthX);
                double spanY = Math.Max(pMaxY - pMinY, wp.Shape == 1 ? wp.WidthX : wp.LengthY);
                double spanZ = Math.Max(pMaxZ - pMinZ, wp.Thickness);
                if (spanX > wp.MachineMaxX + 1e-4 || spanY > wp.MachineMaxY + 1e-4 || spanZ > wp.MachineMaxZ + 1e-4)
                {
                    res.MachineLimitWarning = true;
                    res.MachineLimitText = string.Format(CultureInfo.InvariantCulture,
                        "⚠ Габариты ({0:0.#}×{1:0.#}×{2:0.#}) > станок ({3:0.#}×{4:0.#}×{5:0.#})!",
                        spanX, spanY, spanZ, wp.MachineMaxX, wp.MachineMaxY, wp.MachineMaxZ);
                }
            }
            res.ChamferTooLarge = ctx.ChamferTooLarge;
            res.ChamferCalcText = ctx.ChamferCalcText;
            res.StockKind = ctx.StockKind;
            res.StockX0 = ctx.StockX0; res.StockY0 = ctx.StockY0;
            res.StockX1 = ctx.StockX1; res.StockY1 = ctx.StockY1;
            res.StockCx = ctx.StockCx; res.StockCy = ctx.StockCy; res.StockR = ctx.StockR;
            res.CutToolD = ctx.CutToolD;

            if (activeOps.Count > 1)
                res.StatusText = string.Format(CultureInfo.InvariantCulture, "Проект: {0} опер. | Смен инстр.: {1}", activeOps.Count, res.ToolChanges);
            else
                res.StatusText = ctx.StatusText;

            if (ctx.EnableRestMap && ctx.CutToolD > 0.1 && ctx.StockKind != 0)
            {
                double wx0, wy0, wx1, wy1, covPct, restPct;
                Bitmap bmp = ComputeRestCoverage(
                    ctx.LocalPreviewSegs, zTop, ctx.CutToolD,
                    ctx.StockKind, ctx.StockX0, ctx.StockY0, ctx.StockX1, ctx.StockY1,
                    ctx.StockCx, ctx.StockCy, ctx.StockR,
                    out wx0, out wy0, out wx1, out wy1, out covPct, out restPct);
                res.RestBitmap = bmp;
                res.RestWorldX0 = wx0; res.RestWorldY0 = wy0;
                res.RestWorldX1 = wx1; res.RestWorldY1 = wy1;
                res.CoveragePct = covPct;
                res.RestPct = restPct;
            }

            FinalizeStats(res, ctx, partThick);

            if (buildToolChunks && activeOps.Count > 0)
            {
                BuildToolPrograms(res, wp, activeOps, ctx.Features, ctx.ScanPoints, (proj != null && proj.EnableSurfaceAutoLevel));
            }
            return res;
        }

        private static void BuildToolPrograms(
            CamGenResult parentRes, WorkpieceSpec wp, List<CamOperation> activeOps,
            List<MeasuredFeature> features, List<ScanPoint> points, bool enableAutoLevel)
        {
            bool hasSideA = false, hasSideB = false;
            for (int i = 0; i < activeOps.Count; i++)
            {
                if (activeOps[i].SetupSide == 1) hasSideB = true;
                else hasSideA = true;
            }
            bool multiSide = hasSideA && hasSideB;

            // O(n) grouping by side+tool key while preserving first-seen program order.
            Dictionary<string, List<CamOperation>> groupMap = new Dictionary<string, List<CamOperation>>(StringComparer.Ordinal);
            List<List<CamOperation>> groups = new List<List<CamOperation>>();
            for (int i = 0; i < activeOps.Count; i++)
            {
                CamOperation op = activeOps[i];
                int side = (op.SetupSide == 1) ? 1 : 0;
                ToolCategory cat = op.EffectiveToolCategory();
                double dRound = Math.Round(Math.Max(0.1, op.ToolD), 2);
                string key = side.ToString(CultureInfo.InvariantCulture) + "|" + op.ToolNumber.ToString(CultureInfo.InvariantCulture) + "|" + ((int)cat).ToString(CultureInfo.InvariantCulture) + "|" + dRound.ToString("0.00", CultureInfo.InvariantCulture);
                List<CamOperation> g;
                if (!groupMap.TryGetValue(key, out g))
                {
                    g = new List<CamOperation>();
                    groupMap[key] = g;
                    groups.Add(g);
                }
                g.Add(op);
            }

            for (int gi = 0; gi < groups.Count; gi++)
            {
                List<CamOperation> g = groups[gi];
                CamOperation first = g[0];
                int side = (first.SetupSide == 1) ? 1 : 0;
                ToolCategory cat = first.EffectiveToolCategory();
                double toolD = Math.Round(Math.Max(0.1, first.ToolD), 2);
                string catLabel = CamOperation.ToolCategoryLabel(cat);
                string catFile = catLabel.Replace(' ', '_');
                string sidePrefix = multiSide ? (side == 1 ? "S2_" : "S1_") : "";
                string tPrefix = sidePrefix + ((first.ToolNumber > 0) ? ("T" + first.ToolNumber.ToString(CultureInfo.InvariantCulture) + "_") : "");
                string dFile = toolD.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', 'p');

                PartProject chunkProj = new PartProject();
                chunkProj.Workpiece = wp.Clone();
                chunkProj.EnableSurfaceAutoLevel = enableAutoLevel;
                List<string> opTitles = new List<string>();
                for (int oi = 0; oi < g.Count; oi++)
                {
                    CamOperation copy = g[oi].Clone();
                    copy.Enabled = true;
                    copy.PauseOnToolChange = false;
                    chunkProj.Operations.Add(copy);
                    opTitles.Add(copy.DisplayTitle());
                }

                CamGenResult chunkRes = GenerateInternal(chunkProj, features, points, -1, false);
                ToolProgramChunk chunk = new ToolProgramChunk();
                chunk.Index = gi + 1;
                chunk.ToolNumber = first.ToolNumber;
                chunk.ToolCat = cat;
                chunk.ToolD = toolD;
                chunk.ToolLabel = (first.ToolNumber > 0 ? ("T" + first.ToolNumber + " ") : "") + catLabel + " D" + toolD.ToString("0.##", CultureInfo.InvariantCulture);
                chunk.SuggestedFileName = string.Format(CultureInfo.InvariantCulture, "{0:00}_{1}{2}_D{3}.nc", gi + 1, tPrefix, catFile, dFile);
                chunk.OpTitles = opTitles;
                chunk.GCode = chunkRes.GCode;
                chunk.EstMinutes = chunkRes.EstSeconds / 60.0;
                parentRes.ToolPrograms.Add(chunk);
            }
        }

        private static void FinalizeStats(CamGenResult res, GenContext ctx, double partThick)
        {
            int lines = 0;
            string code = res.GCode ?? "";
            for (int i = 0; i < code.Length; i++)
                if (code[i] == '\n') lines++;
            res.LineCount = lines;
            res.SizeKb = code.Length / 1024.0;
            res.CutLengthMm = ctx.CutLengthMm;
            res.EstSeconds = (int)Math.Round(ctx.EstMinutes * 60.0);
            res.EstTimeText = FormatTime(res.EstSeconds);
            int errIdx = code.IndexOf("' ERROR:", StringComparison.Ordinal);
            if (errIdx >= 0)
            {
                res.HasError = true;
                int lineEnd = code.IndexOf('\n', errIdx);
                res.ErrorSummary = (lineEnd > errIdx) ? code.Substring(errIdx, lineEnd - errIdx).Trim() : code.Substring(errIdx).Trim();
            }
        }

        // === RASTER REST / COVERAGE ENGINE ===
        public static Bitmap ComputeRestCoverage(
            List<ToolpathSeg> localSegs, double zTop, double cutToolD,
            int stockKind, double stockX0, double stockY0, double stockX1, double stockY1,
            double stockCx, double stockCy, double stockR,
            out double restWorldX0, out double restWorldY0, out double restWorldX1, out double restWorldY1,
            out double coveragePct, out double restPct)
        {
            restWorldX0 = 0; restWorldY0 = 0; restWorldX1 = 0; restWorldY1 = 0;
            coveragePct = -1.0;
            restPct = -1.0;
            if (localSegs == null || cutToolD <= 0.1) return null;

            double tx0, ty0, tx1, ty1;
            if (stockKind == 1)
            {
                tx0 = stockX0; ty0 = stockY0;
                tx1 = stockX1; ty1 = stockY1;
            }
            else if (stockKind == 2 && stockR > 0.1)
            {
                tx0 = stockCx - stockR; ty0 = stockCy - stockR;
                tx1 = stockCx + stockR; ty1 = stockCy + stockR;
            }
            else return null;

            double tw = tx1 - tx0;
            double th = ty1 - ty0;
            if (tw < 0.2 || th < 0.2) return null;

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
                    if (stockKind == 1)
                        gt.FillRectangle(Brushes.White, rx, ry, rw, rh);
                    else
                        gt.FillEllipse(Brushes.White, rx, ry, rw, rh);
                }

                using (Graphics gc = Graphics.FromImage(cutBmp))
                {
                    gc.Clear(Color.Transparent);
                    gc.SmoothingMode = SmoothingMode.AntiAlias;
                    float penW = (float)Math.Max(1.0, cutToolD * scale);
                    using (Pen cutPen = new Pen(Color.White, penW))
                    {
                        cutPen.StartCap = LineCap.Round;
                        cutPen.EndCap = LineCap.Round;
                        cutPen.LineJoin = LineJoin.Round;
                        for (int i = 0; i < localSegs.Count; i++)
                        {
                            ToolpathSeg s = localSegs[i];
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
                // Reuse bt in-place as the output buffer to cut peak managed heap allocation by 33% (eliminates bo[]).
                byte[] bt = new byte[totalBytes];
                byte[] bc = new byte[totalBytes];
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
                            bt[i + 0] = 120; bt[i + 1] = 190; bt[i + 2] = 55; bt[i + 3] = 75;
                        }
                        else
                        {
                            bt[i + 0] = 65; bt[i + 1] = 65; bt[i + 2] = 225; bt[i + 3] = 125;
                        }
                    }
                    else
                    {
                        bt[i + 0] = 0; bt[i + 1] = 0; bt[i + 2] = 0; bt[i + 3] = 0;
                    }
                }
                Marshal.Copy(bt, 0, doB.Scan0, totalBytes);
                outBmp.UnlockBits(doB);

                if (totalTarget > 0)
                {
                    coveragePct = 100.0 * covered / totalTarget;
                    restPct = 100.0 - coveragePct;
                    Bitmap ret = outBmp;
                    outBmp = null;
                    return ret;
                }
                return null;
            }
            finally
            {
                targetBmp.Dispose();
                cutBmp.Dispose();
                if (outBmp != null) outBmp.Dispose();
            }
        }

        // === LOW-LEVEL MOTION & ARC PRIMITIVES ===
        private static void AddPreviewSeg(GenContext ctx, double x1, double y1, double z1, double x2, double y2, double z2, int kind)
        {
            AddPreviewSeg(ctx, x1, y1, z1, x2, y2, z2, kind, 0.0);
        }

        private static void AddPreviewSeg(GenContext ctx, double x1, double y1, double z1, double x2, double y2, double z2, int kind, double feed)
        {
            ctx.LocalPreviewSegs.Add(new ToolpathSeg(x1, y1, z1, x2, y2, z2, kind, feed));
            double rx1, ry1, rx2, ry2;
            RotateXY(ctx, x1, y1, out rx1, out ry1);
            RotateXY(ctx, x2, y2, out rx2, out ry2);
            ctx.PreviewSegs.Add(new ToolpathSeg(rx1, ry1, z1, rx2, ry2, z2, kind, feed));
        }

        private static void EmitRapidXY(GenContext ctx, double tx, double ty)
        {
            double rtx, rty;
            RotateXY(ctx, tx, ty, out rtx, out rty);
            ctx.Sb.AppendLine("G00 X" + FmtM(rtx) + " Y" + FmtM(rty));
            AddPreviewSeg(ctx, ctx.CurX, ctx.CurY, ctx.TrackZ, tx, ty, ctx.TrackZ, 0, 3000.0);
            ctx.CurX = tx; ctx.CurY = ty;
        }

        private static void EmitCutXY(GenContext ctx, double tx, double ty, double feed, int visKind)
        {
            double rtx, rty;
            RotateXY(ctx, tx, ty, out rtx, out rty);
            ctx.Sb.AppendLine("G01 X" + FmtM(rtx) + " Y" + FmtM(rty) + " F" + FmtM(feed));
            AddPreviewSeg(ctx, ctx.CurX, ctx.CurY, ctx.TrackZ, tx, ty, ctx.TrackZ, visKind, feed);
            ctx.CurX = tx; ctx.CurY = ty;
        }

        private static void EmitCutXYZ(GenContext ctx, double tx, double ty, double tz, double feed, int visKind)
        {
            double rtx, rty;
            RotateXY(ctx, tx, ty, out rtx, out rty);
            ctx.Sb.AppendLine("G01 X" + FmtM(rtx) + " Y" + FmtM(rty) + " Z" + FmtM(tz) + " F" + FmtM(feed));
            AddPreviewSeg(ctx, ctx.CurX, ctx.CurY, ctx.TrackZ, tx, ty, tz, visKind, feed);
            ctx.CurX = tx; ctx.CurY = ty; ctx.TrackZ = tz;
        }

        private static void EmitRapidZ(GenContext ctx, double tz)
        {
            ctx.Sb.AppendLine("G00 Z" + FmtM(tz));
            AddPreviewSeg(ctx, ctx.CurX, ctx.CurY, ctx.TrackZ, ctx.CurX, ctx.CurY, tz, 0, 3000.0);
            ctx.TrackZ = tz;
        }

        private static void EmitCutZ(GenContext ctx, double tz, double feed, int visKind)
        {
            ctx.Sb.AppendLine("G01 Z" + FmtM(tz) + " F" + FmtM(feed));
            AddPreviewSeg(ctx, ctx.CurX, ctx.CurY, ctx.TrackZ, ctx.CurX, ctx.CurY, tz, visKind, feed);
            ctx.TrackZ = tz;
        }

        private static void EmitPartCirclePreview(GenContext ctx, double cx0, double cy0, double r, int steps, double zLevel)
        {
            double px = cx0 + r, py = cy0;
            for (int i = 1; i <= steps; i++)
            {
                double a = (2.0 * Math.PI * i) / steps;
                double nx = cx0 + r * Math.Cos(a);
                double ny = cy0 + r * Math.Sin(a);
                AddPreviewSeg(ctx, px, py, zLevel, nx, ny, zLevel, 2);
                px = nx; py = ny;
            }
        }

        private static void EmitArcSegments(
            GenContext ctx, double arcCx, double arcCy, double r,
            double startRad, double sweepRad, double zStart, double zEnd,
            double feed, int steps, int visKind, bool allowG02G03)
        {
            double expSx = arcCx + r * Math.Cos(startRad);
            double expSy = arcCy + r * Math.Sin(startRad);
            double dStart = Math.Sqrt((ctx.CurX - expSx) * (ctx.CurX - expSx) + (ctx.CurY - expSy) * (ctx.CurY - expSy));
            if (dStart > 1e-3)
            {
                ctx.ArcMismatchCount++;
                if (ctx.LastArcMismatch.Length == 0)
                    ctx.LastArcMismatch = string.Format(CultureInfo.InvariantCulture,
                        "start mismatch d={0:0.0000} cur=({1:0.000},{2:0.000}) exp=({3:0.000},{4:0.000}) c=({5:0.000},{6:0.000}) r={7:0.000}",
                        dStart, ctx.CurX, ctx.CurY, expSx, expSy, arcCx, arcCy, r);
            }

            if (allowG02G03 && r > 0.002 && Math.Abs(sweepRad) > 1e-4)
            {
                if (Math.Abs(sweepRad) > 2.0 * Math.PI + 1e-4)
                {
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
                        EmitArcSegments(ctx, arcCx, arcCy, r, curA, sign * chunk, curZ, nextZ, feed, subSteps, visKind, true);
                        curA += sign * chunk;
                        curZ = nextZ;
                        remaining -= chunk;
                    }
                    return;
                }

                bool ccw = (sweepRad >= 0);
                double rcx, rcy, rArcCx, rArcCy;
                RotateXY(ctx, ctx.CurX, ctx.CurY, out rcx, out rcy);
                RotateXY(ctx, arcCx, arcCy, out rArcCx, out rArcCy);
                double rStartRad = startRad + (ctx.RotActive ? ctx.RotRad : 0.0);
                double ex = rArcCx + r * Math.Cos(rStartRad + sweepRad);
                double ey = rArcCy + r * Math.Sin(rStartRad + sweepRad);
                double iOff = rArcCx - rcx;
                double jOff = rArcCy - rcy;
                double rStartCheck = Math.Sqrt((rcx - rArcCx) * (rcx - rArcCx) + (rcy - rArcCy) * (rcy - rArcCy));
                double rEndCheck = Math.Sqrt((ex - rArcCx) * (ex - rArcCx) + (ey - rArcCy) * (ey - rArcCy));
                if (Math.Abs(rStartCheck - rEndCheck) > 1e-3 || Math.Abs(rStartCheck - r) > 1e-3)
                {
                    ctx.ArcMismatchCount++;
                    if (ctx.LastArcMismatch.Length == 0)
                        ctx.LastArcMismatch = string.Format(CultureInfo.InvariantCulture,
                            "radius mismatch rS={0:0.0000} rE={1:0.0000} r={2:0.0000}", rStartCheck, rEndCheck, r);
                }
                bool isFlat = Math.Abs(zEnd - zStart) < 1e-6;
                if (isFlat)
                    ctx.Sb.AppendLine((ccw ? "G03" : "G02") + " X" + FmtM(ex) + " Y" + FmtM(ey) + " I" + FmtM(iOff) + " J" + FmtM(jOff) + " F" + FmtM(feed));
                else
                    ctx.Sb.AppendLine((ccw ? "G03" : "G02") + " X" + FmtM(ex) + " Y" + FmtM(ey) + " Z" + FmtM(zEnd) + " I" + FmtM(iOff) + " J" + FmtM(jOff) + " F" + FmtM(feed));

                int prevSteps = Math.Max(4, steps);
                for (int k = 1; k <= prevSteps; k++)
                {
                    double t = (double)k / prevSteps;
                    double a = startRad + sweepRad * t;
                    double nx = arcCx + r * Math.Cos(a);
                    double ny = arcCy + r * Math.Sin(a);
                    double nz = isFlat ? zStart : (zStart + (zEnd - zStart) * t);
                    AddPreviewSeg(ctx, ctx.CurX, ctx.CurY, ctx.TrackZ, nx, ny, nz, visKind, feed);
                    ctx.CurX = nx; ctx.CurY = ny; ctx.TrackZ = nz;
                }
                return;
            }

            int safeSteps = Math.Max(4, steps);
            for (int k = 1; k <= safeSteps; k++)
            {
                double t = (double)k / safeSteps;
                double a = startRad + sweepRad * t;
                double nx = arcCx + r * Math.Cos(a);
                double ny = arcCy + r * Math.Sin(a);
                double nz = zStart + (zEnd - zStart) * t;
                if (Math.Abs(zEnd - zStart) > 1e-6)
                    EmitCutXYZ(ctx, nx, ny, nz, feed, visKind);
                else
                    EmitCutXY(ctx, nx, ny, feed, visKind);
            }
        }

        // === OFFSET CONTOUR & CLOSED POLYGON STRATEGY ===
        public static List<PointF> ComputeOffsetContour(List<ScanPoint> pts, bool closed, int sideIdx, double offset)
        {
            List<PointF> res = new List<PointF>();
            if (pts == null || pts.Count == 0) return res;

            // Strip consecutive duplicates (< 1e-4)
            List<ScanPoint> clean = new List<ScanPoint>(pts.Count);
            for (int i = 0; i < pts.Count; i++)
            {
                if (clean.Count == 0) clean.Add(pts[i]);
                else
                {
                    ScanPoint prev = clean[clean.Count - 1];
                    double d = Math.Sqrt((pts[i].X - prev.X) * (pts[i].X - prev.X) + (pts[i].Y - prev.Y) * (pts[i].Y - prev.Y));
                    if (d >= 1e-4) clean.Add(pts[i]);
                }
            }
            if (closed && clean.Count >= 3)
            {
                ScanPoint f = clean[0], l = clean[clean.Count - 1];
                if (Math.Sqrt((l.X - f.X) * (l.X - f.X) + (l.Y - f.Y) * (l.Y - f.Y)) < 1e-4)
                    clean.RemoveAt(clean.Count - 1);
            }
            if (clean.Count == 0) return res;

            if (sideIdx == 2 || offset < 1e-6 || clean.Count < 2)
            {
                for (int i = 0; i < clean.Count; i++)
                    res.Add(new PointF((float)clean[i].X, (float)clean[i].Y));
                return res;
            }

            double area2 = 0.0;
            if (closed)
            {
                for (int i = 0; i < clean.Count; i++)
                {
                    ScanPoint a = clean[i], b = clean[(i + 1) % clean.Count];
                    area2 += (a.X * b.Y - b.X * a.Y);
                }
            }
            double ccwSign = (closed && area2 < 0) ? -1.0 : 1.0;
            double sideSign = (sideIdx == 0) ? 1.0 : -1.0;
            double s = ccwSign * sideSign;

            int n = clean.Count;
            for (int i = 0; i < n; i++)
            {
                if (!closed && (i == 0 || i == n - 1))
                {
                    int i0 = (i == 0) ? 0 : n - 2;
                    int i1 = (i == 0) ? 1 : n - 1;
                    double dx = clean[i1].X - clean[i0].X, dy = clean[i1].Y - clean[i0].Y;
                    double L = Math.Max(1e-6, Math.Sqrt(dx * dx + dy * dy));
                    double nx = (dy / L) * s, ny = (-dx / L) * s;
                    res.Add(new PointF((float)(clean[i].X + nx * offset), (float)(clean[i].Y + ny * offset)));
                    continue;
                }

                ScanPoint prev = clean[(i - 1 + n) % n];
                ScanPoint curr = clean[i];
                ScanPoint next = clean[(i + 1) % n];

                double dx1 = curr.X - prev.X, dy1 = curr.Y - prev.Y;
                double L1 = Math.Max(1e-6, Math.Sqrt(dx1 * dx1 + dy1 * dy1));
                double t1x = dx1 / L1, t1y = dy1 / L1;
                double n1x = t1y * s, n1y = -t1x * s;

                double dx2 = next.X - curr.X, dy2 = next.Y - curr.Y;
                double L2 = Math.Max(1e-6, Math.Sqrt(dx2 * dx2 + dy2 * dy2));
                double t2x = dx2 / L2, t2y = dy2 / L2;
                double n2x = t2y * s, n2y = -t2x * s;

                double bx = n1x + n2x, by = n1y + n2y;
                double bLen = Math.Sqrt(bx * bx + by * by);
                double denom = 1.0 + (n1x * n2x + n1y * n2y);
                double cross = t1x * t2y - t1y * t2x;
                bool isConvexOuter = (cross * s > 1e-6);

                // Round join arc on sharp convex outer corners (prevents clipping the part tip!)
                if (isConvexOuter && denom < 0.25 && bLen > 1e-6)
                {
                    double a1 = Math.Atan2(n1y, n1x);
                    double a2 = Math.Atan2(n2y, n2x);
                    double sweep = a2 - a1;
                    while (sweep > Math.PI) sweep -= 2.0 * Math.PI;
                    while (sweep < -Math.PI) sweep += 2.0 * Math.PI;
                    int arcSegs = Math.Max(3, Math.Min(10, (int)Math.Ceiling(Math.Abs(sweep) / (Math.PI / 9.0))));
                    for (int ak = 0; ak <= arcSegs; ak++)
                    {
                        double aa = a1 + sweep * ((double)ak / arcSegs);
                        res.Add(new PointF((float)(curr.X + Math.Cos(aa) * offset), (float)(curr.Y + Math.Sin(aa) * offset)));
                    }
                    continue;
                }

                double ox, oy;
                if (bLen < 1e-6)
                {
                    // Exact 180-degree hairpin guard: round cap
                    if (isConvexOuter)
                    {
                        double a1 = Math.Atan2(n1y, n1x);
                        double aStep = (s > 0 ? Math.PI : -Math.PI) / 4.0;
                        for (int ak = 0; ak <= 4; ak++)
                        {
                            double aa = a1 + aStep * ak;
                            res.Add(new PointF((float)(curr.X + Math.Cos(aa) * offset), (float)(curr.Y + Math.Sin(aa) * offset)));
                        }
                        continue;
                    }
                    ox = n1x * offset;
                    oy = n1y * offset;
                }
                else if (denom < 0.05 || denom < 0.25)
                {
                    ox = (bx / bLen) * offset * 2.0;
                    oy = (by / bLen) * offset * 2.0;
                }
                else
                {
                    ox = (bx / denom) * offset;
                    oy = (by / denom) * offset;
                }
                if (double.IsNaN(ox) || double.IsInfinity(ox) || double.IsNaN(oy) || double.IsInfinity(oy))
                {
                    ox = n1x * offset;
                    oy = n1y * offset;
                }
                res.Add(new PointF((float)(curr.X + ox), (float)(curr.Y + oy)));
            }

            if (closed && res.Count >= 4)
                RemoveSelfIntersectionLoops(res);
            return res;
        }

        private static bool TrySegIntersect2D(PointF a, PointF b, PointF c, PointF d, out PointF inter)
        {
            inter = PointF.Empty;
            double rX = b.X - a.X, rY = b.Y - a.Y;
            double sX = d.X - c.X, sY = d.Y - c.Y;
            double denom = rX * sY - rY * sX;
            if (Math.Abs(denom) < 1e-9) return false;
            double qpX = c.X - a.X, qpY = c.Y - a.Y;
            double t = (qpX * sY - qpY * sX) / denom;
            double u = (qpX * rY - qpY * rX) / denom;
            if (t > 1e-4 && t < 1.0 - 1e-4 && u > 1e-4 && u < 1.0 - 1e-4)
            {
                inter = new PointF((float)(a.X + t * rX), (float)(a.Y + t * rY));
                return true;
            }
            return false;
        }

        private static double PolyPathLength(List<PointF> poly, int fromIdx, int toIdx)
        {
            int n = poly.Count;
            double sum = 0.0;
            int idx = fromIdx;
            int guard = 0;
            while (idx != toIdx && guard < n)
            {
                int next = (idx + 1) % n;
                double dx = poly[next].X - poly[idx].X;
                double dy = poly[next].Y - poly[idx].Y;
                sum += Math.Sqrt(dx * dx + dy * dy);
                idx = next;
                guard++;
            }
            return sum;
        }

        private static void RemoveSelfIntersectionLoops(List<PointF> poly)
        {
            if (poly == null || poly.Count < 4) return;
            for (int iter = 0; iter < 16; iter++)
            {
                int n = poly.Count;
                if (n < 4) break;
                bool fixedOne = false;
                for (int i = 0; i < n && !fixedOne; i++)
                {
                    int i1 = (i + 1) % n;
                    for (int j = i + 2; j < n; j++)
                    {
                        if (i == 0 && j == n - 1) continue;
                        int j1 = (j + 1) % n;
                        PointF ip;
                        if (TrySegIntersect2D(poly[i], poly[i1], poly[j], poly[j1], out ip))
                        {
                            double lenInner = PolyPathLength(poly, i1, j);
                            double lenOuter = PolyPathLength(poly, j1, i);
                            List<PointF> next = new List<PointF>(n);
                            if (lenInner <= lenOuter)
                            {
                                // Keep 0..i, ip, j1..n-1
                                for (int k = 0; k <= i; k++) next.Add(poly[k]);
                                next.Add(ip);
                                if (j1 != 0)
                                    for (int k = j1; k < n; k++) next.Add(poly[k]);
                            }
                            else
                            {
                                // Keep ip, i1..j
                                next.Add(ip);
                                for (int k = i1; k <= j; k++) next.Add(poly[k]);
                            }
                            if (next.Count >= 3)
                            {
                                poly.Clear();
                                poly.AddRange(next);
                                fixedOne = true;
                                break;
                            }
                        }
                    }
                }
                if (!fixedOne) break;
            }
        }

        private static void ExecuteClosedPolyWithStrategy(
            GenContext ctx, List<PointF> poly, double zTop, double zCut, double appZ,
            double feedXY, double feedZ, double feedEntry, double leadSize, double rampDeg,
            double overlap, int entryZ, int leadType, bool ccwDir, bool isInternal, bool useG02)
        {
            if (poly == null || poly.Count < 3) return;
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
            double inNx = ccwDir ? -ty : ty;
            double inNy = ccwDir ? tx : -tx;
            double freeNx = isInternal ? inNx : -inNx;
            double freeNy = isInternal ? inNy : -inNy;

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
                EmitRapidXY(ctx, p0.X, p0.Y);
            }
            else if (leadType == 0)
            {
                EmitRapidXY(ctx, inSx, inSy);
            }
            else
            {
                double sx = p0.X - tx * leadUse + freeNx * (leadUse * 0.5);
                double sy = p0.Y - ty * leadUse + freeNy * (leadUse * 0.5);
                EmitRapidXY(ctx, sx, sy);
            }

            EmitRapidZ(ctx, appZ);
            if (entryZ == 0)
            {
                EmitCutZ(ctx, zCut, feedZ, 3);
                if (leadType == 0)
                    EmitArcSegments(ctx, inCx, inCy, rArc, inStartA, inSweep, zCut, zCut, feedEntry, 12, 3, useG02);
                else if (leadType == 1)
                    EmitCutXY(ctx, p0.X, p0.Y, feedEntry, 3);
            }
            else if (entryZ == 1)
            {
                if (leadType == 0)
                {
                    double zMid = (appZ + zCut) * 0.5;
                    EmitArcSegments(ctx, inCx, inCy, rArc, inStartA, inSweep, appZ, zMid, feedEntry, 12, 3, useG02);
                    EmitCutXYZ(ctx, p1.X, p1.Y, zCut, feedEntry, 3);
                }
                else if (leadType == 1)
                {
                    double zMid = (appZ + zCut) * 0.5;
                    EmitCutXYZ(ctx, p0.X, p0.Y, zMid, feedEntry, 3);
                    EmitCutXYZ(ctx, p1.X, p1.Y, zCut, feedEntry, 3);
                }
                else
                {
                    EmitCutZ(ctx, appZ, feedZ, 3);
                    EmitCutXYZ(ctx, p1.X, p1.Y, zCut, feedEntry, 3);
                }
                for (int i = 2; i < poly.Count; i++) EmitCutXY(ctx, poly[i].X, poly[i].Y, feedXY, 1);
                EmitCutXY(ctx, p0.X, p0.Y, feedXY, 1);
                EmitCutXY(ctx, p1.X, p1.Y, feedXY, 1);
                if (leadType == 0)
                {
                    double outCx = ctx.CurX + freeNx * rArc;
                    double outCy = ctx.CurY + freeNy * rArc;
                    double outEx = ctx.CurX + tx * rArc + freeNx * rArc;
                    double outEy = ctx.CurY + ty * rArc + freeNy * rArc;
                    double outSA = Math.Atan2(ctx.CurY - outCy, ctx.CurX - outCx);
                    double outEA = Math.Atan2(outEy - outCy, outEx - outCx);
                    double outSweep = outEA - outSA;
                    while (outSweep > Math.PI) outSweep -= 2.0 * Math.PI;
                    while (outSweep < -Math.PI) outSweep += 2.0 * Math.PI;
                    EmitArcSegments(ctx, outCx, outCy, rArc, outSA, outSweep, zCut, zCut, feedEntry, 12, 3, useG02);
                }
                else if (leadType == 1)
                {
                    double ex = ctx.CurX + tx * (leadUse * 0.5) + freeNx * Math.Max(0.5, leadUse * 0.5);
                    double ey = ctx.CurY + ty * (leadUse * 0.5) + freeNy * Math.Max(0.5, leadUse * 0.5);
                    EmitCutXY(ctx, ex, ey, feedEntry, 3);
                }
                return;
            }
            else
            {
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
                    EmitArcSegments(ctx, inCx, inCy, rArc, inStartA, inSweep, appZ, appZ, feedEntry, 12, 3, useG02);
                else if (leadType == 1)
                    EmitCutXY(ctx, p0.X, p0.Y, feedEntry, 3);
                EmitCutZ(ctx, appZ, feedZ, 3);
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
                        EmitCutXYZ(ctx, b.X, b.Y, zTarget, feedEntry, 3);
                    }
                }
            }

            for (int i = 1; i < poly.Count; i++) EmitCutXY(ctx, poly[i].X, poly[i].Y, feedXY, 1);
            EmitCutXY(ctx, p0.X, p0.Y, feedXY, 1);

            if (overlap > 0.05)
            {
                double ov = Math.Min(overlap, segLen * 0.5);
                EmitCutXY(ctx, p0.X + tx * ov, p0.Y + ty * ov, feedXY, 1);
            }
            if (leadType == 0)
            {
                double outCx = ctx.CurX + freeNx * rArc;
                double outCy = ctx.CurY + freeNy * rArc;
                double outEx = ctx.CurX + tx * rArc + freeNx * rArc;
                double outEy = ctx.CurY + ty * rArc + freeNy * rArc;
                double outSA = Math.Atan2(ctx.CurY - outCy, ctx.CurX - outCx);
                double outEA = Math.Atan2(outEy - outCy, outEx - outCx);
                double outSweep = outEA - outSA;
                while (outSweep > Math.PI) outSweep -= 2.0 * Math.PI;
                while (outSweep < -Math.PI) outSweep += 2.0 * Math.PI;
                EmitArcSegments(ctx, outCx, outCy, rArc, outSA, outSweep, zCut, zCut, feedEntry, 12, 3, useG02);
            }
            else if (leadType == 1)
            {
                double ex = ctx.CurX + tx * (leadUse * 0.5) + freeNx * Math.Max(0.5, leadUse * 0.5);
                double ey = ctx.CurY + ty * (leadUse * 0.5) + freeNy * Math.Max(0.5, leadUse * 0.5);
                EmitCutXY(ctx, ex, ey, feedEntry, 3);
            }
        }

        private static void EmitRoundedRectPreview(GenContext ctx, double x0, double y0, double x1, double y1, double r, double zLevel)
        {
            double maxR = Math.Min(x1 - x0, y1 - y0) * 0.5 - 0.005;
            if (r > maxR) r = maxR;
            if (r <= 0.05)
            {
                AddPreviewSeg(ctx, x0, y0, zLevel, x1, y0, zLevel, 2);
                AddPreviewSeg(ctx, x1, y0, zLevel, x1, y1, zLevel, 2);
                AddPreviewSeg(ctx, x1, y1, zLevel, x0, y1, zLevel, 2);
                AddPreviewSeg(ctx, x0, y1, zLevel, x0, y0, zLevel, 2);
                return;
            }
            AddPreviewSeg(ctx, x0 + r, y0, zLevel, x1 - r, y0, zLevel, 2);
            AddPreviewSeg(ctx, x1, y0 + r, zLevel, x1, y1 - r, zLevel, 2);
            AddPreviewSeg(ctx, x1 - r, y1, zLevel, x0 + r, y1, zLevel, 2);
            AddPreviewSeg(ctx, x0, y1 - r, zLevel, x0, y0 + r, zLevel, 2);
            double[] acx = new double[] { x1 - r, x1 - r, x0 + r, x0 + r };
            double[] acy = new double[] { y0 + r, y1 - r, y1 - r, y0 + r };
            double[] asa = new double[] { -Math.PI * 0.5, 0.0, Math.PI * 0.5, Math.PI };
            for (int c = 0; c < 4; c++)
            {
                int steps = 10;
                for (int k = 0; k < steps; k++)
                {
                    double a0 = asa[c] + (Math.PI * 0.5) * k / steps;
                    double a1 = asa[c] + (Math.PI * 0.5) * (k + 1) / steps;
                    AddPreviewSeg(ctx, acx[c] + r * Math.Cos(a0), acy[c] + r * Math.Sin(a0), zLevel,
                                       acx[c] + r * Math.Cos(a1), acy[c] + r * Math.Sin(a1), zLevel, 2);
                }
            }
        }

        // Starts and ends at midpoint of bottom edge ((x0+x1)/2, y0)
        private static void EmitRoundedRectPass(
            GenContext ctx, double x0, double y0, double x1, double y1, double r,
            double curZ, double feedXY, bool ccw, bool useG02)
        {
            double midX = (x0 + x1) * 0.5;
            double maxR = Math.Min(x1 - x0, y1 - y0) * 0.5 - 0.01;
            if (r > maxR) r = maxR;
            if (r <= 0.05)
            {
                if (ccw)
                {
                    EmitCutXY(ctx, x1, y0, feedXY, 1);
                    EmitCutXY(ctx, x1, y1, feedXY, 1);
                    EmitCutXY(ctx, x0, y1, feedXY, 1);
                    EmitCutXY(ctx, x0, y0, feedXY, 1);
                    EmitCutXY(ctx, midX, y0, feedXY, 1);
                }
                else
                {
                    EmitCutXY(ctx, x0, y0, feedXY, 1);
                    EmitCutXY(ctx, x0, y1, feedXY, 1);
                    EmitCutXY(ctx, x1, y1, feedXY, 1);
                    EmitCutXY(ctx, x1, y0, feedXY, 1);
                    EmitCutXY(ctx, midX, y0, feedXY, 1);
                }
                return;
            }

            if (ccw)
            {
                EmitCutXY(ctx, x1 - r, y0, feedXY, 1);
                EmitArcSegments(ctx, x1 - r, y0 + r, r, -Math.PI * 0.5, Math.PI * 0.5, curZ, curZ, feedXY, 12, 1, useG02);
                EmitCutXY(ctx, x1, y1 - r, feedXY, 1);
                EmitArcSegments(ctx, x1 - r, y1 - r, r, 0.0, Math.PI * 0.5, curZ, curZ, feedXY, 12, 1, useG02);
                EmitCutXY(ctx, x0 + r, y1, feedXY, 1);
                EmitArcSegments(ctx, x0 + r, y1 - r, r, Math.PI * 0.5, Math.PI * 0.5, curZ, curZ, feedXY, 12, 1, useG02);
                EmitCutXY(ctx, x0, y0 + r, feedXY, 1);
                EmitArcSegments(ctx, x0 + r, y0 + r, r, Math.PI, Math.PI * 0.5, curZ, curZ, feedXY, 12, 1, useG02);
                EmitCutXY(ctx, midX, y0, feedXY, 1);
            }
            else
            {
                EmitCutXY(ctx, x0 + r, y0, feedXY, 1);
                EmitArcSegments(ctx, x0 + r, y0 + r, r, -Math.PI * 0.5, -Math.PI * 0.5, curZ, curZ, feedXY, 12, 1, useG02);
                EmitCutXY(ctx, x0, y1 - r, feedXY, 1);
                EmitArcSegments(ctx, x0 + r, y1 - r, r, Math.PI, -Math.PI * 0.5, curZ, curZ, feedXY, 12, 1, useG02);
                EmitCutXY(ctx, x1 - r, y1, feedXY, 1);
                EmitArcSegments(ctx, x1 - r, y1 - r, r, Math.PI * 0.5, -Math.PI * 0.5, curZ, curZ, feedXY, 12, 1, useG02);
                EmitCutXY(ctx, x1, y0 + r, feedXY, 1);
                EmitArcSegments(ctx, x1 - r, y0 + r, r, 0.0, -Math.PI * 0.5, curZ, curZ, feedXY, 12, 1, useG02);
                EmitCutXY(ctx, midX, y0, feedXY, 1);
            }
        }

        private static void ExecuteRoundedRectWithStrategy(
            GenContext ctx, double x0, double y0, double x1, double y1, double rCorner,
            double zCut, double appZ, double feedXY, double feedZ, double feedEntry,
            double leadSize, int entryZ, int leadType, bool ccw, bool isInternal, bool useG02)
        {
            double midX = (x0 + x1) * 0.5;
            double maxR = Math.Min(x1 - x0, y1 - y0) * 0.5 - 0.01;
            double rUse = (rCorner > maxR) ? maxR : rCorner;
            if (rUse < 0.0) rUse = 0.0;

            double tx = ccw ? 1.0 : -1.0;
            double freeNy = isInternal ? 1.0 : -1.0;
            double maxLead = Math.Max(0.4, Math.Min((x1 - x0) * 0.25, (y1 - y0) * 0.25));
            double leadUse = Math.Max(0.2, Math.Min(leadSize, maxLead));

            double inCx = midX;
            double inCy = y0 + freeNy * leadUse;
            double inSx = midX - tx * leadUse;
            double inSy = y0 + freeNy * leadUse;
            double inStartA = Math.Atan2(inSy - inCy, inSx - inCx);
            double inEndA = Math.Atan2(y0 - inCy, midX - inCx);
            double inSweep = inEndA - inStartA;
            while (inSweep > Math.PI) inSweep -= 2.0 * Math.PI;
            while (inSweep < -Math.PI) inSweep += 2.0 * Math.PI;

            if (leadType == 2)
                EmitRapidXY(ctx, midX, y0);
            else if (leadType == 0)
                EmitRapidXY(ctx, inSx, inSy);
            else
                EmitRapidXY(ctx, midX, y0 + freeNy * leadUse);

            EmitRapidZ(ctx, appZ);
            if (entryZ == 0)
            {
                EmitCutZ(ctx, zCut, feedZ, 3);
                if (leadType == 0)
                    EmitArcSegments(ctx, inCx, inCy, leadUse, inStartA, inSweep, zCut, zCut, feedEntry, 12, 3, useG02);
                else if (leadType == 1)
                    EmitCutXY(ctx, midX, y0, feedEntry, 3);
            }
            else
            {
                if (leadType == 0)
                {
                    double zMid = (appZ + zCut) * 0.5;
                    EmitArcSegments(ctx, inCx, inCy, leadUse, inStartA, inSweep, appZ, zMid, feedEntry, 12, 3, useG02);
                    EmitCutZ(ctx, zCut, feedZ, 3);
                }
                else if (leadType == 1)
                {
                    EmitCutXYZ(ctx, midX, y0, zCut, feedEntry, 3);
                }
                else
                {
                    EmitCutZ(ctx, zCut, feedZ, 3);
                }
            }

            EmitRoundedRectPass(ctx, x0, y0, x1, y1, rUse, zCut, feedXY, ccw, useG02);

            if (leadType == 0)
            {
                double outCx = midX;
                double outCy = y0 + freeNy * leadUse;
                double outEx = midX + tx * leadUse;
                double outEy = y0 + freeNy * leadUse;
                double outSA = Math.Atan2(y0 - outCy, midX - outCx);
                double outEA = Math.Atan2(outEy - outCy, outEx - outCx);
                double outSweep = outEA - outSA;
                while (outSweep > Math.PI) outSweep -= 2.0 * Math.PI;
                while (outSweep < -Math.PI) outSweep += 2.0 * Math.PI;
                EmitArcSegments(ctx, outCx, outCy, leadUse, outSA, outSweep, zCut, zCut, feedEntry, 12, 3, useG02);
            }
            else if (leadType == 1)
            {
                EmitCutXY(ctx, midX, y0 + freeNy * leadUse, feedEntry, 3);
            }
        }

        // === OPERATION 1: CHAMFER 45 (ALL 8 GEOMETRIES 0..7) ===
        private static void GenerateChamfer(
            GenContext ctx, CamOperation op, double wpBaseX, double wpBaseY, double zTop,
            double feedXY, double feedZ, double feedEntry, double leadSize, double rampDeg,
            double overlap, double safeZ, double appZ)
        {
            double offCx, offCy;
            op.GetEffectiveCenterOffset(ctx.Wp, out offCx, out offCy);
            double baseX = wpBaseX + offCx;
            double baseY = wpBaseY + offCy;
            double cSize = Math.Max(0.05, op.ChamferSize);
            double toolD = Math.Max(0.5, op.ToolD);
            ctx.CutToolD = toolD;
            double tipD = Math.Max(0.0, op.ChamferTipD);
            double extraZ = Math.Max(0.0, op.ChamferExtraZ);

            double rTip = tipD * 0.5;
            double zCut = zTop - (cSize + extraZ);
            double offset = rTip + extraZ;
            double reqRadius = rTip + cSize + extraZ;
            double maxRadius = toolD * 0.5;

            if (reqRadius > maxRadius + 1e-6)
            {
                ctx.ChamferTooLarge = true;
                ctx.ChamferCalcText = string.Format(CultureInfo.InvariantCulture,
                    "ВНИМАНИЕ! Нужен радиус {0:0.00} > Rфрезы {1:0.00}!\r\nУменьшите фаску C или Выход кончика Z!",
                    reqRadius, maxRadius);
            }
            else if (!ctx.ChamferTooLarge)
            {
                ctx.ChamferCalcText = string.Format(CultureInfo.InvariantCulture,
                    "Фаска {0:0.00}x45° | Z реза={1:0.000} (от {2:0.00})\r\nСмещение XY={3:0.000} мм",
                    cSize, zCut, zTop, offset);
            }

            int geom = op.ChamferGeom;
            int entryZ = op.EntryZ;
            int leadType = op.LeadType;
            bool climb = op.ClimbCut;
            bool useG02 = op.UseG02G03;

            ctx.Sb.AppendLine("' CHAMFER 45 DEG C=" + FmtM(cSize) + " Z=" + FmtM(zCut) + " OFF=" + FmtM(offset));

            if (geom == 0 || geom == 1)
            {
                double wx = Math.Max(1.0, op.WidthX);
                double wy = Math.Max(1.0, op.WidthY);
                bool centerOrigin = (op.OriginMode == 0 || op.FeatureAnchor != 4);
                double x0 = centerOrigin ? (baseX - wx * 0.5) : baseX;
                double x1 = centerOrigin ? (baseX + wx * 0.5) : (baseX + wx);
                double y0 = centerOrigin ? (baseY - wy * 0.5) : baseY;
                double y1 = centerOrigin ? (baseY + wy * 0.5) : (baseY + wy);
                double rPart = (op.CornerRadius > 0.05) ? Math.Min(op.CornerRadius, Math.Min(wx, wy) * 0.5 - 0.01) : 0.0;

                EmitRoundedRectPreview(ctx, x0, y0, x1, y1, rPart, zTop);
                ctx.StockKind = 1; ctx.StockX0 = x0; ctx.StockY0 = y0; ctx.StockX1 = x1; ctx.StockY1 = y1;
                ctx.MaxCutDepth = Math.Max(ctx.MaxCutDepth, cSize + extraZ);

                double rx0 = (geom == 0) ? (x0 - offset) : (x0 + offset);
                double rx1 = (geom == 0) ? (x1 + offset) : (x1 - offset);
                double ry0 = (geom == 0) ? (y0 - offset) : (y0 + offset);
                double ry1 = (geom == 0) ? (y1 + offset) : (y1 - offset);
                if (rx1 <= rx0 + 0.1 || ry1 <= ry0 + 0.1)
                {
                    ctx.Sb.AppendLine("' ERROR: Pocket too small for chamfer offset");
                    ctx.StatusText = "Ошибка: карман слишком мал!";
                    return;
                }

                bool ccw = (geom == 1) ? climb : !climb;
                if (rPart > 0.05)
                {
                    double rPath = (geom == 0) ? (rPart + offset) : Math.Max(0.0, rPart - offset);
                    double maxRPath = Math.Min(rx1 - rx0, ry1 - ry0) * 0.5 - 0.01;
                    if (rPath > maxRPath) rPath = maxRPath;
                    ExecuteRoundedRectWithStrategy(ctx, rx0, ry0, rx1, ry1, rPath, zCut, appZ, feedXY, feedZ, feedEntry, leadSize, entryZ, leadType, ccw, (geom == 1), useG02);
                }
                else
                {
                    List<PointF> poly = new List<PointF>();
                    if (geom == 1)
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
                    ExecuteClosedPolyWithStrategy(ctx, poly, zTop, zCut, appZ, feedXY, feedZ, feedEntry, leadSize, rampDeg, overlap, entryZ, leadType, ccw, (geom == 1), useG02);
                }
            }
            else if (geom == 2 || geom == 3)
            {
                bool isHole = (geom == 2);
                double diam = (op.WidthX > 0.05) ? op.WidthX : Math.Max(1.0, op.HoleD);
                double rPart = diam * 0.5;
                EmitPartCirclePreview(ctx, baseX, baseY, rPart, 64, zTop);
                ctx.StockKind = 2; ctx.StockCx = baseX; ctx.StockCy = baseY; ctx.StockR = rPart;
                ctx.MaxCutDepth = Math.Max(ctx.MaxCutDepth, cSize + extraZ);
                double rPath = isHole ? (rPart - offset) : (rPart + offset);
                if (rPath <= 0.1)
                {
                    ctx.Sb.AppendLine("' ERROR: Diameter too small for chamfer offset");
                    ctx.StatusText = "Ошибка: диаметр слишком мал!";
                    return;
                }

                bool ccw = isHole ? climb : !climb;
                double sweepSign = ccw ? 1.0 : -1.0;
                double overRad = (rPath > 0.5) ? Math.Min(0.35, overlap / rPath) : 0.0;

                if (leadType == 2)
                {
                    EmitRapidXY(ctx, baseX + rPath, baseY);
                }
                else if (isHole)
                {
                    double rArc = Math.Min(leadSize, rPath * 0.45);
                    double sx = (leadType == 0) ? (baseX + rPath - rArc * 2.0) : Math.Max(baseX, baseX + rPath - leadSize);
                    EmitRapidXY(ctx, sx, baseY);
                }
                else
                {
                    double rArc = leadSize;
                    double sx = baseX + rPath + (leadType == 0 ? rArc * 2.0 : leadSize);
                    EmitRapidXY(ctx, sx, baseY);
                }

                EmitRapidZ(ctx, appZ);
                if (entryZ == 0) EmitCutZ(ctx, zCut, feedZ, 3);
                else EmitCutZ(ctx, appZ, feedZ, 3);

                double zAfterLead = (entryZ == 0) ? zCut : ((entryZ == 1) ? (appZ + zCut) * 0.5 : appZ);
                if (leadType == 0)
                {
                    double rArc = isHole ? Math.Min(leadSize, rPath * 0.45) : leadSize;
                    double arcCx = isHole ? (baseX + rPath - rArc) : (baseX + rPath + rArc);
                    double startA = isHole ? Math.PI : 0.0;
                    double leadSweep = isHole ? (ccw ? Math.PI : -Math.PI) : (ccw ? -Math.PI : Math.PI);
                    EmitArcSegments(ctx, arcCx, baseY, rArc, startA, leadSweep,
                        (entryZ == 0 ? zCut : appZ), zAfterLead, feedEntry, 18, 3, useG02);
                }
                else if (leadType == 1)
                {
                    if (entryZ == 1) EmitCutXYZ(ctx, baseX + rPath, baseY, zAfterLead, feedEntry, 3);
                    else EmitCutXY(ctx, baseX + rPath, baseY, feedEntry, 3);
                }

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
                        EmitArcSegments(ctx, baseX, baseY, rPath, 0.0, sweepSign * 2.0 * Math.PI, zS, zE, feedEntry, 72, 3, useG02);
                    }
                }

                EmitArcSegments(ctx, baseX, baseY, rPath, 0.0, sweepSign * (2.0 * Math.PI + overRad), zCut, zCut, feedXY, 72, 1, useG02);

                double endAngle = sweepSign * overRad;
                if (leadType == 0)
                {
                    double rArc = isHole ? Math.Min(leadSize, rPath * 0.45) : leadSize;
                    double ux = Math.Cos(endAngle), uy = Math.Sin(endAngle);
                    double arcCx = baseX + (isHole ? (rPath - rArc) : (rPath + rArc)) * ux;
                    double arcCy = baseY + (isHole ? (rPath - rArc) : (rPath + rArc)) * uy;
                    double sA = isHole ? endAngle : (endAngle + Math.PI);
                    double outSweep = isHole ? (ccw ? Math.PI : -Math.PI) : (ccw ? -Math.PI : Math.PI);
                    EmitArcSegments(ctx, arcCx, arcCy, rArc, sA, outSweep, zCut, zCut, feedEntry, 18, 3, useG02);
                }
                else if (leadType == 1)
                {
                    double ux = Math.Cos(endAngle), uy = Math.Sin(endAngle);
                    double ex = baseX + (isHole ? Math.Max(0, rPath - leadSize) : (rPath + leadSize)) * ux;
                    double ey = baseY + (isHole ? Math.Max(0, rPath - leadSize) : (rPath + leadSize)) * uy;
                    EmitCutXY(ctx, ex, ey, feedEntry, 3);
                }
            }
            else if (geom == 4)
            {
                double len = Math.Max(1.0, op.WidthX);
                int dir = op.ChamferEdgeDir;
                double px = baseX, py = baseY, peX = baseX, peY = baseY;
                double tx = 1, ty = 0, freeNx = 0, freeNy = -1;
                double ax0 = baseX, ay0 = baseY, ax1 = baseX, ay1 = baseY;
                if (dir == 0) { peX = baseX + len; tx = 1; ty = 0; freeNx = 0; freeNy = -1; ax0 = baseX; ay0 = baseY - offset; ax1 = baseX + len; ay1 = ay0; }
                else if (dir == 1) { peX = baseX + len; tx = 1; ty = 0; freeNx = 0; freeNy = 1; ax0 = baseX; ay0 = baseY + offset; ax1 = baseX + len; ay1 = ay0; }
                else if (dir == 2) { peY = baseY + len; tx = 0; ty = 1; freeNx = -1; freeNy = 0; ax0 = baseX - offset; ay0 = baseY; ax1 = ax0; ay1 = baseY + len; }
                else { peY = baseY + len; tx = 0; ty = 1; freeNx = 1; freeNy = 0; ax0 = baseX + offset; ay0 = baseY; ax1 = ax0; ay1 = baseY + len; }

                double lUse = Math.Max(0.5, leadSize);
                AddPreviewSeg(ctx, px, py, zTop, peX, peY, zTop, 2);
                ctx.MaxCutDepth = Math.Max(ctx.MaxCutDepth, cSize + extraZ);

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

                    EmitRapidXY(ctx, inSx, inSy);
                    EmitRapidZ(ctx, appZ);
                    if (entryZ == 1)
                    {
                        double zMid = (appZ + zCut) * 0.5;
                        EmitArcSegments(ctx, inCx, inCy, lUse, inSA, inSweep, appZ, zMid, feedEntry, 12, 3, useG02);
                        EmitCutXYZ(ctx, ax0 + tx * Math.Min(len * 0.3, lUse), ay0 + ty * Math.Min(len * 0.3, lUse), zCut, feedEntry, 3);
                    }
                    else
                    {
                        EmitCutZ(ctx, zCut, feedZ, 3);
                        EmitArcSegments(ctx, inCx, inCy, lUse, inSA, inSweep, zCut, zCut, feedEntry, 12, 3, useG02);
                    }
                    EmitCutXY(ctx, ax1, ay1, feedXY, 1);

                    double outCx = ax1 + freeNx * lUse;
                    double outCy = ay1 + freeNy * lUse;
                    double outEx = ax1 + tx * lUse + freeNx * lUse;
                    double outEy = ay1 + ty * lUse + freeNy * lUse;
                    double outSA = Math.Atan2(ay1 - outCy, ax1 - outCx);
                    double outEA = Math.Atan2(outEy - outCy, outEx - outCx);
                    double outSweep = outEA - outSA;
                    while (outSweep > Math.PI) outSweep -= 2.0 * Math.PI;
                    while (outSweep < -Math.PI) outSweep += 2.0 * Math.PI;
                    EmitArcSegments(ctx, outCx, outCy, lUse, outSA, outSweep, zCut, zCut, feedEntry, 12, 3, useG02);
                }
                else if (leadType == 1)
                {
                    double sx = ax0 - tx * lUse;
                    double sy = ay0 - ty * lUse;
                    double ex = ax1 + tx * lUse;
                    double ey = ay1 + ty * lUse;
                    EmitRapidXY(ctx, sx, sy);
                    EmitRapidZ(ctx, appZ);
                    if (entryZ == 1)
                    {
                        EmitCutZ(ctx, appZ, feedZ, 3);
                        EmitCutXYZ(ctx, ax0, ay0, zCut, feedEntry, 3);
                    }
                    else
                    {
                        EmitCutZ(ctx, zCut, feedZ, 3);
                        EmitCutXY(ctx, ax0, ay0, feedEntry, 3);
                    }
                    EmitCutXY(ctx, ax1, ay1, feedXY, 1);
                    EmitCutXY(ctx, ex, ey, feedEntry, 3);
                }
                else
                {
                    EmitRapidXY(ctx, ax0, ay0);
                    EmitRapidZ(ctx, appZ);
                    if (entryZ == 1)
                    {
                        EmitCutZ(ctx, appZ, feedZ, 3);
                        double rx = ax0 + tx * Math.Min(len * 0.3, Math.Max(1.0, lUse));
                        double ry = ay0 + ty * Math.Min(len * 0.3, Math.Max(1.0, lUse));
                        EmitCutXYZ(ctx, rx, ry, zCut, feedEntry, 3);
                    }
                    else
                    {
                        EmitCutZ(ctx, zCut, feedZ, 3);
                    }
                    EmitCutXY(ctx, ax1, ay1, feedXY, 1);
                }
            }
            else if (geom == 5)
            {
                List<ScanPoint> raw = new List<ScanPoint>();
                bool usedOpContour = false;
                bool opContourClosed = op.ChamferScanClosed;
                if (op.Contour != null && op.Contour.Vertices != null && op.Contour.Vertices.Count >= 2 &&
                    (op.ParentOpId > 0 || op.SelectedContourFeatureId < 0))
                {
                    List<PointF> disc = op.Contour.ToDiscretizedPoints(6.0);
                    double cOffX, cOffY;
                    op.GetEffectiveCenterOffset(ctx.Wp, out cOffX, out cOffY);
                    double sx = wpBaseX + cOffX;
                    double sy = wpBaseY + cOffY;
                    for (int i = 0; i < disc.Count; i++)
                        raw.Add(new ScanPoint("C" + i, sx + disc[i].X, sy + disc[i].Y, zTop, -1, "CONTOUR"));
                    usedOpContour = (raw.Count >= 2);
                    opContourClosed = op.Contour.Closed;
                }
                if (!usedOpContour)
                {
                    for (int i = 0; i < ctx.ScanPoints.Count; i++)
                    {
                        ScanPoint sp = ctx.ScanPoints[i];
                        if (op.SelectedContourFeatureId < 0 || sp.FeatureId == op.SelectedContourFeatureId)
                        {
                            double lx, ly;
                            InverseRotateXY(ctx, sp.X, sp.Y, out lx, out ly);
                            raw.Add(new ScanPoint(sp.Label, lx, ly, sp.Z, sp.FeatureId, sp.DirTag));
                        }
                    }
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
                if (clean.Count < 2)
                {
                    ctx.Sb.AppendLine("' NO SCAN CONTOUR: record >= 2 points in ScanForm");
                    ctx.StatusText = "Нет точек контура из «Обмера» (минимум 2 точки)";
                    return;
                }

                bool closed = (usedOpContour ? opContourClosed : op.ChamferScanClosed) && (clean.Count >= 3);
                for (int i = 1; i < clean.Count; i++)
                    AddPreviewSeg(ctx, clean[i - 1].X, clean[i - 1].Y, zTop, clean[i].X, clean[i].Y, zTop, 2);
                if (closed)
                    AddPreviewSeg(ctx, clean[clean.Count - 1].X, clean[clean.Count - 1].Y, zTop, clean[0].X, clean[0].Y, zTop, 2);

                ctx.MaxCutDepth = Math.Max(ctx.MaxCutDepth, cSize + extraZ);
                List<PointF> path = ComputeOffsetContour(clean, closed, op.ChamferScanSide, offset);
                if (closed)
                {
                    bool ccw = (op.ChamferScanSide == 1) ? climb : !climb;
                    ExecuteClosedPolyWithStrategy(ctx, path, zTop, zCut, appZ, feedXY, feedZ, feedEntry, leadSize, rampDeg, overlap, entryZ, leadType, ccw, (op.ChamferScanSide == 1), useG02);
                }
                else
                {
                    EmitRapidXY(ctx, path[0].X, path[0].Y);
                    EmitRapidZ(ctx, appZ);
                    EmitCutZ(ctx, zCut, feedZ, 3);
                    for (int i = 1; i < path.Count; i++) EmitCutXY(ctx, path[i].X, path[i].Y, feedXY, 1);
                }
                EmitRapidZ(ctx, safeZ);
                ctx.StatusText = "Фаска 45° по контуру (" + clean.Count + " т.)";
                return;
            }
            else if (geom == 6)
            {
                List<int> wantedIds = op.SelectedCmmFeatureIds ?? new List<int>();
                int doneCount = 0;
                for (int fi = 0; fi < ctx.Features.Count; fi++)
                {
                    MeasuredFeature hf = ctx.Features[fi];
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
                        double lcx, lcy;
                        InverseRotateXY(ctx, hf.CenterX, hf.CenterY, out lcx, out lcy);
                        EmitPartCirclePreview(ctx, lcx, lcy, rPart, 48, hzTop);
                        AppendLineSafe(ctx.Sb, "' CIRCLE #" + hf.Id + " D=" + FmtM(hf.Diameter));
                        EmitRapidZ(ctx, localSafeZ);

                        if (hf.IsInternal)
                        {
                            EmitRapidXY(ctx, lcx, lcy);
                            EmitRapidZ(ctx, hzApp);
                            EmitCutZ(ctx, hzCut, feedZ, 3);
                            EmitCutXY(ctx, lcx + rPath, lcy, feedEntry, 3);
                            double sweepSign = climb ? 1.0 : -1.0;
                            EmitArcSegments(ctx, lcx, lcy, rPath, 0.0, sweepSign * 2.0 * Math.PI, hzCut, hzCut, feedXY, 48, 1, useG02);
                            EmitCutXY(ctx, lcx, lcy, feedEntry, 3);
                        }
                        else
                        {
                            double startX = lcx + rPath + Math.Max(1.0, leadSize);
                            EmitRapidXY(ctx, startX, lcy);
                            EmitRapidZ(ctx, hzApp);
                            EmitCutZ(ctx, hzCut, feedZ, 3);
                            EmitCutXY(ctx, lcx + rPath, lcy, feedEntry, 3);
                            double sweepSign = climb ? -1.0 : 1.0;
                            EmitArcSegments(ctx, lcx, lcy, rPath, 0.0, sweepSign * 2.0 * Math.PI, hzCut, hzCut, feedXY, 48, 1, useG02);
                            EmitCutXY(ctx, startX, lcy, feedEntry, 3);
                        }
                        EmitRapidZ(ctx, safeZ);
                    }
                    else if (hf.Kind == 1)
                    {
                        List<ScanPoint> rectPts = new List<ScanPoint>(4);
                        if (hf.Corners != null && hf.Corners.Count == 4)
                        {
                            for (int ci = 0; ci < 4; ci++)
                            {
                                double lx, ly;
                                InverseRotateXY(ctx, hf.Corners[ci].X, hf.Corners[ci].Y, out lx, out ly);
                                rectPts.Add(new ScanPoint("C" + ci, lx, ly, hzTop, hf.Id, "CRN"));
                            }
                        }
                        else
                        {
                            double rwx = (hf.WidthX > 0.05) ? hf.WidthX : Math.Max(0.1, hf.MaxX - hf.MinX);
                            double rwy = (hf.WidthY > 0.05) ? hf.WidthY : Math.Max(0.1, hf.MaxY - hf.MinY);
                            double hx = rwx * 0.5, hy = rwy * 0.5;
                            double aRad = hf.AngleDeg * Math.PI / 180.0;
                            double ca = Math.Cos(aRad), sa = Math.Sin(aRad);
                            double[] clx = new double[] { -hx, hx, hx, -hx };
                            double[] cly = new double[] { -hy, -hy, hy, hy };
                            for (int ci = 0; ci < 4; ci++)
                            {
                                double gx = hf.CenterX + clx[ci] * ca - cly[ci] * sa;
                                double gy = hf.CenterY + clx[ci] * sa + cly[ci] * ca;
                                double lx, ly;
                                InverseRotateXY(ctx, gx, gy, out lx, out ly);
                                rectPts.Add(new ScanPoint("C" + ci, lx, ly, hzTop, hf.Id, "CRN"));
                            }
                        }

                        double e0 = Math.Sqrt((rectPts[1].X - rectPts[0].X) * (rectPts[1].X - rectPts[0].X) + (rectPts[1].Y - rectPts[0].Y) * (rectPts[1].Y - rectPts[0].Y));
                        double e1 = Math.Sqrt((rectPts[2].X - rectPts[1].X) * (rectPts[2].X - rectPts[1].X) + (rectPts[2].Y - rectPts[1].Y) * (rectPts[2].Y - rectPts[1].Y));
                        if (hf.IsInternal && (e0 <= offset * 2.0 + 0.1 || e1 <= offset * 2.0 + 0.1)) continue;

                        for (int ci = 0; ci < 4; ci++)
                        {
                            int nxt = (ci + 1) % 4;
                            AddPreviewSeg(ctx, rectPts[ci].X, rectPts[ci].Y, hzTop, rectPts[nxt].X, rectPts[nxt].Y, hzTop, 2);
                        }

                        List<PointF> offPoly = ComputeOffsetContour(rectPts, true, hf.IsInternal ? 1 : 0, offset);
                        if (offPoly.Count < 4) continue;

                        doneCount++;
                        AppendLineSafe(ctx.Sb, "' RECT #" + hf.Id + (hf.IsInternal ? " [POCKET]" : " [OUTER]"));
                        List<PointF> poly = new List<PointF>();
                        if (hf.IsInternal)
                        {
                            // NX CAM safe pocket entry: start at midpoint of edge 0
                            float midX = (offPoly[0].X + offPoly[1].X) * 0.5F;
                            float midY = (offPoly[0].Y + offPoly[1].Y) * 0.5F;
                            poly.Add(new PointF(midX, midY));
                            poly.Add(offPoly[1]);
                            poly.Add(offPoly[2]);
                            poly.Add(offPoly[3]);
                            poly.Add(offPoly[0]);
                        }
                        else
                        {
                            for (int ci = 0; ci < 4; ci++) poly.Add(offPoly[ci]);
                        }
                        bool ccw = hf.IsInternal ? climb : !climb;
                        ExecuteClosedPolyWithStrategy(ctx, poly, hzTop, hzCut, hzApp, feedXY, feedZ, feedEntry, leadSize, rampDeg, overlap, entryZ, leadType, ccw, hf.IsInternal, useG02);
                        EmitRapidZ(ctx, localSafeZ);
                    }
                    else if (hf.Kind == 3)
                    {
                        List<ScanPoint> raw = new List<ScanPoint>();
                        for (int pi = 0; pi < ctx.ScanPoints.Count; pi++)
                        {
                            ScanPoint sp = ctx.ScanPoints[pi];
                            if (sp.FeatureId == hf.Id && sp.DirTag != "Z-")
                            {
                                double plx, ply;
                                InverseRotateXY(ctx, sp.X, sp.Y, out plx, out ply);
                                raw.Add(new ScanPoint(sp.Label, plx, ply, sp.Z, sp.FeatureId, sp.DirTag));
                            }
                        }
                        if (raw.Count < 3) continue;
                        doneCount++;
                        for (int i = 1; i < raw.Count; i++)
                            AddPreviewSeg(ctx, raw[i - 1].X, raw[i - 1].Y, hzTop, raw[i].X, raw[i].Y, hzTop, 2);
                        List<PointF> path = ComputeOffsetContour(raw, true, hf.IsInternal ? 1 : 0, offset);
                        bool ccw = hf.IsInternal ? climb : !climb;
                        EmitRapidZ(ctx, localSafeZ);
                        ExecuteClosedPolyWithStrategy(ctx, path, hzTop, hzCut, hzApp, feedXY, feedZ, feedEntry, leadSize, rampDeg, overlap, entryZ, leadType, ccw, hf.IsInternal, useG02);
                        EmitRapidZ(ctx, localSafeZ);
                    }
                }
                if (doneCount == 0)
                {
                    ctx.StatusText = "Отметьте галочками нужные элементы из КИМ!";
                    return;
                }
                ctx.MaxCutDepth = Math.Max(ctx.MaxCutDepth, cSize + extraZ);
                ctx.StatusText = "Фаска 45° из КИМ: элементов " + doneCount;
                return;
            }
            else if (geom == 7)
            {
                double slotLen = Math.Max(1.0, op.SlotLength);
                double slotW = Math.Max(0.5, op.SlotWidth);
                if (slotLen + 1e-4 < slotW)
                {
                    ctx.Sb.AppendLine("' ERROR: Slot length must be >= slot width for chamfer");
                    ctx.StatusText = "Ошибка: длина паза должна быть >= ширины!";
                    return;
                }
                double angRad = op.SlotAngleDeg * Math.PI / 180.0;
                double ux = Math.Cos(angRad);
                double uy = Math.Sin(angRad);
                double nx = -uy;
                double ny = ux;
                double lCc = Math.Max(0.0, slotLen - slotW);
                bool centerOrigin = (op.OriginMode == 0 || op.FeatureAnchor != 4);
                double cx = centerOrigin ? baseX : (baseX + ux * (slotLen * 0.5));
                double cy = centerOrigin ? baseY : (baseY + uy * (slotLen * 0.5));
                double p1x = cx - ux * (lCc * 0.5);
                double p1y = cy - uy * (lCc * 0.5);
                double p2x = cx + ux * (lCc * 0.5);
                double p2y = cy + uy * (lCc * 0.5);
                double rSlot = slotW * 0.5;
                double rPath = rSlot - offset;
                ctx.MaxCutDepth = Math.Max(ctx.MaxCutDepth, cSize + extraZ);

                if (lCc < 1e-4)
                {
                    EmitPartCirclePreview(ctx, cx, cy, rSlot, 48, zTop);
                }
                else
                {
                    AddPreviewSeg(ctx, p1x - nx * rSlot, p1y - ny * rSlot, zTop, p2x - nx * rSlot, p2y - ny * rSlot, zTop, 2);
                    AddPreviewSeg(ctx, p2x + nx * rSlot, p2y + ny * rSlot, zTop, p1x + nx * rSlot, p1y + ny * rSlot, zTop, 2);
                    double a2Start = Math.Atan2(-ny, -nx);
                    for (int k = 0; k < 24; k++)
                    {
                        double a0 = a2Start + Math.PI * k / 24.0;
                        double a1 = a2Start + Math.PI * (k + 1) / 24.0;
                        AddPreviewSeg(ctx, p2x + rSlot * Math.Cos(a0), p2y + rSlot * Math.Sin(a0), zTop,
                                           p2x + rSlot * Math.Cos(a1), p2y + rSlot * Math.Sin(a1), zTop, 2);
                    }
                    double a1Start = Math.Atan2(ny, nx);
                    for (int k = 0; k < 24; k++)
                    {
                        double a0 = a1Start + Math.PI * k / 24.0;
                        double a1 = a1Start + Math.PI * (k + 1) / 24.0;
                        AddPreviewSeg(ctx, p1x + rSlot * Math.Cos(a0), p1y + rSlot * Math.Sin(a0), zTop,
                                           p1x + rSlot * Math.Cos(a1), p1y + rSlot * Math.Sin(a1), zTop, 2);
                    }
                }

                if (rPath <= 0.1)
                {
                    ctx.Sb.AppendLine("' ERROR: Slot too small for chamfer offset");
                    ctx.StatusText = "Ошибка: паз слишком узок для фаски!";
                    return;
                }

                double sx = climb ? (p1x - nx * rPath) : (p1x + nx * rPath);
                double sy = climb ? (p1y - ny * rPath) : (p1y + ny * rPath);
                if (lCc < 1e-4)
                {
                    double sweepSign = climb ? 1.0 : -1.0;
                    EmitRapidZ(ctx, safeZ);
                    EmitRapidXY(ctx, cx, cy);
                    EmitRapidZ(ctx, appZ);
                    EmitCutZ(ctx, zCut, feedZ, 3);
                    EmitCutXY(ctx, cx + rPath, cy, feedEntry, 3);
                    EmitArcSegments(ctx, cx, cy, rPath, 0.0, sweepSign * 2.0 * Math.PI, zCut, zCut, feedXY, 64, 1, useG02);
                    EmitCutXY(ctx, cx, cy, feedEntry, 3);
                }
                else
                {
                    EmitRapidZ(ctx, safeZ);
                    EmitRapidXY(ctx, p1x, p1y);
                    EmitRapidZ(ctx, appZ);
                    EmitCutZ(ctx, zCut, feedZ, 3);
                    EmitCutXY(ctx, sx, sy, feedEntry, 3);
                    EmitSlotStadiumLoop(ctx, p1x, p1y, p2x, p2y, nx, ny, rPath, zCut, feedXY, climb, useG02);
                    EmitCutXY(ctx, p1x, p1y, feedEntry, 3);
                }
                EmitRapidZ(ctx, safeZ);
                ctx.StatusText = string.Format(CultureInfo.InvariantCulture, "Фаска 45° по пазу {0:0.#}×{1:0.#} C={2:0.##}", slotLen, slotW, cSize);
                return;
            }
            else if (geom == 8)
            {
                double slotLen = Math.Max(1.0, op.SlotLength);
                double slotW = Math.Max(0.5, op.SlotWidth);
                if (slotLen + 1e-4 < slotW)
                {
                    ctx.Sb.AppendLine("' ERROR: Slot length must be >= slot width for outer chamfer");
                    ctx.StatusText = "Ошибка: длина паза должна быть >= ширины!";
                    return;
                }
                double angRad = op.SlotAngleDeg * Math.PI / 180.0;
                double ux = Math.Cos(angRad);
                double uy = Math.Sin(angRad);
                double nx = -uy;
                double ny = ux;
                double lCc = Math.Max(0.0, slotLen - slotW);
                bool centerOrigin = (op.OriginMode == 0 || op.FeatureAnchor != 4);
                double cx = centerOrigin ? baseX : (baseX + ux * (slotLen * 0.5));
                double cy = centerOrigin ? baseY : (baseY + uy * (slotLen * 0.5));
                double p1x = cx - ux * (lCc * 0.5);
                double p1y = cy - uy * (lCc * 0.5);
                double p2x = cx + ux * (lCc * 0.5);
                double p2y = cy + uy * (lCc * 0.5);
                double rSlot = slotW * 0.5;
                double rPath = rSlot + offset;
                ctx.MaxCutDepth = Math.Max(ctx.MaxCutDepth, cSize + extraZ);

                if (lCc < 1e-4)
                {
                    EmitPartCirclePreview(ctx, cx, cy, rSlot, 48, zTop);
                }
                else
                {
                    AddPreviewSeg(ctx, p1x - nx * rSlot, p1y - ny * rSlot, zTop, p2x - nx * rSlot, p2y - ny * rSlot, zTop, 2);
                    AddPreviewSeg(ctx, p2x + nx * rSlot, p2y + ny * rSlot, zTop, p1x + nx * rSlot, p1y + ny * rSlot, zTop, 2);
                    double a2Start = Math.Atan2(-ny, -nx);
                    for (int k = 0; k < 24; k++)
                    {
                        double a0 = a2Start + Math.PI * k / 24.0;
                        double a1 = a2Start + Math.PI * (k + 1) / 24.0;
                        AddPreviewSeg(ctx, p2x + rSlot * Math.Cos(a0), p2y + rSlot * Math.Sin(a0), zTop,
                                           p2x + rSlot * Math.Cos(a1), p2y + rSlot * Math.Sin(a1), zTop, 2);
                    }
                    double a1Start = Math.Atan2(ny, nx);
                    for (int k = 0; k < 24; k++)
                    {
                        double a0 = a1Start + Math.PI * k / 24.0;
                        double a1 = a1Start + Math.PI * (k + 1) / 24.0;
                        AddPreviewSeg(ctx, p1x + rSlot * Math.Cos(a0), p1y + rSlot * Math.Sin(a0), zTop,
                                           p1x + rSlot * Math.Cos(a1), p1y + rSlot * Math.Sin(a1), zTop, 2);
                    }
                }

                // External cut: climb = CW (false), conventional = CCW (true)
                bool ccw = !climb;
                if (lCc < 1e-4)
                {
                    double sweepSign = ccw ? 1.0 : -1.0;
                    double startX = cx + rPath + Math.Max(1.0, leadSize);
                    EmitRapidZ(ctx, safeZ);
                    EmitRapidXY(ctx, startX, cy);
                    EmitRapidZ(ctx, appZ);
                    EmitCutZ(ctx, zCut, feedZ, 3);
                    EmitCutXY(ctx, cx + rPath, cy, feedEntry, 3);
                    EmitArcSegments(ctx, cx, cy, rPath, 0.0, sweepSign * 2.0 * Math.PI, zCut, zCut, feedXY, 64, 1, useG02);
                    EmitCutXY(ctx, startX, cy, feedEntry, 3);
                }
                else
                {
                    double sx = ccw ? (p1x - nx * rPath) : (p1x + nx * rPath);
                    double sy = ccw ? (p1y - ny * rPath) : (p1y + ny * rPath);
                    double leadOutX = ccw ? (p1x - nx * (rPath + leadSize)) : (p1x + nx * (rPath + leadSize));
                    double leadOutY = ccw ? (p1y - ny * (rPath + leadSize)) : (p1y + ny * (rPath + leadSize));
                    EmitRapidZ(ctx, safeZ);
                    EmitRapidXY(ctx, leadOutX, leadOutY);
                    EmitRapidZ(ctx, appZ);
                    EmitCutZ(ctx, zCut, feedZ, 3);
                    EmitCutXY(ctx, sx, sy, feedEntry, 3);
                    EmitSlotStadiumLoop(ctx, p1x, p1y, p2x, p2y, nx, ny, rPath, zCut, feedXY, ccw, useG02);
                    EmitCutXY(ctx, leadOutX, leadOutY, feedEntry, 3);
                }
                EmitRapidZ(ctx, safeZ);
                ctx.StatusText = string.Format(CultureInfo.InvariantCulture, "Внеш. фаска 45° паза {0:0.#}×{1:0.#} C={2:0.##}", slotLen, slotW, cSize);
                return;
            }

            EmitRapidZ(ctx, safeZ);
            ctx.StatusText = "Фаска 45° готова (NcStudio G-код проверен)";
        }

        // === OPERATION 2: FACE MILL ===
        private static void GenerateFaceMill(
            GenContext ctx, CamOperation op, double wpBaseX, double wpBaseY, double zTop,
            double feedXY, double feedZ, double feedEntry, double rampDeg, double safeZ, double appZ)
        {
            double offCx, offCy;
            op.GetEffectiveCenterOffset(ctx.Wp, out offCx, out offCy);
            double baseX = wpBaseX + offCx;
            double baseY = wpBaseY + offCy;
            double wx = Math.Max(1.0, op.WidthX);
            double wy = Math.Max(1.0, op.WidthY);
            double toolD = Math.Max(1.0, op.ToolD);
            ctx.CutToolD = toolD;
            double stepPct = Math.Max(10.0, Math.Min(95.0, op.StepPct));
            double totalZ = Math.Max(0.05, op.Depth);
            double passZ = Math.Max(0.05, op.PassZ);
            double overX = Math.Max(0.0, op.OverX);
            double overY = Math.Max(0.0, op.OverY);

            bool centerOrigin = (op.OriginMode == 0 || op.FeatureAnchor != 4);
            double x0 = centerOrigin ? (baseX - wx * 0.5) : baseX;
            double x1 = centerOrigin ? (baseX + wx * 0.5) : (baseX + wx);
            double y0 = centerOrigin ? (baseY - wy * 0.5) : baseY;
            double y1 = centerOrigin ? (baseY + wy * 0.5) : (baseY + wy);

            AddPreviewSeg(ctx, x0, y0, zTop, x1, y0, zTop, 2);
            AddPreviewSeg(ctx, x1, y0, zTop, x1, y1, zTop, 2);
            AddPreviewSeg(ctx, x1, y1, zTop, x0, y1, zTop, 2);
            AddPreviewSeg(ctx, x0, y1, zTop, x0, y0, zTop, 2);
            ctx.StockKind = 1; ctx.StockX0 = x0; ctx.StockY0 = y0; ctx.StockX1 = x1; ctx.StockY1 = y1;
            ctx.MaxCutDepth = Math.Max(ctx.MaxCutDepth, totalZ);

            double stepY = Math.Max(0.5, toolD * stepPct / 100.0);
            int zPasses = Math.Max(1, (int)Math.Ceiling(totalZ / passZ - 1e-6));
            double dz = totalZ / zPasses;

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

            int entryZ = op.EntryZ;
            int leadType = op.LeadType;
            double leadSize = Math.Max(0.5, op.LeadSize);
            bool useG02 = op.UseG02G03;

            ctx.Sb.AppendLine("' FACE MILL " + FmtM(wx) + "x" + FmtM(wy) + " D=" + FmtM(toolD) + " OVERX=" + FmtM(overX) + " OVERY=" + FmtM(overY) + " ENTRY=" + entryZ + " LEAD=" + leadType);
            for (int p = 1; p <= zPasses; p++)
            {
                double curZ = zTop - dz * p;
                ctx.Sb.AppendLine("' Z PASS " + p + " Z=" + FmtM(curZ));

                if (leadType == 0)
                {
                    if (entryZ == 2 && (sxRight - sxLeft) >= 1.0)
                    {
                        double rHelix = Math.Min(rTool * 0.4, Math.Max(0.5, (sxRight - sxLeft) * 0.25));
                        double hCx = Math.Min(sxRight - rHelix, sxLeft + rHelix);
                        EmitRapidXY(ctx, hCx + rHelix, ys[0]);
                        EmitRapidZ(ctx, appZ);
                        EmitArcSegments(ctx, hCx, ys[0], rHelix, 0.0, 2.0 * Math.PI, appZ, curZ, feedEntry, 36, 3, useG02);
                        EmitCutXY(ctx, sxLeft, ys[0], feedEntry, 3);
                    }
                    else
                    {
                        double maxInR = Math.Max(0.5, Math.Min(rTool + overX, rTool + overY));
                        double rIn = Math.Min(leadSize, maxInR);
                        double inCx = sxLeft;
                        double inCy = ys[0] - rIn;
                        double inSx = sxLeft - rIn;
                        double inSy = ys[0] - rIn;
                        EmitRapidXY(ctx, inSx, inSy);
                        EmitRapidZ(ctx, appZ);
                        if (entryZ == 1 && (sxRight - sxLeft) >= 2.0)
                        {
                            double zMid = (appZ + curZ) * 0.5;
                            EmitArcSegments(ctx, inCx, inCy, rIn, Math.PI, -Math.PI * 0.5, appZ, zMid, feedEntry, 12, 3, useG02);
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
                                EmitCutXYZ(ctx, sxLeft + rampLen, ys[0], curZ, feedEntry, 3);
                                EmitCutXY(ctx, sxLeft, ys[0], feedXY, 1);
                            }
                            else
                            {
                                EmitCutZ(ctx, curZ, feedZ, 3);
                            }
                        }
                        else
                        {
                            EmitCutZ(ctx, curZ, feedZ, 3);
                            EmitArcSegments(ctx, inCx, inCy, rIn, Math.PI, -Math.PI * 0.5, curZ, curZ, feedEntry, 12, 3, useG02);
                        }
                    }
                }
                else if (leadType == 1)
                {
                    if (entryZ == 2 && (sxRight - sxLeft) >= 1.0)
                    {
                        double rHelix = Math.Min(rTool * 0.4, Math.Max(0.5, (sxRight - sxLeft) * 0.25));
                        double hCx = Math.Min(sxRight - rHelix, sxLeft + rHelix);
                        EmitRapidXY(ctx, hCx + rHelix, ys[0]);
                        EmitRapidZ(ctx, appZ);
                        EmitArcSegments(ctx, hCx, ys[0], rHelix, 0.0, 2.0 * Math.PI, appZ, curZ, feedEntry, 36, 3, useG02);
                        EmitCutXY(ctx, sxLeft, ys[0], feedEntry, 3);
                    }
                    else
                    {
                        EmitRapidXY(ctx, sxLeft - leadSize, ys[0]);
                        EmitRapidZ(ctx, appZ);
                        if (entryZ == 1 && (sxRight - sxLeft) >= 2.0)
                        {
                            EmitCutZ(ctx, appZ, feedZ, 3);
                            EmitCutXYZ(ctx, sxLeft, ys[0], curZ, feedEntry, 3);
                        }
                        else
                        {
                            EmitCutZ(ctx, curZ, feedZ, 3);
                            EmitCutXY(ctx, sxLeft, ys[0], feedEntry, 3);
                        }
                    }
                }
                else
                {
                    EmitRapidXY(ctx, sxLeft, ys[0]);
                    EmitRapidZ(ctx, appZ);
                    if (entryZ == 1 && (sxRight - sxLeft) >= 2.0)
                    {
                        double rampLen = Math.Min(sxRight - sxLeft, Math.Max(2.0, (appZ - curZ) / Math.Tan(Math.Max(0.5, rampDeg) * Math.PI / 180.0)));
                        double xRampEnd = sxLeft + rampLen;
                        EmitCutXYZ(ctx, xRampEnd, ys[0], curZ, feedEntry, 3);
                        if (overX < toolD && rampLen > 0.1)
                            EmitCutXY(ctx, sxLeft, ys[0], feedXY, 1);
                    }
                    else if (entryZ == 2 && (sxRight - sxLeft) >= 1.0)
                    {
                        double rHelix = Math.Min(rTool * 0.4, Math.Max(0.5, (sxRight - sxLeft) * 0.25));
                        double hCx = Math.Min(sxRight - rHelix, sxLeft + rHelix);
                        double hCy = ys[0];
                        EmitRapidXY(ctx, hCx + rHelix, hCy);
                        EmitArcSegments(ctx, hCx, hCy, rHelix, 0.0, 2.0 * Math.PI, appZ, curZ, feedEntry, 36, 3, useG02);
                        EmitCutXY(ctx, sxLeft, ys[0], feedEntry, 3);
                    }
                    else
                    {
                        EmitCutZ(ctx, curZ, feedZ, 3);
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
                            EmitArcSegments(ctx, ctx.CurX, midY, rTurn, sA, sw, curZ, curZ, feedXY, 16, 1, useG02);
                        }
                        else
                        {
                            EmitCutXY(ctx, ctx.CurX, yPos, feedXY, 1);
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
                    EmitCutXY(ctx, targetX, yPos, feedXY, 1);
                }

                if (leadType == 0)
                {
                    bool endedRight = ((ys.Count - 1) % 2 == 0);
                    double dirX = endedRight ? 1.0 : -1.0;
                    double maxOutR = Math.Max(0.5, Math.Min(rTool + overX, rTool + overY));
                    double rOut = Math.Min(leadSize, maxOutR);
                    double outCx = ctx.CurX;
                    double outCy = ctx.CurY + rOut;
                    double outStartA = -Math.PI * 0.5;
                    double outSweep = (dirX > 0) ? (Math.PI * 0.5) : (-Math.PI * 0.5);
                    EmitArcSegments(ctx, outCx, outCy, rOut, outStartA, outSweep, curZ, curZ, feedEntry, 12, 3, useG02);
                }
                else if (leadType == 1)
                {
                    bool endedRight = ((ys.Count - 1) % 2 == 0);
                    double dirX = endedRight ? 1.0 : -1.0;
                    EmitCutXY(ctx, ctx.CurX + dirX * leadSize, ctx.CurY, feedEntry, 3);
                }

                if (p < zPasses)
                    EmitRapidZ(ctx, safeZ);
            }
            EmitRapidZ(ctx, safeZ);
            ctx.StatusText = string.Format(CultureInfo.InvariantCulture,
                "Торцовка: {0} проходов по Z, {1} строк по Y", zPasses, ys.Count);
        }

        // === OPERATION 3: HOLES (SINGLE / GRID / CIRCLE; HELICAL OR PECK) ===
        private static void GenerateHoles(
            GenContext ctx, CamOperation op, double wpBaseX, double wpBaseY, double zTop,
            double feedXY, double feedZ, double feedEntry, double safeZ, double appZ)
        {
            double offCx, offCy;
            op.GetEffectiveCenterOffset(ctx.Wp, out offCx, out offCy);
            double baseX = wpBaseX + offCx;
            double baseY = wpBaseY + offCy;
            double holeD = Math.Max(0.5, op.HoleD);
            double depth = Math.Max(0.1, op.Depth);
            double toolD = Math.Max(0.5, op.ToolD);
            ctx.CutToolD = toolD;
            ctx.MaxCutDepth = Math.Max(ctx.MaxCutDepth, depth);

            List<PointF> centers = new List<PointF>();
            if (op.Kind == CamOpKind.HoleSingle)
            {
                centers.Add(new PointF((float)baseX, (float)baseY));
            }
            else if (op.Kind == CamOpKind.HoleGrid)
            {
                if (op.CountX < 1 || op.CountY < 1 || op.CountX > 200 || op.CountY > 200 ||
                    (op.CountX > 1 && Math.Abs(op.StepX) < 0.01) ||
                    (op.CountY > 1 && Math.Abs(op.StepY) < 0.01))
                {
                    ctx.Sb.AppendLine("' ERROR: Invalid HoleGrid parameters [CountX/Y 1..200, Step >= 0.01]");
                    ctx.StatusText = "Ошибка: некорректные параметры сетки отверстий!";
                    return;
                }
                double gx0 = (op.FeatureAnchor == 4) ? baseX : (baseX - (op.CountX - 1) * op.StepX * 0.5);
                double gy0 = (op.FeatureAnchor == 4) ? baseY : (baseY - (op.CountY - 1) * op.StepY * 0.5);
                for (int iy = 0; iy < op.CountY; iy++)
                {
                    for (int ix = 0; ix < op.CountX; ix++)
                    {
                        centers.Add(new PointF((float)(gx0 + ix * op.StepX), (float)(gy0 + iy * op.StepY)));
                    }
                }
            }
            else
            {
                if (op.CircleCount < 1 || op.CircleCount > 360 || op.CircleDiameter <= 0.05)
                {
                    ctx.Sb.AppendLine("' ERROR: Invalid HoleCircle parameters [Count 1..360, CircleDiameter > 0.05]");
                    ctx.StatusText = "Ошибка: некорректные параметры отверстий по кругу!";
                    return;
                }
                double rc = op.CircleDiameter * 0.5;
                double stepDeg = op.FullCircle ? (360.0 / op.CircleCount) : op.StepAngleDeg;
                for (int i = 0; i < op.CircleCount; i++)
                {
                    double aRad = (op.StartAngleDeg + i * stepDeg) * Math.PI / 180.0;
                    centers.Add(new PointF((float)(baseX + rc * Math.Cos(aRad)), (float)(baseY + rc * Math.Sin(aRad))));
                }
            }

            if (op.HoleMode == 1)
            {
                // Peck Drill (pure G00/G01, NO G81/G83)
                double peckZ = op.PeckZ;
                if (holeD < toolD - 0.05 || peckZ < 0.1)
                {
                    ctx.Sb.AppendLine("' ERROR: Peck drill requires HoleD >= ToolD - 0.05 and PeckZ >= 0.1");
                    ctx.StatusText = "Ошибка: для сверления Peck нужно Øотв >= Øсверла и шаг Peck >= 0.1!";
                    return;
                }
                if (Math.Ceiling(depth / peckZ) > 5000)
                {
                    ctx.Sb.AppendLine("' ERROR: Peck pass count exceeds limit [5000]");
                    ctx.StatusText = "Ошибка: слишком много проходов сверления Peck!";
                    return;
                }
                ctx.Sb.AppendLine("' PECK DRILL N=" + centers.Count + " D=" + FmtM(holeD) + " TOOL=" + FmtM(toolD) + " DEPTH=" + FmtM(depth) + " PECK=" + FmtM(peckZ));
                for (int hi = 0; hi < centers.Count; hi++)
                {
                    double hx = centers[hi].X;
                    double hy = centers[hi].Y;
                    EmitPartCirclePreview(ctx, hx, hy, holeD * 0.5, 36, zTop);
                    if (ctx.StockKind == 0 && centers.Count == 1)
                    {
                        ctx.StockKind = 2; ctx.StockCx = hx; ctx.StockCy = hy; ctx.StockR = holeD * 0.5;
                    }
                    EmitRapidZ(ctx, safeZ);
                    EmitRapidXY(ctx, hx, hy);
                    EmitRapidZ(ctx, appZ);

                    double curD = 0.0;
                    while (curD < depth - 1e-6)
                    {
                        double nextD = Math.Min(depth, curD + peckZ);
                        double zTarget = zTop - nextD;
                        if (curD > 1e-4)
                        {
                            double rapidClearZ = Math.Min(appZ, zTop - curD + 0.5);
                            if (rapidClearZ < appZ - 1e-4)
                                EmitRapidZ(ctx, rapidClearZ);
                        }
                        EmitCutZ(ctx, zTarget, feedZ, 1);
                        if (nextD >= depth - 1e-6 && op.DwellMs > 0)
                        {
                            ctx.Sb.AppendLine("G04 P" + op.DwellMs.ToString(CultureInfo.InvariantCulture));
                            ctx.EstMinutes += (op.DwellMs / 1000.0) / 60.0;
                        }
                        EmitRapidZ(ctx, appZ);
                        curD = nextD;
                    }
                    EmitRapidZ(ctx, safeZ);
                }
                ctx.StatusText = string.Format(CultureInfo.InvariantCulture,
                    "Сверление Peck: {0} отв., глубина {1:0.##} мм, шаг {2:0.##} мм", centers.Count, depth, peckZ);
                return;
            }

            if (op.HoleMode == 2)
            {
                // Thread Milling (Helical bottom-up for RH internal / top-down for LH or external)
                double pitch = Math.Max(0.2, op.ThreadPitch);
                if (op.ThreadInternal && holeD <= toolD + 0.1)
                {
                    ctx.Sb.AppendLine("' ERROR: Internal thread mill requires HoleD > ToolD + 0.1");
                    ctx.StatusText = "Ошибка: для внутренней резьбы Øотв должен быть больше Øрезьбофрезы!";
                    return;
                }
                double rPathTm = op.ThreadInternal ? ((holeD - toolD) * 0.5) : ((holeD + toolD) * 0.5);
                double tmTurns = depth / pitch;
                if (tmTurns > 500.0)
                {
                    ctx.Sb.AppendLine("' ERROR: Thread pitch too small for depth [turns > 500]");
                    ctx.StatusText = "Ошибка: слишком много витков резьбы!";
                    return;
                }
                double tmSweepSign = op.ThreadRightHand ? 1.0 : -1.0;
                double leadR = Math.Max(0.2, rPathTm * 0.5);
                bool useG02Tm = op.UseG02G03;

                ctx.Sb.AppendLine("' THREAD MILL N=" + centers.Count + " D=" + FmtM(holeD) + " PITCH=" + FmtM(pitch) +
                    " DEPTH=" + FmtM(depth) + (op.ThreadRightHand ? " RH" : " LH") + (op.ThreadInternal ? " INT" : " EXT"));
                for (int hi = 0; hi < centers.Count; hi++)
                {
                    double hx = centers[hi].X;
                    double hy = centers[hi].Y;
                    EmitPartCirclePreview(ctx, hx, hy, holeD * 0.5, 48, zTop);
                    EmitRapidZ(ctx, safeZ);
                    double zBottom = zTop - depth;
                    double zStart = zBottom;
                    double zEnd = zTop;
                    int fullTurns = Math.Max(1, (int)Math.Ceiling(tmTurns - 1e-6));
                    double totalSweep = tmSweepSign * 2.0 * Math.PI * tmTurns;
                    double endA = totalSweep;

                    if (op.ThreadInternal)
                    {
                        EmitRapidXY(ctx, hx, hy);
                        EmitRapidZ(ctx, appZ);
                        EmitCutZ(ctx, zStart, feedZ, 3);

                        // Arc lead-in from center to (hx + rPathTm, hy), tangent to thread helix
                        double leadCx = hx + rPathTm - leadR;
                        EmitCutXY(ctx, hx + rPathTm - 2.0 * leadR, hy, feedEntry, 3);
                        EmitArcSegments(ctx, leadCx, hy, leadR, Math.PI, tmSweepSign * Math.PI, zStart, zStart, feedEntry, 12, 3, useG02Tm);

                        // Helical thread passes
                        EmitArcSegments(ctx, hx, hy, rPathTm, 0.0, totalSweep, zStart, zEnd, feedXY, Math.Max(24, fullTurns * 24), 1, useG02Tm);

                        // Arc lead-out back to center
                        double loCx = hx + (rPathTm - leadR) * Math.Cos(endA);
                        double loCy = hy + (rPathTm - leadR) * Math.Sin(endA);
                        EmitArcSegments(ctx, loCx, loCy, leadR, endA, tmSweepSign * Math.PI, zEnd, zEnd, feedEntry, 12, 3, useG02Tm);
                        EmitCutXY(ctx, hx, hy, feedEntry, 3);
                    }
                    else
                    {
                        // External thread: plunge and retract strictly outside the boss
                        double extStartX = hx + rPathTm + 2.0 * leadR;
                        EmitRapidXY(ctx, extStartX, hy);
                        EmitRapidZ(ctx, appZ);
                        EmitCutZ(ctx, zStart, feedZ, 3);

                        // Tangent arc lead-in from outside to (hx + rPathTm, hy)
                        double leadCx = hx + rPathTm + leadR;
                        EmitArcSegments(ctx, leadCx, hy, leadR, 0.0, -tmSweepSign * Math.PI, zStart, zStart, feedEntry, 12, 3, useG02Tm);

                        // Helical thread passes
                        EmitArcSegments(ctx, hx, hy, rPathTm, 0.0, totalSweep, zStart, zEnd, feedXY, Math.Max(24, fullTurns * 24), 1, useG02Tm);

                        // Tangent arc lead-out away from boss
                        double loCx = hx + (rPathTm + leadR) * Math.Cos(endA);
                        double loCy = hy + (rPathTm + leadR) * Math.Sin(endA);
                        EmitArcSegments(ctx, loCx, loCy, leadR, endA + Math.PI, -tmSweepSign * Math.PI, zEnd, zEnd, feedEntry, 12, 3, useG02Tm);
                    }
                    EmitRapidZ(ctx, safeZ);
                }
                ctx.StatusText = string.Format(CultureInfo.InvariantCulture,
                    "Резьбофреза {0}: {1} отв., Ø{2:0.##}, шаг {3:0.##} мм",
                    op.ThreadRightHand ? "RH" : "LH", centers.Count, holeD, pitch);
                return;
            }

            // Helical Bore
            if (holeD <= toolD + 0.1)
            {
                ctx.Sb.AppendLine("' ERROR: Hole diameter must be larger than tool diameter");
                ctx.StatusText = "Ошибка: диаметр отверстия должен быть больше фрезы!";
                return;
            }

            double pitchZ = Math.Max(0.05, op.PitchZ);
            bool spring = op.SpringPass;
            bool climb = op.ClimbCut;
            bool useG02 = op.UseG02G03;
            double rPath = (holeD - toolD) * 0.5;
            int entryZ = op.EntryZ;
            int leadType = op.LeadType;
            double rampDeg = Math.Max(0.5, Math.Min(45.0, op.RampDeg));
            double effPitch = pitchZ;
            if (entryZ == 1)
            {
                double maxDzByRamp = 2.0 * Math.PI * rPath * Math.Tan(rampDeg * Math.PI / 180.0);
                effPitch = Math.Min(pitchZ, Math.Max(0.05, maxDzByRamp));
            }
            int turns = Math.Max(1, (int)Math.Ceiling(depth / effPitch - 1e-6));
            if (turns > 5000)
            {
                ctx.Sb.AppendLine("' ERROR: Helical turn count exceeds limit [5000]");
                ctx.StatusText = "Ошибка: слишком много витков винтовой выборки!";
                return;
            }
            double dz = depth / turns;
            double sweepSign = climb ? 1.0 : -1.0;

            ctx.Sb.AppendLine("' HELICAL BORE N=" + centers.Count + " D=" + FmtM(holeD) + " TOOL=" + FmtM(toolD) + " DEPTH=" + FmtM(depth) + " ENTRY=" + entryZ + " LEAD=" + leadType);
            for (int hi = 0; hi < centers.Count; hi++)
            {
                double hx = centers[hi].X;
                double hy = centers[hi].Y;
                EmitPartCirclePreview(ctx, hx, hy, holeD * 0.5, 64, zTop);
                if (centers.Count == 1)
                {
                    ctx.StockKind = 2; ctx.StockCx = hx; ctx.StockCy = hy; ctx.StockR = holeD * 0.5;
                }

                EmitRapidZ(ctx, safeZ);
                if (entryZ == 0)
                {
                    EmitRapidXY(ctx, hx, hy);
                    EmitRapidZ(ctx, appZ);
                    for (int t = 1; t <= turns; t++)
                    {
                        double zE = zTop - dz * t;
                        if (leadType == 2 && t == 1)
                            EmitRapidXY(ctx, hx + rPath, hy);
                        EmitCutZ(ctx, zE, feedZ, 3);
                        if (leadType == 0 && rPath > 0.3)
                        {
                            double rArc = rPath * 0.5;
                            EmitArcSegments(ctx, hx + rArc, hy, rArc, Math.PI, climb ? Math.PI : -Math.PI, zE, zE, feedEntry, 18, 3, useG02);
                        }
                        else if (leadType != 2)
                        {
                            EmitCutXY(ctx, hx + rPath, hy, feedEntry, 3);
                        }
                        EmitArcSegments(ctx, hx, hy, rPath, 0.0, sweepSign * 2.0 * Math.PI, zE, zE, feedXY, 72, 1, useG02);
                        if (leadType != 2)
                            EmitCutXY(ctx, hx, hy, feedEntry, 3);
                    }
                }
                else
                {
                    if (leadType == 2)
                        EmitRapidXY(ctx, hx + rPath, hy);
                    else
                        EmitRapidXY(ctx, hx, hy);

                    EmitRapidZ(ctx, appZ);
                    EmitCutZ(ctx, zTop, feedZ, 3);

                    if (leadType == 0 && rPath > 0.3)
                    {
                        double rArc = rPath * 0.5;
                        EmitArcSegments(ctx, hx + rArc, hy, rArc, Math.PI, climb ? Math.PI : -Math.PI, zTop, zTop, feedEntry, 18, 3, useG02);
                    }
                    else if (leadType != 2)
                    {
                        EmitCutXY(ctx, hx + rPath, hy, feedEntry, 3);
                    }

                    for (int t = 1; t <= turns; t++)
                    {
                        double zS = zTop - dz * (t - 1);
                        double zE = zTop - dz * t;
                        EmitArcSegments(ctx, hx, hy, rPath, 0.0, sweepSign * 2.0 * Math.PI, zS, zE, feedXY, 72, (t == turns ? 1 : 3), useG02);
                    }
                    double zBot = zTop - depth;
                    if (spring)
                    {
                        EmitArcSegments(ctx, hx, hy, rPath, 0.0, sweepSign * 2.0 * Math.PI, zBot, zBot, feedXY, 72, 1, useG02);
                    }
                    if (leadType != 2)
                        EmitCutXY(ctx, hx, hy, feedEntry, 3);
                }
                EmitRapidZ(ctx, safeZ);
            }

            if (centers.Count == 1)
                ctx.StatusText = string.Format(CultureInfo.InvariantCulture,
                    "Спираль: {0} витков (шаг {1:0.000} мм), центр X={2:0.00} Y={3:0.00}", turns, dz, baseX, baseY);
            else
                ctx.StatusText = string.Format(CultureInfo.InvariantCulture,
                    "Спираль: {0} отв. по {1} витков (шаг {2:0.000} мм)", centers.Count, turns, dz);
        }

        // === OPERATION 4: RECTANGULAR POCKET ===
        private static void GenerateRectPocket(
            GenContext ctx, CamOperation op, double wpBaseX, double wpBaseY, double zTop,
            double feedXY, double feedZ, double feedEntry, double rampDeg, double safeZ, double appZ)
        {
            double offCx, offCy;
            op.GetEffectiveCenterOffset(ctx.Wp, out offCx, out offCy);
            double baseX = wpBaseX + offCx;
            double baseY = wpBaseY + offCy;
            double wx = Math.Max(1.0, op.WidthX);
            double wy = Math.Max(1.0, op.WidthY);
            double depth = Math.Max(0.1, op.Depth);
            double passZ = Math.Max(0.05, op.PassZ);
            double toolD = Math.Max(0.5, op.ToolD);
            ctx.CutToolD = toolD;
            double stepPct = Math.Max(10.0, Math.Min(95.0, op.StepPct));
            bool finishWall = op.FinishWall;
            bool climb = op.ClimbCut;
            int entryZ = op.EntryZ;
            int leadType = op.LeadType;
            double leadSize = Math.Max(0.4, op.LeadSize);
            bool useG02 = op.UseG02G03;
            double rTool = toolD * 0.5;
            double fin = finishWall ? Math.Max(0.01, op.FinishAllowance) : 0.0;
            double rCorner = (op.CornerRadius > 0.05) ? Math.Min(op.CornerRadius, Math.Min(wx, wy) * 0.5 - 0.01) : 0.0;

            bool centerOrigin = (op.OriginMode == 0 || op.FeatureAnchor != 4);
            double x0 = centerOrigin ? (baseX - wx * 0.5) : baseX;
            double x1 = centerOrigin ? (baseX + wx * 0.5) : (baseX + wx);
            double y0 = centerOrigin ? (baseY - wy * 0.5) : baseY;
            double y1 = centerOrigin ? (baseY + wy * 0.5) : (baseY + wy);
            double cx = (x0 + x1) * 0.5;
            double cy = (y0 + y1) * 0.5;

            EmitRoundedRectPreview(ctx, x0, y0, x1, y1, rCorner, zTop);
            ctx.StockKind = 1; ctx.StockX0 = x0; ctx.StockY0 = y0; ctx.StockX1 = x1; ctx.StockY1 = y1;
            ctx.MaxCutDepth = Math.Max(ctx.MaxCutDepth, depth);

            // Local 4-corner Rest Machining mode
            if (op.RestMachining && op.PrevToolD > op.ToolD + 0.05)
            {
                double rPrev = Math.Min(op.PrevToolD * 0.5, Math.Min(wx, wy) * 0.5 - 0.05);
                double rTarget = Math.Max(rCorner, rTool);
                if (rPrev <= rTarget + 0.02)
                {
                    ctx.Sb.AppendLine("' REST MACHINING: nothing left to remove");
                    ctx.StatusText = "Доработка углов: материал уже выбран предыдущей фрезой";
                    return;
                }
                double rArc = Math.Max(0.0, rTarget - rTool);
                int rzPasses = Math.Max(1, (int)Math.Ceiling(depth / passZ - 1e-6));
                double rdz = depth / rzPasses;
                ctx.Sb.AppendLine("' REST MACHINING POCKET " + FmtM(wx) + "x" + FmtM(wy) + " PREV_D=" + FmtM(op.PrevToolD) + " NEW_D=" + FmtM(toolD) + " R=" + FmtM(rCorner));

                double restStepXY = Math.Max(0.2, toolD * (stepPct / 100.0));
                int restRadPasses = Math.Max(1, (int)Math.Ceiling((rPrev - rTarget) / restStepXY - 1e-6));
                double[] ex = new double[] { x0 + rPrev,   x1 - rPrev,   x1 - rPrev,   x0 + rPrev };
                double[] ey = new double[] { y0 + rPrev,   y0 + rPrev,   y1 - rPrev,   y1 - rPrev };
                double[] asa = new double[] { Math.PI, -Math.PI * 0.5, 0.0, Math.PI * 0.5 };

                for (int p = 1; p <= rzPasses; p++)
                {
                    double curZ = zTop - rdz * p;
                    ctx.Sb.AppendLine("' REST Z PASS " + p + " Z=" + FmtM(curZ));
                    for (int ci = 0; ci < 4; ci++)
                    {
                        EmitRapidZ(ctx, safeZ);
                        EmitRapidXY(ctx, ex[ci], ey[ci]);
                        EmitRapidZ(ctx, appZ);
                        EmitCutZ(ctx, curZ, feedZ, 3);
                        for (int rp = 1; rp <= restRadPasses; rp++)
                        {
                            double curR = rPrev - (rPrev - rTarget) * ((double)rp / restRadPasses);
                            double curArc = Math.Max(0.0, curR - rTool);
                            double curAcx = 0, curAcy = 0;
                            double sxA = 0, syA = 0, bxA = 0, byA = 0, cxA = 0, cyA = 0, dxA = 0, dyA = 0, shX = 0, shY = 0;
                            if (ci == 0) { curAcx = x0 + curR; curAcy = y0 + curR; sxA = x0 + rTool; syA = y0 + rPrev; bxA = x0 + rTool; byA = y0 + curR; cxA = x0 + curR; cyA = y0 + rTool; dxA = x0 + rPrev; dyA = y0 + rTool; shX = x0 + rTool; shY = y0 + rTool; }
                            else if (ci == 1) { curAcx = x1 - curR; curAcy = y0 + curR; sxA = x1 - rPrev; syA = y0 + rTool; bxA = x1 - curR; byA = y0 + rTool; cxA = x1 - rTool; cyA = y0 + curR; dxA = x1 - rTool; dyA = y0 + rPrev; shX = x1 - rTool; shY = y0 + rTool; }
                            else if (ci == 2) { curAcx = x1 - curR; curAcy = y1 - curR; sxA = x1 - rTool; syA = y1 - rPrev; bxA = x1 - rTool; byA = y1 - curR; cxA = x1 - curR; cyA = y1 - rTool; dxA = x1 - rPrev; dyA = y1 - rTool; shX = x1 - rTool; shY = y1 - rTool; }
                            else { curAcx = x0 + curR; curAcy = y1 - curR; sxA = x0 + rPrev; syA = y1 - rTool; bxA = x0 + curR; byA = y1 - rTool; cxA = x0 + rTool; cyA = y1 - curR; dxA = x0 + rTool; dyA = y1 - rPrev; shX = x0 + rTool; shY = y1 - rTool; }

                            if (climb)
                            {
                                EmitCutXY(ctx, sxA, syA, feedEntry, 3);
                                if (curArc > 0.02)
                                {
                                    EmitCutXY(ctx, bxA, byA, feedXY, 1);
                                    EmitArcSegments(ctx, curAcx, curAcy, curArc, asa[ci], Math.PI * 0.5, curZ, curZ, feedXY, 12, 1, useG02);
                                    EmitCutXY(ctx, cxA, cyA, feedXY, 1);
                                }
                                else
                                {
                                    EmitCutXY(ctx, shX, shY, feedXY, 1);
                                }
                                EmitCutXY(ctx, dxA, dyA, feedXY, 1);
                                EmitCutXY(ctx, ex[ci], ey[ci], feedEntry, 3);
                            }
                            else
                            {
                                EmitCutXY(ctx, dxA, dyA, feedEntry, 3);
                                if (curArc > 0.02)
                                {
                                    EmitCutXY(ctx, cxA, cyA, feedXY, 1);
                                    EmitArcSegments(ctx, curAcx, curAcy, curArc, asa[ci] + Math.PI * 0.5, -Math.PI * 0.5, curZ, curZ, feedXY, 12, 1, useG02);
                                    EmitCutXY(ctx, bxA, byA, feedXY, 1);
                                }
                                else
                                {
                                    EmitCutXY(ctx, shX, shY, feedXY, 1);
                                }
                                EmitCutXY(ctx, sxA, syA, feedXY, 1);
                                EmitCutXY(ctx, ex[ci], ey[ci], feedEntry, 3);
                            }
                        }
                    }
                }
                EmitRapidZ(ctx, safeZ);
                ctx.StatusText = string.Format(CultureInfo.InvariantCulture,
                    "Доработка 4 углов (Ø{0:0.##}→Ø{1:0.##}): {2} слоёв Z", op.PrevToolD, toolD, rzPasses);
                return;
            }

            if (wx <= toolD + 0.2 + fin * 2.0 || wy <= toolD + 0.2 + fin * 2.0)
            {
                ctx.Sb.AppendLine("' ERROR: Pocket too small for tool diameter + finish stock");
                ctx.StatusText = "Ошибка: карман слишком мал для выбранной фрезы!";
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

            // P1.1: Adaptive / Trochoidal clearing strategy (constant low radial engagement)
            if (op.PocketStrategy == 1 && !op.RestMachining)
            {
                double ae = Math.Max(0.25, toolD * Math.Min(0.25, stepPct / 100.0));
                bool alongX = (wx >= wy);
                double lenMain = alongX ? (rx1 - rx0) : (ry1 - ry0);
                double widCross = alongX ? (ry1 - ry0) : (rx1 - rx0);
                double cInset = (rCorner > rTool + 0.05) ? Math.Max(0.0, rCorner - rTool - fin) : 0.0;
                double rTroc = Math.Max(0.15, Math.Min(widCross * 0.5, lenMain * 0.45));
                double minCenter = (alongX ? rx0 : ry0) + Math.Max(rTroc, cInset);
                double maxCenter = (alongX ? rx1 : ry1) - Math.Max(rTroc, cInset);
                if (maxCenter < minCenter)
                {
                    minCenter = alongX ? cx : cy;
                    maxCenter = minCenter;
                    rTroc = Math.Min(rTroc, Math.Max(0.1, lenMain * 0.5 - cInset));
                }
                double spanCenters = Math.Max(0.0, maxCenter - minCenter);
                int stepsMain = (spanCenters > 1e-4) ? Math.Max(1, (int)Math.Ceiling(spanCenters / ae - 1e-6)) : 0;
                double stepActual = (stepsMain > 0) ? (spanCenters / stepsMain) : 0.0;
                ctx.Sb.AppendLine("' ADAPTIVE TROCHOIDAL POCKET " + FmtM(wx) + "x" + FmtM(wy) + " AE=" + FmtM(ae) + " TOOL=" + FmtM(toolD) + " DEPTH=" + FmtM(depth));
                for (int p = 1; p <= zPasses; p++)
                {
                    double curZ = zTop - dz * p;
                    double zLift = Math.Min(appZ, curZ + 0.3);
                    double sx0 = alongX ? minCenter : cx;
                    double sy0 = alongX ? cy : minCenter;
                    EmitRapidZ(ctx, safeZ);
                    EmitRapidXY(ctx, sx0, sy0);
                    EmitRapidZ(ctx, appZ);
                    if (entryZ == 2 && rTroc >= 0.8)
                    {
                        double rHelix = Math.Min(rTool * 0.45, rTroc * 0.5);
                        EmitRapidXY(ctx, sx0 + rHelix, sy0);
                        EmitArcSegments(ctx, sx0, sy0, rHelix, 0.0, climb ? 2.0 * Math.PI : -2.0 * Math.PI, appZ, curZ, feedEntry, 24, 3, useG02);
                    }
                    else
                    {
                        EmitCutZ(ctx, curZ, feedZ, 3);
                    }

                    // Trochoidal sweeping arcs along main axis (strictly bounded inside [rx0,rx1]x[ry0,ry1])
                    for (int st = 0; st <= stepsMain; st++)
                    {
                        double posMain = minCenter + st * stepActual;
                        if (alongX)
                        {
                            EmitCutXY(ctx, posMain, cy - rTroc, feedXY, 1);
                            EmitArcSegments(ctx, posMain, cy, rTroc, -Math.PI * 0.5, Math.PI, curZ, curZ, feedXY, 12, 1, useG02);
                            if (st < stepsMain)
                            {
                                EmitCutZ(ctx, zLift, feedEntry, 3);
                                EmitCutXY(ctx, posMain, cy - rTroc, feedEntry, 3);
                                EmitCutZ(ctx, curZ, feedZ, 3);
                            }
                        }
                        else
                        {
                            EmitCutXY(ctx, cx - rTroc, posMain, feedXY, 1);
                            EmitArcSegments(ctx, cx, posMain, rTroc, Math.PI, -Math.PI, curZ, curZ, feedXY, 12, 1, useG02);
                            if (st < stepsMain)
                            {
                                EmitCutZ(ctx, zLift, feedEntry, 3);
                                EmitCutXY(ctx, cx - rTroc, posMain, feedEntry, 3);
                                EmitCutZ(ctx, curZ, feedZ, 3);
                            }
                        }
                    }

                    // Clean contour finish pass respecting CornerRadius (retract to appZ before moving to corner start)
                    double rFinPath = (rCorner > rTool + 0.05) ? (rCorner - rTool) : 0.0;
                    EmitRapidZ(ctx, appZ);
                    if (rFinPath > 0.05)
                    {
                        EmitRapidXY(ctx, cx, fy0);
                        EmitCutZ(ctx, curZ, feedZ, 3);
                        EmitRoundedRectPass(ctx, fx0, fy0, fx1, fy1, rFinPath, curZ, feedXY, climb, useG02);
                    }
                    else
                    {
                        EmitRapidXY(ctx, fx0, fy0);
                        EmitCutZ(ctx, curZ, feedZ, 3);
                        if (climb)
                        {
                            EmitCutXY(ctx, fx1, fy0, feedXY, 1);
                            EmitCutXY(ctx, fx1, fy1, feedXY, 1);
                            EmitCutXY(ctx, fx0, fy1, feedXY, 1);
                            EmitCutXY(ctx, fx0, fy0, feedXY, 1);
                        }
                        else
                        {
                            EmitCutXY(ctx, fx0, fy1, feedXY, 1);
                            EmitCutXY(ctx, fx1, fy1, feedXY, 1);
                            EmitCutXY(ctx, fx1, fy0, feedXY, 1);
                            EmitCutXY(ctx, fx0, fy0, feedXY, 1);
                        }
                    }
                }
                EmitRapidZ(ctx, safeZ);
                ctx.StatusText = string.Format(CultureInfo.InvariantCulture,
                    "Адаптивный (трохоидальный) карман {0:0.#}×{1:0.#}: ae={2:0.##} мм, {3} слоёв Z", wx, wy, ae, zPasses);
                return;
            }

            ctx.Sb.AppendLine("' RECT POCKET " + FmtM(wx) + "x" + FmtM(wy) + " DEPTH=" + FmtM(depth) + " TOOL=" + FmtM(toolD) + " STEP=" + FmtM(stepXY));

            for (int p = 1; p <= zPasses; p++)
            {
                double curZ = zTop - dz * p;
                ctx.Sb.AppendLine("' POCKET Z PASS " + p + " Z=" + FmtM(curZ));
                EmitRapidZ(ctx, safeZ);
                EmitRapidXY(ctx, cx, cy);
                EmitRapidZ(ctx, appZ);

                if (entryZ == 2 && Math.Min(maxHalfX, maxHalfY) >= 0.8)
                {
                    double rHelix = Math.Min(rTool * 0.5, Math.Min(maxHalfX, maxHalfY) * 0.45);
                    EmitRapidXY(ctx, cx + rHelix, cy);
                    EmitArcSegments(ctx, cx, cy, rHelix, 0.0, climb ? 2.0 * Math.PI : -2.0 * Math.PI, appZ, curZ, feedEntry, 36, 3, useG02);
                    EmitCutXY(ctx, cx, cy, feedXY, 1);
                }
                else if (entryZ == 1 && maxHalfX >= 1.0)
                {
                    double rampHalf = Math.Min(maxHalfX, Math.Max(1.0, (appZ - curZ) / Math.Tan(Math.Max(0.5, rampDeg) * Math.PI / 180.0) * 0.5));
                    EmitCutXYZ(ctx, cx + rampHalf, cy, (appZ + curZ) * 0.5, feedEntry, 3);
                    EmitCutXYZ(ctx, cx - rampHalf, cy, curZ, feedEntry, 3);
                    EmitCutXY(ctx, cx, cy, feedXY, 1);
                }
                else
                {
                    EmitCutZ(ctx, curZ, feedZ, 3);
                }

                double maxOff = Math.Min(maxHalfX, maxHalfY);
                double rRoughPath = (rCorner > rTool + 0.05) ? Math.Max(0.0, rCorner - rTool - fin) : 0.0;
                for (int r = 1; r <= rings; r++)
                {
                    double t = (double)r / rings;
                    double distFromRoughWall = (1.0 - t) * maxOff;
                    double hx = Math.Max(0.05, Math.Min(maxHalfX, maxHalfX - distFromRoughWall));
                    double hy = Math.Max(0.05, Math.Min(maxHalfY, maxHalfY - distFromRoughWall));
                    double lx0 = cx - hx, lx1 = cx + hx, ly0 = cy - hy, ly1 = cy + hy;
                    double rRing = Math.Max(0.0, Math.Min(rRoughPath - distFromRoughWall, Math.Min(hx, hy)));
                    if (rRing > 0.05)
                    {
                        EmitCutXY(ctx, cx, ly0, feedXY, 1);
                        EmitRoundedRectPass(ctx, lx0, ly0, lx1, ly1, rRing, curZ, feedXY, climb, useG02);
                    }
                    else if (climb)
                    {
                        EmitCutXY(ctx, lx1, ly0, feedXY, 1);
                        EmitCutXY(ctx, lx1, ly1, feedXY, 1);
                        EmitCutXY(ctx, lx0, ly1, feedXY, 1);
                        EmitCutXY(ctx, lx0, ly0, feedXY, 1);
                        EmitCutXY(ctx, lx1, ly0, feedXY, 1);
                    }
                    else
                    {
                        EmitCutXY(ctx, lx0, ly1, feedXY, 1);
                        EmitCutXY(ctx, lx1, ly1, feedXY, 1);
                        EmitCutXY(ctx, lx1, ly0, feedXY, 1);
                        EmitCutXY(ctx, lx0, ly0, feedXY, 1);
                        EmitCutXY(ctx, lx0, ly1, feedXY, 1);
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
                        EmitCutXY(ctx, inSx, inSy, feedEntry, 3);
                        EmitArcSegments(ctx, inCx, inCy, rLead, sA, sw, curZ, curZ, feedEntry, 12, 3, useG02);
                    }
                    else if (leadType == 1)
                    {
                        EmitCutXY(ctx, midX, fy0 + rLead, feedEntry, 3);
                        EmitCutXY(ctx, midX, fy0, feedEntry, 3);
                    }
                    else
                    {
                        EmitCutXY(ctx, midX, fy0, feedEntry, 1);
                    }

                    double rFinPath = (rCorner > rTool + 0.05) ? (rCorner - rTool) : 0.0;
                    if (rFinPath > 0.05)
                    {
                        EmitRoundedRectPass(ctx, fx0, fy0, fx1, fy1, rFinPath, curZ, feedXY, climb, useG02);
                    }
                    else if (climb)
                    {
                        EmitCutXY(ctx, fx1, fy0, feedXY, 1);
                        EmitCutXY(ctx, fx1, fy1, feedXY, 1);
                        EmitCutXY(ctx, fx0, fy1, feedXY, 1);
                        EmitCutXY(ctx, fx0, fy0, feedXY, 1);
                        EmitCutXY(ctx, midX, fy0, feedXY, 1);
                    }
                    else
                    {
                        EmitCutXY(ctx, fx0, fy0, feedXY, 1);
                        EmitCutXY(ctx, fx0, fy1, feedXY, 1);
                        EmitCutXY(ctx, fx1, fy1, feedXY, 1);
                        EmitCutXY(ctx, fx1, fy0, feedXY, 1);
                        EmitCutXY(ctx, midX, fy0, feedXY, 1);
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
                        EmitArcSegments(ctx, outCx, outCy, rLead, sA, sw, curZ, curZ, feedEntry, 12, 3, useG02);
                    }
                    else if (leadType == 1)
                    {
                        EmitCutXY(ctx, midX, fy0 + rLead, feedEntry, 3);
                    }
                }
            }
            EmitRapidZ(ctx, safeZ);
            ctx.StatusText = string.Format(CultureInfo.InvariantCulture,
                "Карман {0:0.#}×{1:0.#}: {2} слоёв Z, {3} колец{4}", wx, wy, zPasses, rings, finishWall ? " + чистовой" : "");
        }

        // === OPERATION 5: SLOT ===
        private static void GenerateSlot(
            GenContext ctx, CamOperation op, double wpBaseX, double wpBaseY, double zTop,
            double feedXY, double feedZ, double feedEntry, double rampDeg, double safeZ, double appZ)
        {
            double offCx, offCy;
            op.GetEffectiveCenterOffset(ctx.Wp, out offCx, out offCy);
            double baseX = wpBaseX + offCx;
            double baseY = wpBaseY + offCy;
            double slotLen = op.SlotLength;
            double slotW = op.SlotWidth;
            double toolD = Math.Max(0.5, op.ToolD);
            double depth = Math.Max(0.1, op.Depth);
            double passZ = Math.Max(0.05, op.PassZ);
            double stepPct = Math.Max(10.0, Math.Min(95.0, op.StepPct));
            bool climb = op.ClimbCut;
            bool useG02 = op.UseG02G03;
            int entryZ = op.EntryZ;
            ctx.CutToolD = toolD;
            ctx.MaxCutDepth = Math.Max(ctx.MaxCutDepth, depth);

            if (slotLen + 1e-4 < slotW)
            {
                ctx.Sb.AppendLine("' ERROR: Slot length must be >= slot width");
                ctx.StatusText = "Ошибка: длина паза должна быть >= ширины!";
                return;
            }
            if (slotW + 0.05 < toolD)
            {
                ctx.Sb.AppendLine("' ERROR: Slot width must be >= tool diameter");
                ctx.StatusText = "Ошибка: ширина паза меньше диаметра фрезы!";
                return;
            }

            double angRad = op.SlotAngleDeg * Math.PI / 180.0;
            double ux = Math.Cos(angRad);
            double uy = Math.Sin(angRad);
            double nx = -uy;
            double ny = ux;

            double lCc = Math.Max(0.0, slotLen - slotW);
            bool centerOrigin = (op.OriginMode == 0 || op.FeatureAnchor != 4);
            double cx = centerOrigin ? baseX : (baseX + ux * (slotLen * 0.5));
            double cy = centerOrigin ? baseY : (baseY + uy * (slotLen * 0.5));
            double p1x = cx - ux * (lCc * 0.5);
            double p1y = cy - uy * (lCc * 0.5);
            double p2x = cx + ux * (lCc * 0.5);
            double p2y = cy + uy * (lCc * 0.5);
            double rSlot = slotW * 0.5;

            // Preview outline (stadium or circle)
            if (lCc < 1e-4)
            {
                EmitPartCirclePreview(ctx, cx, cy, rSlot, 48, zTop);
            }
            else
            {
                AddPreviewSeg(ctx, p1x - nx * rSlot, p1y - ny * rSlot, zTop, p2x - nx * rSlot, p2y - ny * rSlot, zTop, 2);
                AddPreviewSeg(ctx, p2x + nx * rSlot, p2y + ny * rSlot, zTop, p1x + nx * rSlot, p1y + ny * rSlot, zTop, 2);
                double a2Start = Math.Atan2(-ny, -nx);
                for (int k = 0; k < 24; k++)
                {
                    double a0 = a2Start + Math.PI * k / 24.0;
                    double a1 = a2Start + Math.PI * (k + 1) / 24.0;
                    AddPreviewSeg(ctx, p2x + rSlot * Math.Cos(a0), p2y + rSlot * Math.Sin(a0), zTop,
                                       p2x + rSlot * Math.Cos(a1), p2y + rSlot * Math.Sin(a1), zTop, 2);
                }
                double a1Start = Math.Atan2(ny, nx);
                for (int k = 0; k < 24; k++)
                {
                    double a0 = a1Start + Math.PI * k / 24.0;
                    double a1 = a1Start + Math.PI * (k + 1) / 24.0;
                    AddPreviewSeg(ctx, p1x + rSlot * Math.Cos(a0), p1y + rSlot * Math.Sin(a0), zTop,
                                       p1x + rSlot * Math.Cos(a1), p1y + rSlot * Math.Sin(a1), zTop, 2);
                }
            }

            ctx.Sb.AppendLine("' SLOT L=" + FmtM(slotLen) + " W=" + FmtM(slotW) + " LCC=" + FmtM(lCc) + " TOOL=" + FmtM(toolD) + " DEPTH=" + FmtM(depth));

            if (lCc < 1e-4)
            {
                // Degenerate circular slot (SlotLength == SlotWidth)
                if (slotW <= toolD + 0.05)
                {
                    EmitRapidZ(ctx, safeZ);
                    EmitRapidXY(ctx, cx, cy);
                    EmitRapidZ(ctx, appZ);
                    EmitCutZ(ctx, zTop - depth, feedZ, 1);
                    EmitRapidZ(ctx, safeZ);
                }
                else
                {
                    double rPath = rSlot - toolD * 0.5;
                    double pitch = Math.Max(0.1, op.PitchZ > 0.05 ? op.PitchZ : passZ);
                    int turns = Math.Max(1, (int)Math.Ceiling(depth / pitch - 1e-6));
                    double dz = depth / turns;
                    double sweepSign = climb ? 1.0 : -1.0;
                    EmitRapidZ(ctx, safeZ);
                    EmitRapidXY(ctx, cx + rPath, cy);
                    EmitRapidZ(ctx, appZ);
                    EmitCutZ(ctx, zTop, feedZ, 3);
                    for (int t = 1; t <= turns; t++)
                        EmitArcSegments(ctx, cx, cy, rPath, 0.0, sweepSign * 2.0 * Math.PI, zTop - dz * (t - 1), zTop - dz * t, feedXY, 64, 1, useG02);
                    EmitArcSegments(ctx, cx, cy, rPath, 0.0, sweepSign * 2.0 * Math.PI, zTop - depth, zTop - depth, feedXY, 64, 1, useG02);
                    EmitRapidZ(ctx, safeZ);
                }
                ctx.StatusText = "Паз (круглый) готов";
                return;
            }

            int zPasses = Math.Max(1, (int)Math.Ceiling(depth / passZ - 1e-6));
            double dzPass = depth / zPasses;

            if (slotW <= toolD + 0.05)
            {
                // Centerline slot pass
                for (int p = 1; p <= zPasses; p++)
                {
                    double curZ = zTop - dzPass * p;
                    EmitRapidZ(ctx, safeZ);
                    EmitRapidXY(ctx, p1x, p1y);
                    EmitRapidZ(ctx, appZ);
                    if (entryZ == 1 || entryZ == 2)
                    {
                        EmitCutXYZ(ctx, p2x, p2y, curZ, feedEntry, 3);
                        // Immediate flat return P2 -> P1 at full curZ so no uncut wedge remains
                        EmitCutXY(ctx, p1x, p1y, feedXY, 1);
                    }
                    else
                    {
                        EmitCutZ(ctx, curZ, feedZ, 3);
                        EmitCutXY(ctx, p2x, p2y, feedXY, 1);
                    }
                }
                EmitRapidZ(ctx, safeZ);
                ctx.StatusText = string.Format(CultureInfo.InvariantCulture, "Паз (в ширину фрезы): {0} слоёв Z", zPasses);
                return;
            }

            // Wide slot: stadium loops + 180-deg arcs
            double rMax = rSlot - toolD * 0.5;
            double fin = op.SlotFinishWall ? Math.Min(Math.Max(0.01, op.FinishAllowance), rMax * 0.25) : 0.0;
            double rRoughMax = Math.Max(0.0, rMax - fin);
            double stepXY = Math.Max(0.2, toolD * (stepPct / 100.0));
            int loops = (rRoughMax > 1e-4) ? Math.Max(1, (int)Math.Ceiling(rRoughMax / stepXY - 1e-6)) : 0;

            for (int p = 1; p <= zPasses; p++)
            {
                double curZ = zTop - dzPass * p;
                EmitRapidZ(ctx, safeZ);

                if (entryZ == 2 && lCc < 1.0 && rMax >= 0.3)
                {
                    double rHelix = Math.Min(toolD * 0.25, rMax * 0.8);
                    EmitRapidXY(ctx, cx + rHelix, cy);
                    EmitRapidZ(ctx, appZ);
                    EmitArcSegments(ctx, cx, cy, rHelix, 0.0, climb ? 2.0 * Math.PI : -2.0 * Math.PI, appZ, curZ, feedEntry, 36, 3, useG02);
                    EmitCutXY(ctx, p1x, p1y, feedXY, 1);
                    EmitCutXY(ctx, p2x, p2y, feedXY, 1);
                }
                else
                {
                    EmitRapidXY(ctx, p1x, p1y);
                    EmitRapidZ(ctx, appZ);
                    if (entryZ == 1 || entryZ == 2)
                    {
                        EmitCutXYZ(ctx, p2x, p2y, curZ, feedEntry, 3);
                        EmitCutXY(ctx, p1x, p1y, feedXY, 1);
                    }
                    else
                    {
                        EmitCutZ(ctx, curZ, feedZ, 3);
                        EmitCutXY(ctx, p2x, p2y, feedXY, 1);
                        EmitCutXY(ctx, p1x, p1y, feedXY, 1);
                    }
                }

                for (int lp = 1; lp <= loops; lp++)
                {
                    double rOff = rRoughMax * ((double)lp / loops);
                    EmitSlotStadiumLoop(ctx, p1x, p1y, p2x, p2y, nx, ny, rOff, curZ, feedXY, climb, useG02);
                }

                if (op.SlotFinishWall && fin > 1e-4)
                {
                    EmitSlotStadiumLoop(ctx, p1x, p1y, p2x, p2y, nx, ny, rMax, curZ, feedXY, climb, useG02);
                }
            }
            EmitRapidZ(ctx, safeZ);
            ctx.StatusText = string.Format(CultureInfo.InvariantCulture,
                "Паз {0:0.#}×{1:0.#}: {2} слоёв Z, {3} контуров", slotLen, slotW, zPasses, loops + (op.SlotFinishWall ? 1 : 0));
        }

        private static void EmitSlotStadiumLoop(
            GenContext ctx, double p1x, double p1y, double p2x, double p2y,
            double nx, double ny, double rOff, double curZ, double feedXY, bool climb, bool useG02)
        {
            if (rOff <= 1e-4) return;
            if (climb)
            {
                // CCW: (P1 - n*r) -> (P2 - n*r) -> +PI arc around P2 -> (P2 + n*r) -> (P1 + n*r) -> +PI arc around P1
                EmitCutXY(ctx, p1x - nx * rOff, p1y - ny * rOff, feedXY, 1);
                EmitCutXY(ctx, p2x - nx * rOff, p2y - ny * rOff, feedXY, 1);
                double a2 = Math.Atan2(-ny, -nx);
                EmitArcSegments(ctx, p2x, p2y, rOff, a2, Math.PI, curZ, curZ, feedXY, 24, 1, useG02);
                EmitCutXY(ctx, p1x + nx * rOff, p1y + ny * rOff, feedXY, 1);
                double a1 = Math.Atan2(ny, nx);
                EmitArcSegments(ctx, p1x, p1y, rOff, a1, Math.PI, curZ, curZ, feedXY, 24, 1, useG02);
            }
            else
            {
                // CW: (P1 + n*r) -> (P2 + n*r) -> -PI arc around P2 -> (P2 - n*r) -> (P1 - n*r) -> -PI arc around P1
                EmitCutXY(ctx, p1x + nx * rOff, p1y + ny * rOff, feedXY, 1);
                EmitCutXY(ctx, p2x + nx * rOff, p2y + ny * rOff, feedXY, 1);
                double a2 = Math.Atan2(ny, nx);
                EmitArcSegments(ctx, p2x, p2y, rOff, a2, -Math.PI, curZ, curZ, feedXY, 24, 1, useG02);
                EmitCutXY(ctx, p1x - nx * rOff, p1y - ny * rOff, feedXY, 1);
                double a1 = Math.Atan2(-ny, -nx);
                EmitArcSegments(ctx, p1x, p1y, rOff, a1, -Math.PI, curZ, curZ, feedXY, 24, 1, useG02);
            }
        }

        // === OPERATION 8: BOSS / EXTRUDE (OUTSIDE CLEARING) ===
        private static void GenerateBoss(
            GenContext ctx, CamOperation op, double wpBaseX, double wpBaseY, double zTop,
            double feedXY, double feedZ, double feedEntry, double leadSize, double rampDeg, double safeZ, double appZ)
        {
            double offCx, offCy;
            op.GetEffectiveCenterOffset(ctx.Wp, out offCx, out offCy);
            double baseX = wpBaseX + offCx;
            double baseY = wpBaseY + offCy;
            double depth = Math.Max(0.1, op.Depth);
            double passZ = Math.Max(0.05, op.PassZ);
            double toolD = Math.Max(0.5, op.ToolD);
            double rTool = toolD * 0.5;
            double stepPct = Math.Max(10.0, Math.Min(95.0, op.StepPct));
            double stepXY = Math.Max(0.2, toolD * (stepPct / 100.0));
            bool finishWall = op.FinishWall;
            double fin = finishWall ? Math.Max(0.01, op.FinishAllowance) : 0.0;
            bool climb = op.ClimbCut;
            bool ccw = !climb; // external contour: climb = CW
            bool useG02 = op.UseG02G03;
            ctx.CutToolD = toolD;
            ctx.MaxCutDepth = Math.Max(ctx.MaxCutDepth, depth);

            int zPasses = Math.Max(1, (int)Math.Ceiling(depth / passZ - 1e-6));
            double dz = depth / zPasses;

            // Compute workpiece local bounds for BossClearMargin <= 0
            double sx0, sy0, sx1, sy1;
            ctx.Wp.GetLocalStockBounds(out sx0, out sy0, out sx1, out sy1);
            double featX, featY;
            op.GetFeatureSize(out featX, out featY);
            double clearMargin = op.BossClearMargin;
            if (clearMargin <= 1e-4)
            {
                double dxLeft = Math.Max(0.0, (baseX - featX * 0.5) - sx0);
                double dxRight = Math.Max(0.0, sx1 - (baseX + featX * 0.5));
                double dyBot = Math.Max(0.0, (baseY - featY * 0.5) - sy0);
                double dyTop = Math.Max(0.0, sy1 - (baseY + featY * 0.5));
                clearMargin = Math.Max(Math.Max(dxLeft, dxRight), Math.Max(dyBot, dyTop)) + rTool;
                if (clearMargin < toolD * 0.5) clearMargin = toolD;
            }

            double minOff = rTool + fin;
            double maxOff = Math.Max(minOff, clearMargin);
            int rings = (maxOff > minOff + 1e-3) ? Math.Max(1, (int)Math.Ceiling((maxOff - minOff) / stepXY - 1e-6)) : 0;

            if (op.BossShape == 1)
            {
                // Circle boss (HoleD)
                double diam = Math.Max(1.0, op.HoleD);
                double rBoss = diam * 0.5;
                EmitPartCirclePreview(ctx, baseX, baseY, rBoss, 64, zTop);
                ctx.Sb.AppendLine("' BOSS CIRCLE D=" + FmtM(diam) + " DEPTH=" + FmtM(depth) + " TOOL=" + FmtM(toolD) + " MARGIN=" + FmtM(clearMargin));
                double sweepSign = ccw ? 1.0 : -1.0;

                for (int p = 1; p <= zPasses; p++)
                {
                    double curZ = zTop - dz * p;
                    EmitRapidZ(ctx, safeZ);
                    for (int ri = rings; ri >= 0; ri--)
                    {
                        double rOff = (rings > 0) ? (minOff + (maxOff - minOff) * ((double)ri / rings)) : minOff;
                        double rPath = rBoss + rOff;
                        if (ri == rings)
                        {
                            EmitRapidXY(ctx, baseX + rPath, baseY);
                            EmitRapidZ(ctx, appZ);
                            if (op.EntryZ == 2)
                            {
                                double rHel = Math.Max(0.25, rTool * 0.45);
                                EmitArcSegments(ctx, baseX + rPath + rHel, baseY, rHel, Math.PI, sweepSign * 2.0 * Math.PI, appZ, curZ, feedEntry, 24, 3, useG02);
                                EmitCutXY(ctx, baseX + rPath, baseY, feedEntry, 3);
                            }
                            else if (op.EntryZ == 1)
                            {
                                EmitArcSegments(ctx, baseX, baseY, rPath, 0.0, sweepSign * Math.PI * 0.25, appZ, curZ, feedEntry, 12, 3, useG02);
                                EmitArcSegments(ctx, baseX, baseY, rPath, sweepSign * Math.PI * 0.25, -sweepSign * Math.PI * 0.25, curZ, curZ, feedXY, 12, 1, useG02);
                            }
                            else
                            {
                                EmitCutZ(ctx, curZ, feedZ, 3);
                            }
                        }
                        else
                        {
                            EmitCutXY(ctx, baseX + rPath, baseY, feedEntry, 3);
                        }
                        EmitArcSegments(ctx, baseX, baseY, rPath, 0.0, sweepSign * 2.0 * Math.PI, curZ, curZ, feedXY, 64, 1, useG02);
                    }
                    if (finishWall && fin > 1e-4)
                    {
                        double rFin = rBoss + rTool;
                        EmitCutXY(ctx, baseX + rFin, baseY, feedEntry, 3);
                        EmitArcSegments(ctx, baseX, baseY, rFin, 0.0, sweepSign * 2.0 * Math.PI, curZ, curZ, feedXY, 64, 1, useG02);
                    }
                }
                EmitRapidZ(ctx, safeZ);
                ctx.StatusText = string.Format(CultureInfo.InvariantCulture,
                    "Бобышка круглая Ø{0:0.#}: {1} слоёв Z, {2} проходов", diam, zPasses, rings + 1 + (finishWall ? 1 : 0));
                return;
            }
            else if (op.BossShape == 2)
            {
                // Rotated stadium/oval boss (SlotLength x SlotWidth x SlotAngleDeg)
                double slotLen = Math.Max(1.0, op.SlotLength);
                double slotW = Math.Max(0.5, op.SlotWidth);
                if (slotLen + 1e-4 < slotW)
                {
                    ctx.Sb.AppendLine("' ERROR: Boss slot length must be >= width");
                    ctx.StatusText = "Ошибка: длина паза бобышки должна быть >= ширины!";
                    return;
                }
                double angRad = op.SlotAngleDeg * Math.PI / 180.0;
                double ux = Math.Cos(angRad), uy = Math.Sin(angRad);
                double nx = -uy, ny = ux;
                double lCc = Math.Max(0.0, slotLen - slotW);
                bool centerOrigin = (op.OriginMode == 0 || op.FeatureAnchor != 4);
                double cx = centerOrigin ? baseX : (baseX + ux * (slotLen * 0.5));
                double cy = centerOrigin ? baseY : (baseY + uy * (slotLen * 0.5));
                double p1x = cx - ux * (lCc * 0.5), p1y = cy - uy * (lCc * 0.5);
                double p2x = cx + ux * (lCc * 0.5), p2y = cy + uy * (lCc * 0.5);
                double rBoss = slotW * 0.5;

                if (lCc < 1e-4)
                {
                    EmitPartCirclePreview(ctx, cx, cy, rBoss, 48, zTop);
                }
                else
                {
                    AddPreviewSeg(ctx, p1x - nx * rBoss, p1y - ny * rBoss, zTop, p2x - nx * rBoss, p2y - ny * rBoss, zTop, 2);
                    AddPreviewSeg(ctx, p2x + nx * rBoss, p2y + ny * rBoss, zTop, p1x + nx * rBoss, p1y + ny * rBoss, zTop, 2);
                    double a2Start = Math.Atan2(-ny, -nx);
                    for (int k = 0; k < 24; k++)
                    {
                        double a0 = a2Start + Math.PI * k / 24.0;
                        double a1 = a2Start + Math.PI * (k + 1) / 24.0;
                        AddPreviewSeg(ctx, p2x + rBoss * Math.Cos(a0), p2y + rBoss * Math.Sin(a0), zTop,
                                           p2x + rBoss * Math.Cos(a1), p2y + rBoss * Math.Sin(a1), zTop, 2);
                    }
                    double a1Start = Math.Atan2(ny, nx);
                    for (int k = 0; k < 24; k++)
                    {
                        double a0 = a1Start + Math.PI * k / 24.0;
                        double a1 = a1Start + Math.PI * (k + 1) / 24.0;
                        AddPreviewSeg(ctx, p1x + rBoss * Math.Cos(a0), p1y + rBoss * Math.Sin(a0), zTop,
                                           p1x + rBoss * Math.Cos(a1), p1y + rBoss * Math.Sin(a1), zTop, 2);
                    }
                }

                ctx.Sb.AppendLine("' BOSS SLOT L=" + FmtM(slotLen) + " W=" + FmtM(slotW) + " DEPTH=" + FmtM(depth) + " TOOL=" + FmtM(toolD) + " MARGIN=" + FmtM(clearMargin));
                for (int p = 1; p <= zPasses; p++)
                {
                    double curZ = zTop - dz * p;
                    EmitRapidZ(ctx, safeZ);
                    for (int ri = rings; ri >= 0; ri--)
                    {
                        double rOff = (rings > 0) ? (minOff + (maxOff - minOff) * ((double)ri / rings)) : minOff;
                        double rPath = rBoss + rOff;
                        double sx = ccw ? (p1x - nx * rPath) : (p1x + nx * rPath);
                        double sy = ccw ? (p1y - ny * rPath) : (p1y + ny * rPath);
                        if (ri == rings)
                        {
                            EmitRapidXY(ctx, sx, sy);
                            EmitRapidZ(ctx, appZ);
                            if (op.EntryZ == 2)
                            {
                                double rHel = Math.Max(0.25, rTool * 0.45);
                                double outX = ccw ? -nx : nx;
                                double outY = ccw ? -ny : ny;
                                double helStartA = Math.Atan2(-outY, -outX);
                                EmitArcSegments(ctx, sx + outX * rHel, sy + outY * rHel, rHel, helStartA, (ccw ? 1.0 : -1.0) * 2.0 * Math.PI, appZ, curZ, feedEntry, 24, 3, useG02);
                                EmitCutXY(ctx, sx, sy, feedEntry, 3);
                            }
                            else if (op.EntryZ == 1 && lCc >= 1.0)
                            {
                                double rLen = Math.Min(lCc, 4.0);
                                EmitCutXYZ(ctx, sx + ux * rLen, sy + uy * rLen, curZ, feedEntry, 3);
                                EmitCutXY(ctx, sx, sy, feedXY, 1);
                            }
                            else
                            {
                                EmitCutZ(ctx, curZ, feedZ, 3);
                            }
                        }
                        else
                        {
                            EmitCutXY(ctx, sx, sy, feedEntry, 3);
                        }
                        if (lCc < 1e-4)
                            EmitArcSegments(ctx, cx, cy, rPath, 0.0, (ccw ? 1.0 : -1.0) * 2.0 * Math.PI, curZ, curZ, feedXY, 64, 1, useG02);
                        else
                            EmitSlotStadiumLoop(ctx, p1x, p1y, p2x, p2y, nx, ny, rPath, curZ, feedXY, ccw, useG02);
                    }
                    if (finishWall && fin > 1e-4)
                    {
                        double rFin = rBoss + rTool;
                        double fx = ccw ? (p1x - nx * rFin) : (p1x + nx * rFin);
                        double fy = ccw ? (p1y - ny * rFin) : (p1y + ny * rFin);
                        EmitCutXY(ctx, fx, fy, feedEntry, 3);
                        if (lCc < 1e-4)
                            EmitArcSegments(ctx, cx, cy, rFin, 0.0, (ccw ? 1.0 : -1.0) * 2.0 * Math.PI, curZ, curZ, feedXY, 64, 1, useG02);
                        else
                            EmitSlotStadiumLoop(ctx, p1x, p1y, p2x, p2y, nx, ny, rFin, curZ, feedXY, ccw, useG02);
                    }
                }
                EmitRapidZ(ctx, safeZ);
                ctx.StatusText = string.Format(CultureInfo.InvariantCulture,
                    "Бобышка паз {0:0.#}×{1:0.#}: {2} слоёв Z, {3} проходов", slotLen, slotW, zPasses, rings + 1 + (finishWall ? 1 : 0));
                return;
            }
            else
            {
                // Rectangular boss (WidthX x WidthY x CornerRadius)
                double wx = Math.Max(1.0, op.WidthX);
                double wy = Math.Max(1.0, op.WidthY);
                double rCorner = (op.CornerRadius > 0.05) ? Math.Min(op.CornerRadius, Math.Min(wx, wy) * 0.5 - 0.01) : 0.0;
                bool centerOrigin = (op.OriginMode == 0 || op.FeatureAnchor != 4);
                double x0 = centerOrigin ? (baseX - wx * 0.5) : baseX;
                double x1 = centerOrigin ? (baseX + wx * 0.5) : (baseX + wx);
                double y0 = centerOrigin ? (baseY - wy * 0.5) : baseY;
                double y1 = centerOrigin ? (baseY + wy * 0.5) : (baseY + wy);
                double midX = (x0 + x1) * 0.5;

                EmitRoundedRectPreview(ctx, x0, y0, x1, y1, rCorner, zTop);
                ctx.Sb.AppendLine("' BOSS RECT " + FmtM(wx) + "x" + FmtM(wy) + " R=" + FmtM(rCorner) + " DEPTH=" + FmtM(depth) + " TOOL=" + FmtM(toolD) + " MARGIN=" + FmtM(clearMargin));

                for (int p = 1; p <= zPasses; p++)
                {
                    double curZ = zTop - dz * p;
                    EmitRapidZ(ctx, safeZ);
                    for (int ri = rings; ri >= 0; ri--)
                    {
                        double rOff = (rings > 0) ? (minOff + (maxOff - minOff) * ((double)ri / rings)) : minOff;
                        double rx0 = x0 - rOff, rx1 = x1 + rOff, ry0 = y0 - rOff, ry1 = y1 + rOff;
                        double rPath = (rCorner > 0.05) ? (rCorner + rOff) : rOff;
                        if (ri == rings)
                        {
                            EmitRapidXY(ctx, midX, ry0);
                            EmitRapidZ(ctx, appZ);
                            if (op.EntryZ == 2)
                            {
                                double rHel = Math.Max(0.25, rTool * 0.45);
                                EmitArcSegments(ctx, midX, ry0 - rHel, rHel, Math.PI * 0.5, (ccw ? 1.0 : -1.0) * 2.0 * Math.PI, appZ, curZ, feedEntry, 24, 3, useG02);
                                EmitCutXY(ctx, midX, ry0, feedEntry, 3);
                            }
                            else if (op.EntryZ == 1 && ((x1 - x0) * 0.5 - rCorner) >= 0.5)
                            {
                                double rLen = Math.Min((x1 - x0) * 0.5 - rCorner, 4.0);
                                EmitCutXYZ(ctx, midX + rLen, ry0, curZ, feedEntry, 3);
                                EmitCutXY(ctx, midX, ry0, feedXY, 1);
                            }
                            else
                            {
                                EmitCutZ(ctx, curZ, feedZ, 3);
                            }
                        }
                        else
                        {
                            EmitCutXY(ctx, midX, ry0, feedEntry, 3);
                        }
                        EmitRoundedRectPass(ctx, rx0, ry0, rx1, ry1, rPath, curZ, feedXY, ccw, useG02);
                    }
                    if (finishWall && fin > 1e-4)
                    {
                        double fx0 = x0 - rTool, fx1 = x1 + rTool, fy0 = y0 - rTool, fy1 = y1 + rTool;
                        double rFinPath = (rCorner > 0.05) ? (rCorner + rTool) : rTool;
                        EmitCutXY(ctx, midX, fy0, feedEntry, 3);
                        EmitRoundedRectPass(ctx, fx0, fy0, fx1, fy1, rFinPath, curZ, feedXY, ccw, useG02);
                    }
                }
                EmitRapidZ(ctx, safeZ);
                ctx.StatusText = string.Format(CultureInfo.InvariantCulture,
                    "Бобышка {0:0.#}×{1:0.#}: {2} слоёв Z, {3} проходов", wx, wy, zPasses, rings + 1 + (finishWall ? 1 : 0));
                return;
            }
        }

        // === OPERATION 6: CONTOUR (POLYLINE + BULGE ARCS + DXF) ===
        private static void GenerateContour(
            GenContext ctx, CamOperation op, double wpBaseX, double wpBaseY, double zTop,
            double feedXY, double feedZ, double feedEntry, double leadSize, double rampDeg,
            double overlap, double safeZ, double appZ)
        {
            if (op.Contour == null || op.Contour.Vertices == null || op.Contour.Vertices.Count < 2)
            {
                ctx.Sb.AppendLine("' ERROR: Contour requires at least 2 vertices");
                ctx.StatusText = "Ошибка: в контуре меньше 2 точек!";
                return;
            }

            double offCx, offCy;
            op.GetEffectiveCenterOffset(ctx.Wp, out offCx, out offCy);
            double shiftX = wpBaseX + offCx;
            double shiftY = wpBaseY + offCy;
            ContourPath localPath = op.Contour.Clone();
            for (int i = 0; i < localPath.Vertices.Count; i++)
            {
                localPath.Vertices[i].X += shiftX;
                localPath.Vertices[i].Y += shiftY;
            }
            localPath.StripDuplicateVertices(1e-4);

            if (localPath.Vertices.Count < 2)
            {
                ctx.Sb.AppendLine("' ERROR: Contour vertices collapsed after deduplication");
                ctx.StatusText = "Ошибка: точки контура совпадают!";
                return;
            }
            if (localPath.Closed && localPath.Vertices.Count == 2 &&
                Math.Abs(localPath.Vertices[0].Bulge) < 1e-6 && Math.Abs(localPath.Vertices[1].Bulge) < 1e-6)
            {
                localPath.Closed = false;
            }

            double depth = Math.Max(0.05, op.Depth);
            double passZ = Math.Max(0.05, op.PassZ);
            double toolD = Math.Max(0.5, op.ToolD);
            ctx.CutToolD = toolD;
            ctx.MaxCutDepth = Math.Max(ctx.MaxCutDepth, depth);

            int zPasses = Math.Max(1, (int)Math.Ceiling(depth / passZ - 1e-6));
            double dz = depth / zPasses;
            bool climb = op.ClimbCut;
            bool useG02 = op.UseG02G03;
            int cutSide = op.CutSide; // 0=outside, 1=inside, 2=on-line
            int tabsCount = Math.Max(0, Math.Min(8, op.TabsCount));
            double tabsW = Math.Max(0.5, op.TabsWidth);
            double tabsH = Math.Max(0.1, Math.Min(depth, op.TabsHeight));
            double tabZLevel = Math.Min(zTop, (zTop - depth) + tabsH);

            // Draw part contour preview (Kind=2)
            EmitContourPreview(ctx, localPath, zTop);

            ctx.Sb.AppendLine("' CONTOUR SIDE=" + cutSide + " CLOSED=" + (localPath.Closed ? "1" : "0") + " DEPTH=" + FmtM(depth) + " PASSES=" + zPasses + (tabsCount > 0 ? (" TABS=" + tabsCount) : ""));

            if (cutSide == 2)
            {
                // On-line: exact Line + Bulge Arc primitives (or discretized when tabs active on final layers)
                if (localPath.Closed)
                {
                    double area2 = localPath.ComputeSignedArea2();
                    if ((climb && area2 < -1e-6) || (!climb && area2 > 1e-6))
                    {
                        localPath.ReverseInPlaceKeepStart();
                    }

                    List<PointF> discOnLine = (tabsCount > 0) ? localPath.ToDiscretizedPoints(5.0) : null;
                    for (int p = 1; p <= zPasses; p++)
                    {
                        double curZ = zTop - dz * p;
                        if (tabsCount > 0 && curZ < tabZLevel - 1e-5 && discOnLine != null && discOnLine.Count >= 3)
                        {
                            EmitRapidZ(ctx, safeZ);
                            ExecuteClosedPolyWithTabs(ctx, discOnLine, curZ, tabZLevel, appZ, feedXY, feedZ, feedEntry, tabsCount, tabsW + toolD, climb);
                        }
                        else
                        {
                            double zStartEntry = (p == 1) ? appZ : Math.Min(appZ, zTop - dz * (p - 1) + 0.5);
                            ExecuteClosedBulgeContourPass(
                                ctx, localPath, appZ, zStartEntry, curZ, feedXY, feedZ, feedEntry,
                                leadSize, rampDeg, overlap, op.EntryZ, op.LeadType, climb, useG02, safeZ);
                        }
                    }
                    EmitRapidZ(ctx, safeZ);
                }
                else
                {
                    for (int p = 1; p <= zPasses; p++)
                    {
                        double curZ = zTop - dz * p;
                        EmitRapidZ(ctx, safeZ);
                        EmitRapidXY(ctx, localPath.Vertices[0].X, localPath.Vertices[0].Y);
                        EmitRapidZ(ctx, appZ);
                        EmitCutZ(ctx, curZ, feedZ, 3);
                        EmitContourEdges(ctx, localPath, curZ, curZ, feedXY, 1, useG02);
                    }
                    EmitRapidZ(ctx, safeZ);
                }
                ctx.StatusText = string.Format(CultureInfo.InvariantCulture,
                    "Контур по линии: {0} вершин, {1} слоёв Z{2}", localPath.Vertices.Count, zPasses, tabsCount > 0 ? (", мостики=" + tabsCount) : "");
                return;
            }

            // CutSide == 0 (Outside) or 1 (Inside): try exact Bulge offset first for G02/G03 output
            double offset = toolD * 0.5;
            if (useG02 && !op.ContourPocketFill && !op.VCarveEnabled && tabsCount == 0)
            {
                ContourPath arcOffPath;
                if (TryComputeOffsetContourPath(localPath, cutSide, offset, out arcOffPath))
                {
                    if (localPath.Closed)
                    {
                        double area2 = arcOffPath.ComputeSignedArea2();
                        bool wantCcwArc = (cutSide == 1) ? climb : !climb;
                        if ((wantCcwArc && area2 < -1e-6) || (!wantCcwArc && area2 > 1e-6))
                            arcOffPath.ReverseInPlaceKeepStart();
                        for (int p = 1; p <= zPasses; p++)
                        {
                            double curZ = zTop - dz * p;
                            double zStartEntry = (p == 1) ? appZ : Math.Min(appZ, zTop - dz * (p - 1) + 0.5);
                            ExecuteClosedBulgeContourPass(
                                ctx, arcOffPath, appZ, zStartEntry, curZ, feedXY, feedZ, feedEntry,
                                leadSize, rampDeg, overlap, op.EntryZ, op.LeadType, wantCcwArc, useG02, safeZ);
                        }
                    }
                    else
                    {
                        for (int p = 1; p <= zPasses; p++)
                        {
                            double curZ = zTop - dz * p;
                            EmitRapidZ(ctx, safeZ);
                            EmitRapidXY(ctx, arcOffPath.Vertices[0].X, arcOffPath.Vertices[0].Y);
                            EmitRapidZ(ctx, appZ);
                            EmitCutZ(ctx, curZ, feedZ, 3);
                            EmitContourEdges(ctx, arcOffPath, curZ, curZ, feedXY, 1, useG02);
                        }
                    }
                    EmitRapidZ(ctx, safeZ);
                    ctx.StatusText = string.Format(CultureInfo.InvariantCulture,
                        "Контур ({0}, G02/G03 дуги): {1} вершин, {2} слоёв Z",
                        (cutSide == 0 ? "снаружи" : "внутри"), arcOffPath.Vertices.Count, zPasses);
                    return;
                }
            }

            List<PointF> disc = localPath.ToDiscretizedPoints(5.0);
            List<ScanPoint> scanPts = new List<ScanPoint>(disc.Count);
            for (int i = 0; i < disc.Count; i++)
                scanPts.Add(new ScanPoint("P" + i, disc[i].X, disc[i].Y, zTop, 0, "C"));

            // P3.1: V-Carving inside closed contour (variable depth by medial distance)
            if (op.VCarveEnabled && localPath.Closed && disc.Count >= 3)
            {
                double halfRad = Math.Max(10.0, Math.Min(75.0, op.VCarveAngleDeg * 0.5)) * Math.PI / 180.0;
                double tanHalf = Math.Tan(halfRad);
                ctx.Sb.AppendLine("' V-CARVE CONTOUR ANGLE=" + FmtM(op.VCarveAngleDeg) + " MAX_DEPTH=" + FmtM(depth));
                List<PointF> vcPts = ComputeOffsetContour(scanPts, true, 1, Math.Max(0.2, depth * tanHalf * 0.5));
                if (vcPts.Count < 3) vcPts = disc;
                EmitRapidZ(ctx, safeZ);
                EmitRapidXY(ctx, vcPts[0].X, vcPts[0].Y);
                EmitRapidZ(ctx, appZ);
                double d0 = PointToPolyDist(disc, vcPts[0].X, vcPts[0].Y);
                double z0Vc = zTop - Math.Min(depth, d0 / tanHalf);
                EmitCutZ(ctx, z0Vc, feedZ, 3);
                for (int vi = 1; vi <= vcPts.Count; vi++)
                {
                    PointF pt = vcPts[vi % vcPts.Count];
                    double dEdge = PointToPolyDist(disc, pt.X, pt.Y);
                    double zVc = zTop - Math.Min(depth, dEdge / tanHalf);
                    EmitCutXYZ(ctx, pt.X, pt.Y, zVc, feedXY, 1);
                }
                EmitRapidZ(ctx, safeZ);
                ctx.StatusText = "V-Carve по контуру (" + FmtM(op.VCarveAngleDeg) + "°)";
                return;
            }

            // P1.3: Arbitrary closed DXF contour pocket area clearing
            if (op.ContourPocketFill && localPath.Closed && disc.Count >= 3)
            {
                double origArea2 = 0.0;
                for (int i = 0; i < scanPts.Count; i++)
                {
                    ScanPoint a = scanPts[i], b = scanPts[(i + 1) % scanPts.Count];
                    origArea2 += a.X * b.Y - b.X * a.Y;
                }
                double prevAbsArea2 = Math.Abs(origArea2);
                double stepXY = Math.Max(0.2, toolD * (Math.Max(10.0, Math.Min(90.0, op.StepPct)) / 100.0));
                List<List<PointF>> rings = new List<List<PointF>>();
                for (int rk = 0; rk < 80; rk++)
                {
                    double off = offset + rk * stepXY;
                    List<PointF> rPoly = ComputeOffsetContour(scanPts, true, 1, off);
                    if (rPoly.Count < 3) break;
                    double a2 = 0.0;
                    for (int i = 0; i < rPoly.Count; i++)
                    {
                        PointF a = rPoly[i], b = rPoly[(i + 1) % rPoly.Count];
                        a2 += (double)a.X * b.Y - (double)b.X * a.Y;
                    }
                    double absA2 = Math.Abs(a2);
                    if (absA2 < Math.Max(0.1, toolD * toolD * 0.25)) break;
                    if (Math.Abs(origArea2) > 1e-6 && a2 * origArea2 <= 0.0) break;
                    if (absA2 >= prevAbsArea2 - 1e-6) break;
                    prevAbsArea2 = absA2;
                    rings.Add(rPoly);
                }
                if (rings.Count > 0)
                {
                    rings.Reverse(); // inner -> outer
                    ctx.Sb.AppendLine("' DXF CONTOUR POCKET FILL RINGS=" + rings.Count + " DEPTH=" + FmtM(depth));
                    for (int p = 1; p <= zPasses; p++)
                    {
                        double curZ = zTop - dz * p;
                        EmitRapidZ(ctx, safeZ);
                        for (int ri = 0; ri < rings.Count; ri++)
                        {
                            List<PointF> rp = rings[ri];
                            double a2 = 0.0;
                            for (int i = 0; i < rp.Count; i++)
                            {
                                PointF a = rp[i], b = rp[(i + 1) % rp.Count];
                                a2 += (double)a.X * b.Y - (double)b.X * a.Y;
                            }
                            if ((climb && a2 < 0) || (!climb && a2 > 0)) rp.Reverse();
                            if (ri == 0)
                            {
                                EmitRapidXY(ctx, rp[0].X, rp[0].Y);
                                EmitRapidZ(ctx, appZ);
                                EmitCutZ(ctx, curZ, feedZ, 3);
                            }
                            else
                            {
                                EmitCutXY(ctx, rp[0].X, rp[0].Y, feedEntry, 3);
                            }
                            for (int i = 1; i < rp.Count; i++)
                                EmitCutXY(ctx, rp[i].X, rp[i].Y, feedXY, 1);
                            EmitCutXY(ctx, rp[0].X, rp[0].Y, feedXY, 1);
                        }
                    }
                    EmitRapidZ(ctx, safeZ);
                    ctx.StatusText = string.Format(CultureInfo.InvariantCulture,
                        "Выборка DXF-кармана: {0} колец, {1} слоёв Z", rings.Count, zPasses);
                    return;
                }
            }

            List<PointF> offPts = ComputeOffsetContour(scanPts, localPath.Closed, cutSide, offset);
            if (offPts.Count < 2)
            {
                ctx.Sb.AppendLine("' ERROR: Offset contour failed");
                ctx.StatusText = "Ошибка построения эквидистанты контура!";
                return;
            }

            if (localPath.Closed && offPts.Count >= 3)
            {
                bool ccw = (cutSide == 1) ? climb : !climb;
                for (int p = 1; p <= zPasses; p++)
                {
                    double curZ = zTop - dz * p;
                    EmitRapidZ(ctx, safeZ);
                    List<PointF> passPoly = new List<PointF>(offPts);
                    if (tabsCount > 0 && curZ < tabZLevel - 1e-5)
                    {
                        ExecuteClosedPolyWithTabs(ctx, passPoly, curZ, tabZLevel, appZ, feedXY, feedZ, feedEntry, tabsCount, tabsW + toolD, ccw);
                    }
                    else
                    {
                        ExecuteClosedPolyWithStrategy(
                            ctx, passPoly, zTop, curZ, appZ, feedXY, feedZ, feedEntry,
                            leadSize, rampDeg, overlap, op.EntryZ, op.LeadType, ccw, (cutSide == 1), useG02);
                    }
                }
                EmitRapidZ(ctx, safeZ);
            }
            else
            {
                for (int p = 1; p <= zPasses; p++)
                {
                    double curZ = zTop - dz * p;
                    EmitRapidZ(ctx, safeZ);
                    EmitRapidXY(ctx, offPts[0].X, offPts[0].Y);
                    EmitRapidZ(ctx, appZ);
                    EmitCutZ(ctx, curZ, feedZ, 3);
                    for (int i = 1; i < offPts.Count; i++)
                        EmitCutXY(ctx, offPts[i].X, offPts[i].Y, feedXY, 1);
                }
                EmitRapidZ(ctx, safeZ);
            }

            ctx.StatusText = string.Format(CultureInfo.InvariantCulture,
                "Контур ({0}): {1} вершин, {2} слоёв Z{3}", (cutSide == 0 ? "снаружи" : "внутри"), localPath.Vertices.Count, zPasses, tabsCount > 0 ? (", мостики=" + tabsCount) : "");
        }

        private static void ExecuteClosedPolyWithTabs(
            GenContext ctx, List<PointF> poly, double curZ, double tabZ, double appZ,
            double feedXY, double feedZ, double feedEntry, int tabsCount, double effTabWidth, bool wantCcw)
        {
            if (poly == null || poly.Count < 3) return;
            List<PointF> pts = new List<PointF>(poly);
            double area2 = 0.0;
            for (int i = 0; i < pts.Count; i++)
            {
                PointF a = pts[i];
                PointF b = pts[(i + 1) % pts.Count];
                area2 += (double)a.X * b.Y - (double)b.X * a.Y;
            }
            bool isCcw = (area2 >= 0.0);
            if (isCcw != wantCcw) pts.Reverse();

            int n = pts.Count;
            double[] edgeLens = new double[n];
            double totalLen = 0.0;
            for (int i = 0; i < n; i++)
            {
                PointF a = pts[i];
                PointF b = pts[(i + 1) % n];
                double d = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
                edgeLens[i] = d;
                totalLen += d;
            }
            if (totalLen < 1e-3) return;

            double maxTabW = (totalLen / tabsCount) * 0.45;
            double tabW = Math.Min(effTabWidth, maxTabW);
            double halfW = tabW * 0.5;
            double[] tabStarts = new double[tabsCount];
            double[] tabEnds = new double[tabsCount];
            for (int k = 0; k < tabsCount; k++)
            {
                double center = (k + 0.5) * (totalLen / tabsCount);
                tabStarts[k] = Math.Max(0.0, center - halfW);
                tabEnds[k] = Math.Min(totalLen, center + halfW);
            }

            EmitRapidXY(ctx, pts[0].X, pts[0].Y);
            EmitRapidZ(ctx, appZ);
            EmitCutZ(ctx, curZ, feedZ, 3);

            bool inTab = false;
            double distSoFar = 0.0;
            for (int i = 0; i < n; i++)
            {
                PointF a = pts[i];
                PointF b = pts[(i + 1) % n];
                double eLen = edgeLens[i];
                if (eLen < 1e-6) continue;

                // Collect split parameters t in (0, 1) on this edge for tab start/end boundaries
                List<double> splits = new List<double>();
                splits.Add(0.0);
                splits.Add(1.0);
                double d0 = distSoFar;
                double d1 = distSoFar + eLen;
                for (int k = 0; k < tabsCount; k++)
                {
                    if (tabStarts[k] > d0 + 1e-5 && tabStarts[k] < d1 - 1e-5)
                        splits.Add((tabStarts[k] - d0) / eLen);
                    if (tabEnds[k] > d0 + 1e-5 && tabEnds[k] < d1 - 1e-5)
                        splits.Add((tabEnds[k] - d0) / eLen);
                }
                splits.Sort();

                for (int si = 0; si < splits.Count - 1; si++)
                {
                    double t0 = splits[si];
                    double t1 = splits[si + 1];
                    if (t1 - t0 < 1e-6) continue;
                    double midD = d0 + (t0 + t1) * 0.5 * eLen;
                    bool segInTab = false;
                    for (int k = 0; k < tabsCount; k++)
                    {
                        if (midD >= tabStarts[k] - 1e-5 && midD <= tabEnds[k] + 1e-5)
                        {
                            segInTab = true;
                            break;
                        }
                    }
                    double tx = a.X + (b.X - a.X) * t1;
                    double ty = a.Y + (b.Y - a.Y) * t1;
                    if (segInTab && !inTab)
                    {
                        EmitCutZ(ctx, tabZ, feedEntry, 3);
                        EmitCutXY(ctx, tx, ty, feedXY, 1);
                        inTab = true;
                    }
                    else if (!segInTab && inTab)
                    {
                        double segLen = (t1 - t0) * eLen;
                        if (segLen >= 0.4)
                        {
                            double rampDist = Math.Min(segLen * 0.5, Math.Max(0.4, Math.Abs(tabZ - curZ) * 2.0));
                            double rx = a.X + (b.X - a.X) * (t0 + (t1 - t0) * (rampDist / segLen));
                            double ry = a.Y + (b.Y - a.Y) * (t0 + (t1 - t0) * (rampDist / segLen));
                            EmitCutXYZ(ctx, rx, ry, curZ, feedEntry, 3);
                            EmitCutXY(ctx, tx, ty, feedXY, 1);
                        }
                        else
                        {
                            EmitCutZ(ctx, curZ, feedZ, 3);
                            EmitCutXY(ctx, tx, ty, feedXY, 1);
                        }
                        inTab = false;
                    }
                    else
                    {
                        EmitCutXY(ctx, tx, ty, feedXY, 1);
                    }
                }
                distSoFar = d1;
            }
            if (inTab)
                EmitCutZ(ctx, curZ, feedZ, 3);
        }

        public static List<PointF> ComputeContourTabMarkers(CamOperation op, WorkpieceSpec wp)
        {
            List<PointF> markers = new List<PointF>();
            if (op == null || op.Kind != CamOpKind.Contour || op.TabsCount <= 0 || op.Contour == null || !op.Contour.Closed)
                return markers;
            CamOperation effOp = op;
            if (wp != null && op.SetupSide == 1)
            {
                effOp = op.Clone();
                PartProject.MirrorOperationGeometryInPlace(effOp, wp, wp.FlipAxis == 1, wp.FlipAxis == 0);
            }
            List<PointF> disc = effOp.Contour.ToDiscretizedPoints(8.0);
            if (disc.Count < 3) return markers;
            double offCx, offCy;
            effOp.GetEffectiveCenterOffset(wp, out offCx, out offCy);
            double shiftX = (wp != null ? wp.BaseX : 0.0) + offCx;
            double shiftY = (wp != null ? wp.BaseY : 0.0) + offCy;

            bool isInternal = (effOp.CutSide == 1);
            bool ccwDir = isInternal ? effOp.ClimbCut : !effOp.ClimbCut;
            double area2 = 0.0;
            for (int i = 0; i < disc.Count; i++)
            {
                PointF a = disc[i], b = disc[(i + 1) % disc.Count];
                area2 += (a.X * b.Y - b.X * a.Y);
            }
            if ((ccwDir && area2 < 0) || (!ccwDir && area2 > 0))
                disc.Reverse();

            int n = disc.Count;
            double totalLen = 0.0;
            double[] lens = new double[n];
            for (int i = 0; i < n; i++)
            {
                PointF a = disc[i];
                PointF b = disc[(i + 1) % n];
                double d = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
                lens[i] = d;
                totalLen += d;
            }
            if (totalLen < 1e-3) return markers;

            int cnt = Math.Max(1, Math.Min(8, op.TabsCount));
            for (int k = 0; k < cnt; k++)
            {
                double target = (k + 0.5) * (totalLen / cnt);
                double acc = 0.0;
                for (int i = 0; i < n; i++)
                {
                    if (acc + lens[i] >= target || i == n - 1)
                    {
                        double t = (lens[i] > 1e-6) ? Math.Max(0.0, Math.Min(1.0, (target - acc) / lens[i])) : 0.0;
                        PointF a = disc[i];
                        PointF b = disc[(i + 1) % n];
                        markers.Add(new PointF((float)(shiftX + a.X + (b.X - a.X) * t), (float)(shiftY + a.Y + (b.Y - a.Y) * t)));
                        break;
                    }
                    acc += lens[i];
                }
            }
            return markers;
        }

        // === OPERATION 9: TEXT ENGRAVING (SINGLE-LINE STROKE FONT) ===
        private static void GenerateTextEngrave(
            GenContext ctx, CamOperation op, double wpBaseX, double wpBaseY, double zTop,
            double feedXY, double feedZ, double safeZ, double appZ)
        {
            string txt = op.EngraveText ?? "";
            if (txt.Trim().Length == 0)
            {
                ctx.Sb.AppendLine("' ERROR: Empty engraving text");
                ctx.StatusText = "Ошибка: пустой текст для гравировки!";
                return;
            }
            double offCx, offCy;
            op.GetEffectiveCenterOffset(ctx.Wp, out offCx, out offCy);
            double cx = wpBaseX + offCx;
            double cy = wpBaseY + offCy;
            double depth = Math.Max(0.05, op.Depth);
            double passZ = Math.Max(0.05, op.PassZ);
            ctx.CutToolD = Math.Max(0.2, op.ToolD);
            ctx.MaxCutDepth = Math.Max(ctx.MaxCutDepth, depth);

            List<List<PointF>> strokes = StrokeFontEngraver.BuildTextStrokes(
                txt, op.TextHeight, op.TextAngleDeg, op.TextMirrorX, cx, cy);
            if (strokes.Count == 0)
            {
                ctx.Sb.AppendLine("' ERROR: No drawable strokes in engraving text");
                ctx.StatusText = "Ошибка: нет символов для гравировки!";
                return;
            }

            int zPasses = Math.Max(1, (int)Math.Ceiling(depth / passZ - 1e-6));
            double dz = depth / zPasses;
            string safeTxtComment = txt.Replace('(', '[').Replace(')', ']').Replace('\r', ' ').Replace('\n', ' ');
            AppendLineSafe(ctx.Sb, "' TEXT ENGRAVE \"" + safeTxtComment + "\" H=" + FmtM(op.TextHeight) + " DEPTH=" + FmtM(depth) + " PASSES=" + zPasses);

            bool firstStroke = true;
            for (int p = 1; p <= zPasses; p++)
            {
                double curZ = zTop - dz * p;
                for (int si = 0; si < strokes.Count; si++)
                {
                    List<PointF> st = strokes[si];
                    if (st.Count < 2) continue;
                    if (firstStroke)
                    {
                        EmitRapidZ(ctx, safeZ);
                        EmitRapidXY(ctx, st[0].X, st[0].Y);
                        EmitRapidZ(ctx, appZ);
                        firstStroke = false;
                    }
                    else
                    {
                        EmitRapidZ(ctx, appZ);
                        EmitRapidXY(ctx, st[0].X, st[0].Y);
                    }
                    if (op.VCarveEnabled && st.Count >= 2)
                    {
                        double halfRad = Math.Max(10.0, Math.Min(75.0, op.VCarveAngleDeg * 0.5)) * Math.PI / 180.0;
                        double curDepth = dz * p;
                        double rampL = Math.Max(0.2, curDepth * Math.Tan(halfRad));
                        double dx0 = st[1].X - st[0].X, dy0 = st[1].Y - st[0].Y;
                        double l0 = Math.Sqrt(dx0 * dx0 + dy0 * dy0);
                        EmitCutZ(ctx, zTop, feedZ, 3);
                        if (l0 > 0.05)
                        {
                            double tIn = Math.Min(0.45, rampL / l0);
                            EmitCutXYZ(ctx, st[0].X + dx0 * tIn, st[0].Y + dy0 * tIn, curZ, feedXY, 1);
                        }
                        else
                        {
                            EmitCutZ(ctx, curZ, feedZ, 3);
                        }
                        for (int pi = 1; pi < st.Count - 1; pi++)
                            EmitCutXY(ctx, st[pi].X, st[pi].Y, feedXY, 1);
                        PointF aLast = st[st.Count - 2], bLast = st[st.Count - 1];
                        double dxL = bLast.X - aLast.X, dyL = bLast.Y - aLast.Y;
                        double lL = Math.Sqrt(dxL * dxL + dyL * dyL);
                        if (lL > 0.05)
                        {
                            double tOut = Math.Max(0.55, 1.0 - rampL / lL);
                            EmitCutXY(ctx, aLast.X + dxL * tOut, aLast.Y + dyL * tOut, feedXY, 1);
                            EmitCutXYZ(ctx, bLast.X, bLast.Y, zTop, feedXY, 1);
                        }
                        else
                        {
                            EmitCutXY(ctx, bLast.X, bLast.Y, feedXY, 1);
                        }
                    }
                    else
                    {
                        EmitCutZ(ctx, curZ, feedZ, 3);
                        for (int pi = 1; pi < st.Count; pi++)
                            EmitCutXY(ctx, st[pi].X, st[pi].Y, feedXY, 1);
                    }
                }
            }
            EmitRapidZ(ctx, safeZ);
            ctx.StatusText = string.Format(CultureInfo.InvariantCulture,
                "Гравировка \"{0}\": {1} штрихов, {2} слоёв Z", txt, strokes.Count, zPasses);
        }

        public static bool TryComputeOffsetContourPath(ContourPath src, int sideIdx, double offset, out ContourPath result)
        {
            result = null;
            if (src == null || src.Vertices == null || src.Vertices.Count < 2 || sideIdx == 2 || offset < 1e-6)
                return false;

            bool hasBulge = false;
            for (int i = 0; i < src.Vertices.Count; i++)
            {
                if (Math.Abs(src.Vertices[i].Bulge) > 1e-4) { hasBulge = true; break; }
            }
            if (!hasBulge) return false;

            int n = src.Vertices.Count;
            double area2 = src.Closed ? src.ComputeSignedArea2() : 1.0;
            double ccwSign = (src.Closed && area2 < 0.0) ? -1.0 : 1.0;
            double sideSign = (sideIdx == 0) ? 1.0 : -1.0;
            double s = ccwSign * sideSign;

            // Fast exact case: 2-vertex closed circle (bulge == ±1)
            if (src.Closed && n == 2 && Math.Abs(Math.Abs(src.Vertices[0].Bulge) - 1.0) < 1e-3 &&
                Math.Abs(Math.Abs(src.Vertices[1].Bulge) - 1.0) < 1e-3 &&
                (src.Vertices[0].Bulge * src.Vertices[1].Bulge > 0.0))
            {
                ContourVertex v0 = src.Vertices[0];
                ContourVertex v1 = src.Vertices[1];
                double cx = (v0.X + v1.X) * 0.5;
                double cy = (v0.Y + v1.Y) * 0.5;
                double r = Math.Sqrt((v1.X - v0.X) * (v1.X - v0.X) + (v1.Y - v0.Y) * (v1.Y - v0.Y)) * 0.5;
                double rNew = (sideIdx == 0) ? (r + offset) : (r - offset);
                if (rNew <= 0.05) return false;
                double ang = Math.Atan2(v0.Y - cy, v0.X - cx);
                ContourPath cp = new ContourPath();
                cp.Name = src.Name;
                cp.Closed = true;
                cp.Vertices.Add(new ContourVertex(cx + rNew * Math.Cos(ang), cy + rNew * Math.Sin(ang), v0.Bulge));
                cp.Vertices.Add(new ContourVertex(cx - rNew * Math.Cos(ang), cy - rNew * Math.Sin(ang), v1.Bulge));
                result = cp;
                return true;
            }

            // General tangent-continuous line/arc edge offset preserving Bulge arcs
            ContourPath outPath = new ContourPath();
            outPath.Name = src.Name;
            outPath.Closed = src.Closed;
            int edgeCount = src.Closed ? n : (n - 1);
            for (int i = 0; i < edgeCount; i++)
            {
                ContourVertex a = src.Vertices[i];
                ContourVertex b = src.Vertices[(i + 1) % n];
                double ax = a.X, ay = a.Y, bx = b.X, by = b.Y;
                double acx, acy, ar, asa, asw;
                if (ContourVertex.TryGetArcFromBulge(ax, ay, bx, by, a.Bulge, out acx, out acy, out ar, out asa, out asw))
                {
                    double arcSign = (asw >= 0.0) ? 1.0 : -1.0;
                    double rNew = ar + (s * arcSign * offset);
                    if (rNew <= 0.05) return false;
                    double sx = acx + rNew * Math.Cos(asa);
                    double sy = acy + rNew * Math.Sin(asa);
                    double ex = acx + rNew * Math.Cos(asa + asw);
                    double ey = acy + rNew * Math.Sin(asa + asw);
                    if (outPath.Vertices.Count == 0)
                        outPath.Vertices.Add(new ContourVertex(sx, sy, a.Bulge));
                    else
                    {
                        ContourVertex prev = outPath.Vertices[outPath.Vertices.Count - 1];
                        if (Math.Sqrt((prev.X - sx) * (prev.X - sx) + (prev.Y - sy) * (prev.Y - sy)) > 0.05)
                            return false;
                        prev.Bulge = a.Bulge;
                    }
                    if (!src.Closed || i < edgeCount - 1)
                        outPath.Vertices.Add(new ContourVertex(ex, ey, 0.0));
                    else
                    {
                        ContourVertex f = outPath.Vertices[0];
                        if (Math.Sqrt((ex - f.X) * (ex - f.X) + (ey - f.Y) * (ey - f.Y)) > 0.05)
                            return false;
                    }
                }
                else
                {
                    double dx = bx - ax, dy = by - ay;
                    double len = Math.Sqrt(dx * dx + dy * dy);
                    if (len < 1e-5) continue;
                    double nx = (dy / len) * s, ny = (-dx / len) * s;
                    double sx = ax + nx * offset, sy = ay + ny * offset;
                    double ex = bx + nx * offset, ey = by + ny * offset;
                    if (outPath.Vertices.Count == 0)
                        outPath.Vertices.Add(new ContourVertex(sx, sy, 0.0));
                    else
                    {
                        ContourVertex prev = outPath.Vertices[outPath.Vertices.Count - 1];
                        if (Math.Sqrt((prev.X - sx) * (prev.X - sx) + (prev.Y - sy) * (prev.Y - sy)) > 0.05)
                            return false;
                    }
                    if (!src.Closed || i < edgeCount - 1)
                        outPath.Vertices.Add(new ContourVertex(ex, ey, 0.0));
                    else
                    {
                        ContourVertex f = outPath.Vertices[0];
                        if (Math.Sqrt((ex - f.X) * (ex - f.X) + (ey - f.Y) * (ey - f.Y)) > 0.05)
                            return false;
                    }
                }
            }
            if (outPath.Vertices.Count < (src.Closed ? 3 : 2)) return false;
            result = outPath;
            return true;
        }

        private static double PointToPolyDist(List<PointF> poly, double px, double py)
        {
            double best = double.MaxValue;
            int n = poly.Count;
            for (int i = 0; i < n; i++)
            {
                PointF a = poly[i];
                PointF b = poly[(i + 1) % n];
                double dx = b.X - a.X, dy = b.Y - a.Y;
                double l2 = dx * dx + dy * dy;
                double t = (l2 > 1e-8) ? Math.Max(0.0, Math.Min(1.0, ((px - a.X) * dx + (py - a.Y) * dy) / l2)) : 0.0;
                double qx = a.X + t * dx, qy = a.Y + t * dy;
                double d = Math.Sqrt((px - qx) * (px - qx) + (py - qy) * (py - qy));
                if (d < best) best = d;
            }
            return best;
        }

        private static void EmitContourPreview(GenContext ctx, ContourPath path, double zTop)
        {
            int n = path.Vertices.Count;
            int edges = path.Closed ? n : (n - 1);
            for (int i = 0; i < edges; i++)
            {
                ContourVertex a = path.Vertices[i];
                ContourVertex b = path.Vertices[(i + 1) % n];
                double cx, cy, r, sa, sw;
                if (ContourVertex.TryGetArcFromBulge(a.X, a.Y, b.X, b.Y, a.Bulge, out cx, out cy, out r, out sa, out sw))
                {
                    int steps = Math.Max(6, (int)Math.Ceiling(Math.Abs(sw) / (5.0 * Math.PI / 180.0)));
                    double px = a.X, py = a.Y;
                    for (int k = 1; k <= steps; k++)
                    {
                        double ang = sa + sw * ((double)k / steps);
                        double nx = cx + r * Math.Cos(ang);
                        double ny = cy + r * Math.Sin(ang);
                        AddPreviewSeg(ctx, px, py, zTop, nx, ny, zTop, 2);
                        px = nx; py = ny;
                    }
                }
                else
                {
                    AddPreviewSeg(ctx, a.X, a.Y, zTop, b.X, b.Y, zTop, 2);
                }
            }
        }

        private static double ComputeContourArcLength(ContourPath path, out List<double> edgeLengths)
        {
            int n = path.Vertices.Count;
            int edges = path.Closed ? n : (n - 1);
            edgeLengths = new List<double>(edges);
            double total = 0.0;
            for (int i = 0; i < edges; i++)
            {
                ContourVertex a = path.Vertices[i];
                ContourVertex b = path.Vertices[(i + 1) % n];
                double cx, cy, r, sa, sw;
                double len;
                if (ContourVertex.TryGetArcFromBulge(a.X, a.Y, b.X, b.Y, a.Bulge, out cx, out cy, out r, out sa, out sw))
                    len = r * Math.Abs(sw);
                else
                    len = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
                edgeLengths.Add(len);
                total += len;
            }
            return total;
        }

        private static void EmitContourEdges(GenContext ctx, ContourPath path, double zStart, double zEnd, double feed, int visKind, bool useG02)
        {
            List<double> edgeLengths;
            double totalLen = Math.Max(1e-6, ComputeContourArcLength(path, out edgeLengths));
            int n = path.Vertices.Count;
            int edges = path.Closed ? n : (n - 1);
            bool isFlat = Math.Abs(zEnd - zStart) < 1e-6;
            double acc = 0.0;

            for (int i = 0; i < edges; i++)
            {
                ContourVertex a = path.Vertices[i];
                ContourVertex b = path.Vertices[(i + 1) % n];
                double zS = isFlat ? zStart : (zStart + (zEnd - zStart) * (acc / totalLen));
                acc += edgeLengths[i];
                double zE = isFlat ? zEnd : (zStart + (zEnd - zStart) * (acc / totalLen));

                double cx, cy, r, sa, sw;
                if (ContourVertex.TryGetArcFromBulge(a.X, a.Y, b.X, b.Y, a.Bulge, out cx, out cy, out r, out sa, out sw))
                {
                    int steps = Math.Max(8, (int)Math.Ceiling(Math.Abs(sw) / (5.0 * Math.PI / 180.0)));
                    EmitArcSegments(ctx, cx, cy, r, sa, sw, zS, zE, feed, steps, visKind, useG02);
                }
                else
                {
                    if (isFlat)
                        EmitCutXY(ctx, b.X, b.Y, feed, visKind);
                    else
                        EmitCutXYZ(ctx, b.X, b.Y, zE, feed, visKind);
                }
            }
        }

        private static void ExecuteClosedBulgeContourPass(
            GenContext ctx, ContourPath path, double appZ, double zStartEntry, double zCut,
            double feedXY, double feedZ, double feedEntry, double leadSize, double rampDeg,
            double overlap, int entryZ, int leadType, bool ccwDir, bool useG02, double safeZ)
        {
            ContourVertex v0 = path.Vertices[0];
            ContourVertex v1 = path.Vertices[1 % path.Vertices.Count];

            // Tangent at v0 (arc-aware!)
            double tx, ty;
            double cx0, cy0, r0, sa0, sw0;
            if (ContourVertex.TryGetArcFromBulge(v0.X, v0.Y, v1.X, v1.Y, v0.Bulge, out cx0, out cy0, out r0, out sa0, out sw0))
            {
                double sign = (sw0 >= 0) ? 1.0 : -1.0;
                tx = -Math.Sin(sa0) * sign;
                ty = Math.Cos(sa0) * sign;
            }
            else
            {
                double dx = v1.X - v0.X, dy = v1.Y - v0.Y;
                double l = Math.Max(1e-6, Math.Sqrt(dx * dx + dy * dy));
                tx = dx / l; ty = dy / l;
            }
            double freeNx = ccwDir ? ty : -ty;
            double freeNy = ccwDir ? -tx : tx;
            double leadUse = Math.Max(0.2, leadSize);

            double inCx = v0.X + freeNx * leadUse;
            double inCy = v0.Y + freeNy * leadUse;
            double inSx = v0.X - tx * leadUse + freeNx * leadUse;
            double inSy = v0.Y - ty * leadUse + freeNy * leadUse;
            double inSA = Math.Atan2(inSy - inCy, inSx - inCx);
            double inEA = Math.Atan2(v0.Y - inCy, v0.X - inCx);
            double inSweep = inEA - inSA;
            while (inSweep > Math.PI) inSweep -= 2.0 * Math.PI;
            while (inSweep < -Math.PI) inSweep += 2.0 * Math.PI;

            EmitRapidZ(ctx, safeZ);
            if (leadType == 2)
                EmitRapidXY(ctx, v0.X, v0.Y);
            else if (leadType == 0)
                EmitRapidXY(ctx, inSx, inSy);
            else
                EmitRapidXY(ctx, v0.X - tx * leadUse + freeNx * (leadUse * 0.5), v0.Y - ty * leadUse + freeNy * (leadUse * 0.5));

            // Rapid plunge ONLY to safe appZ above stock, lead-in horizontally to v0, then feed down in Z
            EmitRapidZ(ctx, appZ);
            if (leadType == 0)
                EmitArcSegments(ctx, inCx, inCy, leadUse, inSA, inSweep, appZ, appZ, feedEntry, 12, 3, useG02);
            else if (leadType == 1)
                EmitCutXY(ctx, v0.X, v0.Y, feedEntry, 3);

            if (entryZ == 0)
            {
                EmitCutZ(ctx, zCut, feedZ, 3);
            }
            else
            {
                List<double> lens;
                double perim = Math.Max(0.1, ComputeContourArcLength(path, out lens));
                double dropTotal = Math.Max(0.05, zStartEntry - zCut);
                double dzPerLoop = Math.Max(0.3, perim * Math.Tan(rampDeg * Math.PI / 180.0));
                int loops = (entryZ == 1) ? 1 : Math.Max(1, (int)Math.Ceiling(dropTotal / dzPerLoop - 1e-6));
                EmitCutZ(ctx, zStartEntry, feedZ, 3);
                for (int lp = 1; lp <= loops; lp++)
                {
                    double zS = zStartEntry - (dropTotal * (lp - 1)) / loops;
                    double zE = zStartEntry - (dropTotal * lp) / loops;
                    EmitContourEdges(ctx, path, zS, zE, feedEntry, 3, useG02);
                }
            }

            // Flat full-depth finish pass
            EmitContourEdges(ctx, path, zCut, zCut, feedXY, 1, useG02);

            double outTx = tx, outTy = ty, outFreeNx = freeNx, outFreeNy = freeNy;
            if (overlap > 0.05)
            {
                double edge0Len;
                if (ContourVertex.TryGetArcFromBulge(v0.X, v0.Y, v1.X, v1.Y, v0.Bulge, out cx0, out cy0, out r0, out sa0, out sw0))
                {
                    edge0Len = r0 * Math.Abs(sw0);
                    double ovLen = Math.Min(overlap, edge0Len * 0.5);
                    double ovSweep = (sw0 >= 0 ? 1.0 : -1.0) * (ovLen / Math.Max(1e-6, r0));
                    EmitArcSegments(ctx, cx0, cy0, r0, sa0, ovSweep, zCut, zCut, feedXY, 8, 1, useG02);
                    double endA = sa0 + ovSweep;
                    double sign = (sw0 >= 0) ? 1.0 : -1.0;
                    outTx = -Math.Sin(endA) * sign;
                    outTy = Math.Cos(endA) * sign;
                    outFreeNx = ccwDir ? outTy : -outTy;
                    outFreeNy = ccwDir ? -outTx : outTx;
                }
                else
                {
                    double dx = v1.X - v0.X, dy = v1.Y - v0.Y;
                    edge0Len = Math.Sqrt(dx * dx + dy * dy);
                    double ov = Math.Min(overlap, edge0Len * 0.5);
                    if (ov > 0.02) EmitCutXY(ctx, v0.X + tx * ov, v0.Y + ty * ov, feedXY, 1);
                }
            }

            if (leadType == 0)
            {
                double outCx = ctx.CurX + outFreeNx * leadUse;
                double outCy = ctx.CurY + outFreeNy * leadUse;
                double outEx = ctx.CurX + outTx * leadUse + outFreeNx * leadUse;
                double outEy = ctx.CurY + outTy * leadUse + outFreeNy * leadUse;
                double outSA = Math.Atan2(ctx.CurY - outCy, ctx.CurX - outCx);
                double outEA = Math.Atan2(outEy - outCy, outEx - outCx);
                double outSweep = outEA - outSA;
                while (outSweep > Math.PI) outSweep -= 2.0 * Math.PI;
                while (outSweep < -Math.PI) outSweep += 2.0 * Math.PI;
                EmitArcSegments(ctx, outCx, outCy, leadUse, outSA, outSweep, zCut, zCut, feedEntry, 12, 3, useG02);
            }
            else if (leadType == 1)
            {
                EmitCutXY(ctx, ctx.CurX + outTx * (leadUse * 0.5) + outFreeNx * Math.Max(0.5, leadUse * 0.5),
                               ctx.CurY + outTy * (leadUse * 0.5) + outFreeNy * Math.Max(0.5, leadUse * 0.5), feedEntry, 3);
            }
        }

        // === STRICT TEXT-LEVEL G-CODE VERIFIER ===
        private static readonly Regex rxWordCoord = new Regex(@"([A-Z])\s*([+-]?\d+(?:\.\d+)?)", RegexOptions.Compiled);
        private static readonly Regex rxBannedCode = new Regex(@"(?<![A-Z0-9])(G40|G49|G80|G81|G83)(?![0-9])", RegexOptions.Compiled);
        private static readonly Regex rxG90 = new Regex(@"(?<![A-Z0-9])G90(?![0-9])", RegexOptions.Compiled);
        private static readonly Regex rxG91 = new Regex(@"(?<![A-Z0-9])G91(?![0-9])", RegexOptions.Compiled);
        private static readonly Regex rxG17 = new Regex(@"(?<![A-Z0-9])G17(?![0-9])", RegexOptions.Compiled);
        private static readonly Regex rxM30 = new Regex(@"(?<![A-Z0-9])M30(?![0-9])", RegexOptions.Compiled);
        private static readonly Regex rxG02 = new Regex(@"(?<![A-Z0-9])G0?2(?![0-9])", RegexOptions.Compiled);
        private static readonly Regex rxG03 = new Regex(@"(?<![A-Z0-9])G0?3(?![0-9])", RegexOptions.Compiled);

        public static bool VerifyGCodeText(string gcode, out string err)
        {
            err = "";
            if (string.IsNullOrEmpty(gcode))
            {
                err = "Пустой G-код";
                return false;
            }
            if (gcode.IndexOf("' ERROR:", StringComparison.Ordinal) >= 0)
            {
                err = "G-код содержит ошибку (' ERROR:)";
                return false;
            }
            if (gcode.IndexOf('(') >= 0 || gcode.IndexOf(')') >= 0)
            {
                err = "Найдены запрещённые скобки '(' или ')'";
                return false;
            }
            if (gcode.IndexOf('%') >= 0)
            {
                err = "Найден запрещённый символ '%'";
                return false;
            }
            for (int i = 0; i < gcode.Length; i++)
            {
                char ch = gcode[i];
                if (ch >= 128 || ch == 127 || (ch < 32 && ch != '\r' && ch != '\n'))
                {
                    err = "Найден недопустимый символ в позиции " + i;
                    return false;
                }
            }

            string[] lines = gcode.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
            bool hasG90 = false;
            bool hasG17 = false;
            bool hasM30 = false;
            bool absMode = true;
            double curX = 0.0, curY = 0.0;

            for (int li = 0; li < lines.Length; li++)
            {
                string raw = lines[li].Trim();
                if (raw.Length == 0 || raw[0] == '\'') continue;
                int ap = raw.IndexOf('\'');
                string code = (ap >= 0) ? raw.Substring(0, ap).Trim() : raw;
                if (code.Length == 0) continue;
                string upper = code.ToUpperInvariant();
                if (upper.IndexOf("NAN", StringComparison.Ordinal) >= 0 ||
                    upper.IndexOf("INFINITY", StringComparison.Ordinal) >= 0)
                {
                    err = string.Format(CultureInfo.InvariantCulture, "Строка {0}: недопустимое числовое значение (NaN/Infinity)", li + 1);
                    return false;
                }

                Match mBan = rxBannedCode.Match(upper);
                if (mBan.Success)
                {
                    err = string.Format(CultureInfo.InvariantCulture, "Строка {0}: запрещённый код {1}", li + 1, mBan.Groups[1].Value);
                    return false;
                }

                if (rxG90.IsMatch(upper)) { hasG90 = true; absMode = true; }
                if (rxG91.IsMatch(upper)) { absMode = false; }
                if (rxG17.IsMatch(upper)) { hasG17 = true; }
                if (rxM30.IsMatch(upper)) { hasM30 = true; }

                bool hasX = false, hasY = false, hasI = false, hasJ = false;
                double valX = 0, valY = 0, valI = 0, valJ = 0;
                bool isG02 = rxG02.IsMatch(upper);
                bool isG03 = rxG03.IsMatch(upper);

                MatchCollection mc = rxWordCoord.Matches(upper);
                for (int mi = 0; mi < mc.Count; mi++)
                {
                    char letter = mc[mi].Groups[1].Value[0];
                    double num;
                    if (!double.TryParse(mc[mi].Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out num))
                        continue;
                    if (letter == 'X') { hasX = true; valX = num; }
                    else if (letter == 'Y') { hasY = true; valY = num; }
                    else if (letter == 'I') { hasI = true; valI = num; }
                    else if (letter == 'J') { hasJ = true; valJ = num; }
                }

                double nextX = hasX ? (absMode ? valX : (curX + valX)) : curX;
                double nextY = hasY ? (absMode ? valY : (curY + valY)) : curY;

                if (isG02 || isG03)
                {
                    if (!hasI && !hasJ)
                    {
                        err = string.Format(CultureInfo.InvariantCulture, "Строка {0}: дуга G02/G03 без I/J", li + 1);
                        return false;
                    }
                    double rStart = Math.Sqrt(valI * valI + valJ * valJ);
                    if (rStart <= 0.001 || double.IsNaN(rStart) || double.IsInfinity(rStart))
                    {
                        err = string.Format(CultureInfo.InvariantCulture, "Строка {0}: нулевой радиус дуги (I={1:0.###}, J={2:0.###})", li + 1, valI, valJ);
                        return false;
                    }
                    double cx = curX + valI;
                    double cy = curY + valJ;
                    double rEnd = Math.Sqrt((nextX - cx) * (nextX - cx) + (nextY - cy) * (nextY - cy));
                    if (Math.Abs(rStart - rEnd) >= 0.005)
                    {
                        err = string.Format(CultureInfo.InvariantCulture,
                            "Строка {0}: несоответствие радиусов дуги rStart={1:0.0000} rEnd={2:0.0000}", li + 1, rStart, rEnd);
                        return false;
                    }
                }

                curX = nextX;
                curY = nextY;
            }

            if (!hasG90 || !hasG17)
            {
                err = "Отсутствует заголовок G90 G17";
                return false;
            }
            if (!hasM30)
            {
                err = "Отсутствует завершение M30";
                return false;
            }
            return true;
        }
    }
}
