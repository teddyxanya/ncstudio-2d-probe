using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NcStudioProbeGen
{
    public class StockSimulationResult : IDisposable
    {
        public Bitmap HeightmapBmp;
        public int GridW;
        public int GridH;
        public double[,] Heights;
        public bool[,] GougeMask;
        public double MinX, MaxX, MinY, MaxY, ZTop, ZBot;
        public int RapidGougeCount;
        public double MaxCutDepth;
        public double RemovedVolumeMm3;
        public string Summary = "";

        public void Dispose()
        {
            if (HeightmapBmp != null)
            {
                HeightmapBmp.Dispose();
                HeightmapBmp = null;
            }
        }
    }

    public static class StockSimulator
    {
        public static StockSimulationResult Simulate(PartProject proj, CamGenResult genRes, int gridResolution)
        {
            StockSimulationResult res = new StockSimulationResult();
            if (proj == null || proj.Workpiece == null)
            {
                res.Summary = "Нет проекта";
                return res;
            }

            WorkpieceSpec wp = proj.Workpiece;
            double minX, maxX, minY, maxY, zBot, zTop;
            wp.GetStockBounds(out minX, out maxX, out minY, out maxY, out zBot, out zTop);
            double spanX = Math.Max(1.0, maxX - minX);
            double spanY = Math.Max(1.0, maxY - minY);

            int maxDim = Math.Max(32, Math.Min(320, gridResolution));
            int gw, gh;
            if (spanX >= spanY)
            {
                gw = maxDim;
                gh = Math.Max(16, (int)Math.Round(maxDim * (spanY / spanX)));
            }
            else
            {
                gh = maxDim;
                gw = Math.Max(16, (int)Math.Round(maxDim * (spanX / spanY)));
            }

            double dx = spanX / gw;
            double dy = spanY / gh;
            double cellArea = dx * dy;

            double[,] heights = new double[gw, gh];
            bool[,] inStock = new bool[gw, gh];
            bool[,] gouge = new bool[gw, gh];
            bool isCyl = (wp.Shape == 1);
            double cylCx = (minX + maxX) * 0.5;
            double cylCy = (minY + maxY) * 0.5;
            double cylR = Math.Max(0.5, Math.Min(spanX, spanY) * 0.5);
            double cylR2 = cylR * cylR;
            for (int y = 0; y < gh; y++)
            {
                double cyWorld = minY + (y + 0.5) * dy;
                double dcy = cyWorld - cylCy;
                for (int x = 0; x < gw; x++)
                {
                    if (!isCyl)
                    {
                        inStock[x, y] = true;
                        heights[x, y] = zTop;
                    }
                    else
                    {
                        double cxWorld = minX + (x + 0.5) * dx;
                        double dcx = cxWorld - cylCx;
                        if (dcx * dcx + dcy * dcy <= cylR2 + 1e-6)
                        {
                            inStock[x, y] = true;
                            heights[x, y] = zTop;
                        }
                        else
                        {
                            inStock[x, y] = false;
                            heights[x, y] = zBot;
                        }
                    }
                }
            }

            Dictionary<int, CamOperation> opMap = new Dictionary<int, CamOperation>();
            if (proj.Operations != null)
            {
                for (int i = 0; i < proj.Operations.Count; i++)
                {
                    CamOperation o = proj.Operations[i];
                    if (o != null) opMap[o.Id] = o;
                }
            }

            int rapidGouges = 0;
            double maxDepth = 0.0;

            List<ToolpathSeg> simSegs = (genRes != null && genRes.LocalPreviewSegs != null && genRes.LocalPreviewSegs.Count > 0)
                ? genRes.LocalPreviewSegs
                : ((genRes != null) ? genRes.PreviewSegs : null);
            if (simSegs != null)
            {
                for (int si = 0; si < simSegs.Count; si++)
                {
                    ToolpathSeg sg = simSegs[si];
                    if (sg.Kind == 2) continue; // outline only

                    CamOperation op = null;
                    if (sg.OpId > 0) opMap.TryGetValue(sg.OpId, out op);
                    double toolD = (op != null) ? Math.Max(0.2, op.ToolD) : 6.0;
                    double rTool = toolD * 0.5;
                    ToolCategory cat = (op != null) ? op.EffectiveToolCategory() : ToolCategory.FlatEndMill;

                    double segLen = Math.Sqrt((sg.X2 - sg.X1) * (sg.X2 - sg.X1) + (sg.Y2 - sg.Y1) * (sg.Y2 - sg.Y1));
                    double stepLen = Math.Max(0.25, Math.Min(dx, dy) * 0.75);
                    int steps = Math.Max(1, Math.Min(400, (int)Math.Ceiling(segLen / stepLen)));

                    bool isRapid = (sg.Kind == 0);
                    // Vertical rapid retract out of an already-cut hole/pocket is never a gouge.
                    if (isRapid && segLen < 1e-4 && sg.Z2 > sg.Z1)
                        continue;
                    bool segGouged = false;
                    int rCellsX = Math.Max(0, (int)Math.Ceiling(rTool / dx));
                    int rCellsY = Math.Max(0, (int)Math.Ceiling(rTool / dy));

                    for (int st = 0; st <= steps; st++)
                    {
                        double t = (double)st / steps;
                        double px = sg.X1 + (sg.X2 - sg.X1) * t;
                        double py = sg.Y1 + (sg.Y2 - sg.Y1) * t;
                        double pz = sg.Z1 + (sg.Z2 - sg.Z1) * t;

                        if (isRapid)
                        {
                            // Check rapid move against current stock surface
                            if (pz < zTop - 0.05)
                            {
                                int cx = (int)Math.Floor((px - minX) / dx);
                                int cy = (int)Math.Floor((py - minY) / dy);
                                if (cx >= 0 && cx < gw && cy >= 0 && cy < gh && inStock[cx, cy])
                                {
                                    if (pz < heights[cx, cy] - 0.15)
                                    {
                                        gouge[cx, cy] = true;
                                        segGouged = true;
                                    }
                                }
                            }
                            continue;
                        }

                        int ixCenter = (int)Math.Floor((px - minX) / dx);
                        int iyCenter = (int)Math.Floor((py - minY) / dy);
                        int ix0 = Math.Max(0, ixCenter - rCellsX);
                        int ix1 = Math.Min(gw - 1, ixCenter + rCellsX);
                        int iy0 = Math.Max(0, iyCenter - rCellsY);
                        int iy1 = Math.Min(gh - 1, iyCenter + rCellsY);

                        for (int iy = iy0; iy <= iy1; iy++)
                        {
                            double cyWorld = minY + (iy + 0.5) * dy;
                            double ddy = cyWorld - py;
                            for (int ix = ix0; ix <= ix1; ix++)
                            {
                                if (!inStock[ix, iy]) continue;
                                double cxWorld = minX + (ix + 0.5) * dx;
                                double ddx = cxWorld - px;
                                double dist = Math.Sqrt(ddx * ddx + ddy * ddy);
                                if (dist > rTool) continue;

                                double cutZ = pz;
                                if (op != null && op.VCarveEnabled)
                                {
                                    double halfRad = Math.Max(5.0, Math.Min(80.0, op.VCarveAngleDeg * 0.5)) * Math.PI / 180.0;
                                    cutZ = pz + dist / Math.Tan(halfRad);
                                }
                                else if (cat == ToolCategory.ChamferMill90)
                                    cutZ = pz + dist; // 45-degree cone
                                else if (cat == ToolCategory.Drill)
                                    cutZ = pz + dist * 0.60086; // 118-degree point angle

                                if (cutZ < heights[ix, iy])
                                {
                                    double clampedZ = Math.Max(zBot - 2.0, cutZ);
                                    heights[ix, iy] = clampedZ;
                                    double dCur = zTop - clampedZ;
                                    if (dCur > maxDepth) maxDepth = dCur;
                                }
                            }
                        }
                    }

                    if (segGouged) rapidGouges++;
                }
            }

            double removedVol = 0.0;
            for (int y = 0; y < gh; y++)
                for (int x = 0; x < gw; x++)
                    if (inStock[x, y])
                        removedVol += Math.Max(0.0, zTop - heights[x, y]) * cellArea;

            res.GridW = gw;
            res.GridH = gh;
            res.Heights = heights;
            res.GougeMask = gouge;
            res.MinX = minX; res.MaxX = maxX;
            res.MinY = minY; res.MaxY = maxY;
            res.ZTop = zTop; res.ZBot = zBot;
            res.RapidGougeCount = rapidGouges;
            res.MaxCutDepth = maxDepth;
            res.RemovedVolumeMm3 = removedVol;
            res.HeightmapBmp = RenderHillshadeBitmap(heights, inStock, gouge, gw, gh, dx, dy, zTop, zBot);
            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "Сетка {0}×{1} | Снято: {2:0.0} мм³ | Макс. глубина: {3:0.00} мм | Зарезы G00: {4}",
                gw, gh, removedVol, maxDepth, rapidGouges);
            return res;
        }

        private static Bitmap RenderHillshadeBitmap(
            double[,] heights, bool[,] inStock, bool[,] gouge, int gw, int gh, double dx, double dy, double zTop, double zBot)
        {
            Bitmap bmp = new Bitmap(gw, gh, PixelFormat.Format32bppArgb);
            Rectangle rect = new Rectangle(0, 0, gw, gh);
            BitmapData data = bmp.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            int stride = data.Stride;
            byte[] buf = new byte[Math.Abs(stride) * gh];
            double zSpan = Math.Max(0.5, zTop - zBot);

            // Light direction (normalized)
            double lx = -0.55, ly = 0.45, lz = 0.70;
            double lLen = Math.Sqrt(lx * lx + ly * ly + lz * lz);
            lx /= lLen; ly /= lLen; lz /= lLen;

            for (int y = 0; y < gh; y++)
            {
                int bmpRow = (gh - 1 - y); // Flip Y so +Y is up
                int rowOff = bmpRow * stride;
                for (int x = 0; x < gw; x++)
                {
                    int off = rowOff + x * 4;
                    if (inStock != null && !inStock[x, y])
                    {
                        buf[off + 0] = 30;
                        buf[off + 1] = 22;
                        buf[off + 2] = 18;
                        buf[off + 3] = 255;
                        continue;
                    }
                    if (gouge[x, y])
                    {
                        buf[off + 0] = 45;
                        buf[off + 1] = 45;
                        buf[off + 2] = 245;
                        buf[off + 3] = 255;
                        continue;
                    }

                    double z = heights[x, y];
                    int xL = Math.Max(0, x - 1), xR = Math.Min(gw - 1, x + 1);
                    int yD = Math.Max(0, y - 1), yU = Math.Min(gh - 1, y + 1);
                    double zL = (inStock == null || inStock[xL, y]) ? heights[xL, y] : z;
                    double zR = (inStock == null || inStock[xR, y]) ? heights[xR, y] : z;
                    double zD = (inStock == null || inStock[x, yD]) ? heights[x, yD] : z;
                    double zU = (inStock == null || inStock[x, yU]) ? heights[x, yU] : z;

                    double dzdx = (zR - zL) / (2.0 * dx);
                    double dzdy = (zU - zD) / (2.0 * dy);
                    double nx = -dzdx, ny = -dzdy, nz = 1.0;
                    double nLen = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                    nx /= nLen; ny /= nLen; nz /= nLen;
                    double shade = Math.Max(0.28, Math.Min(1.20, 0.35 + 0.80 * Math.Max(0.0, nx * lx + ny * ly + nz * lz)));

                    double frac = Math.Max(0.0, Math.Min(1.0, (zTop - z) / zSpan));
                    int r, g, b;
                    if (z < zBot - 0.05)
                    {
                        // Through-cut / spoilboard
                        r = 28; g = 34; b = 46;
                    }
                    else if (frac < 0.01)
                    {
                        // Uncut stock top (bright aluminum)
                        r = (int)(178 * shade);
                        g = (int)(192 * shade);
                        b = (int)(208 * shade);
                    }
                    else
                    {
                        // Cut depth gradient: steel-blue -> cyan -> deep teal
                        r = (int)((140 - 90 * frac) * shade);
                        g = (int)((175 - 50 * frac) * shade);
                        b = (int)((215 - 35 * frac) * shade);
                    }

                    buf[off + 0] = (byte)Math.Max(0, Math.Min(255, b));
                    buf[off + 1] = (byte)Math.Max(0, Math.Min(255, g));
                    buf[off + 2] = (byte)Math.Max(0, Math.Min(255, r));
                    buf[off + 3] = 255;
                }
            }

            Marshal.Copy(buf, 0, data.Scan0, buf.Length);
            bmp.UnlockBits(data);
            return bmp;
        }

        public static void ShowSimulationDialog(IWin32Window owner, PartProject proj, CamGenResult genRes)
        {
            using (StockSimulationResult sim = Simulate(proj, genRes, 180))
            using (Font dlgFont = new Font("Segoe UI", 9.0F))
            using (Font infoFont = new Font("Segoe UI", 9.2F, FontStyle.Bold))
            using (Form dlg = new Form())
            {
                dlg.Text = "3D-Симуляция снятия материала (Z-буфер / Dexel)";
                dlg.Size = new Size(760, 560);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.BackColor = Color.FromArgb(20, 24, 32);
                dlg.ForeColor = Color.White;
                dlg.Font = dlgFont;
                dlg.KeyPreview = true;

                Label lblInfo = new Label();
                lblInfo.Dock = DockStyle.Top;
                lblInfo.Height = 36;
                lblInfo.TextAlign = ContentAlignment.MiddleLeft;
                lblInfo.Padding = new Padding(12, 0, 12, 0);
                lblInfo.Font = infoFont;
                lblInfo.BackColor = (sim.RapidGougeCount > 0) ? Color.FromArgb(115, 32, 32) : Color.FromArgb(28, 78, 52);
                lblInfo.Text = sim.Summary;

                PictureBox pb = new PictureBox();
                pb.Dock = DockStyle.Fill;
                pb.SizeMode = PictureBoxSizeMode.Zoom;
                pb.BackColor = Color.FromArgb(14, 18, 24);
                pb.Image = sim.HeightmapBmp;

                Panel bot = new Panel();
                bot.Dock = DockStyle.Bottom;
                bot.Height = 42;
                bot.BackColor = Color.FromArgb(24, 29, 38);

                Label lblLegend = new Label();
                lblLegend.Text = "Светлый = нетронутый металл | Синий/тёмный = глубина реза | Красный = ЗАРЕЗ на ускоренном ходе G00";
                lblLegend.Location = new Point(12, 11);
                lblLegend.Size = new Size(620, 20);
                lblLegend.ForeColor = Color.FromArgb(190, 205, 225);

                Button btnClose = new Button();
                btnClose.Text = "Закрыть";
                btnClose.Size = new Size(92, 28);
                btnClose.Location = new Point(642, 7);
                btnClose.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                btnClose.FlatStyle = FlatStyle.Flat;
                btnClose.BackColor = Color.FromArgb(52, 62, 82);
                btnClose.ForeColor = Color.White;
                btnClose.DialogResult = DialogResult.OK;

                bot.Controls.Add(lblLegend);
                bot.Controls.Add(btnClose);
                dlg.Controls.Add(pb);
                dlg.Controls.Add(bot);
                dlg.Controls.Add(lblInfo);
                dlg.CancelButton = btnClose;
                dlg.ShowDialog(owner);
            }
        }
    }
}
