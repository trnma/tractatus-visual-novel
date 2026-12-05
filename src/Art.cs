using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace TractatusVN
{
    enum Expr { Neutral, Think, Puzzled, Smile, Serious, Sad, Closed }

    /// <summary>Everything is drawn with GDI+ shapes; the game ships no image files.</summary>
    static class Art
    {
        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }
        static Color A(Color c, float a) { return Color.FromArgb(Math.Max(0, Math.Min(255, (int)(a * 255))), c); }

        // ------------------------------------------------------------------ character

        /// <summary>Anton: a generic young man in a dark coat. cx = horizontal centre, alpha 0..1.</summary>
        public static void DrawCharacter(Graphics g, float cx, Expr e, bool talking, float t, float alpha, float blinkPhase)
        {
            if (alpha <= 0.01f) return;
            Color skin = A(C(0xF1D1B5), alpha), skinShade = A(C(0xDDB394), alpha);
            Color hair = A(C(0x3A2A21), alpha), hairHi = A(C(0x5A4334), alpha);
            Color coat = A(C(0x2C374A), alpha), coatDark = A(C(0x202938), alpha);
            Color shirt = A(C(0xECE8E1), alpha), line = A(C(0x3B2A22), alpha);

            float bob = (float)Math.Sin(t * 1.7) * 1.6f;
            float hy = bob * 0.6f;   // head offset

            // ---- body
            using (var p = new GraphicsPath())
            {
                p.AddBezier(cx - 190, 720, cx - 186, 470, cx - 170, 360 + bob, cx - 60, 338 + bob);
                p.AddLine(cx - 60, 338 + bob, cx + 60, 338 + bob);
                p.AddBezier(cx + 60, 338 + bob, cx + 170, 360 + bob, cx + 186, 470, cx + 190, 720);
                p.CloseFigure();
                using (var b = new SolidBrush(coat)) g.FillPath(b, p);
            }
            // neck
            using (var b = new SolidBrush(skin)) g.FillRectangle(b, cx - 21, 268 + hy, 42, 80 + bob);
            using (var b = new SolidBrush(skinShade)) g.FillEllipse(b, cx - 24, 278 + hy, 48, 26);
            // shirt V
            using (var b = new SolidBrush(shirt))
                g.FillPolygon(b, new[] { new PointF(cx - 40, 336 + bob), new PointF(cx + 40, 336 + bob), new PointF(cx, 430 + bob) });
            using (var b = new SolidBrush(skin))
                g.FillPolygon(b, new[] { new PointF(cx - 21, 336 + bob), new PointF(cx + 21, 336 + bob), new PointF(cx, 372 + bob) });
            // lapels
            using (var b = new SolidBrush(coatDark))
            {
                g.FillPolygon(b, new[] { new PointF(cx - 62, 338 + bob), new PointF(cx - 40, 336 + bob), new PointF(cx, 440 + bob), new PointF(cx - 30, 520) , new PointF(cx - 78, 380 + bob) });
                g.FillPolygon(b, new[] { new PointF(cx + 62, 338 + bob), new PointF(cx + 40, 336 + bob), new PointF(cx, 440 + bob), new PointF(cx + 30, 520), new PointF(cx + 78, 380 + bob) });
            }
            using (var pen = new Pen(A(C(0x161C27), alpha), 2f))
            {
                g.DrawLine(pen, cx - 120, 420 + bob, cx - 132, 720);
                g.DrawLine(pen, cx + 120, 420 + bob, cx + 132, 720);
            }

            // ---- head
            float y = hy;
            // back hair
            using (var p = new GraphicsPath())
            {
                p.AddClosedCurve(new[] {
                    new PointF(cx - 86, 215 + y), new PointF(cx - 94, 140 + y), new PointF(cx - 66, 86 + y), new PointF(cx, 66 + y),
                    new PointF(cx + 66, 86 + y), new PointF(cx + 94, 140 + y), new PointF(cx + 86, 215 + y), new PointF(cx, 190 + y) }, 0.5f);
                using (var b = new SolidBrush(hair)) g.FillPath(b, p);
            }
            // ears
            using (var b = new SolidBrush(skin))
            {
                g.FillEllipse(b, cx - 86, 192 + y, 20, 40);
                g.FillEllipse(b, cx + 66, 192 + y, 20, 40);
            }
            // face
            using (var p = new GraphicsPath())
            {
                p.AddClosedCurve(new[] {
                    new PointF(cx - 72, 165 + y), new PointF(cx - 70, 222 + y), new PointF(cx - 44, 272 + y), new PointF(cx, 292 + y),
                    new PointF(cx + 44, 272 + y), new PointF(cx + 70, 222 + y), new PointF(cx + 72, 165 + y), new PointF(cx + 52, 112 + y),
                    new PointF(cx, 98 + y), new PointF(cx - 52, 112 + y) }, 0.5f);
                using (var b = new SolidBrush(skin)) g.FillPath(b, p);
            }
            // cheeks
            using (var b = new SolidBrush(A(C(0xF0A898), alpha * 0.25f)))
            {
                g.FillEllipse(b, cx - 60, 236 + y, 26, 12);
                g.FillEllipse(b, cx + 34, 236 + y, 26, 12);
            }

            // ---- eyes
            bool blink = blinkPhase < 0.12f || e == Expr.Closed;
            float look = e == Expr.Think ? -5 : 0;   // look up-left when thinking
            float lookY = e == Expr.Think ? -3 : (e == Expr.Sad ? 2 : 0);
            for (int side = -1; side <= 1; side += 2)
            {
                float ex = cx + side * 32, ey = 212 + y;
                if (blink)
                {
                    using (var pen = new Pen(line, 3f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawArc(pen, ex - 15, ey - 6, 30, 12, 20, 140);
                    continue;
                }
                float open = e == Expr.Smile ? 0.8f : 1f;
                using (var b = new SolidBrush(A(Color.White, alpha))) g.FillEllipse(b, ex - 15, ey - 9 * open, 30, 18 * open);
                using (var b = new SolidBrush(A(C(0x5A3B26), alpha))) g.FillEllipse(b, ex - 8 + look, ey - 8 * open + lookY, 16, 16 * open);
                using (var b = new SolidBrush(A(C(0x1A120D), alpha))) g.FillEllipse(b, ex - 4 + look, ey - 4 * open + lookY, 8, 8 * open);
                using (var b = new SolidBrush(A(Color.White, alpha))) g.FillEllipse(b, ex + 1 + look, ey - 5 + lookY, 4, 4);
                using (var pen = new Pen(line, 3.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(pen, ex - 16, ey - 10 * open, 32, 20 * open, 195, 150);
            }

            // ---- brows: (inner lift, outer lift) per side
            float inL = 0, outL = 0, inR = 0, outR = 0;
            switch (e)
            {
                case Expr.Think: inL = 2; outL = 4; inR = 6; outR = 9; break;
                case Expr.Puzzled: inL = -2; outL = -1; inR = 7; outR = 10; break;
                case Expr.Smile: inL = inR = 4; outL = outR = 3; break;
                case Expr.Serious: inL = inR = -5; outL = outR = 1; break;
                case Expr.Sad: inL = inR = 7; outL = outR = -2; break;
                case Expr.Closed: inL = inR = 1; outL = outR = 0; break;
            }
            using (var pen = new Pen(hair, 5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(pen, cx - 50, 190 + y - outL, cx - 18, 188 + y - inL);
                g.DrawLine(pen, cx + 18, 188 + y - inR, cx + 50, 190 + y - outR);
            }

            // ---- nose
            using (var pen = new Pen(A(C(0xC9987A), alpha), 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLines(pen, new[] { new PointF(cx + 2, 226 + y), new PointF(cx - 4, 246 + y), new PointF(cx + 4, 249 + y) });

            // ---- mouth
            float my = 268 + y;
            using (var pen = new Pen(A(C(0x8A4B3E), alpha), 2.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                if (talking)
                {
                    float open = 3 + 6 * (float)Math.Abs(Math.Sin(t * 14));
                    using (var b = new SolidBrush(A(C(0x7A3530), alpha))) g.FillEllipse(b, cx - 9, my - open / 2, 18, open);
                }
                else if (e == Expr.Smile || e == Expr.Closed)
                    g.DrawArc(pen, cx - 13, my - 9, 26, 14, 20, 140);
                else if (e == Expr.Sad)
                    g.DrawArc(pen, cx - 11, my - 1, 22, 12, 200, 140);
                else if (e == Expr.Puzzled)
                    g.DrawEllipse(pen, cx + 2, my - 3, 9, 7);
                else if (e == Expr.Serious)
                    g.DrawLine(pen, cx - 12, my, cx + 12, my);
                else
                    g.DrawLine(pen, cx - 10, my, cx + 10, my + 1);
            }

            // ---- fringe (over the forehead)
            using (var p = new GraphicsPath())
            {
                p.AddClosedCurve(new[] {
                    new PointF(cx - 84, 182 + y), new PointF(cx - 86, 120 + y), new PointF(cx - 50, 80 + y), new PointF(cx + 10, 70 + y),
                    new PointF(cx + 64, 86 + y), new PointF(cx + 90, 128 + y), new PointF(cx + 84, 184 + y),
                    new PointF(cx + 72, 150 + y), new PointF(cx + 52, 166 + y), new PointF(cx + 40, 134 + y), new PointF(cx + 18, 160 + y),
                    new PointF(cx + 2, 130 + y), new PointF(cx - 18, 156 + y), new PointF(cx - 32, 128 + y), new PointF(cx - 52, 160 + y),
                    new PointF(cx - 64, 138 + y), new PointF(cx - 76, 172 + y) }, 0.35f);
                using (var b = new SolidBrush(hair)) g.FillPath(b, p);
            }
            using (var pen = new Pen(hairHi, 3f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawArc(pen, cx - 50, 84 + y, 70, 40, 200, 70);
                g.DrawArc(pen, cx + 6, 86 + y, 60, 40, 220, 60);
            }
        }

        // ------------------------------------------------------------------ backgrounds

        static readonly Random rng = new Random(7);
        static readonly PointF[] stars = new PointF[140];
        static readonly float[] starPh = new float[140];
        static readonly PointF[] letters = new PointF[40];
        static readonly char[] letterCh = new char[40];

        static Art()
        {
            for (int i = 0; i < stars.Length; i++) { stars[i] = new PointF(rng.Next(1280), rng.Next(470)); starPh[i] = (float)rng.NextDouble() * 6.28f; }
            string abc = "abcdefghijklmnopqrstuvwxyzpqrFxyaRb";
            for (int i = 0; i < letters.Length; i++) { letters[i] = new PointF(rng.Next(1280), rng.Next(720)); letterCh[i] = abc[rng.Next(abc.Length)]; }
        }

        static void Grad(Graphics g, Color top, Color bottom, float y0, float y1)
        {
            using (var b = new LinearGradientBrush(new RectangleF(0, y0 - 1, 1280, y1 - y0 + 2), top, bottom, 90f))
                g.FillRectangle(b, 0, y0, 1280, y1 - y0);
        }

        public static readonly string[] ChapterNames = {
            "The study", "1  The world", "2  Pictures of facts", "3  The thought", "4  The proposition",
            "5  Truth-functions", "6  The general form", "7  Silence" };

        /// <summary>chapter 0 = study (title/preface), 1..7 = the seven main propositions.</summary>
        public static void DrawBackground(Graphics g, int chapter, float t, float white)
        {
            switch (chapter)
            {
                case 1: // the world: night sky over hills
                    Grad(g, C(0x0B1230), C(0x2B3A6B), 0, 720);
                    for (int i = 0; i < stars.Length; i++)
                    {
                        float a = 0.35f + 0.65f * (float)Math.Abs(Math.Sin(t * 0.8 + starPh[i]));
                        float s = i % 9 == 0 ? 3f : 1.8f;
                        using (var b = new SolidBrush(A(Color.White, a))) g.FillEllipse(b, stars[i].X, stars[i].Y, s, s);
                    }
                    using (var b = new SolidBrush(C(0x141C38)))
                    using (var p = new GraphicsPath())
                    {
                        p.AddCurve(new[] { new PointF(-10, 520), new PointF(300, 450), new PointF(640, 500), new PointF(980, 430), new PointF(1290, 480) });
                        p.AddLine(1290, 480, 1290, 720); p.AddLine(1290, 720, -10, 720); p.CloseFigure();
                        g.FillPath(b, p);
                    }
                    break;
                case 2: // pictures: a gallery wall with frames
                    Grad(g, C(0x6B4E3A), C(0x3E2C21), 0, 560);
                    Grad(g, C(0x2A1E17), C(0x1B140F), 560, 720);
                    for (int i = 0; i < 4; i++)
                    {
                        float fx = 120 + i * 210, fy = 110 + (i % 2) * 40, fw = 150, fh = 190 - (i % 2) * 40;
                        using (var b = new SolidBrush(C(0xB08A4E))) g.FillRectangle(b, fx - 10, fy - 10, fw + 20, fh + 20);
                        using (var b = new SolidBrush(C(0xE9E1CF))) g.FillRectangle(b, fx, fy, fw, fh);
                        // a very simple "picture": dots arranged as a fact
                        using (var pen = new Pen(C(0x7A6A55), 2))
                        {
                            g.DrawLine(pen, fx + 30, fy + fh - 40, fx + fw - 30, fy + 40 + (i * 13) % 40);
                            g.DrawEllipse(pen, fx + 24, fy + fh - 46, 12, 12);
                            g.DrawEllipse(pen, fx + fw - 36, fy + 34 + (i * 13) % 40, 12, 12);
                        }
                    }
                    using (var b = new SolidBrush(A(Color.FromArgb(255, 255, 230, 170), 0.08f + 0.03f * (float)Math.Sin(t))))
                        g.FillEllipse(b, 200, -200, 900, 700);
                    break;
                case 3: // logical space: a perspective grid with points lighting up
                    Grad(g, C(0x062A2E), C(0x0E4A4E), 0, 720);
                    using (var pen = new Pen(A(C(0x5FD3C8), 0.18f), 1))
                    {
                        for (int i = -12; i <= 12; i++) g.DrawLine(pen, 640 + i * 18, 260, 640 + i * 180, 720);
                        for (int j = 0; j < 12; j++) { float yy = 260 + (float)Math.Pow(j / 11.0, 1.8) * 460; g.DrawLine(pen, 0, yy, 1280, yy); }
                    }
                    for (int i = 0; i < 40; i++)
                    {
                        float a = (float)Math.Max(0, Math.Sin(t * 0.7 + i * 1.3));
                        float px = (i * 137) % 1280, py = 280 + (i * 89) % 420;
                        using (var b = new SolidBrush(A(C(0x9FF5EA), a * 0.7f))) g.FillEllipse(b, px - 3, py - 3, 6, 6);
                    }
                    break;
                case 4: // language: parchment with drifting letters
                    Grad(g, C(0xE9DDC1), C(0xCDBB95), 0, 720);
                    using (var f = new Font(Fonts.SerifName, 46, FontStyle.Italic, GraphicsUnit.Pixel))
                        for (int i = 0; i < letters.Length; i++)
                        {
                            float yy = (letters[i].Y - t * (8 + i % 5 * 3)) % 760; if (yy < -40) yy += 760;
                            using (var b = new SolidBrush(A(C(0x7A6748), 0.13f))) g.DrawString(letterCh[i].ToString(), f, b, letters[i].X, yy);
                        }
                    break;
                case 5: // truth-functions: a lattice of T and F
                    Grad(g, C(0x1F2430), C(0x343B4D), 0, 720);
                    using (var f = new Font(Fonts.MonoName, 20, GraphicsUnit.Pixel))
                        for (int r = 0; r < 16; r++)
                            for (int k = 0; k < 28; k++)
                            {
                                bool tv = ((r * 7 + k * 3 + (int)(t * 0.5)) % 5) < 3;
                                float a = 0.06f + 0.05f * (float)Math.Sin(t + r + k);
                                using (var b = new SolidBrush(A(tv ? C(0x9EC5FF) : C(0xFFB3A0), a))) g.DrawString(tv ? "T" : "F", f, b, 12 + k * 46, 8 + r * 46);
                            }
                    break;
                case 6: // the limit: dawn over the sea
                    Grad(g, C(0x2D2A55), C(0xE89A6F), 0, 430);
                    Grad(g, C(0xF2B38A), C(0x30406A), 430, 720);
                    using (var b = new SolidBrush(A(C(0xFFE2B0), 0.9f))) g.FillEllipse(b, 560, 380 - (float)Math.Sin(t * 0.05) * 6, 160, 160);
                    Grad(g, C(0xF2B38A), C(0x30406A), 455, 720);
                    using (var pen = new Pen(A(Color.White, 0.25f), 2))
                        for (int i = 0; i < 9; i++) { float yy = 470 + i * 26; float w = 60 + i * 30; float sx = (float)Math.Sin(t * 0.6 + i) * 20; g.DrawLine(pen, 640 - w + sx, yy, 640 + w + sx, yy); }
                    break;
                case 7: // silence
                    Grad(g, C(0xF4F4F2), C(0xE4E4E0), 0, 720);
                    break;
                default: // the study: dark wood, a window with the moon
                    Grad(g, C(0x2A2019), C(0x16110D), 0, 720);
                    using (var b = new SolidBrush(C(0x0D1630))) g.FillRectangle(b, 520, 90, 300, 290);
                    using (var b = new SolidBrush(A(C(0xF6F1D8), 0.95f))) g.FillEllipse(b, 700, 125, 56, 56);
                    using (var pen = new Pen(C(0x4A3828), 12)) { g.DrawRectangle(pen, 520, 90, 300, 290); g.DrawLine(pen, 670, 90, 670, 380); g.DrawLine(pen, 520, 235, 820, 235); }
                    using (var b = new SolidBrush(A(C(0xC9D6FF), 0.05f))) g.FillPolygon(b, new[] { new PointF(520, 380), new PointF(820, 380), new PointF(1000, 720), new PointF(300, 720) });
                    using (var b = new SolidBrush(C(0x3B2B1E))) g.FillRectangle(b, 0, 560, 1280, 160);
                    break;
            }
            if (white > 0) using (var b = new SolidBrush(A(Color.White, white))) g.FillRectangle(b, 0, 0, 1280, 720);
        }

        // ------------------------------------------------------------------ ladder

        /// <summary>Progress ladder on the left. fall 0..1 animates it being thrown away.</summary>
        public static void DrawLadder(Graphics g, float frac, float fall, float t)
        {
            if (fall >= 1) return;
            var st = g.Save();
            g.TranslateTransform(48, 470);
            g.RotateTransform(-fall * 80);
            g.TranslateTransform(0, fall * fall * 600);
            float alpha = 1 - fall;
            const int rungs = 24;
            using (var pen = new Pen(A(C(0xC8A672), 0.85f * alpha), 4))
            {
                g.DrawLine(pen, -18, 0, -18, -430);
                g.DrawLine(pen, 18, 0, 18, -430);
            }
            int lit = (int)Math.Round(frac * rungs);
            for (int i = 0; i < rungs; i++)
            {
                float yy = -10 - i * 17.5f;
                Color c = i < lit ? A(C(0xF3D38B), alpha * (0.75f + 0.25f * (float)Math.Sin(t * 2 + i))) : A(C(0x6E5C43), 0.7f * alpha);
                using (var pen = new Pen(c, i < lit ? 4 : 3)) g.DrawLine(pen, -18, yy, 18, yy);
            }
            g.Restore(st);
        }

        // ------------------------------------------------------------------ figures (redrawn from the 1922 edition)

        public static void DrawFigure(Graphics g, string name, RectangleF r, Color ink)
        {
            float cx = r.X + r.Width / 2 - 40, cy = r.Y + r.Height / 2;
            using (var pen = new Pen(ink, 2f))
            using (var br = new SolidBrush(ink))
            using (var f = new Font(Fonts.SerifName, 20, FontStyle.Italic, GraphicsUnit.Pixel))
            using (var fs = new Font(Fonts.SerifName, 20, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                if (name == "cube")
                {
                    float s = 100, o = 45;
                    var A1 = new PointF(cx - s / 2 - o / 2, cy - s / 2 + o / 2);
                    g.DrawRectangle(pen, A1.X, A1.Y, s, s);
                    g.DrawRectangle(pen, A1.X + o, A1.Y - o, s, s);
                    g.DrawLine(pen, A1.X, A1.Y, A1.X + o, A1.Y - o);
                    g.DrawLine(pen, A1.X + s, A1.Y, A1.X + s + o, A1.Y - o);
                    g.DrawLine(pen, A1.X, A1.Y + s, A1.X + o, A1.Y + s - o);
                    g.DrawLine(pen, A1.X + s, A1.Y + s, A1.X + s + o, A1.Y + s - o);
                    g.DrawString("a", f, br, A1.X - 18, A1.Y - 14);
                    g.DrawString("a", f, br, A1.X + s + 4, A1.Y + s - 4);
                    g.DrawString("b", f, br, A1.X + o + s + 4, A1.Y - o - 16);
                    g.DrawString("b", f, br, A1.X + o - 20, A1.Y + s - o - 4);
                }
                else if (name.StartsWith("sight"))
                {
                    using (var p = new GraphicsPath())
                    {
                        p.AddBezier(cx - 150, cy, cx - 60, cy - 80, cx + 60, cy - 90, cx + 150, cy - 30);
                        p.AddBezier(cx + 150, cy - 30, cx + 170, cy, cx + 170, cy + 10, cx + 150, cy + 30);
                        p.AddBezier(cx + 150, cy + 30, cx + 60, cy + 90, cx - 60, cy + 80, cx - 150, cy);
                        g.DrawPath(pen, p);
                    }
                    g.DrawEllipse(pen, cx - 140, cy - 7, 22, 14);
                    g.FillEllipse(br, cx - 133, cy - 4, 8, 8);
                    g.DrawString("Eye", fs, br, cx - 112, cy - 12);
                }
                else if (name == "space")
                {
                    // a: o---x   b: x---o  (congruent, but not superposable on the line)
                    g.DrawLine(pen, cx - 230, cy, cx + 230, cy);
                    g.DrawEllipse(pen, cx - 190, cy - 7, 14, 14);
                    DrawX(g, pen, cx - 70, cy);
                    DrawX(g, pen, cx + 70, cy);
                    g.DrawEllipse(pen, cx + 176, cy - 7, 14, 14);
                    g.DrawString("a", f, br, cx - 135, cy + 14);
                    g.DrawString("b", f, br, cx + 125, cy + 14);
                }
                else if (name.StartsWith("brackets"))
                {
                    DrawBrackets(g, pen, br, f, fs, name, cx, cy);
                }
                else
                {
                    g.DrawString("[figure: " + name + "]", f, br, cx - 80, cy);
                }
            }
        }

        static void DrawX(Graphics g, Pen pen, float x, float y)
        {
            g.DrawLine(pen, x - 7, y - 7, x + 7, y + 7);
            g.DrawLine(pen, x - 7, y + 7, x + 7, y - 7);
        }

        /// <summary>The T-F bracket notation of 6.1203, redrawn schematically.</summary>
        static void DrawBrackets(Graphics g, Pen pen, Brush br, Font f, Font fs, string name, float cx, float cy)
        {
            string[] vars; int[] outcome; // outcome per truth-combination TT, FT, TF, FF (1 = T)
            bool showOuter;
            string id = name.Substring(8, 2);
            switch (id)
            {
                case "01": vars = new[] { "p", "q" }; outcome = null; showOuter = false; break;
                case "02": vars = new[] { "p", "q" }; outcome = new[] { 1, 1, 0, 1 }; showOuter = true; break;
                case "03": vars = new[] { "ξ" }; outcome = new[] { 0, 1 }; showOuter = true; break;
                case "04": vars = new[] { "ξ", "η" }; outcome = new[] { 1, 0, 0, 0 }; showOuter = true; break;
                default: vars = new[] { "p", "q" }; outcome = new[] { 1, 1, 0, 1 }; showOuter = true; break; // 05: ~(p.~q) has the same table as p > q
            }
            float baseY = cy - 10;
            float spacing = 140;
            float x0 = cx - (vars.Length - 1) * spacing / 2;
            var T = new PointF[vars.Length]; var F = new PointF[vars.Length];
            for (int i = 0; i < vars.Length; i++)
            {
                float x = x0 + i * spacing;
                g.DrawString("T", fs, br, x - 38, baseY - 12);
                g.DrawString(vars[i], f, br, x - 6, baseY - 12);
                g.DrawString("F", fs, br, x + 24, baseY - 12);
                T[i] = new PointF(x - 32, baseY + 12); F[i] = new PointF(x + 30, baseY + 12);
            }
            var nodes = new System.Collections.Generic.List<PointF>();
            if (vars.Length == 1)
            {
                nodes.Add(T[0]); nodes.Add(F[0]);
            }
            else
            {
                PointF[][] combos = { new[] { T[0], T[1] }, new[] { F[0], T[1] }, new[] { T[0], F[1] }, new[] { F[0], F[1] } };
                for (int k = 0; k < 4; k++)
                {
                    PointF a = combos[k][0], b = combos[k][1];
                    float depth = 16 + k * 14;
                    using (var p = new GraphicsPath())
                    {
                        p.AddBezier(a.X, a.Y, a.X, a.Y + depth, b.X, b.Y + depth, b.X, b.Y);
                        g.DrawPath(pen, p);
                    }
                    nodes.Add(new PointF((a.X + b.X) / 2, a.Y + depth * 0.75f));
                }
            }
            if (!showOuter) return;
            float outerY = baseY - 62;
            float lx = x0 - 120, rx = x0 + (vars.Length - 1) * spacing + 120;
            g.DrawString("T", fs, br, lx - 6, outerY - 12);
            g.DrawString("F", fs, br, rx - 6, outerY - 12);
            for (int k = 0; k < outcome.Length; k++)
            {
                PointF n = nodes[k];
                PointF target = outcome[k] == 1 ? new PointF(lx, outerY + 12) : new PointF(rx, outerY + 12);
                using (var thin = new Pen(pen.Color, 1.4f) { DashStyle = DashStyle.Solid })
                    g.DrawLine(thin, n, target);
            }
        }
    }
}
