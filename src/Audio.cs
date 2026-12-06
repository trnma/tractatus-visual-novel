using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace TractatusVN
{
    enum Sfx { Page, Choose, Hover, Rung, LadderFall, Bell, Menu }

    enum Kind { Sine, Pad, Bell, Tri, Pluck, MusicBox, Marimba, Piano, Wood, Noise }

    /// <summary>
    /// All music and sound is synthesised while the game runs: nothing is loaded from files.
    /// A background thread mixes voices into a small ring of waveOut buffers.
    /// </summary>
    static class Audio
    {
        public const int SR = 44100;
        const int Frames = 1024, NBuf = 4;

        public static readonly float[] Levels = { 0f, 0.35f, 0.65f, 1f };
        public static readonly string[] LevelNames = { "Off", "Low", "Medium", "High" };
        public static int MusicLevel = 2, SfxLevel = 2;
        public static volatile bool Ducked;   // music drops while the voice-over speaks
        public static bool Muted;   // master mute, faded in the mixer so it never clicks

        static volatile int targetChapter = -2;   // -2 untouched, -1 = silence
        static volatile float targetFade = 2.5f;
        static readonly ConcurrentQueue<Sfx> queue = new ConcurrentQueue<Sfx>();
        static Thread thread;
        static volatile bool running;
        static IntPtr hwo;
        public static bool Available { get; private set; }

        public static void SetMusic(int chapter) { SetMusic(chapter, 2.5f); }

        /// <summary>chapter 0..6 plays that chapter's theme; anything else fades to silence over fadeSeconds.</summary>
        public static void SetMusic(int chapter, float fadeSeconds)
        {
            targetFade = fadeSeconds;
            targetChapter = chapter;
        }

        public static void Play(Sfx s) { if (Available && SfxLevel > 0 && !Muted) queue.Enqueue(s); }

        // ------------------------------------------------------------------ waveOut

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        struct WaveFormat
        {
            public ushort wFormatTag, nChannels;
            public uint nSamplesPerSec, nAvgBytesPerSec;
            public ushort nBlockAlign, wBitsPerSample, cbSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct WaveHdr
        {
            public IntPtr lpData;
            public int dwBufferLength, dwBytesRecorded;
            public IntPtr dwUser;
            public int dwFlags, dwLoops;
            public IntPtr lpNext, reserved;
        }

        const int WHDR_DONE = 1;

        [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr h, int dev, ref WaveFormat fmt, IntPtr cb, IntPtr inst, int flags);
        [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr h);

        public static void Start()
        {
            try
            {
                var fmt = new WaveFormat { wFormatTag = 1, nChannels = 2, nSamplesPerSec = SR, nAvgBytesPerSec = SR * 4, nBlockAlign = 4, wBitsPerSample = 16 };
                if (waveOutOpen(out hwo, -1, ref fmt, IntPtr.Zero, IntPtr.Zero, 0) != 0) return; // no audio device: play silently
                Available = true;
                running = true;
                thread = new Thread(Run) { IsBackground = true, Name = "audio", Priority = ThreadPriority.AboveNormal };
                thread.Start();
            }
            catch (Exception) { Available = false; }
        }

        public static void Stop()
        {
            if (!Available) return;
            running = false;
            if (thread != null) thread.Join(500);
        }

        static void Run()
        {
            int hdrSize = Marshal.SizeOf(typeof(WaveHdr));
            int flagsOff = (int)Marshal.OffsetOf(typeof(WaveHdr), "dwFlags");
            var hdrs = new IntPtr[NBuf];
            var data = new IntPtr[NBuf];
            var pcm = new short[Frames * 2];
            var mixer = new Mixer();
            for (int i = 0; i < NBuf; i++)
            {
                data[i] = Marshal.AllocHGlobal(Frames * 4);
                hdrs[i] = Marshal.AllocHGlobal(hdrSize);
                var h = new WaveHdr { lpData = data[i], dwBufferLength = Frames * 4 };
                Marshal.StructureToPtr(h, hdrs[i], false);
                waveOutPrepareHeader(hwo, hdrs[i], hdrSize);
                mixer.Render(pcm, Frames);
                Marshal.Copy(pcm, 0, data[i], pcm.Length);
                waveOutWrite(hwo, hdrs[i], hdrSize);
            }
            while (running)
            {
                bool wrote = false;
                for (int i = 0; i < NBuf; i++)
                {
                    if ((Marshal.ReadInt32(hdrs[i], flagsOff) & WHDR_DONE) == 0) continue;
                    mixer.Render(pcm, Frames);
                    Marshal.Copy(pcm, 0, data[i], pcm.Length);
                    waveOutWrite(hwo, hdrs[i], hdrSize);
                    wrote = true;
                }
                if (!wrote) Thread.Sleep(3);
            }
            waveOutReset(hwo);
            for (int i = 0; i < NBuf; i++)
            {
                waveOutUnprepareHeader(hwo, hdrs[i], hdrSize);
                Marshal.FreeHGlobal(hdrs[i]);
                Marshal.FreeHGlobal(data[i]);
            }
            waveOutClose(hwo);
        }

        // ------------------------------------------------------------------ offline test: Tractatus.exe --audio <dir>

        /// <summary>Writes each chapter's music and every sound effect to WAV files and returns level statistics.</summary>
        public static string RenderTests(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new System.Text.StringBuilder();
            MusicLevel = SfxLevel = 3;
            for (int ch = 0; ch <= 6; ch++)
            {
                var m = new Mixer();
                SetMusic(ch, 0.01f);
                log.AppendLine(WriteWav(Path.Combine(dir, "music_ch" + ch + ".wav"), m, 30, null) + "   melody notes " + m.Notes);
            }
            foreach (Sfx s in Enum.GetValues(typeof(Sfx)))
            {
                var m = new Mixer();
                SetMusic(-1, 0.01f);
                log.AppendLine(WriteWav(Path.Combine(dir, "sfx_" + s + ".wav"), m, s == Sfx.Bell ? 6 : 2.5, s));
            }
            return log.ToString();
        }

        static string WriteWav(string path, Mixer m, double seconds, object sfx)
        {
            int frames = (int)(seconds * SR);
            var all = new short[frames * 2];
            var block = new short[Frames * 2];
            bool queued = false;
            for (int pos = 0; pos < frames; pos += Frames)
            {
                if (sfx != null && !queued && pos > SR / 10) { queue.Enqueue((Sfx)sfx); queued = true; }
                m.Render(block, Frames);
                Array.Copy(block, 0, all, pos * 2, Math.Min(block.Length, all.Length - pos * 2));
            }
            double sum = 0; int peak = 0, clipped = 0;
            foreach (short v in all) { sum += (double)v * v; int a = Math.Abs((int)v); if (a > peak) peak = a; if (a >= 32000) clipped++; }
            double rms = Math.Sqrt(sum / all.Length) / 32768.0;
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + all.Length * 2);
                w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' }); w.Write(16); w.Write((short)1); w.Write((short)2);
                w.Write(SR); w.Write(SR * 4); w.Write((short)4); w.Write((short)16);
                w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(all.Length * 2);
                foreach (short v in all) w.Write(v);
            }
            return string.Format("{0,-22} peak {1,5:0.0} dBFS   rms {2,6:0.0} dBFS   clipped {3}",
                Path.GetFileName(path), 20 * Math.Log10(Math.Max(1, peak) / 32768.0), 20 * Math.Log10(Math.Max(1e-9, rms)), clipped);
        }

        // ------------------------------------------------------------------ synthesis

        class Theme
        {
            public int Root;
            public int[] Scale;
            public int[][] Chords;      // scale degrees
            public double Bar;          // seconds per chord
            public int Steps;           // melody steps per bar
            public double Density;      // chance a step plays (Random mode)
            public string Mode = "Random"; // Random | Arp | Binary
            public Kind Lead;
            public int LeadOct;
            public double LeadDecay;
            public float PadLevel, LeadLevel, NoiseLevel, NoiseCut;

            public static Theme For(int ch)
            {
                switch (ch)
                {
                    case 0: return new Theme { Root = 50, Scale = new[] { 0, 2, 3, 5, 7, 8, 10 }, Chords = new[] { new[] { 0, 2, 4 }, new[] { 5, 7, 9 }, new[] { 3, 5, 7 }, new[] { 4, 6, 8 } }, Bar = 7, Steps = 8, Density = 0.22, Lead = Kind.Piano, LeadOct = 1, LeadDecay = 1.6, PadLevel = 0.05f, LeadLevel = 0.2f, NoiseLevel = 0.05f, NoiseCut = 0.12f };
                    case 1: return new Theme { Root = 48, Scale = new[] { 0, 2, 4, 6, 7, 9, 11 }, Chords = new[] { new[] { 0, 4, 9 }, new[] { 1, 5, 8 }, new[] { 5, 9, 11 }, new[] { 4, 8, 13 } }, Bar = 8, Steps = 8, Density = 0.3, Lead = Kind.Bell, LeadOct = 2, LeadDecay = 3.5, PadLevel = 0.055f, LeadLevel = 0.15f, NoiseLevel = 0.03f, NoiseCut = 0.02f };
                    case 2: return new Theme { Root = 53, Scale = new[] { 0, 2, 4, 5, 7, 9, 11 }, Chords = new[] { new[] { 0, 2, 4, 6 }, new[] { 3, 5, 7, 9 }, new[] { 5, 7, 9, 11 }, new[] { 4, 6, 8, 10 } }, Bar = 6, Steps = 12, Mode = "Arp", Lead = Kind.MusicBox, LeadOct = 2, LeadDecay = 1.0, PadLevel = 0.04f, LeadLevel = 0.13f };
                    case 3: return new Theme { Root = 52, Scale = new[] { 0, 2, 4, 6, 8, 10 }, Chords = new[] { new[] { 0, 2, 4 }, new[] { 1, 3, 5 }, new[] { 0, 3, 5 }, new[] { 2, 4, 6 } }, Bar = 9, Steps = 6, Density = 0.25, Lead = Kind.Tri, LeadOct = 1, LeadDecay = 2.0, PadLevel = 0.05f, LeadLevel = 0.17f, NoiseLevel = 0.012f, NoiseCut = 0.3f };
                    case 4: return new Theme { Root = 55, Scale = new[] { 0, 2, 3, 5, 7, 9, 10 }, Chords = new[] { new[] { 0, 2, 4 }, new[] { 3, 5, 7 }, new[] { 1, 3, 5 }, new[] { 4, 6, 8 } }, Bar = 5, Steps = 10, Density = 0.45, Lead = Kind.Pluck, LeadOct = 1, LeadDecay = 1.5, PadLevel = 0.04f, LeadLevel = 0.3f };
                    case 5: return new Theme { Root = 57, Scale = new[] { 0, 3, 5, 7, 10 }, Chords = new[] { new[] { 0, 2, 4 }, new[] { 3, 5, 7 }, new[] { 1, 3, 5 }, new[] { 2, 4, 6 } }, Bar = 4, Steps = 16, Mode = "Binary", Lead = Kind.Marimba, LeadOct = 1, LeadDecay = 0.5, PadLevel = 0.04f, LeadLevel = 0.12f };
                    case 6: return new Theme { Root = 46, Scale = new[] { 0, 2, 4, 5, 7, 9, 10 }, Chords = new[] { new[] { 0, 2, 4, 7 }, new[] { 6, 8, 10 }, new[] { 3, 5, 7 }, new[] { 4, 6, 8, 11 } }, Bar = 10, Steps = 5, Density = 0.25, Lead = Kind.Bell, LeadOct = 2, LeadDecay = 5, PadLevel = 0.07f, LeadLevel = 0.13f, NoiseLevel = 0.035f, NoiseCut = 0.03f };
                    default: return null; // 7: silence
                }
            }

            public double Freq(int degree, int octave)
            {
                int n = Scale.Length;
                int d = degree % n; if (d < 0) d += n;
                int oct = (int)Math.Floor(degree / (double)n);
                int midi = Root + Scale[d] + 12 * (oct + octave);
                return 440.0 * Math.Pow(2, (midi - 69) / 12.0);
            }
        }

        class Layer
        {
            public Theme T;
            public float Gain, Target = 1, Rate = 0.4f;
            public double Clock, NextStep;
            public int Step, Bar = -1, Walk;
            public float NoiseLp, NoiseLp2;
            public Random Rnd;
            public int[] Chord;
        }

        class Voice
        {
            public Kind K;
            public double F, Ph, T, Att = 0.005, Dec = 0.5, Len, Amp, Pan, Drop;
            public Layer L;                 // null = sound effect
            public float[] Ks; public int KsI;
            public float Lp; public float Cut = 0.3f;
            public bool Done;

            public float Next(double dt, Random rnd)
            {
                T += dt;
                if (T < 0) return 0;
                double e;
                if (T < Att) e = T / Att;
                else if (Len > 0) e = T < Att + Len ? 1 : Math.Exp(-(T - Att - Len) / Dec);
                else e = Math.Exp(-(T - Att) / Dec);
                if (T > Att + Len && e < 0.0004) { Done = true; return 0; }

                double f = F * (1 + Drop * Math.Exp(-T * 30));
                Ph += f * dt;
                if (Ph > 1e6) Ph -= Math.Floor(Ph);
                double p = Ph * 2 * Math.PI, s;
                switch (K)
                {
                    case Kind.Pad: s = Math.Sin(p) * 0.6 + Math.Sin(p * 1.004 + 1) * 0.5 + Math.Sin(p * 2.002) * 0.12; break;
                    case Kind.Bell: s = Math.Sin(p) + 0.45 * Math.Sin(p * 2.76) * Math.Exp(-T * 2) + 0.2 * Math.Sin(p * 5.4) * Math.Exp(-T * 5); break;
                    case Kind.Tri: { double x = Ph - Math.Floor(Ph); s = (4 * Math.Abs(x - 0.5) - 1) * 0.9; break; }
                    case Kind.MusicBox: s = Math.Sin(p) + 0.3 * Math.Sin(p * 3) * Math.Exp(-T * 6) + 0.12 * Math.Sin(p * 6.1) * Math.Exp(-T * 12); break;
                    case Kind.Marimba: s = Math.Sin(p) + 0.5 * Math.Sin(p * 4) * Math.Exp(-T * 25); break;
                    case Kind.Piano: s = Math.Sin(p) + 0.35 * Math.Sin(p * 2) * Math.Exp(-T * 3) + 0.12 * Math.Sin(p * 3) * Math.Exp(-T * 6); break;
                    case Kind.Wood: s = Math.Sin(p) * 0.8 + (rnd.NextDouble() * 2 - 1) * Math.Exp(-T * 120) * 0.6; break;
                    case Kind.Noise:
                        Lp += Cut * ((float)(rnd.NextDouble() * 2 - 1) - Lp);
                        s = Lp * 2.5; break;
                    case Kind.Pluck:
                        {
                            if (Ks == null)
                            {
                                int n = Math.Max(2, (int)(SR / F));
                                Ks = new float[n];
                                float mean = 0;
                                for (int i = 0; i < n; i++) { Ks[i] = (float)(rnd.NextDouble() * 2 - 1); mean += Ks[i]; }
                                mean /= n;
                                for (int i = 0; i < n; i++) Ks[i] -= mean;   // no DC offset
                            }
                            int j = (KsI + 1) % Ks.Length;
                            float o = Ks[KsI];
                            Ks[KsI] = 0.4996f * (Ks[KsI] + Ks[j]);
                            KsI = j;
                            s = o; break;
                        }
                    default: s = Math.Sin(p); break;
                }
                return (float)(s * e * Amp);
            }
        }

        class Mixer
        {
            readonly List<Voice> voices = new List<Voice>();
            readonly List<Layer> layers = new List<Layer>();
            readonly Random rnd = new Random();
            int chapter = -2;
            readonly float[] dl = new float[(int)(SR * 0.211)], dr = new float[(int)(SR * 0.293)];
            int il, ir;
            float fl, fr;
            int ctl;
            float master = 1, duck = 1;

            public void Render(short[] buf, int frames)
            {
                const double dt = 1.0 / SR;
                duck += ((Ducked ? 0.4f : 1f) - duck) * 0.2f;   // per buffer, about 0.2 s to settle
                float music = Levels[MusicLevel] * duck, sfxV = Levels[SfxLevel];
                for (int n = 0; n < frames; n++)
                {
                    if (ctl-- <= 0) { Control(64 * dt); ctl = 63; }
                    double l = 0, r = 0;
                    for (int i = 0; i < voices.Count; i++)
                    {
                        Voice v = voices[i];
                        float s = v.Next(dt, rnd);
                        float g = v.L != null ? v.L.Gain * music : sfxV;
                        double a = (v.Pan + 1) * Math.PI / 4;
                        l += s * g * Math.Cos(a);
                        r += s * g * Math.Sin(a);
                    }
                    for (int i = 0; i < layers.Count; i++)
                    {
                        Layer y = layers[i];
                        if (y.T.NoiseLevel <= 0) continue;
                        float w = (float)(rnd.NextDouble() * 2 - 1);
                        y.NoiseLp += y.T.NoiseCut * (w - y.NoiseLp);
                        y.NoiseLp2 += y.T.NoiseCut * (y.NoiseLp - y.NoiseLp2);
                        double swell = 0.7 + 0.3 * Math.Sin(y.Clock * 0.4);
                        double s = y.NoiseLp2 * 3 * y.T.NoiseLevel * y.Gain * music * swell;
                        l += s; r += s * 0.9;
                    }
                    // two cross-fed delay lines as a small room
                    float inL = (float)l, inR = (float)r;
                    float oL = dl[il], oR = dr[ir];
                    fl += 0.35f * (oR - fl);
                    fr += 0.35f * (oL - fr);
                    dl[il] = inL * 0.5f + fl * 0.48f;
                    dr[ir] = inR * 0.5f + fr * 0.48f;
                    il = (il + 1) % dl.Length; ir = (ir + 1) % dr.Length;
                    double outL = Math.Tanh(inL + oL * 0.45), outR = Math.Tanh(inR + oR * 0.45);
                    master += ((Muted ? 0f : 1f) - master) * 0.0005f;   // ~50 ms fade
                    buf[n * 2] = (short)(outL * 30000 * master);
                    buf[n * 2 + 1] = (short)(outR * 30000 * master);
                }
            }

            void Control(double dt)
            {
                Sfx s;
                while (queue.TryDequeue(out s)) Spawn(s);

                int want = targetChapter;
                if (want != chapter && want != -2)
                {
                    chapter = want;
                    float rate = 1f / Math.Max(0.01f, targetFade);
                    foreach (Layer y in layers) { y.Target = 0; y.Rate = rate; }
                    Theme th = Theme.For(want);
                    if (th != null) layers.Add(new Layer { T = th, Rnd = new Random(want * 7919 + 1), Rate = rate, Gain = 0 });
                }

                for (int i = layers.Count - 1; i >= 0; i--)
                {
                    Layer y = layers[i];
                    float step = (float)(y.Rate * dt);
                    y.Gain = y.Gain < y.Target ? Math.Min(y.Target, y.Gain + step) : Math.Max(y.Target, y.Gain - step);
                    if (y.Target == 0 && y.Gain == 0) { layers.RemoveAt(i); continue; }
                    Sequence(y, dt);
                }
                voices.RemoveAll(v => v.Done);
                if (voices.Count > 64) voices.RemoveRange(0, voices.Count - 64);
            }

            void Sequence(Layer y, double dt)
            {
                Theme th = y.T;
                y.Clock += dt;
                int bar = (int)(y.Clock / th.Bar);
                if (bar != y.Bar)
                {
                    y.Bar = bar;
                    y.Chord = th.Chords[bar % th.Chords.Length];
                    y.Step = 0;
                    y.NextStep = bar * th.Bar;
                    if (y.Target > 0)
                        for (int i = 0; i < y.Chord.Length; i++)
                            voices.Add(new Voice { K = Kind.Pad, F = th.Freq(y.Chord[i], 0), Att = 2.0, Len = th.Bar - 1.5, Dec = 1.6, Amp = th.PadLevel / Math.Sqrt(y.Chord.Length), Pan = (i - (y.Chord.Length - 1) / 2.0) * 0.35, L = y });
                }
                while (y.Clock >= y.NextStep && y.Step < th.Steps)
                {
                    if (y.Target > 0) Melody(y, bar);
                    y.Step++;
                    y.NextStep = bar * th.Bar + y.Step * th.Bar / th.Steps;
                }
            }

            public int Notes;   // melody notes started (reported by --audio)

            void Melody(Layer y, int bar)
            {
                Theme th = y.T;
                int deg;
                if (th.Mode == "Arp")
                {
                    int n = y.Chord.Length, k = y.Step % (2 * n - 2);
                    deg = y.Chord[k < n ? k : 2 * n - 2 - k];
                }
                else if (th.Mode == "Binary")
                {
                    // a truth table read aloud: each step is T (high) or F (low)
                    int row = (bar * 4 + y.Step / 4) % 16;
                    bool truth = ((row >> (3 - y.Step % 4)) & 1) == 1;
                    if (y.Step % 2 == 1 && y.Rnd.NextDouble() < 0.4) return;
                    deg = truth ? y.Chord[y.Chord.Length - 1] + 2 : y.Chord[0] - 3;
                }
                else
                {
                    if (y.Rnd.NextDouble() > th.Density) return;
                    y.Walk += y.Rnd.Next(-2, 3);
                    y.Walk = Math.Max(-2, Math.Min(7, y.Walk));
                    deg = y.Chord[0] + y.Walk;
                }
                Notes++;
                voices.Add(new Voice
                {
                    K = th.Lead, F = th.Freq(deg, th.LeadOct), Att = th.Lead == Kind.Pluck ? 0.001 : 0.004,
                    Dec = th.LeadDecay, Amp = th.LeadLevel, Pan = y.Rnd.NextDouble() * 1.2 - 0.6, L = y
                });
            }

            void Spawn(Sfx s)
            {
                switch (s)
                {
                    case Sfx.Page:
                        voices.Add(new Voice { K = Kind.Noise, Cut = 0.25f, Att = 0.02, Dec = 0.07, Amp = 0.22, Pan = 0.2 });
                        voices.Add(new Voice { K = Kind.Noise, Cut = 0.6f, Att = 0.01, Dec = 0.03, Amp = 0.08, Pan = -0.2, T = -0.06 });
                        break;
                    case Sfx.Choose:
                        voices.Add(new Voice { K = Kind.Bell, F = 1318.5, Dec = 0.45, Amp = 0.12, Pan = -0.2 });
                        voices.Add(new Voice { K = Kind.Bell, F = 1975.5, Dec = 0.6, Amp = 0.1, Pan = 0.2, T = -0.08 });
                        break;
                    case Sfx.Hover:
                        voices.Add(new Voice { K = Kind.Sine, F = 1760, Att = 0.002, Dec = 0.025, Amp = 0.04 });
                        break;
                    case Sfx.Rung:
                        voices.Add(new Voice { K = Kind.Wood, F = 540, Att = 0.001, Dec = 0.07, Amp = 0.28, Drop = 0.6, Pan = -0.5 });
                        break;
                    case Sfx.LadderFall:
                        voices.Add(new Voice { K = Kind.Noise, Cut = 0.08f, Att = 0.35, Dec = 0.5, Amp = 0.18, Pan = -0.6 });
                        for (int i = 0; i < 8; i++)
                            voices.Add(new Voice { K = Kind.Wood, F = 620 - i * 45 + rnd.Next(-30, 30), Att = 0.001, Dec = 0.06 + i * 0.01, Amp = 0.3 - i * 0.025, Drop = 0.8, Pan = -0.7 + i * 0.12, T = -(0.25 + i * 0.13 + i * i * 0.012) });
                        break;
                    case Sfx.Bell:
                        voices.Add(new Voice { K = Kind.Bell, F = 110, Att = 0.003, Dec = 5.5, Amp = 0.35 });
                        voices.Add(new Voice { K = Kind.Bell, F = 220.5, Att = 0.003, Dec = 3.5, Amp = 0.15, Pan = 0.3 });
                        break;
                    case Sfx.Menu:
                        voices.Add(new Voice { K = Kind.Sine, F = 660, Att = 0.003, Dec = 0.08, Amp = 0.06 });
                        break;
                }
            }
        }
    }
}
