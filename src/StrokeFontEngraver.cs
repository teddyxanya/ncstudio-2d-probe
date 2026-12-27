using System;
using System.Collections.Generic;
using System.Drawing;

namespace NcStudioProbeGen
{
    /// <summary>
    /// Single-line CNC engraving stroke font supporting Latin, Cyrillic, digits, and common punctuation.
    /// Coordinates per glyph are normalized to X in [0..4], Y in [0..6] (baseline Y=0, cap height Y=6).
    /// </summary>
    public static class StrokeFontEngraver
    {
        public const int MaxEngraveChars = 256;

        // Pre-parsed once at type init to avoid Split/float.TryParse on every redraw and G-code regen.
        private static readonly Dictionary<char, PointF[][]> Glyphs = BuildGlyphTable();

        private static Dictionary<char, PointF[][]> BuildGlyphTable()
        {
            Dictionary<char, string[]> d = new Dictionary<char, string[]>();

            // Digits 0-9
            d['0'] = new string[] { "1,0 3,0 4,1 4,5 3,6 1,6 0,5 0,1 1,0", "0.5,1 3.5,5" };
            d['1'] = new string[] { "1,5 2,6 2,0", "1,0 3,0" };
            d['2'] = new string[] { "0,5 1,6 3,6 4,5 4,4 0,0 4,0" };
            d['3'] = new string[] { "0,5 1,6 3,6 4,5 4,4 3,3 1.5,3", "3,3 4,2 4,1 3,0 1,0 0,1" };
            d['4'] = new string[] { "3,0 3,6 0,2 4,2" };
            d['5'] = new string[] { "4,6 0,6 0,3.5 3,3.5 4,2.5 4,1 3,0 1,0 0,1" };
            d['6'] = new string[] { "3.5,6 1,6 0,5 0,1 1,0 3,0 4,1 4,2.5 3,3.5 0,3.5" };
            d['7'] = new string[] { "0,6 4,6 1.5,0" };
            d['8'] = new string[] { "1,3 0,4 0,5 1,6 3,6 4,5 4,4 3,3 1,3 0,2 0,1 1,0 3,0 4,1 4,2 3,3" };
            d['9'] = new string[] { "4,2.5 1,2.5 0,3.5 0,5 1,6 3,6 4,5 4,1 3,0 0.5,0" };

            // Latin A-Z
            d['A'] = new string[] { "0,0 2,6 4,0", "0.7,2 3.3,2" };
            d['B'] = new string[] { "0,0 0,6 3,6 4,5 4,4 3,3 0,3", "3,3 4,2 4,1 3,0 0,0" };
            d['C'] = new string[] { "4,5 3,6 1,6 0,5 0,1 1,0 3,0 4,1" };
            d['D'] = new string[] { "0,0 0,6 2.5,6 4,4.5 4,1.5 2.5,0 0,0" };
            d['E'] = new string[] { "4,6 0,6 0,0 4,0", "0,3 3,3" };
            d['F'] = new string[] { "4,6 0,6 0,0", "0,3 3,3" };
            d['G'] = new string[] { "4,5 3,6 1,6 0,5 0,1 1,0 3,0 4,1 4,3 2,3" };
            d['H'] = new string[] { "0,0 0,6", "4,0 4,6", "0,3 4,3" };
            d['I'] = new string[] { "1,6 3,6", "2,6 2,0", "1,0 3,0" };
            d['J'] = new string[] { "1,6 4,6", "3,6 3,1 2,0 1,0 0,1" };
            d['K'] = new string[] { "0,0 0,6", "4,6 0,3 4,0" };
            d['L'] = new string[] { "0,6 0,0 4,0" };
            d['M'] = new string[] { "0,0 0,6 2,2.5 4,6 4,0" };
            d['N'] = new string[] { "0,0 0,6 4,0 4,6" };
            d['O'] = new string[] { "1,0 3,0 4,1 4,5 3,6 1,6 0,5 0,1 1,0" };
            d['P'] = new string[] { "0,0 0,6 3,6 4,5 4,4 3,3 0,3" };
            d['Q'] = new string[] { "1,0 3,0 4,1 4,5 3,6 1,6 0,5 0,1 1,0", "2.5,1.5 4,0" };
            d['R'] = new string[] { "0,0 0,6 3,6 4,5 4,4 3,3 0,3", "2,3 4,0" };
            d['S'] = new string[] { "4,5 3,6 1,6 0,5 0,4 1,3 3,3 4,2 4,1 3,0 1,0 0,1" };
            d['T'] = new string[] { "0,6 4,6", "2,6 2,0" };
            d['U'] = new string[] { "0,6 0,1 1,0 3,0 4,1 4,6" };
            d['V'] = new string[] { "0,6 2,0 4,6" };
            d['W'] = new string[] { "0,6 1,0 2,3.5 3,0 4,6" };
            d['X'] = new string[] { "0,6 4,0", "4,6 0,0" };
            d['Y'] = new string[] { "0,6 2,3 4,6", "2,3 2,0" };
            d['Z'] = new string[] { "0,6 4,6 0,0 4,0" };

            // Cyrillic А-Я, Ё
            d['А'] = d['A'];
            d['Б'] = new string[] { "4,6 0,6 0,0 3,0 4,1 4,2.5 3,3.5 0,3.5" };
            d['В'] = d['B'];
            d['Г'] = new string[] { "0,0 0,6 4,6" };
            d['Д'] = new string[] { "0,0 0,1 4,1 4,0", "0.6,1 1.2,6 3.4,6 3.4,1" };
            d['Е'] = d['E'];
            d['Ё'] = new string[] { "4,6 0,6 0,0 4,0", "0,3 3,3", "1,6.8 1.4,6.8", "2.6,6.8 3,6.8" };
            d['Ж'] = new string[] { "0,6 4,0", "4,6 0,0", "2,6 2,0" };
            d['З'] = d['3'];
            d['И'] = new string[] { "0,6 0,0 4,6 4,0" };
            d['Й'] = new string[] { "0,6 0,0 4,6 4,0", "1.2,6.8 2,6.4 2.8,6.8" };
            d['К'] = d['K'];
            d['Л'] = new string[] { "0,0 0.5,0 1.2,6 3.8,6 3.8,0" };
            d['М'] = d['M'];
            d['Н'] = d['H'];
            d['О'] = d['O'];
            d['П'] = new string[] { "0,0 0,6 4,6 4,0" };
            d['Р'] = d['P'];
            d['С'] = d['C'];
            d['Т'] = d['T'];
            d['У'] = new string[] { "0,6 2,2.5 4,6", "2,2.5 1,0 0,0" };
            d['Ф'] = new string[] { "2,6 2,0", "1,1.5 3,1.5 4,2.5 4,4.5 3,5.5 1,5.5 0,4.5 0,2.5 1,1.5" };
            d['Х'] = d['X'];
            d['Ц'] = new string[] { "0,6 0,0.6 3.6,0.6 3.6,6", "3.6,0.6 4.2,0.6 4.2,0" };
            d['Ч'] = new string[] { "0,6 0,3.5 1,2.8 4,2.8", "4,6 4,0" };
            d['Ш'] = new string[] { "0,6 0,0 4,0 4,6", "2,6 2,0" };
            d['Щ'] = new string[] { "0,6 0,0.6 3.8,0.6 3.8,6", "1.9,6 1.9,0.6", "3.8,0.6 4.3,0.6 4.3,0" };
            d['Ъ'] = new string[] { "0,6 1,6 1,0 3.2,0 4,0.8 4,2.2 3.2,3 1,3" };
            d['Ы'] = new string[] { "0,6 0,0 2.2,0 2.8,0.8 2.8,2.2 2.2,3 0,3", "4,6 4,0" };
            d['Ь'] = new string[] { "0,6 0,0 3,0 4,1 4,2 3,3 0,3" };
            d['Э'] = new string[] { "0,5 1,6 3,6 4,5 4,1 3,0 1,0 0,1", "1,3 4,3" };
            d['Ю'] = new string[] { "0,6 0,0", "0,3 1.4,3", "2,1 3.4,1 4,2 4,4 3.4,5 2,5 1.4,4 1.4,2 2,1" };
            d['Я'] = new string[] { "4,0 4,6 1,6 0,5 0,4 1,3 4,3", "2,3 0,0" };

            // Punctuation & symbols
            d['-'] = new string[] { "0.5,3 3.5,3" };
            d['+'] = new string[] { "0.5,3 3.5,3", "2,1.5 2,4.5" };
            d['='] = new string[] { "0.5,2.2 3.5,2.2", "0.5,3.8 3.5,3.8" };
            d['_'] = new string[] { "0,0 4,0" };
            d['.'] = new string[] { "1.8,0 2.2,0 2.2,0.4 1.8,0.4 1.8,0" };
            d[','] = new string[] { "2.2,0.5 1.6,-0.6" };
            d[':'] = new string[] { "1.8,1 2.2,1 2.2,1.4 1.8,1.4 1.8,1", "1.8,4 2.2,4 2.2,4.4 1.8,4.4 1.8,4" };
            d[';'] = new string[] { "1.8,4 2.2,4 2.2,4.4 1.8,4.4 1.8,4", "2.2,1 1.6,-0.4" };
            d['/'] = new string[] { "0.5,0 3.5,6" };
            d['\\'] = new string[] { "0.5,6 3.5,0" };
            d['('] = new string[] { "3,6 1.5,4.5 1.5,1.5 3,0" };
            d[')'] = new string[] { "1,6 2.5,4.5 2.5,1.5 1,0" };
            d['['] = new string[] { "3,6 1.5,6 1.5,0 3,0" };
            d[']'] = new string[] { "1,6 2.5,6 2.5,0 1,0" };
            d['!'] = new string[] { "2,6 2,1.8", "1.8,0 2.2,0 2.2,0.4 1.8,0.4 1.8,0" };
            d['?'] = new string[] { "0.5,5 1.5,6 3,6 4,5 4,4 2,2.5 2,1.8", "1.8,0 2.2,0 2.2,0.4 1.8,0.4 1.8,0" };
            d['°'] = new string[] { "1.5,4.5 2.5,4.5 3,5 2.5,5.5 1.5,5.5 1,5 1.5,4.5" };
            d['Ø'] = new string[] { "1,0.8 3,0.8 4,1.8 4,4.2 3,5.2 1,5.2 0,4.2 0,1.8 1,0.8", "0.2,0 3.8,6" };
            d['#'] = new string[] { "1.2,0 1.6,6", "2.8,0 3.2,6", "0.2,2 3.8,2", "0.4,4 4,4" };
            d['*'] = new string[] { "2,1.5 2,4.5", "0.7,2.2 3.3,3.8", "0.7,3.8 3.3,2.2" };
            d['%'] = new string[] { "0.5,0 3.5,6", "0.5,4.8 1.3,4.8 1.3,5.6 0.5,5.6 0.5,4.8", "2.7,0.4 3.5,0.4 3.5,1.2 2.7,1.2 2.7,0.4" };
            d[' '] = new string[0];

            Dictionary<char, PointF[][]> parsed = new Dictionary<char, PointF[][]>(d.Count);
            Dictionary<string[], PointF[][]> rawCache = new Dictionary<string[], PointF[][]>();
            foreach (KeyValuePair<char, string[]> kv in d)
            {
                PointF[][] strokes;
                if (!rawCache.TryGetValue(kv.Value, out strokes))
                {
                    strokes = new PointF[kv.Value.Length][];
                    for (int i = 0; i < kv.Value.Length; i++)
                        strokes[i] = ParseStroke(kv.Value[i]);
                    rawCache[kv.Value] = strokes;
                }
                parsed[kv.Key] = strokes;
            }
            return parsed;
        }

        private static PointF[] ParseStroke(string s)
        {
            List<PointF> pts = new List<PointF>();
            if (string.IsNullOrEmpty(s)) return new PointF[0];
            string[] tokens = s.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < tokens.Length; i++)
            {
                string[] xy = tokens[i].Split(',');
                if (xy.Length == 2)
                {
                    float x, y;
                    if (float.TryParse(xy[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out x) &&
                        float.TryParse(xy[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out y))
                    {
                        pts.Add(new PointF(x, y));
                    }
                }
            }
            return pts.ToArray();
        }

        public static void MeasureText(string text, double heightMm, out double widthMm, out double heightOutMm)
        {
            double h = Math.Max(1.0, heightMm);
            heightOutMm = h;
            if (string.IsNullOrEmpty(text))
            {
                widthMm = h * 0.67;
                return;
            }
            int len = Math.Min(text.Length, MaxEngraveChars);
            double unit = h / 6.0;
            double glyphW = 4.0 * unit;
            double gap = 1.4 * unit;
            widthMm = len * glyphW + Math.Max(0, len - 1) * gap;
        }

        /// <summary>
        /// Builds transformed polylines in local workpiece coordinates centered at (centerX, centerY).
        /// </summary>
        public static List<List<PointF>> BuildTextStrokes(
            string text,
            double heightMm,
            double angleDeg,
            bool mirrorX,
            double centerX,
            double centerY)
        {
            List<List<PointF>> result = new List<List<PointF>>();
            if (string.IsNullOrEmpty(text)) return result;

            string capped = (text.Length > MaxEngraveChars) ? text.Substring(0, MaxEngraveChars) : text;
            string upper = capped.ToUpperInvariant();
            double h = Math.Max(1.0, heightMm);
            double unit = h / 6.0;
            double glyphW = 4.0 * unit;
            double gap = 1.4 * unit;
            double totalW = upper.Length * glyphW + Math.Max(0, upper.Length - 1) * gap;
            double halfW = totalW * 0.5;
            double halfH = h * 0.5;

            double rad = angleDeg * Math.PI / 180.0;
            double cosA = Math.Cos(rad);
            double sinA = Math.Sin(rad);

            for (int ci = 0; ci < upper.Length; ci++)
            {
                char ch = upper[ci];
                PointF[][] glyphStrokes;
                if (!Glyphs.TryGetValue(ch, out glyphStrokes))
                    continue;
                double xBase = ci * (glyphW + gap);
                for (int si = 0; si < glyphStrokes.Length; si++)
                {
                    PointF[] raw = glyphStrokes[si];
                    if (raw.Length < 2) continue;
                    List<PointF> transformed = new List<PointF>(raw.Length);
                    for (int pi = 0; pi < raw.Length; pi++)
                    {
                        double lx = (xBase + raw[pi].X * unit) - halfW;
                        double ly = (raw[pi].Y * unit) - halfH;
                        if (mirrorX) lx = -lx;
                        double rx = centerX + lx * cosA - ly * sinA;
                        double ry = centerY + lx * sinA + ly * cosA;
                        transformed.Add(new PointF((float)rx, (float)ry));
                    }
                    result.Add(transformed);
                }
            }
            return result;
        }
    }
}
