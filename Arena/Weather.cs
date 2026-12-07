// Weather: passing rain showers, shared by every spider. The hub draws the rain; clients react (wet silk, shelter).
using System;
using System.Collections.Generic;
using SpiderShared;

namespace SpiderArena
{
    class Drop { public double X, Y, VY, StopY; public bool Ledge; }
    class Splash { public double X, Y, T; }

    static partial class Hub
    {
        static double rain, rainTarget, wind, weatherT = 420;
        static List<Drop> drops = new List<Drop>();
        static List<Splash> splashes = new List<Splash>();

        static void Weather(double dt)
        {
            weatherT -= dt;
            if (weatherT <= 0)
            {
                if (rainTarget > 0) { rainTarget = 0; weatherT = R(Rules.RainGapMin, Rules.RainGapMax); Log("rain easing off"); }
                else { rainTarget = R(0.35, 1); wind = R(-70, 70); weatherT = R(Rules.RainLenMin, Rules.RainLenMax); Log("rain begins (" + Math.Round(rainTarget, 2) + ")"); }
            }
            rain += (rainTarget - rain) * Math.Min(1, dt * 0.12);
            if (rain < 0.005 && rainTarget == 0) rain = 0;
            int want = (int)(rain * 260 * mons.Count);
            while (drops.Count < want) drops.Add(NewDrop(true));
            for (int i = drops.Count - 1; i >= 0; i--)
            {
                var d = drops[i];
                d.Y += d.VY * dt; d.X += wind * dt;
                if (d.Y >= d.StopY)
                {
                    if (d.Ledge && splashes.Count < 300) { var s = new Splash(); s.X = d.X; s.Y = d.StopY; splashes.Add(s); }
                    if (drops.Count > want) drops.RemoveAt(i); else drops[i] = NewDrop(false);
                }
            }
            for (int i = splashes.Count - 1; i >= 0; i--) { splashes[i].T += dt; if (splashes[i].T > 0.18) splashes.RemoveAt(i); }
        }

        static Drop NewDrop(bool anywhere)
        {
            var m = mons[rng.Next(mons.Count)];
            var d = new Drop(); d.X = R(m[0], m[2]); d.VY = R(900, 1300);
            d.Y = anywhere ? R(m[1], m[3]) : m[1] - R(0, 120);
            // rain falls in front of window faces and lands on the first exposed ledge (a window's top edge) below it
            d.StopY = m[3]; d.Ledge = true;
            for (int i = 0; i < occluders.Count; i++)
            {
                var r = occluders[i];
                if (d.X < r[0] || d.X >= r[2] || r[1] <= d.Y + 2 || r[1] >= d.StopY || r[1] <= m[1] + 2) continue;
                bool covered = false;
                for (int j = 0; j < i; j++) { var q = occluders[j]; if (d.X >= q[0] && d.X < q[2] && r[1] - 1 >= q[1] && r[1] - 1 < q[3]) { covered = true; break; } }
                if (!covered) d.StopY = r[1];
            }
            return d;
        }

        // real local clock (shiftable for testing): light 0 at night, 1 by day, ramps at dawn and dusk
        static double hourOffset;
        static double Hour { get { var n = DateTime.Now; return (((n.Hour + n.Minute / 60.0 + hourOffset) % 24) + 24) % 24; } }
        static double Light { get { double h = Hour; if (h < 5.5 || h > 20.5) return 0; if (h < 7.5) return (h - 5.5) / 2; if (h > 18.5) return (20.5 - h) / 2; return 1; } }
        static double Dew { get { double h = Hour; return h > 4.5 && h < 8.5 && rain < 0.1 ? 0.6 : 0; } }
        static Dictionary<string, object> WeatherMsg()
        {
            return new Dictionary<string, object> { { "rain", Math.Round(rain, 3) }, { "wind", Math.Round(wind, 1) },
                { "hour", Math.Round(Hour, 2) }, { "light", Math.Round(Light, 2) }, { "dew", Dew } };
        }

        static uint cRain = Canvas.Col(22, 200, 212, 235), cSplash = Canvas.Col(140, 210, 222, 240);
        static void DrawWeather()
        {
            if (drops.Count == 0 && splashes.Count == 0) return;
            cv.Halo = false;
            foreach (var d in drops)
            {
                double len = 7 + d.VY * 0.006;
                V2 a = new V2((float)d.X, (float)d.Y), b = new V2((float)(d.X - wind * 0.012), (float)(d.Y - len));
                cv.Line(a, b, cRain, 0);
            }
            foreach (var s in splashes)
            {
                float k = (float)(s.T / 0.18); float w = 2 + 5 * k; V2 p = new V2((float)s.X, (float)s.Y - 1);
                cv.Line(p, p + new V2(-w, -3 + 2 * k), cSplash, 0); cv.Line(p, p + new V2(w, -3 + 2 * k), cSplash, 0);
            }
        }
    }
}
