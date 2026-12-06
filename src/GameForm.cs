using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace TractatusVN
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Fonts.Init();
            Book.Load();
            if (args.Length == 2 && args[0] == "--render") { GameForm.RenderTests(args[1]); return; }
            if (args.Length == 2 && args[0] == "--voicelist") { GameForm.VoiceList(args[1]); return; }
            if (args.Length == 2 && args[0] == "--audio")
            {
                Directory.CreateDirectory(args[1]);
                File.WriteAllText(Path.Combine(args[1], "audio_log.txt"), Audio.RenderTests(args[1]));
                return;
            }
            Audio.Start();
            Voice.Start();
            Application.Run(new GameForm());
            Voice.Shutdown();
            Audio.Stop();
        }
    }

    class Choice { public string Label, Sub; public Action Act; }

    enum BeatKind { Text, Choice }

    class Beat
    {
        public BeatKind Kind;
        public bool IsBook;          // the book's own words (serif) vs Anton (sans)
        public string Speaker;
        public Expr Expr;
        public List<string> Paras;
        public List<Choice> Choices;
        public Action OnDone;
    }

    enum Screen { Title, Game, Silence, Ending }

    class Hit { public RectangleF R; public Action A; }

    class GameForm : Form
    {
        // ---- timing
        readonly Timer timer = new Timer();
        readonly Stopwatch clock = Stopwatch.StartNew();
        double lastTick;
        float t;

        // ---- state
        Screen screen = Screen.Title;
        Prop cur;
        readonly HashSet<string> read = new HashSet<string>();
        bool ladderThrown, endingSeen;
        float ladderFall = 1f;       // 0..1 while falling; 1 = gone (or never shown)
        int speedIdx = 1;
        Beat spokenBeat; int spokenPage = -1; float voiceRate;   // what the voice-over last started reading
        static readonly float[] Speeds = { 30, 60, 130, 1e6f };
        static readonly string[] SpeedNames = { "Slow", "Normal", "Fast", "Instant" };

        int chapter, shownChapter;
        float chapterFade = 1f;

        readonly Queue<Beat> queue = new Queue<Beat>();
        Beat beat;
        List<Page> pages;
        int pageIdx;
        float reveal;
        Expr antonExpr = Expr.Neutral;
        float blinkClock, nextBlink = 3f;

        bool mapOpen, menuOpen, hideUI;
        int mapTab = 1;
        float mapScroll;

        float silenceT, stillT, dotsT = 99f, endingT;
        Page silencePage;

        List<Hit> hits = new List<Hit>();
        PointF mouse;
        float scale = 1, offX, offY;

        Bitmap bgCache;
        float bgStamp = -1;
        int bgChapter = -1;
        float bgWhite = -1;

        readonly Graphics measure;
        readonly string savePath;

        // ---- fonts for UI chrome
        readonly Font fUi, fUiSmall, fUiBold, fName, fTitle, fSub, fBigNum, fMapNum, fMapText, fChoice, fChoiceSub, fEnd, fEndSmall;

        public GameForm()
        {
            Text = "Tractatus — a visual novel";
            ClientSize = new Size(1280, 720);
            MinimumSize = new Size(660, 420);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.Black;
            DoubleBuffered = true;
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);

            var bmp = new Bitmap(4, 4);
            measure = Graphics.FromImage(bmp);
            measure.TextRenderingHint = TextRenderingHint.AntiAlias;

            fUi = new Font(Fonts.SansName, 19, GraphicsUnit.Pixel);
            fUiSmall = new Font(Fonts.SansName, 15, GraphicsUnit.Pixel);
            fUiBold = new Font(Fonts.SansName, 20, FontStyle.Bold, GraphicsUnit.Pixel);
            fName = new Font(Fonts.SerifName, 19, FontStyle.Bold, GraphicsUnit.Pixel);
            fTitle = new Font(Fonts.SerifName, 66, FontStyle.Regular, GraphicsUnit.Pixel);
            fSub = new Font(Fonts.SerifName, 24, FontStyle.Italic, GraphicsUnit.Pixel);
            fBigNum = new Font(Fonts.SerifName, 150, FontStyle.Regular, GraphicsUnit.Pixel);
            fMapNum = new Font(Fonts.SerifName, 17, FontStyle.Bold, GraphicsUnit.Pixel);
            fMapText = new Font(Fonts.SansName, 15, GraphicsUnit.Pixel);
            fChoice = new Font(Fonts.SansName, 20, GraphicsUnit.Pixel);
            fChoiceSub = new Font(Fonts.SerifName, 15, FontStyle.Italic, GraphicsUnit.Pixel);
            fEnd = new Font(Fonts.SerifName, 40, GraphicsUnit.Pixel);
            fEndSmall = new Font(Fonts.SerifName, 20, FontStyle.Italic, GraphicsUnit.Pixel);

            savePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TractatusVN", "save.txt");
            LoadSave();
            Audio.SetMusic(0);   // the study theme plays under the title screen

            timer.Interval = 15;
            timer.Tick += (s, e) => Tick();
            timer.Start();
        }

        // =============================================================== save

        void Save()
        {
            if (testMode) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(savePath));
                var sb = new StringBuilder();
                sb.AppendLine("current=" + (cur != null ? cur.Num : ""));
                sb.AppendLine("ladder=" + (ladderThrown ? 1 : 0));
                sb.AppendLine("ending=" + (endingSeen ? 1 : 0));
                sb.AppendLine("speed=" + speedIdx);
                sb.AppendLine("voice=" + Voice.Mode);
                sb.AppendLine("music=" + Audio.MusicLevel);
                sb.AppendLine("sfx=" + Audio.SfxLevel);
                sb.AppendLine("muted=" + (Audio.Muted ? 1 : 0));
                sb.AppendLine("read=" + string.Join(",", new List<string>(read).ToArray()));
                File.WriteAllText(savePath, sb.ToString(), Encoding.UTF8);
            }
            catch (Exception) { /* a failed save must never stop the reading */ }
        }

        void LoadSave()
        {
            try
            {
                if (!File.Exists(savePath)) return;
                foreach (string line in File.ReadAllLines(savePath, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq < 0) continue;
                    string k = line.Substring(0, eq), v = line.Substring(eq + 1);
                    if (k == "current" && Book.ByNum.ContainsKey(v)) cur = Book.ByNum[v];
                    else if (k == "ladder") ladderThrown = v == "1";
                    else if (k == "ending") endingSeen = v == "1";
                    else if (k == "voice") { int m; if (int.TryParse(v, out m)) Voice.Mode = Math.Max(0, Math.Min(2, m)); }
                    else if (k == "speed") { int.TryParse(v, out speedIdx); speedIdx = Math.Max(0, Math.Min(3, speedIdx)); }
                    else if (k == "music") { int m; if (int.TryParse(v, out m)) Audio.MusicLevel = Math.Max(0, Math.Min(3, m)); }
                    else if (k == "muted") Audio.Muted = v == "1";
                    else if (k == "sfx") { int m; if (int.TryParse(v, out m)) Audio.SfxLevel = Math.Max(0, Math.Min(3, m)); }
                    else if (k == "read") foreach (string n in v.Split(',')) if (Book.ByNum.ContainsKey(n)) read.Add(n);
                }
                ladderFall = ladderThrown ? 1f : 0f;
            }
            catch (Exception) { }
        }

        float ReadFraction { get { return read.Count / (float)Book.Props.Count; } }

        // =============================================================== beats

        static Beat Anton(string line)
        {
            int bar = line.IndexOf('|');
            return new Beat
            {
                Kind = BeatKind.Text,
                Speaker = "Anton",
                Expr = (Expr)Enum.Parse(typeof(Expr), line.Substring(0, bar)),
                Paras = new List<string> { line.Substring(bar + 1) },
            };
        }

        void EnqueueAnton(IEnumerable<string> lines, Action after)
        {
            Beat last = null;
            foreach (string l in lines) { last = Anton(l); queue.Enqueue(last); }
            if (last != null) last.OnDone = after;
            else if (after != null) after();
        }

        void Start(Beat b)
        {
            beat = b;
            if (b.Kind == BeatKind.Text)
            {
                lastTextBeat = b;
                pages =TextLayout.Paginate(measure, b.Paras, !b.IsBook, 1050, 184);
                pageIdx = 0;
                reveal = 0;
                if (!b.IsBook) antonExpr = b.Expr;
            }
        }

        void StartNext()
        {
            beat = null;
            if (queue.Count > 0) Start(queue.Dequeue());
        }

        void NextBeat()
        {
            Beat done = beat;
            beat = null;
            if (done != null && done.OnDone != null) done.OnDone();
            if (beat == null && queue.Count > 0) Start(queue.Dequeue());
        }

        void Advance()
        {
            if (beat == null || beat.Kind != BeatKind.Text) return;
            if (reveal < pages[pageIdx].Chars) { reveal = 1e9f; return; }
            if (pageIdx + 1 < pages.Count) { pageIdx++; reveal = 0; return; }
            NextBeat();
        }

        void SetChapter(int c)
        {
            Audio.SetMusic(c);
            if (c == chapter) return;
            chapter = c;
            chapterFade = 0;
        }

        // remembers which button the mouse was over, so the hover tick plays once per button
        string hoverNow, hoverLast;

        // =============================================================== flow

        void BeginNew()
        {
            read.Clear();
            ladderThrown = false;
            ladderFall = 0;
            cur = null;
            screen = Screen.Game;
            queue.Clear();
            chapter = shownChapter = 0;
            chapterFade = 1;
            Audio.SetMusic(0);
            EnqueueAnton(Script.Intro, null);
            queue.Enqueue(new Beat
            {
                Kind = BeatKind.Choice,
                Choices = new List<Choice> {
                    new Choice { Label = "Read the author's preface first", Sub = "“This book will perhaps only be understood by those…”", Act = ReadPreface },
                    new Choice { Label = "Begin with proposition 1", Sub = "1  The world is everything that is the case.", Act = () => EnterProp(Book.Props[0]) },
                }
            });
            StartNext();
        }

        void ReadPreface()
        {
            queue.Clear();
            screen = Screen.Game;
            SetChapter(0);
            queue.Enqueue(new Beat
            {
                Kind = BeatKind.Text,
                IsBook = true,
                Speaker = "PREFACE",
                Paras = Book.Preface,
                OnDone = () => { EnqueueAnton(Script.AfterPreface, () => EnterProp(Book.Props[0])); }
            });
            StartNext();
        }

        void EnterProp(Prop p)
        {
            mapOpen = menuOpen = false;
            screen = Screen.Game;
            queue.Clear();
            beat = null;
            cur = p;
            // a proposition read for the first time adds a rung to the ladder
            Audio.Play(read.Add(p.Num) && !ladderThrown ? Sfx.Rung : Sfx.Page);
            SetChapter(p.Top);
            Save();

            var book = new Beat { Kind = BeatKind.Text, IsBook = true, Speaker = p.Num, Paras = p.Paras };

            if (p.Num == "7")
            {
                if (!ladderThrown) ThrowLadder();
                book.OnDone = StartSilence;
                queue.Enqueue(book);
                StartNext();
                return;
            }

            queue.Enqueue(book);
            string[] remarks;
            if (Script.After.TryGetValue(p.Num, out remarks)) EnqueueAnton(remarks, null);

            if (p.Num == "6.54" && !ladderThrown)
            {
                EnqueueAnton(Script.LadderIntro, null);
                queue.Enqueue(LadderChoice(true));
            }
            else queue.Enqueue(NavChoice(p));
            StartNext();
        }

        Beat NavChoice(Prop p)
        {
            var list = new List<Choice>();
            Prop next = Book.Next(p), skip = Book.AfterBranch(p);
            if (next != null)
            {
                string label;
                if (next.Parent == p) label = "Go into the remarks on " + p.Num;
                else if (next.Depth < p.Depth) label = "Climb back up";
                else label = "Read on";
                Prop target = next;
                list.Add(new Choice { Label = label, Sub = next.Num + "   " + next.Preview(70), Act = () => EnterProp(target) });
            }
            if (p.Children.Count > 0 && skip != null && skip != next)
            {
                Prop target = skip;
                list.Add(new Choice { Label = "Pass over this branch", Sub = skip.Num + "   " + skip.Preview(70), Act = () => EnterProp(target) });
            }
            if (p.Parent != null && !ladderThrown)
            {
                Prop target = p.Parent;
                list.Add(new Choice { Label = "Return to what this remarks on", Sub = target.Num + "   " + target.Preview(70), Act = () => EnterProp(target) });
            }
            if (!ladderThrown)
                list.Add(new Choice { Label = "Look at the whole tree", Sub = "every proposition, by number", Act = OpenMap });
            return new Beat { Kind = BeatKind.Choice, Choices = list };
        }

        Beat LadderChoice(bool canHold)
        {
            var list = new List<Choice>();
            list.Add(new Choice
            {
                Label = "Throw away the ladder",
                Sub = "the propositions were only a way up",
                Act = () =>
                {
                    queue.Clear();
                    ThrowLadder();
                    EnqueueAnton(Script.LadderThrown(ReadFraction), () => EnterProp(Book.ByNum["7"]));
                    StartNext();
                }
            });
            if (canHold)
                list.Add(new Choice
                {
                    Label = "Hold on to it",
                    Sub = "keep the propositions",
                    Act = () =>
                    {
                        queue.Clear();
                        EnqueueAnton(Script.LadderHold, null);
                        queue.Enqueue(LadderChoice(false));
                        StartNext();
                    }
                });
            return new Beat { Kind = BeatKind.Choice, Choices = list };
        }

        void ThrowLadder()
        {
            ladderThrown = true;
            ladderFall = 0.001f;
            mapOpen = false;
            Audio.Play(Sfx.LadderFall);
            Save();
        }

        void StartSilence()
        {
            silencePage = pages != null && pages.Count > 0 ? pages[pages.Count - 1] : null;
            screen = Screen.Silence;
            beat = null;
            silenceT = 0;
            stillT = 0;
            dotsT = 99;
            antonExpr = Expr.Closed;
            Audio.SetMusic(-1, 6f);   // the music goes quiet along with everything else
        }

        void OpenMap()
        {
            if (ladderThrown) return;
            mapOpen = true;
            menuOpen = false;
            mapTab = cur != null ? cur.Top : 1;
            mapScroll = 0;
            if (cur != null)
            {
                int row = 0;
                foreach (Prop q in Book.Props) { if (q == cur) break; if (q.Top == mapTab) row++; }
                mapScroll = Math.Max(0, row * 26 - 220);
                ClampMapScroll();
            }
        }

        void ToTitle()
        {
            Save();
            screen = Screen.Title;
            mapOpen = menuOpen = false;
            beat = null;
            queue.Clear();
            chapter = 0;
            chapterFade = 0;
            Audio.SetMusic(0);
        }

        void ToggleFullscreen()
        {
            if (FormBorderStyle == FormBorderStyle.None)
            {
                FormBorderStyle = FormBorderStyle.Sizable;
                WindowState = FormWindowState.Normal;
            }
            else
            {
                FormBorderStyle = FormBorderStyle.None;
                WindowState = FormWindowState.Normal;
                WindowState = FormWindowState.Maximized;
            }
        }

        // =============================================================== update

        void Tick()
        {
            double now = clock.Elapsed.TotalSeconds;
            float dt = (float)Math.Min(0.1, now - lastTick);
            lastTick = now;
            t += dt;

            if (beat != null && beat.Kind == BeatKind.Text && pages != null && pageIdx < pages.Count)
            {
                float speed = Speeds[speedIdx] * (beat.IsBook ? 1f : 0.8f);
                // a recorded page reveals in step with the voice (unless text speed is Instant)
                if (voiceRate > 0 && speedIdx < 3) speed = voiceRate;
                if (reveal < pages[pageIdx].Chars + 10) reveal += speed * dt;   // +10: let the soft edge finish fading in
            }

            // voice-over: read each new page once; stop when the text goes away
            Beat speak = beat != null && beat.Kind == BeatKind.Text && pages != null && pageIdx < pages.Count
                         && screen == Screen.Game && !testMode ? beat : null;
            if (speak != spokenBeat || (speak != null && pageIdx != spokenPage))
            {
                spokenBeat = speak; spokenPage = pageIdx;
                voiceRate = 0;
                if (speak == null) Voice.Stop();
                else
                {
                    string num = speak.IsBook && pageIdx == 0 && speak.Speaker != "PREFACE" ? speak.Speaker : null;
                    float secs = Voice.Say(PageText(pages[pageIdx]), num, speak.IsBook);
                    if (secs > 0.5f) voiceRate = pages[pageIdx].Chars / (secs * 0.92f);
                }
            }

            if (!testMode) Audio.Ducked = Voice.Playing;

            if (chapterFade < 1)
            {
                chapterFade = Math.Min(1, chapterFade + dt / 1.1f);
                if (chapterFade >= 0.5f) shownChapter = chapter;
            }
            else shownChapter = chapter;

            if (ladderThrown && ladderFall < 1) ladderFall = Math.Min(1, ladderFall + dt / 1.8f);

            blinkClock += dt;
            if (blinkClock > nextBlink) { blinkClock = 0; nextBlink = 2.5f + (float)new Random().NextDouble() * 3f; }

            if (screen == Screen.Silence)
            {
                silenceT += dt; stillT += dt; dotsT += dt;
                if (silenceT > 10 && stillT > 10)
                {
                    screen = Screen.Ending;
                    Audio.Play(Sfx.Bell);
                    endingT = 0;
                    endingSeen = true;
                    Save();
                }
            }
            if (screen == Screen.Ending) endingT += dt;

            Invalidate();
        }

        // =============================================================== input

        PointF ToLogical(Point p) { return new PointF((p.X - offX) / scale, (p.Y - offY) / scale); }

        protected override void OnMouseMove(MouseEventArgs e) { mouse = ToLogical(e.Location); base.OnMouseMove(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            PointF p = ToLogical(e.Location);
            if (screen == Screen.Silence) { Disturb(); return; }
            if (screen == Screen.Ending) { if (endingT > 3) ToTitle(); return; }
            if (e.Button == MouseButtons.Right) { if (screen == Screen.Game && !mapOpen && !menuOpen) hideUI = !hideUI; return; }
            if (hideUI) { hideUI = false; return; }
            for (int i = hits.Count - 1; i >= 0; i--)
                if (hits[i].R.Contains(p)) { hits[i].A(); return; }
            if (screen == Screen.Game && !mapOpen && !menuOpen) Advance();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (mapOpen) { mapScroll -= e.Delta / 120f * 78; ClampMapScroll(); }
        }

        void ClampMapScroll()
        {
            int rows = 0;
            foreach (Prop q in Book.Props) if (q.Top == mapTab) rows++;
            mapScroll = Math.Max(0, Math.Min(mapScroll, rows * 26 - 520));
        }

        void Disturb()
        {
            stillT = 0;
            dotsT = 0;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            Keys k = e.KeyCode;
            if (k == Keys.F11 || (k == Keys.Enter && e.Alt)) { ToggleFullscreen(); return; }
            if (k == Keys.S && !e.Control && !e.Alt) { ToggleMute(); return; }
            if (screen == Screen.Silence) { Disturb(); return; }
            if (screen == Screen.Ending) { if (endingT > 3) ToTitle(); return; }

            if (mapOpen)
            {
                if (k == Keys.Escape || k == Keys.M) mapOpen = false;
                else if (k >= Keys.D1 && k <= Keys.D7) { mapTab = k - Keys.D0; mapScroll = 0; }
                else if (k == Keys.Down || k == Keys.PageDown) { mapScroll += k == Keys.Down ? 26 : 400; ClampMapScroll(); }
                else if (k == Keys.Up || k == Keys.PageUp) { mapScroll -= k == Keys.Up ? 26 : 400; ClampMapScroll(); }
                return;
            }
            if (menuOpen) { if (k == Keys.Escape) { menuOpen = false; Audio.Play(Sfx.Menu); } return; }

            if (screen == Screen.Title)
            {
                if (k == Keys.Enter || k == Keys.Space) { if (cur != null) EnterProp(cur); else BeginNew(); }
                return;
            }

            if (hideUI) { hideUI = false; return; }
            if (k == Keys.Escape) { menuOpen = true; Audio.Play(Sfx.Menu); return; }
            if (k == Keys.H) { hideUI = true; return; }
            if (k == Keys.M) { OpenMap(); return; }
            if ((k == Keys.Back || k == Keys.Left) && cur != null && !ladderThrown)
            {
                Prop prev = Book.Prev(cur);
                if (prev != null) EnterProp(prev);
                return;
            }
            if (beat != null && beat.Kind == BeatKind.Choice)
            {
                int idx = -1;
                if (k == Keys.Space || k == Keys.Enter || k == Keys.Right) idx = 0;
                else if (k >= Keys.D1 && k <= Keys.D9) idx = k - Keys.D1;
                else if (k >= Keys.NumPad1 && k <= Keys.NumPad9) idx = k - Keys.NumPad1;
                if (idx >= 0 && idx < beat.Choices.Count) { Audio.Play(Sfx.Choose); beat.Choices[idx].Act(); }
                return;
            }
            if (k == Keys.Space || k == Keys.Enter || k == Keys.Right || k == Keys.PageDown) Advance();
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            if (k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down) return true;
            return base.IsInputKey(keyData);
        }

        // =============================================================== drawing helpers

        static Color A(Color c, float a) { return Color.FromArgb(Math.Max(0, Math.Min(255, (int)(a * 255))), c); }

        static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        void FillRound(Graphics g, RectangleF r, float rad, Color c)
        {
            using (var p = Round(r, rad)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
        }

        void Txt(Graphics g, string s, Font f, Color c, float x, float y)
        {
            using (var b = new SolidBrush(c)) g.DrawString(s, f, b, x, y, Fonts.Typo);
        }

        float Measure(string s, Font f) { return measure.MeasureString(s, f, PointF.Empty, Fonts.Typo).Width; }

        void TextCentered(Graphics g, string s, Font f, Color c, float cx, float y)
        {
            Txt(g,s, f, c, cx - Measure(s, f) / 2, y);
        }

        bool Button(Graphics g, RectangleF r, string label, Font f, Action act, bool enabled)
        {
            bool hover = enabled && r.Contains(mouse);
            FillRound(g, r, 10, hover ? Color.FromArgb(235, 58, 64, 86) : Color.FromArgb(200, 22, 24, 34));
            using (var p = Round(r, 10)) using (var pen = new Pen(A(Color.FromArgb(243, 211, 139), hover ? 0.9f : 0.35f), 1.5f)) g.DrawPath(pen, p);
            float w = Measure(label, f);
            Txt(g,label, f, enabled ? Color.FromArgb(243, 238, 230) : Color.FromArgb(120, 120, 120), r.X + (r.Width - w) / 2, r.Y + (r.Height - f.Size * 1.3f) / 2);
            if (hover) hoverNow = "button" + label;
            if (enabled) hits.Add(new Hit { R = r, A = act });
            return hover;
        }

        void DrawFigure(Graphics g, string name, RectangleF r)
        {
            Art.DrawFigure(g, name, r, Color.FromArgb(243, 238, 230));
        }

        // =============================================================== paint

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            PaintAll(e.Graphics, ClientSize.Width, ClientSize.Height);
        }

        // --------------------------------------------------------------- test mode: Tractatus.exe --render <dir>

        bool testMode;

        void Shot(string dir, string name)
        {
            using (var bmp = new Bitmap(1280, 720))
            {
                using (Graphics g = Graphics.FromImage(bmp)) PaintAll(g, 1280, 720);
                bmp.Save(Path.Combine(dir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        void Settle() { chapterFade = 1; shownChapter = chapter; reveal = 1e9f; t += 1; blinkClock = 1; }

        void GoPage(string num, int page)
        {
            EnterProp(Book.ByNum[num]);
            pageIdx = Math.Min(page, pages.Count - 1);
            Settle();
        }

        public static void RenderTests(string dir)
        {
            Directory.CreateDirectory(dir);
            var f = new GameForm();
            f.testMode = true;
            f.timer.Stop();
            f.cur = null;
            f.read.Clear();
            f.ladderThrown = false; f.ladderFall = 0;

            // every proposition must lay out without error
            var log = new StringBuilder();
            int totalPages = 0, maxPages = 0; string maxNum = "";
            foreach (Prop p in Book.Props)
            {
                var pg = TextLayout.Paginate(f.measure, p.Paras, false, 1050, 184);
                totalPages += pg.Count;
                if (pg.Count > maxPages) { maxPages = pg.Count; maxNum = p.Num; }
            }
            log.AppendLine("props=" + Book.Props.Count + " pages=" + totalPages + " longest=" + maxNum + " (" + maxPages + " pages)");
            int orphans = 0;
            foreach (Prop p in Book.Props) if (p.Parent == null && p.Depth > 0) { orphans++; log.AppendLine("no parent: " + p.Num); }
            log.AppendLine("orphans=" + orphans);

            f.screen = Screen.Title; f.Settle(); f.Shot(dir, "01_title");
            f.BeginNew(); f.Settle(); f.Shot(dir, "02_intro");
            f.ReadPreface(); f.Settle(); f.Shot(dir, "03_preface");
            f.GoPage("1", 0); f.Shot(dir, "04_prop1");
            f.Advance(); f.Shot(dir, "05_prop1_footnote");
            f.GoPage("2.1", 0); f.NextBeat(); f.Settle(); f.Shot(dir, "06_anton_2.1");
            f.NextBeat(); f.Settle(); f.Shot(dir, "07_choice_2.1");
            f.GoPage("3.333", 0); f.Shot(dir, "08_prop3.333");
            f.GoPage("4.31", 0); f.Shot(dir, "09_table_4.31");
            f.GoPage("4.442", 0); f.Shot(dir, "10_table_4.442");
            f.GoPage("5.101", 0); f.Shot(dir, "11_table_5.101_p1");
            f.GoPage("5.101", 1); f.Shot(dir, "12_table_5.101_p2");
            f.GoPage("5.5423", 0); f.Shot(dir, "13_fig_cube");
            f.GoPage("5.6331", 0); f.Shot(dir, "14_fig_sight");
            for (int i = 0; i < 4; i++) { f.GoPage("6.1203", i); f.Shot(dir, "15_fig_brackets_p" + (i + 1)); }
            f.GoPage("6.36111", 1); f.Shot(dir, "16_fig_space");
            f.GoPage("6.241", 0); f.Shot(dir, "17_prop6.241");
            f.GoPage("6.43", 0); f.Shot(dir, "18_prop6.43");
            f.GoPage("4.002", 0); f.Shot(dir, "19_prop4.002_lang");
            f.GoPage("4.0031", 0); f.OpenMap(); f.Shot(dir, "20_map"); f.mapOpen = false;
            f.GoPage("6.54", 0); f.NextBeat(); f.Settle(); f.NextBeat(); f.Settle(); f.Shot(dir, "21_ladder_choice");
            f.beat.Choices[0].Act(); f.Settle(); f.ladderFall = 0.5f; f.Shot(dir, "22_ladder_falling");
            f.EnterProp(Book.ByNum["7"]); f.Settle(); f.Shot(dir, "23_prop7");
            f.Advance(); f.silenceT = 3; f.Shot(dir, "24_silence");
            f.screen = Screen.Ending; f.endingT = 6; f.Shot(dir, "25_ending");
            f.screen = Screen.Game; f.chapter = 5; f.menuOpen = true; f.Settle(); f.Shot(dir, "26_menu");
            File.WriteAllText(Path.Combine(dir, "log.txt"), log.ToString());
            f.Cover(Path.Combine(dir, "cover_630x500.png"));
        }

        /// <summary>Store-page cover (itch.io asks for 630x500).</summary>
        void Cover(string path)
        {
            using (var bmp = new Bitmap(630, 500))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                float s = 500f / 720f;
                var st = g.Save();
                g.TranslateTransform(-150, 0);
                g.ScaleTransform(s, s);
                Art.DrawBackground(g, 0, 2, 0);
                Art.DrawCharacter(g, 1030, Expr.Think, false, 0, 1f, 1f);
                g.Restore(st);
                using (var b = new LinearGradientBrush(new RectangleF(0, 0, 400, 500), Color.FromArgb(225, 8, 8, 12), Color.FromArgb(0, 8, 8, 12), 0f))
                    g.FillRectangle(b, 0, 0, 400, 500);
                using (var ft = new Font(Fonts.SerifName, 54, GraphicsUnit.Pixel))
                    Txt(g, "TRACTATUS", ft, Color.FromArgb(243, 238, 230), 28, 58);
                using (var fs = new Font(Fonts.SerifName, 19, FontStyle.Italic, GraphicsUnit.Pixel))
                {
                    Txt(g, "Logico-Philosophicus", fs, Color.FromArgb(243, 211, 139), 31, 122);
                    Txt(g, "a visual novel", fs, Color.FromArgb(243, 211, 139), 31, 146);
                }
                using (var fq = new Font(Fonts.SerifName, 17, FontStyle.Italic, GraphicsUnit.Pixel))
                {
                    Txt(g, "“Whereof one cannot speak,", fq, Color.FromArgb(215, 215, 215), 31, 400);
                    Txt(g, "thereof one must be silent.”", fq, Color.FromArgb(215, 215, 215), 37, 422);
                }
                bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        void PaintAll(Graphics g, int width, int height)
        {
            g.Clear(Color.Black);
            scale = Math.Min(width / 1280f, height / 720f);
            offX = (width - 1280 * scale) / 2;
            offY = (height - 720 * scale) / 2;
            g.TranslateTransform(offX, offY);
            g.ScaleTransform(scale, scale);
            g.SetClip(new RectangleF(0, 0, 1280, 720));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            hits = new List<Hit>();
            hoverNow = null;

            switch (screen)
            {
                case Screen.Title: PaintTitle(g); break;
                case Screen.Game: PaintGame(g); break;
                case Screen.Silence: PaintSilence(g); break;
                case Screen.Ending: PaintEnding(g); break;
            }
            if (mapOpen) PaintMap(g);
            if (menuOpen) PaintMenu(g);
            if (!testMode && hoverNow != null && hoverNow != hoverLast) Audio.Play(Sfx.Hover);
            hoverLast = hoverNow;
        }

        void PaintBackground(Graphics g, float white)
        {
            if (bgCache == null) bgCache = new Bitmap(1280, 720);
            if (bgChapter != shownChapter || t - bgStamp > 1f / 12f || Math.Abs(white - bgWhite) > 0.01f)
            {
                using (Graphics bg = Graphics.FromImage(bgCache))
                {
                    bg.SmoothingMode = SmoothingMode.AntiAlias;
                    bg.TextRenderingHint = TextRenderingHint.AntiAlias;
                    Art.DrawBackground(bg, shownChapter, t, white);
                }
                bgChapter = shownChapter; bgStamp = t; bgWhite = white;
            }
            g.DrawImage(bgCache, 0, 0, 1280, 720);
            if (chapterFade < 1)
            {
                float a = chapterFade < 0.5f ? chapterFade * 2 : (1 - chapterFade) * 2;
                using (var b = new SolidBrush(A(Color.Black, a))) g.FillRectangle(b, 0, 0, 1280, 720);
            }
        }

        bool LightChapter { get { return shownChapter == 4 || shownChapter == 7; } }

        void PaintTitle(Graphics g)
        {
            PaintBackground(g, 0);
            Art.DrawCharacter(g, 1010, Expr.Closed, false, t, 0.9f, 1f);
            using (var b = new LinearGradientBrush(new RectangleF(0, 0, 820, 720), Color.FromArgb(210, 8, 8, 12), Color.FromArgb(0, 8, 8, 12), 0f))
                g.FillRectangle(b, 0, 0, 820, 720);

            Txt(g,"TRACTATUS", fTitle, Color.FromArgb(243, 238, 230), 90, 120);
            Txt(g,"Logico-Philosophicus — a visual novel", fSub, Color.FromArgb(243, 211, 139), 94, 200);

            float y = 290;
            if (cur != null)
            {
                Button(g, new RectangleF(90, y, 380, 52), "Continue   ·   " + cur.Num, fChoice, () => EnterProp(cur), true);
                y += 64;
            }
            Button(g, new RectangleF(90, y, 380, 52), cur != null ? "Begin anew" : "Begin", fChoice, BeginNew, true); y += 64;
            // after the ladder is thrown the tree stays closed until "Begin anew"
            if (!ladderThrown) { Button(g, new RectangleF(90, y, 380, 52), "The tree of propositions", fChoice, OpenMap, true); y += 64; }
            Button(g, new RectangleF(90, y, 380, 52), "Quit", fChoice, Close, true); y += 64;

            if (endingSeen) Txt(g,"∎  You have reached the silence.", fChoiceSub, Color.FromArgb(200, 200, 200), 94, y + 8);
            Txt(g,"Text: Ludwig Wittgenstein, Tractatus Logico-Philosophicus (1921); English translation by C. K. Ogden (1922), via Project Gutenberg eBook #5740.",
                fUiSmall, Color.FromArgb(150, 150, 150), 40, 686);
            Txt(g,"F11 fullscreen", fUiSmall, Color.FromArgb(120, 120, 120), 1150, 686);
            MuteButton(g, 1228, 642, Color.FromArgb(170, 170, 170));
        }

        void PaintGame(Graphics g)
        {
            PaintBackground(g, 0);
            Color faint = LightChapter ? Color.FromArgb(28, 60, 45, 30) : Color.FromArgb(26, 255, 255, 255);
            if (cur != null && shownChapter == chapter && chapter > 0)
                using (var b = new SolidBrush(faint)) g.DrawString(cur.Num, fBigNum, b, 90, 10, Fonts.Typo);

            Art.DrawLadder(g, ReadFraction, ladderThrown ? ladderFall : 0, t);

            bool talking = beat != null && beat.Kind == BeatKind.Text && !beat.IsBook && pages != null && reveal < pages[pageIdx].Chars;
            Art.DrawCharacter(g, 1010, antonExpr, talking, t, 1f, blinkClock);

            if (hideUI) return;

            // HUD
            Color hud = LightChapter ? Color.FromArgb(90, 70, 50) : Color.FromArgb(200, 210, 210, 220);
            string chap = Art.ChapterNames[Math.Max(0, Math.Min(7, chapter))];
            Txt(g,chap, fUiSmall, hud, 1260 - Measure(chap, fUiSmall), 14);
            string prog = (ladderThrown ? "ladder thrown away" : "rungs climbed  " + read.Count + " / " + Book.Props.Count);
            Txt(g, prog, fUiSmall, hud, 1260 - Measure(prog, fUiSmall), 34);
            string keys = "Space next · M tree · ← back · H hide · S sound · Esc menu";
            Txt(g, keys, fUiSmall, Color.FromArgb(LightChapter ? 150 : 110, hud), 1260 - Measure(keys, fUiSmall), 54);
            MuteButton(g, 1228, 80, hud);

            if (beat == null) return;

            if (beat.Kind == BeatKind.Choice)
            {
                // keep the last text visible behind the choices
                if (pages != null) PaintTextBox(g, null, true);
                PaintChoices(g);
            }
            else PaintTextBox(g, beat, false);
        }

        /// <summary>Write every page that can be voiced as "key TAB a|b TAB text", for tools/make_voice.ps1.</summary>
        public static void VoiceList(string path)
        {
            var g = Graphics.FromImage(new Bitmap(8, 8));
            var sb = new StringBuilder();
            var seen = new HashSet<string>();
            Action<IList<string>, bool, string> add = (paras, isBook, num) =>
            {
                var pages = TextLayout.Paginate(g, paras, !isBook, 1050, 184);
                for (int i = 0; i < pages.Count; i++)
                {
                    string text = PageText(pages[i]);
                    string key = Voice.Key(text);
                    if (key == null || !seen.Add(key)) continue;
                    string say = Voice.Clean((i == 0 && num != null ? num + ". " : "") + text);
                    sb.Append(key).Append('\t').Append(isBook ? 'b' : 'a').Append('\t').Append(say).Append('\n');
                }
            };
            var anton = new List<string[]> { Script.Intro, Script.AfterPreface, Script.LadderIntro, Script.LadderHold,
                                              Script.LadderThrown(1f), Script.LadderThrown(0.5f), Script.LadderThrown(0f) };
            anton.AddRange(Script.After.Values);
            foreach (string[] lines in anton) foreach (string line in lines) add(Anton(line).Paras, false, null);
            add(Book.Preface, true, null);
            foreach (Prop p in Book.Props) add(p.Paras, true, p.Num);
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        static string PageText(Page p)
        {
            var sb = new StringBuilder();
            foreach (Line l in p.Lines) { for (int i = 0; i < l.Items.Count; i++) { if (i > 0 && l.Items[i].Space) sb.Append(' '); sb.Append(l.Items[i].Text); } sb.Append(' '); }
            return sb.ToString();
        }

        void ToggleMute()
        {
            if (!Audio.Available) return;
            Audio.Muted = !Audio.Muted;
            if (Audio.Muted) Voice.Stop(); else spokenBeat = null;   // unmuting re-reads the page
            if (!Audio.Muted) Audio.Play(Sfx.Choose);
            Save();
        }

        // small speaker icon; sound waves when on, a cross when muted. Click toggles mute (same as S).
        void MuteButton(Graphics g, float x, float y, Color c)
        {
            if (!Audio.Available && !testMode) return;
            var r = new RectangleF(x, y, 32, 28);
            bool hover = r.Contains(mouse);
            if (hover) { hoverNow = "mute"; c = Color.FromArgb(243, 211, 139); }
            hits.Add(new Hit { R = r, A = ToggleMute });
            float cx = x + 4, cy = y + 14;
            using (var b = new SolidBrush(c))
                g.FillPolygon(b, new[] { new PointF(cx, cy - 4), new PointF(cx + 5, cy - 4), new PointF(cx + 12, cy - 10),
                                         new PointF(cx + 12, cy + 10), new PointF(cx + 5, cy + 4), new PointF(cx, cy + 4) });
            using (var pen = new Pen(c, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                if (Audio.Muted)
                {
                    g.DrawLine(pen, cx + 17, cy - 5, cx + 26, cy + 5);
                    g.DrawLine(pen, cx + 26, cy - 5, cx + 17, cy + 5);
                }
                else
                {
                    g.DrawArc(pen, cx + 8, cy - 6, 12, 12, -50, 100);
                    g.DrawArc(pen, cx + 6, cy - 11, 22, 22, -50, 100);
                }
            }
        }

        Beat lastTextBeat;

        void PaintTextBox(Graphics g, Beat b, bool dim)
        {
            if (b == null) b = lastTextBeat;
            if (b == null || pages == null || pages.Count == 0) return;

            var box = new RectangleF(60, 478, 1160, 226);
            FillRound(g, box, 14, Color.FromArgb(dim ? 200 : 242, 14, 16, 24));
            using (var p = Round(box, 14)) using (var pen = new Pen(Color.FromArgb(70, 243, 211, 139), 1.2f)) g.DrawPath(pen, p);

            string name = b.IsBook ? (b.Speaker == "PREFACE" ? "PREFACE" : "TRACTATUS   " + b.Speaker) : b.Speaker;
            float nw = Measure(name, fName) + 36;
            var plate = new RectangleF(80, 458, nw, 36);
            FillRound(g, plate, 8, b.IsBook ? Color.FromArgb(240, 120, 92, 48) : Color.FromArgb(240, 46, 66, 98));
            Txt(g,name, fName, Color.FromArgb(250, 244, 232), plate.X + 18, plate.Y + 8);

            Page pg = pages[Math.Min(pageIdx, pages.Count - 1)];
            float budget = dim ? 1e9f : reveal;
            TextLayout.Draw(g, pg, 95, 506, budget, dim ? Color.FromArgb(140, 243, 238, 230) : Color.FromArgb(243, 238, 230), DrawFigure);

            if (!dim)
            {
                if (pages.Count > 1)
                {
                    string pn = (pageIdx + 1) + " / " + pages.Count;
                    Txt(g,pn, fUiSmall, Color.FromArgb(130, 200, 200, 200), 1196 - Measure(pn, fUiSmall), 680);
                }
                if (reveal >= pg.Chars)
                {
                    float bob = (float)Math.Sin(t * 5) * 3;
                    using (var br = new SolidBrush(Color.FromArgb(220, 243, 211, 139)))
                        g.FillPolygon(br, new[] { new PointF(1190, 660 + bob), new PointF(1206, 660 + bob), new PointF(1198, 670 + bob) });
                }
            }
        }

        void PaintChoices(Graphics g)
        {
            var list = beat.Choices;
            float h = 64, gap = 10, w = 680;
            float total = list.Count * h + (list.Count - 1) * gap;
            float y = 440 - total;
            float x = 520 - w / 2;
            for (int i = 0; i < list.Count; i++)
            {
                var r = new RectangleF(x, y, w, h);
                bool hover = r.Contains(mouse);
                FillRound(g, r, 12, hover ? Color.FromArgb(240, 62, 68, 92) : Color.FromArgb(225, 20, 22, 32));
                using (var p = Round(r, 12)) using (var pen = new Pen(Color.FromArgb(hover ? 230 : 90, 243, 211, 139), 1.5f)) g.DrawPath(pen, p);
                Txt(g,(i + 1).ToString(), fUiBold, Color.FromArgb(160, 243, 211, 139), x + 18, y + 9);
                Txt(g,list[i].Label, fChoice, Color.FromArgb(246, 241, 232), x + 50, y + 8);
                if (!string.IsNullOrEmpty(list[i].Sub))
                {
                    string sub = list[i].Sub;
                    while (Measure(sub, fChoiceSub) > w - 70 && sub.Length > 4) sub = sub.Substring(0, sub.Length - 5) + "…";
                    Txt(g,sub, fChoiceSub, Color.FromArgb(180, 220, 214, 200), x + 50, y + 36);
                }
                Choice c = list[i];
                if (hover) hoverNow = "choice" + i + list[i].Label;
                hits.Add(new Hit { R = r, A = () => { Audio.Play(Sfx.Choose); c.Act(); } });
                y += h + gap;
            }
        }

        void PaintSilence(Graphics g)
        {
            float white = Math.Min(1f, silenceT / 6f);
            shownChapter = 7;
            PaintBackground(g, white);
            Art.DrawCharacter(g, 1010, Expr.Closed, false, t, Math.Max(0, 1 - silenceT / 8f), 1f);

            float boxA = Math.Max(0, 1 - silenceT / 1.5f);
            if (boxA > 0 && silencePage != null)
            {
                var box = new RectangleF(60, 478, 1160, 226);
                FillRound(g, box, 14, A(Color.FromArgb(14, 16, 24), 0.87f * boxA));
                TextLayout.Draw(g, silencePage, 95, 506, 1e9f, A(Color.FromArgb(243, 238, 230), boxA), DrawFigure);
            }
            if (dotsT < 2.2f)
            {
                float a = dotsT < 0.3f ? dotsT / 0.3f : Math.Max(0, 1 - (dotsT - 0.3f) / 1.9f);
                TextCentered(g, "…", fEnd, A(Color.FromArgb(90, 90, 90), a), 640, 330);
            }
        }

        void PaintEnding(Graphics g)
        {
            using (var b = new SolidBrush(Color.White)) g.FillRectangle(b, 0, 0, 1280, 720);
            float a1 = Math.Min(1, endingT / 2f), a2 = Math.Max(0, Math.Min(1, (endingT - 1.5f) / 2f)), a3 = Math.Max(0, Math.Min(1, (endingT - 4f) / 2f));
            TextCentered(g, "Tractatus Logico-Philosophicus", fEnd, A(Color.FromArgb(40, 40, 40), a1), 640, 270);
            TextCentered(g, "Ludwig Wittgenstein, 1921  ·  translated by C. K. Ogden, 1922", fEndSmall, A(Color.FromArgb(90, 90, 90), a2), 640, 336);
            TextCentered(g, "“He must surmount these propositions; then he sees the world rightly.”  6.54", fEndSmall, A(Color.FromArgb(120, 120, 120), a2), 640, 376);
            if (endingT > 3) TextCentered(g, "any key", fUiSmall, A(Color.FromArgb(150, 150, 150), a3), 640, 640);
        }

        void PaintMap(Graphics g)
        {
            using (var b = new SolidBrush(Color.FromArgb(252, 10, 11, 16))) g.FillRectangle(b, 0, 0, 1280, 720);
            Txt(g,"The tree of propositions", fSub, Color.FromArgb(243, 211, 139), 60, 24);
            Txt(g,"click a number to go there  ·  1–7 switch branch  ·  wheel scroll  ·  Esc close", fUiSmall, Color.FromArgb(150, 160, 170), 60, 60);

            if (ladderThrown && screen != Screen.Title)
            {
                TextCentered(g, "The ladder has been thrown away.", fSub, Color.FromArgb(200, 200, 200), 640, 330);
                return;
            }

            for (int i = 1; i <= 7; i++)
            {
                var r = new RectangleF(60 + (i - 1) * 80, 88, 70, 34);
                int tab = i;
                bool on = mapTab == i;
                FillRound(g, r, 8, on ? Color.FromArgb(240, 120, 92, 48) : Color.FromArgb(200, 30, 32, 44));
                TextCentered(g, i.ToString(), fMapNum, Color.FromArgb(240, 236, 226), r.X + r.Width / 2, r.Y + 7);
                hits.Add(new Hit { R = r, A = () => { mapTab = tab; mapScroll = 0; } });
            }
            var close = new RectangleF(1120, 88, 100, 34);
            Button(g, close, "Close", fUiSmall, () => mapOpen = false, true);

            var clip = new RectangleF(40, 136, 1200, 570);
            var st = g.Save();
            g.SetClip(clip);
            float y = clip.Y + 6 - mapScroll;
            foreach (Prop p in Book.Props)
            {
                if (p.Top != mapTab) continue;
                if (y > clip.Bottom) break;
                if (y + 26 >= clip.Y)
                {
                    var row = new RectangleF(50, y, 1180, 25);
                    bool hover = row.Contains(mouse) && clip.Contains(mouse);
                    if (p == cur) FillRound(g, row, 6, Color.FromArgb(120, 120, 92, 48));
                    else if (hover) FillRound(g, row, 6, Color.FromArgb(90, 80, 90, 120));
                    float x = 70 + p.Depth * 22;
                    bool seen = read.Contains(p.Num);
                    using (var b = new SolidBrush(seen ? Color.FromArgb(243, 211, 139) : Color.FromArgb(70, 200, 200, 200)))
                        g.FillEllipse(b, x - 14, y + 9, 7, 7);
                    Txt(g,p.Num, fMapNum, Color.FromArgb(seen ? 250 : 180, 240, 234, 222), x, y + 3);
                    float tx = x + Measure(p.Num, fMapNum) + 14;
                    string pv = p.Preview(140);
                    while (pv.Length > 4 && tx + Measure(pv, fMapText) > 1220) pv = pv.Substring(0, pv.Length - 5) + "…";
                    Txt(g,pv, fMapText, Color.FromArgb(seen ? 200 : 140, 210, 214, 222), tx, y + 5);
                    Prop target = p;
                    if (clip.Contains(new PointF(row.X + 1, Math.Max(row.Y, clip.Y) + 1)))
                        hits.Add(new Hit { R = RectangleF.Intersect(row, clip), A = () => EnterProp(target) });
                }
                y += 26;
            }
            g.Restore(st);
        }

        void PaintMenu(Graphics g)
        {
            using (var b = new SolidBrush(Color.FromArgb(200, 6, 6, 10))) g.FillRectangle(b, 0, 0, 1280, 720);
            TextCentered(g, "Paused", fSub, Color.FromArgb(243, 211, 139), 640, 150);
            float y = 210, x = 640 - 190;
            Button(g, new RectangleF(x, y, 380, 50), "Resume", fChoice, () => menuOpen = false, true); y += 62;
            Button(g, new RectangleF(x, y, 380, 50), "The tree of propositions", fChoice, OpenMap, !ladderThrown); y += 62;
            Button(g, new RectangleF(x, y, 185, 50), "Text:  " + SpeedNames[speedIdx], fChoice, () => { speedIdx = (speedIdx + 1) % 4; Save(); }, true);
            Button(g, new RectangleF(x + 195, y, 185, 50), "Voice:  " + Voice.ModeNames[Voice.Mode], fChoice, () => { Voice.Mode = (Voice.Mode + 1) % 3; spokenBeat = null; Save(); }, Voice.Available); y += 62;
            Button(g, new RectangleF(x, y, 185, 50), "Music:  " + Audio.LevelNames[Audio.MusicLevel], fChoice, () => { Audio.MusicLevel = (Audio.MusicLevel + 1) % 4; Save(); }, Audio.Available);
            Button(g, new RectangleF(x + 195, y, 185, 50), "Sound:  " + Audio.LevelNames[Audio.SfxLevel], fChoice, () => { Audio.SfxLevel = (Audio.SfxLevel + 1) % 4; Audio.Play(Sfx.Choose); Save(); }, Audio.Available); y += 62;
            Button(g, new RectangleF(x, y, 380, 50), "Fullscreen  (F11)", fChoice, ToggleFullscreen, true); y += 62;
            Button(g, new RectangleF(x, y, 380, 50), "Save and return to title", fChoice, ToTitle, true); y += 62;
            Button(g, new RectangleF(x, y, 380, 50), "Quit", fChoice, () => { Save(); Close(); }, true);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (screen == Screen.Game) Save();
            base.OnFormClosing(e);
        }
    }
}
