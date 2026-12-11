#if DEBUG
using System.Collections;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// The ability test's check of the faction signatures in a running match (story step 3c): a Drift structure casts
    /// off, drifts and moors elsewhere; a Compact unit crosses between two Gate Anchors. Phasing is checked with the
    /// other abilities.
    /// </summary>
    public partial class DevHooks
    {
        /// <summary>Open ground for a size x size structure near a point (with a cell of room round it), or null.</summary>
        static Vector2Int? FreeSite(int size, Vector3 near)
        {
            var w = World.I;
            var c0 = w.grid.WorldToCell(near);
            for (int r = 0; r < 14; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Mathf.Abs(dx) != r && Mathf.Abs(dy) != r) continue;
                        var c = new Vector2Int(c0.x + dx, c0.y + dy);
                        if (c.x < 2 || c.y < 2 || c.x + size > w.width - 2 || c.y + size > w.height - 2) continue;
                        if (w.grid.IsRectFree(c.x - 1, c.y - 1, size + 2, size + 2)) return c;
                    }
            return null;
        }

        IEnumerator TestSignature(Player p, Vector3 c)
        {
            var f = p.faction;
            var w = World.I;
            if (f.gate != null) yield return TestGateAnchors(p, c);
            foreach (var def in f.buildings.Values)
            {
                if (def.liftSpeed <= 0f || def.id != f.hq) continue;
                yield return TestMooring(def, p, c);
            }
            w.RefreshVisionNow();
        }

        IEnumerator TestMooring(BuildingDef def, Player p, Vector3 c)
        {
            var w = World.I;
            string tag = p.faction.name + " " + def.name + " (Moorings)";
            var from = FreeSite(def.size, c + new Vector3(-6f, 0f, 0f));
            Expect(from != null, tag + ": room to test");
            if (from == null) yield break;
            var b = w.SpawnBuilding(def, p, from.Value, true);
            b.SetVisible(true);
            testSpawns.Add(b);
            Expect(b.CastOff(out var why), tag + ": casts off (" + why + ")");
            Expect(b.Adrift && !w.grid.IsBlocked(from.Value), tag + ": adrift, its ground free");
            var to = FreeSite(def.size, c + new Vector3(6f, 0f, 3f));
            Expect(to != null && b.MoorAt(to.Value, out why), tag + ": moor order (" + why + ")");
            float limit = Time.time + 30f;
            while (b.alive && b.Adrift && Time.time < limit) yield return null;
            Expect(b.alive && !b.Adrift && to != null && b.cell == to.Value, tag + ": moored at the new site");
            Expect(to != null && w.grid.IsBlocked(to.Value), tag + ": the new ground is claimed");
            Expect(b.Settling && !b.Working, tag + ": settling first");
            yield return new WaitForSeconds(MooringTuning.SettleTime + 0.5f);
            Expect(b.Working, tag + ": works again");
            if (b.alive && !b.Adrift) w.grid.SetRect(b.cell.x, b.cell.y, def.size, def.size, 0);
        }

        IEnumerator TestGateAnchors(Player p, Vector3 c)
        {
            var w = World.I;
            var f = p.faction;
            var def = f.Building(f.gate);
            string tag = f.name + " " + def.name;
            var sa = FreeSite(def.size, c + new Vector3(-12f, 0f, 0f));
            var sb = sa == null ? null : FreeSite(def.size, c + new Vector3(12f, 0f, 6f));
            Expect(sa != null && sb != null, tag + ": room to test");
            if (sa == null || sb == null) yield break;
            var a = w.SpawnBuilding(def, p, sa.Value, true);
            var b = w.SpawnBuilding(def, p, sb.Value, true);
            a.SetVisible(true); b.SetVisible(true);
            testSpawns.Add(a); testSpawns.Add(b);
            Expect(a.GatePartner == b && b.GatePartner == a, tag + ": the two link");
            var u = TestUnit(f.Unit(f.Building(f.barracks).trains[0]), p, a.Center + new Vector3(0f, 0f, -4f));
            u.Transit(a);
            bool went = false, reachable = false;
            float limit = Time.time + 20f;
            while (u.alive && Time.time < limit && !(went && !u.InGate))
            {
                if (u.InGate) { went = true; if (u.Targetable) reachable = true; }
                yield return null;
            }
            Expect(went, tag + ": the unit stepped in");
            Expect(!reachable, tag + ": out of reach on the way");
            Expect(u.alive && b.EdgeDistance(u.Pos) < 3f, tag + ": came out at the other anchor (" + (u.alive ? b.EdgeDistance(u.Pos).ToString("0.0") : "dead") + ")");
            foreach (var x in new[] { a, b }) if (x.alive) w.grid.SetRect(x.cell.x, x.cell.y, def.size, def.size, 0);
        }
    }
}
#endif
