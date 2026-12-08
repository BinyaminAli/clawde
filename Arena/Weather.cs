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
        static double rain, rainTarget, wind, weatherT = 420, windTarget, windT = 30, gust, spell, spellT = 600;
        static List<Drop> drops = new List<Drop>();
        static List<Splash> splashes = new List<Splash>();

        static void Weather(double dt)
        {
            weatherT -= dt;
            if (weatherT <= 0)
            {
                if (rainTarget > 0) { rainTarget = 0; weatherT = R(Rules.RainGapMin, Rules.RainGapMax); Log("rain easing off"); }
                else { rainTarget = R(0.35, 1); windTarget = R(-70, 70); weatherT = R(Rules.RainLenMin, Rules.RainLenMax); Log("rain begins (" + Math.Round(rainTarget, 2) + ")"); }
            }
            // the wind has moods of its own: mostly still, sometimes a breeze, now and then a blustery spell
            windT -= dt;
            if (windT <= 0)
            {
                windT = R(120, 480); double r = rng.NextDouble();
                windTarget = r < 0.55 ? R(-10, 10) : r < 0.85 ? R(-40, 40) : (rng.Next(2) == 0 ? -1 : 1) * R(60, 95);
                if (rain > 0.1) windTarget += Math.Sign(windTarget) * 20;
            }
            wind += (windTarget - wind) * Math.Min(1, dt * 0.08);
            gust = Math.Abs(windTarget) > 50 ? Math.Sin(T * 0.7) * Math.Sin(T * 2.3) * 25 : 0;
            // warm spells and cold snaps lasting an hour or so
            spellT -= dt;
            if (spellT <= 0) { spellT = R(1800, 4200); double r = rng.NextDouble(); spell = r < 0.2 ? -R(0.2, 0.35) : r < 0.4 ? R(0.12, 0.25) : 0; if (spell != 0) Log(spell < 0 ? "a cold snap" : "a warm spell"); }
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
        static double Dew { get { double h = Hour; return h > 4.5 && h < 8.5 && rain < 0.1 && Math.Abs(wind) < 45 ? 0.6 : 0; } }
        // 0 = cold, 1 = hot: coolest before dawn, warmest mid-afternoon, rain chills it
        public static double Temp { get { return Math.Max(0, Math.Min(1, 0.5 + 0.35 * Math.Cos((Hour - 15) / 24 * 2 * Math.PI) - 0.25 * rain + spell + Season)); } }
        // the time of year, from the real date: up to 0.08 warmer at midsummer and colder at midwinter
        public static double Season { get { return 0.08 * Math.Cos((DateTime.Now.DayOfYear - 196) / 365.0 * 2 * Math.PI); } }
        public static string SeasonName { get { int m = DateTime.Now.Month; return m == 12 || m <= 2 ? "winter" : m <= 5 ? "spring" : m <= 8 ? "summer" : "autumn"; } }
        public static void SetWeather(Dictionary<string, object> m)
        {
            if (m.ContainsKey("spell")) { spell = J.D(m, "spell", 0); spellT = 3600; Log("weather test: spell " + spell); }
            if (m.ContainsKey("hour")) { hourOffset += J.D(m, "hour", 12) - Hour; Log("weather test: clock now " + Math.Round(Hour, 1) + "h"); }
            if (m.ContainsKey("wind")) { wind = windTarget = J.D(m, "wind", 0); windT = 600; Log("weather test: wind " + wind); }
        }
        static Dictionary<string, object> WeatherMsg()
        {
            return new Dictionary<string, object> { { "rain", Math.Round(rain, 3) }, { "wind", Math.Round(wind + gust, 1) },
                { "hour", Math.Round(Hour, 2) }, { "light", Math.Round(Light, 2) }, { "dew", Dew }, { "temp", Math.Round(Temp, 2) }, { "season", SeasonName } };
        }

        static uint cRain = Canvas.Col(22, 200, 212, 235), cSplash = Canvas.Col(140, 210, 222, 240);
        static void DrawWeather()
        {
            if (drops.Count == 0 && splashes.Count == 0) return;
            cv.Halo = false;
            foreach (var d in drops)
            {
                double len = 7 + d.VY * 0.006;
                V2 a = new V2((float)d.X, (float)d.Y), b = new V2((float)(d.X - (wind + gust) * 0.012), (float)(d.Y - len));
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
