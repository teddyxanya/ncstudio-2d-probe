using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace NcStudioProbeGen
{
    public class SolidModelRenderer : IDisposable
    {
        private const int GRID_N = 160;
        private const int MAX_RENDER_W = 640;
        private const int MAX_RENDER_H = 480;

        // Material IDs
        private const byte MAT_NONE = 0;
        private const byte MAT_TOP = 1;
        private const byte MAT_MACHINED = 2;
        private const byte MAT_BOSS = 3;
        private const byte MAT_CHAMFER = 4;
        private const byte MAT_BOTTOM = 5;

        // Colors (RGB)
        private const int BG_COLOR = unchecked((int)0xFF12161E);

        // Cached heightmap
        private float[] zGrid;
        private byte[] matGrid;
        private bool modelValid = false;

        private double cachedSx0;
        private double cachedSy0;
        private double cachedSx1;
        private double cachedSy1;
        private double cachedZTop;
        private double cachedZBot;
        private double cachedBaseX;
        private double cachedBaseY;
        private double cachedCosA;
        private double cachedSinA;
        private bool cachedRotActive;
        private int cachedWpShape;
        private double cachedCylRadius;

        // Reusable projection buffers for top grid
        private float[] projX;
        private float[] projY;
        private float[] projD;

        // Reusable framebuffer
        private int[] colorBuf;
        private float[] depthBuf;
        private byte[] matBuf;
        private int bufW;
        private int bufH;
        private Bitmap backBmp;
        private int bmpW;
        private int bmpH;

        public void InvalidateModel()
        {
            modelValid = false;
        }

        public void Dispose()
        {
            if (backBmp != null)
            {
                backBmp.Dispose();
                backBmp = null;
            }
            bmpW = 0;
            bmpH = 0;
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
            double minZ = Math.Min(0.0, wp.ZTop - wp.Thickness);
            double maxZ = Math.Max(0.0, wp.ZTop);
            bool hasAny = false;
            double[,] stockCorners = new double[,] { { sx0, sy0 }, { sx1, sy0 }, { sx1, sy1 }, { sx0, sy1 } };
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

            if (!modelValid || zGrid == null || matGrid == null)
            {
                RebuildHeightmap(proj);
            }

            // Determine software raster buffer size
            int rw, rh;
            if (fastPreview)
            {
                double scale = 0.5;
                rw = (int)Math.Round(bounds.Width * scale);
                rh = (int)Math.Round(bounds.Height * scale);
                if (rw > 320 || rh > 240)
                {
                    double cap = Math.Min(320.0 / Math.Max(1, rw), 240.0 / Math.Max(1, rh));
                    rw = (int)Math.Round(rw * cap);
                    rh = (int)Math.Round(rh * cap);
                }
                if (rw < 32) rw = 32;
                if (rh < 24) rh = 24;
            }
            else
            {
                double cap = Math.Min(1.0, Math.Min((double)MAX_RENDER_W / bounds.Width, (double)MAX_RENDER_H / bounds.Height));
                rw = (int)Math.Round(bounds.Width * cap);
                rh = (int)Math.Round(bounds.Height * cap);
                if (rw < 32) rw = 32;
                if (rh < 24) rh = 24;
            }

            EnsureBuffers(rw, rh);

            // Clear framebuffer (opaque background + max depth)
            int totalPx = rw * rh;
            for (int i = 0; i < totalPx; i++)
            {
                colorBuf[i] = BG_COLOR;
                depthBuf[i] = float.MaxValue;
                matBuf[i] = MAT_NONE;
            }

            // Exact projection matching UnifiedWorkspaceForm.cs
            double mCx = (sceneMinX + sceneMaxX) * 0.5;
            double mCy = (sceneMinY + sceneMaxY) * 0.5;
            double mCz = (sceneMinZ + sceneMaxZ) * 0.5;
            double zMul = (zScale > 0.01) ? zScale : 1.5;
            double maxD = Math.Max(Math.Max(10.0, sceneMaxX - sceneMinX), Math.Max(sceneMaxY - sceneMinY, (sceneMaxZ - sceneMinZ) * zMul));
            double fullScale = (Math.Min(bounds.Width - 60, bounds.Height - 64) / (maxD * 1.25)) * zoom;
            double fullOx = bounds.Width * 0.5 + panX;
            double fullOy = bounds.Height * 0.5 + panY;

            double sxFactor = (double)rw / bounds.Width;
            double syFactor = (double)rh / bounds.Height;
            double scaleX = fullScale * sxFactor;
            double scaleY = fullScale * syFactor;
            double ox = fullOx * sxFactor;
            double oy = fullOy * syFactor;

            double cyaw = Math.Cos(yaw);
            double syaw = Math.Sin(yaw);
            double cp = Math.Cos(pitch);
            double sp = Math.Sin(pitch);

            // Camera-space light vectors (normalized)
            // Key light from upper-front-left
            double lx = -0.35, ly = 0.72, lz = 0.60;
            double llen = Math.Sqrt(lx * lx + ly * ly + lz * lz);
            lx /= llen; ly /= llen; lz /= llen;

            // Half-vector for Blinn-Phong specular (view dir = (0, 0, 1))
            double hx = lx, hy = ly, hz = lz + 1.0;
            double hlen = Math.Sqrt(hx * hx + hy * hy + hz * hz);
            hx /= hlen; hy /= hlen; hz /= hlen;

            // Pre-project top heightmap vertices
            int n = GRID_N;
            if (projX == null || projX.Length != n * n)
            {
                projX = new float[n * n];
                projY = new float[n * n];
                projD = new float[n * n];
            }

            double cellDx = (cachedSx1 - cachedSx0) / (n - 1);
            double cellDy = (cachedSy1 - cachedSy0) / (n - 1);
            double baseX = cachedBaseX;
            double baseY = cachedBaseY;
            double cA = cachedCosA;
            double sA = cachedSinA;
            bool rotActive = cachedRotActive;

            for (int iy = 0; iy < n; iy++)
            {
                double lyPos = cachedSy0 + iy * cellDy;
                int rowOff = iy * n;
                for (int ix = 0; ix < n; ix++)
                {
                    double lxPos = cachedSx0 + ix * cellDx;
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

                    double dz = (zGrid[rowOff + ix] - mCz) * zMul;
                    double dx = wx - mCx;
                    double dy = wy - mCy;
                    double rx = dx * cyaw - dy * syaw;
                    double ry = dx * syaw + dy * cyaw;
                    double rz = dz * cp + ry * sp;
                    double depth = ry * cp - dz * sp;

                    int idx = rowOff + ix;
                    projX[idx] = (float)(ox + rx * scaleX);
                    projY[idx] = (float)(oy - rz * scaleY);
                    projD[idx] = (float)depth;
                }
            }

            // Rasterize top surface & interior pocket/boss/hole/chamfer walls
            double inv2Dx = 1.0 / Math.Max(1e-5, 2.0 * cellDx);
            double inv2Dy = 1.0 / Math.Max(1e-5, 2.0 * cellDy);

            for (int iy = 0; iy < n - 1; iy++)
            {
                int row0 = iy * n;
                int row1 = row0 + n;
                for (int ix = 0; ix < n - 1; ix++)
                {
                    int i00 = row0 + ix;
                    int i10 = i00 + 1;
                    int i01 = row1 + ix;
                    int i11 = i01 + 1;

                    byte m00 = matGrid[i00];
                    byte m10 = matGrid[i10];
                    byte m01 = matGrid[i01];
                    byte m11 = matGrid[i11];
                    if (m00 == MAT_NONE || m10 == MAT_NONE || m01 == MAT_NONE || m11 == MAT_NONE)
                        continue;

                    // Compute smooth normal at quad center via finite differences
                    float z00 = zGrid[i00];
                    float z10 = zGrid[i10];
                    float z01 = zGrid[i01];
                    float z11 = zGrid[i11];

                    float dzMax = Math.Max(
                        Math.Max(Math.Abs(z10 - z00), Math.Abs(z01 - z00)),
                        Math.Max(Math.Abs(z11 - z10), Math.Abs(z11 - z01)));

                    double dzdx, dzdy;
                    if (dzMax > 0.35f)
                    {
                        // Steep wall: use crisp quad-local slope
                        dzdx = ((z10 + z11) - (z00 + z01)) * 0.5 / Math.Max(1e-5, cellDx);
                        dzdy = ((z01 + z11) - (z00 + z10)) * 0.5 / Math.Max(1e-5, cellDy);
                    }
                    else
                    {
                        int ixL = (ix > 0 && matGrid[row0 + ix - 1] != MAT_NONE) ? (ix - 1) : ix;
                        int ixR = (ix + 2 < n && matGrid[row0 + ix + 2] != MAT_NONE) ? (ix + 2) : (ix + 1);
                        int iyD = (iy > 0 && matGrid[row0 - n + ix] != MAT_NONE) ? (iy - 1) : iy;
                        int iyU = (iy + 2 < n && matGrid[row1 + n + ix] != MAT_NONE) ? (iy + 2) : (iy + 1);

                        double spanX = Math.Max(1e-5, (ixR - ixL) * cellDx);
                        double spanY = Math.Max(1e-5, (iyU - iyD) * cellDy);
                        dzdx = (zGrid[row0 + ixR] - zGrid[row0 + ixL]) / spanX;
                        dzdy = (zGrid[iyU * n + ix] - zGrid[iyD * n + ix]) / spanY;
                        if (ixL == ix && ixR == ix + 1) dzdx = (z10 - z00) * 2.0 * inv2Dx;
                        if (iyD == iy && iyU == iy + 1) dzdy = (z01 - z00) * 2.0 * inv2Dy;
                    }

                    // Local normal (-dzdx, -dzdy, 1)
                    double lnx = -dzdx;
                    double lny = -dzdy;
                    double lnz = 1.0;
                    double nLen = Math.Sqrt(lnx * lnx + lny * lny + lnz * lnz);
                    lnx /= nLen; lny /= nLen; lnz /= nLen;

                    // Choose dominant material (chamfer wins for crisp highlight!)
                    byte qMat;
                    if (m00 == MAT_CHAMFER || m10 == MAT_CHAMFER || m01 == MAT_CHAMFER || m11 == MAT_CHAMFER)
                        qMat = MAT_CHAMFER;
                    else if (dzMax > 0.45f)
                        qMat = MAT_MACHINED;
                    else if (m00 == MAT_BOSS && m10 == MAT_BOSS && m01 == MAT_BOSS && m11 == MAT_BOSS)
                        qMat = MAT_BOSS;
                    else if (m00 == MAT_MACHINED || m10 == MAT_MACHINED || m01 == MAT_MACHINED || m11 == MAT_MACHINED)
                        qMat = MAT_MACHINED;
                    else
                        qMat = MAT_TOP;

                    int rgb = ShadeMaterial(qMat, lnx, lny, lnz, cA, sA, rotActive, cyaw, syaw, cp, sp, lx, ly, lz, hx, hy, hz, false);

                    // Subtle crease darkening along sharp feature edges
                    bool isFeatureEdge = (m00 != m10 || m00 != m01 || m00 != m11) && qMat != MAT_CHAMFER && dzMax > 0.15f;
                    if (isFeatureEdge)
                    {
                        rgb = DarkenColor(rgb, 0.80f);
                    }

                    RasterizeTriangle(
                        projX[i00], projY[i00], projD[i00],
                        projX[i10], projY[i10], projD[i10],
                        projX[i11], projY[i11], projD[i11],
                        rgb, qMat);

                    RasterizeTriangle(
                        projX[i00], projY[i00], projD[i00],
                        projX[i11], projY[i11], projD[i11],
                        projX[i01], projY[i01], projD[i01],
                        rgb, qMat);
                }
            }

            // Rasterize outer side walls of workpiece down to zBot & flat bottom face
            if (cachedWpShape == 0)
            {
                RenderRectSideWallsAndBottom(mCx, mCy, mCz, zMul, ox, oy, scaleX, scaleY,
                    cA, sA, rotActive, cyaw, syaw, cp, sp, lx, ly, lz, hx, hy, hz);
            }
            else
            {
                RenderCylinderSideWallsAndBottom(mCx, mCy, mCz, zMul, ox, oy, scaleX, scaleY,
                    cA, sA, rotActive, cyaw, syaw, cp, sp, lx, ly, lz, hx, hy, hz);
            }

            // Screen-space subtle edge contour pass for crisp CAD-like silhouette & feature steps
            ApplyCreaseEdges(rw, rh);

            // Draw crisp steel rim lines on top & bottom edges of workpiece
            RenderStockRimLines(mCx, mCy, mCz, zMul, ox, oy, scaleX, scaleY, cA, sA, rotActive, cyaw, syaw, cp, sp);

            // Copy int[] to Bitmap via LockBits + Marshal.Copy
            BitmapData bd = backBmp.LockBits(new Rectangle(0, 0, rw, rh), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                int strideInts = Math.Abs(bd.Stride) / 4;
                if (strideInts == rw)
                {
                    Marshal.Copy(colorBuf, 0, bd.Scan0, rw * rh);
                }
                else
                {
                    for (int y = 0; y < rh; y++)
                    {
                        IntPtr dst = new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride);
                        Marshal.Copy(colorBuf, y * rw, dst, rw);
                    }
                }
            }
            finally
            {
                backBmp.UnlockBits(bd);
            }

            InterpolationMode oldInterp = g.InterpolationMode;
            PixelOffsetMode oldPixel = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(backBmp, bounds);
            g.InterpolationMode = oldInterp;
            g.PixelOffsetMode = oldPixel;
        }

        private void EnsureBuffers(int rw, int rh)
        {
            int needed = rw * rh;
            if (colorBuf == null || colorBuf.Length != needed)
            {
                colorBuf = new int[needed];
                depthBuf = new float[needed];
                matBuf = new byte[needed];
            }
            bufW = rw;
            bufH = rh;

            if (backBmp == null || bmpW != rw || bmpH != rh)
            {
                if (backBmp != null) backBmp.Dispose();
                backBmp = new Bitmap(rw, rh, PixelFormat.Format32bppArgb);
                bmpW = rw;
                bmpH = rh;
            }
        }

        private void RebuildHeightmap(PartProject proj)
        {
            WorkpieceSpec wp = proj.Workpiece;
            double sx0, sy0, sx1, sy1;
            wp.GetLocalStockBounds(out sx0, out sy0, out sx1, out sy1);
            if (sx1 - sx0 < 0.5) sx1 = sx0 + 1.0;
            if (sy1 - sy0 < 0.5) sy1 = sy0 + 1.0;

            double zTop = wp.ZTop;
            double thick = Math.Max(0.2, wp.Thickness);
            double zBot = zTop - thick;
            double rad = wp.AngleDeg * Math.PI / 180.0;

            cachedSx0 = sx0;
            cachedSy0 = sy0;
            cachedSx1 = sx1;
            cachedSy1 = sy1;
            cachedZTop = zTop;
            cachedZBot = zBot;
            cachedBaseX = wp.BaseX;
            cachedBaseY = wp.BaseY;
            cachedCosA = Math.Cos(rad);
            cachedSinA = Math.Sin(rad);
            cachedRotActive = wp.ApplyRotation && Math.Abs(wp.AngleDeg) > 1e-4;
            cachedWpShape = wp.Shape;
            cachedCylRadius = Math.Max(0.5, wp.WidthX * 0.5);

            int n = GRID_N;
            if (zGrid == null || zGrid.Length != n * n)
                zGrid = new float[n * n];
            if (matGrid == null || matGrid.Length != n * n)
                matGrid = new byte[n * n];

            double cellDx = (sx1 - sx0) / (n - 1);
            double cellDy = (sy1 - sy0) / (n - 1);
            double cellStep = Math.Max(cellDx, cellDy);
            float fzTop = (float)zTop;

            // Initialize base workpiece
            if (wp.Shape == 1)
            {
                double rCyl = cachedCylRadius;
                double cx = wp.BaseX;
                double cy = wp.BaseY;
                for (int iy = 0; iy < n; iy++)
                {
                    double y = sy0 + iy * cellDy;
                    double dy = y - cy;
                    int rowOff = iy * n;
                    for (int ix = 0; ix < n; ix++)
                    {
                        double x = sx0 + ix * cellDx;
                        double dx = x - cx;
                        if (dx * dx + dy * dy <= rCyl * rCyl + 1e-4)
                        {
                            zGrid[rowOff + ix] = fzTop;
                            matGrid[rowOff + ix] = MAT_TOP;
                        }
                        else
                        {
                            zGrid[rowOff + ix] = fzTop;
                            matGrid[rowOff + ix] = MAT_NONE;
                        }
                    }
                }
            }
            else
            {
                for (int i = 0; i < n * n; i++)
                {
                    zGrid[i] = fzTop;
                    matGrid[i] = MAT_TOP;
                }
            }

            if (proj.Operations == null)
            {
                modelValid = true;
                return;
            }

            double currentTopZ = zTop;

            // Apply operations in order
            for (int opIdx = 0; opIdx < proj.Operations.Count; opIdx++)
            {
                CamOperation op = proj.Operations[opIdx];
                if (op == null || !op.Enabled) continue;

                double offCx, offCy;
                op.GetEffectiveCenterOffset(wp, out offCx, out offCy);
                double ocx = wp.BaseX + offCx;
                double ocy = wp.BaseY + offCy;
                double depth = Math.Max(0.0, op.Depth);
                float zCut = (float)Math.Max(zBot, currentTopZ - depth);

                if (op.Kind == CamOpKind.FaceMill)
                {
                    double hx = Math.Max(0.5, op.WidthX * 0.5) + Math.Max(0.0, op.OverX);
                    double hy = Math.Max(0.5, op.WidthY * 0.5) + Math.Max(0.0, op.OverY);
                    bool coversAll = (ocx - hx <= sx0 + 0.01 && ocx + hx >= sx1 - 0.01 && ocy - hy <= sy0 + 0.01 && ocy + hy >= sy1 - 0.01);
                    float fzFace = (float)Math.Max(zBot, zTop - depth);
                    for (int iy = 0; iy < n; iy++)
                    {
                        double y = sy0 + iy * cellDy;
                        if (Math.Abs(y - ocy) > hy) continue;
                        int rowOff = iy * n;
                        for (int ix = 0; ix < n; ix++)
                        {
                            int idx = rowOff + ix;
                            if (matGrid[idx] == MAT_NONE) continue;
                            double x = sx0 + ix * cellDx;
                            if (Math.Abs(x - ocx) > hx) continue;
                            if (fzFace < zGrid[idx])
                            {
                                zGrid[idx] = fzFace;
                                matGrid[idx] = MAT_TOP;
                            }
                        }
                    }
                    if (coversAll)
                        currentTopZ = Math.Max(zBot, zTop - depth);
                }
                else if (op.Kind == CamOpKind.Boss)
                {
                    double clearMargin = op.BossClearMargin;
                    double radB = op.SlotAngleDeg * Math.PI / 180.0;
                    double cB = Math.Cos(-radB);
                    double sB = Math.Sin(-radB);
                    double hx = Math.Max(0.1, op.WidthX * 0.5);
                    double hy = Math.Max(0.1, op.WidthY * 0.5);
                    double cr = Math.Min(Math.Max(0.0, op.CornerRadius), Math.Min(hx, hy));
                    double rCircle = Math.Max(0.1, op.HoleD * 0.5);
                    double slotHalfLen = Math.Max(0.0, (Math.Max(0.1, op.SlotLength) - Math.Max(0.1, op.SlotWidth)) * 0.5);
                    double slotR = Math.Max(0.05, op.SlotWidth * 0.5);

                    for (int iy = 0; iy < n; iy++)
                    {
                        double y = sy0 + iy * cellDy;
                        double dy = y - ocy;
                        int rowOff = iy * n;
                        for (int ix = 0; ix < n; ix++)
                        {
                            int idx = rowOff + ix;
                            if (matGrid[idx] == MAT_NONE) continue;
                            double x = sx0 + ix * cellDx;
                            double dx = x - ocx;
                            double sd;
                            if (op.BossShape == 1)
                            {
                                sd = Math.Sqrt(dx * dx + dy * dy) - rCircle;
                            }
                            else if (op.BossShape == 2)
                            {
                                sd = SdSlot(dx, dy, cB, sB, slotHalfLen, slotR);
                            }
                            else
                            {
                                sd = SdRoundedRect(dx, dy, hx, hy, cr);
                            }

                            if (sd <= 0.0)
                            {
                                // Keep boss top raised at currentTopZ
                                if (matGrid[idx] != MAT_CHAMFER)
                                    matGrid[idx] = MAT_BOSS;
                            }
                            else if (clearMargin <= 0.0 || sd <= clearMargin)
                            {
                                // Clear material around boss down to zCut
                                if (zCut < zGrid[idx])
                                {
                                    zGrid[idx] = zCut;
                                    matGrid[idx] = MAT_MACHINED;
                                }
                            }
                        }
                    }
                }
                else if (op.Kind == CamOpKind.RectPocket)
                {
                    double hx = Math.Max(0.1, op.WidthX * 0.5);
                    double hy = Math.Max(0.1, op.WidthY * 0.5);
                    double cr = Math.Min(Math.Max(0.0, op.CornerRadius), Math.Min(hx, hy));
                    ApplySdfCut(sx0, sy0, cellDx, cellDy, n, ocx, ocy, hx + cellStep, hy + cellStep, zCut,
                        delegate(double dx, double dy) { return SdRoundedRect(dx, dy, hx, hy, cr); });
                }
                else if (op.Kind == CamOpKind.HoleSingle)
                {
                    double r = Math.Max(0.1, op.HoleD * 0.5);
                    ApplyCircleCut(sx0, sy0, cellDx, cellDy, n, ocx, ocy, r, zCut);
                }
                else if (op.Kind == CamOpKind.HoleGrid)
                {
                    double r = Math.Max(0.1, op.HoleD * 0.5);
                    int nx = Math.Max(1, op.CountX);
                    int ny = Math.Max(1, op.CountY);
                    double spanX = (nx - 1) * op.StepX;
                    double spanY = (ny - 1) * op.StepY;
                    double startX = ocx - spanX * 0.5;
                    double startY = ocy - spanY * 0.5;
                    for (int gy = 0; gy < ny; gy++)
                    {
                        double hyPos = startY + gy * op.StepY;
                        for (int gx = 0; gx < nx; gx++)
                        {
                            double hxPos = startX + gx * op.StepX;
                            ApplyCircleCut(sx0, sy0, cellDx, cellDy, n, hxPos, hyPos, r, zCut);
                        }
                    }
                }
                else if (op.Kind == CamOpKind.HoleCircle)
                {
                    double r = Math.Max(0.1, op.HoleD * 0.5);
                    int cnt = Math.Max(1, op.CircleCount);
                    double bcR = Math.Max(0.0, op.CircleDiameter * 0.5);
                    double startDeg = op.StartAngleDeg;
                    double stepDeg = op.FullCircle ? (360.0 / cnt) : op.StepAngleDeg;
                    for (int hi = 0; hi < cnt; hi++)
                    {
                        double ang = (startDeg + hi * stepDeg) * Math.PI / 180.0;
                        double hxPos = ocx + bcR * Math.Cos(ang);
                        double hyPos = ocy + bcR * Math.Sin(ang);
                        ApplyCircleCut(sx0, sy0, cellDx, cellDy, n, hxPos, hyPos, r, zCut);
                    }
                }
                else if (op.Kind == CamOpKind.Slot)
                {
                    double l = Math.Max(0.1, op.SlotLength);
                    double w = Math.Max(0.1, op.SlotWidth);
                    double halfLen = Math.Max(0.0, (l - w) * 0.5);
                    double rSlot = Math.Max(0.05, w * 0.5);
                    double radS = op.SlotAngleDeg * Math.PI / 180.0;
                    double cS = Math.Cos(-radS);
                    double sS = Math.Sin(-radS);
                    double boundR = halfLen + rSlot + cellStep;
                    ApplySdfCut(sx0, sy0, cellDx, cellDy, n, ocx, ocy, boundR, boundR, zCut,
                        delegate(double dx, double dy) { return SdSlot(dx, dy, cS, sS, halfLen, rSlot); });
                }
                else if (op.Kind == CamOpKind.Chamfer45)
                {
                    ApplyChamfer45(op, wp, sx0, sy0, cellDx, cellDy, cellStep, n, ocx, ocy, currentTopZ, zBot);
                }
            }

            modelValid = true;
        }

        private delegate double SdfFunc(double dx, double dy);

        private void ApplySdfCut(double sx0, double sy0, double cellDx, double cellDy, int n,
            double cx, double cy, double bx, double by, float zCut, SdfFunc sdf)
        {
            int ixMin = Math.Max(0, (int)Math.Floor((cx - bx - sx0) / cellDx));
            int ixMax = Math.Min(n - 1, (int)Math.Ceiling((cx + bx - sx0) / cellDx));
            int iyMin = Math.Max(0, (int)Math.Floor((cy - by - sy0) / cellDy));
            int iyMax = Math.Min(n - 1, (int)Math.Ceiling((cy + by - sy0) / cellDy));

            for (int iy = iyMin; iy <= iyMax; iy++)
            {
                double y = sy0 + iy * cellDy;
                double dy = y - cy;
                int rowOff = iy * n;
                for (int ix = ixMin; ix <= ixMax; ix++)
                {
                    int idx = rowOff + ix;
                    if (matGrid[idx] == MAT_NONE) continue;
                    double x = sx0 + ix * cellDx;
                    double dx = x - cx;
                    if (sdf(dx, dy) <= 0.0)
                    {
                        if (zCut < zGrid[idx])
                        {
                            zGrid[idx] = zCut;
                            matGrid[idx] = MAT_MACHINED;
                        }
                    }
                }
            }
        }

        private void ApplyCircleCut(double sx0, double sy0, double cellDx, double cellDy, int n,
            double cx, double cy, double r, float zCut)
        {
            double r2 = r * r;
            int ixMin = Math.Max(0, (int)Math.Floor((cx - r - sx0) / cellDx));
            int ixMax = Math.Min(n - 1, (int)Math.Ceiling((cx + r - sx0) / cellDx));
            int iyMin = Math.Max(0, (int)Math.Floor((cy - r - sy0) / cellDy));
            int iyMax = Math.Min(n - 1, (int)Math.Ceiling((cy + r - sy0) / cellDy));

            for (int iy = iyMin; iy <= iyMax; iy++)
            {
                double dy = (sy0 + iy * cellDy) - cy;
                double dy2 = dy * dy;
                int rowOff = iy * n;
                for (int ix = ixMin; ix <= ixMax; ix++)
                {
                    int idx = rowOff + ix;
                    if (matGrid[idx] == MAT_NONE) continue;
                    double dx = (sx0 + ix * cellDx) - cx;
                    if (dx * dx + dy2 <= r2)
                    {
                        if (zCut < zGrid[idx])
                        {
                            zGrid[idx] = zCut;
                            matGrid[idx] = MAT_MACHINED;
                        }
                    }
                }
            }
        }

        private void ApplyChamfer45(CamOperation op, WorkpieceSpec wp,
            double sx0, double sy0, double cellDx, double cellDy, double cellStep, int n,
            double cx, double cy, double zRef, double zBot)
        {
            int geom = op.ChamferGeom;
            if (geom != 0 && geom != 1 && geom != 2 && geom != 3 && geom != 7 && geom != 8)
                return;

            double cSize = Math.Max(0.05, op.ChamferSize);
            double cHighlight = Math.Max(cSize, cellStep * 0.95);
            double hx = Math.Max(0.1, op.WidthX * 0.5);
            double hy = Math.Max(0.1, op.WidthY * 0.5);
            double cr = Math.Min(Math.Max(0.0, op.CornerRadius), Math.Min(hx, hy));
            double diam = (op.WidthX > 0.05) ? op.WidthX : Math.Max(0.1, op.HoleD);
            if (geom == 2 || geom == 3)
            {
                if (op.ParentOpId > 0)
                    diam = Math.Max(0.1, op.HoleD);
            }
            double rCirc = Math.Max(0.05, diam * 0.5);
            double lSlot = Math.Max(0.1, op.SlotLength);
            double wSlot = Math.Max(0.1, op.SlotWidth);
            double halfLen = Math.Max(0.0, (lSlot - wSlot) * 0.5);
            double rSlot = Math.Max(0.05, wSlot * 0.5);
            double radS = op.SlotAngleDeg * Math.PI / 180.0;
            double cS = Math.Cos(-radS);
            double sS = Math.Sin(-radS);

            bool isExternal = (geom == 0 || geom == 3 || geom == 8);

            // Bounding box
            double bx, by;
            if (geom == 0 || geom == 1)
            {
                bx = hx + cHighlight + cellStep;
                by = hy + cHighlight + cellStep;
            }
            else if (geom == 2 || geom == 3)
            {
                bx = rCirc + cHighlight + cellStep;
                by = bx;
            }
            else
            {
                bx = halfLen + rSlot + cHighlight + cellStep;
                by = bx;
            }

            int ixMin = Math.Max(0, (int)Math.Floor((cx - bx - sx0) / cellDx));
            int ixMax = Math.Min(n - 1, (int)Math.Ceiling((cx + bx - sx0) / cellDx));
            int iyMin = Math.Max(0, (int)Math.Floor((cy - by - sy0) / cellDy));
            int iyMax = Math.Min(n - 1, (int)Math.Ceiling((cy + by - sy0) / cellDy));

            for (int iy = iyMin; iy <= iyMax; iy++)
            {
                double y = sy0 + iy * cellDy;
                double dy = y - cy;
                int rowOff = iy * n;
                for (int ix = ixMin; ix <= ixMax; ix++)
                {
                    int idx = rowOff + ix;
                    if (matGrid[idx] == MAT_NONE) continue;
                    double x = sx0 + ix * cellDx;
                    double dx = x - cx;

                    double sd;
                    if (geom == 0 || geom == 1)
                        sd = SdRoundedRect(dx, dy, hx, hy, cr);
                    else if (geom == 2 || geom == 3)
                        sd = Math.Sqrt(dx * dx + dy * dy) - rCirc;
                    else
                        sd = SdSlot(dx, dy, cS, sS, halfLen, rSlot);

                    // Signed distance from contour into material:
                    // external: material is inside (sd <= 0), so distFromEdge = -sd >= 0
                    // internal: material is outside (sd >= 0), so distFromEdge = sd >= 0
                    double distFromEdge = isExternal ? (-sd) : sd;
                    if (distFromEdge >= -0.001 && distFromEdge <= cHighlight)
                    {
                        double clamped = Math.Max(0.0, distFromEdge);
                        if (clamped <= cSize)
                        {
                            float zChamfer = (float)Math.Max(zBot, zRef - (cSize - clamped));
                            if (zChamfer <= zGrid[idx] + 0.001f)
                            {
                                zGrid[idx] = Math.Min(zGrid[idx], zChamfer);
                                matGrid[idx] = MAT_CHAMFER;
                            }
                        }
                        else if (zGrid[idx] >= zRef - cSize - 0.05)
                        {
                            matGrid[idx] = MAT_CHAMFER;
                        }
                    }
                }
            }
        }

        private static double SdRoundedRect(double px, double py, double hx, double hy, double r)
        {
            double qx = Math.Abs(px) - (hx - r);
            double qy = Math.Abs(py) - (hy - r);
            double ox = (qx > 0.0) ? qx : 0.0;
            double oy = (qy > 0.0) ? qy : 0.0;
            double outside = Math.Sqrt(ox * ox + oy * oy);
            double inside = Math.Min(Math.Max(qx, qy), 0.0);
            return outside + inside - r;
        }

        private static double SdSlot(double px, double py, double cosNegA, double sinNegA, double halfLen, double radius)
        {
            double lx = px * cosNegA - py * sinNegA;
            double ly = px * sinNegA + py * cosNegA;
            double cx = Math.Max(-halfLen, Math.Min(halfLen, lx));
            double dx = lx - cx;
            return Math.Sqrt(dx * dx + ly * ly) - radius;
        }

        private void RenderRectSideWallsAndBottom(
            double mCx, double mCy, double mCz, double zMul,
            double ox, double oy, double scaleX, double scaleY,
            double cA, double sA, bool rotActive,
            double cyaw, double syaw, double cp, double sp,
            double lx, double ly, double lz,
            double hx, double hy, double hz)
        {
            int n = GRID_N;
            double cellDx = (cachedSx1 - cachedSx0) / (n - 1);
            double cellDy = (cachedSy1 - cachedSy0) / (n - 1);
            double zBot = cachedZBot;

            // 4 outer edges: South (iy=0, normal 0,-1,0), North (iy=n-1, 0,1,0), West (ix=0, -1,0,0), East (ix=n-1, 1,0,0)
            int colS = ShadeMaterial(MAT_MACHINED, 0, -1, 0, cA, sA, rotActive, cyaw, syaw, cp, sp, lx, ly, lz, hx, hy, hz, true);
            int colN = ShadeMaterial(MAT_MACHINED, 0, 1, 0, cA, sA, rotActive, cyaw, syaw, cp, sp, lx, ly, lz, hx, hy, hz, true);
            int colW = ShadeMaterial(MAT_MACHINED, -1, 0, 0, cA, sA, rotActive, cyaw, syaw, cp, sp, lx, ly, lz, hx, hy, hz, true);
            int colE = ShadeMaterial(MAT_MACHINED, 1, 0, 0, cA, sA, rotActive, cyaw, syaw, cp, sp, lx, ly, lz, hx, hy, hz, true);

            for (int ix = 0; ix < n - 1; ix++)
            {
                double x0 = cachedSx0 + ix * cellDx;
                double x1 = x0 + cellDx;

                // South edge (iy = 0)
                DrawVerticalWallQuad(x0, cachedSy0, zGrid[ix], x1, cachedSy0, zGrid[ix + 1], zBot,
                    mCx, mCy, mCz, zMul, ox, oy, scaleX, scaleY, cA, sA, rotActive, cyaw, syaw, cp, sp, colS);

                // North edge (iy = n - 1)
                int nr = (n - 1) * n;
                DrawVerticalWallQuad(x0, cachedSy1, zGrid[nr + ix], x1, cachedSy1, zGrid[nr + ix + 1], zBot,
                    mCx, mCy, mCz, zMul, ox, oy, scaleX, scaleY, cA, sA, rotActive, cyaw, syaw, cp, sp, colN);
            }

            for (int iy = 0; iy < n - 1; iy++)
            {
                double y0 = cachedSy0 + iy * cellDy;
                double y1 = y0 + cellDy;

                // West edge (ix = 0)
                DrawVerticalWallQuad(cachedSx0, y0, zGrid[iy * n], cachedSx0, y1, zGrid[(iy + 1) * n], zBot,
                    mCx, mCy, mCz, zMul, ox, oy, scaleX, scaleY, cA, sA, rotActive, cyaw, syaw, cp, sp, colW);

                // East edge (ix = n - 1)
                DrawVerticalWallQuad(cachedSx1, y0, zGrid[iy * n + n - 1], cachedSx1, y1, zGrid[(iy + 1) * n + n - 1], zBot,
                    mCx, mCy, mCz, zMul, ox, oy, scaleX, scaleY, cA, sA, rotActive, cyaw, syaw, cp, sp, colE);
            }

            // Bottom flat face (so orbiting underneath is solid)
            int colBot = ShadeMaterial(MAT_BOTTOM, 0, 0, -1, cA, sA, rotActive, cyaw, syaw, cp, sp, lx, ly, lz, hx, hy, hz, false);
            float x00, y00, d00, x10, y10, d10, x11, y11, d11, x01, y01, d01;
            ProjectPoint(cachedSx0, cachedSy0, zBot, mCx, mCy, mCz, zMul, ox, oy, scaleX, scaleY, cA, sA, rotActive, cyaw, syaw, cp, sp, out x00, out y00, out d00);
            ProjectPoint(cachedSx1, cachedSy0, zBot, mCx, mCy, mCz, zMul, ox, oy, scaleX, scaleY, cA, sA, rotActive, cyaw, syaw, cp, sp, out x10, out y10, out d10);
            ProjectPoint(cachedSx1, cachedSy1, zBot, mCx, mCy, mCz, zMul, ox, oy, scaleX, scaleY, cA, sA, rotActive, cyaw, syaw, cp, sp, out x11, out y11, out d11);
            ProjectPoint(cachedSx0, cachedSy1, zBot, mCx, mCy, mCz, zMul, ox, oy, scaleX, scaleY, cA, sA, rotActive, cyaw, syaw, cp, sp, out x01, out y01, out d01);
            RasterizeTriangle(x00, y00, d00, x10, y10, d10, x11, y11, d11, colBot, MAT_BOTTOM);
            RasterizeTriangle(x00, y00, d00, x11, y11, d11, x01, y01, d01, colBot, MAT_BOTTOM);
        }

        private void RenderCylinderSideWallsAndBottom(
            double mCx, double mCy, double mCz, double zMul,
            double ox, double oy, double scaleX, double scaleY,
            double cA, double sA, bool rotActive,
            double cyaw, double syaw, double cp, double sp,
            double lx, double ly, double lz,
            double hx, double hy, double hz)
        {
            const int segs = 72;
            double r = cachedCylRadius;
            double cx = cachedBaseX;
            double cy = cachedBaseY;
            double zTop = cachedZTop;
            double zBot = cachedZBot;

            float bcx, bcy, bcd;
            ProjectPoint(cx, cy, zBot, mCx, mCy, mCz, zMul, ox, oy, scaleX, scaleY, cA, sA, rotActive, cyaw, syaw, cp, sp, out bcx, out bcy, out bcd);
            int colBot = ShadeMaterial(MAT_BOTTOM, 0, 0, -1, cA, sA, rotActive, cyaw, syaw, cp, sp, lx, ly, lz, hx, hy, hz, false);

            for (int i = 0; i < segs; i++)
            {
                double a0 = (2.0 * Math.PI * i) / segs;
                double a1 = (2.0 * Math.PI * (i + 1)) / segs;
                double aMid = 0.5 * (a0 + a1);
                double px0 = cx + r * Math.Cos(a0);
                double py0 = cy + r * Math.Sin(a0);
                double px1 = cx + r * Math.Cos(a1);
                double py1 = cy + r * Math.Sin(a1);
                double z0 = SampleHeightSafe(px0, py0, zTop);
                double z1 = SampleHeightSafe(px1, py1, zTop);

                int col = ShadeMaterial(MAT_MACHINED, Math.Cos(aMid), Math.Sin(aMid), 0, cA, sA, rotActive, cyaw, syaw, cp, sp, lx, ly, lz, hx, hy, hz, true);
                DrawVerticalWallQuad(px0, py0, z0, px1, py1, z1, zBot,
                    mCx, mCy, mCz, zMul, ox, oy, scaleX, scaleY, cA, sA, rotActive, cyaw, syaw, cp, sp, col);

                float x0, y0, d0, x1, y1, d1;
                ProjectPoint(px0, py0, zBot, mCx, mCy, mCz, zMul, ox, oy, scaleX, scaleY, cA, sA, rotActive, cyaw, syaw, cp, sp, out x0, out y0, out d0);
                ProjectPoint(px1, py1, zBot, mCx, mCy, mCz, zMul, ox, oy, scaleX, scaleY, cA, sA, rotActive, cyaw, syaw, cp, sp, out x1, out y1, out d1);
                RasterizeTriangle(bcx, bcy, bcd, x0, y0, d0, x1, y1, d1, colBot, MAT_BOTTOM);
            }
        }

        private double SampleHeightSafe(double lx, double ly, double fallback)
        {
            double fx = (lx - cachedSx0) / Math.Max(1e-5, cachedSx1 - cachedSx0) * (GRID_N - 1);
            double fy = (ly - cachedSy0) / Math.Max(1e-5, cachedSy1 - cachedSy0) * (GRID_N - 1);
            int ix = Math.Max(0, Math.Min(GRID_N - 1, (int)Math.Round(fx)));
            int iy = Math.Max(0, Math.Min(GRID_N - 1, (int)Math.Round(fy)));
            int idx = iy * GRID_N + ix;
            if (matGrid[idx] != MAT_NONE) return zGrid[idx];
            return fallback;
        }

        private void DrawVerticalWallQuad(
            double x0, double y0, double zTop0,
            double x1, double y1, double zTop1,
            double zBot,
            double mCx, double mCy, double mCz, double zMul,
            double ox, double oy, double scaleX, double scaleY,
            double cA, double sA, bool rotActive,
            double cyaw, double syaw, double cp, double sp,
            int rgb)
        {
            float tx0, ty0, td0, tx1, ty1, td1, bx0, by0, bd0, bx1, by1, bd1;
            ProjectPoint(x0, y0, zTop0, mCx, mCy, mCz, zMul, ox, oy, scaleX, scaleY, cA, sA, rotActive, cyaw, syaw, cp, sp, out tx0, out ty0, out td0);
            ProjectPoint(x1, y1, zTop1, mCx, mCy, mCz, zMul, ox, oy, scaleX, scaleY, cA, sA, rotActive, cyaw, syaw, cp, sp, out tx1, out ty1, out td1);
            ProjectPoint(x0, y0, zBot, mCx, mCy, mCz, zMul, ox, oy, scaleX, scaleY, cA, sA, rotActive, cyaw, syaw, cp, sp, out bx0, out by0, out bd0);
            ProjectPoint(x1, y1, zBot, mCx, mCy, mCz, zMul, ox, oy, scaleX, scaleY, cA, sA, rotActive, cyaw, syaw, cp, sp, out bx1, out by1, out bd1);

            RasterizeTriangle(tx0, ty0, td0, tx1, ty1, td1, bx1, by1, bd1, rgb, MAT_MACHINED);
            RasterizeTriangle(tx0, ty0, td0, bx1, by1, bd1, bx0, by0, bd0, rgb, MAT_MACHINED);
        }

        private void ProjectPoint(
            double lxPos, double lyPos, double pz,
            double mCx, double mCy, double mCz, double zMul,
            double ox, double oy, double scaleX, double scaleY,
            double cA, double sA, bool rotActive,
            double cyaw, double syaw, double cp, double sp,
            out float sx, out float sy, out float depth)
        {
            double wx, wy;
            if (rotActive)
            {
                double dx0 = lxPos - cachedBaseX;
                double dy0 = lyPos - cachedBaseY;
                wx = cachedBaseX + dx0 * cA - dy0 * sA;
                wy = cachedBaseY + dx0 * sA + dy0 * cA;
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
            depth = (float)(ry * cp - dz * sp);
            sx = (float)(ox + rx * scaleX);
            sy = (float)(oy - rz * scaleY);
        }

        private int ShadeMaterial(
            byte mat, double lnx, double lny, double lnz,
            double cA, double sA, bool rotActive,
            double cyaw, double syaw, double cp, double sp,
            double lx, double ly, double lz,
            double hx, double hy, double hz,
            bool isOuterWall)
        {
            // Rotate normal by workpiece rotation if active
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

            // Transform normal to camera space:
            // screenRight = rx, screenUp = rz, depthIntoScreen = ry*cp - wz*sp => towardsCamera = -(ry*cp - wz*sp)
            double nrx = wx * cyaw - wy * syaw;
            double nry = wx * syaw + wy * cyaw;
            double nrz = wz * cp + nry * sp;
            double nvz = wz * sp - nry * cp;

            // Two-sided normal flip
            if (nvz < 0.0)
            {
                nrx = -nrx;
                nrz = -nrz;
                nvz = -nvz;
            }

            double diff = nrx * lx + nrz * ly + nvz * lz;
            if (diff < 0.0) diff = 0.0;

            double ndh = nrx * hx + nrz * hy + nvz * hz;
            if (ndh < 0.0) ndh = 0.0;

            double baseR, baseG, baseB;
            double ambient, diffuseStr, specStr, specPow;

            if (mat == MAT_CHAMFER)
            {
                // Bright silver-gold bevel (#DCE8F7 base + warm crisp specular)
                baseR = 220.0; baseG = 232.0; baseB = 247.0;
                ambient = 0.48;
                diffuseStr = 0.48;
                specStr = 0.55;
                specPow = 18.0;
            }
            else if (mat == MAT_BOSS)
            {
                // Slightly brighter aluminum for raised boss
                baseR = 168.0; baseG = 183.0; baseB = 201.0;
                ambient = 0.42;
                diffuseStr = 0.56;
                specStr = 0.22;
                specPow = 24.0;
            }
            else if (mat == MAT_MACHINED)
            {
                // Dark metal for pockets, holes, slots, walls (#6E7F94)
                baseR = 110.0; baseG = 127.0; baseB = 148.0;
                ambient = isOuterWall ? 0.36 : 0.34;
                diffuseStr = 0.58;
                specStr = isOuterWall ? 0.14 : 0.16;
                specPow = 20.0;
            }
            else if (mat == MAT_BOTTOM)
            {
                baseR = 78.0; baseG = 92.0; baseB = 110.0;
                ambient = 0.38;
                diffuseStr = 0.42;
                specStr = 0.05;
                specPow = 12.0;
            }
            else
            {
                // Matte aluminum top (#9AA9BC)
                baseR = 154.0; baseG = 169.0; baseB = 188.0;
                ambient = 0.40;
                diffuseStr = 0.54;
                specStr = 0.18;
                specPow = 28.0;
            }

            double spec = Math.Pow(ndh, specPow) * specStr;
            double shade = ambient + diff * diffuseStr;

            int r, g, b;
            if (mat == MAT_CHAMFER)
            {
                // Slight golden tint on chamfer highlight so it pops against aluminum
                r = ClampByte(baseR * shade + spec * 255.0 + 10.0);
                g = ClampByte(baseG * shade + spec * 246.0 + 4.0);
                b = ClampByte(baseB * shade + spec * 225.0);
            }
            else
            {
                r = ClampByte(baseR * shade + spec * 240.0);
                g = ClampByte(baseG * shade + spec * 246.0);
                b = ClampByte(baseB * shade + spec * 255.0);
            }

            return unchecked((int)0xFF000000) | (r << 16) | (g << 8) | b;
        }

        private void RasterizeTriangle(
            float x0, float y0, float d0,
            float x1, float y1, float d1,
            float x2, float y2, float d2,
            int rgb, byte mat)
        {
            float area = (x1 - x0) * (y2 - y0) - (y1 - y0) * (x2 - x0);
            if (Math.Abs(area) < 0.01f) return;

            int minX = Math.Max(0, (int)Math.Floor(Math.Min(x0, Math.Min(x1, x2))));
            int maxX = Math.Min(bufW - 1, (int)Math.Ceiling(Math.Max(x0, Math.Max(x1, x2))));
            int minY = Math.Max(0, (int)Math.Floor(Math.Min(y0, Math.Min(y1, y2))));
            int maxY = Math.Min(bufH - 1, (int)Math.Ceiling(Math.Max(y0, Math.Max(y1, y2))));
            if (minX > maxX || minY > maxY) return;

            float invArea = 1.0f / area;
            float e01x = x1 - x0, e01y = y1 - y0;
            float e12x = x2 - x1, e12y = y2 - y1;
            float e20x = x0 - x2, e20y = y0 - y2;

            bool positive = area > 0.0f;
            int w = bufW;

            for (int py = minY; py <= maxY; py++)
            {
                float fy = py + 0.5f;
                int rowOff = py * w;
                for (int px = minX; px <= maxX; px++)
                {
                    float fx = px + 0.5f;
                    float w0 = (fx - x1) * e12y - (fy - y1) * e12x;
                    float w1 = (fx - x2) * e20y - (fy - y2) * e20x;
                    float w2 = (fx - x0) * e01y - (fy - y0) * e01x;

                    if (positive)
                    {
                        if (w0 > 0.0f || w1 > 0.0f || w2 > 0.0f) continue;
                    }
                    else
                    {
                        if (w0 < 0.0f || w1 < 0.0f || w2 < 0.0f) continue;
                    }

                    // Normalize barycentric weights (flip sign since edge cross is inverted)
                    float bw0 = -w0 * invArea;
                    float bw1 = -w1 * invArea;
                    float bw2 = -w2 * invArea;
                    float d = bw0 * d0 + bw1 * d1 + bw2 * d2;

                    int idx = rowOff + px;
                    if (d < depthBuf[idx])
                    {
                        depthBuf[idx] = d;
                        colorBuf[idx] = rgb;
                        matBuf[idx] = mat;
                    }
                }
            }
        }

        private void ApplyCreaseEdges(int rw, int rh)
        {
            const int edgeColor = unchecked((int)0xFF2E3A4A);
            for (int y = 1; y < rh - 1; y++)
            {
                int rowOff = y * rw;
                for (int x = 1; x < rw - 1; x++)
                {
                    int idx = rowOff + x;
                    byte m = matBuf[idx];
                    if (m == MAT_NONE) continue;

                    byte mR = matBuf[idx + 1];
                    byte mD = matBuf[idx + rw];
                    // Silhouette border or material boundary
                    if (mR == MAT_NONE || mD == MAT_NONE || matBuf[idx - 1] == MAT_NONE || matBuf[idx - rw] == MAT_NONE)
                    {
                        colorBuf[idx] = BlendRgb(colorBuf[idx], edgeColor, 0.65f);
                    }
                    else if ((m == MAT_CHAMFER && (mR == MAT_TOP || mR == MAT_BOSS || mD == MAT_TOP || mD == MAT_BOSS)) ||
                             ((m == MAT_TOP || m == MAT_BOSS) && (mR == MAT_CHAMFER || mD == MAT_CHAMFER)))
                    {
                        colorBuf[idx] = BlendRgb(colorBuf[idx], edgeColor, 0.25f);
                    }
                }
            }
        }

        private void RenderStockRimLines(
            double mCx, double mCy, double mCz, double zMul,
            double ox, double oy, double scaleX, double scaleY,
            double cA, double sA, bool rotActive,
            double cyaw, double syaw, double cp, double sp)
        {
            const int rimColor = unchecked((int)0xFF2B3748);
            double zBot = cachedZBot;

            if (cachedWpShape == 0)
            {
                double[,] corners = new double[,]
                {
                    { cachedSx0, cachedSy0 },
                    { cachedSx1, cachedSy0 },
                    { cachedSx1, cachedSy1 },
                    { cachedSx0, cachedSy1 }
                };
                float[] tx = new float[4], ty = new float[4], td = new float[4];
                float[] bx = new float[4], by = new float[4], bd = new float[4];
                for (int i = 0; i < 4; i++)
                {
                    double zT = SampleHeightSafe(corners[i, 0], corners[i, 1], cachedZTop);
                    ProjectPoint(corners[i, 0], corners[i, 1], zT, mCx, mCy, mCz, zMul, ox, oy, scaleX, scaleY, cA, sA, rotActive, cyaw, syaw, cp, sp, out tx[i], out ty[i], out td[i]);
                    ProjectPoint(corners[i, 0], corners[i, 1], zBot, mCx, mCy, mCz, zMul, ox, oy, scaleX, scaleY, cA, sA, rotActive, cyaw, syaw, cp, sp, out bx[i], out by[i], out bd[i]);
                }
                for (int i = 0; i < 4; i++)
                {
                    int next = (i + 1) % 4;
                    DrawDepthLine(tx[i], ty[i], td[i] - 0.15f, tx[next], ty[next], td[next] - 0.15f, rimColor);
                    DrawDepthLine(bx[i], by[i], bd[i] - 0.15f, bx[next], by[next], bd[next] - 0.15f, rimColor);
                    DrawDepthLine(tx[i], ty[i], td[i] - 0.15f, bx[i], by[i], bd[i] - 0.15f, rimColor);
                }
            }
            else
            {
                const int segs = 72;
                double r = cachedCylRadius;
                double cx = cachedBaseX;
                double cy = cachedBaseY;
                float ptx = 0, pty = 0, ptd = 0, pbx = 0, pby = 0, pbd = 0;
                for (int i = 0; i <= segs; i++)
                {
                    double a = (2.0 * Math.PI * i) / segs;
                    double px = cx + r * Math.Cos(a);
                    double py = cy + r * Math.Sin(a);
                    double zT = SampleHeightSafe(px, py, cachedZTop);
                    float ctx, cty, ctd, cbx, cby, cbd;
                    ProjectPoint(px, py, zT, mCx, mCy, mCz, zMul, ox, oy, scaleX, scaleY, cA, sA, rotActive, cyaw, syaw, cp, sp, out ctx, out cty, out ctd);
                    ProjectPoint(px, py, zBot, mCx, mCy, mCz, zMul, ox, oy, scaleX, scaleY, cA, sA, rotActive, cyaw, syaw, cp, sp, out cbx, out cby, out cbd);
                    if (i > 0)
                    {
                        DrawDepthLine(ptx, pty, ptd - 0.15f, ctx, cty, ctd - 0.15f, rimColor);
                        DrawDepthLine(pbx, pby, pbd - 0.15f, cbx, cby, cbd - 0.15f, rimColor);
                    }
                    ptx = ctx; pty = cty; ptd = ctd;
                    pbx = cbx; pby = cby; pbd = cbd;
                }
            }
        }

        private void DrawDepthLine(float x0, float y0, float d0, float x1, float y1, float d1, int rgb)
        {
            float dx = x1 - x0;
            float dy = y1 - y0;
            int steps = (int)Math.Ceiling(Math.Max(Math.Abs(dx), Math.Abs(dy)));
            if (steps <= 0) return;
            if (steps > 2048) steps = 2048;

            float sx = dx / steps;
            float sy = dy / steps;
            float sd = (d1 - d0) / steps;
            float x = x0, y = y0, d = d0;
            int w = bufW, h = bufH;

            for (int i = 0; i <= steps; i++)
            {
                int ix = (int)x;
                int iy = (int)y;
                if (ix >= 0 && ix < w && iy >= 0 && iy < h)
                {
                    int idx = iy * w + ix;
                    if (d <= depthBuf[idx])
                    {
                        colorBuf[idx] = BlendRgb(colorBuf[idx], rgb, 0.72f);
                    }
                }
                x += sx;
                y += sy;
                d += sd;
            }
        }

        private static int DarkenColor(int rgb, float factor)
        {
            int r = ClampByte(((rgb >> 16) & 0xFF) * factor);
            int g = ClampByte(((rgb >> 8) & 0xFF) * factor);
            int b = ClampByte((rgb & 0xFF) * factor);
            return unchecked((int)0xFF000000) | (r << 16) | (g << 8) | b;
        }

        private static int BlendRgb(int dst, int src, float alpha)
        {
            float inv = 1.0f - alpha;
            int r = ClampByte(((dst >> 16) & 0xFF) * inv + ((src >> 16) & 0xFF) * alpha);
            int g = ClampByte(((dst >> 8) & 0xFF) * inv + ((src >> 8) & 0xFF) * alpha);
            int b = ClampByte((dst & 0xFF) * inv + (src & 0xFF) * alpha);
            return unchecked((int)0xFF000000) | (r << 16) | (g << 8) | b;
        }

        private static int ClampByte(double v)
        {
            if (v < 0.0) return 0;
            if (v > 255.0) return 255;
            return (int)v;
        }
    }
}
