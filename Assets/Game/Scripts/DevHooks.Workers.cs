#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using UnityEngine;

namespace RTS
{
    public partial class DevHooks
    {
        /// <summary>
        /// Worker automation end to end: stopped workers go back to mining after the grace period, spread over the
        /// crystals, send a share to flux once a barracks stands, and a worker on Hold is left alone.
        /// </summary>
        IEnumerator WorkerTest()
        {
            var gm = GameManager.I;
            int fails = 0;
            void Expect(bool ok, string what) { if (!ok) { fails++; Debug.LogWarning("RTS worker test: FAILED " + what); } }
            gm.autoWorkers = true;
            gm.scenario = ScenarioId.Skirmish;
            gm.StartGame();
            yield return null;
            var w = World.I;
            var me = w.local;
            Expect(gm.workers != null, "automation is on");
            // a finished barracks makes flux wanted
            var f = me.faction;
            var hq = w.MainBase(me);
            w.SpawnBuilding(f.Building(f.barracks), me, w.grid.NearestFree(hq.cell + new Vector2Int(7, 0), 10), true);
            var workers = w.units.FindAll(u => u.owner == me && u.IsWorker);
            Expect(workers.Count >= 4, "the skirmish starts with workers (" + workers.Count + ")");
            foreach (var u in workers) u.Stop();
            var holder = workers[0];
            holder.HoldPosition();
            Time.timeScale = 4f;
            yield return new WaitForSecondsRealtime(WorkerPlan.IdleGrace / 4f + 1.5f);
            int mining = 0, flux = 0;
            var used = new System.Collections.Generic.HashSet<ResourceNode>();
            foreach (var u in workers)
            {
                if (u == holder || u == null || !u.alive) continue;
                if (u.order == OrderType.Gather || u.order == OrderType.ReturnCargo) { mining++; used.Add(u.gatherNode); if (u.gatherNode.type == ResourceType.Flux) flux++; }
            }
            Expect(mining == workers.Count - 1, "every stopped worker went back to work (" + mining + " of " + (workers.Count - 1) + ")");
            Expect(flux >= 1 && flux * WorkerPlan.FluxShare <= workers.Count, "a share mines flux (" + flux + ")");
            Expect(used.Count >= Mathf.Min(3, mining), "spread over several nodes (" + used.Count + ")");
            Expect(holder.order == OrderType.Hold, "a worker on Hold stays put");
            // a new worker from the main base (no rally point) goes straight to work
            me.ore += 500; w.RecountSupply();
            Expect(hq.Enqueue(f.WorkerDef, out var why), "train a worker: " + why);
            yield return new WaitForSecondsRealtime(f.WorkerDef.buildTime / 4f + 1.5f);
            var fresh = w.units.FindAll(u => u.owner == me && u.IsWorker && !workers.Contains(u));
            Expect(fresh.Count == 1 && (fresh[0].order == OrderType.Gather || fresh[0].order == OrderType.ReturnCargo), "a new worker goes to mine");
            Time.timeScale = 1f;
            Debug.Log("RTS worker test: " + (fails == 0 ? "PASS" : "FAIL (" + fails + ")") + " (mining " + mining + ", flux " + flux + ", nodes " + used.Count + ")");
            Application.Quit();
        }
    }
}
#endif
