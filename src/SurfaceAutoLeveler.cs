using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace NcStudioProbeGen
{
    public static class SurfaceAutoLeveler
    {
        public static double InterpolateZ(List<ScanPoint> gridPts, double x, double y, double refZ)
        {
            if (gridPts == null || gridPts.Count == 0) return 0.0;
            double wSum = 0.0;
            double zSum = 0.0;
            for (int i = 0; i < gridPts.Count; i++)
            {
                ScanPoint p = gridPts[i];
                double dx = x - p.X;
                double dy = y - p.Y;
                double d2 = dx * dx + dy * dy;
                if (d2 < 1e-8) return p.Z - refZ;
                double w = 1.0 / d2;
                wSum += w;
                zSum += w * p.Z;
            }
            if (wSum <= 0.0) return 0.0;
            return (zSum / wSum) - refZ;
        }

        private static bool TryParseWord(string line, char letter, out double val)
        {
            val = 0.0;
            int idx = line.IndexOf(letter);
            if (idx < 0) return false;
            int s = idx + 1;
            int e = s;
            while (e < line.Length && (char.IsDigit(line[e]) || line[e] == '.' || line[e] == '-' || line[e] == '+'))
                e++;
            if (e <= s) return false;
            return double.TryParse(line.Substring(s, e - s), NumberStyles.Float, CultureInfo.InvariantCulture, out val)
                && !double.IsNaN(val) && !double.IsInfinity(val);
        }

        public static string ApplyZMapToGCode(string gcode, List<ScanPoint> rawPts, double maxSegLen)
        {
            if (string.IsNullOrEmpty(gcode) || rawPts == null) return gcode;
            List<ScanPoint> gridPts = new List<ScanPoint>();
            double refZ = 0.0;
            for (int i = 0; i < rawPts.Count; i++)
            {
                ScanPoint p = rawPts[i];
                if (p != null && (p.DirTag == "Z-" || p.DirTag == "GRID" || p.DirTag == "LVL"))
                {
                    gridPts.Add(p);
                    refZ += p.Z;
                }
            }
            if (gridPts.Count < 3) return gcode;
            refZ /= gridPts.Count;
            double segCap = Math.Max(0.5, maxSegLen);

            StringBuilder sb = new StringBuilder(gcode.Length + 512);
            sb.AppendLine("' AUTO-LEVEL Z-MAP APPLIED [" + gridPts.Count.ToString(CultureInfo.InvariantCulture) + " PTS, REF_Z=" + CamProjectGenerator.FmtM(refZ) + "]");

            double curX = 0.0, curY = 0.0, curZ = 0.0;
            bool absMode = true;
            int motionMode = 0; // 0=G00, 1=G01, 2=G02, 3=G03

            using (StringReader sr = new StringReader(gcode))
            {
                string rawLine;
                while ((rawLine = sr.ReadLine()) != null)
                {
                    string trim = rawLine.Trim();
                    if (trim.Length == 0 || trim.StartsWith("'"))
                    {
                        sb.AppendLine(rawLine);
                        continue;
                    }
                    string up = trim.ToUpperInvariant();
                    if (up.Contains("G91")) absMode = false;
                    if (up.Contains("G90") && !up.Contains("G904") && !up.Contains("G906")) absMode = true;

                    bool isG00 = (up.StartsWith("G00 ") || up.StartsWith("G0 "));
                    bool isG01 = (up.StartsWith("G01 ") || up.StartsWith("G1 "));
                    bool isArc = (up.StartsWith("G02 ") || up.StartsWith("G2 ") || up.StartsWith("G03 ") || up.StartsWith("G3 "));
                    if (isG00) motionMode = 0;
                    else if (isG01) motionMode = 1;
                    else if (isArc) motionMode = (up.StartsWith("G02") || up.StartsWith("G2 ")) ? 2 : 3;

                    double vx, vy, vz, vf;
                    bool hasX = TryParseWord(up, 'X', out vx);
                    bool hasY = TryParseWord(up, 'Y', out vy);
                    bool hasZ = TryParseWord(up, 'Z', out vz);
                    bool hasF = TryParseWord(up, 'F', out vf);

                    if (absMode && isArc)
                    {
                        double nxArc = hasX ? vx : curX;
                        double nyArc = hasY ? vy : curY;
                        double targetZ = hasZ ? vz : curZ;
                        if (targetZ < refZ + 0.5)
                        {
                            double dzArc = InterpolateZ(gridPts, nxArc, nyArc, refZ);
                            if (hasZ)
                            {
                                int zPos = up.IndexOf('Z');
                                if (zPos >= 0)
                                {
                                    int zEnd = zPos + 1;
                                    while (zEnd < trim.Length && (char.IsDigit(trim[zEnd]) || trim[zEnd] == '.' || trim[zEnd] == '-' || trim[zEnd] == '+'))
                                        zEnd++;
                                    string patched = trim.Substring(0, zPos + 1) + CamProjectGenerator.FmtM(vz + dzArc) + trim.Substring(zEnd);
                                    sb.AppendLine(patched);
                                }
                                else
                                {
                                    sb.AppendLine(rawLine);
                                }
                            }
                            else
                            {
                                int cmt = trim.IndexOf('\'');
                                string patched = (cmt >= 0)
                                    ? (trim.Substring(0, cmt).TrimEnd() + " Z" + CamProjectGenerator.FmtM(curZ + dzArc) + " " + trim.Substring(cmt))
                                    : (trim + " Z" + CamProjectGenerator.FmtM(curZ + dzArc));
                                sb.AppendLine(patched);
                            }
                        }
                        else
                        {
                            sb.AppendLine(rawLine);
                        }
                        curX = nxArc; curY = nyArc;
                        if (hasZ) curZ = vz;
                        continue;
                    }

                    if (!absMode || up.Contains("G92") || up.Contains("G904") || isArc || (!hasX && !hasY && !hasZ))
                    {
                        if (absMode)
                        {
                            if (hasX) curX = vx;
                            if (hasY) curY = vy;
                            if (hasZ) curZ = vz;
                        }
                        sb.AppendLine(rawLine);
                        continue;
                    }

                    double nx = hasX ? vx : curX;
                    double ny = hasY ? vy : curY;
                    double nz = hasZ ? vz : curZ;

                    if (motionMode == 1 && (hasX || hasY || hasZ) && nz < refZ + 0.5)
                    {
                        double distXY = Math.Sqrt((nx - curX) * (nx - curX) + (ny - curY) * (ny - curY));
                        int nSub = Math.Max(1, (int)Math.Ceiling(distXY / segCap));
                        for (int k = 1; k <= nSub; k++)
                        {
                            double t = (double)k / nSub;
                            double sx = curX + (nx - curX) * t;
                            double sy = curY + (ny - curY) * t;
                            double sz = curZ + (nz - curZ) * t;
                            double dz = InterpolateZ(gridPts, sx, sy, refZ);
                            sb.Append("G01 X");
                            sb.Append(CamProjectGenerator.FmtM(sx));
                            sb.Append(" Y");
                            sb.Append(CamProjectGenerator.FmtM(sy));
                            sb.Append(" Z");
                            sb.Append(CamProjectGenerator.FmtM(sz + dz));
                            if (hasF && k == 1)
                            {
                                sb.Append(" F");
                                sb.Append(CamProjectGenerator.FmtM(vf));
                            }
                            sb.AppendLine();
                        }
                    }
                    else
                    {
                        sb.AppendLine(rawLine);
                    }
                    curX = nx; curY = ny; curZ = nz;
                }
            }
            return sb.ToString();
        }
    }
}
