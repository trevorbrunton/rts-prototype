using System.Collections.Generic;

namespace RTS
{
    /// <summary>One campaign mission's briefing text and objectives. The map and the objective conditions live in MissionDirector.</summary>
    public class MissionDef
    {
        public string id, title, subtitle, story, debrief;
        /// <summary>The line the debrief shows when the player loses every structure.</summary>
        public string defeat;
        /// <summary>The chapter (ChapterDef.number) this mission belongs to.</summary>
        public int chapter;
        /// <summary>The monthly drop (ContentDrop.id) that adds this mission; null for the base game. Hidden until the drop is out.</summary>
        public string drop;
        /// <summary>Faction ids (Factions.ById): who the player commands and who they face.</summary>
        public string playerFaction, enemyFaction;
        /// <summary>Chapter 4: a computer ally on the player's team (a faction id), or null for none. It is the third player.</summary>
        public string allyFaction;
        /// <summary>Names the sides go by in this mission instead of their faction's name (the Unsung, the Long Tally), or null.</summary>
        public string enemyName, allyName;
        public List<ObjectiveDef> objectives = new List<ObjectiveDef>();
        /// <summary>Square map size in cells.</summary>
        public int mapSize = 96;
        /// <summary>Builds the map, bases and enemies (player, enemy) and returns the gate prop if the mission has one.</summary>
        public System.Func<GameManager, World, Player, Player, GateProp> build;

        /// <summary>The gate is being sung closed (Under Gate 3): its glow dims as the charge fills instead of brightening.</summary>
        public bool gateCloses;
        public FactionDef PlayerFaction => Factions.ById(playerFaction);
        public FactionDef EnemyFaction => Factions.ById(enemyFaction);
        public FactionDef AllyFaction => allyFaction != null ? Factions.ById(allyFaction) : null;
    }

    /// <summary>One chapter of Season One (docs/story/outline.md). A chapter with no faction is story only for now.</summary>
    public class ChapterDef
    {
        public int number;
        public string title, place, summary;
        /// <summary>The faction the player commands in this chapter, or null for a chapter that has no missions yet.</summary>
        public string faction;
        public bool Playable => faction != null;
    }

    /// <summary>
    /// Season One of the campaign, from the story outline (docs/story/outline.md). Missions are one list in play order,
    /// so they unlock one after another across chapters.
    ///
    /// Chapter 1, "First Light": three missions on Ashfall that teach the game, as the Compact.
    /// Chapter 2, "Salt and Ledger": one shell mission in the Graveyard Belt, as the Drift.
    /// Chapter 3, "Nine Silences": one shell mission in the Seam beneath Gate 3, as the Seamkin.
    /// Chapters 4 to 8 are story only.
    ///
    /// Mission and objective ids are saved by name (campaign.json, savegame.json): chapter 1 keeps the ids it had before
    /// the rename ("habitat", "barracks", "troopers", "sentry"), and new missions have new ids.
    /// </summary>
    public static class CampaignDefs
    {
        public const string CompactId = "compact", DriftId = "drift", SeamkinId = "seamkin";

        /// <summary>
        /// Who attacks Gate 7 in chapter 1. The outline says the Seamkin; before they existed the Drift stood in.
        /// Open question for Trevor: flip this to DriftId to put the Drift back. The briefings follow it.
        /// Saves remember the factions they were built with, so a save from either setting still loads.
        /// </summary>
        public static readonly string ChapterOneAttacker = SeamkinId;

        public const string CampaignTitle = "Season One";

        public static readonly List<ChapterDef> Chapters = new List<ChapterDef>
        {
            new ChapterDef { number = 1, title = "First Light", place = "Ashfall, Gate 7", faction = CompactId,
                summary = "Commander Ilse Varga and Gatewright Oren Mbeki try to relight Gate 7 on Ashfall. Something comes for it." },
            new ChapterDef { number = 2, title = "Salt and Ledger", place = "The Graveyard Belt, Gate 12", faction = DriftId,
                summary = "Captain Rhee Aldana's fleet, the Long Tally, raids Compact salvage. The Ledger keeps count. Pike Sorensen dives the wrecks." },
            new ChapterDef { number = 3, title = "Nine Silences", place = "The Seam, beneath Gate 3", faction = SeamkinId,
                summary = "The Cantor of Nine Silences prepares to collapse a gate. Vey, young, is learning human speech." },
            new ChapterDef { number = 4, title = "Crossed Wires", place = "Ashfall, outside Gate 7", faction = CompactId,
                summary = "The Compact and the Drift make a truce against the Unsung." },
            new ChapterDef { number = 5, title = "The Bleed", place = "", summary = "A rebuilt gate tears the Seam." },
            new ChapterDef { number = 6, title = "Vey", place = "", summary = "Vey's chapter." },
            new ChapterDef { number = 7, title = "The Chancellor's Hand", place = "", summary = "Chancellor Aurel Dane's past comes out." },
            new ChapterDef { number = 8, title = "Meridian", place = "The Spindle", summary = "The finale at the Spindle." },
        };

        /// <summary>Every mission in play order: chapter 1 against ChapterOneAttacker, then chapters 2 and 3.</summary>
        public static readonly List<MissionDef> Missions = BuildMissions();

        static List<MissionDef> BuildMissions()
        {
            var all = ChapterOne(ChapterOneAttacker);
            all.AddRange(LaterChapters());
            return all;
        }

        /// <summary>
        /// Chapter 1's three missions against <paramref name="attacker"/> (SeamkinId or DriftId). Ids and objectives are the
        /// same either way; the text names the attackers. A match uses the text for the enemy it really has (MissionFor).
        /// </summary>
        public static List<MissionDef> ChapterOne(string attacker)
        {
            bool seamkin = attacker == SeamkinId;
            string ByAttacker(string ifSeamkin, string ifDrift) => seamkin ? ifSeamkin : ifDrift;
            string Foe = seamkin ? "Seamkin" : "Drift";
            return new List<MissionDef>
            {
                // ---------- Chapter 1: First Light (the Compact) ----------
                new MissionDef
                {
                    id = "landfall", chapter = 1, playerFaction = CompactId, enemyFaction = attacker,
                    title = "Landfall", subtitle = "Ashfall, outside Gate 7", mapSize = 80, build = Scenarios.BuildLandfall,
                    story =
                        "Eleven years ago, at Quiet Hour, all twenty-four gates of the Meridian failed in forty-one minutes. " +
                        "Every world they joined became an island.\n\n" +
                        "Commander Ilse Varga was a gate engineer then. Now the Compact has sent her to Ashfall, where Gate 7 still stands. Cold.\n\n" +
                        "Gatewright Oren Mbeki taught her the trade. He thinks the lattice in Gate 7 can be woken. " +
                        "First, a camp: ore to build with, flux to feed the lattice, bunks for the crews.",
                    debrief = "The camp is up. Three Pickets drill on the ash. Mbeki has scaffolds on the gate and a list of what he still needs. It is a long list.",
                    defeat = "Every Compact structure on Ashfall is gone. Gate 7 stays dark.",
                    objectives =
                    {
                        new ObjectiveDef { id = "select", text = "Select your Riggers",
                            hintMouse = "Left-click a Rigger, or drag a box around both. Selected units show a green ring.",
                            hintTouch = "Tap a Rigger. To select both, tap Box, then drag across them." },
                        new ObjectiveDef { id = "beacon", text = "Send a Rigger to the survey marker by Gate 7",
                            hintMouse = "With a Rigger selected, right-click the ground at the glowing marker.",
                            hintTouch = "With a Rigger selected, tap the ground at the glowing marker." },
                        new ObjectiveDef { id = "ore", text = "Gather 100 ore", target = 100,
                            hintMouse = "Select your Riggers and right-click a blue ore crystal. They carry it to the Gatehouse by themselves.",
                            hintTouch = "Select your Riggers and tap a blue ore crystal. They carry it to the Gatehouse by themselves." },
                        new ObjectiveDef { id = "flux", text = "Gather 20 flux", target = 20,
                            hintMouse = "Right-click a green flux vent with a Rigger selected. Flux feeds the lattice and the heavy machines.",
                            hintTouch = "Tap a green flux vent with a Rigger selected. Flux feeds the lattice and the heavy machines." },
                        new ObjectiveDef { id = "habitat", text = "Build a Bunkhouse",
                            hintMouse = "Select a Rigger, press W (or click Bunkhouse on the command card), then click open ground. The Rigger stays until it's done.",
                            hintTouch = "Select a Rigger, tap Bunkhouse on the command card, drag the outline to open ground and lift your finger." },
                        new ObjectiveDef { id = "barracks", text = "Build a Muster Yard",
                            hintMouse = "Select a Rigger, press E (Muster Yard), then click open ground. Every unit needs supply; Bunkhouses add it.",
                            hintTouch = "Select a Rigger, tap Muster Yard, drag the outline into place and lift. Every unit needs supply; Bunkhouses add it." },
                        new ObjectiveDef { id = "troopers", text = "Train 3 Pickets", target = 3,
                            hintMouse = "Click the Muster Yard and press Q (Picket) three times. Right-click the ground to set a rally point.",
                            hintTouch = "Tap the Muster Yard and tap Picket three times. Tap the ground to set a rally point." },
                    },
                },
                new MissionDef
                {
                    id = "hold_the_line", chapter = 1, playerFaction = CompactId, enemyFaction = attacker,
                    title = "Hold the Line", subtitle = "Gate 7 work site", mapSize = 96, build = Scenarios.BuildHoldTheLine,
                    story =
                        "Mbeki's crews ran the first lattice threads through Gate 7 this morning. By noon the gate was humming.\n\n" +
                        "Something heard it. " +
                        ByAttacker(
                            "Pale shapes are coming up out of the ash to the north-east. The crews call them the Seamkin. " +
                            "They live in the Seam, the fold the gates pass through. Nobody here has seen one this close.",
                            "Drift raiders are coming up the ash from the north-east: nomad crews in scrap-built craft who strip anything left unguarded.") +
                        "\n\nOrganise the Pickets. Put a Redoubt on the approach. Mbeki wants a pair of Gate Anchors, so crews can cross " +
                        "between camp and gate without walking the plain. Hold the work site, then clear out their camp.",
                    debrief = "Their camp is empty. Mbeki walked the work site after. Every attack went for the gate scaffolds. " +
                              "Not one turned toward the bunks, and the bunks were closer.",
                    defeat = "Every Compact structure on Ashfall is gone. The work site is lost.",
                    objectives =
                    {
                        new ObjectiveDef { id = "group", text = "Put 4 or more soldiers in control group 1", target = 4,
                            hintMouse = "Press F2 to select your whole army (or drag a box), then press Ctrl+1. Press 1 to reselect them, twice to jump to them.",
                            hintTouch = "Tap Army to select every soldier, then tap Set and 1. Tap 1 to reselect them." },
                        new ObjectiveDef { id = "sentry", text = "Build a Redoubt near the gate",
                            hintMouse = "Select a Rigger, press T (Redoubt) and place it close to the gate, on its north-east side. Compact Redoubts reach further.",
                            hintTouch = "Select a Rigger, tap Redoubt and drag it close to the gate, on its north-east side." },
                        new ObjectiveDef { id = "anchors", text = "Build two Gate Anchors and link them",
                            hintMouse = "Select a Rigger, press Y (Gate Anchor) and place one near the Muster Yard. Build the second by the gate. They link when both are finished.",
                            hintTouch = "Select a Rigger, tap Gate Anchor and drag it near the Muster Yard. Build the second by the gate. They link when both are finished." },
                        new ObjectiveDef { id = "transit", text = "Send a soldier through the Gate Anchors",
                            hintMouse = "Select soldiers and press N (Transit). They walk to the nearest Gate Anchor and step out of the other one.",
                            hintTouch = "Select soldiers and tap Transit. They walk to the nearest Gate Anchor and step out of the other one." },
                        new ObjectiveDef { id = "waves", text = "Hold the gate against 3 " + Foe + " attacks",
                            hintMouse = "Keep group 1 near the gate. Attacks show on the minimap; press Space to jump to the latest alert.",
                            hintTouch = "Keep your soldiers near the gate. Attacks show on the minimap; tap it to look." },
                        new ObjectiveDef { id = "nest", text = "Clear the " + Foe + " camp to the north-east",
                            hintMouse = "Attack-move: select your army, press A, then left-click near the camp. Units fight anything they meet on the way.",
                            hintTouch = "Attack-move: select your army, then long-press the ground near the camp (or tap Attack, then the ground)." },
                    },
                },
                new MissionDef
                {
                    id = "first_light", chapter = 1, playerFaction = CompactId, enemyFaction = attacker,
                    title = "First Light", subtitle = "The gate core", mapSize = 110, build = Scenarios.BuildFirstLight,
                    story =
                        "Gate 7's core sits on a platform in the middle of the plain. The " + Foe + " are standing on it.\n\n" +
                        "Their main camp to the north-east is awake. Everything it sends goes one way: to the core.\n\n" +
                        "Mbeki can relight the gate, but the lattice only charges while Compact soldiers hold the platform. It takes time. " +
                        "Take the platform. Hold it until the gate wakes. Then find out why they want it so badly.",
                    debrief = ByAttacker(
                        "Gate 7 burns blue for the first time in eleven years. As the light came up, the Seamkin went still, then sank back into the ash. " +
                        "They never once came for the colony. Varga logs it. Mbeki says nothing for a long time.",
                        "Gate 7 burns blue for the first time in eleven years. As the light came up, the Drift broke off and scattered into the dark. " +
                        "They never once came for the colony. Varga logs it. Mbeki says nothing for a long time."),
                    defeat = "Every Compact structure on Ashfall is gone. Gate 7 stays dark.",
                    objectives =
                    {
                        new ObjectiveDef { id = "capture", text = "Take the gate core platform",
                            hintMouse = "Select your army (F2), press A and click the platform. The core is yours when your soldiers stand on it and no " + Foe + " do.",
                            hintTouch = "Tap Army, then long-press the platform to attack-move. The core is yours when your soldiers stand on it and no " + Foe + " do." },
                        new ObjectiveDef { id = "charge", text = "Hold the core while the lattice charges", target = 75,
                            hintMouse = "Keep soldiers on the platform; Riggers don't count. Charging pauses while " + Foe + " stand on it. Redoubts nearby help.",
                            hintTouch = "Keep soldiers on the platform; Riggers don't count. Charging pauses while " + Foe + " stand on it. Redoubts nearby help." },
                        new ObjectiveDef { id = "fast", text = "Relight Gate 7 within 16:00", bonus = true, timeLimit = 960f },
                    },
                },
            };
        }

        static List<MissionDef> LaterChapters()
        {
            return new List<MissionDef>
            {
                // ---------- Chapter 2: Salt and Ledger (the Drift) ----------
                new MissionDef
                {
                    id = "cold_salvage", chapter = 2, playerFaction = DriftId, enemyFaction = CompactId,
                    title = "Cold Salvage", subtitle = "The Graveyard Belt, Gate 12", mapSize = 96, build = Scenarios.BuildColdSalvage,
                    story =
                        "Gate 12 died at Quiet Hour with ships still in it. Eleven years on, the Graveyard Belt is the best scrap in the Shoals.\n\n" +
                        "Captain Rhee Aldana's fleet, the Long Tally, lives off it. Lately so does the Compact. " +
                        "They have put a salvage camp on the richest wrecks and a Redoubt in front of it.\n\n" +
                        "The Ledger, the Long Tally's old ship AI, has run the numbers. \"We can starve politely, Captain, or we can take their scrap. " +
                        "I have a column for each.\" Pike Sorensen, the youngest diver aboard, wants to see inside that camp.\n\n" +
                        "The Drift don't dig. They take.",
                    debrief = "The camp is scrap now, and scrap is the Drift's trade. In the camp office Pike found a gate log, sealed with the old " +
                              "Meridian Authority stamp. The Ledger read it twice. \"Captain. The failures didn't start at the gates. They started at the Spindle.\"",
                    defeat = "The Long Tally has nothing left moored in the Belt. The fleet pulls out, hungrier.",
                    objectives =
                    {
                        new ObjectiveDef { id = "moor", text = "Cast off the Mooring and moor it by the wrecks",
                            hintMouse = "Click the Mooring, press L (Cast Off), then M (Moor) and click open ground inside the marker. Pike's Diver is out there, so you can see the ground. It settles for 5 seconds, then works again, and your Divers can mine the wrecks beside it.",
                            hintTouch = "Tap the Mooring, tap Cast Off, then Moor, and drag it into the marker. Pike's Diver is out there, so you can see the ground. It settles for 5 seconds, then works again, and your Divers can mine the wrecks beside it." },
                        new ObjectiveDef { id = "salvage", text = "Strip 40 ore of salvage from Compact wrecks", target = 40,
                            hintMouse = "Destroy Compact units and structures. Each one you break gives back part of its cost as ore. Attack-move: press A, then left-click.",
                            hintTouch = "Destroy Compact units and structures. Each one you break gives back part of its cost as ore. Long-press the ground to attack-move." },
                        new ObjectiveDef { id = "nest", text = "Clear the Compact salvage camp",
                            hintMouse = "Destroy every Compact structure. Scrapjacks are fast, Deckhands shoot from range. Pull back if a fight runs long.",
                            hintTouch = "Destroy every Compact structure. Scrapjacks are fast, Deckhands shoot from range. Pull back if a fight runs long." },
                    },
                },

                // ---------- Chapter 3: Nine Silences (the Seamkin) ----------
                new MissionDef
                {
                    id = "under_gate_3", chapter = 3, gateCloses = true, playerFaction = SeamkinId, enemyFaction = CompactId,
                    title = "Under Gate 3", subtitle = "The Seam, beneath Gate 3", mapSize = 110, build = Scenarios.BuildUnderGate3,
                    story =
                        "Under every gate there is a fold in space. Humans call it the Seam, when they think of it at all. The Seamkin call it home.\n\n" +
                        "The Compact is rebuilding Gate 3. Each time its lattice wakes, the Seam shakes.\n\n" +
                        "The Cantor of Nine Silences is the oldest voice here, and has decided: the gate comes down. " +
                        "Vey is young, and has been learning human speech from the gate crews' radio chatter. Vey asks why. " +
                        "The Cantor answers with a song. It is the song of Quiet Hour.",
                    debrief = "Gate 3 folds in on itself and goes dark. The Seam goes quiet. Vey hears the song of Quiet Hour whole for the first time. " +
                              "Most of it is grief. Near the end is a line Vey can't place: the Seam was hurt from one point, in the middle of the ring. " +
                              "The Cantor won't say more.",
                    defeat = "The Seamkin have nothing left standing beneath Gate 3. The song stops.",
                    objectives =
                    {
                        new ObjectiveDef { id = "field", text = "Raise a Sounding Post near the gate core",
                            hintMouse = "Select a Carder, press W (Sounding Post) and place it close to the platform. Seamkin hit harder and heal inside their own fields.",
                            hintTouch = "Select a Carder, tap Sounding Post and drag it close to the platform. Seamkin hit harder and heal inside their own fields." },
                        new ObjectiveDef { id = "phase", text = "Phase a Purl into the Seam",
                            hintMouse = "Select a Purl, press F (Phase) and click a point up to 9 away. For 2.5 seconds nothing can hit it, and it can't attack.",
                            hintTouch = "Tap a Purl, tap Phase, then tap a point up to 9 away. For 2.5 seconds nothing can hit it, and it can't attack." },
                        new ObjectiveDef { id = "charge", text = "Hold the gate core while the Cantor sings it closed", target = 60,
                            hintMouse = "Keep soldiers on the platform; Carders don't count. The song pauses while Compact soldiers stand on it. Stay inside a field if you can.",
                            hintTouch = "Keep soldiers on the platform; Carders don't count. The song pauses while Compact soldiers stand on it. Stay inside a field if you can." },
                    },
                },

                // ---------- Chapter 4: Crossed Wires (the Compact, with the Drift as allies) ----------
                new MissionDef
                {
                    id = "handshake", chapter = 4, playerFaction = CompactId, enemyFaction = SeamkinId, allyFaction = DriftId,
                    enemyName = "The Unsung", allyName = "The Long Tally",
                    title = "Handshake", subtitle = "Ashfall, outside Gate 7", mapSize = 96, build = Scenarios.BuildHandshake,
                    story =
                        "Gate 7 burns again. Something keeps trying to put it out.\n\n" +
                        "Not the Seamkin of the Cantor. A splinter that left the song, and calls itself the Unsung. " +
                        "They hit Compact relays and Drift moorings alike, and they don't stop to count losses.\n\n" +
                        "So Captain Rhee Aldana has done something no Drift captain has done in eleven years. She has asked to land. " +
                        "The Long Tally is coming down beside your colony, Commander Varga, under a white beacon.\n\n" +
                        "Oren Mbeki doesn't trust it. The Ledger, on an open channel, says it doesn't trust you either. " +
                        "\"Which makes us even, Commander. Shall we begin there?\"",
                    debrief = "The Unsung pull back into the dark past the ridge. Rhee Aldana walks into your command post without her sidearm, " +
                              "which Oren notes, twice. The Ledger has opened a new column: \"Debts, mutual.\" Nobody has written anything in it yet.",
                    defeat = "Your colony is gone. The Long Tally lifts off before the Unsung reach the landing, and doesn't look back.",
                    objectives =
                    {
                        new ObjectiveDef { id = "meet", text = "Send a soldier to meet the Drift at their landing",
                            hintMouse = "Select a soldier and right-click inside the marker. The Drift are allies: they show blue on the minimap, they share what they see, and they won't fire on you.",
                            hintTouch = "Tap a soldier, then tap inside the marker. The Drift are allies: they show blue on the minimap, they share what they see, and they won't fire on you." },
                        new ObjectiveDef { id = "waves", text = "Hold the crossing with the Drift through four Unsung attacks",
                            hintMouse = "The Unsung come for the crossing between the two bases. Keep soldiers there and a Redoubt behind them. The Drift fight too, but they fight their own way.",
                            hintTouch = "The Unsung come for the crossing between the two bases. Keep soldiers there and a Redoubt behind them. The Drift fight too, but they fight their own way." },
                        new ObjectiveDef { id = "ally", text = "Keep the Long Tally's Mooring standing", bonus = true,
                            hintMouse = "If the Drift base is pressed, send help. Losing it doesn't lose the mission.",
                            hintTouch = "If the Drift base is pressed, send help. Losing it doesn't lose the mission." },
                    },
                },
                new MissionDef
                {
                    id = "borrowed_hulls", chapter = 4, playerFaction = DriftId, enemyFaction = SeamkinId, allyFaction = CompactId,
                    enemyName = "The Unsung", allyName = "Varga's Colony",
                    title = "Borrowed Hulls", subtitle = "Ashfall, the scrap flats", mapSize = 96, build = Scenarios.BuildBorrowedHulls,
                    story =
                        "The truce has lasted nine days, which the Ledger says is a record.\n\n" +
                        "North of the colony lie the scrap flats: the hulls of the first Compact landing, never stripped. " +
                        "Commander Ilse Varga has offered them to the Long Tally, and the loan of two Gate Anchors to reach them. " +
                        "Oren Mbeki set the anchors himself and has asked, politely, that the Drift not take those apart too.\n\n" +
                        "Captain Rhee Aldana has never walked through someone else's gate. Pike Sorensen has already volunteered. " +
                        "The Unsung have seen the hulls as well.",
                    debrief = "The flats are bare to the frame. The Long Tally's holds are full for the first time in a year, " +
                              "and both Gate Anchors still stand, which Oren checks twice. The Ledger logs it as a loan repaid. " +
                              "Rhee isn't sure who owes whom now. In one of the old hulls, Pike found an old Meridian Authority crate the Unsung had already opened.",
                    defeat = "Nothing of the Long Tally is left on the flats. Varga's colony closes its anchors, and its gate.",
                    objectives =
                    {
                        new ObjectiveDef { id = "transit", text = "Send a ship through the colony's Gate Anchors",
                            hintMouse = "Select soldiers and right-click one of the colony's Gate Anchors, or press N (Transit). An ally's anchors carry your units like its own.",
                            hintTouch = "Tap soldiers, then tap one of the colony's Gate Anchors, or tap Transit. An ally's anchors carry your units like its own." },
                        new ObjectiveDef { id = "moor", text = "Cast off the Mooring and moor it by the hulls",
                            hintMouse = "Click the Mooring, press L (Cast Off), then M (Moor) and click open ground inside the marker. Pike is out there, so you can see the ground.",
                            hintTouch = "Tap the Mooring, tap Cast Off, then Moor, and drag it into the marker. Pike is out there, so you can see the ground." },
                        new ObjectiveDef { id = "waves", text = "Hold the flats through three Unsung attacks",
                            hintMouse = "The Unsung come for your Mooring. Keep Deckhands near it, and send for help through the anchors if the colony can spare it.",
                            hintTouch = "The Unsung come for your Mooring. Keep Deckhands near it, and send for help through the anchors if the colony can spare it." },
                        new ObjectiveDef { id = "ally", text = "Keep the colony's Gatehouse standing", bonus = true,
                            hintMouse = "The Unsung may go for the colony too. Losing it doesn't lose the mission.",
                            hintTouch = "The Unsung may go for the colony too. Losing it doesn't lose the mission." },
                    },
                },
                new MissionDef
                {
                    id = "crossed_wires", chapter = 4, playerFaction = CompactId, enemyFaction = SeamkinId, allyFaction = DriftId,
                    enemyName = "The Unsung", allyName = "The Long Tally",
                    title = "Crossed Wires", subtitle = "Ashfall, the Unsung hold", mapSize = 110, build = Scenarios.BuildCrossedWires,
                    story =
                        "The Unsung have a home on Ashfall after all: a Quietfold in the north-east, ringed by Sounding Posts. " +
                        "Inside that ring they heal as fast as anyone can hurt them.\n\n" +
                        "Commander Ilse Varga and Captain Rhee Aldana have agreed on one thing: it comes down, together. " +
                        "Break the posts and the field goes quiet. Then the fold.\n\n" +
                        "Oren Mbeki says it is the first plan he has liked in weeks. The Ledger says it has noticed the Long Tally's guns " +
                        "are pointed at the Unsung, \"for now\", and would like that in writing.",
                    debrief = "The Quietfold closes and the Unsung scatter into the Seam. In the wreck of the fold, Pike finds a Compact gate log, " +
                              "the same Meridian Authority seal as the one from the Graveyard Belt, and hands it to Rhee, not to Varga. " +
                              "Varga sees. The Ledger closes the column marked \"Debts, mutual\" and opens one marked \"Questions\". " +
                              "The truce holds the night. Nobody on Ashfall sleeps.",
                    defeat = "The colony falls under the Unsung field. The Long Tally takes what it can carry and leaves you to the dark.",
                    objectives =
                    {
                        new ObjectiveDef { id = "posts", text = "Break the three Sounding Posts around the Unsung hold", target = 3,
                            hintMouse = "Seamkin hit harder and heal inside their fields. The posts are the field's edges: attack-move onto one (A, then left-click) with a big group, then the next.",
                            hintTouch = "Seamkin hit harder and heal inside their fields. The posts are the field's edges: long-press one to attack-move with a big group, then the next." },
                        new ObjectiveDef { id = "stronghold", text = "Bring down the Quietfold",
                            hintMouse = "With the posts down, the fold has only its own field. Bring the Drift with you: they hit hard and leave fast.",
                            hintTouch = "With the posts down, the fold has only its own field. Bring the Drift with you: they hit hard and leave fast." },
                        new ObjectiveDef { id = "ally", text = "Keep the Long Tally's Mooring standing", bonus = true,
                            hintMouse = "The Unsung will raid the Drift landing too. Losing it doesn't lose the mission.",
                            hintTouch = "The Unsung will raid the Drift landing too. Losing it doesn't lose the mission." },
                    },
                },
            };
        }

        /// <summary>
        /// The mission as a match against <paramref name="enemyId"/> should read: chapter 1 rebuilt against an attacker
        /// other than the switch's (an old save played against the Drift) gets that attacker's text. Otherwise the listed mission.
        /// </summary>
        public static MissionDef MissionFor(int index, string enemyId)
        {
            var m = Missions[index];
            if (m.chapter != 1 || enemyId == null || enemyId == m.enemyFaction || (enemyId != SeamkinId && enemyId != DriftId)) return m;
            return ChapterOne(enemyId)[index];
        }

        /// <summary>The Campaign screen's note: the last chapter finished, or that every chapter is done.</summary>
        public static string ProgressNote(CampaignProgress p)
        {
            if (p.CampaignComplete) return "Every chapter so far is complete. Replay any mission to beat your best time.";
            for (int c = Chapters.Count; c >= 1; c--)
                if (p.ChapterComplete(c))
                    return "Chapter " + c + " complete." + (c == 1 ? " Gate 7 is lit." : c == 2 ? " The gate log points at the Spindle." : "") +
                           (Chapter(c + 1) != null && Chapter(c + 1).Playable ? " Chapter " + (c + 1) + " is open." : "");
            return "";
        }

        public static int IndexOf(string id) => Missions.FindIndex(m => m.id == id);

        /// <summary>The chapter with this number (1-based), or null.</summary>
        public static ChapterDef Chapter(int number) => Chapters.Find(c => c.number == number);

        /// <summary>True for the last mission of its chapter.</summary>
        /// <summary>
        /// Missions that are out: the base game plus every monthly drop whose date has passed. Drops are appended in
        /// release order (ContentDrops.Validate), so the released missions are always the first ones in the list.
        /// </summary>
        public static int ReleasedCount
        {
            get
            {
                int n = 0;
                while (n < Missions.Count && ContentDrops.IsReleased(Missions[n])) n++;
                return n;
            }
        }

        public static bool IsReleased(int index) => index >= 0 && index < ReleasedCount;

        public static bool IsLastInChapter(int index) =>
            index >= 0 && index < Missions.Count && (index + 1 >= ReleasedCount || Missions[index + 1].chapter != Missions[index].chapter);

        /// <summary>Where a mission sits in its chapter: (1-based position, missions in the chapter).</summary>
        public static (int position, int count) PlaceInChapter(int index)
        {
            int chapter = Missions[index].chapter, pos = 0, count = 0;
            for (int i = 0, n = ReleasedCount; i < n; i++)
            {
                if (Missions[i].chapter != chapter) continue;
                count++;
                if (i <= index) pos++;
            }
            return (pos, count);
        }
    }
}
