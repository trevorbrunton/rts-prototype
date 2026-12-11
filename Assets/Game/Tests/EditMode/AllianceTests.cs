using NUnit.Framework;
using UnityEngine;

namespace RTS.Tests
{
    /// <summary>
    /// Teams (chapter 4a, Crossed Wires): players on one team are allies and don't target each other.
    /// Each player starts on a team of its own, so a plain match is unchanged.
    /// </summary>
    public class AllianceTests
    {
        [TearDown]
        public void CleanUp()
        {
            if (World.I != null) Object.DestroyImmediate(World.I.gameObject);
        }

        static World NewWorld(int players)
        {
            if (World.I != null) Object.DestroyImmediate(World.I.gameObject);
            var w = World.Create(48, 48);
            var factions = new[] { Factions.Compact, Factions.Drift, Factions.Seamkin };
            for (int i = 0; i < players; i++) w.AddPlayer("P" + i, factions[i % factions.Length], Color.white, false);
            return w;
        }

        static UnitDef Picket => Factions.Compact.Unit("picket");

        [Test]
        public void EachPlayerStartsOnATeamOfItsOwn()
        {
            var w = NewWorld(3);
            var a = w.players[0]; var b = w.players[1]; var c = w.players[2];
            Assert.AreNotEqual(a.team, b.team); Assert.AreNotEqual(b.team, c.team);
            Assert.IsTrue(a.IsEnemy(b)); Assert.IsTrue(b.IsEnemy(c));
            Assert.IsFalse(a.IsEnemy(a), "never your own enemy");
            Assert.IsFalse(a.IsEnemy(null), "nobody's units are no one's enemy");
            Assert.IsTrue(a.IsAlly(a)); Assert.IsFalse(a.IsAlly(b));
        }

        [Test]
        public void PlayersOnOneTeamAreAlliesNotEnemies()
        {
            var w = NewWorld(3);
            var a = w.players[0]; var b = w.players[1]; var c = w.players[2];
            b.team = a.team;
            Assert.IsFalse(a.IsEnemy(b)); Assert.IsFalse(b.IsEnemy(a));
            Assert.IsTrue(a.IsAlly(b)); Assert.IsTrue(b.IsAlly(a));
            Assert.IsTrue(a.IsEnemy(c)); Assert.IsTrue(c.IsEnemy(b));
        }

        [Test]
        public void PlayersOnOneTeamDontTargetEachOther()
        {
            var w = NewWorld(3);
            var a = w.players[0]; var ally = w.players[1]; var foe = w.players[2];
            ally.team = a.team;
            var mine = w.SpawnUnit(Picket, a, new Vector3(20f, 0f, 20f));
            var friend = w.SpawnUnit(Picket, ally, new Vector3(21.5f, 0f, 20f));
            w.RefreshVisionNow();
            Assert.IsFalse(w.IsValidTarget(mine, friend), "an ally is not a target");
            Assert.IsFalse(w.IsValidTarget(friend, mine));
            Assert.IsNull(w.FindNearestEnemy(mine, 10f), "no enemy near, only an ally");

            var enemy = w.SpawnUnit(Picket, foe, new Vector3(23f, 0f, 20f));
            w.RefreshVisionNow();
            Assert.IsTrue(w.IsValidTarget(mine, enemy));
            Assert.AreSame(enemy, w.FindNearestEnemy(mine, 10f), "the nearer ally is passed over for the enemy");
            Assert.AreSame(enemy, w.FindNearestEnemy(friend, 10f));
        }

        [Test]
        public void TwoPlayerMatchIsUnchanged()
        {
            var w = NewWorld(2);
            var mine = w.SpawnUnit(Picket, w.players[0], new Vector3(20f, 0f, 20f));
            var theirs = w.SpawnUnit(Picket, w.players[1], new Vector3(22f, 0f, 20f));
            w.RefreshVisionNow();
            Assert.IsTrue(w.IsValidTarget(mine, theirs));
            Assert.AreSame(theirs, w.FindNearestEnemy(mine, 10f));
            Assert.IsFalse(w.IsValidTarget(mine, mine));
        }
        [Test]
        public void AlliesShareSight()
        {
            var w = NewWorld(3);
            var a = w.players[0]; var ally = w.players[1]; var foe = w.players[2];
            ally.team = a.team;
            w.SpawnUnit(Picket, a, new Vector3(6f, 0f, 6f));
            w.SpawnUnit(Picket, ally, new Vector3(40f, 0f, 40f));
            var enemy = w.SpawnUnit(Picket, foe, new Vector3(42f, 0f, 40f));
            w.RefreshVisionNow();
            Assert.IsTrue(w.VisionOf(a).IsVisible(new Vector3(40f, 0f, 40f)), "the ally's unit lights my map");
            Assert.IsTrue(w.CanSee(a, enemy), "an enemy next to my ally is in my sight");
            Assert.IsFalse(w.VisionOf(foe).IsVisible(new Vector3(6f, 0f, 6f)), "the third side shares nothing");
        }

        [Test]
        public void FogRemembersGroundAfterAnAllianceEnds()
        {
            var w = NewWorld(2);
            w.local = w.players[0];
            var ally = w.players[1];
            ally.team = w.local.team;
            var cell = new Vector2Int(40, 40);
            w.SpawnUnit(Picket, ally, MapGrid.CellCenter(cell));
            w.fog = new FogOfWar(w);
            w.RefreshVisionNow();
            Assert.IsTrue(w.fog.IsVisible(cell));
            ally.team++;
            w.RefreshVisionNow();
            Assert.IsFalse(w.fog.IsVisible(cell));
            Assert.IsTrue(w.fog.IsExplored(cell));
        }

        [TestCase(ResourceType.Ore)]
        [TestCase(ResourceType.Flux)]
        public void ResourceArtIsHiddenUntilAnAllyExploresItsCell(ResourceType type)
        {
            var w = NewWorld(2);
            w.local = w.players[0];
            var ally = w.players[1];
            var cell = new Vector2Int(40, 40);
            var node = ResourceNode.Create(type, cell, 500);
            w.fog = new FogOfWar(w);
            w.RefreshVisionNow();
            Assert.IsFalse(node.VisibleToLocal);
            var renderers = node.GetComponentsInChildren<Renderer>();
            Assert.IsNotEmpty(renderers);
            foreach (var renderer in renderers) Assert.IsFalse(renderer.enabled);

            ally.team = w.local.team;
            w.SpawnUnit(Picket, ally, MapGrid.CellCenter(cell));
            w.RefreshVisionNow();
            ally.team++;
            w.RefreshVisionNow();
            Assert.IsFalse(w.fog.IsVisible(cell));
            Assert.IsTrue(node.seenByLocal);
            Assert.IsTrue(node.VisibleToLocal);
            foreach (var renderer in renderers) Assert.IsTrue(renderer.enabled);
        }

        [Test]
        public void AnAllysShotDoesntProvokeAReply()
        {
            var w = NewWorld(2);
            var a = w.players[0]; var ally = w.players[1];
            ally.team = a.team;
            var mine = w.SpawnUnit(Picket, a, new Vector3(20f, 0f, 20f));
            var helper = w.SpawnUnit(Picket, a, new Vector3(22f, 0f, 20f));
            var friend = w.SpawnUnit(Picket, ally, new Vector3(21.5f, 0f, 22f));
            w.RefreshVisionNow();
            mine.TakeDamage(1f, friend);
            Assert.AreEqual(OrderType.Idle, mine.order, "no return fire on an ally");
            Assert.AreEqual(OrderType.Idle, helper.order, "no one rushes over to help against an ally");
            Assert.IsNull(mine.target);
        }

        [Test]
        public void AnAllysIdleUnitsHelpAgainstAnAttacker()
        {
            var w = NewWorld(3);
            var a = w.players[0]; var ally = w.players[1]; var foe = w.players[2];
            ally.team = a.team;
            var mine = w.SpawnUnit(Picket, a, new Vector3(20f, 0f, 20f));
            var friend = w.SpawnUnit(Picket, ally, new Vector3(23f, 0f, 20f));
            var enemy = w.SpawnUnit(Picket, foe, new Vector3(20f, 0f, 24f));
            w.RefreshVisionNow();
            mine.TakeDamage(1f, enemy);
            Assert.AreSame(enemy, friend.target, "the ally's idle soldier joins in");
        }
        [Test]
        public void TheMatchIsWonWhenNoEnemyStructureStandsAnAllysDontCount()
        {
            var w = NewWorld(3);
            var a = w.players[0]; var ally = w.players[1]; var foe = w.players[2];
            ally.team = a.team;
            var hq = Factions.Compact.Building(Factions.Compact.hq);
            w.SpawnBuilding(hq, ally, new Vector2Int(4, 4), true);
            var theirs = w.SpawnBuilding(hq, foe, new Vector2Int(30, 30), true);
            Assert.IsTrue(w.AnyEnemyBuilding(a));
            theirs.TakeDamageFrom(theirs.hp + 1f, a);
            Assert.IsFalse(w.AnyEnemyBuilding(a), "the ally's base standing doesn't keep the match going");
            Assert.IsTrue(w.AnyEnemyBuilding(foe), "for the third side, both of us are enemies");
        }

        [Test]
        public void TeamsSurviveASaveAndOlderSavesKeepTheScenariosOwn()
        {
            var s = new SaveGame { scenario = "Skirmish", savedAt = "2026-12-10 10:00" };
            s.players.Add(new PlayerSave { team = 0 }); s.players.Add(new PlayerSave { team = 0 });
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(s), out var back, out var error), error);
            Assert.AreEqual(0, back.players[1].team);
            var old = SaveCodec.ToJson(s).Replace("\"team\":0", "\"was\":0");
            Assert.IsTrue(SaveCodec.TryParse(old, out var older, out error), error);
            Assert.AreEqual(-1, older.players[1].team, "no team in the file: the scenario decides");
        }
    }
}
