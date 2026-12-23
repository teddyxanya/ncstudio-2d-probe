using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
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
