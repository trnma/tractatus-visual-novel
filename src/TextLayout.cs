using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Text;

namespace TractatusVN
{
    enum FK { Serif, SerifItalic, Math, Sans, SansItalic, Mono, MonoMath }

    class Item { public string Text; public FK Font; public float X; public bool Space; /* a word space comes before it */ }

    class Line
    {
        public List<Item> Items = new List<Item>();
        public float H;
        public float Gap;       // extra space above (paragraph break)
        public string Figure;   // non-null: draw this figure instead of text
        public int Chars;
    }

    class Page { public List<Line> Lines = new List<Line>(); public int Chars; }

    /// <summary>Fonts in pixel units so they scale with the logical 1280x720 canvas.</summary>
    static class Fonts
    {
        public static Font[] F = new Font[7];
        public static float[] Ascent = new float[7];
        public static float SpaceSerif, SpaceSans;
        public static readonly StringFormat Typo = (StringFormat)StringFormat.GenericTypographic.Clone();

        public static string SerifName, MathName, SansName, MonoName;

        static string Pick(params string[] names)
        {
            var installed = new InstalledFontCollection();
            foreach (string n in names)
                foreach (FontFamily f in installed.Families)
                    if (string.Equals(f.Name, n, StringComparison.OrdinalIgnoreCase)) return f.Name;
            return "Arial";
        }

        public static void Init()
        {
            Typo.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
            SerifName = Pick("Cambria", "Georgia", "Times New Roman");
            MathName = Pick("Cambria Math", "Segoe UI Symbol", SerifName);
            SansName = Pick("Segoe UI", "Arial");
            MonoName = Pick("Consolas", "Courier New");
            Set(FK.Serif, SerifName, 23, FontStyle.Regular);
            Set(FK.SerifItalic, SerifName, 23, FontStyle.Italic);
            Set(FK.Math, MathName, 22, FontStyle.Regular);
            Set(FK.Sans, SansName, 22, FontStyle.Regular);
            Set(FK.SansItalic, SansName, 22, FontStyle.Italic);
            Set(FK.Mono, MonoName, 17, FontStyle.Regular);
            Set(FK.MonoMath, MathName, 16, FontStyle.Regular);
            using (var bmp = new Bitmap(4, 4))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                SpaceSerif = Width(g, "a a", FK.Serif) - Width(g, "aa", FK.Serif);
                SpaceSans = Width(g, "a a", FK.Sans) - Width(g, "aa", FK.Sans);
            }
        }

        static void Set(FK k, string name, float px, FontStyle st)
        {
            var f = new Font(name, px, st, GraphicsUnit.Pixel);
            F[(int)k] = f;
            Ascent[(int)k] = px * f.FontFamily.GetCellAscent(st) / f.FontFamily.GetEmHeight(st);
        }

        static readonly Dictionary<string, float> cache = new Dictionary<string, float>();

        public static float Width(Graphics g, string s, FK k)
        {
            string key = (int)k + "\u0001" + s;
            float w;
            if (cache.TryGetValue(key, out w)) return w;
            w = g.MeasureString(s, F[(int)k], PointF.Empty, Typo).Width;
            cache[key] = w;
            return w;
        }
    }

    static class TextLayout
    {
        public const float LineH = 31f, MonoH = 21f, FigH = 190f;

        static bool IsMath(string s, int i)
        {
            char c = s[i];
            if (i + 1 < s.Length && s[i + 1] == '̅') return true;
            if (c == '̅') return true;
            if (c >= '⁰' && c <= '₟') return true;
            if (c == '¹' || c == '²' || c == '³') return true;
            return "∃∨⊃≡⊢ℵΣ♭♯≠⊂".IndexOf(c) >= 0;
        }

        /// <summary>Split a word into runs so symbols missing from text fonts use the math font.</summary>
        static List<Item> Segments(string word, FK baseFont, FK mathFont)
        {
            var list = new List<Item>();
            var sb = new StringBuilder();
            bool cur = false;
            for (int i = 0; i < word.Length; i++)
            {
                bool m = IsMath(word, i);
                if (sb.Length > 0 && m != cur)
                {
                    list.Add(new Item { Text = sb.ToString(), Font = cur ? mathFont : baseFont });
                    sb.Length = 0;
                }
                cur = m;
                sb.Append(word[i]);
            }
            if (sb.Length > 0) list.Add(new Item { Text = sb.ToString(), Font = cur ? mathFont : baseFont });
            return list;
        }

        static int CharCount(Line l)
        {
            if (l.Figure != null) return 1;
            int n = 0;
            foreach (Item it in l.Items) n += it.Text.Length;
            return n;
        }

        public static List<Line> Paragraph(Graphics g, string para, bool sans, float width)
        {
            var lines = new List<Line>();
            foreach (string part in para.Split('\n'))
            {
                if (part.StartsWith("[[FIG:"))
                {
                    lines.Add(new Line { Figure = part.Substring(6, part.Length - 8), H = FigH });
                    continue;
                }
                if (part.StartsWith("|"))
                {
                    var l = new Line { H = MonoH };
                    float x = 0;
                    foreach (Item it in Segments(part.Substring(1), FK.Mono, FK.MonoMath))
                    {
                        it.X = x;
                        x += Fonts.Width(g, it.Text, it.Font);
                        l.Items.Add(it);
                    }
                    lines.Add(l);
                    continue;
                }
                WrapText(g, part, sans, width, lines);
            }
            foreach (Line l in lines) l.Chars = CharCount(l);
            return lines;
        }

        static void WrapText(Graphics g, string text, bool sans, float width, List<Line> lines)
        {
            // tokens: words with an italic flag (\x0e on, \x0f off)
            var words = new List<KeyValuePair<string, bool>>();
            bool italic = false;
            var sb = new StringBuilder();
            bool wordItalic = false;
            foreach (char c in text + " ")
            {
                if (c == '\x0e' || c == '\x0f')
                {
                    if (sb.Length > 0) { words.Add(new KeyValuePair<string, bool>(sb.ToString(), wordItalic)); sb.Length = 0; words.Add(new KeyValuePair<string, bool>(null, false)); }
                    italic = c == '\x0e';
                    continue;
                }
                if (c == ' ')
                {
                    if (sb.Length > 0) words.Add(new KeyValuePair<string, bool>(sb.ToString(), wordItalic));
                    else if (words.Count > 0 && words[words.Count - 1].Key == null) words.RemoveAt(words.Count - 1);
                    sb.Length = 0;
                    continue;
                }
                if (sb.Length == 0) wordItalic = italic;
                sb.Append(c);
            }

            FK baseF = sans ? FK.Sans : FK.Serif, itF = sans ? FK.SansItalic : FK.SerifItalic;
            float space = sans ? Fonts.SpaceSans : Fonts.SpaceSerif;
            var line = new Line { H = LineH };
            float x = 0;
            bool glue = false; // previous token ended at a style change, not a space
            foreach (var w in words)
            {
                if (w.Key == null) { glue = true; continue; }
                var segs = Segments(w.Key.Replace(' ', ' '), w.Value ? itF : baseF, FK.Math);
                float ww = 0;
                foreach (Item it in segs) ww += Fonts.Width(g, it.Text, it.Font);
                float gap = (x > 0 && !glue) ? space : 0;
                if (x > 0 && x + gap + ww > width)
                {
                    lines.Add(line);
                    line = new Line { H = LineH };
                    x = 0; gap = 0;
                }
                x += gap;
                if (segs.Count > 0) segs[0].Space = !glue;
                foreach (Item it in segs)
                {
                    it.X = x;
                    x += Fonts.Width(g, it.Text, it.Font);
                    line.Items.Add(it);
                }
                glue = false;
            }
            if (line.Items.Count > 0) lines.Add(line);
        }

        public static List<Page> Paginate(Graphics g, IList<string> paras, bool sans, float width, float maxH)
        {
            var pages = new List<Page>();
            var page = new Page();
            float h = 0;
            bool first = true;
            foreach (string para in paras)
            {
                var lines = Paragraph(g, para, sans, width);
                for (int i = 0; i < lines.Count; i++)
                {
                    Line l = lines[i];
                    l.Gap = (i == 0 && !first) ? 10f : 0f;
                    if (page.Lines.Count > 0 && h + l.Gap + l.H > maxH)
                    {
                        pages.Add(page);
                        page = new Page();
                        h = 0;
                        l.Gap = 0;
                    }
                    page.Lines.Add(l);
                    page.Chars += l.Chars;
                    h += l.Gap + l.H;
                }
                first = false;
            }
            if (page.Lines.Count > 0) pages.Add(page);
            return pages;
        }

        const float Soft = 10f;   // characters over which newly revealed text fades in

        /// <summary>Draw a page, revealing the first <paramref name="budget"/> characters; the last few fade in softly.</summary>
        public static void Draw(Graphics g, Page page, float x0, float y0, float budget, Color color, Action<Graphics, string, RectangleF> drawFigure)
        {
            float y = y0;
            float pos = 0;   // characters before the current item
            using (var br = new SolidBrush(color))
            {
                foreach (Line l in page.Lines)
                {
                    y += l.Gap;
                    if (pos >= budget) break;
                    if (l.Figure != null)
                    {
                        drawFigure(g, l.Figure, new RectangleF(x0, y, 1080, l.H));
                        pos += 1;
                        y += l.H;
                        continue;
                    }
                    bool mono = l.H == MonoH;
                    float baseline = y + (mono ? Fonts.Ascent[(int)FK.Mono] : Fonts.Ascent[(int)FK.Serif]);
                    foreach (Item it in l.Items)
                    {
                        if (pos >= budget) break;
                        float local = budget - pos;
                        pos += it.Text.Length;
                        Font f = Fonts.F[(int)it.Font];
                        float tx = x0 + it.X, ty = baseline - Fonts.Ascent[(int)it.Font];
                        if (local >= it.Text.Length + Soft) { g.DrawString(it.Text, f, br, tx, ty, Fonts.Typo); continue; }

                        // fading edge: solid up to (local - Soft) characters, transparent at local
                        int n = Math.Min(it.Text.Length, (int)Math.Ceiling(local));
                        string t = it.Text.Substring(0, n);
                        float em = f.Size * 0.5f;
                        float wFull = (int)local > 0 ? g.MeasureString(it.Text.Substring(0, Math.Min(n, (int)local)), f, PointF.Empty, Fonts.Typo).Width : 0;
                        float xb = tx + wFull + (local - Math.Min(n, (int)local)) * em;
                        float xa = xb - Soft * em;
                        float x1 = tx + 2000;
                        var rect = new RectangleF(xa - 2000, ty, x1 - (xa - 2000), 10);
                        using (var lg = new LinearGradientBrush(rect, color, color, 0f))
                        {
                            var cb = new ColorBlend(4);
                            cb.Colors = new[] { color, color, Color.FromArgb(0, color), Color.FromArgb(0, color) };
                            cb.Positions = new[] { 0f, 2000f / rect.Width, (xb - rect.X) / rect.Width, 1f };
                            lg.InterpolationColors = cb;
                            g.DrawString(t, f, lg, tx, ty, Fonts.Typo);
                        }
                    }
                    y += l.H;
                }
            }
        }
    }
}
