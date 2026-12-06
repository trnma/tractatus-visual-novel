using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Speech.Synthesis;
using System.Text;

namespace TractatusVN
{
    /// <summary>
    /// Voice-over. Pages are pre-recorded with Piper (tools/make_voice.ps1) into a "voice" folder next to the exe,
    /// one MP3 per page named by a hash of the page text. Pages without a recording fall back to the Windows voices.
    /// </summary>
    static class Voice
    {
        public static int Mode = 2;                       // 0 off, 1 Anton only, 2 Anton and the book
        public static readonly string[] ModeNames = { "Off", "Anton", "All" };
        public static bool Available { get { return dir != null || synth != null; } }

        static string dir;                                // folder of recorded pages, or null
        static bool open;                                 // an MCI clip is open
        static SpeechSynthesizer synth;
        static string anton, book;

        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        static extern int mciSendString(string cmd, StringBuilder ret, int retLen, IntPtr hwnd);

        static string Mci(string cmd)
        {
            var sb = new StringBuilder(128);
            return mciSendString(cmd, sb, sb.Capacity, IntPtr.Zero) == 0 ? sb.ToString() : null;
        }

        public static void Start()
        {
            string d = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "voice");
            if (Directory.Exists(d) && Directory.EnumerateFiles(d, "*.mp3").Any()) dir = d;
            try
            {
                synth = new SpeechSynthesizer();
                synth.SetOutputToDefaultAudioDevice();
                var voices = synth.GetInstalledVoices().Where(v => v.Enabled).Select(v => v.VoiceInfo).ToList();
                if (voices.Count == 0) { synth.Dispose(); synth = null; return; }
                var male = voices.FirstOrDefault(v => v.Gender == VoiceGender.Male && v.Culture.Name.StartsWith("en"))
                        ?? voices.FirstOrDefault(v => v.Culture.Name.StartsWith("en")) ?? voices[0];
                var other = voices.FirstOrDefault(v => v.Name != male.Name && v.Culture.Name.StartsWith("en"));
                anton = male.Name;
                book = other != null ? other.Name : male.Name;
            }
            catch { synth = null; }
        }

        public static void Stop()
        {
            if (open) { Mci("close vo"); open = false; }
            if (synth != null) try { synth.SpeakAsyncCancelAll(); } catch { }
        }

        public static void Shutdown()
        {
            Stop();
            if (synth != null) try { synth.Dispose(); } catch { }
            synth = null;
        }

        public static bool Playing
        {
            get
            {
                if (open) return Mci("status vo mode") == "playing";
                try { return synth != null && synth.State == SynthesizerState.Speaking; } catch { return false; }
            }
        }

        /// <summary>Speak one page, cutting off whatever was being said. Returns the clip length in seconds (0 if unknown or silent).</summary>
        public static float Say(string pageText, string num, bool isBook)
        {
            Stop();
            if (Mode == 0 || (isBook && Mode < 2) || Audio.Muted) return 0;
            string key = Key(pageText);
            if (key == null) return 0;
            if (dir != null)
            {
                string f = Path.Combine(dir, key + ".mp3");
                if (File.Exists(f) && Mci("open \"" + f + "\" type mpegvideo alias vo") != null)
                {
                    open = true;
                    Mci("set vo time format milliseconds");
                    Mci("play vo");
                    float ms;
                    string len = Mci("status vo length");
                    return len != null && float.TryParse(len, out ms) ? ms / 1000f : 0;
                }
            }
            if (synth == null) return 0;
            try
            {
                synth.SelectVoice(isBook ? book : anton);
                synth.Rate = isBook ? -1 : 0;
                synth.SpeakAsync(Clean((num != null ? num + ". " : "") + pageText));
            }
            catch { }
            return 0;
        }

        /// <summary>Recording name for a page: a hash of its spoken words, so layout or punctuation tweaks elsewhere don't matter.</summary>
        public static string Key(string pageText)
        {
            string c = Clean(pageText);
            if (c.Length == 0 || !c.Any(char.IsLetter)) return null;
            using (var sha = SHA1.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(c));
                return BitConverter.ToString(h, 0, 8).Replace("-", "").ToLowerInvariant();
            }
        }

        // keep words, numbers and punctuation; logic symbols and table rules would be read as noise
        public static string Clean(string s)
        {
            var sb = new StringBuilder(s.Length);
            bool space = false;
            foreach (char c in s)
            {
                bool keep = char.IsLetterOrDigit(c) || ".,;:!?'’\"“”()-".IndexOf(c) >= 0;
                if (c == '—' || c == '–') { sb.Append(", "); space = true; continue; }
                if (keep) { sb.Append(c); space = false; }
                else if (!space) { sb.Append(' '); space = true; }
            }
            return sb.ToString().Trim();
        }
    }
}
