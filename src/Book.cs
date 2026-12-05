using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace TractatusVN
{
    /// <summary>One numbered proposition of the Tractatus.</summary>
    class Prop
    {
        public string Num;          // "2.0121"
        public string Digits;       // "20121" - prefix of every comment on it
        public List<string> Paras = new List<string>();
        public int Index;           // position in reading order
        public int Depth;           // digits after the point
        public int Top;             // 1..7
        public Prop Parent;
        public List<Prop> Children = new List<Prop>();

        public string Preview(int max)
        {
            string s = Paras.Count > 0 ? Paras[0] : "";
            var sb = new StringBuilder();
            foreach (char c in s)
            {
                if (c == '\x0e' || c == '\x0f') continue;
                sb.Append(c == '\n' ? ' ' : c);
            }
            s = sb.ToString().Replace("|", "").Trim();
            if (s.StartsWith("[[FIG")) s = "(figure)";
            return s.Length > max ? s.Substring(0, max - 1) + "…" : s;
        }
    }

    /// <summary>Loads the embedded Ogden text produced by tools/convert_tractatus.py.</summary>
    static class Book
    {
        public static readonly List<Prop> Props = new List<Prop>();
        public static readonly Dictionary<string, Prop> ByNum = new Dictionary<string, Prop>();
        public static readonly List<string> Preface = new List<string>();

        public static void Load()
        {
            string text;
            using (Stream s = typeof(Book).Assembly.GetManifestResourceStream("tractatus_en.txt"))
            using (var r = new StreamReader(s, Encoding.UTF8))
                text = r.ReadToEnd();

            List<string> target = null;
            var buf = new List<string>();
            Action flush = () =>
            {
                if (buf.Count > 0 && target != null) target.Add(string.Join("\n", buf.ToArray()));
                buf.Clear();
            };

            foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                if (target == null && raw.StartsWith("#")) continue;
                if (raw == "@PREFACE") { flush(); target = Preface; continue; }
                if (raw.StartsWith("@P "))
                {
                    flush();
                    var p = new Prop();
                    p.Num = raw.Substring(3).Trim();
                    p.Digits = p.Num.Replace(".", "");
                    int dot = p.Num.IndexOf('.');
                    p.Depth = dot < 0 ? 0 : p.Num.Length - dot - 1;
                    p.Top = p.Num[0] - '0';
                    p.Index = Props.Count;
                    Props.Add(p);
                    ByNum[p.Num] = p;
                    target = p.Paras;
                    continue;
                }
                if (raw.Length == 0) flush(); else buf.Add(raw);
            }
            flush();

            foreach (Prop p in Props)
            {
                string q = p.Num;
                while (q.Length > 1)
                {
                    q = q.Substring(0, q.Length - 1).TrimEnd('0').TrimEnd('.');
                    if (ByNum.ContainsKey(q)) { p.Parent = ByNum[q]; p.Parent.Children.Add(p); break; }
                    if (q.IndexOf('.') < 0 && !ByNum.ContainsKey(q)) break;
                }
            }
        }

        public static Prop Next(Prop p) { return p.Index + 1 < Props.Count ? Props[p.Index + 1] : null; }
        public static Prop Prev(Prop p) { return p.Index > 0 ? Props[p.Index - 1] : null; }

        /// <summary>First proposition after p that is not a comment on p.</summary>
        public static Prop AfterBranch(Prop p)
        {
            int i = p.Index + 1;
            while (i < Props.Count && Props[i].Digits.StartsWith(p.Digits)) i++;
            return i < Props.Count ? Props[i] : null;
        }
    }
}
