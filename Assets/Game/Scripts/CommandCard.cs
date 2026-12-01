using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    public class CommandButton
    {
        public string label, sub, tooltip, disabledReason;
        public KeyCode key;
        public bool enabled = true;
        public bool active;
        public System.Action action;
        public UnitDef unit;          // for icons
        public BuildingDef building;  // for icons
        public string KeyLabel => key == KeyCode.None ? "" : key.ToString();
    }

    /// <summary>Works out which buttons the selection offers. Shared by the on-screen card and keyboard hotkeys.</summary>
    public static class CommandCard
    {
        public static string Cost(int ore, int flux) => flux > 0 ? ore + " ore  " + flux + " flux" : ore + " ore";

        static KeyCode Key(string s)
        {
            try { return (KeyCode)System.Enum.Parse(typeof(KeyCode), s); }
            catch { return KeyCode.None; }
        }

        public static List<CommandButton> Build()
        {
            var list = new List<CommandButton>();
            var w = World.I;
            var input = InputController.I;
            if (w == null || input == null || w.local == null) return list;
            var me = w.local;
            var units = InputController.OwnSelectedUnits();
            var buildings = InputController.OwnSelectedBuildings();

            if (units.Count > 0)
            {
                list.Add(new CommandButton { label = "Attack", sub = "attack-move", key = KeyCode.A, tooltip = "Move and fight anything on the way", active = input.mode == InputController.Mode.AttackTarget, action = input.BeginAttackTarget });
                list.Add(new CommandButton { label = "Stop", sub = "", key = KeyCode.S, tooltip = "Stop all orders", action = () => { foreach (var u in InputController.OwnSelectedUnits()) u.Stop(); } });
                list.Add(new CommandButton { label = "Hold", sub = "position", key = KeyCode.H, tooltip = "Stay here and fire at enemies in range", action = () => { foreach (var u in InputController.OwnSelectedUnits()) u.HoldPosition(); } });

                if (units.Exists(u => u.IsWorker))
                {
                    foreach (var id in me.faction.buildMenu)
                    {
                        var def = me.faction.Building(id);
                        var btn = new CommandButton { label = def.name, sub = Cost(def.ore, def.flux), key = Key(def.hotkey), tooltip = def.description, building = def };
                        if (!string.IsNullOrEmpty(def.requires) && !w.HasComplete(me, def.requires)) { btn.enabled = false; btn.disabledReason = "Requires " + me.faction.Building(def.requires).name; }
                        else if (me.ore < def.ore) { btn.enabled = false; btn.disabledReason = "Not enough ore"; }
                        else if (me.flux < def.flux) { btn.enabled = false; btn.disabledReason = "Not enough flux"; }
                        btn.active = input.mode == InputController.Mode.Placing && input.placingDef == def;
                        btn.action = () => input.BeginPlacement(def);
                        list.Add(btn);
                    }
                }
                return list;
            }

            if (buildings.Count > 0)
            {
                var first = buildings[0];
                if (!first.complete)
                {
                    list.Add(new CommandButton { label = "Cancel", sub = "refund 75%", key = KeyCode.C, tooltip = "Cancel construction", action = () => { foreach (var b in InputController.OwnSelectedBuildings()) b.CancelConstruction(); } });
                    return list;
                }
                foreach (var tid in first.def.trains)
                {
                    var udef = me.faction.Unit(tid);
                    var btn = new CommandButton { label = udef.name, sub = Cost(udef.ore, udef.flux), key = Key(udef.hotkey), tooltip = udef.description, unit = udef };
                    if (!first.CanTrain(udef, out var why)) { btn.enabled = false; btn.disabledReason = why; }
                    btn.action = () => TrainOne(udef);
                    list.Add(btn);
                }
                bool anyQueue = buildings.Exists(b => b.queue.Count > 0);
                if (anyQueue)
                    list.Add(new CommandButton { label = "Cancel", sub = "last in queue", key = KeyCode.C, tooltip = "Cancel the last unit in the queue", action = () => { var b = InputController.OwnSelectedBuildings().Find(x => x.queue.Count > 0); b?.CancelLast(); } });
            }
            return list;
        }

        /// <summary>Queues one unit at the least busy selected building that can make it.</summary>
        static void TrainOne(UnitDef udef)
        {
            Building best = null;
            foreach (var b in InputController.OwnSelectedBuildings())
            {
                if (!b.complete || !b.def.trains.Contains(udef.id)) continue;
                if (best == null || b.queue.Count < best.queue.Count) best = b;
            }
            if (best == null) return;
            if (!best.Enqueue(udef, out var reason))
            {
                HUD.Message(reason);
                // the "not enough" sting only for missing resources; a full queue or a supply block gets the plain error click
                if (reason != null && reason.StartsWith("Not enough")) Audio.Sting(Alert.NotEnough); else Audio.UI(Sfx.Error);
            }
        }

        public static void Press(CommandButton b)
        {
            if (b == null) return;
            if (!b.enabled)
            {
                if (!string.IsNullOrEmpty(b.disabledReason)) HUD.Message(b.disabledReason);
                if (b.disabledReason != null && b.disabledReason.StartsWith("Not enough")) Audio.Sting(Alert.NotEnough); else Audio.UI(Sfx.Error);
                return;
            }
            Audio.UI();
            b.action?.Invoke();
        }
    }
}
