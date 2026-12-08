// Hub-owned wildlife beyond prey: predators that hunt the spiders. Neutral: they treat every spider alike.
using System;
using System.Collections.Generic;
using SpiderShared;

namespace SpiderArena
{
    class HWasp
    {
        public int Id; public double X, Y, VX, VY, GX, GY, GoalT, Age, Health = Rules.WaspHealth, StingCd, LostT, Fall;
        public string State = "patrol"; public int Target = -1, Stings; public double TX, TY;
    }

    static partial class Hub
    {
        static List<HWasp> wasps = new List<HWasp>();
        static double waspTimer = 120; static int nextCreature = 1; static bool waspForced;

        // Wasps hunt by motion. A spider that keeps still is only noticed at close range.
        static bool WaspSees(HWasp w, Client c)
        {
            if (c.State == null || c.Ko || !Fresh(c)) return false;
            double d = Dist(w.X, w.Y, c.X, c.Y);
            if (d < Rules.WaspNear) return true;
            return d < Rules.WaspSight && c.Speed > Rules.StillSpeed;
        }

        static void Fauna(double dt)
        {
            if (mons.Count == 0) return;
            waspTimer -= dt;
            // spider wasps hunt on warm, dry days; a summoned one comes whatever the weather
            if (waspTimer <= 0 && !waspForced && (Light < 0.6 || rain > 0.1 || Temp < 0.45)) waspTimer = R(60, 180);
            if (waspTimer <= 0 && (Rules.Wasps || waspForced) && clients.Count > 0 && wasps.Count == 0)
            {
                waspTimer = R(Rules.WaspIntervalMin, Rules.WaspIntervalMax);
                waspForced = false;
                var m = mons[rng.Next(mons.Count)];
                var w = new HWasp(); w.Id = nextCreature++;
                bool left = rng.Next(2) == 0;
                w.X = left ? m[0] + 2 : m[2] - 2; w.Y = R(m[1] + 60, (m[1] + m[3]) / 2);
                w.VX = left ? 120 : -120;
                wasps.Add(w); Log("wasp " + w.Id + " arrives");
            }
            for (int i = wasps.Count - 1; i >= 0; i--)
            {
                var w = wasps[i]; w.Age += dt; w.StingCd -= dt; w.GoalT -= dt;
                if ((int)(w.Age / 5) != (int)((w.Age - dt) / 5)) Log("wasp " + w.Id + " " + w.State + " at " + (int)w.X + "," + (int)w.Y + " v " + (int)w.VX + "," + (int)w.VY);
                if (w.State == "dead")
                {
                    w.VY += 900 * dt; w.Y += w.VY * dt; w.Fall += dt;
                    if (w.Fall > 4 || !InMonLoose(w.X, w.Y, 50)) wasps.RemoveAt(i);
                    continue;
                }
                if (w.Age > Rules.WaspLife && w.State != "leave") { w.State = "leave"; w.Target = -1; }
                var tgt = w.Target >= 0 ? ById(w.Target) : null;
                double speed = Rules.WaspSpeed;
                if (w.State == "patrol")
                {
                    if (w.GoalT <= 0 || Dist(w.X, w.Y, w.GX, w.GY) < 25)
                    {
                        w.GoalT = R(1.5, 4); var m = mons[rng.Next(mons.Count)];
                        w.GX = R(m[0] + 40, m[2] - 40); w.GY = R(m[1] + 40, m[3] - 120);
                    }
                    Client best = null; double bd = 1e9;
                    foreach (var c in clients) if (c.Hello && WaspSees(w, c)) { double d = Dist(w.X, w.Y, c.X, c.Y); if (d < bd) { bd = d; best = c; } }
                    if (best != null) { w.State = "hunt"; w.Target = best.Id; w.LostT = 0; Log("wasp " + w.Id + " hunts " + best.Name); }
                }
                else if (w.State == "hunt")
                {
                    speed = Rules.WaspHuntSpeed;
                    if (tgt == null || tgt.Ko) { w.State = "patrol"; w.Target = -1; }
                    else
                    {
                        if (WaspSees(w, tgt)) { w.LostT = 0; w.TX = tgt.X; w.TY = tgt.Y; } else w.LostT += dt;
                        if (w.LostT > 2.5) { w.State = "patrol"; w.Target = -1; w.GoalT = 0; Log("wasp " + w.Id + " lost " + tgt.Name); }
                        else
                        {
                            w.GX = w.TX; w.GY = w.TY;
                            if (w.StingCd > 0) { w.GX = w.TX + (w.X - w.TX) * 4; w.GY = w.TY - 60; speed = Rules.WaspSpeed; }   // circle out after a sting
                            else if (w.LostT == 0 && Dist(w.X, w.Y, tgt.X, tgt.Y) < 16) Sting(w, tgt);
                        }
                    }
                }
                else if (w.State == "leave")
                {
                    speed = Rules.WaspSpeed * 1.4;
                    if (w.GoalT <= 0)
                    {
                        w.GoalT = 99; double vl = 1e9, vr = -1e9; foreach (var r in mons) { vl = Math.Min(vl, r[0]); vr = Math.Max(vr, r[2]); }
                        w.GX = w.X - vl < vr - w.X ? vl - 300 : vr + 300; w.GY = w.Y - 80;
                    }
                    if (!InMonLoose(w.X, w.Y, 40)) { wasps.RemoveAt(i); Log("wasp " + w.Id + " left"); continue; }
                }
                // flight: steer with a buzzing jitter
                double dx = w.GX - w.X, dy = w.GY - w.Y, dl = Math.Max(1e-6, Math.Sqrt(dx * dx + dy * dy));
                double k = Math.Min(1, dt * 3);
                w.VX += (dx / dl * speed - w.VX) * k + R(-1, 1) * 700 * dt;
                w.VY += (dy / dl * speed - w.VY) * k + R(-1, 1) * 700 * dt;
                double px = w.X, py = w.Y;
                w.X += w.VX * dt; w.Y += w.VY * dt;
                if (w.State != "leave" && !InMon(w.X, w.Y)) { w.X = px; w.Y = py; w.VX *= -0.5; w.VY *= -0.5; w.GoalT = 0; }
                TearWebs(w, px, py);
            }
        }

        static bool InMonLoose(double x, double y, double m) { foreach (var r in mons) if (x >= r[0] - m && x < r[2] + m && y >= r[1] - m && y < r[3] + m) return true; return false; }
        static double[] NearestMon(double x, double y) { foreach (var r in mons) if (x >= r[0] && x < r[2] && y >= r[1] && y < r[3]) return r; return mons[0]; }

        static void Sting(HWasp w, Client c)
        {
            w.StingCd = Rules.WaspStingCooldown;
            // a spider standing its ground and facing the attacker meets it with raised forelegs and fangs
            double tx = w.X - c.X, ty = w.Y - c.Y, tl = Math.Max(1e-6, Math.Sqrt(tx * tx + ty * ty));
            bool facing = (c.FX * tx + c.FY * ty) / tl > 0;
            if (facing && c.Speed < Rules.StillSpeed * 2 && c.Stamina > 15 && rng.NextDouble() < Rules.WaspFendChance)
            {
                c.Stamina -= 8;
                w.Health -= Rules.BaseDamage * 0.7; w.VX = tx / tl * 260; w.VY = ty / tl * 260;
                string outcome = "fended";
                if (w.Health <= 0) { w.State = "dead"; w.VY = -40; outcome = "killed"; }
                else if (w.Health < Rules.WaspHealth * 0.5) { w.State = "leave"; w.Target = -1; w.GoalT = 0; outcome = "driven off"; }
                Send(c, new Dictionary<string, object> { { "type", "creature_hit" }, { "creature", w.Id }, { "amount", Math.Round(Rules.BaseDamage * 0.7, 1) }, { "outcome", outcome }, { "fended", true } });
                Log("wasp " + w.Id + " sting fended off by " + c.Name + ": " + outcome);
                return;
            }
            w.Stings++;
            c.Health -= Rules.WaspDamage; c.Stamina = Math.Max(0, c.Stamina - Rules.WaspStaminaDrain);
            bool ko = false; if (c.Health <= 0) { c.Health = 0; c.KoUntil = T + Rules.KoTime; ko = true; }
            double nx = c.X - w.X, ny = c.Y - w.Y, nl = Math.Max(1e-6, Math.Sqrt(nx * nx + ny * ny));
            var msg = new Dictionary<string, object> { { "type", "damage" }, { "to", c.Id }, { "from", -1 }, { "creature", w.Id }, { "kind", "wasp" },
                { "amount", Rules.WaspDamage }, { "impulse", J.V(nx / nl * 140, ny / nl * 140) }, { "pos", J.V(c.X, c.Y) }, { "ko", ko }, { "t", T } };
            foreach (var o in clients)
            {
                if (!o.Hello || (o != c && Sense(o, c) == null)) continue;
                var d = new Dictionary<string, object>(msg); if (o == c) d["health"] = Math.Round(c.Health, 1); Send(o, d);
            }
            Log("wasp " + w.Id + " stings " + c.Name + (ko ? " KO" : ""));
            if (w.Stings >= 3 || ko) { w.State = "leave"; w.Target = -1; w.GoalT = 0; }
        }

        static void AttackCreature(Client c, Dictionary<string, object> m)
        {
            int id = J.I(m, "creature", -1); double power = Math.Max(0, Math.Min(1, J.D(m, "power", 1)));
            HWasp w = null; foreach (var x in wasps) if (x.Id == id && x.State != "dead") w = x;
            if (w == null) { Reject(c, "attack", "no creature"); return; }
            if (c.Ko || !Fresh(c)) { Reject(c, "attack", "not able"); return; }
            if (T - c.LastAttack < Rules.AttackCooldown || c.Stamina < Rules.AttackStamina * power) { Reject(c, "attack", "cooldown"); return; }
            if (Dist(c.X, c.Y, w.X, w.Y) > Rules.AttackReach * 1.15) { Reject(c, "attack", "out of reach"); return; }
            double dmg = Rules.BaseDamage * power * (0.6 + 0.4 * c.Stamina / Rules.MaxStamina);
            c.Stamina -= Rules.AttackStamina * power; c.LastAttack = T;
            w.Health -= dmg; w.VX += (w.X - c.X) * 4; w.VY += (w.Y - c.Y) * 4;
            string outcome = "hit";
            if (w.Health <= 0) { w.State = "dead"; w.VY = -40; outcome = "killed"; }
            else if (w.Health < Rules.WaspHealth * 0.5) { w.State = "leave"; w.Target = -1; w.GoalT = 0; outcome = "driven off"; }
            Send(c, new Dictionary<string, object> { { "type", "creature_hit" }, { "creature", w.Id }, { "amount", Math.Round(dmg, 1) }, { "outcome", outcome } });
            Log(c.Name + " bites wasp " + w.Id + ": " + outcome);
        }

        // A wasp blundering through silk tears the strands it crosses.
        static void TearWebs(HWasp w, double px, double py)
        {
            int torn = 0;
            foreach (var owner in clients)
            {
                foreach (var web in owner.Webs.Values)
                {
                    List<int> cut = null;
                    foreach (var kv in web.Springs)
                    {
                        if (kv.Value[2] == 3) continue;
                        var a = web.Nodes[kv.Value[0]]; var b = web.Nodes[kv.Value[1]]; double u;
                        if (!SegInt(px, py, w.X, w.Y, a[0], a[1], b[0], b[1], out u)) continue;
                        if (cut == null) cut = new List<int>(); cut.Add(kv.Key);
                    }
                    if (cut == null) continue;
                    foreach (int sid in cut)
                    {
                        if (torn++ > 3) return;
                        var s = web.Springs[sid]; var a = web.Nodes[s[0]]; var b = web.Nodes[s[1]];
                        web.Springs.Remove(sid); web.Version++;
                        foreach (var f in flies) if (f.WebOwner == owner.Id && f.Web == web.Id && f.Spring == sid) FreeFly(f);
                        double mx = (a[0] + b[0]) / 2, my = (a[1] + b[1]) / 2;
                        var msg = new Dictionary<string, object> { { "type", "web_damage" }, { "owner", owner.Id }, { "web", web.Id }, { "spring", sid }, { "pos", J.V(mx, my) }, { "creature", w.Id }, { "t", T } };
                        foreach (var o in clients) if (o == owner || (o.Hello && o.KnownWebs.ContainsKey(Key(owner.Id, web.Id)) && SeesPoint(o, mx, my, Rules.SightRange))) Send(o, msg);
                    }
                }
            }
        }

        // What each spider can sense of the wildlife: sight (same rules as for spiders) or wingbeat vibration nearby.
        static List<object> CreaturesFor(Client o)
        {
            var l = new List<object>();
            foreach (var w in wasps)
            {
                string sense = null;
                double sp = Math.Sqrt(w.VX * w.VX + w.VY * w.VY);
                if (o.State != null && !o.Ko && w.State != "dead" && Dist(o.X, o.Y, w.X, w.Y) <= Rules.HearRange) sense = "hearing";
                if (Sees(o, w.X, w.Y, sp, Rules.SightRange)) sense = "sight";
                if (sense == null) continue;
                l.Add(new Dictionary<string, object> { { "id", w.Id }, { "kind", "wasp" }, { "pos", J.V(w.X, w.Y) }, { "vel", J.V(w.VX, w.VY) },
                    { "state", w.State == "hunt" ? "hunting" : w.State }, { "sense", sense } });
            }
            return l;
        }

        // ---------------- drawing (original design: a spider-hunting wasp - slim, blue-black, with smoky orange wings and long legs)
        static uint cWaspY = Canvas.Col(255, 34, 36, 58), cWaspK = Canvas.Col(255, 16, 16, 24), cWaspBand = Canvas.Col(255, 200, 96, 30), cWaspWing = Canvas.Col(150, 225, 120, 35), cWaspHalo = Canvas.Col(110, 20, 12, 0);
        static void DrawFauna()
        {
            for (int pass = 0; pass < 2; pass++) { cv.Halo = pass == 0; DrawFaunaPass(); }
        }
        static void DrawFaunaPass()
        {
            foreach (var w in wasps)
            {
                V2 p = new V2((float)w.X, (float)w.Y);
                V2 dir = new V2((float)w.VX, (float)w.VY).Norm(); if (dir.Len2 < 0.5f) dir = new V2(1, 0);
                if (w.State == "dead") dir = new V2(0, 1);
                if (Math.Abs(dir.Y) > 0.85f && w.State != "dead") dir = new V2(dir.X >= 0 ? 0.5f : -0.5f, Math.Sign(dir.Y) * 0.85f).Norm();
                V2 up = dir.Right(); if (up.Y > 0) up = -up;
                float s = 1.35f; uint halo = cv.Halo ? cWaspHalo : 0;
                V2 head = p + dir * (7 * s), thor = p + dir * (2 * s), abd = p - dir * (8 * s);
                cv.Ellipse(head, dir, up, 2.2f * s, 2f * s, 8, cWaspK, halo);
                cv.Ellipse(thor, dir, up, 3.2f * s, 2.6f * s, 10, cWaspK, halo);
                cv.Line(thor - dir * (3 * s), abd + dir * (4.5f * s), cWaspK, halo);        // petiole
                cv.Ellipse(abd, dir, up, 5.5f * s, 3.2f * s, 14, cWaspY, halo);
                if (!cv.Halo)
                {
                    { V2 c = abd + dir * (2.4f * s); cv.Line(c + up * (2.6f * s), c - up * (2.6f * s), cWaspBand, 0); }      // one orange band
                    cv.Line(abd - dir * (5.5f * s), abd - dir * (7.5f * s), cWaspK, 0);      // sting
                    cv.Line(head + dir * (2 * s), head + dir * (5 * s) + up * (3.5f * s), cWaspK, 0);   // antennae
                    cv.Line(head + dir * (2 * s), head + dir * (5.5f * s) + up * (1.5f * s), cWaspK, 0);
                    for (int k = 0; k < 3; k++) { V2 hip = thor + dir * ((1 - k) * 1.5f * s); V2 kn = hip - up * (5 * s) - dir * ((k - 1) * 2.5f * s); cv.Line(hip, kn, cWaspK, 0); cv.Line(kn, kn - up * (5 * s) - dir * ((k - 0.5f) * 4 * s), cWaspK, 0); }   // long, dangling legs
                    if (w.State != "dead")
                    {
                        float wa = (Tick & 1) == 0 ? 0.35f : 1.1f;
                        cv.Line(thor, thor + (-dir).Rot(wa) * (10 * s) + up * (2 * s), cWaspWing, 0);
                        cv.Line(thor, thor + (-dir).Rot(-wa) * (9 * s) + up * (2 * s), cWaspWing, 0);
                    }
                }
            }
        }
    }
}
