using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace RTS.Tests
{
    /// <summary>Squad games (the phone army cap): each side is led by one commander, and the squad follows it.</summary>
    public class CommanderTests
    {
        [Test]
        public void EveryFactionHasOneCommanderThatIsNotTrainedAndCostsNothing()
        {
            foreach (var f in Factions.All)
            {
                var c = f.commander;
                Assert.IsNotNull(c, f.name);
                Assert.IsTrue(c.isCommander, c.id);
                Assert.AreEqual(0, c.supply, c.id + " supply");
                Assert.AreEqual(0, c.ore + c.flux, c.id + " cost");
                Assert.IsFalse(f.units.ContainsKey(c.id), c.id + " stays out of the trainable roster");
                foreach (var b in f.buildings.Values) CollectionAssert.DoesNotContain(b.trains, c.id, b.id);
                Assert.IsNotNull(c.ability, c.id + " ability");
                Assert.IsFalse(string.IsNullOrEmpty(c.ability.name));
            }
        }

        [Test]
        public void CommanderHotkeyNeverClashesWithAUnitOrOrderKey()
        {
            foreach (var f in Factions.All)
            {
                var keys = new HashSet<string> { "A", "S", "H", "C", "Q", "W", "E", "R", "T", "P", CommanderRules.FollowHotkey };
                foreach (var u in f.units.Values) { keys.Add(u.hotkey); keys.Add(u.ability.hotkey); }
                CollectionAssert.DoesNotContain(keys, f.commander.ability.hotkey, f.commander.id);
            }
        }

        [Test]
        public void CommandersAreTheStoryLeadersAndNamesAreUnique()
        {
            var names = new HashSet<string>();
            foreach (var f in Factions.All)
            {
                Assert.IsTrue(names.Add(f.commander.name), f.commander.name);
                foreach (var u in f.units.Values) Assert.AreNotEqual(u.name, f.commander.name);
            }
        }

        [Test]
        public void CommandersDoNotCountTowardTheArmyCap()
        {
            foreach (var f in Factions.All) Assert.IsFalse(ArmyRules.Counts(f.commander), f.commander.id);
        }

        [Test]
        public void OnlySquadGamesHaveCommanders()
        {
            Assert.IsTrue(CommanderRules.HasCommanders(ArmySize.Squad, ScenarioId.Skirmish));
            Assert.IsTrue(CommanderRules.HasCommanders(ArmySize.Squad, ScenarioId.Holdout));
            Assert.IsFalse(CommanderRules.HasCommanders(ArmySize.Full, ScenarioId.Skirmish));
            Assert.IsFalse(CommanderRules.HasCommanders(ArmySize.Squad, ScenarioId.Campaign), "scripted missions keep their own casts for now");
        }

        [Test]
        public void RespawnClockCountsDownOnlyWhileDead()
        {
            var clock = new RespawnClock();
            Assert.IsFalse(clock.Tick(10f, alive: true), "alive: nothing to do");
            Assert.IsFalse(clock.Tick(CommanderRules.RespawnTime - 1f, alive: false));
            Assert.IsTrue(clock.Tick(1.5f, alive: false), "back after RespawnTime");
            Assert.IsFalse(clock.Tick(0.1f, alive: true));
            Assert.IsFalse(clock.Tick(1f, alive: false), "a second death starts a fresh wait");
        }

        [Test]
        public void ARestoredWaitCarriesOnFromTheSave()
        {
            var clock = new RespawnClock();
            clock.Restore(1f);
            Assert.AreEqual(1f, clock.Left, 0.001f);
            Assert.IsFalse(clock.Tick(0.5f, alive: false));
            Assert.IsTrue(clock.Tick(0.6f, alive: false), "back after the rest of the saved wait, not a fresh one");
            var none = new RespawnClock();
            none.Restore(0f);
            Assert.AreEqual(0f, none.Left, "an older save: nothing pending");
        }

        [Test]
        public void SquadSlotsSitBehindTheCommanderAndNeverOverlap()
        {
            var at = new Vector3(50, 0, 50);
            var facing = Vector3.forward;
            var seen = new List<Vector3>();
            for (int i = 0; i < ArmyRules.SquadCap; i++)
            {
                var s = SquadFormation.Slot(at, facing, i);
                Assert.Less(Vector3.Dot(s - at, facing), 0f, "slot " + i + " is behind");
                Assert.LessOrEqual(Vector3.Distance(s, at), 9f, "slot " + i + " stays close");
                foreach (var o in seen) Assert.Greater(Vector3.Distance(s, o), 1.2f, "slots " + i + " apart");
                seen.Add(s);
            }
        }

        [Test]
        public void SquadSlotsFollowTheFacing()
        {
            var at = Vector3.zero;
            var s = SquadFormation.Slot(at, Vector3.right, 0);
            Assert.Less(s.x, 0f, "facing +x: the first slot is on the -x side");
        }

        [Test]
        public void FollowersRegroupOnlyWhenFreeAndFarFromTheirSlot()
        {
            Assert.IsTrue(SquadFormation.ShouldRegroup(OrderType.Idle, false, 5f));
            Assert.IsFalse(SquadFormation.ShouldRegroup(OrderType.Idle, false, 1f), "already there");
            Assert.IsFalse(SquadFormation.ShouldRegroup(OrderType.Idle, true, 5f), "fighting");
            Assert.IsFalse(SquadFormation.ShouldRegroup(OrderType.Attack, false, 5f), "attacking");
            Assert.IsTrue(SquadFormation.ShouldRegroup(OrderType.AttackMove, false, 5f), "an earlier regroup to an old slot");
            Assert.IsFalse(SquadFormation.ShouldRegroup(OrderType.Ability, false, 5f));
        }

        [Test]
        public void PlayerOrdersReleaseAFollowerButFightsDoNot()
        {
            Assert.IsTrue(SquadFormation.ReleasedBy(OrderType.Move));
            Assert.IsTrue(SquadFormation.ReleasedBy(OrderType.Hold));
            Assert.IsTrue(SquadFormation.ReleasedBy(OrderType.Transit));
            Assert.IsFalse(SquadFormation.ReleasedBy(OrderType.Attack), "auto-targeting a nearby enemy keeps it in the squad");
            Assert.IsFalse(SquadFormation.ReleasedBy(OrderType.Idle));
            Assert.IsFalse(SquadFormation.ReleasedBy(OrderType.Ability));
        }
    }
}
