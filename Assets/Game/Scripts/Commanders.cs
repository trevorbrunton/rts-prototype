using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// Squad games (the phone army cap, SC2-lessons report section 6): each side is led by one commander. The player's
    /// army follows it in a loose formation and fights on its own; a player order releases a unit, Follow brings it back.
    /// A fallen commander returns at the main base after RespawnTime.
    /// </summary>
    public static class CommanderRules
    {
        public const float RespawnTime = 45f;
        public const string AbilityHotkey = "J";
        public const string FollowHotkey = "U";

        /// <summary>Skirmish and holdout in squad size. Campaign missions keep their scripted casts for now.</summary>
        public static bool HasCommanders(ArmySize size, ScenarioId scenario) => size == ArmySize.Squad && scenario != ScenarioId.Campaign;
    }

    /// <summary>Counts a dead commander's wait; Tick returns true on the frame it should come back.</summary>
    public sealed class RespawnClock
    {
        float wait = -1f;   // -1: not counting
        public float Left => wait < 0f ? 0f : wait;

        /// <summary>Carries on a wait from a save (0 or less: none).</summary>
        public void Restore(float left) => wait = left > 0f ? Mathf.Min(left, CommanderRules.RespawnTime) : -1f;

        public bool Tick(float dt, bool alive)
        {
            if (alive) { wait = -1f; return false; }
            if (wait < 0f) wait = CommanderRules.RespawnTime;
            wait -= dt;
            if (wait > 0f) return false;
            wait = -1f;
            return true;
        }
    }

    /// <summary>Where followers stand and when they move: pure rules, so they can be tested.</summary>
    public static class SquadFormation
    {
        const float Spacing = 1.6f;
        const int PerRow = 4;
        /// <summary>A follower this close to its slot stays put.</summary>
        public const float SlotSlack = 2.5f;

        /// <summary>Slot i: rows of four behind the commander, the first row 2.2 back, rows staggered.</summary>
        public static Vector3 Slot(Vector3 commander, Vector3 facing, int i)
        {
            facing.y = 0f;
            if (facing.sqrMagnitude < 0.001f) facing = Vector3.forward;
            facing.Normalize();
            var side = new Vector3(facing.z, 0f, -facing.x);
            int row = i / PerRow, col = i % PerRow;
            float across = (col - (PerRow - 1) * 0.5f) * Spacing + (row % 2 == 1 ? Spacing * 0.5f : 0f);
            float back = 2.2f + row * Spacing;
            return commander - facing * back + side * across;
        }

        /// <summary>Whether a follower should head back to its slot now.</summary>
        public static bool ShouldRegroup(OrderType order, bool engaged, float distToSlot)
        {
            if (engaged || distToSlot <= SlotSlack) return false;
            return order == OrderType.Idle || order == OrderType.AttackMove;
        }

        /// <summary>Orders that mean the player has taken this unit (an attack-move elsewhere is checked by destination).</summary>
        public static bool ReleasedBy(OrderType order) =>
            order == OrderType.Move || order == OrderType.Hold || order == OrderType.Gather || order == OrderType.ReturnCargo ||
            order == OrderType.Build || order == OrderType.Transit;
    }

    /// <summary>Spawns, brings back and leads the commanders of a running match. Ticked by GameManager.</summary>
    public sealed class CommanderDirector
    {
        readonly World w;
        readonly Dictionary<Player, Unit> commanders = new Dictionary<Player, Unit>();
        readonly Dictionary<Player, RespawnClock> clocks = new Dictionary<Player, RespawnClock>();
        readonly HashSet<Player> fallen = new HashSet<Player>();
        float followTimer;
        Vector3 lastFacing = Vector3.forward;

        public CommanderDirector(World w) { this.w = w; }

        public Unit For(Player p) => commanders.TryGetValue(p, out var u) && u != null && u.alive ? u : null;
        public float RespawnLeft(Player p) => clocks.TryGetValue(p, out var c) ? c.Left : 0f;

        /// <summary>Takes any commander already on the map (a loaded save) and spawns the missing ones by each main base.</summary>
        public void Setup(bool spawnMissing, SaveGame restore = null)
        {
            foreach (var u in w.units) if (u != null && u.alive && u.def.isCommander) commanders[u.owner] = u;
            foreach (var p in w.players)
            {
                clocks[p] = new RespawnClock();
                if (For(p) != null) continue;
                float saved = restore != null && p.id < restore.players.Count ? restore.players[p.id].commanderRespawn : 0f;
                if (saved > 0f) { clocks[p].Restore(saved); fallen.Add(p); }   // still waiting, as when saved (already announced)
                else if (spawnMissing || restore != null) Spawn(p);           // a new match, or a save from before commanders or with none pending
            }
        }

        Unit Spawn(Player p)
        {
            var hq = w.MainBase(p);
            if (hq == null || p.faction.commander == null) return null;
            var at = w.FreeSpotNear(hq, hq.Center + new Vector3(0f, 0f, -hq.def.size));
            var u = w.SpawnUnit(p.faction.commander, p, at);
            commanders[p] = u;
            if (p == w.local) HUD.Message(u.def.name + " leads your squad");
            return u;
        }

        public void Tick(float dt)
        {
            foreach (var p in w.players)
            {
                if (!clocks.TryGetValue(p, out var clock)) continue;
                bool alive = For(p) != null;
                if (!alive && fallen.Add(p) && p == w.local && p.faction.commander != null)
                    HUD.Message(p.faction.commander.name + " has fallen: back at your base in " + Mathf.CeilToInt(clock.Left > 0f ? clock.Left : CommanderRules.RespawnTime) + "s");
                if (alive) fallen.Remove(p);
                if (clock.Tick(dt, alive))
                {
                    var u = Spawn(p);
                    if (u != null && p == w.local) HUD.Message(u.def.name + " is back at your base");
                }
            }
            followTimer -= dt;
            if (followTimer > 0f) return;
            followTimer = 0.5f;
            if (w.local != null && w.local.isHuman) Lead(w.local);   // a computer player leads its own army
        }

        /// <summary>The player's followers keep their slots behind the commander and fight whatever comes near.</summary>
        void Lead(Player p)
        {
            var c = For(p);
            if (c == null) return;
            var facing = c.moving ? c.destination - c.Pos : lastFacing;
            if (facing.sqrMagnitude > 0.25f) lastFacing = facing;
            int slot = 0;
            foreach (var u in w.units)
            {
                if (u == null || !u.alive || u.owner != p || !u.followsCommander || u.def.isCommander) continue;
                // the player sent it somewhere else: it has left the squad
                if (SquadFormation.ReleasedBy(u.order) || u.order == OrderType.AttackMove && Unit.Dist2D(u.destination, u.squadDest) > 0.1f)
                {
                    u.followsCommander = false;
                    continue;
                }
                var s = SquadFormation.Slot(c.Pos, lastFacing, slot++);
                if (!SquadFormation.ShouldRegroup(u.order, u.target != null, Unit.Dist2D(u.Pos, s))) continue;
                var spot = w.grid.IsBlockedWorld(s) ? MapGrid.CellCenter(w.grid.NearestFree(w.grid.WorldToCell(s), 4)) : s;
                u.AttackMoveTo(spot);
                u.squadDest = u.destination;
            }
        }
    }
}
