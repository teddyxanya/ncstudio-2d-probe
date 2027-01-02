using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace NcStudioProbeGen
{
    public static class SelfTestSuite
    {
        public static void RunAll(MainForm main, UnifiedWorkspaceForm ws, ScanForm scan, MillForm mill)
        {
            if (main == null) throw new ArgumentNullException("main");
            if (ws == null) throw new ArgumentNullException("ws");
            if (scan == null) throw new ArgumentNullException("scan");
            if (mill == null) throw new ArgumentNullException("mill");

            // Snapshot UI & project state to restore cleanly afterwards
            Size savedSize = main.Size;
            int savedTab = main.ActiveTabIndex;
            bool savedCamMode = ws.IsCamMode;
            bool savedAdv = mill.AdvancedExpanded;
            WorkpieceSpec savedWp = ws.Project.Workpiece.Clone();
            List<CamOperation> savedOps = new List<CamOperation>();
            for (int i = 0; i < ws.Project.Operations.Count; i++)
                savedOps.Add(ws.Project.Operations[i].Clone());
            List<MeasuredFeature> savedFeatures = main.GetLastFeatures();
            List<ScanPoint> savedPoints = main.GetLastScanPoints();

            try
            {
                // 1. Unified Workspace & Tab Navigation + Mini Mode
                TestTabNavigationAndMiniMode(main, ws, scan, mill);

                // 2. UI Overlap & Clipping Audit at 980x600 and 1240x750
                TestLayoutAuditAtBothSizes(main, ws, scan, mill);

                // 3. KMM -> Project Transfer & Preservation
                TestKmmToProjectTransferAndPreservation(main, ws);

                // 4. All R2 Operations + DXF + Multi-Op Combined .nc Verification
                TestAllR2OpsDxfAndVerifier();

                // 4f. Gate 2 Regression Tests (multi-pass clearance, rotated geom=6, DXF edge cases, ApplySettingsDict, FlushPendingEdits, KMM local transform)
                TestGate2Regressions(main, ws, mill);

                // 4g. v6.2.0 Feature Tests (FeatureAnchor, ParentOpId, CornerRadius, ChamferGeom=7, RestMachining, ToolPrograms, pnlVisHeader)
                TestV620Features(main, ws, mill);

                // 4h. v6.3.0 Feature Tests (Boss 3 shapes, associative chamfer 0/3/8, SolidModelRenderer, header checkboxes)
                TestV630Features(main, ws, mill);

                // 4i. v6.4.0 Feature Tests (stock allowances, GetStockBounds, ShowToolpath + OpId, vector SolidModelRenderer, axis naming, workflow toggle)
                TestV640Features(main, ws, mill);

                // 4j. v6.5.0 Feature Tests (all 15 features: StartZ, .ncproj, Tabs, PreFlight, Mirror/Dup, Backplot, SpeedsFeeds, Undo/Redo, GroupByTool, DIN 912/7991, SetupSheet, TextEngrave, 2-Sided, DXF Export, Probe StockTopZ)
                TestV650Features(main, ws, mill);

                // 4k. v6.6.0 Math, Probing Macros, CMM & CAM Audit Regression Tests
                TestV660MathAndCamAudit(main, ws, mill);

                // 4l. v7.0.0 Full Roadmap Tests (P1-P3)
                TestV700RoadmapFeatures(main, ws, mill);

                // 4m. v7.1.0 Polish Tests (MillForm advanced params, chkAutoLevel sync, SetupSheet v7.0)
                TestV710Polish(main, ws, mill);

                // 4n. v7.2.0 Hardening Tests (cylinder StockSimulator, V-Carve cone, DRILL_ON_MILL thread, Serializer clamping)
                TestV720Hardening(main, ws, mill);

                // 4o. v7.3.0 Deep Audit Tests (ContourPocketFill inversion guard, external ThreadMill lead-in/out)
                TestV730DeepAudit(main, ws, mill);

                // 4p. v7.4.0 Audit Tests (TextEngrave parens, SurfaceAutoLeveler leading spaces & flat arcs, DxfExporter cylinder origin)
                TestV740Audit(main, ws, mill);

                // 4q. v7.5.0 Boss Helical/Ramp Entry Audit Tests (BossShape 0/1/2)
                TestV750BossAudit(main, ws, mill);

                // 4r. v7.6.0 Pocket/Slot Audit Tests (EmitRoundedRectPass midX start, ClimbCut, Slot FinishAllowance)
                TestV760PocketSlotAudit(main, ws, mill);

                // 4s. v7.7.0 Chamfer Audit Tests (sticky ChamferTooLarge, per-op PreFlight CHAMFER_TOO_LARGE)
                TestV770ChamferAudit(main, ws, mill);

                // 4t. v7.8.0 Final Audit Tests (CreateRestMachiningOp flag reset, ComputeCalibratedBallD Y-only)
                TestV780FinalAudit(main, ws, mill);

                // 4u. v7.9.0 Hardcore Audit Tests (degenerate 2-vertex circle bulge, Peck Drill rapid return)
                TestV790HardcoreAudit(main, ws, mill);

                // 5. Preserve Legacy Self-Tests
                ws.SwitchSubMode(false);
                Application.DoEvents();
                scan.RunExportSelfTest();

                ws.SwitchSubMode(true);
                Application.DoEvents();
                mill.RunMillSelfTest();
            }
            finally
            {
                main.UpdateLastScanData(savedPoints, savedFeatures);
                ws.Project.Workpiece = savedWp;
                ws.Project.Operations.Clear();
                for (int i = 0; i < savedOps.Count; i++)
                    ws.Project.Operations.Add(savedOps[i]);
                ws.SyncWorkpieceToUi();
                ws.RefreshOpsList(0);
                if (ws.Project.Operations.Count > 0)
                    mill.LoadOperation(ws.Project.Operations[0], ws.Project.Workpiece);
                mill.AdvancedExpanded = savedAdv;
                ws.SwitchSubMode(savedCamMode);
                ws.RefreshProjectGeneration();
                main.SwitchTab(savedTab);
                main.Size = savedSize;
                Application.DoEvents();
            }
        }

        // =========================================================================
        // 1. Unified Workspace & Tab Navigation
        // =========================================================================
        private static void TestTabNavigationAndMiniMode(MainForm main, UnifiedWorkspaceForm ws, ScanForm scan, MillForm mill)
        {
            List<Button> allBtns = new List<Button>();
            CollectControlsOfType<Button>(main, allBtns);

            Button btnTabProbe = FindButtonByText(allBtns, "1. 3D-Щуп");
            Button btnTabWorkspace = FindButtonByText(allBtns, "2. КИМ • Проект • Фрезеровка");
            if (btnTabProbe == null || btnTabWorkspace == null)
                throw new InvalidOperationException("MainForm must have 2 top tabs: '1. 3D-Щуп' and '2. КИМ • Проект • Фрезеровка'");

            // Verify there is no 3rd top tab in the same tab strip parent
            Control tabStrip = btnTabProbe.Parent;
            if (tabStrip == null || btnTabWorkspace.Parent != tabStrip)
                throw new InvalidOperationException("Top tab buttons must share the same tab strip parent");

            int topTabButtons = 0;
            for (int i = 0; i < tabStrip.Controls.Count; i++)
            {
                if (tabStrip.Controls[i] is Button) topTabButtons++;
            }
            if (topTabButtons != 2)
                throw new InvalidOperationException("Expected exactly 2 top tab buttons, found " + topTabButtons);

            // SwitchTab(0), SwitchTab(1), SwitchTab(2)
            main.SwitchTab(0);
            Application.DoEvents();
            if (main.ActiveTabIndex != 0)
                throw new InvalidOperationException("SwitchTab(0) failed");

            main.SwitchTab(1);
            Application.DoEvents();
            if (main.ActiveTabIndex != 1 || main.WorkspaceForm != ws)
                throw new InvalidOperationException("SwitchTab(1) failed");

            ws.SwitchSubMode(false);
            Application.DoEvents();
            if (ws.IsCamMode || !scan.HostedMode)
                throw new InvalidOperationException("SwitchSubMode(false) failed to activate hosted CMM view");

            ws.SwitchSubMode(true);
            Application.DoEvents();
            if (!ws.IsCamMode || !mill.HostedMode)
                throw new InvalidOperationException("SwitchSubMode(true) failed to activate hosted CAM view");

            // Backward-compatible SwitchTab(2) -> Tab 1 + CAM sub-mode
            ws.SwitchSubMode(false);
            Application.DoEvents();
            main.SwitchTab(2);
            Application.DoEvents();
            if (main.ActiveTabIndex != 1 || !ws.IsCamMode)
                throw new InvalidOperationException("SwitchTab(2) must route to Tab 1 CAM sub-view");

            // Mini mode enter & exit
            Button btnMini = FindButtonByText(allBtns, "Мини");
            if (btnMini == null)
                throw new InvalidOperationException("Mini toggle button ('Мини') not found");

            btnMini.PerformClick();
            Application.DoEvents();
            if (main.ActiveTabIndex != 0 || btnTabWorkspace.Visible || btnMini.Text != "Полн." || main.Width > 450)
                throw new InvalidOperationException("Entering Mini mode failed to switch to tab 0 / hide workspace tab / shrink window");

            btnMini.PerformClick();
            Application.DoEvents();
            if (!btnTabWorkspace.Visible || btnMini.Text != "Мини" || main.ActiveTabIndex != 1 || main.Width < 960)
                throw new InvalidOperationException("Exiting Mini mode failed to restore workspace tab, tab index, and full window");
        }

        // =========================================================================
        // 2. UI Overlap & Clipping Audit
        // =========================================================================
        private static void TestLayoutAuditAtBothSizes(MainForm main, UnifiedWorkspaceForm ws, ScanForm scan, MillForm mill)
        {
            Size[] sizes = new Size[] { new Size(980, 600), new Size(1240, 750) };
            ComboBox cbOp = FindMillOpCombo(mill);
            ComboBox cbChGeom = FindChamferGeomCombo(mill);
            if (cbOp == null)
                throw new InvalidOperationException("MillForm operation ComboBox not found");

            int prevOp = cbOp.SelectedIndex;
            int prevGeom = (cbChGeom != null) ? cbChGeom.SelectedIndex : 0;

            try
            {
                for (int si = 0; si < sizes.Length; si++)
                {
                    Size sz = sizes[si];
                    main.Size = sz;
                    Application.DoEvents();
                    string szTag = sz.Width + "x" + sz.Height;

                    // Tab 0: 3D-Щуп
                    main.SwitchTab(0);
                    Application.DoEvents();
                    AuditControlTree(main, "Tab0@" + szTag);

                    // Tab 1: КИМ / Обмер
                    main.SwitchTab(1);
                    ws.SwitchSubMode(false);
                    Application.DoEvents();
                    AuditControlTree(main, "Tab1_CMM@" + szTag);
                    AuditScanBottomBar(scan, "Tab1_CMM@" + szTag);

                    // Tab 1: Проект и Фрезеровка (all 8 ops x Adv collapsed/expanded)
                    ws.SwitchSubMode(true);
                    Application.DoEvents();

                    for (int adv = 0; adv < 2; adv++)
                    {
                        mill.AdvancedExpanded = (adv == 1);
                        Application.DoEvents();
                        string advTag = (adv == 1) ? "AdvOpen" : "AdvClosed";

                        for (int op = 0; op < cbOp.Items.Count; op++)
                        {
                            cbOp.SelectedIndex = op;
                            Application.DoEvents();
                            AuditControlTree(main, "Tab1_CAM_Op" + op + "_" + advTag + "@" + szTag);

                            if (op == 0 && cbChGeom != null)
                            {
                                int[] geomCheck = new int[] { 0, 4, 5, 6 };
                                for (int gi = 0; gi < geomCheck.Length; gi++)
                                {
                                    if (geomCheck[gi] < cbChGeom.Items.Count)
                                    {
                                        cbChGeom.SelectedIndex = geomCheck[gi];
                                        Application.DoEvents();
                                        AuditControlTree(main, "Tab1_CAM_ChamferG" + geomCheck[gi] + "_" + advTag + "@" + szTag);
                                    }
                                }
                                cbChGeom.SelectedIndex = 0;
                            }
                        }
                    }
                }
            }
            finally
            {
                if (cbChGeom != null && prevGeom >= 0 && prevGeom < cbChGeom.Items.Count)
                    cbChGeom.SelectedIndex = prevGeom;
                if (prevOp >= 0 && prevOp < cbOp.Items.Count)
                    cbOp.SelectedIndex = prevOp;
                Application.DoEvents();
            }
        }

        private static void AuditScanBottomBar(ScanForm scan, string ctx)
        {
            List<FlowLayoutPanel> flows = new List<FlowLayoutPanel>();
            CollectControlsOfType<FlowLayoutPanel>(scan, flows);
            for (int i = 0; i < flows.Count; i++)
            {
                FlowLayoutPanel flp = flows[i];
                if (!flp.Visible || flp.Dock != DockStyle.Bottom) continue;
                for (int k = 0; k < flp.Controls.Count; k++)
                {
                    Control c = flp.Controls[k];
                    if (!c.Visible) continue;
                    if (c.Right > flp.ClientSize.Width + 1 || c.Bottom > flp.ClientSize.Height + 1)
                    {
                        throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                            "[{0}] ScanForm bottom button '{1}' clipped: bounds={2}, hostClient={3}",
                            ctx, c.Text, c.Bounds, flp.ClientSize));
                    }
                }
            }
        }

        private static void AuditControlTree(Control root, string ctx)
        {
            if (root == null || !root.Visible) return;

            // Do not descend into atomic/native controls whose internal children are OS scrollbars/headers
            if (root is ComboBox || root is ListView || root is CheckedListBox || root is DataGridView || root is TextBox || root is PictureBox)
                return;

            if (root is SplitContainer)
            {
                SplitContainer sc = (SplitContainer)root;
                if (!sc.Panel1Collapsed && sc.Panel1.Visible)
                    AuditControlTree(sc.Panel1, ctx);
                if (!sc.Panel2Collapsed && sc.Panel2.Visible)
                    AuditControlTree(sc.Panel2, ctx);
                return;
            }

            List<Control> visibleChildren = new List<Control>();
            for (int i = 0; i < root.Controls.Count; i++)
            {
                Control c = root.Controls[i];
                if (!c.Visible || c.Width <= 0 || c.Height <= 0) continue;
                visibleChildren.Add(c);
            }

            // 1. Sibling overlap check
            for (int i = 0; i < visibleChildren.Count; i++)
            {
                Control a = visibleChildren[i];
                for (int j = i + 1; j < visibleChildren.Count; j++)
                {
                    Control b = visibleChildren[j];
                    Rectangle inter = Rectangle.Intersect(a.Bounds, b.Bounds);
                    if (!inter.IsEmpty && inter.Width > 0 && inter.Height > 0)
                    {
                        throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                            "[{0}] Sibling overlap in {1}: '{2}' ({3}) vs '{4}' ({5}), overlap={6}",
                            ctx, DescribeCtrl(root), DescribeCtrl(a), a.Bounds, DescribeCtrl(b), b.Bounds, inter));
                    }
                }
            }

            // 2. Child clipping check against container bounds
            ScrollableControl scrollable = root as ScrollableControl;
            bool autoScroll = (scrollable != null && scrollable.AutoScroll);
            Rectangle cr = root.ClientRectangle;
            int minTop = (root is GroupBox) ? 10 : -1;

            for (int i = 0; i < visibleChildren.Count; i++)
            {
                Control c = visibleChildren[i];
                if (c.Dock == DockStyle.Fill) continue;

                // Horizontal clipping is never allowed (even in vertical AutoScroll containers)
                if (c.Left < -1 || c.Right > cr.Width + 2)
                {
                    throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                        "[{0}] Horizontal clip in {1} (clientW={2}): '{3}' bounds={4}",
                        ctx, DescribeCtrl(root), cr.Width, DescribeCtrl(c), c.Bounds));
                }

                // Vertical clipping check for non-AutoScroll containers
                if (!autoScroll)
                {
                    if (c.Top < minTop || c.Bottom > cr.Height + 2)
                    {
                        throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                            "[{0}] Vertical clip in {1} (clientH={2}): '{3}' bounds={4}",
                            ctx, DescribeCtrl(root), cr.Height, DescribeCtrl(c), c.Bounds));
                    }
                }
            }

            // 3. Recurse
            for (int i = 0; i < visibleChildren.Count; i++)
                AuditControlTree(visibleChildren[i], ctx);
        }

        private static string DescribeCtrl(Control c)
        {
            if (c == null) return "<null>";
            string t = string.IsNullOrEmpty(c.Text) ? "" : c.Text.Replace("\r", "").Replace("\n", " ");
            if (t.Length > 24) t = t.Substring(0, 24);
            return c.GetType().Name + (t.Length > 0 ? "['" + t + "']" : "");
        }

        // =========================================================================
        // 3. KMM -> Project Transfer & Preservation
        // =========================================================================
        private static void TestKmmToProjectTransferAndPreservation(MainForm main, UnifiedWorkspaceForm ws)
        {
            PartProject proj = new PartProject();
            proj.Workpiece.WidthX = 120.0;
            proj.Workpiece.LengthY = 75.0;
            proj.Workpiece.ZTop = 0.0;

            // 3a. Kind == 2 (Plane Z): updates ONLY ZTop without zeroing WidthX/LengthY
            MeasuredFeature fPlane = new MeasuredFeature(101, "Плоскость Z", 2, false);
            fPlane.Valid = true;
            fPlane.ZTop = -1.25;
            fPlane.WidthX = 0.0;
            fPlane.WidthY = 0.0;
            proj.TransferFeatureToWorkpiece(fPlane);
            if (Math.Abs(proj.Workpiece.ZTop - (-1.25)) > 1e-6 ||
                Math.Abs(proj.Workpiece.WidthX - 120.0) > 1e-6 ||
                Math.Abs(proj.Workpiece.LengthY - 75.0) > 1e-6)
            {
                throw new InvalidOperationException("Kind==2 transfer corrupted WidthX/LengthY or failed to update ZTop");
            }

            // 3b. Kind == 1 (80x50, center (40,25), ZTop=0, AngleDeg=10) with OriginMode==0 and OriginMode==1
            double cx = 40.0, cy = 25.0, wx = 80.0, wy = 50.0, ang = 10.0;
            double rad = ang * Math.PI / 180.0;
            double cA = Math.Cos(rad), sA = Math.Sin(rad);
            MeasuredFeature fRect = new MeasuredFeature(102, "Заготовка", 1, false);
            fRect.Valid = true;
            fRect.WidthX = wx;
            fRect.WidthY = wy;
            fRect.CenterX = cx;
            fRect.CenterY = cy;
            fRect.ZTop = 0.0;
            fRect.AngleDeg = ang;

            // Corners[0]=BL, [1]=BR, [2]=TR, [3]=TL rotated by +10 deg around (40,25)
            double[,] localCrn = new double[,] { { -40, -25 }, { 40, -25 }, { 40, 25 }, { -40, 25 } };
            for (int i = 0; i < 4; i++)
            {
                double rx, ry;
                CamProjectGenerator.RotateXY(cx + localCrn[i, 0], cy + localCrn[i, 1], cx, cy, cA, sA, true, out rx, out ry);
                fRect.Corners.Add(new PointF((float)rx, (float)ry));
            }

            proj.Workpiece.OriginMode = 0;
            proj.TransferFeatureToWorkpiece(fRect);
            if (proj.Workpiece.Shape != 0 ||
                Math.Abs(proj.Workpiece.WidthX - 80.0) > 1e-4 ||
                Math.Abs(proj.Workpiece.LengthY - 50.0) > 1e-4 ||
                Math.Abs(proj.Workpiece.BaseX - 40.0) > 1e-4 ||
                Math.Abs(proj.Workpiece.BaseY - 25.0) > 1e-4 ||
                Math.Abs(proj.Workpiece.AngleDeg - 10.0) > 1e-4 ||
                !proj.Workpiece.ApplyRotation)
            {
                throw new InvalidOperationException("Kind==1 transfer (OriginMode=0) failed");
            }

            proj.Workpiece.OriginMode = 1;
            proj.TransferFeatureToWorkpiece(fRect);
            if (Math.Abs(proj.Workpiece.BaseX - fRect.Corners[0].X) > 1e-3 ||
                Math.Abs(proj.Workpiece.BaseY - fRect.Corners[0].Y) > 1e-3 ||
                !proj.Workpiece.ApplyRotation)
            {
                throw new InvalidOperationException("Kind==1 transfer (OriginMode=1 Corners[0]) failed");
            }

            // 3c. Kind == 0 (Ø16 hole) transferred into rotated Workpiece: inverse -AngleDeg then forward +AngleDeg
            proj.Workpiece.OriginMode = 0;
            proj.TransferFeatureToWorkpiece(fRect);
            double localHx = 15.0, localHy = -8.0;
            double hx, hy;
            CamProjectGenerator.RotateXY(proj.Workpiece.BaseX + localHx, proj.Workpiece.BaseY + localHy,
                proj.Workpiece.BaseX, proj.Workpiece.BaseY, cA, sA, true, out hx, out hy);

            MeasuredFeature fHole = new MeasuredFeature(103, "Отв.16", 0, true);
            fHole.Valid = true;
            fHole.Diameter = 16.0;
            fHole.CenterX = hx;
            fHole.CenterY = hy;
            fHole.ZTop = 0.0;

            CamOperation holeOp = proj.AddOrUpdateOperationFromKmm(fHole, null);
            if (holeOp == null || holeOp.Kind != CamOpKind.HoleSingle || Math.Abs(holeOp.HoleD - 16.0) > 1e-4)
                throw new InvalidOperationException("Kind==0 transfer did not create HoleSingle Ø16");
            if (Math.Abs(holeOp.OffsetX - localHx) > 1e-3 || Math.Abs(holeOp.OffsetY - localHy) > 1e-3)
                throw new InvalidOperationException("Kind==0 transfer did not apply inverse -AngleDeg rotation to OffsetX/Y");

            holeOp.EntryZ = 0;
            holeOp.UseG02G03 = true;
            holeOp.ToolD = 6.0;
            holeOp.Depth = 3.0;
            holeOp.PitchZ = 1.5;
            CamGenResult holeRes = CamProjectGenerator.GenerateSingle(proj.Workpiece, holeOp, null, null);
            if (holeRes.HasError || holeRes.ArcMismatchCount != 0)
                throw new InvalidOperationException("Rotated KMM hole generation failed");

            // Recover machined circle center from PreviewSegs (Kind == 1 cut segments at final Z)
            double minCutX = double.MaxValue, maxCutX = double.MinValue;
            double minCutY = double.MaxValue, maxCutY = double.MinValue;
            for (int i = 0; i < holeRes.PreviewSegs.Count; i++)
            {
                ToolpathSeg s = holeRes.PreviewSegs[i];
                if (s.Kind != 1) continue;
                if (s.X1 < minCutX) minCutX = s.X1; if (s.X1 > maxCutX) maxCutX = s.X1;
                if (s.X2 < minCutX) minCutX = s.X2; if (s.X2 > maxCutX) maxCutX = s.X2;
                if (s.Y1 < minCutY) minCutY = s.Y1; if (s.Y1 > maxCutY) maxCutY = s.Y1;
                if (s.Y2 < minCutY) minCutY = s.Y2; if (s.Y2 > maxCutY) maxCutY = s.Y2;
            }
            double recX = 0.5 * (minCutX + maxCutX);
            double recY = 0.5 * (minCutY + maxCutY);
            if (Math.Abs(recX - hx) > 0.05 || Math.Abs(recY - hy) > 0.05)
            {
                throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                    "Forward +AngleDeg G-code failed to recover original hole center ({0:0.000},{1:0.000}), got ({2:0.000},{3:0.000})",
                    hx, hy, recX, recY));
            }

            // 3d. OpenMillFormWithFeature preserves existing operations in ws.Project.Operations
            ws.Project.Operations.Clear();
            ws.Project.AddOperation(CamOperation.CreateDefault(CamOpKind.FaceMill));
            ws.Project.AddOperation(CamOperation.CreateDefault(CamOpKind.RectPocket));
            ws.RefreshOpsList(0);

            List<MeasuredFeature> feats = new List<MeasuredFeature>();
            MeasuredFeature fPreserve = new MeasuredFeature(501, "КИМ Отв.14", 0, true);
            fPreserve.Valid = true;
            fPreserve.Diameter = 14.0;
            fPreserve.CenterX = 12.0;
            fPreserve.CenterY = -6.0;
            fPreserve.ZTop = 0.0;
            feats.Add(fPreserve);
            main.UpdateLastScanData(new List<ScanPoint>(), feats);

            main.OpenMillFormWithFeature(501);
            Application.DoEvents();
            if (ws.Project.Operations.Count != 3 ||
                ws.Project.Operations[0].Kind != CamOpKind.FaceMill ||
                ws.Project.Operations[1].Kind != CamOpKind.RectPocket ||
                ws.Project.Operations[2].SourceFeatureId != 501)
            {
                throw new InvalidOperationException("OpenMillFormWithFeature wiped or corrupted existing project operations");
            }
        }

        // =========================================================================
        // 4. All R2 Operations + DXF + Multi-Op Combined .nc Verification
        // =========================================================================
        private static void TestAllR2OpsDxfAndVerifier()
        {
            // 4a. DXF Importer Tests ($INSUNITS=1 inch, LINE, ARC, CIRCLE, LWPOLYLINE with bulge, binary rejection)
            DxfImportResult binRes = DxfImporter.ParseText("AutoCAD Binary DXF\r\n\0\0");
            if (binRes.Success || string.IsNullOrEmpty(binRes.ErrorMessage))
                throw new InvalidOperationException("Binary DXF must be rejected with clear error message");

            string inchDxf = BuildTestInchDxf();
            DxfImportResult dxfRes = DxfImporter.ParseText(inchDxf, false);
            if (!dxfRes.Success || dxfRes.InsUnits != 1 || Math.Abs(dxfRes.UnitScale - 25.4) > 1e-6)
                throw new InvalidOperationException("DXF $INSUNITS=1 inch conversion failed: " + dxfRes.ErrorMessage);
            if (dxfRes.Contours.Count < 3)
                throw new InvalidOperationException("Expected >= 3 contours from DXF (chained LINE+ARC, CIRCLE, LWPOLYLINE), got " + dxfRes.Contours.Count);

            bool foundBulge = false;
            bool foundCircleSize = false;
            for (int c = 0; c < dxfRes.Contours.Count; c++)
            {
                ContourPath cp = dxfRes.Contours[c];
                for (int v = 0; v < cp.Vertices.Count; v++)
                {
                    if (Math.Abs(cp.Vertices[v].Bulge) > 1e-4) foundBulge = true;
                }
                if (cp.Vertices.Count == 2 && Math.Abs(Math.Abs(cp.Vertices[0].X - cp.Vertices[1].X) - 25.4) < 0.05)
                    foundCircleSize = true;
            }
            if (!foundBulge || !foundCircleSize)
                throw new InvalidOperationException("DXF entities (ARC/LWPOLYLINE bulge or 1-inch CIRCLE=25.4mm) not parsed accurately");

            // 4b. Contour bulge winding reversal + open PassZ multi-pass check
            ContourPath bulgePath = new ContourPath();
            bulgePath.Closed = true;
            bulgePath.Vertices.Add(new ContourVertex(-10.0, -5.0, 0.0));
            bulgePath.Vertices.Add(new ContourVertex(10.0, -5.0, 1.0)); // +180 deg semicircle on right
            bulgePath.Vertices.Add(new ContourVertex(10.0, 5.0, 0.0));
            bulgePath.Vertices.Add(new ContourVertex(-10.0, 5.0, 1.0)); // +180 deg semicircle on left
            double areaBefore = bulgePath.ComputeSignedArea2();
            ContourPath revPath = bulgePath.Clone();
            revPath.ReverseInPlaceKeepStart();
            double areaAfter = revPath.ComputeSignedArea2();
            if (Math.Abs(areaBefore + areaAfter) > 1e-3 || areaBefore * areaAfter >= 0.0)
                throw new InvalidOperationException("Contour ReverseInPlaceKeepStart failed to negate signed area while preserving bulge geometry");

            CamOperation openContour = CamOperation.CreateDefault(CamOpKind.Contour);
            openContour.CutSide = 2; // on-line
            openContour.Depth = 4.5;
            openContour.PassZ = 1.5;
            openContour.Contour = new ContourPath();
            openContour.Contour.Closed = false;
            openContour.Contour.Vertices.Add(new ContourVertex(0.0, 0.0, 0.0));
            openContour.Contour.Vertices.Add(new ContourVertex(20.0, 0.0, 0.0));
            openContour.Contour.Vertices.Add(new ContourVertex(20.0, 15.0, 0.5));
            openContour.Contour.Vertices.Add(new ContourVertex(30.0, 15.0, 0.0));
            openContour.UseG02G03 = true;
            CamGenResult openRes = CamProjectGenerator.GenerateSingle(new WorkpieceSpec(), openContour, null, null);
            string openErr = "";
            if (openRes.HasError || openRes.ArcMismatchCount != 0 || !CamProjectGenerator.VerifyGCodeText(openRes.GCode, out openErr))
                throw new InvalidOperationException("Open contour multi-pass PassZ verification failed: " + openErr);
            if (!openRes.GCode.Contains("Z-1.5") || !openRes.GCode.Contains("Z-3") || !openRes.GCode.Contains("Z-4.5"))
                throw new InvalidOperationException("Open contour did not emit all 3 PassZ layers (-1.5, -3, -4.5)");

            // 4c. Negative Slot validation checks
            CamOperation badSlot1 = CamOperation.CreateDefault(CamOpKind.Slot);
            badSlot1.SlotLength = 8.0; badSlot1.SlotWidth = 10.0; badSlot1.ToolD = 6.0;
            CamGenResult badSlot1Res = CamProjectGenerator.GenerateSingle(new WorkpieceSpec(), badSlot1, null, null);
            if (!badSlot1Res.GCode.Contains("' ERROR:"))
                throw new InvalidOperationException("SlotLength < SlotWidth must emit ' ERROR:");

            CamOperation badSlot2 = CamOperation.CreateDefault(CamOpKind.Slot);
            badSlot2.SlotLength = 25.0; badSlot2.SlotWidth = 5.0; badSlot2.ToolD = 6.0;
            CamGenResult badSlot2Res = CamProjectGenerator.GenerateSingle(new WorkpieceSpec(), badSlot2, null, null);
            if (!badSlot2Res.GCode.Contains("' ERROR:"))
                throw new InvalidOperationException("SlotWidth + 0.05 < ToolD must emit ' ERROR:");

            // 4d. Multi-Op Project containing ALL R2 Operations + DXF Contour + Tool-Change M00 check
            PartProject proj = new PartProject();
            proj.Workpiece.WidthX = 140.0;
            proj.Workpiece.LengthY = 100.0;
            proj.Workpiece.Thickness = 20.0;

            // 1. FaceMill (D=20, FaceMill)
            CamOperation opFace = CamOperation.CreateDefault(CamOpKind.FaceMill);
            opFace.WidthX = 140.0; opFace.WidthY = 100.0; opFace.ToolD = 20.0;
            opFace.Depth = 1.0; opFace.PassZ = 0.5; opFace.OverX = 12.0; opFace.OverY = 12.0;
            proj.AddOperation(opFace);

            // 2. HoleSingle (Helical Ø16, EndMill D=6) -> triggers tool change FaceMill D20 -> EndMill D6
            CamOperation opHole1 = CamOperation.CreateDefault(CamOpKind.HoleSingle);
            opHole1.HoleMode = 0; opHole1.HoleD = 16.0; opHole1.ToolD = 6.0;
            opHole1.Depth = 6.0; opHole1.PitchZ = 1.5; opHole1.UseG02G03 = true;
            opHole1.OffsetX = -30.0; opHole1.OffsetY = 20.0;
            proj.AddOperation(opHole1);

            // 3. HoleGrid (3x2, stepX=15, stepY=12, Peck, Drill D=6) -> same D=6, DIFFERENT ToolCategory -> triggers M00!
            CamOperation opGrid = CamOperation.CreateDefault(CamOpKind.HoleGrid);
            opGrid.HoleMode = 1; opGrid.CountX = 3; opGrid.CountY = 2;
            opGrid.StepX = 15.0; opGrid.StepY = 12.0;
            opGrid.HoleD = 6.0; opGrid.ToolD = 6.0; opGrid.Depth = 8.0; opGrid.PeckZ = 3.0;
            opGrid.OffsetX = 10.0; opGrid.OffsetY = -20.0;
            proj.AddOperation(opGrid);

            // 4. HoleCircle (6x on D=36, G02/G03, EndMill D=6) -> Drill D6 -> EndMill D6 triggers M00!
            CamOperation opCirc = CamOperation.CreateDefault(CamOpKind.HoleCircle);
            opCirc.HoleMode = 0; opCirc.CircleCount = 6; opCirc.CircleDiameter = 36.0;
            opCirc.HoleD = 10.0; opCirc.ToolD = 6.0; opCirc.Depth = 5.0; opCirc.PitchZ = 1.5;
            opCirc.UseG02G03 = true;
            proj.AddOperation(opCirc);

            // 5. Slot (centerline ramp, EndMill D=6)
            CamOperation opSlotCenter = CamOperation.CreateDefault(CamOpKind.Slot);
            opSlotCenter.SlotLength = 24.0; opSlotCenter.SlotWidth = 6.0; opSlotCenter.ToolD = 6.0;
            opSlotCenter.SlotAngleDeg = 0.0; opSlotCenter.EntryZ = 1; opSlotCenter.Depth = 3.0; opSlotCenter.PassZ = 1.5;
            opSlotCenter.OffsetX = -30.0; opSlotCenter.OffsetY = -25.0;
            proj.AddOperation(opSlotCenter);

            // 6. Slot (wide stadium L=25, W=10, Angle=30, G02/G03, EndMill D=6)
            CamOperation opSlotWide = CamOperation.CreateDefault(CamOpKind.Slot);
            opSlotWide.SlotLength = 25.0; opSlotWide.SlotWidth = 10.0; opSlotWide.ToolD = 6.0;
            opSlotWide.SlotAngleDeg = 30.0; opSlotWide.EntryZ = 1; opSlotWide.UseG02G03 = true;
            opSlotWide.Depth = 3.0; opSlotWide.PassZ = 1.5; opSlotWide.SlotFinishWall = true;
            opSlotWide.OffsetX = 35.0; opSlotWide.OffsetY = 20.0;
            proj.AddOperation(opSlotWide);

            // 7. RectPocket (30x20, depth 4, EndMill D=6)
            CamOperation opPocket = CamOperation.CreateDefault(CamOpKind.RectPocket);
            opPocket.WidthX = 30.0; opPocket.WidthY = 20.0; opPocket.Depth = 4.0; opPocket.PassZ = 2.0;
            opPocket.ToolD = 6.0; opPocket.UseG02G03 = true;
            proj.AddOperation(opPocket);

            // 8. Chamfer45 (C=1.0, ChamferMill90 D=6) -> SAME D=6 as RectPocket EndMill, DIFFERENT ToolCategory -> MUST emit M00!
            CamOperation opChamfer = CamOperation.CreateDefault(CamOpKind.Chamfer45);
            opChamfer.ToolD = 6.0; opChamfer.ChamferSize = 1.0;
            opChamfer.ChamferGeom = 1; opChamfer.WidthX = 30.0; opChamfer.WidthY = 20.0;
            opChamfer.UseG02G03 = true;
            proj.AddOperation(opChamfer);

            // 9. Contour (manual with Bulge != 0, EndMill D=6) -> Chamfer90 D6 -> EndMill D6 triggers M00!
            CamOperation opManualContour = CamOperation.CreateDefault(CamOpKind.Contour);
            opManualContour.ToolD = 6.0; opManualContour.CutSide = 2; opManualContour.Depth = 2.0; opManualContour.PassZ = 1.0;
            opManualContour.UseG02G03 = true; opManualContour.EntryZ = 1;
            opManualContour.Contour = bulgePath.Clone();
            proj.AddOperation(opManualContour);

            // 10. Contour imported from DXF
            CamOperation opDxfContour = CamOperation.CreateDefault(CamOpKind.Contour);
            opDxfContour.ToolD = 6.0; opDxfContour.CutSide = 0; opDxfContour.Depth = 2.0; opDxfContour.PassZ = 2.0;
            opDxfContour.UseG02G03 = true;
            opDxfContour.Contour = dxfRes.Contours[0].Clone();
            proj.AddOperation(opDxfContour);

            CamGenResult multiRes = CamProjectGenerator.Generate(proj, null, null);
            string verifyErr;
            if (multiRes.HasError)
                throw new InvalidOperationException("Multi-op combined project produced error: " + multiRes.ErrorSummary);
            if (multiRes.ArcMismatchCount != 0)
                throw new InvalidOperationException("Multi-op combined project ArcMismatchCount=" + multiRes.ArcMismatchCount + ": " + multiRes.LastArcMismatch);
            if (!CamProjectGenerator.VerifyGCodeText(multiRes.GCode, out verifyErr))
                throw new InvalidOperationException("Multi-op VerifyGCodeText failed: " + verifyErr);

            // Check tool changes: Face->Hole1, Hole1->Grid(Drill), Grid->Circle(EndMill), Pocket->Chamfer90(D6->D6!), Chamfer90->Contour(EndMill) => 5 tool changes
            if (multiRes.ToolChanges != 5)
                throw new InvalidOperationException("Expected 5 tool changes (including same-D category switches), got " + multiRes.ToolChanges);
            // PauseOnToolChange defaults to false in v6.2.0 (separate .nc per tool preferred for NcStudio)
            if (multiRes.GCode.Contains("M00"))
                throw new InvalidOperationException("Default multi-op G-code (PauseOnToolChange=false) must not emit M00");

            // Explicit PauseOnToolChange=true check: emits TOOL CHANGE comment + M00
            opChamfer.PauseOnToolChange = true;
            CamGenResult pauseRes = CamProjectGenerator.Generate(proj, null, null);
            if (!pauseRes.GCode.Contains("' TOOL CHANGE: CHAMFER 90 D=6mm") || !pauseRes.GCode.Contains("M00"))
                throw new InvalidOperationException("Same-diameter category switch (EndMill D6 -> Chamfer90 D6) with PauseOnToolChange=true did not emit M00 tool change");
            opChamfer.PauseOnToolChange = false;

            // 4e. Negative tests on VerifyGCodeText
            string negErr;
            if (CamProjectGenerator.VerifyGCodeText("G90 G17\r\n' ERROR: bad\r\nM30\r\n", out negErr))
                throw new InvalidOperationException("VerifyGCodeText must reject ' ERROR:");
            if (CamProjectGenerator.VerifyGCodeText("G90 G17\r\n(comment)\r\nM30\r\n", out negErr))
                throw new InvalidOperationException("VerifyGCodeText must reject parentheses '(' / ')'");
            if (CamProjectGenerator.VerifyGCodeText("%\r\nG90 G17\r\nM30\r\n", out negErr))
                throw new InvalidOperationException("VerifyGCodeText must reject '%'");
            if (CamProjectGenerator.VerifyGCodeText("G90 G17 G40\r\nM30\r\n", out negErr))
                throw new InvalidOperationException("VerifyGCodeText must reject banned code G40");
            if (CamProjectGenerator.VerifyGCodeText("G90 G17\r\nG00 X10 Y0\r\nG02 X10 Y0 I0 J0 F300\r\nM30\r\n", out negErr))
                throw new InvalidOperationException("VerifyGCodeText must reject zero-radius G02 I0 J0");
        }

        // =========================================================================
        // 4f. Gate 2 Regression Tests
        // =========================================================================
        private static void TestGate2Regressions(MainForm main, UnifiedWorkspaceForm ws, MillForm mill)
        {
            // R1: Multi-pass closed bulge contour stock clearance (EntryZ=1 & EntryZ=2, LeadType=0)
            ContourPath closedBulge = new ContourPath();
            closedBulge.Closed = true;
            closedBulge.Vertices.Add(new ContourVertex(-12.0, -6.0, 0.0));
            closedBulge.Vertices.Add(new ContourVertex(12.0, -6.0, 1.0));
            closedBulge.Vertices.Add(new ContourVertex(12.0, 6.0, 0.0));
            closedBulge.Vertices.Add(new ContourVertex(-12.0, 6.0, 1.0));

            for (int ez = 1; ez <= 2; ez++)
            {
                WorkpieceSpec wpBulge = new WorkpieceSpec();
                wpBulge.ZTop = 0.0;
                CamOperation opBulge = CamOperation.CreateDefault(CamOpKind.Contour);
                opBulge.CutSide = 2;
                opBulge.Depth = 4.0;
                opBulge.PassZ = 2.0;
                opBulge.EntryZ = ez;
                opBulge.LeadType = 0;
                opBulge.UseG02G03 = true;
                opBulge.ApproachZ = 2.0;
                opBulge.SafeZ = 15.0;
                opBulge.Contour = closedBulge.Clone();

                CamGenResult resBulge = CamProjectGenerator.GenerateSingle(wpBulge, opBulge, null, null);
                string errB = "";
                if (resBulge.HasError || resBulge.ArcMismatchCount != 0 || !CamProjectGenerator.VerifyGCodeText(resBulge.GCode, out errB))
                    throw new InvalidOperationException("Multi-pass bulge contour failed (EntryZ=" + ez + "): " + errB);

                string[] gLines = resBulge.GCode.Replace("\r\n", "\n").Split('\n');
                int rapidZCount = 0;
                for (int li = 0; li < gLines.Length; li++)
                {
                    string ln = gLines[li].Trim().ToUpperInvariant();
                    if (!ln.StartsWith("G00 ") && !ln.StartsWith("G0 ")) continue;
                    int zIdx = ln.IndexOf('Z');
                    if (zIdx < 0) continue;
                    int endIdx = zIdx + 1;
                    while (endIdx < ln.Length && (char.IsDigit(ln[endIdx]) || ln[endIdx] == '.' || ln[endIdx] == '-' || ln[endIdx] == '+'))
                        endIdx++;
                    double zVal;
                    if (double.TryParse(ln.Substring(zIdx + 1, endIdx - zIdx - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out zVal))
                    {
                        rapidZCount++;
                        if (zVal < wpBulge.ZTop + 0.05)
                            throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                                "Multi-pass bulge contour rapid plunge into stock (EntryZ={0}, line {1}): Z={2:0.###}", ez, li + 1, zVal));
                    }
                }
                if (rapidZCount < 3)
                    throw new InvalidOperationException("Expected multiple G00 Z moves for multi-pass bulge contour");
            }

            // R2: Rotated Kind == 1 (24x18 rotated 33 deg around (55, -30)) in Chamfer45 geom == 6
            double rCx = 55.0, rCy = -30.0, rAng = 33.0;
            double rRad = rAng * Math.PI / 180.0;
            double rc = Math.Cos(rRad), rs = Math.Sin(rRad);
            MeasuredFeature rotRect = new MeasuredFeature(777, "RotRect", 1, false);
            rotRect.Valid = true;
            rotRect.CenterX = rCx;
            rotRect.CenterY = rCy;
            rotRect.WidthX = 24.0;
            rotRect.WidthY = 18.0;
            rotRect.AngleDeg = rAng;
            rotRect.ZTop = 0.0;

            double[,] rectLocal = new double[,] { { -12.0, -9.0 }, { 12.0, -9.0 }, { 12.0, 9.0 }, { -12.0, 9.0 } };
            double rMinX = double.MaxValue, rMaxX = double.MinValue, rMinY = double.MaxValue, rMaxY = double.MinValue;
            for (int ci = 0; ci < 4; ci++)
            {
                double gx, gy;
                CamProjectGenerator.RotateXY(rCx + rectLocal[ci, 0], rCy + rectLocal[ci, 1], rCx, rCy, rc, rs, true, out gx, out gy);
                rotRect.Corners.Add(new PointF((float)gx, (float)gy));
                if (gx < rMinX) rMinX = gx; if (gx > rMaxX) rMaxX = gx;
                if (gy < rMinY) rMinY = gy; if (gy > rMaxY) rMaxY = gy;
            }
            rotRect.MinX = rMinX; rotRect.MaxX = rMaxX; rotRect.MinY = rMinY; rotRect.MaxY = rMaxY;

            WorkpieceSpec wpRot = new WorkpieceSpec();
            wpRot.BaseX = rCx; wpRot.BaseY = rCy; wpRot.AngleDeg = rAng; wpRot.ApplyRotation = true;
            CamOperation opGeom6 = CamOperation.CreateDefault(CamOpKind.Chamfer45);
            opGeom6.ChamferGeom = 6;
            opGeom6.SelectedCmmFeatureIds.Add(777);
            opGeom6.ToolD = 6.0;
            opGeom6.ChamferSize = 1.0;

            List<MeasuredFeature> geom6Feats = new List<MeasuredFeature>();
            geom6Feats.Add(rotRect);
            CamGenResult geom6Res = CamProjectGenerator.GenerateSingle(wpRot, opGeom6, geom6Feats, null);
            string geom6Err = "";
            if (geom6Res.HasError || geom6Res.ArcMismatchCount != 0 || !CamProjectGenerator.VerifyGCodeText(geom6Res.GCode, out geom6Err))
                throw new InvalidOperationException("Rotated Chamfer45 geom==6 failed: " + geom6Err);

            double pMinX = double.MaxValue, pMaxX = double.MinValue, pMinY = double.MaxValue, pMaxY = double.MinValue;
            for (int i = 0; i < geom6Res.LocalPreviewSegs.Count; i++)
            {
                ToolpathSeg s = geom6Res.LocalPreviewSegs[i];
                if (s.Kind != 2) continue;
                if (s.X1 < pMinX) pMinX = s.X1; if (s.X1 > pMaxX) pMaxX = s.X1;
                if (s.X2 < pMinX) pMinX = s.X2; if (s.X2 > pMaxX) pMaxX = s.X2;
                if (s.Y1 < pMinY) pMinY = s.Y1; if (s.Y1 > pMaxY) pMaxY = s.Y1;
                if (s.Y2 < pMinY) pMinY = s.Y2; if (s.Y2 > pMaxY) pMaxY = s.Y2;
            }
            double spanX = pMaxX - pMinX;
            double spanY = pMaxY - pMinY;
            if (Math.Abs(spanX - 24.0) > 0.05 || Math.Abs(spanY - 18.0) > 0.05)
                throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                    "Chamfer45 geom==6 rotated Kind==1 local span expected 24.0x18.0, got {0:0.00}x{1:0.00}", spanX, spanY));

            // R3: DXF edge-case regressions
            // 3a. Stray blank line before 0\nLINE inside ENTITIES
            string blankLineDxf =
                "0\nSECTION\n2\nENTITIES\n\n" +
                "0\nLINE\n10\n0\n20\n0\n11\n10\n21\n0\n" +
                "0\nLINE\n10\n10\n20\n0\n11\n10\n21\n10\n" +
                "0\nENDSEC\n0\nEOF\n";
            DxfImportResult blankRes = DxfImporter.ParseText(blankLineDxf, false);
            if (!blankRes.Success || blankRes.Contours.Count != 1 || blankRes.Contours[0].Vertices.Count != 3)
                throw new InvalidOperationException("DXF with stray blank line before 0\\nLINE failed: " + blankRes.ErrorMessage);

            // 3b. Small-radius ~360 deg arc (r=0.3, a1=0, a2=359.985) -> closed circular contour
            string smallArcDxf =
                "0\nSECTION\n2\nENTITIES\n" +
                "0\nARC\n10\n5\n20\n5\n40\n0.3\n50\n0\n51\n359.985\n" +
                "0\nENDSEC\n0\nEOF\n";
            DxfImportResult smallArcRes = DxfImporter.ParseText(smallArcDxf, false);
            if (!smallArcRes.Success || smallArcRes.Contours.Count != 1 || !smallArcRes.Contours[0].Closed || smallArcRes.Contours[0].Vertices.Count != 2)
                throw new InvalidOperationException("Small-radius ~360 deg DXF ARC did not import as closed circular contour");
            if (Math.Abs(smallArcRes.Contours[0].Vertices[0].Bulge - 1.0) > 1e-4 || Math.Abs(smallArcRes.Width - 0.6) > 1e-3)
                throw new InvalidOperationException("Small-radius ~360 deg DXF ARC geometry mismatch");

            // 3c. 230=-1 extrusion mirroring + LWPOLYLINE tag 70 after vertices & 42 reset per 10 + reversed ARC chaining
            string edgeDxf =
                "0\nSECTION\n2\nENTITIES\n" +
                // CIRCLE mirrored by 230=-1: center (10,0) -> (-10,0), bulge = -1
                "0\nCIRCLE\n10\n10\n20\n0\n40\n2\n230\n-1\n" +
                // LWPOLYLINE: v0 has 42=0.5, v1 has NO 42 (must reset to 0!), tag 70=1 comes AFTER vertices
                "0\nLWPOLYLINE\n" +
                "10\n0\n20\n0\n42\n0.5\n" +
                "10\n10\n20\n0\n" +
                "10\n10\n20\n10\n" +
                "10\n0\n20\n10\n" +
                "70\n1\n" +
                // Reversed ARC chaining: LINE (0,0)->(10,0) + ARC from +90 deg (10,10) to -90 deg? Let's use a1=-90 (10,0) to a2=90 (10,10) reversed:
                // Actually: LINE (0,0)->(10,0), ARC centered (10,5) r=5 a1=-90->a2=90 starts at (10,0) ends at (10,10).
                // To force REVERSE during chaining, start LINE (0,0)->(10,10) and ARC (10,0)->(10,10) (a1=-90, a2=90, positive bulge +1.0 -> reversed must be -1.0!)
                "0\nLINE\n10\n0\n20\n0\n11\n10\n21\n10\n" +
                "0\nARC\n10\n10\n20\n5\n40\n5\n50\n-90\n51\n90\n" +
                "0\nENDSEC\n0\nEOF\n";
            DxfImportResult edgeRes = DxfImporter.ParseText(edgeDxf, false);
            if (!edgeRes.Success || edgeRes.Contours.Count != 3)
                throw new InvalidOperationException("DXF edge-case bundle failed: " + edgeRes.ErrorMessage);

            ContourPath mirroredCirc = edgeRes.Contours[0];
            if (Math.Abs(mirroredCirc.Vertices[0].X - (-8.0)) > 1e-4 || Math.Abs(mirroredCirc.Vertices[0].Bulge - (-1.0)) > 1e-4)
                throw new InvalidOperationException("DXF 230=-1 extrusion mirroring failed on CIRCLE");

            ContourPath lwLateFlag = edgeRes.Contours[1];
            if (!lwLateFlag.Closed || lwLateFlag.Vertices.Count != 4 ||
                Math.Abs(lwLateFlag.Vertices[0].Bulge - 0.5) > 1e-4 ||
                Math.Abs(lwLateFlag.Vertices[1].Bulge) > 1e-6)
            {
                throw new InvalidOperationException("DXF LWPOLYLINE tag 70 after vertices or 42 bulge reset failed");
            }

            ContourPath revArcChain = edgeRes.Contours[2];
            if (revArcChain.Vertices.Count < 3 || Math.Abs(revArcChain.Vertices[1].Bulge - (-1.0)) > 1e-4)
                throw new InvalidOperationException("DXF reversed ARC chaining did not negate Bulge");

            // R4: Hosted ApplySettingsDict + Rapid-Edit FlushPendingEdits + KMM local transform math
            Dictionary<string, string> backupIni = new Dictionary<string, string>();
            ws.CollectSettingsDict(backupIni);
            try
            {
                // 4a. Hosted ApplySettingsDict retains thickness/angle/apply_angle
                ws.SwitchSubMode(true);
                Application.DoEvents();
                if (!mill.HostedMode)
                    throw new InvalidOperationException("Expected MillForm.HostedMode == true inside CAM sub-mode");

                Dictionary<string, string> testIni = new Dictionary<string, string>();
                testIni["mill_part_thick"] = "18.5";
                testIni["mill_part_angle"] = "12.25";
                testIni["mill_apply_angle"] = "1";
                ws.ApplySettingsDict(testIni);
                if (Math.Abs(ws.Project.Workpiece.Thickness - 18.5) > 1e-4 ||
                    Math.Abs(ws.Project.Workpiece.AngleDeg - 12.25) > 1e-4 ||
                    !ws.Project.Workpiece.ApplyRotation)
                {
                    throw new InvalidOperationException("Hosted ws.ApplySettingsDict failed to preserve Workpiece Thickness/Angle/ApplyRotation");
                }

                // 4b. Rapid-Edit FlushPendingEdits before 120ms debounce timer fires
                ws.Project.Operations.Clear();
                CamOperation hOp = CamOperation.CreateDefault(CamOpKind.HoleSingle);
                hOp.HoleD = 20.0;
                CamOperation pOp = CamOperation.CreateDefault(CamOpKind.RectPocket);
                ws.Project.AddOperation(hOp);
                ws.Project.AddOperation(pOp);
                ws.RefreshOpsList(0);
                mill.LoadOperation(ws.Project.Operations[0], ws.Project.Workpiece);
                Application.DoEvents();

                TextBox tbHoleD = FindHoleDiameterTextBox(mill);
                CheckedListBox lstOps = FindProjectOpsList(ws);
                if (tbHoleD == null || lstOps == null)
                    throw new InvalidOperationException("Could not locate controls for FlushPendingEdits regression (tbHoleD=" +
                        (tbHoleD != null ? "OK" : "NULL") + ", lstOps=" + (lstOps != null ? "OK" : "NULL") + ")");

                tbHoleD.Text = "27.5";
                // Immediately switch operation before 120 ms timer fires!
                lstOps.SelectedIndex = 1;
                if (Math.Abs(ws.Project.Operations[0].HoleD - 27.5) > 1e-4)
                    throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                        "FlushPendingEdits failed on rapid op switch: expected HoleD=27.5, got {0:0.###}", ws.Project.Operations[0].HoleD));

                // 4c. ToWorkpieceLocal & ContourPointsDialog KMM local transform math under BaseX/Y != 0 and AngleDeg != 0
                PartProject locProj = new PartProject();
                locProj.Workpiece = wpRot.Clone();
                double expLx = 14.0, expLy = -7.0;
                double gxPt, gyPt, gotLx, gotLy, rtGx, rtGy;
                CamProjectGenerator.RotateXY(wpRot.BaseX + expLx, wpRot.BaseY + expLy, wpRot.BaseX, wpRot.BaseY, rc, rs, true, out gxPt, out gyPt);
                locProj.ToWorkpieceLocal(gxPt, gyPt, out gotLx, out gotLy);
                if (Math.Abs(gotLx - expLx) > 1e-4 || Math.Abs(gotLy - expLy) > 1e-4)
                    throw new InvalidOperationException("PartProject.ToWorkpieceLocal inverse rotation mismatch");
                CamProjectGenerator.RotateXY(wpRot.BaseX + gotLx, wpRot.BaseY + gotLy, wpRot.BaseX, wpRot.BaseY, rc, rs, true, out rtGx, out rtGy);
                if (Math.Abs(rtGx - gxPt) > 1e-4 || Math.Abs(rtGy - gyPt) > 1e-4)
                    throw new InvalidOperationException("PartProject.ToWorkpieceLocal forward roundtrip mismatch");

                // Verify ContourPointsDialog KMM import transforms into workpiece-local coords
                List<ScanPoint> kmmPts = new List<ScanPoint>();
                double[,] kmmLocal = new double[,] { { 10.0, 5.0 }, { 22.0, 5.0 }, { 22.0, 15.0 } };
                for (int ki = 0; ki < 3; ki++)
                {
                    double kgx, kgy;
                    CamProjectGenerator.RotateXY(wpRot.BaseX + kmmLocal[ki, 0], wpRot.BaseY + kmmLocal[ki, 1], wpRot.BaseX, wpRot.BaseY, rc, rs, true, out kgx, out kgy);
                    kmmPts.Add(new ScanPoint("K" + ki, kgx, kgy, 0.0, 888, "X+"));
                }
                MeasuredFeature kmmContFeat = new MeasuredFeature(888, "KmmCont", 3, false);
                kmmContFeat.Valid = true;
                List<MeasuredFeature> kmmFeats = new List<MeasuredFeature>();
                kmmFeats.Add(kmmContFeat);
                main.UpdateLastScanData(kmmPts, kmmFeats);

                using (ContourPointsDialog dlg = new ContourPointsDialog(main, null, wpRot))
                {
                    dlg.Show(main);
                    Application.DoEvents();
                    List<Button> dlgBtns = new List<Button>();
                    CollectControlsOfType<Button>(dlg, dlgBtns);
                    Button btnKmm = FindButtonByText(dlgBtns, "Из обмера КИМ");
                    if (btnKmm == null)
                        throw new InvalidOperationException("ContourPointsDialog missing 'Из обмера КИМ' button");
                    btnKmm.PerformClick();
                    Application.DoEvents();
                    if (dlg.ResultPath == null || dlg.ResultPath.Vertices.Count != 3)
                        throw new InvalidOperationException("ContourPointsDialog KMM import returned unexpected vertex count: " + (dlg.ResultPath == null ? -1 : dlg.ResultPath.Vertices.Count));
                    for (int vi = 0; vi < 3; vi++)
                    {
                        if (Math.Abs(dlg.ResultPath.Vertices[vi].X - kmmLocal[vi, 0]) > 1e-3 ||
                            Math.Abs(dlg.ResultPath.Vertices[vi].Y - kmmLocal[vi, 1]) > 1e-3)
                        {
                            throw new InvalidOperationException("ContourPointsDialog KMM import did not convert to rotated workpiece-local coords");
                        }
                    }
                    dlg.Close();
                }
            }
            finally
            {
                ws.ApplySettingsDict(backupIni);
            }
        }

        // =========================================================================
        // 4g. v6.2.0 Feature Tests
        // =========================================================================
        private static void TestV620Features(MainForm main, UnifiedWorkspaceForm ws, MillForm mill)
        {
            // 1. FeatureAnchor (0=TL, 2=TR, 4=Center, 6=BL)
            WorkpieceSpec wp = new WorkpieceSpec();
            wp.WidthX = 100.0;
            wp.LengthY = 80.0;
            wp.Thickness = 20.0;

            CamOperation opAnchor = CamOperation.CreateDefault(CamOpKind.RectPocket);
            opAnchor.WidthX = 40.0;
            opAnchor.WidthY = 20.0;
            opAnchor.OffsetX = 10.0;
            opAnchor.OffsetY = 5.0;

            double cx, cy;
            opAnchor.FeatureAnchor = 4; // Center
            opAnchor.GetEffectiveCenterOffset(wp, out cx, out cy);
            if (Math.Abs(cx - 10.0) > 1e-6 || Math.Abs(cy - 5.0) > 1e-6)
                throw new InvalidOperationException("FeatureAnchor=Center shifted center unexpectedly");

            opAnchor.FeatureAnchor = 6; // BL: col=-1, row=-1 -> cx = OffsetX + W/2, cy = OffsetY + H/2
            opAnchor.GetEffectiveCenterOffset(wp, out cx, out cy);
            if (Math.Abs(cx - 30.0) > 1e-6 || Math.Abs(cy - 15.0) > 1e-6)
                throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                    "FeatureAnchor=BL expected (30,15), got ({0:0.###},{1:0.###})", cx, cy));

            opAnchor.FeatureAnchor = 2; // TR: col=+1, row=+1 -> cx = OffsetX - W/2, cy = OffsetY - H/2
            opAnchor.GetEffectiveCenterOffset(wp, out cx, out cy);
            if (Math.Abs(cx - (-10.0)) > 1e-6 || Math.Abs(cy - (-5.0)) > 1e-6)
                throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                    "FeatureAnchor=TR expected (-10,-5), got ({0:0.###},{1:0.###})", cx, cy));

            // 2. Associative chamfer (ParentOpId): RectPocket, Slot, Workpiece (ParentOpId == 0)
            PartProject assocProj = new PartProject();
            assocProj.Workpiece = wp.Clone();

            CamOperation pPocket = CamOperation.CreateDefault(CamOpKind.RectPocket);
            pPocket.WidthX = 36.0;
            pPocket.WidthY = 24.0;
            pPocket.CornerRadius = 5.0;
            pPocket.OffsetX = -12.0;
            pPocket.OffsetY = 8.0;
            pPocket.FeatureAnchor = 6;
            pPocket.ToolD = 6.0;
            pPocket.UseG02G03 = true;
            assocProj.AddOperation(pPocket);

            CamOperation chPocket = assocProj.CreateAssociativeChamfer(pPocket.Id, 1.0);
            if (chPocket == null || chPocket.ParentOpId != pPocket.Id)
                throw new InvalidOperationException("CreateAssociativeChamfer failed for RectPocket");

            // Move parent pocket and change CornerRadius -> Sync must update chamfer
            pPocket.OffsetX = 14.0;
            pPocket.OffsetY = -6.0;
            pPocket.CornerRadius = 6.0;
            assocProj.SyncAssociativeOperations();
            if (Math.Abs(chPocket.OffsetX - 14.0) > 1e-6 || Math.Abs(chPocket.OffsetY - (-6.0)) > 1e-6 ||
                Math.Abs(chPocket.CornerRadius - 6.0) > 1e-6 || chPocket.FeatureAnchor != 6 || chPocket.ChamferGeom != 1)
            {
                throw new InvalidOperationException("SyncAssociativeOperations failed to track parent RectPocket move/CornerRadius");
            }

            CamOperation pSlot = CamOperation.CreateDefault(CamOpKind.Slot);
            pSlot.SlotLength = 30.0;
            pSlot.SlotWidth = 10.0;
            pSlot.SlotAngleDeg = 25.0;
            pSlot.OffsetX = 20.0;
            pSlot.OffsetY = 15.0;
            pSlot.ToolD = 6.0;
            assocProj.AddOperation(pSlot);

            CamOperation chSlot = assocProj.CreateAssociativeChamfer(pSlot.Id, 0.8);
            pSlot.OffsetX = 22.0;
            pSlot.SlotAngleDeg = 40.0;
            assocProj.SyncAssociativeOperations();
            if (chSlot == null || chSlot.ChamferGeom != 7 || Math.Abs(chSlot.OffsetX - 22.0) > 1e-6 ||
                Math.Abs(chSlot.SlotAngleDeg - 40.0) > 1e-6)
            {
                throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                    "SyncAssociativeOperations failed to track parent Slot move/SlotAngleDeg: pSlot.Id={0}, chSlot.ParentOpId={1}, geom={2}, offX={3}, ang={4}",
                    pSlot.Id, chSlot != null ? chSlot.ParentOpId : -99, chSlot != null ? chSlot.ChamferGeom : -99,
                    chSlot != null ? chSlot.OffsetX : -99, chSlot != null ? chSlot.SlotAngleDeg : -99));
            }

            CamOperation chWp = assocProj.CreateAssociativeChamfer(0, 1.0);
            assocProj.Workpiece.WidthX = 110.0;
            assocProj.Workpiece.LengthY = 70.0;
            assocProj.SyncAssociativeOperations();
            if (chWp == null || chWp.ChamferGeom != 0 || Math.Abs(chWp.WidthX - 110.0) > 1e-6 || Math.Abs(chWp.WidthY - 70.0) > 1e-6)
                throw new InvalidOperationException("SyncAssociativeOperations failed to track Workpiece resize (ParentOpId=0)");

            CamGenResult assocGen = CamProjectGenerator.Generate(assocProj, null, null);
            string assocErr = "";
            if (assocGen.HasError || assocGen.ArcMismatchCount != 0 || !CamProjectGenerator.VerifyGCodeText(assocGen.GCode, out assocErr))
                throw new InvalidOperationException("Associative chamfer project failed: " + assocGen.ErrorSummary + " " + assocErr);

            // 3. CornerRadius = 5.0 (RectPocket + Chamfer45) and ChamferGeom == 7 (Slot) with UseG02G03 = true
            CamOperation rPocket = CamOperation.CreateDefault(CamOpKind.RectPocket);
            rPocket.WidthX = 40.0; rPocket.WidthY = 26.0; rPocket.CornerRadius = 5.0;
            rPocket.Depth = 4.0; rPocket.PassZ = 2.0; rPocket.ToolD = 6.0; rPocket.UseG02G03 = true;
            CamGenResult rpRes = CamProjectGenerator.GenerateSingle(wp, rPocket, null, null);
            string rpErr = "";
            if (rpRes.HasError || rpRes.ArcMismatchCount != 0 || !CamProjectGenerator.VerifyGCodeText(rpRes.GCode, out rpErr))
                throw new InvalidOperationException("Rounded RectPocket (R=5, G02/G03) failed: " + rpRes.ErrorSummary + " " + rpErr);
            if (!rpRes.GCode.Contains("G02") && !rpRes.GCode.Contains("G03"))
                throw new InvalidOperationException("Rounded RectPocket (R=5, G02/G03) did not emit any G02/G03 arcs");

            CamOperation rChamf = CamOperation.CreateDefault(CamOpKind.Chamfer45);
            rChamf.ChamferGeom = 1; rChamf.WidthX = 40.0; rChamf.WidthY = 26.0; rChamf.CornerRadius = 5.0;
            rChamf.ChamferSize = 1.0; rChamf.ToolD = 6.0; rChamf.UseG02G03 = true;
            CamGenResult rcRes = CamProjectGenerator.GenerateSingle(wp, rChamf, null, null);
            string rcErr = "";
            if (rcRes.HasError || rcRes.ArcMismatchCount != 0 || !CamProjectGenerator.VerifyGCodeText(rcRes.GCode, out rcErr))
                throw new InvalidOperationException("Rounded Chamfer45 (R=5, G02/G03) failed: " + rcRes.ErrorSummary + " " + rcErr);

            CamOperation slotChamf = CamOperation.CreateDefault(CamOpKind.Chamfer45);
            slotChamf.ChamferGeom = 7; slotChamf.SlotLength = 28.0; slotChamf.SlotWidth = 10.0; slotChamf.SlotAngleDeg = 15.0;
            slotChamf.ChamferSize = 1.0; slotChamf.ToolD = 6.0; slotChamf.UseG02G03 = true;
            CamGenResult scRes = CamProjectGenerator.GenerateSingle(wp, slotChamf, null, null);
            string scErr = "";
            if (scRes.HasError || scRes.ArcMismatchCount != 0 || !CamProjectGenerator.VerifyGCodeText(scRes.GCode, out scErr))
                throw new InvalidOperationException("Slot Chamfer45 (ChamferGeom=7, G02/G03) failed: " + scRes.ErrorSummary + " " + scErr);
            if (!scRes.GCode.Contains("G02") && !scRes.GCode.Contains("G03"))
                throw new InvalidOperationException("Slot Chamfer45 (ChamferGeom=7, G02/G03) did not emit any G02/G03 arcs");

            // 4. RestMachining = true, PrevToolD = 10, ToolD = 4
            CamOperation restOp = CamOperation.CreateDefault(CamOpKind.RectPocket);
            restOp.WidthX = 40.0; restOp.WidthY = 26.0; restOp.CornerRadius = 2.0;
            restOp.Depth = 4.0; restOp.PassZ = 2.0; restOp.ToolD = 4.0;
            restOp.RestMachining = true; restOp.PrevToolD = 10.0;
            restOp.UseG02G03 = true;
            CamGenResult restRes = CamProjectGenerator.GenerateSingle(wp, restOp, null, null);
            string restErr = "";
            if (restRes.HasError || restRes.ArcMismatchCount != 0 || !CamProjectGenerator.VerifyGCodeText(restRes.GCode, out restErr))
                throw new InvalidOperationException("RestMachining (PrevToolD=10 -> ToolD=4) failed: " + restRes.ErrorSummary + " " + restErr);
            int restCutSegs = 0;
            for (int i = 0; i < restRes.PreviewSegs.Count; i++)
            {
                if (restRes.PreviewSegs[i].Kind == 1) restCutSegs++;
            }
            if (restCutSegs == 0)
                throw new InvalidOperationException("RestMachining produced zero cutting segments");

            // 5. Split G-code per tool (ToolPrograms)
            PartProject splitProj = new PartProject();
            splitProj.Workpiece = wp.Clone();
            CamOperation spFace = CamOperation.CreateDefault(CamOpKind.FaceMill);
            spFace.ToolNumber = 1; spFace.ToolD = 20.0; spFace.WidthX = 80.0; spFace.WidthY = 60.0;
            spFace.Depth = 0.5; spFace.PassZ = 0.5;
            splitProj.AddOperation(spFace);

            CamOperation spPocket = CamOperation.CreateDefault(CamOpKind.RectPocket);
            spPocket.ToolNumber = 2; spPocket.ToolD = 6.0; spPocket.WidthX = 30.0; spPocket.WidthY = 20.0;
            spPocket.Depth = 2.0; spPocket.PassZ = 2.0;
            splitProj.AddOperation(spPocket);

            CamGenResult splitRes = CamProjectGenerator.Generate(splitProj, null, null);
            if (splitRes.HasError || splitRes.ToolPrograms == null || splitRes.ToolPrograms.Count < 2)
                throw new InvalidOperationException("ToolPrograms expected >= 2 chunks for two different tools, got " +
                    (splitRes.ToolPrograms == null ? -1 : splitRes.ToolPrograms.Count));
            for (int ti = 0; ti < splitRes.ToolPrograms.Count; ti++)
            {
                ToolProgramChunk ch = splitRes.ToolPrograms[ti];
                if (string.IsNullOrEmpty(ch.GCode))
                    throw new InvalidOperationException("ToolProgramChunk[" + ti + "] has empty GCode");
                if (!ch.GCode.Contains("G90 G17") || !ch.GCode.Contains("M30"))
                    throw new InvalidOperationException("ToolProgramChunk[" + ti + "] missing G90 G17 or M30");
                if (ch.GCode.Contains("M00"))
                    throw new InvalidOperationException("ToolProgramChunk[" + ti + "] must not contain M00");
                string chErr = "";
                if (!CamProjectGenerator.VerifyGCodeText(ch.GCode, out chErr))
                    throw new InvalidOperationException("ToolProgramChunk[" + ti + "] VerifyGCodeText failed: " + chErr);
            }

            // 6. pnlVisHeader label check (no garbled 'З*', 'Рельеф Z×3' present) at 980x600 and 1240x750
            List<CheckBox> visChks = new List<CheckBox>();
            CollectControlsOfType<CheckBox>(ws, visChks);
            bool foundReliefZ = false;
            for (int ci = 0; ci < visChks.Count; ci++)
            {
                string txt = visChks[ci].Text ?? "";
                if (txt.Contains("Рельеф Z×3")) foundReliefZ = true;
                if (txt.Contains("З×") || txt.Contains("Зx"))
                    throw new InvalidOperationException("Found garbled Z× label in header: '" + txt + "'");
            }
            if (!foundReliefZ)
                throw new InvalidOperationException("Header checkbox 'Рельеф Z×3' not found in UnifiedWorkspaceForm");

            Size[] checkSizes = new Size[] { new Size(980, 600), new Size(1240, 750) };
            main.SwitchTab(1);
            ws.SwitchSubMode(true);
            for (int si = 0; si < checkSizes.Length; si++)
            {
                main.Size = checkSizes[si];
                Application.DoEvents();
                AuditControlTree(ws, "VisHeader@" + checkSizes[si].Width + "x" + checkSizes[si].Height);
            }
        }

        // =========================================================================
        // 4h. v6.3.0 Feature Tests
        // =========================================================================
        private static void TestV630Features(MainForm main, UnifiedWorkspaceForm ws, MillForm mill)
        {
            WorkpieceSpec wp = new WorkpieceSpec();
            wp.WidthX = 120.0;
            wp.LengthY = 90.0;
            wp.Thickness = 20.0;

            // 1. Boss (3 shapes: 0=Rect+CornerRadius, 1=Circle, 2=Slot)
            for (int shape = 0; shape <= 2; shape++)
            {
                CamOperation boss = CamOperation.CreateDefault(CamOpKind.Boss);
                boss.BossShape = shape;
                boss.ToolD = 6.0;
                boss.Depth = 4.0;
                boss.PassZ = 2.0;
                boss.StepPct = 50.0;
                boss.BossClearMargin = 10.0;
                boss.UseG02G03 = true;
                if (shape == 0)
                {
                    boss.WidthX = 40.0; boss.WidthY = 26.0; boss.CornerRadius = 5.0;
                }
                else if (shape == 1)
                {
                    boss.HoleD = 24.0;
                }
                else
                {
                    boss.SlotLength = 34.0; boss.SlotWidth = 12.0; boss.SlotAngleDeg = 20.0;
                }

                CamGenResult res = CamProjectGenerator.GenerateSingle(wp, boss, null, null);
                string vErr = "";
                if (res.HasError || res.ArcMismatchCount != 0 || !CamProjectGenerator.VerifyGCodeText(res.GCode, out vErr))
                {
                    throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                        "Boss shape={0} failed: err={1}, arcMismatch={2}, verify={3}",
                        shape, res.ErrorSummary, res.ArcMismatchCount, vErr));
                }
            }

            // 2. Associative chamfer on all 3 Boss shapes (ChamferGeom = 0 / 3 / 8)
            int[] expectedGeom = new int[] { 0, 3, 8 };
            for (int shape = 0; shape <= 2; shape++)
            {
                PartProject proj = new PartProject();
                proj.Workpiece = wp.Clone();
                CamOperation boss = CamOperation.CreateDefault(CamOpKind.Boss);
                boss.BossShape = shape;
                boss.WidthX = 36.0; boss.WidthY = 24.0; boss.CornerRadius = 4.0;
                boss.HoleD = 22.0;
                boss.SlotLength = 30.0; boss.SlotWidth = 12.0; boss.SlotAngleDeg = 15.0;
                boss.OffsetX = -5.0; boss.OffsetY = 4.0;
                boss.ToolD = 6.0; boss.Depth = 3.0; boss.PassZ = 1.5;
                boss.BossClearMargin = 8.0; boss.UseG02G03 = true;
                proj.AddOperation(boss);

                CamOperation ch = proj.CreateAssociativeChamfer(boss.Id, 1.0);
                if (ch == null || ch.ParentOpId != boss.Id)
                    throw new InvalidOperationException("CreateAssociativeChamfer failed for Boss shape=" + shape);

                // Move boss & mutate geometry
                boss.OffsetX = 9.0; boss.OffsetY = -7.0;
                boss.CornerRadius = 5.0;
                boss.SlotAngleDeg = 32.0;
                proj.SyncAssociativeOperations();

                if (ch.ChamferGeom != expectedGeom[shape] ||
                    Math.Abs(ch.OffsetX - 9.0) > 1e-6 ||
                    Math.Abs(ch.OffsetY - (-7.0)) > 1e-6)
                {
                    throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                        "Associative chamfer on Boss shape={0} failed: expected geom={1}, got geom={2} off=({3},{4})",
                        shape, expectedGeom[shape], ch.ChamferGeom, ch.OffsetX, ch.OffsetY));
                }

                CamGenResult gRes = CamProjectGenerator.Generate(proj, null, null);
                string gErr = "";
                if (gRes.HasError || gRes.ArcMismatchCount != 0 || !CamProjectGenerator.VerifyGCodeText(gRes.GCode, out gErr))
                    throw new InvalidOperationException("Boss+Chamfer shape=" + shape + " generation failed: " + gRes.ErrorSummary + " " + gErr);
            }

            // 3. SolidModelRenderer smoke test (pocket + boss + chamfer -> non-empty opaque 3D pixels)
            PartProject solidProj = new PartProject();
            solidProj.Workpiece = wp.Clone();
            CamOperation sBoss = CamOperation.CreateDefault(CamOpKind.Boss);
            sBoss.BossShape = 0; sBoss.WidthX = 40.0; sBoss.WidthY = 26.0; sBoss.CornerRadius = 4.0;
            sBoss.Depth = 6.0; sBoss.BossClearMargin = 12.0;
            solidProj.AddOperation(sBoss);

            CamOperation sPocket = CamOperation.CreateDefault(CamOpKind.RectPocket);
            sPocket.WidthX = 20.0; sPocket.WidthY = 14.0; sPocket.CornerRadius = 3.0; sPocket.Depth = 4.0;
            solidProj.AddOperation(sPocket);

            solidProj.CreateAssociativeChamfer(sBoss.Id, 1.5);
            solidProj.CreateAssociativeChamfer(sPocket.Id, 1.0);

            using (SolidModelRenderer renderer = new SolidModelRenderer())
            using (Bitmap bmp = new Bitmap(320, 240))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    renderer.InvalidateModel();
                    renderer.Render3D(g, new Rectangle(0, 0, 320, 240), solidProj, -0.65, 0.58, 1.0, 0.0, 0.0, 1.0, false);
                }
                int nonBgPixels = 0;
                Color bg = Color.FromArgb(255, 0x12, 0x16, 0x1E);
                for (int y = 0; y < bmp.Height; y += 2)
                {
                    for (int x = 0; x < bmp.Width; x += 2)
                    {
                        Color px = bmp.GetPixel(x, y);
                        if (px.A == 255 && (Math.Abs(px.R - bg.R) > 4 || Math.Abs(px.G - bg.G) > 4 || Math.Abs(px.B - bg.B) > 4))
                            nonBgPixels++;
                    }
                }
                if (nonBgPixels < 200)
                    throw new InvalidOperationException("SolidModelRenderer rendered too few model pixels: " + nonBgPixels);
            }

            // 4. Header checkboxes 'Твёрдое 3D' and 'Траектории'
            List<CheckBox> visChks = new List<CheckBox>();
            CollectControlsOfType<CheckBox>(ws, visChks);
            bool foundSolid = false, foundTp = false;
            for (int i = 0; i < visChks.Count; i++)
            {
                string t = visChks[i].Text ?? "";
                if (t.Contains("Твёрдое 3D")) foundSolid = true;
                if (t.Contains("Траектории")) foundTp = true;
            }
            if (!foundSolid || !foundTp)
                throw new InvalidOperationException("Missing v6.3.0 header checkboxes: Solid3D=" + foundSolid + ", Toolpath=" + foundTp);
        }

        // =========================================================================
        // 4i. v6.4.0 Feature Tests
        // =========================================================================
        private static void TestV640Features(MainForm main, UnifiedWorkspaceForm ws, MillForm mill)
        {
            // 1. WorkpieceSpec stock allowances & GetStockBounds
            WorkpieceSpec wp = new WorkpieceSpec();
            wp.Shape = 0;
            wp.OriginMode = 0; // Center
            wp.WidthX = 100.0;
            wp.LengthY = 80.0;
            wp.Thickness = 20.0;
            wp.ZTop = 0.0;
            wp.StockTopZ = 2.0;
            wp.StockBottomZ = 3.0;
            wp.StockSideX = 5.0;
            wp.StockSideY = 4.0;

            double minX, maxX, minY, maxY, zBot, zTop;
            wp.GetStockBounds(out minX, out maxX, out minY, out maxY, out zBot, out zTop);
            if (Math.Abs(minX - (-55.0)) > 1e-6 || Math.Abs(maxX - 55.0) > 1e-6 ||
                Math.Abs(minY - (-44.0)) > 1e-6 || Math.Abs(maxY - 44.0) > 1e-6 ||
                Math.Abs(zTop - 2.0) > 1e-6 || Math.Abs(zBot - (-23.0)) > 1e-6)
            {
                throw new InvalidOperationException("WorkpieceSpec.GetStockBounds (OriginMode=0) mismatch");
            }

            wp.OriginMode = 1; // BL corner
            wp.GetStockBounds(out minX, out maxX, out minY, out maxY, out zBot, out zTop);
            if (Math.Abs(minX - (-5.0)) > 1e-6 || Math.Abs(maxX - 105.0) > 1e-6 ||
                Math.Abs(minY - (-4.0)) > 1e-6 || Math.Abs(maxY - 84.0) > 1e-6)
            {
                throw new InvalidOperationException("WorkpieceSpec.GetStockBounds (OriginMode=1) mismatch");
            }

            // 2. CamOperation.ShowToolpath + ToolpathSeg.OpId
            PartProject proj = new PartProject();
            proj.Workpiece = wp.Clone();
            proj.Workpiece.OriginMode = 0;

            CamOperation opFace = CamOperation.CreateDefault(CamOpKind.FaceMill);
            opFace.WidthX = 100.0; opFace.WidthY = 80.0; opFace.ToolD = 20.0;
            opFace.Depth = 2.0; opFace.PassZ = 1.0;
            proj.AddOperation(opFace);

            CamOperation opPocket = CamOperation.CreateDefault(CamOpKind.RectPocket);
            opPocket.WidthX = 30.0; opPocket.WidthY = 20.0; opPocket.CornerRadius = 4.0;
            opPocket.ToolD = 6.0; opPocket.Depth = 4.0; opPocket.PassZ = 2.0;
            opPocket.ShowToolpath = false;
            proj.AddOperation(opPocket);

            if (!opPocket.Enabled)
                throw new InvalidOperationException("ShowToolpath=false must not disable op.Enabled");

            CamGenResult res = CamProjectGenerator.Generate(proj, null, null);
            bool foundFaceId = false, foundPocketId = false;
            for (int i = 0; i < res.PreviewSegs.Count; i++)
            {
                if (res.PreviewSegs[i].OpId == opFace.Id) foundFaceId = true;
                if (res.PreviewSegs[i].OpId == opPocket.Id) foundPocketId = true;
            }
            if (!foundFaceId || !foundPocketId)
                throw new InvalidOperationException("ToolpathSeg.OpId not populated for all operations (face=" + foundFaceId + ", pocket=" + foundPocketId + ")");

            // Verify FaceMill respects StockTopZ=2.0 (first cut around Z=1.0, above finished ZTop=0.0)
            if (!res.GCode.Contains("Z1"))
                throw new InvalidOperationException("FaceMill did not start from wp.ZTop + wp.StockTopZ");

            // 3. Vector SolidModelRenderer smoke test with stock allowances, rounded pocket, boss, and chamfers
            CamOperation opBoss = CamOperation.CreateDefault(CamOpKind.Boss);
            opBoss.BossShape = 0; opBoss.WidthX = 36.0; opBoss.WidthY = 24.0; opBoss.CornerRadius = 4.0;
            opBoss.Depth = 5.0; opBoss.BossClearMargin = 10.0; opBoss.OffsetX = -22.0;
            proj.AddOperation(opBoss);
            proj.CreateAssociativeChamfer(opBoss.Id, 1.0);
            proj.CreateAssociativeChamfer(opPocket.Id, 1.0);
            proj.CreateAssociativeChamfer(0, 1.0);

            using (SolidModelRenderer renderer = new SolidModelRenderer())
            using (Bitmap bmp = new Bitmap(400, 300))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    renderer.InvalidateModel();
                    renderer.Render3D(g, new Rectangle(0, 0, 400, 300), proj, -0.65, 0.58, 1.0, 0.0, 0.0, 1.0, false);
                }
                int nonBg = 0;
                Color bg = Color.FromArgb(255, 0x12, 0x16, 0x1E);
                for (int y = 0; y < bmp.Height; y += 3)
                {
                    for (int x = 0; x < bmp.Width; x += 3)
                    {
                        Color px = bmp.GetPixel(x, y);
                        if (px.A == 255 && (Math.Abs(px.R - bg.R) > 4 || Math.Abs(px.G - bg.G) > 4 || Math.Abs(px.B - bg.B) > 4))
                            nonBg++;
                    }
                }
                if (nonBg < 200)
                    throw new InvalidOperationException("Vector SolidModelRenderer rendered too few non-bg pixels: " + nonBg);
            }

            // 4. Axis terminology: NO "Высота Y" / "Высота (Y)" in MillForm or UnifiedWorkspaceForm
            List<Label> allLabels = new List<Label>();
            CollectControlsOfType<Label>(mill, allLabels);
            CollectControlsOfType<Label>(ws, allLabels);
            for (int i = 0; i < allLabels.Count; i++)
            {
                string txt = allLabels[i].Text ?? "";
                if (txt.Contains("Высота Y") || txt.Contains("Высота (Y)"))
                    throw new InvalidOperationException("Found deprecated axis label: '" + txt + "'");
            }

            // 5. Workflow stage buttons ("1. Модель" / "2. Обработка")
            List<Button> wsBtns = new List<Button>();
            CollectControlsOfType<Button>(ws, wsBtns);
            if (FindButtonByText(wsBtns, "1. Модель") == null || FindButtonByText(wsBtns, "2. Обработка") == null)
                throw new InvalidOperationException("Missing 2-stage workflow toggle buttons ('1. Модель' / '2. Обработка')");
        }

        private static string BuildTestInchDxf()
        {
            StringBuilder sb = new StringBuilder();
            // HEADER with $INSUNITS = 1 (Inches)
            sb.AppendLine("0"); sb.AppendLine("SECTION");
            sb.AppendLine("2"); sb.AppendLine("HEADER");
            sb.AppendLine("9"); sb.AppendLine("$INSUNITS");
            sb.AppendLine("70"); sb.AppendLine("1");
            sb.AppendLine("0"); sb.AppendLine("ENDSEC");
            // ENTITIES: loose LINE + ARC (forming a U-shape in inches), CIRCLE (r=0.5in -> D=25.4mm), LWPOLYLINE with bulge
            sb.AppendLine("0"); sb.AppendLine("SECTION");
            sb.AppendLine("2"); sb.AppendLine("ENTITIES");

            // Loose LINE (0,0)->(1,0)
            sb.AppendLine("0"); sb.AppendLine("LINE");
            sb.AppendLine("10"); sb.AppendLine("0");
            sb.AppendLine("20"); sb.AppendLine("0");
            sb.AppendLine("11"); sb.AppendLine("1");
            sb.AppendLine("21"); sb.AppendLine("0");

            // Loose ARC centered at (1, 0.5) r=0.5 from -90 deg to +90 deg -> (1,0) to (1,1)
            sb.AppendLine("0"); sb.AppendLine("ARC");
            sb.AppendLine("10"); sb.AppendLine("1");
            sb.AppendLine("20"); sb.AppendLine("0.5");
            sb.AppendLine("40"); sb.AppendLine("0.5");
            sb.AppendLine("50"); sb.AppendLine("-90");
            sb.AppendLine("51"); sb.AppendLine("90");

            // Loose LINE (1,1)->(0,1)
            sb.AppendLine("0"); sb.AppendLine("LINE");
            sb.AppendLine("10"); sb.AppendLine("1");
            sb.AppendLine("20"); sb.AppendLine("1");
            sb.AppendLine("11"); sb.AppendLine("0");
            sb.AppendLine("21"); sb.AppendLine("1");

            // CIRCLE at (3, 1) r=0.5 in (D = 25.4 mm)
            sb.AppendLine("0"); sb.AppendLine("CIRCLE");
            sb.AppendLine("10"); sb.AppendLine("3");
            sb.AppendLine("20"); sb.AppendLine("1");
            sb.AppendLine("40"); sb.AppendLine("0.5");

            // Closed LWPOLYLINE with bulge (tag 70 before vertices)
            sb.AppendLine("0"); sb.AppendLine("LWPOLYLINE");
            sb.AppendLine("90"); sb.AppendLine("4");
            sb.AppendLine("70"); sb.AppendLine("1");
            sb.AppendLine("10"); sb.AppendLine("-1");
            sb.AppendLine("20"); sb.AppendLine("-1");
            sb.AppendLine("42"); sb.AppendLine("0.5");
            sb.AppendLine("10"); sb.AppendLine("0");
            sb.AppendLine("20"); sb.AppendLine("-1");
            sb.AppendLine("10"); sb.AppendLine("0");
            sb.AppendLine("20"); sb.AppendLine("-0.5");
            sb.AppendLine("10"); sb.AppendLine("-1");
            sb.AppendLine("20"); sb.AppendLine("-0.5");

            sb.AppendLine("0"); sb.AppendLine("ENDSEC");
            sb.AppendLine("0"); sb.AppendLine("EOF");
            return sb.ToString();
        }

        // =========================================================================
        // 4j. v6.5.0 Feature Tests (All 15 Features)
        // =========================================================================
        private static void TestV650Features(MainForm main, UnifiedWorkspaceForm ws, MillForm mill)
        {
            // --- 1. StartZ (recessed boss + stepped pocket + associative chamfer inheritance) ---
            {
                PartProject p = new PartProject();
                p.Workpiece.WidthX = 100.0; p.Workpiece.LengthY = 60.0; p.Workpiece.Thickness = 15.0;
                p.Workpiece.ZTop = 0.0; p.Workpiece.StockTopZ = 2.0;

                CamOperation boss = CamOperation.CreateDefault(CamOpKind.Boss);
                boss.BossShape = 0; boss.WidthX = 30.0; boss.WidthY = 20.0; boss.CornerRadius = 3.0;
                boss.StartZ = 3.0; boss.Depth = 4.0; boss.PassZ = 2.0; boss.SafeZ = 15.0;
                p.AddOperation(boss);

                CamOperation ch = p.CreateAssociativeChamfer(boss.Id, 1.0);
                if (Math.Abs(ch.StartZ - 3.0) > 1e-4)
                    throw new InvalidOperationException("v6.5.0: Associative chamfer did not inherit StartZ=3.0 (got " + ch.StartZ + ")");

                CamGenResult res = CamProjectGenerator.Generate(p, null, null);
                if (res.HasError || res.GCode.Contains("' ERROR:"))
                    throw new InvalidOperationException("v6.5.0: StartZ recessed boss generation error: " + res.ErrorSummary);
                if (res.MaxCutDepth < 6.99)
                    throw new InvalidOperationException("v6.5.0: StartZ MaxCutDepth should be >= 7.0, got " + res.MaxCutDepth);
                // Cutting segments for boss must be at Z <= -3.0 (no air cutting above StartZ)
                for (int i = 0; i < res.PreviewSegs.Count; i++)
                {
                    ToolpathSeg sg = res.PreviewSegs[i];
                    if (sg.OpId == boss.Id && sg.Kind == 1)
                    {
                        if (sg.Z1 > -2.99 || sg.Z2 > -2.99)
                            throw new InvalidOperationException("v6.5.0: Boss with StartZ=3.0 cut air at Z=" + sg.Z1);
                    }
                }
                // Verify 3D SolidModelRenderer handles StartZ recessed boss without error
                using (SolidModelRenderer sr = new SolidModelRenderer())
                using (Bitmap bmp = new Bitmap(220, 160))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.FromArgb(15, 19, 26));
                    sr.Render3D(g, new Rectangle(0, 0, 220, 160), p, -0.65, 0.58, 1.0, 0.0, 0.0, 1.5, false);
                }
            }

            // --- 2. ProjectSerializer (.ncproj round-trip save/load) ---
            {
                PartProject p = new PartProject();
                p.Workpiece.WidthX = 120.0; p.Workpiece.LengthY = 80.0; p.Workpiece.Thickness = 12.0;
                p.Workpiece.StockTopZ = 1.5; p.Workpiece.StockBottomZ = 2.0; p.Workpiece.StockSideX = 3.0; p.Workpiece.StockSideY = 2.5;
                p.Workpiece.FlipAxis = 1;
                p.ActiveSetupSide = 0;

                CamOperation cOp = CamOperation.CreateDefault(CamOpKind.Contour);
                cOp.TabsCount = 4; cOp.TabsWidth = 6.0; cOp.TabsHeight = 2.0; cOp.StartZ = 1.5;
                p.AddOperation(cOp);

                CamOperation tOp = CamOperation.CreateDefault(CamOpKind.TextEngrave);
                tOp.EngraveText = "ДЕТАЛЬ-42"; tOp.TextHeight = 9.0; tOp.TextAngleDeg = 15.0; tOp.TextMirrorX = true; tOp.SetupSide = 1;
                p.AddOperation(tOp);

                ToolLibrary lib1 = new ToolLibrary();
                string serialized = ProjectSerializer.SerializeToString(p, lib1);
                ToolLibrary lib2 = new ToolLibrary();
                PartProject loaded = ProjectSerializer.DeserializeFromString(serialized, lib2);

                if (Math.Abs(loaded.Workpiece.StockTopZ - 1.5) > 1e-4 || Math.Abs(loaded.Workpiece.StockSideX - 3.0) > 1e-4 || loaded.Workpiece.FlipAxis != 1)
                    throw new InvalidOperationException("v6.5.0: ProjectSerializer Workpiece mismatch");
                if (loaded.Operations.Count != 2)
                    throw new InvalidOperationException("v6.5.0: ProjectSerializer OpCount mismatch");
                if (loaded.Operations[0].TabsCount != 4 || Math.Abs(loaded.Operations[0].StartZ - 1.5) > 1e-4)
                    throw new InvalidOperationException("v6.5.0: ProjectSerializer Contour Tabs/StartZ mismatch");
                if (loaded.Operations[1].Kind != CamOpKind.TextEngrave || loaded.Operations[1].EngraveText != "ДЕТАЛЬ-42" || !loaded.Operations[1].TextMirrorX || loaded.Operations[1].SetupSide != 1)
                    throw new InvalidOperationException("v6.5.0: ProjectSerializer TextEngrave mismatch");
            }

            // --- 3. Contour Tabs / Bridges ---
            {
                PartProject p = new PartProject();
                CamOperation cOp = CamOperation.CreateDefault(CamOpKind.Contour);
                cOp.Depth = 6.0; cOp.PassZ = 2.0; cOp.ToolD = 6.0;
                cOp.TabsCount = 4; cOp.TabsWidth = 5.0; cOp.TabsHeight = 2.0;
                p.AddOperation(cOp);
                CamGenResult res = CamProjectGenerator.Generate(p, null, null);
                if (!res.GCode.Contains("TABS=4"))
                    throw new InvalidOperationException("v6.5.0: Contour G-code missing TABS=4 header");
                // Verify Z lifts to -4.0 during bottom pass (-6.0)
                bool hasTabLift = false;
                for (int i = 0; i < res.PreviewSegs.Count; i++)
                {
                    ToolpathSeg sg = res.PreviewSegs[i];
                    if (sg.Kind == 3 && sg.Z1 < -5.9 && sg.Z2 > -4.1 && sg.Z2 < -3.9)
                    {
                        hasTabLift = true;
                        break;
                    }
                }
                if (!hasTabLift)
                    throw new InvalidOperationException("v6.5.0: Contour with TabsCount=4 did not lift Z over tabs on final pass");
                List<PointF> markers = CamProjectGenerator.ComputeContourTabMarkers(cOp, p.Workpiece);
                if (markers.Count != 4)
                    throw new InvalidOperationException("v6.5.0: ComputeContourTabMarkers expected 4, got " + markers.Count);
            }

            // --- 4. Pre-flight Safety Check ---
            {
                PartProject bad = new PartProject();
                bad.Workpiece.Thickness = 10.0; bad.Workpiece.StockTopZ = 3.0;
                CamOperation hBad = CamOperation.CreateDefault(CamOpKind.HoleSingle);
                hBad.HoleMode = 0; hBad.HoleD = 6.0; hBad.ToolD = 8.0; // TOOL_GT_HOLE
                hBad.SafeZ = 2.0; // SAFEZ_LOW (2 <= 3 + 0.5)
                hBad.StartZ = 4.0; hBad.Depth = 8.0; // DEPTH_THROUGH (12 > 10)
                hBad.SpindleRpm = 0; // ZERO_RPM
                hBad.FeedZ = 900.0; hBad.FeedXY = 600.0; // HIGH_FEEDZ
                bad.AddOperation(hBad);

                List<PreFlightIssue> issues = PreFlightChecker.Check(bad, null);
                string allCodes = "";
                for (int i = 0; i < issues.Count; i++) allCodes += issues[i].Code + ",";
                string[] mustHave = new string[] { "SAFEZ_LOW", "DEPTH_THROUGH", "TOOL_GT_HOLE", "ZERO_RPM", "HIGH_FEEDZ" };
                for (int i = 0; i < mustHave.Length; i++)
                {
                    if (!allCodes.Contains(mustHave[i]))
                        throw new InvalidOperationException("v6.5.0: PreFlightChecker missed " + mustHave[i] + " (got: " + allCodes + ")");
                }

                // Safe project should have 0 issues
                PartProject okProj = new PartProject();
                CamOperation okOp = CamOperation.CreateDefault(CamOpKind.RectPocket);
                okOp.Depth = 4.0; okOp.SafeZ = 15.0; okOp.ToolD = 6.0; okOp.CornerRadius = 4.0;
                okProj.AddOperation(okOp);
                List<PreFlightIssue> okIssues = PreFlightChecker.Check(okProj, null);
                if (okIssues.Count != 0)
                    throw new InvalidOperationException("v6.5.0: Safe project produced unexpected PreFlight issues: " + okIssues[0].Code);
            }

            // --- 5. Duplicate & Mirror X / Y with Associative Chamfers ---
            {
                PartProject p = new PartProject();
                CamOperation pkt = CamOperation.CreateDefault(CamOpKind.RectPocket);
                pkt.OffsetX = 20.0; pkt.OffsetY = 10.0;
                p.AddOperation(pkt);
                p.CreateAssociativeChamfer(pkt.Id, 1.0);

                CamOperation mirX = p.MirrorOperation(0, true, false);
                if (mirX == null || Math.Abs(mirX.OffsetX - (-20.0)) > 1e-3 || Math.Abs(mirX.OffsetY - 10.0) > 1e-3)
                    throw new InvalidOperationException("v6.5.0: MirrorOperation X failed");
                if (p.Operations.Count != 4)
                    throw new InvalidOperationException("v6.5.0: MirrorOperation did not clone attached associative chamfer (count=" + p.Operations.Count + ")");
                CamOperation mirCh = p.Operations[2];
                if (mirCh.ParentOpId != mirX.Id || Math.Abs(mirCh.OffsetX - (-20.0)) > 1e-3)
                    throw new InvalidOperationException("v6.5.0: Mirrored associative chamfer not linked/synced to mirrored parent");

                CamOperation dup = p.DuplicateOperationWithChamfers(0);
                if (dup == null || p.Operations.Count != 6)
                    throw new InvalidOperationException("v6.5.0: DuplicateOperationWithChamfers failed");
            }

            // --- 6. Backplot Simulator ---
            {
                ws.SwitchSubMode(true);
                ws.SetCenterView(0);
                ws.BackplotPercent = 35.0;
                ws.InvalidateCanvas();
                Application.DoEvents();
                ws.SetCenterView(1);
                ws.BackplotPercent = 65.0;
                ws.InvalidateCanvas();
                Application.DoEvents();
                ws.ResetBackplot();
                if (Math.Abs(ws.BackplotPercent - 100.0) > 0.1)
                    throw new InvalidOperationException("v6.5.0: ResetBackplot did not restore 100%");
            }

            // --- 7. Speeds & Feeds Calculator ---
            {
                SpeedsFeedsResult alu = SpeedsFeedsCalculator.Calculate(0, 6.0, 2, 24000);
                SpeedsFeedsResult stl = SpeedsFeedsCalculator.Calculate(1, 6.0, 2, 24000);
                SpeedsFeedsResult wood = SpeedsFeedsCalculator.Calculate(3, 6.0, 2, 24000);
                if (stl.SpindleRpm >= alu.SpindleRpm || alu.SpindleRpm > wood.SpindleRpm)
                    throw new InvalidOperationException("v6.5.0: SpeedsFeeds RPM ordering invalid (Steel/Alu/Wood)");
                if (alu.FeedXY <= alu.FeedZ || alu.PassZ <= 0.0)
                    throw new InvalidOperationException("v6.5.0: SpeedsFeeds feeds/ap invalid");
            }

            // --- 8. Undo / Redo (Ctrl+Z / Ctrl+Y) ---
            {
                int beforeCnt = ws.Project.Operations.Count;
                ws.AddNewOperation(CamOpKind.Slot);
                if (ws.Project.Operations.Count != beforeCnt + 1)
                    throw new InvalidOperationException("v6.5.0: AddNewOperation failed before Undo test");
                if (!ws.Undo() || ws.Project.Operations.Count != beforeCnt)
                    throw new InvalidOperationException("v6.5.0: Undo did not restore previous op count");
                if (!ws.Redo() || ws.Project.Operations.Count != beforeCnt + 1)
                    throw new InvalidOperationException("v6.5.0: Redo did not restore added op");
                ws.Undo(); // clean up
            }

            // --- 9. Smart Grouping by Tool ---
            {
                PartProject p = new PartProject();
                CamOperation ch = CamOperation.CreateDefault(CamOpKind.Chamfer45); ch.ToolD = 6.0; p.AddOperation(ch);
                CamOperation pk1 = CamOperation.CreateDefault(CamOpKind.RectPocket); pk1.ToolD = 6.0; p.AddOperation(pk1);
                CamOperation fm = CamOperation.CreateDefault(CamOpKind.FaceMill); fm.ToolD = 20.0; p.AddOperation(fm);
                CamOperation sl = CamOperation.CreateDefault(CamOpKind.Slot); sl.ToolD = 8.0; p.AddOperation(sl);
                CamOperation pk2 = CamOperation.CreateDefault(CamOpKind.RectPocket); pk2.ToolD = 6.0; p.AddOperation(pk2);
                CamOperation rst = p.CreateRestMachiningOp(pk1.Id, 3.0);
                CamOperation txt = CamOperation.CreateDefault(CamOpKind.TextEngrave); txt.ToolD = 3.0; p.AddOperation(txt);

                p.GroupOperationsByTool();
                if (p.Operations[0].Kind != CamOpKind.FaceMill)
                    throw new InvalidOperationException("v6.5.0: GroupOperationsByTool must place FaceMill first");
                if (p.Operations[1].ToolD != 6.0 || p.Operations[2].ToolD != 6.0)
                    throw new InvalidOperationException("v6.5.0: GroupOperationsByTool did not cluster D=6 roughing ops together");
                if (p.Operations[p.Operations.Count - 1].Kind != CamOpKind.Chamfer45)
                    throw new InvalidOperationException("v6.5.0: GroupOperationsByTool must place Chamfer45 last");
                if (p.Operations.IndexOf(rst) <= p.Operations.IndexOf(sl))
                    throw new InvalidOperationException("v6.5.0: RestMachining must come after roughing");
                if (p.Operations.IndexOf(txt) <= p.Operations.IndexOf(rst))
                    throw new InvalidOperationException("v6.5.0: TextEngrave must come after RestMachining");
            }

            // --- 10. Standard Fastener Holes (DIN 912 & DIN 7991) ---
            {
                PartProject p = new PartProject();
                p.Workpiece.Thickness = 12.0;
                List<CamOperation> din912 = FastenerHoleHelper.AddFastenerHoles(p, 0, 2, 10.0, 5.0, 0.0, 0, 3.0); // M5
                if (din912.Count != 2 || Math.Abs(din912[0].HoleD - 5.5) > 0.05 || Math.Abs(din912[1].HoleD - 9.2) > 0.05)
                    throw new InvalidOperationException("v6.5.0: DIN 912 M5 fastener hole dimensions mismatch");

                List<CamOperation> din7991 = FastenerHoleHelper.AddFastenerHoles(p, 1, 3, -10.0, -5.0, 0.0, 0, 3.0); // M6
                if (din7991.Count != 2 || din7991[1].Kind != CamOpKind.Chamfer45 || din7991[1].ParentOpId != din7991[0].Id)
                    throw new InvalidOperationException("v6.5.0: DIN 7991 M6 countersink not associative");

                CamGenResult res = CamProjectGenerator.Generate(p, null, null);
                if (res.HasError || res.GCode.Contains("' ERROR:"))
                    throw new InvalidOperationException("v6.5.0: Fastener holes G-code generation failed");
            }

            // --- 11. Setup Sheet (HTML & TXT) ---
            {
                PartProject p = new PartProject();
                p.Workpiece.StockTopZ = 1.5; p.Workpiece.StockSideX = 2.0;
                p.AddOperation(CamOperation.CreateDefault(CamOpKind.RectPocket));
                CamGenResult res = CamProjectGenerator.Generate(p, null, null);
                string txtSheet = SetupSheetExporter.BuildTextSheet(p, res);
                string htmlSheet = SetupSheetExporter.BuildHtmlSheet(p, res);
                if (!txtSheet.Contains("ЛИСТ НАЛАДКИ") || !txtSheet.Contains("G54") || !txtSheet.Contains("Сырая заготовка"))
                    throw new InvalidOperationException("v6.5.0: SetupSheet TXT missing required sections");
                if (!htmlSheet.Contains("<!DOCTYPE html>") || !htmlSheet.Contains("<table>") || !htmlSheet.Contains("Лист наладки"))
                    throw new InvalidOperationException("v6.5.0: SetupSheet HTML missing required markup");
            }

            // --- 12. Text Engraving (Latin + Cyrillic + Digits) ---
            {
                PartProject p = new PartProject();
                CamOperation tOp = CamOperation.CreateDefault(CamOpKind.TextEngrave);
                tOp.EngraveText = "ДЕТАЛЬ-01 Ø10";
                tOp.TextHeight = 8.0; tOp.StartZ = 1.0; tOp.Depth = 0.4;
                p.AddOperation(tOp);
                CamGenResult res = CamProjectGenerator.Generate(p, null, null);
                if (res.HasError || res.GCode.Contains("' ERROR:") || res.PreviewSegs.Count < 20)
                    throw new InvalidOperationException("v6.5.0: TextEngrave G-code failed (segs=" + res.PreviewSegs.Count + ")");
                if (!res.GCode.Contains("Z-1.4"))
                    throw new InvalidOperationException("v6.5.0: TextEngrave did not respect StartZ=1.0 + Depth=0.4 (expected Z-1.4)");
                // Empty text edge case
                tOp.EngraveText = "   ";
                CamGenResult emptyRes = CamProjectGenerator.Generate(p, null, null);
                if (!emptyRes.GCode.Contains("' ERROR:"))
                    throw new InvalidOperationException("v6.5.0: Empty TextEngrave should emit error comment");
            }

            // --- 13. Two-Sided Machining (Setup 1 / Setup 2 + FlipAxis) ---
            {
                PartProject p = new PartProject();
                p.Workpiece.FlipAxis = 0; // Flip around X: Y -> -Y
                CamOperation opA = CamOperation.CreateDefault(CamOpKind.HoleSingle);
                opA.OffsetX = 20.0; opA.OffsetY = 15.0; opA.SetupSide = 0; opA.HoleMode = 1; opA.HoleD = 6.0; opA.ToolD = 6.0;
                p.AddOperation(opA);
                CamOperation opB = CamOperation.CreateDefault(CamOpKind.HoleSingle);
                opB.OffsetX = 20.0; opB.OffsetY = 15.0; opB.SetupSide = 1; opB.HoleMode = 1; opB.HoleD = 6.0; opB.ToolD = 6.0;
                p.AddOperation(opB);

                CamGenResult res = CamProjectGenerator.Generate(p, null, null);
                if (res.ToolPrograms.Count != 2)
                    throw new InvalidOperationException("v6.5.0: Two-sided project should produce 2 separate tool programs (S1 & S2), got " + res.ToolPrograms.Count);
                if (!res.ToolPrograms[0].SuggestedFileName.Contains("S1_") || !res.ToolPrograms[1].SuggestedFileName.Contains("S2_"))
                    throw new InvalidOperationException("v6.5.0: Two-sided filenames must contain S1_ and S2_ (got " + res.ToolPrograms[0].SuggestedFileName + ", " + res.ToolPrograms[1].SuggestedFileName + ")");
                // Side B with FlipAxis=0 must mirror Y=+15 to Y=-15
                if (!res.ToolPrograms[1].GCode.Contains("Y-15"))
                    throw new InvalidOperationException("v6.5.0: Side B (FlipAxis=0) did not mirror Y to -15");
                // FlipAxis=1 must mirror X=+20 to X=-20
                p.Workpiece.FlipAxis = 1;
                CamGenResult resY = CamProjectGenerator.Generate(p, null, null);
                if (!resY.ToolPrograms[1].GCode.Contains("X-20"))
                    throw new InvalidOperationException("v6.5.0: Side B (FlipAxis=1) did not mirror X to -20");
            }

            // --- 14. 2D DXF Export + Round-trip with DxfImporter ---
            {
                PartProject p = new PartProject();
                CamOperation pk = CamOperation.CreateDefault(CamOpKind.RectPocket); pk.CornerRadius = 4.0; p.AddOperation(pk);
                CamOperation bs = CamOperation.CreateDefault(CamOpKind.Boss); bs.BossShape = 1; bs.HoleD = 20.0; p.AddOperation(bs);
                p.AddOperation(CamOperation.CreateDefault(CamOpKind.HoleSingle));
                p.AddOperation(CamOperation.CreateDefault(CamOpKind.Slot));
                p.AddOperation(CamOperation.CreateDefault(CamOpKind.TextEngrave));

                string dxf = DxfExporter.BuildDxf(p);
                if (!dxf.Contains("ENTITIES") || !dxf.Contains("EOF") || !dxf.Contains("STOCK") || !dxf.Contains("POCKET") || !dxf.Contains("ARC") || !dxf.Contains("CIRCLE") || !dxf.Contains("TEXT"))
                    throw new InvalidOperationException("v6.5.0: DxfExporter output missing required DXF sections/entities");

                string tmpDxf = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ncstudio_v650_export_test.dxf");
                try
                {
                    DxfExporter.ExportToFile(tmpDxf, p);
                    DxfImportResult imp = DxfImporter.ParseFile(tmpDxf, false);
                    if (!imp.Success || imp.Contours.Count == 0)
                        throw new InvalidOperationException("v6.5.0: Exported DXF failed round-trip DxfImporter.ParseFile: " + imp.ErrorMessage);
                }
                finally
                {
                    try { if (System.IO.File.Exists(tmpDxf)) System.IO.File.Delete(tmpDxf); } catch { }
                }
            }

            // --- 15. Probe StockTopZ Auto-Pickup ---
            {
                ws.Project.Workpiece.ZTop = 0.0;
                ws.Project.Workpiece.StockTopZ = 0.0;
                List<MeasuredFeature> fakeFeats = new List<MeasuredFeature>();
                MeasuredFeature zPlane = new MeasuredFeature(777, "Z-Plane", 2, false);
                zPlane.Valid = true;
                zPlane.ZTop = 1.85;
                fakeFeats.Add(zPlane);
                main.UpdateLastScanData(new List<ScanPoint>(), fakeFeats);

                string pMsg;
                bool pOk = ws.TryApplyProbeStockTopZ(out pMsg);
                if (!pOk || Math.Abs(ws.Project.Workpiece.StockTopZ - 1.85) > 1e-3)
                    throw new InvalidOperationException("v6.5.0: TryApplyProbeStockTopZ failed (ok=" + pOk + ", StockTopZ=" + ws.Project.Workpiece.StockTopZ + ")");
                double clamped = ws.ApplyMeasuredStockTopZ(-2.5);
                if (Math.Abs(clamped) > 1e-6)
                    throw new InvalidOperationException("v6.5.0: ApplyMeasuredStockTopZ must clamp negative allowance to 0");
            }

            // --- 16. UI Layout Audit for TextEngrave panel at 980x600 ---
            {
                ComboBox cbOp = FindMillOpCombo(mill);
                if (cbOp == null || cbOp.Items.Count < 10)
                    throw new InvalidOperationException("v6.5.0: MillForm cbOp must have 10 operations including TextEngrave");
                main.Size = new Size(980, 600);
                ws.SwitchSubMode(true);
                ws.SelectInspectorMode(false);
                cbOp.SelectedIndex = 9;
                Application.DoEvents();
                AuditControlTree(mill, "MillForm_TextEngrave_980x600");
            }

            // --- 17. Regression checks (FinishAllowance UI, TextEngrave StartZ rapid safety, Mirror HoleCircle/Text/Chamfer, CopyFrom nextOpId, PreFlight Error) ---
            {
                // 17a. RectPocket FinishAllowance must round-trip through MillForm UI (tbFinishAllowance must not be clobbered)
                CamOperation pk = CamOperation.CreateDefault(CamOpKind.RectPocket);
                pk.FinishWall = true;
                pk.FinishAllowance = 0.37;
                mill.LoadOperation(pk, ws.Project.Workpiece);
                pk.FinishAllowance = 0.0;
                mill.FlushPendingEdits();
                if (Math.Abs(pk.FinishAllowance - 0.37) > 1e-3)
                    throw new InvalidOperationException("v6.5.0 regression: RectPocket FinishAllowance lost in MillForm (expected 0.37, got " + pk.FinishAllowance + ")");

                // 17b. TextEngrave with StartZ=8.0 offset (30,20) must NOT rapid-XY below ZTop before reaching first stroke
                PartProject tp = new PartProject();
                tp.Workpiece.ZTop = 0.0; tp.Workpiece.Thickness = 20.0;
                CamOperation te = CamOperation.CreateDefault(CamOpKind.TextEngrave);
                te.EngraveText = "AB"; te.StartZ = 8.0; te.Depth = 0.4; te.SafeZ = 15.0; te.ApproachZ = 2.0;
                te.OffsetX = 30.0; te.OffsetY = 20.0;
                tp.AddOperation(te);
                CamGenResult teRes = CamProjectGenerator.Generate(tp, null, null);
                bool checkedFirstXY = false;
                for (int i = 0; i < teRes.PreviewSegs.Count; i++)
                {
                    ToolpathSeg sg = teRes.PreviewSegs[i];
                    if (sg.Kind == 0 && (Math.Abs(sg.X2 - sg.X1) > 1.0 || Math.Abs(sg.Y2 - sg.Y1) > 1.0))
                    {
                        if (sg.Z1 < 10.0 || sg.Z2 < 10.0)
                            throw new InvalidOperationException("v6.5.0 regression: TextEngrave with StartZ=8.0 made first rapid XY at unsafe Z=" + sg.Z1);
                        checkedFirstXY = true;
                        break;
                    }
                }
                if (!checkedFirstXY)
                    throw new InvalidOperationException("v6.5.0 regression: TextEngrave did not emit initial rapid XY move");

                // 17c. Mirror HoleCircle (arc), TextEngrave (mirrorY), and associative Chamfer45
                PartProject mp = new PartProject();
                CamOperation hc = CamOperation.CreateDefault(CamOpKind.HoleCircle);
                hc.FullCircle = false; hc.CircleCount = 3; hc.StartAngleDeg = 0.0; hc.StepAngleDeg = 30.0;
                mp.AddOperation(hc);
                CamOperation hcMx = mp.MirrorOperation(0, true, false);
                if (Math.Abs(hcMx.StartAngleDeg - 180.0) > 1e-3 || Math.Abs(hcMx.StepAngleDeg - (-30.0)) > 1e-3)
                    throw new InvalidOperationException("v6.5.0 regression: MirrorX HoleCircle arc mismatch (start=" + hcMx.StartAngleDeg + ", step=" + hcMx.StepAngleDeg + ")");

                CamOperation teM = CamOperation.CreateDefault(CamOpKind.TextEngrave);
                teM.TextAngleDeg = 0.0; teM.TextMirrorX = false;
                mp.AddOperation(teM);
                CamOperation teMy = mp.MirrorOperation(mp.Operations.IndexOf(teM), false, true);
                if (!teMy.TextMirrorX || Math.Abs(teMy.TextAngleDeg - 180.0) > 1e-3)
                    throw new InvalidOperationException("v6.5.0 regression: MirrorY TextEngrave mismatch (mirrorX=" + teMy.TextMirrorX + ", angle=" + teMy.TextAngleDeg + ")");

                CamOperation pBase = CamOperation.CreateDefault(CamOpKind.RectPocket);
                pBase.OffsetX = 20.0; pBase.OffsetY = 0.0;
                mp.AddOperation(pBase);
                CamOperation chAssoc = mp.CreateAssociativeChamfer(pBase.Id, 1.0);
                CamOperation chMir = mp.MirrorOperation(mp.Operations.IndexOf(chAssoc), true, false);
                if (chMir.ParentOpId != -1 || Math.Abs(chMir.OffsetX - (-20.0)) > 1e-3)
                    throw new InvalidOperationException("v6.5.0 regression: Mirroring associative chamfer reverted OffsetX=" + chMir.OffsetX);

                // 17d. PartProject.CopyFrom preserves nextOpId > max(Id)
                PartProject dst = new PartProject();
                PartProject srcId = new PartProject();
                CamOperation highId = CamOperation.CreateDefault(CamOpKind.HoleSingle);
                highId.Id = 42;
                srcId.AddOperation(highId);
                dst.CopyFrom(srcId);
                CamOperation nextOp = CamOperation.CreateDefault(CamOpKind.HoleSingle);
                dst.AddOperation(nextOp);
                if (nextOp.Id <= 42)
                    throw new InvalidOperationException("v6.5.0 regression: CopyFrom did not advance nextOpId (got Id=" + nextOp.Id + ")");

                // 17e. PreFlightChecker DEPTH_THROUGH beyond Thickness+StockBottomZ+0.5 must be Error
                PartProject pfDeep = new PartProject();
                pfDeep.Workpiece.Thickness = 10.0; pfDeep.Workpiece.StockBottomZ = 1.0;
                CamOperation deepOp = CamOperation.CreateDefault(CamOpKind.HoleSingle);
                deepOp.StartZ = 0.0; deepOp.Depth = 15.0;
                pfDeep.AddOperation(deepOp);
                List<PreFlightIssue> deepIssues = PreFlightChecker.Check(pfDeep, null);
                bool foundDepthErr = false;
                for (int i = 0; i < deepIssues.Count; i++)
                    if (deepIssues[i].Code == "DEPTH_THROUGH" && deepIssues[i].Severity == PreFlightSeverity.Error) foundDepthErr = true;
                if (!foundDepthErr)
                    throw new InvalidOperationException("v6.5.0 regression: DEPTH_THROUGH > Thickness+StockBottomZ+0.5 should have Error severity");

                // 17f. Security regression: G-code comment injection via CR/LF/control chars in Name and EngraveText (.ncproj round-trip)
                PartProject injProj = new PartProject();
                injProj.Workpiece.Thickness = 20.0;
                CamOperation injOp1 = CamOperation.CreateDefault(CamOpKind.RectPocket);
                injOp1.Name = "Pocket\r\nG0 Z-50\nM3 S24000\tOK";
                injProj.AddOperation(injOp1);
                CamOperation injOp2 = CamOperation.CreateDefault(CamOpKind.TextEngrave);
                injOp2.EngraveText = "AB\r\nG0 X999 Z-99\nG1 Y50";
                injOp2.StartZ = 0.0; injOp2.Depth = 0.2; injOp2.SafeZ = 10.0;
                injProj.AddOperation(injOp2);
                string ncprojInj = ProjectSerializer.SerializeToString(injProj, null);
                PartProject loadedInj = ProjectSerializer.DeserializeFromString(ncprojInj, null);
                CamGenResult injRes = CamProjectGenerator.Generate(loadedInj, null, null);
                string[] injLines = (injRes.GCode ?? "").Split(new string[] { "\r\n", "\n" }, StringSplitOptions.None);
                for (int li = 0; li < injLines.Length; li++)
                {
                    string ln = injLines[li].TrimStart();
                    if (ln.StartsWith("G0 Z-50") || ln.StartsWith("M3 S24000") || ln.StartsWith("G0 X999") || ln.StartsWith("G1 Y50"))
                        throw new InvalidOperationException("Security regression: G-code injection via CR/LF escaped comment line: " + ln);
                }
                if (injRes.GCode.IndexOf("OP 1: Pocket", StringComparison.Ordinal) < 0 || injRes.GCode.IndexOf("TEXT ENGRAVE \"AB", StringComparison.Ordinal) < 0)
                    throw new InvalidOperationException("Security regression: legitimate operation name / engraving text missing from G-code comment");

                // 17g. Security regression: ProjectSerializer bounds OpCount/ContourVertCount and rejects NaN/Infinity
                string badProj =
                    "[Project]\r\nOpCount=999999999\r\n" +
                    "[Workpiece]\r\nWidthX=NaN\r\nLengthY=Infinity\r\nThickness=10\r\n" +
                    "[Op_0]\r\nKind=7\r\nDepth=-Infinity\r\nContourClosed=1\r\nContourVertCount=999999999\r\nV_0=NaN;Infinity;NaN\r\nV_1=10;20;0.5\r\n";
                PartProject safeProj = ProjectSerializer.DeserializeFromString(badProj, null);
                if (double.IsNaN(safeProj.Workpiece.WidthX) || double.IsInfinity(safeProj.Workpiece.LengthY))
                    throw new InvalidOperationException("Security regression: ProjectSerializer accepted NaN/Infinity workpiece dimensions");
                if (safeProj.Operations.Count != 1)
                    throw new InvalidOperationException("Security regression: ProjectSerializer OpCount clamping broke valid op loading");
                if (double.IsNaN(safeProj.Operations[0].Depth) || double.IsInfinity(safeProj.Operations[0].Depth))
                    throw new InvalidOperationException("Security regression: ProjectSerializer accepted Infinity depth");
                if (safeProj.Operations[0].Contour == null || safeProj.Operations[0].Contour.Vertices.Count != 2)
                    throw new InvalidOperationException("Security regression: ProjectSerializer ContourVertCount clamping failed");
                ContourVertex cv0 = safeProj.Operations[0].Contour.Vertices[0];
                if (double.IsNaN(cv0.X) || double.IsInfinity(cv0.Y) || double.IsNaN(cv0.Bulge))
                    throw new InvalidOperationException("Security regression: ProjectSerializer accepted NaN/Infinity contour vertex");

                // 17h. Security regression: DxfImporter rejects NaN/Infinity coordinates
                string nanDxf =
                    "0\nSECTION\n2\nENTITIES\n" +
                    "0\nLINE\n8\n0\n10\nNaN\n20\n0\n11\n10\n21\nInfinity\n" +
                    "0\nLINE\n8\n0\n10\n0\n20\n0\n11\n20\n21\n0\n" +
                    "0\nENDSEC\n0\nEOF\n";
                DxfImportResult nanRes = DxfImporter.ParseText(nanDxf, false);
                if (nanRes.Success && (double.IsNaN(nanRes.MinX) || double.IsInfinity(nanRes.MaxY)))
                    throw new InvalidOperationException("Security regression: DxfImporter produced NaN/Infinity bounds");

                // 17i. Security regression: SetupSheetExporter escapes single quotes and HTML metacharacters
                PartProject xssProj = new PartProject();
                CamOperation xssOp = CamOperation.CreateDefault(CamOpKind.RectPocket);
                xssOp.Name = "<img src=x onerror='alert(1)'>";
                xssProj.AddOperation(xssOp);
                string xssHtml = SetupSheetExporter.BuildHtmlSheet(xssProj, CamProjectGenerator.Generate(xssProj, null, null));
                if (xssHtml.Contains("<img src=x") || xssHtml.Contains("'alert(1)'"))
                    throw new InvalidOperationException("Security regression: SetupSheetExporter failed to escape HTML/quotes");
                if (!xssHtml.Contains("&#39;alert(1)&#39;"))
                    throw new InvalidOperationException("Security regression: SetupSheetExporter must escape single quotes as &#39;");

                // 17j. Security regression: ScanForm.SanitizeCsvField neutralizes CSV formula injection (CWE-1236)
                string csvFormula = ScanForm.SanitizeCsvField("=cmd|' /C calc'!A0");
                if (!csvFormula.StartsWith("'="))
                    throw new InvalidOperationException("Security regression: SanitizeCsvField did not neutralize leading '='");
                if (!ScanForm.SanitizeCsvField("+1+1").StartsWith("'+") || !ScanForm.SanitizeCsvField("@SUM(A1)").StartsWith("'@"))
                    throw new InvalidOperationException("Security regression: SanitizeCsvField did not neutralize leading '+'/'@'");
                if (ScanForm.SanitizeCsvField("Circle_1") != "Circle_1")
                    throw new InvalidOperationException("Security regression: SanitizeCsvField altered safe feature name");

                // 17k. Security regression: HTA/HTML setStatus XSS hardening & saveDirectHta filename sanitization
                string htaPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "NcStudio_Probe_Generator.hta");
                string htmlPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "NcStudio_Probe_Generator.html");
                string[] webFiles = new string[] { htaPath, htmlPath };
                for (int wi = 0; wi < webFiles.Length; wi++)
                {
                    if (!File.Exists(webFiles[wi])) continue;
                    string webText = File.ReadAllText(webFiles[wi]);
                    if (webText.Contains(".innerHTML = msg"))
                        throw new InvalidOperationException("Security regression: setStatus still uses innerHTML in " + Path.GetFileName(webFiles[wi]));
                    if (!webText.Contains("textContent") || !webText.Contains("innerText"))
                        throw new InvalidOperationException("Security regression: setStatus missing textContent/innerText in " + Path.GetFileName(webFiles[wi]));
                    if (!webText.Contains("indexOf('..')") || !webText.Contains("/\\.nc$/i"))
                        throw new InvalidOperationException("Security regression: saveDirectHta missing traversal/.nc checks in " + Path.GetFileName(webFiles[wi]));
                }

                // 17l. Security regression: NcProbeBridge.cpp pipe ACL, remote client reject, LOAD/ALARM hardening
                string cppPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "src", "NcProbeBridge.cpp");
                if (File.Exists(cppPath))
                {
                    string cppText = File.ReadAllText(cppPath);
                    if (!cppText.Contains("PIPE_REJECT_REMOTE_CLIENTS") || !cppText.Contains("ConvertStringSecurityDescriptorToSecurityDescriptorA"))
                        throw new InvalidOperationException("Security regression: NcProbeBridge.cpp missing pipe DACL or PIPE_REJECT_REMOTE_CLIENTS");
                    if (!cppText.Contains("ERR BAD_PATH") || !cppText.Contains("c < 32 || c == 127"))
                        throw new InvalidOperationException("Security regression: NcProbeBridge.cpp missing LOAD path validation or ALARM sanitization");
                }

                // 17m. Security regression: SanitizeFileNameInDir containment & SendPipeCmd SQOS/write check
                string safeRoot = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "ncs_sec_test"));
                string pTrav = UnifiedWorkspaceForm.SanitizeFileNameInDir(safeRoot, "..\\..\\evil.nc", "fallback.nc");
                if (!pTrav.StartsWith(safeRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || Path.GetFileName(pTrav) != "evil.nc")
                    throw new InvalidOperationException("Security regression: SanitizeFileNameInDir failed to strip traversal: " + pTrav);
                string pDots = UnifiedWorkspaceForm.SanitizeFileNameInDir(safeRoot, "..", "fallback.nc");
                if (Path.GetFileName(pDots) != "fallback.nc")
                    throw new InvalidOperationException("Security regression: SanitizeFileNameInDir did not fallback on '..'");
                string pNorm = UnifiedWorkspaceForm.SanitizeFileNameInDir(safeRoot, "tool_1.nc", "fallback.nc");
                if (Path.GetFileName(pNorm) != "tool_1.nc")
                    throw new InvalidOperationException("Security regression: SanitizeFileNameInDir altered valid filename");

                // 17n. Security regression: FmtM NaN/Inf guard, VerifyGCodeText control/NaN rejection, GenerateHoles bounds
                if (CamProjectGenerator.FmtM(double.NaN) != "0" ||
                    CamProjectGenerator.FmtM(double.PositiveInfinity) != "0" ||
                    CamProjectGenerator.FmtM(double.NegativeInfinity) != "0")
                    throw new InvalidOperationException("Security regression: FmtM must map NaN/Infinity to 0");
                string vErr;
                if (CamProjectGenerator.VerifyGCodeText("G90 G17\nG00 X0\x07 Y0\nM30\n", out vErr))
                    throw new InvalidOperationException("Security regression: VerifyGCodeText must reject ASCII control chars");
                if (CamProjectGenerator.VerifyGCodeText("G90 G17\nG00 XNAN Y0\nM30\n", out vErr))
                    throw new InvalidOperationException("Security regression: VerifyGCodeText must reject NAN token");
                if (CamProjectGenerator.VerifyGCodeText("G90 G17\nG00 XInfinity Y0\nM30\n", out vErr))
                    throw new InvalidOperationException("Security regression: VerifyGCodeText must reject INFINITY token");
                if (!CamProjectGenerator.VerifyGCodeText("G90 G17\nG00 X0 Y0\nM30\n", out vErr))
                    throw new InvalidOperationException("Security regression: VerifyGCodeText rejected valid G-code: " + vErr);

                PartProject holeGridProj = new PartProject();
                CamOperation bigGrid = new CamOperation();
                bigGrid.Kind = CamOpKind.HoleGrid;
                bigGrid.CountX = 201; bigGrid.CountY = 1; bigGrid.StepX = 10; bigGrid.HoleD = 10; bigGrid.ToolD = 6; bigGrid.Depth = 5;
                holeGridProj.Operations.Clear();
                holeGridProj.Operations.Add(bigGrid);
                if (!CamProjectGenerator.Generate(holeGridProj, null, null).GCode.Contains("' ERROR:"))
                    throw new InvalidOperationException("Security regression: HoleGrid CountX > 200 must return ERROR");

                CamOperation bigCircle = new CamOperation();
                bigCircle.Kind = CamOpKind.HoleCircle;
                bigCircle.CircleCount = 361; bigCircle.CircleDiameter = 50; bigCircle.HoleD = 10; bigCircle.ToolD = 6; bigCircle.Depth = 5;
                holeGridProj.Operations.Clear();
                holeGridProj.Operations.Add(bigCircle);
                if (!CamProjectGenerator.Generate(holeGridProj, null, null).GCode.Contains("' ERROR:"))
                    throw new InvalidOperationException("Security regression: HoleCircle CircleCount > 360 must return ERROR");

                CamOperation bigPeck = new CamOperation();
                bigPeck.Kind = CamOpKind.HoleSingle;
                bigPeck.HoleMode = 1; bigPeck.HoleD = 6; bigPeck.ToolD = 6; bigPeck.Depth = 600; bigPeck.PeckZ = 0.1;
                holeGridProj.Operations.Clear();
                holeGridProj.Operations.Add(bigPeck);
                if (!CamProjectGenerator.Generate(holeGridProj, null, null).GCode.Contains("' ERROR:"))
                    throw new InvalidOperationException("Security regression: Peck drill > 5000 passes must return ERROR");
            }
        }

        // =========================================================================
        // 4k. v6.6.0 Math, Probing Macros, CMM & CAM Audit Regression Tests
        // =========================================================================
        private static void TestV660MathAndCamAudit(MainForm main, UnifiedWorkspaceForm ws, MillForm mill)
        {
            // 1. Validate all 29 probe_macros/*.nc: G904 signs, no parens/%, no banned G-codes
            string macroDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "probe_macros");
            if (Directory.Exists(macroDir))
            {
                string[] files = Directory.GetFiles(macroDir, "*.nc");
                if (files.Length < 29)
                    throw new InvalidOperationException("v6.6.0: expected >= 29 probe macros, found " + files.Length);
                for (int fi = 0; fi < files.Length; fi++)
                {
                    string name = Path.GetFileName(files[fi]);
                    string txt = File.ReadAllText(files[fi], Encoding.ASCII);
                    if (txt.Contains("%") || txt.Contains("G40") || txt.Contains("G49") || txt.Contains("G80") || txt.Contains("G81") || txt.Contains("G83"))
                        throw new InvalidOperationException("v6.6.0: forbidden G-code or % in " + name);
                    if (name == "25_Surface_Z_Minus.nc" || name == "26_Outer_Center_Workpiece_XYZ.nc" ||
                        name == "27_Outer_Corner_3D_X-Y-Z.nc" || name == "28_Align_Z_Along_X.nc" || name == "29_Align_Z_Along_Y.nc")
                    {
                        if (txt.Contains("G904 Z=#13") || !txt.Contains("G904 Z=-#13"))
                            throw new InvalidOperationException("v6.6.0: inverted Z probe sign in " + name);
                    }
                    if (name == "13_Inner_Center_X.nc" || name == "15_Inner_Center_Hole_XY.nc" ||
                        name == "19_Measure_Width_X.nc" || name == "21_Circle_3Pt_Y+.nc" || name == "22_Circle_3Pt_Y-.nc")
                    {
                        if (!txt.Contains("G904 X=-#3"))
                            throw new InvalidOperationException("v6.6.0: missing negative X probe in " + name);
                    }
                    if (name == "14_Inner_Center_Y.nc" || name == "20_Measure_Width_Y.nc" || name == "22_Circle_3Pt_Y-.nc")
                    {
                        if (!txt.Contains("G904 Y=-#3"))
                            throw new InvalidOperationException("v6.6.0: missing negative Y probe in " + name);
                    }
                    if (name == "16_Outer_Center_X.nc" || name == "18_Outer_Center_Workpiece_XY.nc")
                    {
                        if (!txt.Contains("G904 X=#3") || !txt.Contains("G904 X=-#3"))
                            throw new InvalidOperationException("v6.6.0: outer X center must probe both +X and -X in " + name);
                    }
                    if (name == "17_Outer_Center_Y.nc" || name == "18_Outer_Center_Workpiece_XY.nc")
                    {
                        if (!txt.Contains("G904 Y=#3") || !txt.Contains("G904 Y=-#3"))
                            throw new InvalidOperationException("v6.6.0: outer Y center must probe both +Y and -Y in " + name);
                    }
                }
            }

            // 2. Verify meas_x / meas_y buttons exist in MainForm
            List<Button> mainBtns = new List<Button>();
            CollectControlsOfType<Button>(main, mainBtns);
            bool foundMeasX = false, foundMeasY = false;
            for (int i = 0; i < mainBtns.Count; i++)
            {
                string t = mainBtns[i].Text ?? "";
                if (t.Contains("Замер") && t.Contains("X")) foundMeasX = true;
                if (t.Contains("Замер") && t.Contains("Y")) foundMeasY = true;
            }
            if (!foundMeasX || !foundMeasY)
                throw new InvalidOperationException("v6.6.0: missing meas_x/meas_y buttons in MainForm (X=" + foundMeasX + ", Y=" + foundMeasY + ")");

            // 3. Radial ball-radius compensation on off-center 4-point hole probe (D=10, ball D=4 -> r=2, offset dy=2)
            {
                double R = 5.0, rBall = 2.0, rEff = R - rBall; // 3.0
                double dy = 2.0; // off-center Y probe line
                double dxOff = Math.Sqrt(rEff * rEff - dy * dy);
                double dPlus = Math.Sqrt(rEff * rEff); // centered on X=0
                List<ScanPoint> pts = new List<ScanPoint>();
                // Simulate ScanForm storing axially-compensated points WITH CompBallR=rBall
                pts.Add(new ScanPoint("A4-X-", -dxOff - rBall, dy, 0, 10, "X-", rBall));
                pts.Add(new ScanPoint("A4-X+",  dxOff + rBall, dy, 0, 10, "X+", rBall));
                pts.Add(new ScanPoint("A4-Y-", 0, -dPlus - rBall, 0, 10, "Y-", rBall));
                pts.Add(new ScanPoint("A4-Y+", 0,  dPlus + rBall, 0, 10, "Y+", rBall));

                MeasuredFeature mf = new MeasuredFeature(10, "Hole", 0, true);
                mf.Recalculate(pts);
                if (!mf.Valid || Math.Abs(mf.Diameter - 10.0) > 0.02 || Math.Abs(mf.CenterX) > 0.02 || Math.Abs(mf.CenterY) > 0.02)
                    throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                        "v6.6.0: radial ball compensation failed: expected D=10.0 @(0,0), got D={0:0.000} @({1:0.000},{2:0.000})",
                        mf.Diameter, mf.CenterX, mf.CenterY));
            }

            // 4. LSQ plane fit for Kind==2 (tilted plane Z = 0.02*x - 0.01*y + 5.0 -> flatness ~ 0)
            {
                List<ScanPoint> pPts = new List<ScanPoint>();
                double[] xs = new double[] { 0, 100, 100, 0 };
                double[] ys = new double[] { 0, 0, 100, 100 };
                for (int i = 0; i < 4; i++)
                    pPts.Add(new ScanPoint("Z" + i, xs[i], ys[i], 0.02 * xs[i] - 0.01 * ys[i] + 5.0, 20, "Z-"));
                MeasuredFeature pf = new MeasuredFeature(20, "Plane", 2, false);
                pf.Recalculate(pPts);
                if (!pf.Valid || pf.MaxErr > 0.01 || Math.Abs(pf.PlaneTiltXDeg - (Math.Atan(0.02) * 180.0 / Math.PI)) > 0.05)
                    throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                        "v6.6.0: LSQ plane fit failed: flatness={0:0.0000}, tiltX={1:0.000}", pf.MaxErr, pf.PlaneTiltXDeg));
            }

            // 5. GenerateRectPocket roughing rings must NOT gouge rounded corners (CornerRadius=10, ToolD=6 -> rPath=7)
            {
                PartProject rp = new PartProject();
                CamOperation pkt = CamOperation.CreateDefault(CamOpKind.RectPocket);
                pkt.WidthX = 40.0; pkt.WidthY = 40.0; pkt.CornerRadius = 10.0;
                pkt.ToolD = 6.0; pkt.Depth = 2.0; pkt.PassZ = 2.0;
                pkt.FinishWall = true; pkt.FinishAllowance = 0.2; pkt.UseG02G03 = true;
                rp.AddOperation(pkt);
                CamGenResult rpRes = CamProjectGenerator.Generate(rp, null, null);
                if (rpRes.HasError)
                    throw new InvalidOperationException("v6.6.0: rounded pocket failed: " + rpRes.ErrorSummary);
                // Corner arc center in top-right quadrant: (+10, +10), max allowed tool-center distance from arc center = 10 - 3 = 7.0
                for (int i = 0; i < rpRes.PreviewSegs.Count; i++)
                {
                    ToolpathSeg s = rpRes.PreviewSegs[i];
                    if (s.Kind != 1) continue;
                    double px = Math.Abs(s.X2), py = Math.Abs(s.Y2);
                    if (px > 10.0 && py > 10.0)
                    {
                        double dist = Math.Sqrt((px - 10.0) * (px - 10.0) + (py - 10.0) * (py - 10.0));
                        if (dist > 7.15)
                            throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                                "v6.6.0: RectPocket roughing gouged rounded corner! dist={0:0.000} > 7.0 at ({1:0.00},{2:0.00})",
                                dist, s.X2, s.Y2));
                    }
                }
            }

            // 6. Associative chamfer on Contour (ChamferGeom=5, ParentOpId>0) uses op.Contour
            {
                PartProject cp = new PartProject();
                CamOperation cOp = CamOperation.CreateDefault(CamOpKind.Contour);
                cOp.Contour = new ContourPath();
                cOp.Contour.Closed = true;
                cOp.Contour.Vertices.Add(new ContourVertex(-15, -10, 0));
                cOp.Contour.Vertices.Add(new ContourVertex(15, -10, 0));
                cOp.Contour.Vertices.Add(new ContourVertex(15, 10, 0));
                cOp.Contour.Vertices.Add(new ContourVertex(-15, 10, 0));
                cp.AddOperation(cOp);
                CamOperation ch = cp.CreateAssociativeChamfer(cOp.Id, 1.0);
                if (ch == null || ch.ChamferGeom != 5)
                    throw new InvalidOperationException("v6.6.0: associative chamfer on Contour did not set ChamferGeom=5");
                CamGenResult cRes = CamProjectGenerator.Generate(cp, null, null);
                if (cRes.GCode.Contains("NO SCAN CONTOUR") || cRes.HasError)
                    throw new InvalidOperationException("v6.6.0: associative chamfer on Contour failed with NO SCAN CONTOUR");
            }

            // 7. ComputeOffsetContour round join on sharp convex outer corner (30 deg tip must NOT clip inside offset)
            {
                List<ScanPoint> tri = new List<ScanPoint>();
                tri.Add(new ScanPoint("0", 0, 0, 0));
                tri.Add(new ScanPoint("1", 40, 0, 0));
                tri.Add(new ScanPoint("2", 20, 10, 0));
                // Acute 26.5° corners at (0,0) and (40,0)
                List<PointF> off = CamProjectGenerator.ComputeOffsetContour(tri, true, 0, 3.0);
                if (off.Count < 4)
                    throw new InvalidOperationException("v6.6.0: ComputeOffsetContour round join produced too few vertices: " + off.Count);
                // Every offset vertex around sharp corner (0,0) must be >= 2.9 mm from (0,0)
                for (int i = 0; i < off.Count; i++)
                {
                    double d0 = Math.Sqrt(off[i].X * off[i].X + off[i].Y * off[i].Y);
                    if (d0 < 2.8)
                        throw new InvalidOperationException("v6.6.0: ComputeOffsetContour clipped convex corner inside offset: d=" + d0);
                }
            }

            // 8. Spindle RPM change between consecutive ops emits new M3 S<rpm>
            {
                PartProject sp = new PartProject();
                CamOperation o1 = CamOperation.CreateDefault(CamOpKind.HoleSingle);
                o1.ToolD = 6.0; o1.HoleD = 12.0; o1.SpindleRpm = 18000; o1.PauseOnToolChange = false;
                CamOperation o2 = CamOperation.CreateDefault(CamOpKind.HoleSingle);
                o2.ToolD = 6.0; o2.HoleD = 14.0; o2.SpindleRpm = 8000; o2.PauseOnToolChange = false;
                sp.AddOperation(o1);
                sp.AddOperation(o2);
                CamGenResult spRes = CamProjectGenerator.Generate(sp, null, null);
                if (!spRes.GCode.Contains("M3 S18000") || !spRes.GCode.Contains("M3 S8000"))
                    throw new InvalidOperationException("v6.6.0: missing M3 S8000 when SpindleRpm changed between ops");
            }

            // 9. Bulge preserved on micro-duplicate vertex removal
            {
                ContourPath bp = new ContourPath();
                bp.Closed = true;
                bp.Vertices.Add(new ContourVertex(0, 0, 0.0));
                bp.Vertices.Add(new ContourVertex(0.00001, 0, 0.75));
                bp.Vertices.Add(new ContourVertex(10, 0, 0.0));
                bp.Vertices.Add(new ContourVertex(10, 10, 0.0));
                bp.StripDuplicateVertices(1e-4);
                if (bp.Vertices.Count != 3 || Math.Abs(bp.Vertices[0].Bulge - 0.75) > 1e-4)
                    throw new InvalidOperationException("v6.6.0: StripDuplicateVertices dropped outgoing Bulge");
            }
        }

        // =========================================================================
        // 4l. v7.0.0 Full Roadmap Feature Tests (P1-P3)
        // =========================================================================
        private static void TestV700RoadmapFeatures(MainForm main, UnifiedWorkspaceForm ws, MillForm mill)
        {
            WorkpieceSpec wp = new WorkpieceSpec();
            wp.WidthX = 100.0; wp.LengthY = 80.0; wp.Thickness = 20.0;

            // P1.1: Adaptive / Trochoidal pocket (strictly inside pocket wall bounds)
            {
                CamOperation troc = CamOperation.CreateDefault(CamOpKind.RectPocket);
                troc.WidthX = 40.0; troc.WidthY = 24.0; troc.CornerRadius = 4.0;
                troc.ToolD = 6.0; troc.Depth = 4.0; troc.PassZ = 2.0;
                troc.PocketStrategy = 1; troc.UseG02G03 = true;
                CamGenResult res = CamProjectGenerator.GenerateSingle(wp, troc, null, null);
                string err = "";
                if (res.HasError || res.ArcMismatchCount != 0 || !res.GCode.Contains("ADAPTIVE TROCHOIDAL") || !CamProjectGenerator.VerifyGCodeText(res.GCode, out err))
                    throw new InvalidOperationException("v7.0.0 P1.1 Adaptive pocket failed: " + res.ErrorSummary + " " + res.LastArcMismatch + " " + err);
                double fxLim = troc.WidthX * 0.5 - troc.ToolD * 0.5 + 0.05;
                double fyLim = troc.WidthY * 0.5 - troc.ToolD * 0.5 + 0.05;
                for (int si = 0; si < res.PreviewSegs.Count; si++)
                {
                    ToolpathSeg sg = res.PreviewSegs[si];
                    if (sg.Kind != 1 && sg.Kind != 3) continue;
                    if (Math.Abs(sg.X2) > fxLim || Math.Abs(sg.Y2) > fyLim)
                        throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                            "v7.0.1 P1.1 Adaptive pocket gouged wall! ({0:0.00},{1:0.00}) exceeds +/-({2:0.00},{3:0.00})",
                            sg.X2, sg.Y2, fxLim, fyLim));
                }
            }

            // P1.2: True G02/G03 arcs on Contour offset (circle with bulge ±1)
            {
                ContourPath circ = new ContourPath();
                circ.Closed = true;
                circ.Vertices.Add(new ContourVertex(-10, 0, 1.0));
                circ.Vertices.Add(new ContourVertex(10, 0, 1.0));
                ContourPath off;
                if (!CamProjectGenerator.TryComputeOffsetContourPath(circ, 0, 3.0, out off) || off.Vertices.Count != 2)
                    throw new InvalidOperationException("v7.0.0 P1.2 TryComputeOffsetContourPath failed on circular contour");
                if (Math.Abs(Math.Abs(off.Vertices[0].X) - 13.0) > 1e-3)
                    throw new InvalidOperationException("v7.0.0 P1.2 offset circle radius mismatch: X=" + off.Vertices[0].X);

                CamOperation cOp = CamOperation.CreateDefault(CamOpKind.Contour);
                cOp.Contour = circ; cOp.CutSide = 0; cOp.ToolD = 6.0; cOp.Depth = 2.0; cOp.PassZ = 2.0; cOp.UseG02G03 = true;
                CamGenResult cRes = CamProjectGenerator.GenerateSingle(wp, cOp, null, null);
                if (cRes.HasError || cRes.ArcMismatchCount != 0 || (!cRes.GCode.Contains("G02") && !cRes.GCode.Contains("G03")))
                    throw new InvalidOperationException("v7.0.0 P1.2 GenerateContour arc offset failed");
            }

            // P1.3: Boss spiral entry + DXF Contour pocket area fill
            {
                CamOperation boss = CamOperation.CreateDefault(CamOpKind.Boss);
                boss.BossShape = 1; boss.HoleD = 20.0; boss.ToolD = 6.0;
                boss.Depth = 4.0; boss.PassZ = 2.0; boss.EntryZ = 2; boss.BossClearMargin = 10.0; boss.UseG02G03 = true;
                CamGenResult bRes = CamProjectGenerator.GenerateSingle(wp, boss, null, null);
                if (bRes.HasError || bRes.ArcMismatchCount != 0)
                    throw new InvalidOperationException("v7.0.0 P1.3 Boss helical entry failed: " + bRes.LastArcMismatch);

                CamOperation dxfPkt = CamOperation.CreateDefault(CamOpKind.Contour);
                dxfPkt.Contour = new ContourPath();
                dxfPkt.Contour.Closed = true;
                dxfPkt.Contour.Vertices.Add(new ContourVertex(-20, -15, 0));
                dxfPkt.Contour.Vertices.Add(new ContourVertex(20, -15, 0));
                dxfPkt.Contour.Vertices.Add(new ContourVertex(20, 15, 0));
                dxfPkt.Contour.Vertices.Add(new ContourVertex(-20, 15, 0));
                dxfPkt.ToolD = 6.0; dxfPkt.Depth = 3.0; dxfPkt.PassZ = 3.0; dxfPkt.ContourPocketFill = true;
                CamGenResult pRes = CamProjectGenerator.GenerateSingle(wp, dxfPkt, null, null);
                if (pRes.HasError || !pRes.GCode.Contains("DXF CONTOUR POCKET FILL"))
                    throw new InvalidOperationException("v7.0.0 P1.3 DXF Contour pocket fill failed");
            }

            // P2.1: StockSimulator heightmap + rapid gouge detection
            {
                PartProject simProj = new PartProject();
                simProj.Workpiece = wp.Clone();
                CamOperation pk = CamOperation.CreateDefault(CamOpKind.RectPocket);
                pk.WidthX = 30.0; pk.WidthY = 20.0; pk.Depth = 4.0; pk.PassZ = 2.0; pk.ToolD = 6.0;
                simProj.AddOperation(pk);
                CamGenResult simGen = CamProjectGenerator.Generate(simProj, null, null);
                using (StockSimulationResult sim = StockSimulator.Simulate(simProj, simGen, 96))
                {
                    if (sim.RemovedVolumeMm3 < 1000.0 || sim.RapidGougeCount != 0)
                        throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                            "v7.0.0 P2.1 StockSimulator unexpected result: vol={0:0.#}, gouges={1}", sim.RemovedVolumeMm3, sim.RapidGougeCount));
                }
                // Inject a rapid move straight through solid stock
                simGen.LocalPreviewSegs.Add(new ToolpathSeg(-40, -30, -5.0, 40, -30, -5.0, 0));
                using (StockSimulationResult simBad = StockSimulator.Simulate(simProj, simGen, 96))
                {
                    if (simBad.RapidGougeCount <= 0)
                        throw new InvalidOperationException("v7.0.0 P2.1 StockSimulator failed to detect injected G00 gouge");
                }
                // Rotated workpiece (25 deg) must use LocalPreviewSegs
                PartProject rotProj = new PartProject();
                rotProj.Workpiece = wp.Clone();
                rotProj.Workpiece.ApplyRotation = true;
                rotProj.Workpiece.AngleDeg = 25.0;
                CamOperation rPk = CamOperation.CreateDefault(CamOpKind.RectPocket);
                rPk.WidthX = 30.0; rPk.WidthY = 20.0; rPk.Depth = 4.0; rPk.PassZ = 2.0; rPk.ToolD = 6.0;
                rotProj.AddOperation(rPk);
                CamGenResult rGen = CamProjectGenerator.Generate(rotProj, null, null);
                using (StockSimulationResult rSim = StockSimulator.Simulate(rotProj, rGen, 96))
                {
                    if (rSim.RemovedVolumeMm3 < 1000.0 || rSim.RapidGougeCount != 0)
                        throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                            "v7.0.1 P2.1 Rotated StockSimulator mismatch: vol={0:0.#}, gouges={1}", rSim.RemovedVolumeMm3, rSim.RapidGougeCount));
                }
            }

            // P2.2: SurfaceAutoLeveler IDW interpolation & G-code splitting
            {
                List<ScanPoint> grid = new List<ScanPoint>();
                grid.Add(new ScanPoint("G0", 0, 0, 0.0, 1, "Z-"));
                grid.Add(new ScanPoint("G1", 50, 0, 0.5, 1, "Z-"));
                grid.Add(new ScanPoint("G2", 0, 50, 0.0, 1, "Z-"));
                grid.Add(new ScanPoint("G3", 50, 50, 0.5, 1, "Z-"));
                double dz0 = SurfaceAutoLeveler.InterpolateZ(grid, 0, 0, 0.0);
                double dz1 = SurfaceAutoLeveler.InterpolateZ(grid, 50, 0, 0.0);
                if (Math.Abs(dz0 - 0.0) > 1e-4 || Math.Abs(dz1 - 0.5) > 1e-4)
                    throw new InvalidOperationException("v7.0.0 P2.2 SurfaceAutoLeveler.InterpolateZ mismatch");
                string gIn = "G90 G17\r\nG00 Z5\r\nG00 X0 Y0\r\nG01 Z-1 F200\r\nG01 X50 Y0 F400\r\nM30\r\n";
                string gOut = SurfaceAutoLeveler.ApplyZMapToGCode(gIn, grid, 10.0);
                string gErr = "";
                if (!gOut.Contains("AUTO-LEVEL Z-MAP APPLIED") || !CamProjectGenerator.VerifyGCodeText(gOut, out gErr))
                    throw new InvalidOperationException("v7.0.0 P2.2 ApplyZMapToGCode invalid: " + gErr);
            }

            // P2.3: 1-click ball calibration math
            {
                double newD = MainForm.ComputeCalibratedBallD(2.0, 20.0, 19.8, 19.8);
                if (Math.Abs(newD - 2.2) > 1e-6)
                    throw new InvalidOperationException("v7.0.0 P2.3 ComputeCalibratedBallD expected 2.2, got " + newD);
            }

            // P3.1: V-Carving (TextEngrave + Contour)
            {
                CamOperation vt = CamOperation.CreateDefault(CamOpKind.TextEngrave);
                vt.EngraveText = "V"; vt.VCarveEnabled = true; vt.VCarveAngleDeg = 60.0; vt.Depth = 1.0; vt.PassZ = 1.0;
                CamGenResult vtRes = CamProjectGenerator.GenerateSingle(wp, vt, null, null);
                if (vtRes.HasError) throw new InvalidOperationException("v7.0.0 P3.1 V-Carve text failed");
                for (int si = 0; si < vtRes.PreviewSegs.Count; si++)
                {
                    ToolpathSeg sg = vtRes.PreviewSegs[si];
                    if (sg.Kind == 3 && Math.Abs(sg.X1 - sg.X2) < 1e-4 && Math.Abs(sg.Y1 - sg.Y2) < 1e-4 && sg.Z2 < -0.5)
                        throw new InvalidOperationException("v7.0.1 P3.1 V-Carve text plunged vertically to Z=" + sg.Z2);
                }

                CamOperation vc = CamOperation.CreateDefault(CamOpKind.Contour);
                vc.Contour = new ContourPath();
                vc.Contour.Closed = true;
                vc.Contour.Vertices.Add(new ContourVertex(-12, -8, 0));
                vc.Contour.Vertices.Add(new ContourVertex(12, -8, 0));
                vc.Contour.Vertices.Add(new ContourVertex(12, 8, 0));
                vc.Contour.Vertices.Add(new ContourVertex(-12, 8, 0));
                vc.VCarveEnabled = true; vc.VCarveAngleDeg = 60.0; vc.Depth = 2.0;
                CamGenResult vcRes = CamProjectGenerator.GenerateSingle(wp, vc, null, null);
                if (vcRes.HasError || !vcRes.GCode.Contains("V-CARVE CONTOUR"))
                    throw new InvalidOperationException("v7.0.0 P3.1 V-Carve contour failed");
            }

            // P3.2: Thread Milling (HoleMode=2) + Drill Dwell (G04 P300)
            {
                CamOperation tm = CamOperation.CreateDefault(CamOpKind.HoleSingle);
                tm.HoleMode = 2; tm.HoleD = 12.0; tm.ToolD = 6.0; tm.Depth = 6.0; tm.ThreadPitch = 1.5; tm.UseG02G03 = true;
                CamGenResult tmRes = CamProjectGenerator.GenerateSingle(wp, tm, null, null);
                if (tmRes.HasError || tmRes.ArcMismatchCount != 0 || !tmRes.GCode.Contains("THREAD MILL") || !tmRes.GCode.Contains("G03"))
                    throw new InvalidOperationException("v7.0.0 P3.2 ThreadMill RH failed: " + tmRes.ErrorSummary + " " + tmRes.LastArcMismatch);

                CamOperation tmLh = CamOperation.CreateDefault(CamOpKind.HoleSingle);
                tmLh.HoleMode = 2; tmLh.HoleD = 12.0; tmLh.ToolD = 6.0; tmLh.Depth = 6.0; tmLh.ThreadPitch = 1.5; tmLh.ThreadRightHand = false; tmLh.UseG02G03 = true;
                CamGenResult tmLhRes = CamProjectGenerator.GenerateSingle(wp, tmLh, null, null);
                if (tmLhRes.HasError || tmLhRes.ArcMismatchCount != 0 || !tmLhRes.GCode.Contains("LH") || !tmLhRes.GCode.Contains("G02"))
                    throw new InvalidOperationException("v7.0.1 P3.2 ThreadMill LH failed: " + tmLhRes.ErrorSummary + " " + tmLhRes.LastArcMismatch);

                CamOperation dw = CamOperation.CreateDefault(CamOpKind.HoleSingle);
                dw.HoleMode = 1; dw.HoleD = 6.0; dw.ToolD = 6.0; dw.Depth = 4.0; dw.PeckZ = 4.0; dw.DwellMs = 300;
                CamGenResult dwRes = CamProjectGenerator.GenerateSingle(wp, dw, null, null);
                if (dwRes.HasError || !dwRes.GCode.Contains("G04 P300"))
                    throw new InvalidOperationException("v7.0.0 P3.2 Drill dwell G04 P300 missing");
            }

            // P3.3: Extended Speeds & Feeds + ProjectSerializer round-trip
            {
                SpeedsFeedsResult ss = SpeedsFeedsCalculator.Calculate(5, 6.0, 4, 18000, 40.0, 1, 0); // Stainless, Coated, Hobby
                SpeedsFeedsResult alu = SpeedsFeedsCalculator.Calculate(0, 6.0, 2, 18000, 50.0, 0, 2); // Alu, Carbide, Industrial
                if (ss.SpindleRpm >= alu.SpindleRpm || ss.PassZ >= alu.PassZ)
                    throw new InvalidOperationException("v7.0.0 P3.3 SpeedsFeeds extended DB ordering invalid");

                PartProject serP = new PartProject();
                serP.EnableSurfaceAutoLevel = true;
                CamOperation serOp = CamOperation.CreateDefault(CamOpKind.RectPocket);
                serOp.PocketStrategy = 1; serOp.ContourPocketFill = true;
                serOp.ThreadPitch = 1.75; serOp.DwellMs = 450;
                serOp.VCarveEnabled = true; serOp.VCarveAngleDeg = 90.0;
                serP.AddOperation(serOp);
                string txt = ProjectSerializer.SerializeToString(serP, null);
                PartProject loadP = ProjectSerializer.DeserializeFromString(txt, null);
                if (!loadP.EnableSurfaceAutoLevel || loadP.Operations[0].PocketStrategy != 1 ||
                    !loadP.Operations[0].ContourPocketFill || Math.Abs(loadP.Operations[0].ThreadPitch - 1.75) > 1e-4 ||
                    loadP.Operations[0].DwellMs != 450 || !loadP.Operations[0].VCarveEnabled ||
                    Math.Abs(loadP.Operations[0].VCarveAngleDeg - 90.0) > 1e-3)
                {
                    throw new InvalidOperationException("v7.0.0 P3.3 ProjectSerializer round-trip failed for v7 fields");
                }
            }

            // v7.0.2 deep-audit checks
            {
                // 1. Vertical adaptive pocket bounds + ArcMismatchCount==0
                CamOperation vtroc = CamOperation.CreateDefault(CamOpKind.RectPocket);
                vtroc.WidthX = 20.0; vtroc.WidthY = 40.0; vtroc.CornerRadius = 3.0;
                vtroc.ToolD = 6.0; vtroc.Depth = 2.0; vtroc.PassZ = 2.0;
                vtroc.PocketStrategy = 1; vtroc.UseG02G03 = true;
                CamGenResult vtRes = CamProjectGenerator.GenerateSingle(wp, vtroc, null, null);
                if (vtRes.HasError || vtRes.ArcMismatchCount != 0)
                    throw new InvalidOperationException("v7.0.2: vertical adaptive pocket failed: " + vtRes.LastArcMismatch);
                for (int si = 0; si < vtRes.PreviewSegs.Count; si++)
                {
                    ToolpathSeg sg = vtRes.PreviewSegs[si];
                    if (sg.Kind != 1 && sg.Kind != 3) continue;
                    if (Math.Abs(sg.X2) > 7.05 || Math.Abs(sg.Y2) > 17.05)
                        throw new InvalidOperationException("v7.0.2: vertical adaptive pocket gouged wall!");
                }

                // 2. BossShape 0 & 2 helical entry (EntryZ=2)
                for (int bs = 0; bs <= 2; bs += 2)
                {
                    CamOperation bOp = CamOperation.CreateDefault(CamOpKind.Boss);
                    bOp.BossShape = bs; bOp.WidthX = 28.0; bOp.WidthY = 18.0;
                    bOp.SlotLength = 28.0; bOp.SlotWidth = 12.0; bOp.ToolD = 6.0;
                    bOp.Depth = 3.0; bOp.PassZ = 3.0; bOp.EntryZ = 2; bOp.BossClearMargin = 8.0; bOp.UseG02G03 = true;
                    CamGenResult bRes = CamProjectGenerator.GenerateSingle(wp, bOp, null, null);
                    if (bRes.HasError || bRes.ArcMismatchCount != 0)
                        throw new InvalidOperationException("v7.0.2: Boss shape=" + bs + " EntryZ=2 failed: " + bRes.LastArcMismatch);
                }

                // 3. SurfaceAutoLeveler patches Z on G03 arc lines
                List<ScanPoint> arcGrid = new List<ScanPoint>();
                arcGrid.Add(new ScanPoint("G0", 0, 0, 0.0, 1, "Z-"));
                arcGrid.Add(new ScanPoint("G1", 10, 0, 0.4, 1, "Z-"));
                arcGrid.Add(new ScanPoint("G2", 0, 10, 0.0, 1, "Z-"));
                string arcIn = "G90 G17\r\nG00 X0 Y0\r\nG03 X10 Y0 Z-1 I5 J0 F300\r\nM30\r\n";
                string arcOut = SurfaceAutoLeveler.ApplyZMapToGCode(arcIn, arcGrid, 10.0);
                string arcErr = "";
                if (!CamProjectGenerator.VerifyGCodeText(arcOut, out arcErr) || arcOut.Contains("Z-1 I5"))
                    throw new InvalidOperationException("v7.0.2: SurfaceAutoLeveler did not adjust Z on G03 arc: " + arcErr);

                // 4. PreFlightChecker catches ThreadMill ToolD >= HoleD
                PartProject pfTm = new PartProject();
                CamOperation badTm = CamOperation.CreateDefault(CamOpKind.HoleSingle);
                badTm.HoleMode = 2; badTm.ThreadInternal = true; badTm.HoleD = 8.0; badTm.ToolD = 8.0;
                pfTm.AddOperation(badTm);
                List<PreFlightIssue> tmIss = PreFlightChecker.Check(pfTm, null);
                bool foundTmErr = false;
                for (int i = 0; i < tmIss.Count; i++)
                    if (tmIss[i].Code == "TOOL_GT_HOLE") foundTmErr = true;
                if (!foundTmErr)
                    throw new InvalidOperationException("v7.0.2: PreFlightChecker missed TOOL_GT_HOLE for ThreadMill");
            }

            // v7.0.3 audit wave 3 checks
            {
                // 1. MirrorOperationGeometryInPlace for ChamferGeom==4 (0<->1 on Y, 2<->3 on X)
                CamOperation eX = CamOperation.CreateDefault(CamOpKind.Chamfer45);
                eX.ChamferGeom = 4; eX.ChamferEdgeDir = 2; // left (-X)
                PartProject.MirrorOperationGeometryInPlace(eX, wp, true, false);
                if (eX.ChamferEdgeDir != 3)
                    throw new InvalidOperationException("v7.0.3: MirrorX ChamferEdgeDir 2->3 failed, got " + eX.ChamferEdgeDir);
                CamOperation eY = CamOperation.CreateDefault(CamOpKind.Chamfer45);
                eY.ChamferGeom = 4; eY.ChamferEdgeDir = 0; // bottom (-Y)
                PartProject.MirrorOperationGeometryInPlace(eY, wp, false, true);
                if (eY.ChamferEdgeDir != 1)
                    throw new InvalidOperationException("v7.0.3: MirrorY ChamferEdgeDir 0->1 failed, got " + eY.ChamferEdgeDir);

                // 2. BuildToolPrograms propagates EnableSurfaceAutoLevel
                PartProject alProj = new PartProject();
                alProj.Workpiece = wp.Clone();
                alProj.EnableSurfaceAutoLevel = true;
                CamOperation alOp = CamOperation.CreateDefault(CamOpKind.Slot);
                alOp.Depth = 2.0; alOp.PassZ = 2.0; alOp.ToolD = 6.0;
                alProj.AddOperation(alOp);
                List<ScanPoint> alGrid = new List<ScanPoint>();
                alGrid.Add(new ScanPoint("G0", -20, -10, 0.0, 1, "Z-"));
                alGrid.Add(new ScanPoint("G1",  20, -10, 0.3, 1, "Z-"));
                alGrid.Add(new ScanPoint("G2",   0,  10, 0.1, 1, "Z-"));
                CamGenResult alRes = CamProjectGenerator.Generate(alProj, null, alGrid);
                if (alRes.ToolPrograms.Count < 1 || !alRes.ToolPrograms[0].GCode.Contains("AUTO-LEVEL Z-MAP APPLIED"))
                    throw new InvalidOperationException("v7.0.3: BuildToolPrograms did not apply EnableSurfaceAutoLevel to tool chunk");

                // 3. TryComputeOffsetContourPath rejects non-tangent corner and accepts tangent stadium
                ContourPath nonTan = new ContourPath();
                nonTan.Closed = true;
                nonTan.Vertices.Add(new ContourVertex(0, 0, 0.0));
                nonTan.Vertices.Add(new ContourVertex(20, 0, 0.5));
                nonTan.Vertices.Add(new ContourVertex(20, 20, 0.0));
                ContourPath ntOff;
                if (CamProjectGenerator.TryComputeOffsetContourPath(nonTan, 0, 3.0, out ntOff))
                    throw new InvalidOperationException("v7.0.3: TryComputeOffsetContourPath should reject non-tangent contour");

                ContourPath stad = new ContourPath();
                stad.Closed = true;
                stad.Vertices.Add(new ContourVertex(-10, -5, 0.0));
                stad.Vertices.Add(new ContourVertex(10, -5, 1.0));
                stad.Vertices.Add(new ContourVertex(10, 5, 0.0));
                stad.Vertices.Add(new ContourVertex(-10, 5, 1.0));
                ContourPath stOff;
                if (!CamProjectGenerator.TryComputeOffsetContourPath(stad, 0, 3.0, out stOff))
                    throw new InvalidOperationException("v7.0.3: TryComputeOffsetContourPath should accept tangent stadium");
            }

            // v7.0.4 audit wave 4 checks
            {
                // 1. DXF LINE with 230=-1 stays in WCS (does NOT negate X)
                string lineWcsDxf =
                    "0\nSECTION\n2\nENTITIES\n" +
                    "0\nLINE\n10\n10\n20\n0\n11\n20\n0\n230\n-1\n" +
                    "0\nENDSEC\n0\nEOF\n";
                DxfImportResult lRes = DxfImporter.ParseText(lineWcsDxf, false);
                if (!lRes.Success || lRes.Contours.Count != 1 || Math.Abs(lRes.Contours[0].Vertices[0].X - 10.0) > 1e-4)
                    throw new InvalidOperationException("v7.0.4: DXF LINE with 230=-1 must stay in WCS");

                // 2. ToolPreset.Deserialize rejects Infinity / NaN
                ToolPreset badTp = ToolPreset.Deserialize("1|Test|0|Infinity|NaN|Infinity|NaN|Infinity|NaN|Infinity|NaN");
                if (badTp == null || double.IsInfinity(badTp.Diameter) || double.IsNaN(badTp.TipDiameter) || double.IsInfinity(badTp.FeedXY))
                    throw new InvalidOperationException("v7.0.4: ToolPreset.Deserialize accepted NaN/Infinity");

                // 3. FastenerHoleHelper accounts for StockBottomZ
                PartProject fp = new PartProject();
                fp.Workpiece.Thickness = 10.0; fp.Workpiece.StockBottomZ = 2.0;
                List<CamOperation> fOps = FastenerHoleHelper.AddFastenerHoles(fp, 0, 2, 0, 0, 0, 0, 3.0);
                if (fOps.Count < 1 || Math.Abs(fOps[0].Depth - 12.5) > 1e-3)
                    throw new InvalidOperationException("v7.0.4: FastenerHoleHelper missed StockBottomZ in throughDepth: " + (fOps.Count > 0 ? fOps[0].Depth : -1));
            }

            // v7.0.6 audit wave 6 checks
            {
                // 1. DxfExporter mirrors Side B (SetupSide=1, FlipAxis=0)
                PartProject dxfSideB = new PartProject();
                dxfSideB.Workpiece = wp.Clone();
                dxfSideB.Workpiece.FlipAxis = 0; // Y -> -Y
                dxfSideB.ActiveSetupSide = 1;
                CamOperation hb = CamOperation.CreateDefault(CamOpKind.HoleSingle);
                hb.OffsetX = 20.0; hb.OffsetY = 15.0; hb.SetupSide = 1; hb.HoleD = 8.0;
                dxfSideB.AddOperation(hb);
                string dxfOut = DxfExporter.BuildDxf(dxfSideB);
                if (!dxfOut.Contains("-15"))
                    throw new InvalidOperationException("v7.0.6: DxfExporter did not mirror Side B Y to -15");

                // 2. HoleGrid & HoleCircle support HoleMode=2 (ThreadMill)
                CamOperation gTm = CamOperation.CreateDefault(CamOpKind.HoleGrid);
                gTm.HoleMode = 2; gTm.CountX = 2; gTm.CountY = 2; gTm.HoleD = 12.0; gTm.ToolD = 6.0; gTm.ThreadPitch = 1.5; gTm.Depth = 4.5; gTm.UseG02G03 = true;
                CamGenResult gTmRes = CamProjectGenerator.GenerateSingle(wp, gTm, null, null);
                if (gTmRes.HasError || gTmRes.ArcMismatchCount != 0 || !gTmRes.GCode.Contains("THREAD MILL N=4"))
                    throw new InvalidOperationException("v7.0.6: HoleGrid ThreadMill failed");

                CamOperation cTm = CamOperation.CreateDefault(CamOpKind.HoleCircle);
                cTm.HoleMode = 2; cTm.CircleCount = 3; cTm.CircleDiameter = 40.0; cTm.HoleD = 12.0; cTm.ToolD = 6.0; cTm.ThreadPitch = 1.5; cTm.Depth = 4.5; cTm.UseG02G03 = true;
                CamGenResult cTmRes = CamProjectGenerator.GenerateSingle(wp, cTm, null, null);
                if (cTmRes.HasError || cTmRes.ArcMismatchCount != 0 || !cTmRes.GCode.Contains("THREAD MILL N=3"))
                    throw new InvalidOperationException("v7.0.6: HoleCircle ThreadMill failed");
            }
        }

        private static void TestV710Polish(MainForm main, UnifiedWorkspaceForm ws, MillForm mill)
        {
            // 1. MillForm round-trip for DwellMs, VCarveAngleDeg, ThreadRightHand
            bool oldAdv = mill.AdvancedExpanded;
            CamOperation savedOp = (ws.Project.Operations.Count > 0) ? ws.Project.Operations[0] : CamOperation.CreateDefault(CamOpKind.HoleSingle);
            mill.AdvancedExpanded = true;
            Application.DoEvents();
            try
            {
                CamOperation op = CamOperation.CreateDefault(CamOpKind.HoleSingle);
                op.HoleMode = 2;
                op.ThreadRightHand = false;
                op.DwellMs = 350;
                op.VCarveAngleDeg = 60.0;
                mill.LoadOperation(op, ws.Project.Workpiece);
                Application.DoEvents();
                mill.FlushPendingEdits();
                if (op.DwellMs != 350)
                    throw new InvalidOperationException("v7.1.0: DwellMs round-trip failed, got " + op.DwellMs);
                if (Math.Abs(op.VCarveAngleDeg - 60.0) > 1e-4)
                    throw new InvalidOperationException("v7.1.0: VCarveAngleDeg round-trip failed, got " + op.VCarveAngleDeg);
                if (op.ThreadRightHand != false)
                    throw new InvalidOperationException("v7.1.0: ThreadRightHand round-trip failed");
            }
            finally
            {
                mill.LoadOperation(savedOp, ws.Project.Workpiece);
                mill.AdvancedExpanded = oldAdv;
                Application.DoEvents();
            }

            // 2. chkAutoLevel sync on SyncWorkpieceToUi()
            bool oldAl = ws.Project.EnableSurfaceAutoLevel;
            try
            {
                ws.Project.EnableSurfaceAutoLevel = true;
                ws.SyncWorkpieceToUi();
                List<CheckBox> cbs = new List<CheckBox>();
                CollectControlsOfType<CheckBox>(ws, cbs);
                CheckBox foundAl = null;
                for (int i = 0; i < cbs.Count; i++)
                    if (cbs[i].Text == "Авто-Z") { foundAl = cbs[i]; break; }
                if (foundAl == null || !foundAl.Checked)
                    throw new InvalidOperationException("v7.1.0: chkAutoLevel did not sync to true in SyncWorkpieceToUi()");

                ws.Project.EnableSurfaceAutoLevel = false;
                ws.SyncWorkpieceToUi();
                if (foundAl.Checked)
                    throw new InvalidOperationException("v7.1.0: chkAutoLevel did not sync to false in SyncWorkpieceToUi()");
            }
            finally
            {
                ws.Project.EnableSurfaceAutoLevel = oldAl;
                ws.SyncWorkpieceToUi();
            }

            // 3. SetupSheetExporter v7.1.0 (Auto-Z, mode badges, 3D stock simulation summary)
            PartProject sp = new PartProject();
            sp.Workpiece.WidthX = 80.0; sp.Workpiece.LengthY = 60.0; sp.Workpiece.Thickness = 12.0;
            sp.EnableSurfaceAutoLevel = true;
            CamOperation pk = CamOperation.CreateDefault(CamOpKind.RectPocket);
            pk.PocketStrategy = 1; pk.WidthX = 30.0; pk.WidthY = 20.0; pk.Depth = 3.0; pk.PassZ = 3.0; pk.ToolD = 6.0;
            sp.AddOperation(pk);
            CamOperation tm = CamOperation.CreateDefault(CamOpKind.HoleSingle);
            tm.HoleMode = 2; tm.HoleD = 12.0; tm.ToolD = 6.0; tm.Depth = 6.0; tm.ThreadPitch = 1.5; tm.ThreadRightHand = false;
            sp.AddOperation(tm);
            CamGenResult sRes = CamProjectGenerator.Generate(sp, null, null);
            string txt = SetupSheetExporter.BuildTextSheet(sp, sRes);
            string html = SetupSheetExporter.BuildHtmlSheet(sp, sRes);
            if (!txt.Contains("Авто-уровень Z") || !txt.Contains("[Трохоида]") || !txt.Contains("[Резьба") || !txt.Contains("LH]") || !txt.Contains("3D-симуляция"))
                throw new InvalidOperationException("v7.1.0: SetupSheet TXT missing v7.1 sections");
            if (!html.Contains("Авто-уровень Z") || !html.Contains("[Трохоида]") || !html.Contains("[Резьба") || !html.Contains("LH]") || !html.Contains("3D-симуляция съёма"))
                throw new InvalidOperationException("v7.1.0: SetupSheet HTML missing v7.1 sections");
        }

        private static void TestV720Hardening(MainForm main, UnifiedWorkspaceForm ws, MillForm mill)
        {
            // 1. Cylinder stock in StockSimulator: rapid move outside radius must not report RAPID_GOUGE
            {
                PartProject cp = new PartProject();
                cp.Workpiece.Shape = 1;
                cp.Workpiece.WidthX = 40.0;
                cp.Workpiece.LengthY = 40.0;
                cp.Workpiece.Thickness = 10.0;
                CamGenResult cg = new CamGenResult();
                ToolpathSeg sCyl = new ToolpathSeg(-19.0, -19.0, -1.0, -19.0, -10.0, -1.0, 0);
                sCyl.OpId = 1;
                cg.LocalPreviewSegs.Add(sCyl);
                using (StockSimulationResult sim = StockSimulator.Simulate(cp, cg, 64))
                {
                    if (sim.RapidGougeCount != 0)
                        throw new InvalidOperationException("v7.2.0: Cylinder rapid outside R triggered false RAPID_GOUGE: " + sim.RapidGougeCount);
                }
            }

            // 2. V-Carve conical profile in StockSimulator removes strictly less volume than FlatEndMill
            {
                PartProject vp = new PartProject();
                vp.Workpiece.WidthX = 40.0; vp.Workpiece.LengthY = 40.0; vp.Workpiece.Thickness = 10.0;
                CamOperation flatOp = CamOperation.CreateDefault(CamOpKind.Slot);
                flatOp.ToolD = 6.0; flatOp.VCarveEnabled = false;
                vp.AddOperation(flatOp);
                CamGenResult vg = new CamGenResult();
                ToolpathSeg sCut = new ToolpathSeg(-10.0, 0.0, -3.0, 10.0, 0.0, -3.0, 1);
                sCut.OpId = flatOp.Id;
                vg.LocalPreviewSegs.Add(sCut);
                double flatVol, vVol;
                using (StockSimulationResult sFlat = StockSimulator.Simulate(vp, vg, 96))
                    flatVol = sFlat.RemovedVolumeMm3;
                flatOp.VCarveEnabled = true;
                flatOp.VCarveAngleDeg = 60.0;
                using (StockSimulationResult sV = StockSimulator.Simulate(vp, vg, 96))
                    vVol = sV.RemovedVolumeMm3;
                if (!(vVol > 0.0 && vVol < flatVol))
                    throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                        "v7.2.0: Expected V-Carve volume ({0:0.##}) < Flat volume ({1:0.##})", vVol, flatVol));
            }

            // 3. PreFlightChecker catches DRILL_ON_MILL for ThreadMill (HoleMode == 2)
            {
                PartProject pf = new PartProject();
                CamOperation tm = CamOperation.CreateDefault(CamOpKind.HoleSingle);
                tm.HoleMode = 2; tm.HoleD = 12.0; tm.ToolD = 6.0; tm.Depth = 6.0; tm.ThreadPitch = 1.5;
                tm.ExplicitToolCategory = true;
                tm.ToolCat = ToolCategory.Drill;
                pf.AddOperation(tm);
                List<PreFlightIssue> iss = PreFlightChecker.Check(pf, null);
                bool found = false;
                for (int i = 0; i < iss.Count; i++)
                    if (iss[i].Code == "DRILL_ON_MILL") found = true;
                if (!found)
                    throw new InvalidOperationException("v7.2.0: PreFlightChecker missed DRILL_ON_MILL for HoleMode=2");
            }

            // 4. ProjectSerializer clamps corrupted numeric values to safe ranges
            {
                string badProj =
                    "[Project]\r\nFormatVersion=7.0\r\nOpCount=1\r\n\r\n" +
                    "[Workpiece]\r\nWidthX=-10\r\nLengthY=0\r\nThickness=0\r\n\r\n" +
                    "[Op_0]\r\nId=1\r\nKind=1\r\nToolD=-5\r\nPassZ=0\r\nThreadPitch=0\r\nCountX=999999\r\n";
                PartProject loaded = ProjectSerializer.DeserializeFromString(badProj, null);
                if (loaded.Workpiece.WidthX < 1.0 || loaded.Workpiece.LengthY < 1.0 || loaded.Workpiece.Thickness < 0.1)
                    throw new InvalidOperationException("v7.2.0: ProjectSerializer did not clamp Workpiece bounds");
                if (loaded.Operations.Count != 1)
                    throw new InvalidOperationException("v7.2.0: ProjectSerializer lost op");
                CamOperation lo = loaded.Operations[0];
                if (lo.ToolD < 0.1 || lo.PassZ < 0.05 || lo.ThreadPitch < 0.2 || lo.CountX > 500)
                    throw new InvalidOperationException("v7.2.0: ProjectSerializer did not clamp Operation params");
            }
        }

        private static void TestV730DeepAudit(MainForm main, UnifiedWorkspaceForm ws, MillForm mill)
        {
            WorkpieceSpec wp = new WorkpieceSpec();
            wp.WidthX = 60.0; wp.LengthY = 60.0; wp.Thickness = 15.0;

            // 1. Narrow ContourPocketFill must not invert rings outside original contour bounds
            {
                CamOperation cp = CamOperation.CreateDefault(CamOpKind.Contour);
                cp.Contour = new ContourPath();
                cp.Contour.Closed = true;
                cp.Contour.Vertices.Add(new ContourVertex(-10.0, -7.0, 0.0));
                cp.Contour.Vertices.Add(new ContourVertex(10.0, -7.0, 0.0));
                cp.Contour.Vertices.Add(new ContourVertex(10.0, 7.0, 0.0));
                cp.Contour.Vertices.Add(new ContourVertex(-10.0, 7.0, 0.0));
                cp.ContourPocketFill = true;
                cp.ToolD = 6.0;
                cp.StepPct = 50.0;
                cp.Depth = 2.0;
                cp.PassZ = 2.0;
                CamGenResult res = CamProjectGenerator.GenerateSingle(wp, cp, null, null);
                if (res.HasError)
                    throw new InvalidOperationException("v7.3.0: Narrow ContourPocketFill failed: " + res.ErrorSummary);
                for (int i = 0; i < res.LocalPreviewSegs.Count; i++)
                {
                    ToolpathSeg sg = res.LocalPreviewSegs[i];
                    if (sg.Kind != 1) continue;
                    if (Math.Abs(sg.X1) > 10.05 || Math.Abs(sg.X2) > 10.05 || Math.Abs(sg.Y1) > 7.05 || Math.Abs(sg.Y2) > 7.05)
                        throw new InvalidOperationException("v7.3.0: ContourPocketFill ring escaped contour bounds!");
                }
            }

            // 2. External ThreadMill (RH and LH) must plunge/retract outside the boss and have 0 arc mismatches
            for (int rh = 0; rh <= 1; rh++)
            {
                CamOperation tm = CamOperation.CreateDefault(CamOpKind.HoleSingle);
                tm.HoleMode = 2;
                tm.ThreadInternal = false;
                tm.ThreadRightHand = (rh == 1);
                tm.HoleD = 12.0;
                tm.ToolD = 6.0;
                tm.Depth = 6.0;
                tm.ThreadPitch = 1.5;
                tm.UseG02G03 = true;
                CamGenResult res = CamProjectGenerator.GenerateSingle(wp, tm, null, null);
                if (res.HasError || res.ArcMismatchCount != 0)
                    throw new InvalidOperationException("v7.3.0: External ThreadMill RH=" + (rh == 1) + " failed: " + res.ErrorSummary + " " + res.LastArcMismatch);
                double minAllowedR = (tm.HoleD + tm.ToolD) * 0.5 - 0.15;
                for (int i = 0; i < res.LocalPreviewSegs.Count; i++)
                {
                    ToolpathSeg sg = res.LocalPreviewSegs[i];
                    if (sg.Kind == 2) continue;
                    if (sg.Z2 < wp.ZTop - 0.01)
                    {
                        double r2 = Math.Sqrt(sg.X2 * sg.X2 + sg.Y2 * sg.Y2);
                        if (r2 < minAllowedR)
                            throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                                "v7.3.0: External ThreadMill RH={0} plunged inside boss (r={1:0.##} < {2:0.##})",
                                rh == 1, r2, minAllowedR));
                    }
                }
            }
        }

        private static void TestV740Audit(MainForm main, UnifiedWorkspaceForm ws, MillForm mill)
        {
            WorkpieceSpec wp = new WorkpieceSpec();
            wp.WidthX = 80.0; wp.LengthY = 40.0; wp.Thickness = 10.0;

            // 1. TextEngrave with parentheses in text must emit valid NcStudio G-code without '(' or ')'
            {
                CamOperation te = CamOperation.CreateDefault(CamOpKind.TextEngrave);
                te.EngraveText = "PART (A)";
                te.TextHeight = 6.0;
                te.Depth = 0.5;
                te.PassZ = 0.5;
                CamGenResult res = CamProjectGenerator.GenerateSingle(wp, te, null, null);
                string gErr;
                if (res.HasError || res.GCode.Contains("(") || res.GCode.Contains(")") || !CamProjectGenerator.VerifyGCodeText(res.GCode, out gErr))
                    throw new InvalidOperationException("v7.4.0: TextEngrave with parens produced invalid G-code: " + res.ErrorSummary);
            }

            // 2. SurfaceAutoLeveler handles leading spaces on G03 and flat G03 without Z
            {
                List<ScanPoint> grid = new List<ScanPoint>();
                grid.Add(new ScanPoint("G0", 0, 0, 0.0, 1, "Z-"));
                grid.Add(new ScanPoint("G1", 10, 0, 0.6, 1, "Z-"));
                grid.Add(new ScanPoint("G2", 0, 10, 0.0, 1, "Z-"));

                string inSpaced = "G90 G17\r\nG00 X0 Y0\r\n   G03 X10 Y0 Z-1 I5 J0 F300\r\nM30\r\n";
                string outSpaced = SurfaceAutoLeveler.ApplyZMapToGCode(inSpaced, grid, 10.0);
                string err1;
                if (!CamProjectGenerator.VerifyGCodeText(outSpaced, out err1) || outSpaced.Contains("Z-1 I5"))
                    throw new InvalidOperationException("v7.4.0: SurfaceAutoLeveler failed on indented G03: " + err1);

                string inFlat = "G90 G17\r\nG00 X0 Y0\r\nG01 Z-2 F200\r\nG03 X10 Y0 I5 J0 F300\r\nM30\r\n";
                string outFlat = SurfaceAutoLeveler.ApplyZMapToGCode(inFlat, grid, 10.0);
                string err2;
                if (!CamProjectGenerator.VerifyGCodeText(outFlat, out err2) || outFlat.Contains("G03 X10 Y0 I5 J0 F300\r\n"))
                    throw new InvalidOperationException("v7.4.0: SurfaceAutoLeveler did not add Z to flat G03 arc: " + err2);
            }

            // 3. DxfExporter cylinder stock center stays consistent with GetLocalStockBounds (BaseX, BaseY)
            {
                PartProject dp = new PartProject();
                dp.Workpiece.Shape = 1;
                dp.Workpiece.OriginMode = 1;
                dp.Workpiece.WidthX = 40.0;
                dp.Workpiece.BaseX = 12.0;
                dp.Workpiece.BaseY = -5.0;
                string dxf = DxfExporter.BuildDxf(dp);
                if (!dxf.Contains("10\r\n12\r\n20\r\n-5\r\n40\r\n20\r\n"))
                    throw new InvalidOperationException("v7.4.0: DxfExporter cylinder STOCK center mismatch with GetLocalStockBounds");
            }
        }

        private static void TestV750BossAudit(MainForm main, UnifiedWorkspaceForm ws, MillForm mill)
        {
            WorkpieceSpec wp = new WorkpieceSpec();
            wp.WidthX = 80.0; wp.LengthY = 80.0; wp.Thickness = 15.0;

            // 1. Oval/slot boss rotated 90 deg, both ClimbCut=false and ClimbCut=true, helical entry strictly outside
            for (int cl = 0; cl <= 1; cl++)
            {
                CamOperation bo = CamOperation.CreateDefault(CamOpKind.Boss);
                bo.BossShape = 2;
                bo.SlotLength = 30.0;
                bo.SlotWidth = 10.0;
                bo.SlotAngleDeg = 90.0;
                bo.ToolD = 6.0;
                bo.Depth = 3.0;
                bo.PassZ = 3.0;
                bo.EntryZ = 2;
                bo.ClimbCut = (cl == 1);
                bo.BossClearMargin = 3.0;
                bo.UseG02G03 = true;
                CamGenResult res = CamProjectGenerator.GenerateSingle(wp, bo, null, null);
                if (res.HasError || res.ArcMismatchCount != 0)
                    throw new InvalidOperationException("v7.5.0: BossShape=2 rotated 90 helical failed: " + res.ErrorSummary + " " + res.LastArcMismatch);
                double minAbsX = 5.0 + 3.0 - 0.1; // SlotWidth/2 + ToolD/2
                for (int i = 0; i < res.LocalPreviewSegs.Count; i++)
                {
                    ToolpathSeg sg = res.LocalPreviewSegs[i];
                    if (sg.Kind == 3 && sg.Z2 < wp.ZTop - 0.01 && Math.Abs(sg.Y2) < 9.5)
                    {
                        if (Math.Abs(sg.X2) < minAbsX)
                            throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                                "v7.5.0: BossShape=2 climb={0} helix entered boss (X={1:0.##}, min={2:0.##})",
                                bo.ClimbCut, sg.X2, minAbsX));
                    }
                }
            }

            // 2. Rectangular boss with CornerRadius, single pass helical entry strictly outside bottom wall
            {
                CamOperation br = CamOperation.CreateDefault(CamOpKind.Boss);
                br.BossShape = 0;
                br.WidthX = 12.0;
                br.WidthY = 12.0;
                br.CornerRadius = 5.5;
                br.ToolD = 6.0;
                br.Depth = 3.0;
                br.PassZ = 3.0;
                br.EntryZ = 2;
                br.BossClearMargin = 3.0;
                br.UseG02G03 = true;
                CamGenResult res = CamProjectGenerator.GenerateSingle(wp, br, null, null);
                if (res.HasError || res.ArcMismatchCount != 0)
                    throw new InvalidOperationException("v7.5.0: BossShape=0 helical failed: " + res.ErrorSummary + " " + res.LastArcMismatch);
                for (int i = 0; i < res.LocalPreviewSegs.Count; i++)
                {
                    ToolpathSeg sg = res.LocalPreviewSegs[i];
                    if (sg.Kind == 3 && sg.Z2 < wp.ZTop - 0.01 && sg.Y2 > -6.0 - 3.0 + 0.05)
                        throw new InvalidOperationException("v7.5.0: BossShape=0 helix entered boss at Y=" + sg.Y2);
                }
            }

            // 3. Circular boss, single pass helical entry strictly outside radius
            {
                CamOperation bc = CamOperation.CreateDefault(CamOpKind.Boss);
                bc.BossShape = 1;
                bc.HoleD = 20.0;
                bc.ToolD = 6.0;
                bc.Depth = 3.0;
                bc.PassZ = 3.0;
                bc.EntryZ = 2;
                bc.BossClearMargin = 3.0;
                bc.UseG02G03 = true;
                CamGenResult res = CamProjectGenerator.GenerateSingle(wp, bc, null, null);
                if (res.HasError || res.ArcMismatchCount != 0)
                    throw new InvalidOperationException("v7.5.0: BossShape=1 helical failed: " + res.ErrorSummary + " " + res.LastArcMismatch);
                for (int i = 0; i < res.LocalPreviewSegs.Count; i++)
                {
                    ToolpathSeg sg = res.LocalPreviewSegs[i];
                    if (sg.Kind == 3 && sg.Z2 < wp.ZTop - 0.01)
                    {
                        double r2 = Math.Sqrt(sg.X2 * sg.X2 + sg.Y2 * sg.Y2);
                        if (r2 < 10.0 + 3.0 - 0.05)
                            throw new InvalidOperationException("v7.5.0: BossShape=1 helix entered boss at r=" + r2);
                    }
                }
            }
        }

        private static void TestV760PocketSlotAudit(MainForm main, UnifiedWorkspaceForm ws, MillForm mill)
        {
            WorkpieceSpec wp = new WorkpieceSpec();
            wp.WidthX = 80.0; wp.LengthY = 80.0; wp.Thickness = 15.0;

            // 1. Trochoidal pocket with CornerRadius=0 respects ClimbCut
            {
                CamOperation pT = CamOperation.CreateDefault(CamOpKind.RectPocket);
                pT.PocketStrategy = 1; pT.WidthX = 30.0; pT.WidthY = 20.0; pT.Depth = 2.0; pT.PassZ = 2.0; pT.ToolD = 6.0; pT.ClimbCut = true; pT.UseG02G03 = true;
                CamOperation pF = pT.Clone(); pF.ClimbCut = false;
                CamGenResult rT = CamProjectGenerator.GenerateSingle(wp, pT, null, null);
                CamGenResult rF = CamProjectGenerator.GenerateSingle(wp, pF, null, null);
                if (rT.HasError || rF.HasError || rT.ArcMismatchCount != 0 || rF.ArcMismatchCount != 0)
                    throw new InvalidOperationException("v7.6.0: Trochoidal pocket ClimbCut failed");
                if (rT.GCode == rF.GCode)
                    throw new InvalidOperationException("v7.6.0: Trochoidal pocket finish pass ignored ClimbCut=false");
            }

            // 2. Trochoidal and standard pockets with CornerRadius=8.0, both ClimbCut directions
            for (int strat = 0; strat <= 1; strat++)
            {
                for (int cl = 0; cl <= 1; cl++)
                {
                    CamOperation pk = CamOperation.CreateDefault(CamOpKind.RectPocket);
                    pk.PocketStrategy = strat; pk.WidthX = 40.0; pk.WidthY = 30.0; pk.CornerRadius = 8.0;
                    pk.Depth = 2.0; pk.PassZ = 2.0; pk.ToolD = 6.0; pk.ClimbCut = (cl == 1); pk.UseG02G03 = true;
                    CamGenResult r = CamProjectGenerator.GenerateSingle(wp, pk, null, null);
                    if (r.HasError || r.ArcMismatchCount != 0)
                        throw new InvalidOperationException("v7.6.0: Pocket strat=" + strat + " climb=" + (cl == 1) + " failed: " + r.LastArcMismatch);
                }
            }

            // 3. Wide slot respects op.FinishAllowance when SlotFinishWall is enabled
            {
                CamOperation s1 = CamOperation.CreateDefault(CamOpKind.Slot);
                s1.SlotLength = 40.0; s1.SlotWidth = 16.0; s1.ToolD = 6.0; s1.Depth = 2.0; s1.PassZ = 2.0;
                s1.SlotFinishWall = true; s1.FinishAllowance = 0.05; s1.UseG02G03 = true;
                CamOperation s2 = s1.Clone(); s2.FinishAllowance = 0.40;
                CamGenResult rs1 = CamProjectGenerator.GenerateSingle(wp, s1, null, null);
                CamGenResult rs2 = CamProjectGenerator.GenerateSingle(wp, s2, null, null);
                if (rs1.HasError || rs2.HasError || rs1.ArcMismatchCount != 0 || rs2.ArcMismatchCount != 0)
                    throw new InvalidOperationException("v7.6.0: Wide slot FinishAllowance failed");
                if (rs1.GCode == rs2.GCode)
                    throw new InvalidOperationException("v7.6.0: Wide slot ignored op.FinishAllowance");
            }
        }

        private static void TestV770ChamferAudit(MainForm main, UnifiedWorkspaceForm ws, MillForm mill)
        {
            PartProject proj = new PartProject();
            proj.Workpiece.WidthX = 80.0;
            proj.Workpiece.LengthY = 60.0;
            proj.Workpiece.Thickness = 15.0;

            CamOperation badCh = CamOperation.CreateDefault(CamOpKind.Chamfer45);
            badCh.ToolD = 4.0;
            badCh.ChamferSize = 3.0;
            badCh.ChamferExtraZ = 0.5;
            badCh.ChamferTipD = 0.5;
            proj.AddOperation(badCh);

            CamOperation goodCh = CamOperation.CreateDefault(CamOpKind.Chamfer45);
            goodCh.ToolD = 10.0;
            goodCh.ChamferSize = 0.5;
            goodCh.ChamferExtraZ = 0.5;
            goodCh.ChamferTipD = 0.5;
            proj.AddOperation(goodCh);

            // 1. Sticky ChamferTooLarge must remain true after a valid second chamfer
            CamGenResult res = CamProjectGenerator.Generate(proj, null, null);
            if (!res.ChamferTooLarge)
                throw new InvalidOperationException("v7.7.0: Valid second chamfer overwrote ChamferTooLarge=true");

            // 2. PreFlightChecker detects CHAMFER_TOO_LARGE per-op without genRes and without duplicates with genRes
            List<PreFlightIssue> issNoGen = PreFlightChecker.Check(proj, null);
            int c1 = 0;
            bool hitBadOp = false;
            for (int i = 0; i < issNoGen.Count; i++)
            {
                if (issNoGen[i].Code == "CHAMFER_TOO_LARGE")
                {
                    c1++;
                    if (issNoGen[i].OpId == badCh.Id) hitBadOp = true;
                }
            }
            if (c1 != 1 || !hitBadOp)
                throw new InvalidOperationException("v7.7.0: PreFlightChecker per-op CHAMFER_TOO_LARGE failed (count=" + c1 + ")");

            List<PreFlightIssue> issWithGen = PreFlightChecker.Check(proj, res);
            int c2 = 0;
            for (int i = 0; i < issWithGen.Count; i++)
                if (issWithGen[i].Code == "CHAMFER_TOO_LARGE") c2++;
            if (c2 != 1)
                throw new InvalidOperationException("v7.7.0: PreFlightChecker duplicated CHAMFER_TOO_LARGE (count=" + c2 + ")");
        }

        private static void TestV780FinalAudit(MainForm main, UnifiedWorkspaceForm ws, MillForm mill)
        {
            // 1. CreateRestMachiningOp resets conflicting v7.0 flags (e.g. PocketStrategy=1)
            {
                PartProject p = new PartProject();
                CamOperation pk = CamOperation.CreateDefault(CamOpKind.RectPocket);
                pk.PocketStrategy = 1;
                pk.ContourPocketFill = true;
                pk.VCarveEnabled = true;
                pk.ToolD = 10.0;
                p.AddOperation(pk);
                CamOperation rest = p.CreateRestMachiningOp(pk.Id, 4.0);
                if (rest == null || !rest.RestMachining || rest.PocketStrategy != 0 || rest.ContourPocketFill || rest.VCarveEnabled)
                    throw new InvalidOperationException("v7.8.0: CreateRestMachiningOp did not reset conflicting v7.0 flags");
            }

            // 2. ComputeCalibratedBallD handles X-only, Y-only, and XY averaging
            {
                double dX = MainForm.ComputeCalibratedBallD(2.0, 20.0, 20.1, 0.0);
                double dY = MainForm.ComputeCalibratedBallD(2.0, 20.0, 0.0, 20.1);
                double dXY = MainForm.ComputeCalibratedBallD(2.0, 20.0, 20.1, 20.2);
                if (Math.Abs(dX - 1.9) > 1e-4 || Math.Abs(dY - 1.9) > 1e-4 || Math.Abs(dXY - 1.85) > 1e-4)
                    throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                        "v7.8.0: ComputeCalibratedBallD mismatch X={0:0.###} Y={1:0.###} XY={2:0.###}", dX, dY, dXY));
            }
        }

        private static void TestV790HardcoreAudit(MainForm main, UnifiedWorkspaceForm ws, MillForm mill)
        {
            // 1. Degenerate 2-vertex closed contour with opposite bulge (+1, -1) must NOT be treated as a circle
            {
                ContourPath bad = new ContourPath();
                bad.Closed = true;
                bad.Vertices.Add(new ContourVertex(-10.0, 0.0, 1.0));
                bad.Vertices.Add(new ContourVertex(10.0, 0.0, -1.0));
                ContourPath offOut;
                if (CamProjectGenerator.TryComputeOffsetContourPath(bad, 0, 2.0, out offOut))
                    throw new InvalidOperationException("v7.9.0: Opposite-bulge (+1/-1) 2-vertex path falsely accepted as circle");
            }

            // 2. Peck Drill rapid return clears previous bottom by 0.5mm with 0 rapid gouges
            {
                PartProject proj = new PartProject();
                proj.Workpiece.WidthX = 40.0; proj.Workpiece.LengthY = 40.0; proj.Workpiece.Thickness = 20.0;
                CamOperation dr = CamOperation.CreateDefault(CamOpKind.HoleSingle);
                dr.HoleMode = 1;
                dr.HoleD = 6.0;
                dr.ToolD = 6.0;
                dr.Depth = 15.0;
                dr.PeckZ = 3.0;
                dr.ApproachZ = 2.0;
                proj.AddOperation(dr);
                CamGenResult res = CamProjectGenerator.Generate(proj, null, null);
                string gErr = "";
                if (res.HasError || !CamProjectGenerator.VerifyGCodeText(res.GCode, out gErr))
                    throw new InvalidOperationException("v7.9.0: Peck Drill G-code invalid: " + gErr);
                if (!res.GCode.Contains("G00 Z-2.5"))
                    throw new InvalidOperationException("v7.9.0: Peck Drill missing rapid return G00 Z-2.5");
                using (StockSimulationResult sim = StockSimulator.Simulate(proj, res, 96))
                {
                    if (sim.RapidGougeCount != 0)
                        throw new InvalidOperationException("v7.9.0: Peck Drill rapid return triggered RAPID_GOUGE: " + sim.RapidGougeCount);
                }
            }
        }

        // =========================================================================
        // Control Discovery Helpers
        // =========================================================================
        private static void CollectControlsOfType<T>(Control root, List<T> results) where T : Control
        {
            if (root == null) return;
            T match = root as T;
            if (match != null) results.Add(match);
            for (int i = 0; i < root.Controls.Count; i++)
                CollectControlsOfType<T>(root.Controls[i], results);
        }

        private static Button FindButtonByText(List<Button> btns, string exactText)
        {
            for (int i = 0; i < btns.Count; i++)
            {
                if (string.Equals(btns[i].Text, exactText, StringComparison.Ordinal))
                    return btns[i];
            }
            return null;
        }

        private static ComboBox FindMillOpCombo(MillForm mill)
        {
            List<ComboBox> cbs = new List<ComboBox>();
            CollectControlsOfType<ComboBox>(mill, cbs);
            for (int i = 0; i < cbs.Count; i++)
            {
                if (cbs[i].Items.Count >= 8 && cbs[i].Items[0].ToString().Contains("Фаска 45"))
                    return cbs[i];
            }
            return null;
        }

        private static ComboBox FindChamferGeomCombo(MillForm mill)
        {
            List<ComboBox> cbs = new List<ComboBox>();
            CollectControlsOfType<ComboBox>(mill, cbs);
            for (int i = 0; i < cbs.Count; i++)
            {
                if (cbs[i].Items.Count >= 7 && cbs[i].Items[0].ToString().Contains("Прямоугольник"))
                    return cbs[i];
            }
            return null;
        }

        private static CheckedListBox FindProjectOpsList(UnifiedWorkspaceForm ws)
        {
            List<CheckedListBox> clbs = new List<CheckedListBox>();
            CollectControlsOfType<CheckedListBox>(ws, clbs);
            for (int i = 0; i < clbs.Count; i++)
            {
                if (clbs[i].Parent is GroupBox && clbs[i].Parent.Text == "Операции проекта")
                    return clbs[i];
            }
            for (int i = 0; i < clbs.Count; i++)
            {
                if (clbs[i].Items.Count >= 0 && clbs[i].Parent != null)
                    return clbs[i];
            }
            return null;
        }

        private static TextBox FindHoleDiameterTextBox(MillForm mill)
        {
            List<Label> labels = new List<Label>();
            CollectControlsOfType<Label>(mill, labels);
            TextBox fallback = null;
            for (int i = 0; i < labels.Count; i++)
            {
                Label lbl = labels[i];
                if (lbl.Parent == null) continue;
                if (lbl.Text == "Диаметр отв. (мм):")
                {
                    for (int k = 0; k < lbl.Parent.Controls.Count; k++)
                    {
                        TextBox tb = lbl.Parent.Controls[k] as TextBox;
                        if (tb != null && Math.Abs(tb.Left - lbl.Left) <= 4 && tb.Top > lbl.Top && tb.Top <= lbl.Bottom + 10)
                        {
                            if (lbl.Visible && tb.Visible) return tb;
                            if (fallback == null) fallback = tb;
                        }
                    }
                }
            }
            return fallback;
        }
    }
}
