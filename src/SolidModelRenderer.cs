using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NcStudioProbeGen
{
    public class SolidModelRenderer : IDisposable
    {
        private struct Vec2
        {
            public double X;
            public double Y;
            public Vec2(double x, double y)
            {
                X = x;
                Y = y;
            }
        }

        private struct WallQuad
        {
            public PointF P0;
            public PointF P1;
            public PointF P2;
            public PointF P3;
            public double Depth;
            public Color Fill;
            public bool DrawEdge03; // vertical edge P0-P3
            public bool DrawEdge12; // vertical edge P1-P2
            public bool DrawTop;    // edge P3-P2
            public bool DrawBot;    // edge P0-P1
        }

        private class CutoutInfo
        {
            public CamOperation Op;
            public List<Vec2> InnerLoop;
            public List<Vec2> OuterChamferLoop;
            public double CenterX;
            public double CenterY;
            public double TopZ;
            public double BotZ;
            public double ChamferSize;
            public bool IsRound; // smooth curve (no vertical crease on every segment)
            public double CenterDepth;
        }

        private class BossInfo
        {
            public CamOperation Op;
            public List<Vec2> OuterLoop;
            public List<Vec2> InnerTopLoop;
            public List<Vec2> ClearZoneLoop;
            public double CenterX;
            public double CenterY;
            public double BotZ;
            public double TopZ;
            public double ChamferSize;
            public bool IsRound;
            public double CenterDepth;
        }

        // Light vectors in camera space (normalized)
        private const double LX = -0.35;
        private const double LY = 0.70;
        private const double LZ = 0.62;
        private const double HX = -0.20;
        private const double HY = 0.39;
        private const double HZ = 0.90;

        private static readonly Color ColTopAluminum = Color.FromArgb(154, 169, 188);    // #9AA9BC
        private static readonly Color ColSideAluminum = Color.FromArgb(124, 142, 163);   // #7C8EA3
        private static readonly Color ColBossTop = Color.FromArgb(172, 187, 205);        // #ACBBCD
        private static readonly Color ColPocketFloor = Color.FromArgb(106, 124, 146);    // #6A7C92
        private static readonly Color ColPocketWall = Color.FromArgb(110, 127, 148);     // #6E7F94
        private static readonly Color ColChamfer = Color.FromArgb(226, 238, 250);        // #E2EEFA
        private static readonly Color ColBottom = Color.FromArgb(84, 98, 118);           // #546276
        private static readonly Color ColEdge = Color.FromArgb(38, 50, 66);              // #263242
        private static readonly Color ColEdgeSoft = Color.FromArgb(120, 38, 50, 66);
        private static readonly Color ColStockAmber = Color.FromArgb(185, 230, 162, 60); // #E6A23C

        public void InvalidateModel()
        {
            // Pure vector renderer rebuilds cleanly from live PartProject each frame (< 5 ms).
        }

        public void Dispose()
        {
            // No unmanaged GDI/Bitmap resources retained.
        }

        public void Render3D(
            Graphics g,
            Rectangle bounds,
            PartProject proj,
            double yaw,
            double pitch,
            double zoom,
            double panX,
            double panY,
            double zScale,
            bool fastPreview)
        {
            if (g == null || proj == null || proj.Workpiece == null) return;
            if (bounds.Width < 8 || bounds.Height < 8) return;

            WorkpieceSpec wp = proj.Workpiece;
            double sx0, sy0, sx1, sy1;
            wp.GetLocalStockBounds(out sx0, out sy0, out sx1, out sy1);
            double rad = wp.AngleDeg * Math.PI / 180.0;
            double cA = Math.Cos(rad);
            double sA = Math.Sin(rad);
            bool rotActive = wp.ApplyRotation && Math.Abs(wp.AngleDeg) > 1e-4;

            double minX = 0.0, maxX = 0.0, minY = 0.0, maxY = 0.0;
            double minZ = Math.Min(0.0, wp.ZTop - wp.Thickness - Math.Max(0.0, wp.StockBottomZ));
            double maxZ = Math.Max(0.0, wp.ZTop + Math.Max(0.0, wp.StockTopZ));
            bool hasAny = false;
            double stX = Math.Max(0.0, wp.StockSideX);
            double stY = Math.Max(0.0, wp.StockSideY);
            double[,] stockCorners = new double[,]
            {
                { sx0 - stX, sy0 - stY },
                { sx1 + stX, sy0 - stY },
                { sx1 + stX, sy1 + stY },
                { sx0 - stX, sy1 + stY }
            };
            for (int i = 0; i < 4; i++)
            {
                double rx, ry;
                CamProjectGenerator.RotateXY(stockCorners[i, 0], stockCorners[i, 1], wp.BaseX, wp.BaseY, cA, sA, rotActive, out rx, out ry);
                if (!hasAny) { minX = maxX = rx; minY = maxY = ry; hasAny = true; }
                else
                {
                    if (rx < minX) minX = rx; if (rx > maxX) maxX = rx;
                    if (ry < minY) minY = ry; if (ry > maxY) maxY = ry;
                }
            }
            if (0.0 < minX) minX = 0.0; if (0.0 > maxX) maxX = 0.0;
            if (0.0 < minY) minY = 0.0; if (0.0 > maxY) maxY = 0.0;

            Render3D(g, bounds, proj, yaw, pitch, zoom, panX, panY, zScale, fastPreview,
                minX, maxX, minY, maxY, minZ, maxZ);
        }

        public void Render3D(
            Graphics g,
            Rectangle bounds,
            PartProject proj,
            double yaw,
            double pitch,
            double zoom,
            double panX,
            double panY,
            double zScale,
            bool fastPreview,
            double sceneMinX,
            double sceneMaxX,
            double sceneMinY,
            double sceneMaxY,
            double sceneMinZ,
            double sceneMaxZ)
        {
            if (g == null || proj == null || proj.Workpiece == null) return;
            if (bounds.Width < 8 || bounds.Height < 8) return;

            SmoothingMode prevSmooth = g.SmoothingMode;
            LineJoin prevJoin = LineJoin.Round;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            WorkpieceSpec wp = proj.Workpiece;
            double sx0, sy0, sx1, sy1;
            wp.GetLocalStockBounds(out sx0, out sy0, out sx1, out sy1);
            if (sx1 - sx0 < 0.5) sx1 = sx0 + 1.0;
            if (sy1 - sy0 < 0.5) sy1 = sy0 + 1.0;

            double zTop = wp.ZTop;
            double thick = Math.Max(0.2, wp.Thickness);
            double zBot = zTop - thick;
            double rad = wp.AngleDeg * Math.PI / 180.0;
            double cA = Math.Cos(rad);
            double sA = Math.Sin(rad);
            bool rotActive = wp.ApplyRotation && Math.Abs(wp.AngleDeg) > 1e-4;

            // Exact projection matching UnifiedWorkspaceForm.cs
            double mCx = (sceneMinX + sceneMaxX) * 0.5;
            double mCy = (sceneMinY + sceneMaxY) * 0.5;
            double mCz = (sceneMinZ + sceneMaxZ) * 0.5;
            double zMul = (zScale > 0.01) ? zScale : 1.5;
            double maxD = Math.Max(Math.Max(10.0, sceneMaxX - sceneMinX), Math.Max(sceneMaxY - sceneMinY, (sceneMaxZ - sceneMinZ) * zMul));
            double mScale = (Math.Min(bounds.Width - 60, bounds.Height - 64) / (maxD * 1.25)) * zoom;
            double mOx = bounds.Left + bounds.Width * 0.5 + panX;
            double mOy = bounds.Top + bounds.Height * 0.5 + panY;

            double cyaw = Math.Cos(yaw);
            double syaw = Math.Sin(yaw);
            double cp = Math.Cos(pitch);
            double sp = Math.Sin(pitch);

            int arcSegs = fastPreview ? 6 : 10;
            int circleSegs = fastPreview ? 24 : 44;
            int slotArcSegs = fastPreview ? 10 : 18;

            // Analyze operations
            double stockTopZ = zTop;
            double stockChamferSize = 0.0;
            double fullBossDepth = 0.0;
            bool hasFullBoss = false;

            List<CamOperation> ops = proj.Operations ?? new List<CamOperation>();
            Dictionary<int, double> chamferByParent = new Dictionary<int, double>();

            for (int i = 0; i < ops.Count; i++)
            {
                CamOperation op = ops[i];
                if (op == null || !op.Enabled) continue;
                if (proj.ActiveSetupSide >= 0 && (op.SetupSide == 1 ? 1 : 0) != proj.ActiveSetupSide) continue;
                if (proj.ActiveSetupSide == 1 && op.SetupSide == 1)
                {
                    op = op.Clone();
                    PartProject.MirrorOperationGeometryInPlace(op, wp, wp.FlipAxis == 1, wp.FlipAxis == 0);
                }

                if (op.Kind == CamOpKind.FaceMill)
                {
                    double offCx, offCy;
                    op.GetEffectiveCenterOffset(wp, out offCx, out offCy);
                    double ocx = wp.BaseX + offCx;
                    double ocy = wp.BaseY + offCy;
                    double hx = Math.Max(0.5, op.WidthX * 0.5) + Math.Max(0.0, op.OverX);
                    double hy = Math.Max(0.5, op.WidthY * 0.5) + Math.Max(0.0, op.OverY);
                    if (ocx - hx <= sx0 + 0.05 && ocx + hx >= sx1 - 0.05 &&
                        ocy - hy <= sy0 + 0.05 && ocy + hy >= sy1 - 0.05)
                    {
                        double fz = Math.Max(zBot, zTop - Math.Max(0.0, op.Depth));
                        if (fz < stockTopZ) stockTopZ = fz;
                    }
                }
                else if (op.Kind == CamOpKind.Chamfer45)
                {
                    double cs = Math.Max(0.0, op.ChamferSize);
                    if (cs > 0.01)
                    {
                        if (op.ParentOpId == 0 || (op.ParentOpId < 0 && op.ChamferGeom == 0))
                        {
                            if (cs > stockChamferSize) stockChamferSize = cs;
                        }
                        else if (op.ParentOpId > 0)
                        {
                            double prev;
                            if (!chamferByParent.TryGetValue(op.ParentOpId, out prev) || cs > prev)
                                chamferByParent[op.ParentOpId] = cs;
                        }
                    }
                }
                else if (op.Kind == CamOpKind.Boss && op.BossClearMargin <= 0.0)
                {
                    hasFullBoss = true;
                    double d = Math.Max(0.0, op.StartZ) + Math.Max(0.0, op.Depth);
                    if (d > fullBossDepth) fullBossDepth = d;
                }
            }

            // Clamp stock chamfer to safe value
            double stockHalfMin = (wp.Shape == 1)
                ? Math.Max(0.5, wp.WidthX * 0.5)
                : Math.Min((sx1 - sx0) * 0.5, (sy1 - sy0) * 0.5);
            if (stockChamferSize > stockHalfMin * 0.4) stockChamferSize = stockHalfMin * 0.4;
            if (stockChamferSize > (stockTopZ - zBot) * 0.8) stockChamferSize = Math.Max(0.0, (stockTopZ - zBot) * 0.8);

            // Effective deck level of main workpiece body
            double deckZ = hasFullBoss ? Math.Max(zBot, stockTopZ - fullBossDepth) : stockTopZ;
            double outerWallTopZ = hasFullBoss ? deckZ : (deckZ - stockChamferSize);

            // Build stock base contour (CCW)
            List<Vec2> stockOuterLoop;
            List<Vec2> stockTopLoop;
            double wcx = (sx0 + sx1) * 0.5;
            double wcy = (sy0 + sy1) * 0.5;
            if (wp.Shape == 1)
            {
                double r = Math.Max(0.5, wp.WidthX * 0.5);
                stockOuterLoop = BuildCircleLoop(wp.BaseX, wp.BaseY, r, circleSegs);
                stockTopLoop = (!hasFullBoss && stockChamferSize > 0.01)
                    ? BuildCircleLoop(wp.BaseX, wp.BaseY, Math.Max(0.1, r - stockChamferSize), circleSegs)
                    : stockOuterLoop;
            }
            else
            {
                double hx = (sx1 - sx0) * 0.5;
                double hy = (sy1 - sy0) * 0.5;
                stockOuterLoop = BuildRoundedRectLoop(wcx, wcy, hx, hy, 0.0, arcSegs);
                stockTopLoop = (!hasFullBoss && stockChamferSize > 0.01)
                    ? BuildRoundedRectLoop(wcx, wcy, Math.Max(0.1, hx - stockChamferSize), Math.Max(0.1, hy - stockChamferSize), 0.0, arcSegs)
                    : stockOuterLoop;
            }

            // Collect cutouts & bosses
            List<CutoutInfo> cutouts = new List<CutoutInfo>();
            List<BossInfo> bosses = new List<BossInfo>();

            for (int i = 0; i < ops.Count; i++)
            {
                CamOperation op = ops[i];
                if (op == null || !op.Enabled) continue;
                if (proj.ActiveSetupSide >= 0 && (op.SetupSide == 1 ? 1 : 0) != proj.ActiveSetupSide) continue;
                if (proj.ActiveSetupSide == 1 && op.SetupSide == 1)
                {
                    op = op.Clone();
                    PartProject.MirrorOperationGeometryInPlace(op, wp, wp.FlipAxis == 1, wp.FlipAxis == 0);
                }

                double offCx, offCy;
                op.GetEffectiveCenterOffset(wp, out offCx, out offCy);
                double ocx = wp.BaseX + offCx;
                double ocy = wp.BaseY + offCy;
                double depth = Math.Max(0.0, op.Depth);
                double opStartZ = Math.Max(0.0, op.StartZ);
                double opTopZ = Math.Max(zBot, Math.Min(deckZ, stockTopZ - opStartZ));

                double cSize = 0.0;
                chamferByParent.TryGetValue(op.Id, out cSize);

                if (op.Kind == CamOpKind.RectPocket)
                {
                    double hx = Math.Max(0.1, op.WidthX * 0.5);
                    double hy = Math.Max(0.1, op.WidthY * 0.5);
                    double cr = Math.Min(Math.Max(0.0, op.CornerRadius), Math.Min(hx, hy));
                    double cTop = opTopZ;
                    double cBot = Math.Max(zBot, cTop - depth);
                    double cClamped = Math.Min(cSize, Math.Max(0.0, cTop - cBot) * 0.9);
                    AddCutout(cutouts, op,
                        BuildRoundedRectLoop(ocx, ocy, hx, hy, cr, arcSegs),
                        (cClamped > 0.01) ? BuildRoundedRectLoop(ocx, ocy, hx + cClamped, hy + cClamped, cr + cClamped, arcSegs) : null,
                        ocx, ocy, cTop, cBot, cClamped, cr > 0.01,
                        wp.BaseX, wp.BaseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, cyaw, syaw, cp, sp);
                }
                else if (op.Kind == CamOpKind.HoleSingle)
                {
                    double r = Math.Max(0.1, op.HoleD * 0.5);
                    double cTop = opTopZ;
                    double cBot = Math.Max(zBot, cTop - depth);
                    double cClamped = Math.Min(cSize, Math.Max(0.0, cTop - cBot) * 0.9);
                    AddCutout(cutouts, op,
                        BuildCircleLoop(ocx, ocy, r, circleSegs),
                        (cClamped > 0.01) ? BuildCircleLoop(ocx, ocy, r + cClamped, circleSegs) : null,
                        ocx, ocy, cTop, cBot, cClamped, true,
                        wp.BaseX, wp.BaseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, cyaw, syaw, cp, sp);
                }
                else if (op.Kind == CamOpKind.HoleGrid)
                {
                    double r = Math.Max(0.1, op.HoleD * 0.5);
                    int nx = Math.Max(1, op.CountX);
                    int ny = Math.Max(1, op.CountY);
                    double startX = (op.FeatureAnchor == 4) ? ocx : (ocx - (nx - 1) * op.StepX * 0.5);
                    double startY = (op.FeatureAnchor == 4) ? ocy : (ocy - (ny - 1) * op.StepY * 0.5);
                    double cTop = opTopZ;
                    double cBot = Math.Max(zBot, cTop - depth);
                    for (int gy = 0; gy < ny; gy++)
                    {
                        for (int gx = 0; gx < nx; gx++)
                        {
                            double hxPos = startX + gx * op.StepX;
                            double hyPos = startY + gy * op.StepY;
                            AddCutout(cutouts, op,
                                BuildCircleLoop(hxPos, hyPos, r, fastPreview ? 16 : 28),
                                null, hxPos, hyPos, cTop, cBot, 0.0, true,
                                wp.BaseX, wp.BaseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, cyaw, syaw, cp, sp);
                        }
                    }
                }
                else if (op.Kind == CamOpKind.HoleCircle)
                {
                    double r = Math.Max(0.1, op.HoleD * 0.5);
                    int cnt = Math.Max(1, op.CircleCount);
                    double bcR = Math.Max(0.0, op.CircleDiameter * 0.5);
                    double stepDeg = op.FullCircle ? (360.0 / cnt) : op.StepAngleDeg;
                    double cTop = opTopZ;
                    double cBot = Math.Max(zBot, cTop - depth);
                    for (int hi = 0; hi < cnt; hi++)
                    {
                        double ang = (op.StartAngleDeg + hi * stepDeg) * Math.PI / 180.0;
                        double hxPos = ocx + bcR * Math.Cos(ang);
                        double hyPos = ocy + bcR * Math.Sin(ang);
                        AddCutout(cutouts, op,
                            BuildCircleLoop(hxPos, hyPos, r, fastPreview ? 16 : 28),
                            null, hxPos, hyPos, cTop, cBot, 0.0, true,
                            wp.BaseX, wp.BaseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, cyaw, syaw, cp, sp);
                    }
                }
                else if (op.Kind == CamOpKind.Slot)
                {
                    double l = Math.Max(0.1, op.SlotLength);
                    double w = Math.Max(0.1, op.SlotWidth);
                    double cTop = opTopZ;
                    double cBot = Math.Max(zBot, cTop - depth);
                    double cClamped = Math.Min(cSize, Math.Max(0.0, cTop - cBot) * 0.9);
                    AddCutout(cutouts, op,
                        BuildSlotLoop(ocx, ocy, l, w, op.SlotAngleDeg, slotArcSegs),
                        (cClamped > 0.01) ? BuildSlotLoop(ocx, ocy, l + 2.0 * cClamped, w + 2.0 * cClamped, op.SlotAngleDeg, slotArcSegs) : null,
                        ocx, ocy, cTop, cBot, cClamped, true,
                        wp.BaseX, wp.BaseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, cyaw, syaw, cp, sp);
                }
                else if (op.Kind == CamOpKind.Contour && op.Contour != null && op.Contour.Closed && op.Contour.Vertices.Count >= 3 && op.CutSide == 1)
                {
                    List<PointF> disc = op.Contour.ToDiscretizedPoints(12.0);
                    if (disc.Count >= 3)
                    {
                        List<Vec2> loop = new List<Vec2>(disc.Count);
                        for (int di = 0; di < disc.Count; di++)
                            loop.Add(new Vec2(ocx + disc[di].X, ocy + disc[di].Y));
                        double cTop = opTopZ;
                        double cBot = Math.Max(zBot, cTop - depth);
                        AddCutout(cutouts, op, loop, null, ocx, ocy, cTop, cBot, 0.0, false,
                            wp.BaseX, wp.BaseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, cyaw, syaw, cp, sp);
                    }
                }
                else if (op.Kind == CamOpKind.Boss)
                {
                    BossInfo b = new BossInfo();
                    b.Op = op;
                    b.CenterX = ocx;
                    b.CenterY = ocy;
                    b.TopZ = Math.Max(zBot, stockTopZ - opStartZ);
                    b.BotZ = Math.Max(zBot, b.TopZ - depth);
                    double bH = Math.Max(0.0, b.TopZ - b.BotZ);
                    double bCh = Math.Min(cSize, bH * 0.85);
                    b.ChamferSize = bCh;

                    if (op.BossShape == 1)
                    {
                        double r = Math.Max(0.2, op.HoleD * 0.5);
                        bCh = Math.Min(bCh, r * 0.45);
                        b.ChamferSize = bCh;
                        b.OuterLoop = BuildCircleLoop(ocx, ocy, r, circleSegs);
                        b.InnerTopLoop = (bCh > 0.01) ? BuildCircleLoop(ocx, ocy, Math.Max(0.1, r - bCh), circleSegs) : b.OuterLoop;
                        b.IsRound = true;
                        if (op.BossClearMargin > 0.01)
                            b.ClearZoneLoop = BuildCircleLoop(ocx, ocy, r + op.BossClearMargin, circleSegs);
                    }
                    else if (op.BossShape == 2)
                    {
                        double l = Math.Max(0.2, op.SlotLength);
                        double w = Math.Max(0.2, op.SlotWidth);
                        bCh = Math.Min(bCh, Math.Min(l, w) * 0.35);
                        b.ChamferSize = bCh;
                        b.OuterLoop = BuildSlotLoop(ocx, ocy, l, w, op.SlotAngleDeg, slotArcSegs);
                        b.InnerTopLoop = (bCh > 0.01) ? BuildSlotLoop(ocx, ocy, Math.Max(0.1, l - 2.0 * bCh), Math.Max(0.1, w - 2.0 * bCh), op.SlotAngleDeg, slotArcSegs) : b.OuterLoop;
                        b.IsRound = true;
                        if (op.BossClearMargin > 0.01)
                            b.ClearZoneLoop = BuildSlotLoop(ocx, ocy, l + 2.0 * op.BossClearMargin, w + 2.0 * op.BossClearMargin, op.SlotAngleDeg, slotArcSegs);
                    }
                    else
                    {
                        double hx = Math.Max(0.2, op.WidthX * 0.5);
                        double hy = Math.Max(0.2, op.WidthY * 0.5);
                        double cr = Math.Min(Math.Max(0.0, op.CornerRadius), Math.Min(hx, hy));
                        bCh = Math.Min(bCh, Math.Min(hx, hy) * 0.45);
                        b.ChamferSize = bCh;
                        b.OuterLoop = BuildRoundedRectLoop(ocx, ocy, hx, hy, cr, arcSegs);
                        b.InnerTopLoop = (bCh > 0.01) ? BuildRoundedRectLoop(ocx, ocy, Math.Max(0.1, hx - bCh), Math.Max(0.1, hy - bCh), Math.Max(0.0, cr - bCh), arcSegs) : b.OuterLoop;
                        b.IsRound = (cr > 0.01);
                        if (op.BossClearMargin > 0.01)
                            b.ClearZoneLoop = BuildRoundedRectLoop(ocx, ocy, hx + op.BossClearMargin, hy + op.BossClearMargin, cr + op.BossClearMargin, arcSegs);
                    }

                    b.CenterDepth = ComputeDepth(ocx, ocy, (b.BotZ + b.TopZ) * 0.5, wp.BaseX, wp.BaseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, cyaw, syaw, cp, sp);
                    bosses.Add(b);

                    // If boss has a local clearing zone, also add it as a cutout on the main deck
                    if (b.ClearZoneLoop != null && op.BossClearMargin > 0.01 && !hasFullBoss)
                    {
                        CutoutInfo zone = new CutoutInfo();
                        zone.Op = op;
                        zone.InnerLoop = b.ClearZoneLoop;
                        zone.OuterChamferLoop = null;
                        zone.CenterX = ocx;
                        zone.CenterY = ocy;
                        zone.TopZ = deckZ;
                        zone.BotZ = b.BotZ;
                        zone.ChamferSize = 0.0;
                        zone.IsRound = b.IsRound;
                        zone.CenterDepth = b.CenterDepth;
                        cutouts.Add(zone);
                    }
                }
            }

            // Sort cutouts & bosses back-to-front (descending depth)
            cutouts.Sort(delegate(CutoutInfo a, CutoutInfo b) { return b.CenterDepth.CompareTo(a.CenterDepth); });
            bosses.Sort(delegate(BossInfo a, BossInfo b) { return b.CenterDepth.CompareTo(a.CenterDepth); });

            using (Pen edgePen = new Pen(ColEdge, 1.1F))
            using (Pen edgeSoftPen = new Pen(ColEdgeSoft, 0.9F))
            {
                edgePen.LineJoin = prevJoin;
                edgeSoftPen.LineJoin = prevJoin;

                // 1. Bottom face of workpiece (visible when orbiting underneath)
                double botNvz = NormalViewZ(0, 0, -1, cA, sA, rotActive, cyaw, syaw, cp, sp);
                if (botNvz > 0.0)
                {
                    PointF[] botPts = ProjectLoop(stockOuterLoop, zBot, wp.BaseX, wp.BaseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                    Color botCol = ShadeColor(ColBottom, 0, 0, -1, cA, sA, rotActive, cyaw, syaw, cp, sp, 0.42, 0.45, 0.05, 12.0, false);
                    using (Brush br = new SolidBrush(botCol))
                        g.FillPolygon(br, botPts);
                    g.DrawPolygon(edgePen, botPts);
                }

                // 2. Outer side walls of workpiece
                bool isCyl = (wp.Shape == 1);
                DrawExtrudedWalls(g, stockOuterLoop, zBot, outerWallTopZ, false, isCyl,
                    ColSideAluminum, edgePen, wp.BaseX, wp.BaseY, cA, sA, rotActive,
                    mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);

                // 3. Cutout interiors (floors, inward walls, 45° chamfer bevels)
                // Only draw cutout floors/walls before top face so the top deck cleanly masks occluded lower edges
                for (int i = 0; i < cutouts.Count; i++)
                {
                    CutoutInfo cu = cutouts[i];
                    // Floor (skip solid floor for through-cuts so they render cleanly open)
                    if (cu.BotZ > zBot + 0.01)
                    {
                        PointF[] floorPts = ProjectLoop(cu.InnerLoop, cu.BotZ, wp.BaseX, wp.BaseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                        Color fCol = ShadeColor(ColPocketFloor, 0, 0, 1, cA, sA, rotActive, cyaw, syaw, cp, sp, 0.36, 0.50, 0.10, 20.0, false);
                        using (Brush br = new SolidBrush(fCol))
                            g.FillPolygon(br, floorPts);
                        g.DrawPolygon(edgeSoftPen, floorPts);
                    }
                    else
                    {
                        PointF[] openPts = ProjectLoop(cu.InnerLoop, cu.BotZ, wp.BaseX, wp.BaseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                        using (Brush br = new SolidBrush(Color.FromArgb(255, 0x0C, 0x10, 0x17)))
                            g.FillPolygon(br, openPts);
                        g.DrawPolygon(edgeSoftPen, openPts);
                    }

                    // Inward vertical walls (from BotZ to TopZ - ChamferSize)
                    double wallTop = cu.TopZ - cu.ChamferSize;
                    if (wallTop > cu.BotZ + 0.01)
                    {
                        DrawExtrudedWalls(g, cu.InnerLoop, cu.BotZ, wallTop, true, cu.IsRound,
                            ColPocketWall, edgeSoftPen, wp.BaseX, wp.BaseY, cA, sA, rotActive,
                            mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                    }
                }

                // 4. Top face of workpiece via single GraphicsPath(FillMode.Alternate)
                double topNvz = NormalViewZ(0, 0, 1, cA, sA, rotActive, cyaw, syaw, cp, sp);
                if (topNvz > -0.02)
                {
                    using (GraphicsPath topPath = new GraphicsPath(FillMode.Alternate))
                    {
                        PointF[] outerTopPts = ProjectLoop(stockTopLoop, deckZ, wp.BaseX, wp.BaseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                        topPath.AddPolygon(outerTopPts);

                        PointF[][] cutoutLipPts = new PointF[cutouts.Count][];
                        for (int i = 0; i < cutouts.Count; i++)
                        {
                            CutoutInfo cu = cutouts[i];
                            List<Vec2> holeLip = (cu.OuterChamferLoop != null) ? cu.OuterChamferLoop : cu.InnerLoop;
                            PointF[] holePts = ProjectLoop(holeLip, cu.TopZ, wp.BaseX, wp.BaseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                            if (holePts.Length >= 3)
                            {
                                cutoutLipPts[i] = holePts;
                                topPath.AddPolygon(holePts);
                            }
                        }

                        Color topCol = ShadeColor(ColTopAluminum, 0, 0, 1, cA, sA, rotActive, cyaw, syaw, cp, sp, 0.44, 0.50, 0.16, 26.0, false);
                        using (Brush br = new SolidBrush(topCol))
                            g.FillPath(br, topPath);

                        // Crisp outer & cutout lip edges (reuse projected arrays to avoid redundant ProjectLoop calls)
                        g.DrawPolygon(edgePen, outerTopPts);
                        for (int i = 0; i < cutoutLipPts.Length; i++)
                        {
                            if (cutoutLipPts[i] != null)
                                g.DrawPolygon(edgePen, cutoutLipPts[i]);
                        }
                    }

                    // 4b. Internal 45° chamfer bevel quads (drawn cleanly over opening seam)
                    for (int i = 0; i < cutouts.Count; i++)
                    {
                        CutoutInfo cu = cutouts[i];
                        if (cu.ChamferSize > 0.01 && cu.OuterChamferLoop != null)
                        {
                            DrawChamferBevel(g, cu.InnerLoop, cu.TopZ - cu.ChamferSize, cu.OuterChamferLoop, cu.TopZ, true, cu.IsRound,
                                edgePen, wp.BaseX, wp.BaseY, cA, sA, rotActive,
                                mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                        }
                    }

                    // 5. External 45° chamfer bevel around workpiece perimeter
                    if (!hasFullBoss && stockChamferSize > 0.01)
                    {
                        DrawChamferBevel(g, stockOuterLoop, outerWallTopZ, stockTopLoop, deckZ, false, isCyl,
                            edgePen, wp.BaseX, wp.BaseY, cA, sA, rotActive,
                            mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                    }
                }

                // 6. Bosses / Extrudes (drawn back-to-front on top of deck/clearing zone)
                for (int i = 0; i < bosses.Count; i++)
                {
                    BossInfo b = bosses[i];
                    double bWallTop = b.TopZ - b.ChamferSize;

                    // Outer vertical walls of boss
                    if (bWallTop > b.BotZ + 0.01)
                    {
                        DrawExtrudedWalls(g, b.OuterLoop, b.BotZ, bWallTop, false, b.IsRound,
                            ColSideAluminum, edgePen, wp.BaseX, wp.BaseY, cA, sA, rotActive,
                            mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                    }

                    // Boss 45° chamfer bevel (if any)
                    if (b.ChamferSize > 0.01)
                    {
                        DrawChamferBevel(g, b.OuterLoop, bWallTop, b.InnerTopLoop, b.TopZ, false, b.IsRound,
                            edgePen, wp.BaseX, wp.BaseY, cA, sA, rotActive,
                            mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                    }

                    // Boss top cap (with cutouts punched through via FillMode.Alternate)
                    if (topNvz > -0.02)
                    {
                        using (GraphicsPath bTopPath = new GraphicsPath(FillMode.Alternate))
                        {
                            PointF[] bTopPts = ProjectLoop(b.InnerTopLoop, b.TopZ, wp.BaseX, wp.BaseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                            bTopPath.AddPolygon(bTopPts);
                            for (int ci = 0; ci < cutouts.Count; ci++)
                            {
                                CutoutInfo cu = cutouts[ci];
                                if (cu.Op != null && cu.Op.Kind == CamOpKind.Boss) continue;
                                if (Math.Abs(cu.TopZ - b.TopZ) < 0.05 || cu.TopZ >= b.TopZ - 0.05)
                                {
                                    List<Vec2> hLip = (cu.OuterChamferLoop != null) ? cu.OuterChamferLoop : cu.InnerLoop;
                                    PointF[] hPts = ProjectLoop(hLip, b.TopZ, wp.BaseX, wp.BaseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                                    if (hPts.Length >= 3) bTopPath.AddPolygon(hPts);
                                }
                            }
                            Color bCol = ShadeColor(ColBossTop, 0, 0, 1, cA, sA, rotActive, cyaw, syaw, cp, sp, 0.45, 0.52, 0.22, 24.0, false);
                            using (Brush br = new SolidBrush(bCol))
                                g.FillPath(br, bTopPath);
                            g.DrawPolygon(edgePen, bTopPts);
                        }
                    }
                }
            }

            // 7. Engraved text strokes & Contour holding tab markers in 3D
            using (Pen textPen = new Pen(Color.FromArgb(230, 30, 42, 58), 1.6F))
            using (Brush tabBrush = new SolidBrush(Color.FromArgb(220, 245, 165, 50)))
            {
                for (int i = 0; i < ops.Count; i++)
                {
                    CamOperation op = ops[i];
                    if (op == null || !op.Enabled) continue;
                    if (proj.ActiveSetupSide >= 0 && (op.SetupSide == 1 ? 1 : 0) != proj.ActiveSetupSide) continue;

                    if (op.Kind == CamOpKind.TextEngrave)
                    {
                        double offCx, offCy;
                        op.GetEffectiveCenterOffset(wp, out offCx, out offCy);
                        double txZ = Math.Max(zBot, stockTopZ - Math.Max(0.0, op.StartZ));
                        List<List<PointF>> strokes = StrokeFontEngraver.BuildTextStrokes(
                            op.EngraveText, op.TextHeight, op.TextAngleDeg, op.TextMirrorX, wp.BaseX + offCx, wp.BaseY + offCy);
                        for (int si = 0; si < strokes.Count; si++)
                        {
                            List<PointF> st = strokes[si];
                            for (int pi = 0; pi < st.Count - 1; pi++)
                            {
                                PointF p0 = ProjectPoint(st[pi].X, st[pi].Y, txZ, wp.BaseX, wp.BaseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                                PointF p1 = ProjectPoint(st[pi + 1].X, st[pi + 1].Y, txZ, wp.BaseX, wp.BaseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                                g.DrawLine(textPen, p0, p1);
                            }
                        }
                    }
                    else if (op.Kind == CamOpKind.Contour && op.TabsCount > 0)
                    {
                        List<PointF> tabs = CamProjectGenerator.ComputeContourTabMarkers(op, wp);
                        double tz = Math.Max(zBot, (stockTopZ - Math.Max(0.0, op.StartZ)) - Math.Max(0.0, op.Depth) + Math.Max(0.1, op.TabsHeight));
                        for (int ti = 0; ti < tabs.Count; ti++)
                        {
                            PointF pt = ProjectPoint(tabs[ti].X, tabs[ti].Y, tz, wp.BaseX, wp.BaseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                            g.FillRectangle(tabBrush, pt.X - 4, pt.Y - 4, 8, 8);
                        }
                    }
                }
            }

            // 8. Raw stock allowance wireframe (amber dashed) if any allowance > 0.01
            DrawStockAllowanceWireframe(g, wp, sx0, sy0, sx1, sy1, zBot, zTop, cA, sA, rotActive,
                mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);

            g.SmoothingMode = prevSmooth;
        }

        private void AddCutout(List<CutoutInfo> list, CamOperation op,
            List<Vec2> inner, List<Vec2> outerChamfer,
            double cx, double cy, double topZ, double botZ, double cSize, bool isRound,
            double baseX, double baseY, double cA, double sA, bool rotActive,
            double mCx, double mCy, double mCz, double zMul,
            double cyaw, double syaw, double cp, double sp)
        {
            CutoutInfo ci = new CutoutInfo();
            ci.Op = op;
            ci.InnerLoop = inner;
            ci.OuterChamferLoop = outerChamfer;
            ci.CenterX = cx;
            ci.CenterY = cy;
            ci.TopZ = topZ;
            ci.BotZ = botZ;
            ci.ChamferSize = cSize;
            ci.IsRound = isRound;
            ci.CenterDepth = ComputeDepth(cx, cy, (topZ + botZ) * 0.5, baseX, baseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, cyaw, syaw, cp, sp);
            list.Add(ci);
        }

        private void DrawExtrudedWalls(
            Graphics g, List<Vec2> loop, double zLow, double zHigh,
            bool inwardNormal, bool isRound, Color baseCol, Pen edgePen,
            double baseX, double baseY, double cA, double sA, bool rotActive,
            double mCx, double mCy, double mCz, double zMul,
            double mOx, double mOy, double mScale,
            double cyaw, double syaw, double cp, double sp)
        {
            int n = loop.Count;
            if (n < 3 || zHigh <= zLow + 0.001) return;

            List<WallQuad> quads = new List<WallQuad>(n);
            for (int i = 0; i < n; i++)
            {
                Vec2 a = loop[i];
                Vec2 b = loop[(i + 1) % n];
                double dx = b.X - a.X;
                double dy = b.Y - a.Y;
                double len = Math.Sqrt(dx * dx + dy * dy);
                if (len < 1e-5) continue;

                // Outward normal for CCW loop is (dy, -dx)
                double nx = inwardNormal ? (-dy / len) : (dy / len);
                double ny = inwardNormal ? (dx / len) : (-dx / len);

                double nvz = NormalViewZ(nx, ny, 0.0, cA, sA, rotActive, cyaw, syaw, cp, sp);
                if (nvz <= 0.0) continue; // back-face culling

                PointF p0 = ProjectPoint(a.X, a.Y, zLow, baseX, baseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                PointF p1 = ProjectPoint(b.X, b.Y, zLow, baseX, baseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                PointF p2 = ProjectPoint(b.X, b.Y, zHigh, baseX, baseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                PointF p3 = ProjectPoint(a.X, a.Y, zHigh, baseX, baseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);

                double dMid = ComputeDepth(0.5 * (a.X + b.X), 0.5 * (a.Y + b.Y), 0.5 * (zLow + zHigh),
                    baseX, baseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, cyaw, syaw, cp, sp);

                WallQuad q = new WallQuad();
                q.P0 = p0; q.P1 = p1; q.P2 = p2; q.P3 = p3;
                q.Depth = dMid;
                q.Fill = ShadeColor(baseCol, nx, ny, 0.0, cA, sA, rotActive, cyaw, syaw, cp, sp, 0.36, 0.56, 0.14, 20.0, false);
                q.DrawEdge03 = !isRound;
                q.DrawEdge12 = !isRound;
                q.DrawTop = true;
                q.DrawBot = true;
                quads.Add(q);
            }

            DrawSortedWallQuads(g, quads, isRound, edgePen);
        }

        private static void DrawSortedWallQuads(Graphics g, List<WallQuad> quads, bool isRound, Pen edgePen)
        {
            quads.Sort(delegate(WallQuad q1, WallQuad q2) { return q2.Depth.CompareTo(q1.Depth); });

            // Reuse a single GDI+ brush/pen across all quads to avoid hundreds of native handle allocations per frame.
            PointF[] poly = new PointF[4];
            using (SolidBrush br = new SolidBrush(Color.Empty))
            using (Pen seamPen = isRound ? new Pen(Color.Empty, 0.6F) : null)
            {
                for (int i = 0; i < quads.Count; i++)
                {
                    WallQuad q = quads[i];
                    poly[0] = q.P0; poly[1] = q.P1; poly[2] = q.P2; poly[3] = q.P3;
                    br.Color = q.Fill;
                    g.FillPolygon(br, poly);
                    // Match fill edge slightly to eliminate hairline anti-alias gaps on curved walls
                    if (seamPen != null)
                    {
                        seamPen.Color = q.Fill;
                        g.DrawPolygon(seamPen, poly);
                    }
                    if (q.DrawTop) g.DrawLine(edgePen, q.P3, q.P2);
                    if (q.DrawBot) g.DrawLine(edgePen, q.P0, q.P1);
                    if (q.DrawEdge03) g.DrawLine(edgePen, q.P0, q.P3);
                    if (q.DrawEdge12) g.DrawLine(edgePen, q.P1, q.P2);
                }
            }
        }

        private void DrawChamferBevel(
            Graphics g, List<Vec2> lowLoop, double zLow, List<Vec2> highLoop, double zHigh,
            bool inwardBevel, bool isRound, Pen edgePen,
            double baseX, double baseY, double cA, double sA, bool rotActive,
            double mCx, double mCy, double mCz, double zMul,
            double mOx, double mOy, double mScale,
            double cyaw, double syaw, double cp, double sp)
        {
            int n = Math.Min(lowLoop.Count, highLoop.Count);
            if (n < 3) return;

            List<WallQuad> quads = new List<WallQuad>(n);
            const double invSqrt2 = 0.70710678;

            for (int i = 0; i < n; i++)
            {
                Vec2 a0 = lowLoop[i];
                Vec2 b0 = lowLoop[(i + 1) % n];
                Vec2 a1 = highLoop[i];
                Vec2 b1 = highLoop[(i + 1) % n];

                double dx = b0.X - a0.X;
                double dy = b0.Y - a0.Y;
                double len = Math.Sqrt(dx * dx + dy * dy);
                if (len < 1e-5) continue;

                double nx2 = inwardBevel ? (-dy / len) : (dy / len);
                double ny2 = inwardBevel ? (dx / len) : (-dx / len);
                double nx = nx2 * invSqrt2;
                double ny = ny2 * invSqrt2;
                double nz = invSqrt2;

                double nvz = NormalViewZ(nx, ny, nz, cA, sA, rotActive, cyaw, syaw, cp, sp);
                if (nvz <= -0.05) continue;

                PointF p0 = ProjectPoint(a0.X, a0.Y, zLow, baseX, baseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                PointF p1 = ProjectPoint(b0.X, b0.Y, zLow, baseX, baseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                PointF p2 = ProjectPoint(b1.X, b1.Y, zHigh, baseX, baseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                PointF p3 = ProjectPoint(a1.X, a1.Y, zHigh, baseX, baseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);

                double dMid = ComputeDepth(
                    0.25 * (a0.X + b0.X + a1.X + b1.X),
                    0.25 * (a0.Y + b0.Y + a1.Y + b1.Y),
                    0.5 * (zLow + zHigh),
                    baseX, baseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, cyaw, syaw, cp, sp);

                WallQuad q = new WallQuad();
                q.P0 = p0; q.P1 = p1; q.P2 = p2; q.P3 = p3;
                q.Depth = dMid;
                q.Fill = ShadeColor(ColChamfer, nx, ny, nz, cA, sA, rotActive, cyaw, syaw, cp, sp, 0.50, 0.48, 0.52, 16.0, true);
                q.DrawEdge03 = !isRound;
                q.DrawEdge12 = !isRound;
                q.DrawTop = true;
                q.DrawBot = true;
                quads.Add(q);
            }

            DrawSortedWallQuads(g, quads, isRound, edgePen);
        }

        private void DrawStockAllowanceWireframe(
            Graphics g, WorkpieceSpec wp,
            double sx0, double sy0, double sx1, double sy1, double zBot, double zTop,
            double cA, double sA, bool rotActive,
            double mCx, double mCy, double mCz, double zMul,
            double mOx, double mOy, double mScale,
            double cyaw, double syaw, double cp, double sp)
        {
            double stTop = Math.Max(0.0, wp.StockTopZ);
            double stBot = Math.Max(0.0, wp.StockBottomZ);
            double stX = Math.Max(0.0, wp.StockSideX);
            double stY = Math.Max(0.0, wp.StockSideY);
            if (stTop < 0.01 && stBot < 0.01 && stX < 0.01 && stY < 0.01)
                return;

            double rzTop = zTop + stTop;
            double rzBot = zBot - stBot;

            using (Pen stockPen = new Pen(ColStockAmber, 1.25F))
            {
                stockPen.DashStyle = DashStyle.Dash;
                if (wp.Shape == 1)
                {
                    double r = Math.Max(0.5, wp.WidthX * 0.5) + Math.Max(stX, stY);
                    List<Vec2> loop = BuildCircleLoop(wp.BaseX, wp.BaseY, r, 48);
                    PointF[] tPts = ProjectLoop(loop, rzTop, wp.BaseX, wp.BaseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                    PointF[] bPts = ProjectLoop(loop, rzBot, wp.BaseX, wp.BaseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                    g.DrawPolygon(stockPen, tPts);
                    g.DrawPolygon(stockPen, bPts);
                    for (int i = 0; i < 48; i += 12)
                        g.DrawLine(stockPen, tPts[i], bPts[i]);
                }
                else
                {
                    double rx0 = sx0 - stX;
                    double rx1 = sx1 + stX;
                    double ry0 = sy0 - stY;
                    double ry1 = sy1 + stY;
                    PointF[] tPts = new PointF[4];
                    PointF[] bPts = new PointF[4];
                    double[,] c = new double[,] { { rx0, ry0 }, { rx1, ry0 }, { rx1, ry1 }, { rx0, ry1 } };
                    for (int i = 0; i < 4; i++)
                    {
                        tPts[i] = ProjectPoint(c[i, 0], c[i, 1], rzTop, wp.BaseX, wp.BaseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                        bPts[i] = ProjectPoint(c[i, 0], c[i, 1], rzBot, wp.BaseX, wp.BaseY, cA, sA, rotActive, mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
                    }
                    g.DrawPolygon(stockPen, tPts);
                    g.DrawPolygon(stockPen, bPts);
                    for (int i = 0; i < 4; i++)
                        g.DrawLine(stockPen, tPts[i], bPts[i]);
                }
            }
        }

        private static List<Vec2> BuildRoundedRectLoop(double cx, double cy, double hx, double hy, double cornerR, int arcSegs)
        {
            List<Vec2> pts = new List<Vec2>();
            double r = Math.Min(Math.Max(0.0, cornerR), Math.Min(hx, hy));
            if (r < 0.02)
            {
                pts.Add(new Vec2(cx - hx, cy - hy));
                pts.Add(new Vec2(cx + hx, cy - hy));
                pts.Add(new Vec2(cx + hx, cy + hy));
                pts.Add(new Vec2(cx - hx, cy + hy));
                return pts;
            }

            // CCW corner arcs: BR (-pi/2..0), TR (0..pi/2), TL (pi/2..pi), BL (pi..3pi/2)
            double[] cxs = new double[] { cx + hx - r, cx + hx - r, cx - hx + r, cx - hx + r };
            double[] cys = new double[] { cy - hy + r, cy + hy - r, cy + hy - r, cy - hy + r };
            double[] starts = new double[] { -Math.PI * 0.5, 0.0, Math.PI * 0.5, Math.PI };
            int segs = Math.Max(3, arcSegs);

            for (int c = 0; c < 4; c++)
            {
                double a0 = starts[c];
                for (int s = 0; s <= segs; s++)
                {
                    double a = a0 + (Math.PI * 0.5) * s / segs;
                    pts.Add(new Vec2(cxs[c] + r * Math.Cos(a), cys[c] + r * Math.Sin(a)));
                }
            }
            return pts;
        }

        private static List<Vec2> BuildCircleLoop(double cx, double cy, double r, int segs)
        {
            int n = Math.Max(12, segs);
            List<Vec2> pts = new List<Vec2>(n);
            for (int i = 0; i < n; i++)
            {
                double a = (2.0 * Math.PI * i) / n;
                pts.Add(new Vec2(cx + r * Math.Cos(a), cy + r * Math.Sin(a)));
            }
            return pts;
        }

        private static List<Vec2> BuildSlotLoop(double cx, double cy, double length, double width, double angleDeg, int arcSegs)
        {
            double l = Math.Max(0.1, length);
            double w = Math.Max(0.1, width);
            double r = w * 0.5;
            double halfLen = Math.Max(0.0, (l - w) * 0.5);
            double rad = angleDeg * Math.PI / 180.0;
            double cosA = Math.Cos(rad);
            double sinA = Math.Sin(rad);
            int segs = Math.Max(6, arcSegs);

            List<Vec2> pts = new List<Vec2>(2 * (segs + 1));
            // Right semicircle: -pi/2 .. +pi/2 around (+halfLen, 0)
            for (int i = 0; i <= segs; i++)
            {
                double a = -Math.PI * 0.5 + Math.PI * i / segs;
                double lx = halfLen + r * Math.Cos(a);
                double ly = r * Math.Sin(a);
                pts.Add(new Vec2(cx + lx * cosA - ly * sinA, cy + lx * sinA + ly * cosA));
            }
            // Left semicircle: +pi/2 .. +3pi/2 around (-halfLen, 0)
            for (int i = 0; i <= segs; i++)
            {
                double a = Math.PI * 0.5 + Math.PI * i / segs;
                double lx = -halfLen + r * Math.Cos(a);
                double ly = r * Math.Sin(a);
                pts.Add(new Vec2(cx + lx * cosA - ly * sinA, cy + lx * sinA + ly * cosA));
            }
            return pts;
        }

        private static PointF[] ProjectLoop(
            List<Vec2> loop, double pz,
            double baseX, double baseY, double cA, double sA, bool rotActive,
            double mCx, double mCy, double mCz, double zMul,
            double mOx, double mOy, double mScale,
            double cyaw, double syaw, double cp, double sp)
        {
            PointF[] pts = new PointF[loop.Count];
            for (int i = 0; i < loop.Count; i++)
            {
                pts[i] = ProjectPoint(loop[i].X, loop[i].Y, pz, baseX, baseY, cA, sA, rotActive,
                    mCx, mCy, mCz, zMul, mOx, mOy, mScale, cyaw, syaw, cp, sp);
            }
            return pts;
        }

        private static PointF ProjectPoint(
            double lxPos, double lyPos, double pz,
            double baseX, double baseY, double cA, double sA, bool rotActive,
            double mCx, double mCy, double mCz, double zMul,
            double mOx, double mOy, double mScale,
            double cyaw, double syaw, double cp, double sp)
        {
            double wx, wy;
            if (rotActive)
            {
                double dx0 = lxPos - baseX;
                double dy0 = lyPos - baseY;
                wx = baseX + dx0 * cA - dy0 * sA;
                wy = baseY + dx0 * sA + dy0 * cA;
            }
            else
            {
                wx = lxPos;
                wy = lyPos;
            }
            double dx = wx - mCx;
            double dy = wy - mCy;
            double dz = (pz - mCz) * zMul;
            double rx = dx * cyaw - dy * syaw;
            double ry = dx * syaw + dy * cyaw;
            double rz = dz * cp + ry * sp;
            return new PointF((float)(mOx + rx * mScale), (float)(mOy - rz * mScale));
        }

        private static double ComputeDepth(
            double lxPos, double lyPos, double pz,
            double baseX, double baseY, double cA, double sA, bool rotActive,
            double mCx, double mCy, double mCz, double zMul,
            double cyaw, double syaw, double cp, double sp)
        {
            double wx, wy;
            if (rotActive)
            {
                double dx0 = lxPos - baseX;
                double dy0 = lyPos - baseY;
                wx = baseX + dx0 * cA - dy0 * sA;
                wy = baseY + dx0 * sA + dy0 * cA;
            }
            else
            {
                wx = lxPos;
                wy = lyPos;
            }
            double dx = wx - mCx;
            double dy = wy - mCy;
            double dz = (pz - mCz) * zMul;
            double ry = dx * syaw + dy * cyaw;
            return ry * cp - dz * sp;
        }

        private static double NormalViewZ(
            double lnx, double lny, double lnz,
            double cA, double sA, bool rotActive,
            double cyaw, double syaw, double cp, double sp)
        {
            double wx, wy;
            if (rotActive)
            {
                wx = lnx * cA - lny * sA;
                wy = lnx * sA + lny * cA;
            }
            else
            {
                wx = lnx;
                wy = lny;
            }
            double nry = wx * syaw + wy * cyaw;
            return lnz * sp - nry * cp;
        }

        private static Color ShadeColor(
            Color baseCol, double lnx, double lny, double lnz,
            double cA, double sA, bool rotActive,
            double cyaw, double syaw, double cp, double sp,
            double ambient, double diffStr, double specStr, double specPow,
            bool warmHighlight)
        {
            double wx, wy;
            if (rotActive)
            {
                wx = lnx * cA - lny * sA;
                wy = lnx * sA + lny * cA;
            }
            else
            {
                wx = lnx;
                wy = lny;
            }
            double wz = lnz;
            double nrx = wx * cyaw - wy * syaw;
            double nry = wx * syaw + wy * cyaw;
            double nrz = wz * cp + nry * sp;
            double nvz = wz * sp - nry * cp;
            if (nvz < 0.0)
            {
                nrx = -nrx;
                nrz = -nrz;
                nvz = -nvz;
            }

            double diff = nrx * LX + nrz * LY + nvz * LZ;
            if (diff < 0.0) diff = 0.0;
            double ndh = nrx * HX + nrz * HY + nvz * HZ;
            if (ndh < 0.0) ndh = 0.0;
            double spec = Math.Pow(ndh, specPow) * specStr;
            double shade = ambient + diff * diffStr;

            int r, g, b;
            if (warmHighlight)
            {
                r = ClampByte(baseCol.R * shade + spec * 255.0 + 6.0);
                g = ClampByte(baseCol.G * shade + spec * 248.0 + 2.0);
                b = ClampByte(baseCol.B * shade + spec * 232.0);
            }
            else
            {
                r = ClampByte(baseCol.R * shade + spec * 242.0);
                g = ClampByte(baseCol.G * shade + spec * 246.0);
                b = ClampByte(baseCol.B * shade + spec * 255.0);
            }
            return Color.FromArgb(255, r, g, b);
        }

        private static int ClampByte(double v)
        {
            if (v < 0.0) return 0;
            if (v > 255.0) return 255;
            return (int)v;
        }
    }
}
