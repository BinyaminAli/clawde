// Shared between DeskSpider and ArenaHub: the physical / biological rule set and JSON helpers.
// The hub sends its rule values in "welcome"; every client must use those values (see PROTOCOL.md).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
#if !MAC
using System.Web.Script.Serialization;
#endif

namespace SpiderShared
{
    public static class Rules
    {
        public const int Proto = 1;
        // the hub's port: CLAWDE_PORT gives a test run a hub (and world) of its own, apart from the spiders already on the desk
        public static readonly int Port = PortFromEnv();
        static int PortFromEnv() { int p; var e = Environment.GetEnvironmentVariable("CLAWDE_PORT"); return e != null && int.TryParse(e, out p) && p > 1024 && p < 65536 ? p : 47800; }
        // physics
        public static double Gravity = 1500;          // px/s^2, spider bodies
        public static double SilkGravity = 120;       // px/s^2, silk nodes
        public static double WalkSpeed = 120;         // px/s at scale 1, nominal (spiders scurry: real ones cover several body lengths a second)
        public static double RushSpeed = 160;         // px/s, maximum sustained speed
        public static double MaxSpeed = 2600;         // px/s, anything faster is a teleport
        public static double BodyRadius = 11;         // collision radius used for spider/spider contact (scale independent)
        public static double StrainFrame = 2.1, StrainRadial = 2.2, StrainSpiral = 2.6, StrainDrag = 2.0;
        // combat
        public static double AttackReach = 46;        // max body-centre distance for a bite
        public static double AttackCooldown = 0.8;
        public static double AttackStamina = 12;
        public static double BaseDamage = 14;
        public static double Knockback = 180;         // px/s impulse at power 1
        // perception (enforced by the hub: a client only ever receives what its spider can sense)
        public static double SightRange = 300;        // px, moving target inside the forward cone
        public static double SightHalfAngle = 75;     // degrees either side of the facing direction
        public static double SightRearFactor = 0.35;  // range multiplier outside the cone
        public static double StillFactor = 0.6;       // range multiplier for a target moving slower than StillSpeed
        public static double StillSpeed = 12;
        public static double FeelRange = 55;          // air-current / touch sense, all round, ignores occlusion
        public static double FlySightRange = 200;     // flies are small
        public static double WebSightRange = 340;     // silk structures (any node) are easier to spot
        // predators (hub-owned)
        public static double WaspIntervalMin = 1200, WaspIntervalMax = 2700;  // s between spider-wasp visits (rare)
        public static double WaspLife = 80;           // s a wasp stays before leaving
        public static double WaspSpeed = 150, WaspHuntSpeed = 245;
        public static double WaspSight = 280;         // wasps hunt by motion: a still spider is only seen inside WaspNear
        public static bool Wasps = false;             // spider-wasp visits: off (they wrecked webs the user cared about)
        public static double WaspNear = 45;
        public static double WaspFendChance = 0.55;   // a braced spider facing the wasp fends off the sting and bites back
        public static double WaspDamage = 18, WaspStaminaDrain = 35, WaspHealth = 30, WaspStingCooldown = 2.5;
        public static double HearRange = 170;         // spiders feel wingbeats this close, no line of sight needed
        // weather (hub-owned)
        public static double RainGapMin = 360, RainGapMax = 900, RainLenMin = 70, RainLenMax = 200;
        public static double RainSilkWeight = 1.2;    // silk gravity multiplier added at full rain (wet silk sags)
        public static double CutReach = 30;           // max distance from body centre to a strand to cut it
        public static double CutCooldown = 0.35;
        public static double CutStamina = 3;
        public static double ClaimReach = 40;         // max distance to a fly to claim it
        // biology
        public static double MaxHealth = 100, MaxStamina = 100, MaxEnergy = 100;
        public static double StaminaRegen = 9;        // per second
        public static double RushDrain = 14;          // stamina per second while moving faster than 1.4x WalkSpeed
        public static double EnergyDecay = 0.11;      // per second
        public static double SilkEnergyPerPx = 0.004; // energy per pixel of new silk
        public static double FlyEnergy = 12;
        public static double SilkRecycle = 0.6;       // fraction of a strand's silk cost recovered when its owner eats it
        public static double EatTime = 3;             // seconds between claim and eat
        public static double HealthRegen = 0.4;       // per second while energy > 25
        public static double StarveDamage = 0.05;      // health per second at zero energy
        public static double KoTime = 20;             // seconds incapacitated at zero health
        public static double KoRecoverHealth = 35;
        // prey
        public static double FlySpawnMin = 6, FlySpawnMax = 16;
        public static double MaxFlies = 10;
        public static double FlyShyRadius = 150;      // flies veer away from the mouse pointer inside this distance
        public static double FlyEscapeTime = 30;

        static string Key(string n) { return char.ToLowerInvariant(n[0]) + n.Substring(1); }

        public static Dictionary<string, object> ToDict()
        {
            var d = new Dictionary<string, object>();
            foreach (var f in typeof(Rules).GetFields(BindingFlags.Public | BindingFlags.Static))
                if (f.FieldType == typeof(double)) d[Key(f.Name)] = f.GetValue(null);
            return d;
        }
        public static void Apply(Dictionary<string, object> d)
        {
            if (d == null) return;
            foreach (var f in typeof(Rules).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                object v;
                if (f.FieldType == typeof(double) && d.TryGetValue(Key(f.Name), out v) && v != null)
                    try { f.SetValue(null, Convert.ToDouble(v)); } catch { }
            }
        }
    }

    // Where logs, memory and per-machine state live: beside the exe on Windows, Application Support on macOS
    public static class Plat
    {
        static string dir;
        public static string Profile;                  // a named, separate save (e.g. a from-scratch dev spider) in profiles\<name>
        public static string DataDir
        {
            get
            {
                if (dir != null) return dir;
#if MAC
                string d = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library/Application Support/Clawde");
                try { System.IO.Directory.CreateDirectory(d); } catch { }
                dir = d;
#else
                dir = AppDomain.CurrentDomain.BaseDirectory;
#endif
                if (!string.IsNullOrEmpty(Profile))
                {
                    dir = System.IO.Path.Combine(System.IO.Path.Combine(dir, "profiles"), Profile);
                    try { System.IO.Directory.CreateDirectory(dir); } catch { }
                }
                return dir;
            }
        }
    }

    public static class J
    {
#if MAC
        public static Dictionary<string, object> Parse(string s)
        {
            try { return MiniJson.Parse(s) as Dictionary<string, object>; } catch { return null; }
        }
        public static string Str(object o) { return MiniJson.Write(o); }
        public static T To<T>(string s) { throw new NotSupportedException("typed JSON is not used on macOS"); }
#else
        static JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 256 };
        public static Dictionary<string, object> Parse(string s)
        {
            try { return js.DeserializeObject(s) as Dictionary<string, object>; } catch { return null; }
        }
        public static string Str(object o) { return js.Serialize(o); }
        public static T To<T>(string s) { return js.Deserialize<T>(s); }
#endif
        public static object Get(Dictionary<string, object> m, string k) { object v; return m != null && m.TryGetValue(k, out v) ? v : null; }
        public static double D(Dictionary<string, object> m, string k, double def)
        {
            var v = Get(m, k); if (v == null) return def;
            try { return Convert.ToDouble(v); } catch { return def; }
        }
        public static int I(Dictionary<string, object> m, string k, int def) { return (int)Math.Round(D(m, k, def)); }
        public static string S(Dictionary<string, object> m, string k) { var v = Get(m, k); return v == null ? null : v.ToString(); }
        public static bool B(Dictionary<string, object> m, string k) { var v = Get(m, k); return v is bool && (bool)v; }
        public static object[] A(object o)
        {
            if (o is object[]) return (object[])o;
            var l = o as ArrayList; if (l != null) return l.ToArray();
            return null;
        }
        public static double Num(object o, double def) { try { return o == null ? def : Convert.ToDouble(o); } catch { return def; } }
        public static bool Vec(object o, out double x, out double y)
        {
            x = 0; y = 0; var a = A(o);
            if (a == null || a.Length < 2) return false;
            x = Num(a[0], 0); y = Num(a[1], 0); return true;
        }
        public static double R1(double v) { return Math.Round(v, 1); }
        public static double[] V(double x, double y) { return new double[] { Math.Round(x, 1), Math.Round(y, 1) }; }
    }
}
