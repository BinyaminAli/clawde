// Sounds, off by default (tray menu: Sounds). Tiny and quiet, made in code rather than shipped as files: a fly's
// buzz when one hits the web, a soft tick when you pluck a strand, a little chime for a milestone. One switch for
// the whole household, kept in a file beside the saves.
using System;
using System.Collections.Generic;
using System.IO;
using SpiderShared;
#if !MAC
using System.Media;
#endif

namespace DeskSpider
{
    partial class Game
    {
        static string SoundPath { get { return Path.Combine(Plat.DataDir, "sounds_on.txt"); } }
        bool soundOn; float soundCheckT = -99, soundT = -99;
        public bool SoundOn
        {
            get { if (Time - soundCheckT > 3) { soundCheckT = Time; soundOn = File.Exists(SoundPath); } return soundOn; }
            set { try { if (value) File.WriteAllText(SoundPath, "on"); else if (File.Exists(SoundPath)) File.Delete(SoundPath); } catch { } soundOn = value; soundCheckT = Time; }
        }

#if !MAC
        static readonly Dictionary<string, byte[]> wavs = new Dictionary<string, byte[]>();
        SoundPlayer player;

        public void PlaySound(string name)
        {
            if (!SoundOn || Time - soundT < 0.4f) return;
            soundT = Time;
            try
            {
                byte[] w;
                if (!wavs.TryGetValue(name, out w)) { w = Make(name); wavs[name] = w; }
                if (w == null) return;
                if (player != null) player.Dispose();
                player = new SoundPlayer(new MemoryStream(w));
                player.Play();
            }
            catch { }
        }

        static byte[] Make(string name)
        {
            const int rate = 22050;
            float dur = name == "buzz" ? 0.45f : name == "tick" ? 0.05f : name == "chime" ? 0.6f : 0;
            if (dur <= 0) return null;
            int n = (int)(rate * dur);
            var pcm = new short[n];
            var rng = new Random(7);
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)rate, u = t / dur, v = 0;
                if (name == "buzz")
                {
                    // a wingbeat drone wobbling in pitch, fading in and out
                    double f = 190 + 25 * Math.Sin(t * 2 * Math.PI * 7);
                    double saw = 2 * ((t * f) % 1) - 1;
                    v = saw * 0.10 * Math.Min(1, u * 8) * Math.Min(1, (1 - u) * 5) * (0.75 + 0.25 * Math.Sin(t * 2 * Math.PI * 31));
                }
                else if (name == "tick") v = (rng.NextDouble() * 2 - 1) * 0.22 * Math.Exp(-u * 9);
                else if (name == "chime") v = (Math.Sin(t * 2 * Math.PI * 880) * 0.6 + Math.Sin(t * 2 * Math.PI * 1320) * 0.4) * 0.14 * Math.Exp(-u * 5) * Math.Min(1, u * 60);
                pcm[i] = (short)(Math.Max(-1, Math.Min(1, v)) * 32767);
            }
            var ms = new MemoryStream(); var bw = new BinaryWriter(ms);
            bw.Write(new[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' }); bw.Write(36 + n * 2);
            bw.Write(new[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E', (byte)'f', (byte)'m', (byte)'t', (byte)' ' });
            bw.Write(16); bw.Write((short)1); bw.Write((short)1); bw.Write(rate); bw.Write(rate * 2); bw.Write((short)2); bw.Write((short)16);
            bw.Write(new[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' }); bw.Write(n * 2);
            foreach (var s in pcm) bw.Write(s);
            bw.Flush();
            return ms.ToArray();
        }
#else
        public void PlaySound(string name) { }
#endif
    }
}
