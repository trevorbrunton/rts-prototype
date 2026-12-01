using System.Collections.Generic;

namespace RTS
{
    /// <summary>One campaign mission's briefing text and objectives. The map and the objective conditions live in MissionDirector.</summary>
    public class MissionDef
    {
        public string id, title, subtitle, story, debrief;
        public List<ObjectiveDef> objectives = new List<ObjectiveDef>();
        /// <summary>Square map size in cells.</summary>
        public int mapSize = 96;
        /// <summary>Builds the map, bases and enemies (player, enemy) and returns the gate prop if the mission has one.</summary>
        public System.Func<GameManager, World, Player, Player, GateProp> build;
    }

    /// <summary>
    /// Chapter 1, "First Light": three missions on the shard Ashfall that teach the game.
    /// The player always commands the Compact. The enemy is played by the Drift for now: in the story outline
    /// (docs/story/outline.md) chapter 1's attackers are the Seamkin, who take over once that faction exists.
    /// The texts already carry the outline's clue (the attackers go for the gate, never the colony).
    /// Objective ids ("habitat", "barracks", "troopers", "sentry") are saved by name and kept from before the rename.
    /// </summary>
    public static class CampaignDefs
    {
        public const string ChapterTitle = "Chapter 1: First Light";

        public static readonly List<MissionDef> Missions = new List<MissionDef>
        {
            new MissionDef
            {
                id = "landfall", title = "Landfall", subtitle = "Ashfall, outside Gate 7", mapSize = 80, build = Scenarios.BuildLandfall,
                story =
                    "Eleven years ago, on Quiet Hour, the Meridian ring of twenty-four jump-gates shattered in forty-one minutes. " +
                    "Every world it joined became an island. Commander Ilse Varga lost her brother that night. She was a gate engineer then.\n\n" +
                    "Now the Compact has sent her to Ashfall, a dead shard where Gate 7 still stands, cold. " +
                    "Her old mentor, Gatewright Oren Mbeki, believes its lattice can be woken. First the expedition needs a foothold: " +
                    "ore for building, flux to feed the lattice, and people to guard it.",
                debrief = "The camp is up and the first Pickets are drilling on the ash. Mbeki has his scaffolds on the gate.",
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
                        hintMouse = "Right-click a green flux vent with a Rigger selected. Flux feeds the lattice and heavy machines.",
                        hintTouch = "Tap a green flux vent with a Rigger selected. Flux feeds the lattice and heavy machines." },
                    new ObjectiveDef { id = "habitat", text = "Build a Bunkhouse",
                        hintMouse = "Select a Rigger, press W (or click Bunkhouse on the command card), then click open ground. The Rigger must stay until it's done.",
                        hintTouch = "Select a Rigger, tap Bunkhouse on the command card, drag the outline to open ground and lift your finger." },
                    new ObjectiveDef { id = "barracks", text = "Build a Muster Yard",
                        hintMouse = "Select a Rigger, press E (Muster Yard), then click open ground. Bunkhouses add supply; every unit needs some.",
                        hintTouch = "Select a Rigger, tap Muster Yard, drag the outline into place and lift. Bunkhouses add supply; every unit needs some." },
                    new ObjectiveDef { id = "troopers", text = "Train 3 Pickets", target = 3,
                        hintMouse = "Click the Muster Yard and press Q (Picket) three times. Right-click the ground to set a rally point.",
                        hintTouch = "Tap the Muster Yard and tap Picket three times. Tap the ground to set a rally point." },
                },
            },
            new MissionDef
            {
                id = "hold_the_line", title = "Hold the Line", subtitle = "Gate 7 work site", mapSize = 96, build = Scenarios.BuildHoldTheLine,
                story =
                    "Mbeki's crews have run the first lattice threads through Gate 7, and the gate has started to hum. " +
                    "Someone out on the plain heard it.\n\n" +
                    "Drift raiders, nomad crews in scrap-built craft who strip anything left unguarded, are coming up the ash. " +
                    "Varga's scouts report their camp to the north-east. Organise the Pickets, put a Redoubt on the approach, " +
                    "hold the work site, then clear the camp out.",
                debrief = "The raiders' camp is cleared. Mbeki noticed something odd: the raids went for the gate scaffolds every time. Not one of them turned toward the camp.",
                objectives =
                {
                    new ObjectiveDef { id = "group", text = "Put 4 or more soldiers in control group 1", target = 4,
                        hintMouse = "Press F2 to select your whole army (or drag a box), then press Ctrl+1. Press 1 to reselect them, twice to jump to them.",
                        hintTouch = "Tap Army to select every soldier, then tap Set and 1. Tap 1 to reselect them." },
                    new ObjectiveDef { id = "sentry", text = "Build a Redoubt near the gate",
                        hintMouse = "Select a Rigger, press T (Redoubt) and place it close to the gate, on its north-east side. Compact Redoubts reach further.",
                        hintTouch = "Select a Rigger, tap Redoubt and drag it close to the gate, on its north-east side." },
                    new ObjectiveDef { id = "waves", text = "Hold the gate against 3 Drift raids",
                        hintMouse = "Keep group 1 near the gate. Raids show on the minimap; press Space to jump to the latest alert.",
                        hintTouch = "Keep your soldiers near the gate. Raids show on the minimap; tap it to look." },
                    new ObjectiveDef { id = "nest", text = "Destroy the Drift camp to the north-east",
                        hintMouse = "Attack-move: select your army, press A, then left-click near the camp. Units fight anything they meet on the way.",
                        hintTouch = "Attack-move: select your army, then long-press the ground near the camp (or tap Attack, then the ground)." },
                },
            },
            new MissionDef
            {
                id = "first_light", title = "First Light", subtitle = "The gate core", mapSize = 110, build = Scenarios.BuildFirstLight,
                story =
                    "Gate 7's core sits on a platform in the middle of the plain, and the Drift have taken it. " +
                    "Their main camp to the north-east is awake now, and its raids all go one way: toward the core.\n\n" +
                    "Mbeki can relight the gate, but the lattice needs time to charge, and it only charges while Compact hands are on the core. " +
                    "Take the platform, hold it until the gate wakes, and find out why the raiders want it so badly.",
                debrief = "Gate 7 burns blue for the first time in eleven years. As the light came up, the Drift broke off and scattered into the dark. They never once went for the colony. Varga wants to know why.",
                objectives =
                {
                    new ObjectiveDef { id = "capture", text = "Take the gate core platform",
                        hintMouse = "Select your army (F2), press A and click the platform. The core is yours when your soldiers stand on it and no Drift do.",
                        hintTouch = "Tap Army, then long-press the platform to attack-move. The core is yours when your soldiers stand on it and no Drift do." },
                    new ObjectiveDef { id = "charge", text = "Hold the core while the lattice charges", target = 75,
                        hintMouse = "Keep soldiers on the platform; workers don't count. Charging pauses while Drift stand on it. Redoubts nearby help.",
                        hintTouch = "Keep soldiers on the platform; workers don't count. Charging pauses while Drift stand on it. Redoubts nearby help." },
                    new ObjectiveDef { id = "fast", text = "Relight Gate 7 within 16:00", bonus = true, timeLimit = 960f },
                },
            },
        };

        public static int IndexOf(string id) => Missions.FindIndex(m => m.id == id);
    }
}
