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

        /// <summary>Structure slots on the worker card (it also holds Attack, Stop and the worker's ability).</summary>
        public const int BuildSlots = 5;

        /// <summary>
        /// The structures on one page of the worker card. A menu of up to BuildSlots fits whole (<paramref name="paged"/>
        /// false). A longer one is split into pages of BuildSlots - 1, the last slot turning the page; pages wrap round.
        /// </summary>
        public static List<string> BuildMenuPage(IReadOnlyList<string> menu, int page, out bool paged)
        {
            var list = new List<string>();
            paged = menu.Count > BuildSlots;
            if (!paged) { list.AddRange(menu); return list; }
            int per = BuildSlots - 1, pages = (menu.Count + per - 1) / per;
            int p = ((page % pages) + pages) % pages;
            for (int i = p * per; i < menu.Count && i < (p + 1) * per; i++) list.Add(menu[i]);
            return list;
        }

        /// <summary>The worker card's build menu page (More turns it).</summary>
        public static int BuildPage;
        public const string MorePagesHotkey = "B";

        public static KeyCode ParseKey(string s)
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
                list.Add(new CommandButton { label = "Stop", sub = "", key = KeyCode.S, tooltip = "Stop all orders", action = () => { var sel = InputController.OwnSelectedUnits(); GameManager.I?.CancelHeldFor(sel); foreach (var u in sel) { u.Stop(); if (u.IsWorker) u.parkedByPlayer = true; } } });
                // workers-only selections trade Hold for their ability so the build menu still fits on the card
                bool allWorkers = units.TrueForAll(u => u.IsWorker);
                if (!allWorkers)
                    list.Add(new CommandButton { label = "Hold", sub = "position", key = KeyCode.H, tooltip = "Stay here and fire at enemies in range", action = () => { var sel = InputController.OwnSelectedUnits(); GameManager.I?.CancelHeldFor(sel); foreach (var u in sel) { u.followsCommander = false; u.HoldPosition(); } } });

                // squad games: units the player sent elsewhere can rejoin the commander
                var cmd = GameManager.I != null && GameManager.I.commanders != null ? GameManager.I.commanders.For(me) : null;
                if (cmd != null && units.Exists(u => !u.IsWorker && !u.def.isCommander && !u.followsCommander))
                    list.Add(new CommandButton { label = "Follow", sub = "commander", key = ParseKey(CommanderRules.FollowHotkey), tooltip = "Rejoin " + cmd.def.name + "'s squad: keep close and fight what comes near", action = FollowCommander });

                // one button per ability in the selection; worker abilities only when just workers are selected
                var seen = new List<AbilityDef>();
                foreach (var u in units)
                {
                    var a = u.Ability;
                    if (a == null || seen.Contains(a) || (u.IsWorker && !allWorkers)) continue;
                    seen.Add(a);
                    list.Add(AbilityButton(a, units, input));
                }

                // Gate Anchors: send the selection through once a pair is linked (workers right-click an anchor instead:
                // their card is full)
                if (!allWorkers && LinkedAnchor(me) != null)   // own anchors, or an ally's
                    list.Add(new CommandButton { label = "Transit", sub = "Gate Anchor", key = ParseKey(GateTuning.TransitHotkey), tooltip = "Walk to the nearest Gate Anchor and come out at the other one " + GateTuning.TransitDelay + "s later. Each unit recharges the anchor for " + GateTuning.CooldownPerSupply + "s per supply.", action = TransitSelected });

                if (allWorkers)
                {
                    var page = BuildMenuPage(me.faction.buildMenu, BuildPage, out bool paged);
                    if (paged)
                        list.Add(new CommandButton { label = "More", sub = "structures", key = ParseKey(MorePagesHotkey), tooltip = "Show the other structures", action = () => BuildPage++ });
                    foreach (var id in page)
                    {
                        var def = me.faction.Building(id);
                        var btn = new CommandButton { label = def.name, sub = Cost(def.ore, def.flux), key = ParseKey(def.hotkey), tooltip = def.description, building = def };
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
                // Moorings: cast off where it stands, or (adrift) pick open ground to moor on
                if (first.CanLift)
                {
                    if (first.Adrift)
                        list.Add(new CommandButton { label = "Moor", sub = "pick ground", key = ParseKey(MooringTuning.MoorHotkey), tooltip = "Choose open ground to moor on. It settles for " + MooringTuning.SettleTime + "s before it works again. Right-click moves it.", active = input.mode == InputController.Mode.Placing && input.mooring == first, action = () => input.BeginMooring(first) });
                    else
                        list.Add(new CommandButton { label = "Cast Off", sub = first.Settling ? "settling" : "unmoor", key = ParseKey(MooringTuning.CastOffHotkey), tooltip = "Cast off and drift: no training, supply, cargo or fire until it moors again. Queues pause.", action = CastOffSelected });
                }
                foreach (var tid in first.def.trains)
                {
                    var udef = me.faction.Unit(tid);
                    var btn = new CommandButton { label = udef.name, sub = Cost(udef.ore, udef.flux), key = ParseKey(udef.hotkey), tooltip = udef.description, unit = udef };
                    if (!first.CanTrain(udef, out var why)) { btn.enabled = false; btn.disabledReason = why; }
                    btn.action = () => TrainOne(udef);
                    list.Add(btn);
                }
                if (first.IsResearchBuilding)
                {
                    foreach (var t in new[] { UpgradeType.Weapons, UpgradeType.Armor })
                        list.Add(ResearchButton(t, buildings, me));
                    if (buildings.Exists(b => b.Researching))
                        list.Add(new CommandButton { label = "Stop research", sub = "full refund", key = ParseKey(AbilityTuning.StopResearchHotkey), tooltip = "Cancel the research in progress", action = () => { var b = InputController.OwnSelectedBuildings().Find(x => x.Researching); b?.CancelResearch(); } });
                }
                // keystones (one of two per tier, a match): offered until one is chosen, shown while it is being dedicated
                var choices = first.KeystoneChoices;
                if (choices.Length > 0 && Keystones.ChosenAt(me, choices[0].tier) == null)
                {
                    var dedicating = buildings.Find(b => b.keystone != null && b.def.id == first.def.id);
                    if (dedicating != null)
                        list.Add(new CommandButton { label = dedicating.keystone.name, sub = Mathf.FloorToInt(100f * dedicating.keystoneTimer / dedicating.keystone.time) + "%", tooltip = dedicating.keystone.description, enabled = false, disabledReason = "Being dedicated" });
                    else
                        foreach (var k in choices)
                        {
                            var kk = k;
                            var btn = new CommandButton { label = k.name, sub = "keystone " + Cost(k.ore, k.flux), key = ParseKey(k.hotkey), tooltip = k.description + " Choosing it closes the other tier " + k.tier + " keystone this match." };
                            if (!first.Working) { btn.enabled = false; btn.disabledReason = first.complete ? "Not while adrift or settling" : "Still under construction"; }
                            else if (!Keystones.CanChoose(me, k, out var kwhy)) { btn.enabled = false; btn.disabledReason = kwhy; }
                            btn.action = () =>
                            {
                                var b = InputController.OwnSelectedBuildings().Find(x => System.Array.IndexOf(x.KeystoneChoices, kk) >= 0 && x.Working);
                                string why2 = "select its structure";
                                if (b == null || !b.TryKeystone(kk, out why2)) HUD.Message(kk.name + ": " + why2);
                            };
                            list.Add(btn);
                        }
                }
                bool anyQueue = buildings.Exists(b => b.queue.Count > 0);
                if (anyQueue)
                    list.Add(new CommandButton { label = "Cancel", sub = "last in queue", key = KeyCode.C, tooltip = "Cancel the last unit in the queue", action = () => { var b = InputController.OwnSelectedBuildings().Find(x => x.queue.Count > 0); b?.CancelLast(); } });
            }
            return list;
        }

        static void FollowCommander()
        {
            foreach (var u in InputController.OwnSelectedUnits())
            {
                if (u.IsWorker || u.def.isCommander) continue;
                u.followsCommander = true;
                u.Stop();   // free: the squad sends it to a slot on its next step
            }
        }

        // per-ability text, key and click action, built once: the card is rebuilt every frame
        static readonly Dictionary<AbilityDef, (string tooltip, KeyCode key, System.Action action)> abilityCache = new Dictionary<AbilityDef, (string, KeyCode, System.Action)>();

        static (string tooltip, KeyCode key, System.Action action) AbilityStatic(AbilityDef a)
        {
            if (abilityCache.TryGetValue(a, out var c)) return c;
            string tooltip = a.description + (a.flux > 0 ? "  Costs " + a.flux + " flux." : "") + (a.hpCost > 0 ? "  Costs " + a.hpCost + " health." : "") + "  Recharge " + a.cooldown + "s.";
            System.Action action;
            if (a.NeedsTarget) action = () => InputController.I.BeginAbilityTarget(a);
            else action = () =>
            {
                var casters = new List<Unit>(InputController.OwnSelectedUnits());
                // while time is held (tactical pause) it waits, and pays, until time resumes
                if (GameManager.I != null && GameManager.I.speed.Held &&
                    !casters.Exists(u => AbilityOrders.IsCaster(u, a) && u.CanUseAbility(out _)))
                {
                    // nothing could use it now either: say so at once instead of when time resumes
                    string why = null;
                    foreach (var u in casters) if (AbilityOrders.IsCaster(u, a) && !u.CanUseAbility(out var held)) { why = held; break; }
                    HUD.Message(a.name + ": " + (why ?? AbilityOrders.NoCaster));
                    return;
                }
                if (GameManager.I != null && GameManager.I.HoldUntilResume(a.name, casters, () => AbilityOrders.UseInstant(casters.FindAll(u => u != null && u.alive), a))) return;
                var r = AbilityOrders.UseInstant(casters, a);
                if (r != null) HUD.Message(a.name + ": " + r);
            };
            c = (tooltip, ParseKey(a.hotkey), action);
            abilityCache[a] = c;
            return c;
        }

        static CommandButton AbilityButton(AbilityDef a, List<Unit> units, InputController input)
        {
            // numbers only per caster; a reason string is made once, for the caster closest to ready
            bool ready = false, toggledOn = false;
            float bestCd = float.MaxValue;
            Unit closest = null;
            foreach (var c in units)
            {
                if (!AbilityOrders.IsCaster(c, a)) continue;
                if (c.Anchored) toggledOn = true;
                if (ready) continue;
                if (c.AbilityReady) { ready = true; continue; }
                if (closest == null || c.AbilityCooldownLeft < bestCd) { bestCd = c.AbilityCooldownLeft; closest = c; }
            }
            string why = null;
            if (!ready && closest != null) closest.CanUseAbility(out why);
            var st = AbilityStatic(a);
            return new CommandButton
            {
                label = a.name,
                sub = AbilityRules.CooldownLabel(a, ready || closest == null ? 0f : bestCd, toggledOn),
                key = st.key,
                tooltip = st.tooltip,
                enabled = ready,
                disabledReason = ready ? null : why,
                active = (input.mode == InputController.Mode.AbilityTarget && input.targetingAbility == a) || (a.targeting == AbilityTargeting.Toggle && toggledOn),
                action = st.action,
            };
        }

        static CommandButton ResearchButton(UpgradeType t, List<Building> buildings, Player me)
        {
            var up = me.faction.Upgrade(t);
            int level = me.Level(t);
            var btn = new CommandButton { label = UpgradeRules.Label(up, level), key = ParseKey(up.hotkey), tooltip = up.description, sub = "researched" };
            if (level < up.MaxLevel)
            {
                UpgradeRules.Cost(up, level + 1, out int ore, out int flux, out float time);
                btn.sub = Cost(ore, flux);
                btn.tooltip += "  Takes " + time + "s.";
            }
            btn.active = buildings.Exists(b => b.research == up);
            string why = null;
            btn.enabled = false;
            foreach (var b in buildings)
            {
                if (b.CanResearch(t, out var r)) { btn.enabled = true; break; }
                why ??= r;
            }
            if (!btn.enabled) btn.disabledReason = why;
            btn.action = () =>
            {
                foreach (var b in InputController.OwnSelectedBuildings())
                    if (b.CanResearch(t, out _)) { b.TryResearch(t, out _); return; }
            };
            return btn;
        }

        /// <summary>One of the player's (or an ally's) anchors that is linked to the other, or null.</summary>
        static Building LinkedAnchor(Player me)
        {
            foreach (var b in World.I.buildings)
                if (me.IsAlly(b.owner) && b.alive && b.IsGate && b.GatePartner != null) return b;
            return null;
        }

        /// <summary>Sends every selected unit to its nearest linked anchor.</summary>
        static void TransitSelected()
        {
            var me = World.I.local;
            int sent = 0;
            foreach (var u in InputController.OwnSelectedUnits())
            {
                if (u.InGate || u.order == OrderType.Transit) { sent++; continue; }   // already on a trip: pressing N again changes nothing
                Building best = null; float bestD = float.MaxValue;
                foreach (var b in World.I.buildings)
                {
                    if (!me.IsAlly(b.owner) || !b.alive || !b.IsGate || b.GatePartner == null) continue;
                    float d = Unit.Dist2D(u.Pos, b.Center);
                    if (d < bestD) { bestD = d; best = b; }
                }
                if (best != null) { u.followsCommander = false; u.Transit(best); sent++; }
            }
            if (sent == 0) HUD.Message("Needs two finished Gate Anchors");
        }

        static void CastOffSelected()
        {
            string why = null;
            foreach (var b in InputController.OwnSelectedBuildings())
                if (b.CanLift && !b.Adrift && !b.CastOff(out why)) HUD.Message(why);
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
