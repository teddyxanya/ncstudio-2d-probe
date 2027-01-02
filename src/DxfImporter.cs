using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace NcStudioProbeGen
{
    public class DxfImportResult
    {
        public bool Success;
        public string ErrorMessage = "";
        public List<ContourPath> Contours = new List<ContourPath>();
        public int InsUnits = 0;
        public double UnitScale = 1.0;
        public string UnitName = "мм (по умолчанию)";
        public string Notice = "";
        public int EntityCount = 0;
        public int SkippedEntityCount = 0;
        public List<string> SkippedTypes = new List<string>();
        public double MinX = 0.0;
        public double MinY = 0.0;
        public double MaxX = 0.0;
        public double MaxY = 0.0;

        public double Width
        {
            get { return (Contours.Count > 0) ? Math.Max(0.0, MaxX - MinX) : 0.0; }
        }

        public double Height
        {
            get { return (Contours.Count > 0) ? Math.Max(0.0, MaxY - MinY) : 0.0; }
        }

        public void RecomputeBounds()
        {
            bool any = false;
            double x0 = 0, y0 = 0, x1 = 0, y1 = 0;
            for (int c = 0; c < Contours.Count; c++)
            {
                ContourPath path = Contours[c];
                if (path == null || path.Vertices == null || path.Vertices.Count == 0) continue;
                int n = path.Vertices.Count;
                for (int i = 0; i < n; i++)
                {
                    ContourVertex v = path.Vertices[i];
                    if (!any)
                    {
                        x0 = x1 = v.X;
                        y0 = y1 = v.Y;
                        any = true;
                    }
                    else
                    {
                        if (v.X < x0) x0 = v.X;
                        if (v.X > x1) x1 = v.X;
                        if (v.Y < y0) y0 = v.Y;
                        if (v.Y > y1) y1 = v.Y;
                    }

                    bool hasNext = (i + 1 < n) || path.Closed;
                    if (hasNext && Math.Abs(v.Bulge) > 1e-6)
                    {
                        ContourVertex vn = path.Vertices[(i + 1) % n];
                        double cx, cy, r, sa, sw;
                        if (ContourVertex.TryGetArcFromBulge(v.X, v.Y, vn.X, vn.Y, v.Bulge, out cx, out cy, out r, out sa, out sw))
                        {
                            double[] cardAngles = new double[] { 0.0, Math.PI * 0.5, Math.PI, -Math.PI * 0.5 };
                            for (int k = 0; k < 4; k++)
                            {
                                if (IsAngleInSweep(cardAngles[k], sa, sw))
                                {
                                    double px = cx + r * Math.Cos(cardAngles[k]);
                                    double py = cy + r * Math.Sin(cardAngles[k]);
                                    if (px < x0) x0 = px;
                                    if (px > x1) x1 = px;
                                    if (py < y0) y0 = py;
                                    if (py > y1) y1 = py;
                                }
                            }
                        }
                    }
                }
            }
            if (any)
            {
                MinX = x0; MinY = y0; MaxX = x1; MaxY = y1;
            }
            else
            {
                MinX = MinY = MaxX = MaxY = 0.0;
            }
        }

        private static bool IsAngleInSweep(double angle, double startRad, double sweepRad)
        {
            if (Math.Abs(sweepRad) >= 2.0 * Math.PI - 1e-6) return true;
            double diff = angle - startRad;
            if (sweepRad >= 0.0)
            {
                while (diff < 0.0) diff += 2.0 * Math.PI;
                while (diff >= 2.0 * Math.PI) diff -= 2.0 * Math.PI;
                return diff <= sweepRad + 1e-6;
            }
            else
            {
                while (diff > 0.0) diff -= 2.0 * Math.PI;
                while (diff <= -2.0 * Math.PI) diff += 2.0 * Math.PI;
                return diff >= sweepRad - 1e-6;
            }
        }

        public void ShiftToOrigin()
        {
            RecomputeBounds();
            if (Contours.Count == 0) return;
            double dx = -MinX;
            double dy = -MinY;
            if (Math.Abs(dx) < 1e-9 && Math.Abs(dy) < 1e-9) return;
            for (int c = 0; c < Contours.Count; c++)
            {
                ContourPath path = Contours[c];
                if (path == null || path.Vertices == null) continue;
                for (int i = 0; i < path.Vertices.Count; i++)
                {
                    path.Vertices[i].X += dx;
                    path.Vertices[i].Y += dy;
                }
            }
            RecomputeBounds();
        }
    }

    public static class DxfImporter
    {
        private const long MaxDxfFileBytes = 32L * 1024L * 1024L;
        private const int MaxDxfPairs = 1000000;

        private struct LooseSeg
        {
            public double X1, Y1, X2, Y2, Bulge;
            public bool Used;
            public LooseSeg(double x1, double y1, double x2, double y2, double bulge)
            {
                X1 = x1; Y1 = y1; X2 = x2; Y2 = y2; Bulge = bulge; Used = false;
            }
        }

        private struct DxfPair
        {
            public int Code;
            public string Value;
            public DxfPair(int code, string val)
            {
                Code = code;
                Value = val;
            }
        }

        public static DxfImportResult ParseFile(string path)
        {
            return ParseFile(path, false);
        }

        public static DxfImportResult ParseFile(string path, bool shiftToOrigin)
        {
            DxfImportResult res = new DxfImportResult();
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                res.Success = false;
                res.ErrorMessage = "Файл DXF не найден.";
                return res;
            }

            try
            {
                long fileLen = new FileInfo(path).Length;
                // Security invariant: cap file size before reading into memory (32-bit x86 DoS guard).
                if (fileLen > MaxDxfFileBytes)
                {
                    res.Success = false;
                    res.ErrorMessage = "Файл DXF превышает допустимый размер (32 МБ).";
                    return res;
                }
                byte[] head = new byte[Math.Min(128, (int)fileLen)];
                using (FileStream fs = File.OpenRead(path))
                {
                    int read = fs.Read(head, 0, head.Length);
                    if (read >= 18)
                    {
                        string asciiHead = Encoding.ASCII.GetString(head, 0, read);
                        if (asciiHead.StartsWith("AutoCAD Binary DXF", StringComparison.OrdinalIgnoreCase))
                        {
                            res.Success = false;
                            res.ErrorMessage = "Бинарный DXF-файл не поддерживается. Сохраните чертёж в текстовом формате ASCII DXF.";
                            return res;
                        }
                    }
                    for (int i = 0; i < read; i++)
                    {
                        if (head[i] == 0)
                        {
                            res.Success = false;
                            res.ErrorMessage = "Бинарный DXF-файл не поддерживается. Сохраните чертёж в текстовом формате ASCII DXF.";
                            return res;
                        }
                    }
                }

                string text = File.ReadAllText(path, Encoding.UTF8);
                return ParseText(text, shiftToOrigin);
            }
            catch (Exception ex)
            {
                res.Success = false;
                res.ErrorMessage = "Ошибка чтения DXF: " + ex.Message;
                return res;
            }
        }

        public static DxfImportResult ParseText(string text)
        {
            return ParseText(text, false);
        }

        public static DxfImportResult ParseText(string text, bool shiftToOrigin)
        {
            DxfImportResult res = new DxfImportResult();
            if (text == null || text.Length == 0)
            {
                res.Success = false;
                res.ErrorMessage = "Пустой DXF-текст.";
                return res;
            }
            if (text.Length > MaxDxfFileBytes)
            {
                res.Success = false;
                res.ErrorMessage = "Текст DXF превышает допустимый размер (32 МБ).";
                return res;
            }

            if (text.StartsWith("AutoCAD Binary DXF", StringComparison.OrdinalIgnoreCase) || text.IndexOf('\0') >= 0)
            {
                res.Success = false;
                res.ErrorMessage = "Бинарный DXF-файл не поддерживается. Сохраните чертёж в текстовом формате ASCII DXF.";
                return res;
            }

            // Stream lines via StringReader to avoid 3 full-file string copies on 32-bit x86.
            List<DxfPair> pairs = new List<DxfPair>();
            using (StringReader sr = new StringReader(text))
            {
                string rawLine;
                while ((rawLine = sr.ReadLine()) != null)
                {
                    string codeStr = rawLine.Trim();
                    if (codeStr.Length == 0) continue;
                    int code;
                    if (!int.TryParse(codeStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out code))
                        continue;
                    string nextLine = sr.ReadLine();
                    if (nextLine == null) break;
                    pairs.Add(new DxfPair(code, nextLine.Trim()));
                    if (pairs.Count > MaxDxfPairs)
                    {
                        res.Success = false;
                        res.ErrorMessage = "Превышен лимит записей DXF (более 1 000 000 пар).";
                        return res;
                    }
                }
            }

            if (pairs.Count == 0)
            {
                res.Success = false;
                res.ErrorMessage = "Файл не содержит корректных пар групп DXF.";
                return res;
            }

            // 1. Parse HEADER ($INSUNITS) and ENTITIES section
            int insUnits = 0;
            bool inHeader = false;
            bool inEntities = false;
            bool hasEntitiesSection = false;
            string curHeaderVar = "";
            int entitiesStartIdx = -1;
            int entitiesEndIdx = pairs.Count;

            for (int i = 0; i < pairs.Count; i++)
            {
                DxfPair p = pairs[i];
                if (p.Code == 0 && string.Equals(p.Value, "SECTION", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 < pairs.Count && pairs[i + 1].Code == 2)
                    {
                        string secName = pairs[i + 1].Value.ToUpperInvariant();
                        inHeader = (secName == "HEADER");
                        inEntities = (secName == "ENTITIES");
                        if (inEntities)
                        {
                            hasEntitiesSection = true;
                            entitiesStartIdx = i + 2;
                        }
                        i++;
                        continue;
                    }
                }
                else if (p.Code == 0 && string.Equals(p.Value, "ENDSEC", StringComparison.OrdinalIgnoreCase))
                {
                    if (inEntities)
                    {
                        entitiesEndIdx = i;
                        inEntities = false;
                    }
                    inHeader = false;
                    curHeaderVar = "";
                    continue;
                }

                if (inHeader)
                {
                    if (p.Code == 9) curHeaderVar = p.Value.ToUpperInvariant();
                    else if (curHeaderVar == "$INSUNITS" && p.Code == 70)
                    {
                        int u;
                        if (int.TryParse(p.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out u))
                            insUnits = u;
                        curHeaderVar = "";
                    }
                }
            }

            double scale = 1.0;
            string unitName = "мм (по умолчанию)";
            if (insUnits == 1) { scale = 25.4; unitName = "дюймы (×25.4 мм)"; }
            else if (insUnits == 2) { scale = 304.8; unitName = "футы (×304.8 мм)"; }
            else if (insUnits == 4) { scale = 1.0; unitName = "мм"; }
            else if (insUnits == 5) { scale = 10.0; unitName = "см (×10 мм)"; }
            else if (insUnits == 6) { scale = 1000.0; unitName = "м (×1000 мм)"; }
            else if (insUnits > 0) { scale = 1.0; unitName = "ед. #" + insUnits + " (×1 мм)"; }

            res.InsUnits = insUnits;
            res.UnitScale = scale;
            res.UnitName = unitName;

            if (!hasEntitiesSection)
            {
                // Fallback: allow bare entity stream if no SECTION/ENTITIES wrapper
                entitiesStartIdx = 0;
                entitiesEndIdx = pairs.Count;
            }

            List<LooseSeg> looseSegs = new List<LooseSeg>();
            List<ContourPath> directPaths = new List<ContourPath>();
            // O(1) duplicate check for skipped entity types instead of List.Contains linear scan.
            HashSet<string> skippedTypeSet = new HashSet<string>(StringComparer.Ordinal);

            int idx = Math.Max(0, entitiesStartIdx);
            while (idx < entitiesEndIdx)
            {
                if (pairs[idx].Code != 0)
                {
                    idx++;
                    continue;
                }

                string entType = pairs[idx].Value.ToUpperInvariant();
                if (entType == "ENDSEC" || entType == "EOF") break;

                // Collect tags belonging to this entity until next code==0
                int nextIdx = idx + 1;
                while (nextIdx < entitiesEndIdx && pairs[nextIdx].Code != 0) nextIdx++;

                if (entType == "LINE")
                {
                    res.EntityCount++;
                    double x1 = 0, y1 = 0, x2 = 0, y2 = 0, extZ = 1.0;
                    for (int k = idx + 1; k < nextIdx; k++)
                    {
                        int c = pairs[k].Code;
                        string v = pairs[k].Value;
                        if (c == 10) x1 = ParseD(v, x1);
                        else if (c == 20) y1 = ParseD(v, y1);
                        else if (c == 11) x2 = ParseD(v, x2);
                        else if (c == 21) y2 = ParseD(v, y2);
                        else if (c == 230) extZ = ParseD(v, extZ);
                    }
                    x1 *= scale; y1 *= scale; x2 *= scale; y2 *= scale;
                    double len = Dist(x1, y1, x2, y2);
                    if (len > 1e-5)
                        looseSegs.Add(new LooseSeg(x1, y1, x2, y2, 0.0));
                }
                else if (entType == "ARC")
                {
                    res.EntityCount++;
                    double cx = 0, cy = 0, r = 0, a1Deg = 0, a2Deg = 360.0, extZ = 1.0;
                    for (int k = idx + 1; k < nextIdx; k++)
                    {
                        int c = pairs[k].Code;
                        string v = pairs[k].Value;
                        if (c == 10) cx = ParseD(v, cx);
                        else if (c == 20) cy = ParseD(v, cy);
                        else if (c == 40) r = ParseD(v, r);
                        else if (c == 50) a1Deg = ParseD(v, a1Deg);
                        else if (c == 51) a2Deg = ParseD(v, a2Deg);
                        else if (c == 230) extZ = ParseD(v, extZ);
                    }
                    cx *= scale; cy *= scale; r *= scale;
                    if (r > 1e-5)
                    {
                        double sweepDeg = a2Deg - a1Deg;
                        while (sweepDeg <= 0.0) sweepDeg += 360.0;
                        while (sweepDeg > 360.0) sweepDeg -= 360.0;

                        double a1Rad = a1Deg * Math.PI / 180.0;
                        double a2Rad = a2Deg * Math.PI / 180.0;
                        double sx = cx + r * Math.Cos(a1Rad);
                        double sy = cy + r * Math.Sin(a1Rad);
                        double ex = cx + r * Math.Cos(a2Rad);
                        double ey = cy + r * Math.Sin(a2Rad);
                        double chordDist = Dist(sx, sy, ex, ey);

                        if (sweepDeg >= 359.9 || Math.Abs(sweepDeg - 360.0) < 0.1 || (chordDist < 1e-3 && sweepDeg > 180.0))
                        {
                            // Full ~360 deg arc -> safe closed 2-semicircle contour (no tan(PI/2) overflow or small-r collapse)
                            double useCx = (extZ < 0.0) ? -cx : cx;
                            ContourPath cp = new ContourPath();
                            cp.Name = "DXF Дуга 360°";
                            cp.Closed = true;
                            double b = (extZ < 0.0) ? -1.0 : 1.0;
                            cp.Vertices.Add(new ContourVertex(useCx + r, cy, b));
                            cp.Vertices.Add(new ContourVertex(useCx - r, cy, b));
                            directPaths.Add(cp);
                        }
                        else
                        {
                            double bulge = Math.Tan((sweepDeg * Math.PI / 180.0) * 0.25);
                            if (extZ < 0.0)
                            {
                                sx = -sx;
                                ex = -ex;
                                bulge = -bulge;
                            }
                            looseSegs.Add(new LooseSeg(sx, sy, ex, ey, bulge));
                        }
                    }
                }
                else if (entType == "CIRCLE")
                {
                    res.EntityCount++;
                    double cx = 0, cy = 0, r = 0, extZ = 1.0;
                    for (int k = idx + 1; k < nextIdx; k++)
                    {
                        int c = pairs[k].Code;
                        string v = pairs[k].Value;
                        if (c == 10) cx = ParseD(v, cx);
                        else if (c == 20) cy = ParseD(v, cy);
                        else if (c == 40) r = ParseD(v, r);
                        else if (c == 230) extZ = ParseD(v, extZ);
                    }
                    if (extZ < 0.0) cx = -cx;
                    cx *= scale; cy *= scale; r *= scale;
                    if (r > 1e-5)
                    {
                        ContourPath cp = new ContourPath();
                        cp.Name = "DXF Круг Ø" + (2.0 * r).ToString("0.##", CultureInfo.InvariantCulture);
                        cp.Closed = true;
                        double b = (extZ < 0.0) ? -1.0 : 1.0;
                        cp.Vertices.Add(new ContourVertex(cx + r, cy, b));
                        cp.Vertices.Add(new ContourVertex(cx - r, cy, b));
                        directPaths.Add(cp);
                    }
                }
                else if (entType == "LWPOLYLINE")
                {
                    res.EntityCount++;
                    int flags = 0;
                    double extZ = 1.0;
                    List<ContourVertex> verts = new List<ContourVertex>();
                    ContourVertex curV = null;
                    for (int k = idx + 1; k < nextIdx; k++)
                    {
                        int c = pairs[k].Code;
                        string v = pairs[k].Value;
                        if (c == 70)
                        {
                            int fl;
                            if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out fl))
                                flags = fl;
                        }
                        else if (c == 230)
                        {
                            extZ = ParseD(v, extZ);
                        }
                        else if (c == 10)
                        {
                            if (curV != null) verts.Add(curV);
                            curV = new ContourVertex(ParseD(v, 0.0), 0.0, 0.0); // Reset 42 bulge on every 10 tag
                        }
                        else if (c == 20 && curV != null)
                        {
                            curV.Y = ParseD(v, 0.0);
                        }
                        else if (c == 42 && curV != null)
                        {
                            curV.Bulge = ParseD(v, 0.0);
                        }
                    }
                    if (curV != null) verts.Add(curV);

                    if (verts.Count >= 2)
                    {
                        ContourPath cp = new ContourPath();
                        cp.Name = "DXF Полилиния";
                        cp.Closed = ((flags & 1) != 0);
                        for (int vi = 0; vi < verts.Count; vi++)
                        {
                            double vx = verts[vi].X * scale;
                            double vy = verts[vi].Y * scale;
                            double vb = verts[vi].Bulge;
                            if (extZ < 0.0) { vx = -vx; vb = -vb; }
                            cp.Vertices.Add(new ContourVertex(vx, vy, vb));
                        }
                        NormalizeClosedDuplicate(cp);
                        if (cp.Vertices.Count >= 2) directPaths.Add(cp);
                    }
                }
                else if (entType == "POLYLINE")
                {
                    res.EntityCount++;
                    int polyFlags = 0;
                    double extZ = 1.0;
                    for (int k = idx + 1; k < nextIdx; k++)
                    {
                        int c = pairs[k].Code;
                        string v = pairs[k].Value;
                        if (c == 70)
                        {
                            int fl;
                            if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out fl))
                                polyFlags = fl;
                        }
                        else if (c == 230)
                        {
                            extZ = ParseD(v, extZ);
                        }
                    }

                    List<ContourVertex> verts = new List<ContourVertex>();
                    int subIdx = nextIdx;
                    while (subIdx < entitiesEndIdx)
                    {
                        if (pairs[subIdx].Code != 0) { subIdx++; continue; }
                        string subType = pairs[subIdx].Value.ToUpperInvariant();
                        int subNext = subIdx + 1;
                        while (subNext < entitiesEndIdx && pairs[subNext].Code != 0) subNext++;

                        if (subType == "VERTEX")
                        {
                            double vx = 0, vy = 0, vb = 0;
                            int vFlags = 0;
                            for (int k = subIdx + 1; k < subNext; k++)
                            {
                                int c = pairs[k].Code;
                                string v = pairs[k].Value;
                                if (c == 10) vx = ParseD(v, vx);
                                else if (c == 20) vy = ParseD(v, vy);
                                else if (c == 42) vb = ParseD(v, vb);
                                else if (c == 70)
                                {
                                    int vf;
                                    if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out vf))
                                        vFlags = vf;
                                }
                            }
                            if ((vFlags & 16) == 0) // skip spline control-frame vertex
                            {
                                vx *= scale; vy *= scale;
                                if ((polyFlags & 8) == 0 && extZ < 0.0) { vx = -vx; vb = -vb; }
                                verts.Add(new ContourVertex(vx, vy, vb));
                            }
                            subIdx = subNext;
                        }
                        else if (subType == "SEQEND")
                        {
                            nextIdx = subNext;
                            break;
                        }
                        else
                        {
                            // Malformed DXF without SEQEND: stop before consuming next entity
                            nextIdx = subIdx;
                            break;
                        }
                    }

                    if (verts.Count >= 2)
                    {
                        ContourPath cp = new ContourPath();
                        cp.Name = "DXF Полилиния";
                        cp.Closed = ((polyFlags & 1) != 0);
                        cp.Vertices.AddRange(verts);
                        NormalizeClosedDuplicate(cp);
                        if (cp.Vertices.Count >= 2) directPaths.Add(cp);
                    }
                }
                else if (entType == "SEQEND" || entType == "VERTEX")
                {
                    // Stray SEQEND/VERTEX outside POLYLINE
                }
                else
                {
                    res.SkippedEntityCount++;
                    if (skippedTypeSet.Add(entType)) res.SkippedTypes.Add(entType);
                }

                idx = nextIdx;
            }

            // 2. Chain loose LINE/ARC segments (0.05 mm tolerance)
            List<ContourPath> chained = ChainLooseSegments(looseSegs, 0.05);
            for (int i = 0; i < directPaths.Count; i++) res.Contours.Add(directPaths[i]);
            for (int i = 0; i < chained.Count; i++) res.Contours.Add(chained[i]);

            if (res.Contours.Count == 0)
            {
                res.Success = false;
                if (res.SkippedEntityCount > 0)
                    res.ErrorMessage = "Не найдено поддерживаемой геометрии (LINE/ARC/CIRCLE/POLYLINE). Пропущено: " + string.Join(", ", res.SkippedTypes.ToArray());
                else
                    res.ErrorMessage = "В DXF не найдено ни одного контура (LINE/ARC/CIRCLE/POLYLINE).";
                return res;
            }

            if (shiftToOrigin)
                res.ShiftToOrigin();
            else
                res.RecomputeBounds();

            StringBuilder notice = new StringBuilder();
            notice.Append("Единицы DXF: ").Append(unitName);
            notice.Append(" | Контуров: ").Append(res.Contours.Count);
            if (res.SkippedEntityCount > 0)
                notice.Append(" | Пропущено (").Append(res.SkippedEntityCount).Append("): ").Append(string.Join(", ", res.SkippedTypes.ToArray()));
            res.Notice = notice.ToString();
            res.Success = true;
            return res;
        }

        private static void NormalizeClosedDuplicate(ContourPath cp)
        {
            if (cp == null || cp.Vertices == null || cp.Vertices.Count < 2) return;
            List<ContourVertex> clean = new List<ContourVertex>();
            for (int i = 0; i < cp.Vertices.Count; i++)
            {
                ContourVertex v = cp.Vertices[i];
                if (clean.Count == 0)
                {
                    clean.Add(v);
                }
                else
                {
                    ContourVertex prev = clean[clean.Count - 1];
                    double d = Dist(prev.X, prev.Y, v.X, v.Y);
                    if (d > 1e-4) clean.Add(v);
                    else prev.Bulge = v.Bulge;
                }
            }
            if (clean.Count >= 3)
            {
                ContourVertex first = clean[0];
                ContourVertex last = clean[clean.Count - 1];
                double dClose = Dist(first.X, first.Y, last.X, last.Y);
                if (dClose < 1e-4)
                {
                    cp.Closed = true;
                    clean.RemoveAt(clean.Count - 1);
                }
            }
            cp.Vertices = clean;
        }

        private static long CellKey(double x, double y, double invCell)
        {
            int cx = (int)Math.Floor(x * invCell);
            int cy = (int)Math.Floor(y * invCell);
            return ((long)cx << 32) | (uint)cy;
        }

        private static void AddToGrid(Dictionary<long, List<int>> grid, long key, int idx)
        {
            List<int> bucket;
            if (!grid.TryGetValue(key, out bucket))
            {
                bucket = new List<int>(4);
                grid[key] = bucket;
            }
            bucket.Add(idx);
        }

        private static int FindNearestSeg(
            List<LooseSeg> segs, Dictionary<long, List<int>> grid, double invCell,
            double qx, double qy, double maxDistSq, bool preferStart, out bool reverseBest)
        {
            // O(1) average lookup via 3x3 cell neighborhood using squared distance (avoids O(n) scan & Math.Sqrt).
            int cx = (int)Math.Floor(qx * invCell);
            int cy = (int)Math.Floor(qy * invCell);
            int bestIdx = -1;
            double bestDistSq = maxDistSq;
            reverseBest = false;
            for (int ox = -1; ox <= 1; ox++)
            {
                for (int oy = -1; oy <= 1; oy++)
                {
                    List<int> bucket;
                    if (!grid.TryGetValue(((long)(cx + ox) << 32) | (uint)(cy + oy), out bucket)) continue;
                    for (int bi = 0; bi < bucket.Count; bi++)
                    {
                        int j = bucket[bi];
                        LooseSeg sg = segs[j];
                        if (sg.Used) continue;
                        double dx1 = sg.X1 - qx, dy1 = sg.Y1 - qy, d1 = dx1 * dx1 + dy1 * dy1;
                        double dx2 = sg.X2 - qx, dy2 = sg.Y2 - qy, d2 = dx2 * dx2 + dy2 * dy2;
                        if (preferStart)
                        {
                            if (d1 < bestDistSq || (d1 == bestDistSq && j < bestIdx)) { bestDistSq = d1; bestIdx = j; reverseBest = false; }
                            if (d2 < bestDistSq || (d2 == bestDistSq && j < bestIdx)) { bestDistSq = d2; bestIdx = j; reverseBest = true; }
                        }
                        else
                        {
                            if (d2 < bestDistSq || (d2 == bestDistSq && j < bestIdx)) { bestDistSq = d2; bestIdx = j; reverseBest = false; }
                            if (d1 < bestDistSq || (d1 == bestDistSq && j < bestIdx)) { bestDistSq = d1; bestIdx = j; reverseBest = true; }
                        }
                    }
                }
            }
            return bestIdx;
        }

        private static List<ContourPath> ChainLooseSegments(List<LooseSeg> segs, double tol)
        {
            List<ContourPath> result = new List<ContourPath>();
            if (segs == null || segs.Count == 0) return result;

            double cellSize = Math.Max(tol + 1e-9, 1e-4);
            double invCell = 1.0 / cellSize;
            double maxDistSq = (tol + 1e-9) * (tol + 1e-9);
            // Spatial hash turns endpoint chaining from O(n^2) to O(n) average.
            Dictionary<long, List<int>> grid = new Dictionary<long, List<int>>(segs.Count * 2);
            for (int i = 0; i < segs.Count; i++)
            {
                long k1 = CellKey(segs[i].X1, segs[i].Y1, invCell);
                long k2 = CellKey(segs[i].X2, segs[i].Y2, invCell);
                AddToGrid(grid, k1, i);
                if (k2 != k1) AddToGrid(grid, k2, i);
            }

            int chainIndex = 1;
            for (int i = 0; i < segs.Count; i++)
            {
                if (segs[i].Used) continue;
                LooseSeg seed = segs[i];
                seed.Used = true;
                segs[i] = seed;

                List<ContourVertex> chain = new List<ContourVertex>();
                chain.Add(new ContourVertex(seed.X1, seed.Y1, seed.Bulge));
                double headX = seed.X1, headY = seed.Y1;
                double tailX = seed.X2, tailY = seed.Y2;

                // Extend forward from tail
                while (true)
                {
                    bool reverseBest;
                    int bestIdx = FindNearestSeg(segs, grid, invCell, tailX, tailY, maxDistSq, true, out reverseBest);
                    if (bestIdx < 0) break;
                    LooseSeg nxt = segs[bestIdx];
                    nxt.Used = true;
                    segs[bestIdx] = nxt;

                    if (!reverseBest)
                    {
                        chain.Add(new ContourVertex(nxt.X1, nxt.Y1, nxt.Bulge));
                        tailX = nxt.X2; tailY = nxt.Y2;
                    }
                    else
                    {
                        chain.Add(new ContourVertex(nxt.X2, nxt.Y2, -nxt.Bulge));
                        tailX = nxt.X1; tailY = nxt.Y1;
                    }
                }

                // Extend backward from head using Add + single Reverse to avoid O(n^2) Insert(0).
                List<ContourVertex> backChain = null;
                while (true)
                {
                    bool reverseBest;
                    int bestIdx = FindNearestSeg(segs, grid, invCell, headX, headY, maxDistSq, false, out reverseBest);
                    if (bestIdx < 0) break;
                    LooseSeg prv = segs[bestIdx];
                    prv.Used = true;
                    segs[bestIdx] = prv;

                    if (backChain == null) backChain = new List<ContourVertex>();
                    if (!reverseBest)
                    {
                        backChain.Add(new ContourVertex(prv.X1, prv.Y1, prv.Bulge));
                        headX = prv.X1; headY = prv.Y1;
                    }
                    else
                    {
                        backChain.Add(new ContourVertex(prv.X2, prv.Y2, -prv.Bulge));
                        headX = prv.X2; headY = prv.Y2;
                    }
                }
                if (backChain != null)
                {
                    backChain.Reverse();
                    backChain.AddRange(chain);
                    chain = backChain;
                }

                bool closed = false;
                double dClose = Dist(tailX, tailY, chain[0].X, chain[0].Y);
                if (dClose <= tol && (chain.Count >= 3 || (chain.Count == 2 && (Math.Abs(chain[0].Bulge) > 1e-6 || Math.Abs(chain[1].Bulge) > 1e-6))))
                {
                    closed = true;
                }
                else
                {
                    chain.Add(new ContourVertex(tailX, tailY, 0.0));
                }

                ContourPath cp = new ContourPath();
                cp.Name = "DXF Контур #" + (chainIndex++);
                cp.Closed = closed;
                cp.Vertices = chain;
                NormalizeClosedDuplicate(cp);
                if (cp.Vertices.Count >= 2)
                    result.Add(cp);
            }
            return result;
        }

        private static double Dist(double x1, double y1, double x2, double y2)
        {
            double dx = x2 - x1;
            double dy = y2 - y1;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        private static double ParseD(string s, double def)
        {
            if (s == null || s.Length == 0) return def;
            double v;
            // Security invariant: reject NaN/Infinity coordinates from untrusted DXF files.
            if (double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v))
                return v;
            return def;
        }
    }
}
