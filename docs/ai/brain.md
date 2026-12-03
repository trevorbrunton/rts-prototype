# AI brain upgrade (phase H)

Phase H of the [training plan](https://claude.ai/artifact/4LP8VuNkdGWaAwMBXHvEGG) layers the computer opponent the way shipped games do: a scoring layer picks goals, squads carry them out, and everything is visible. Every step is opt-in and off by default, so balance baselines and campaign missions play exactly as before.

Several patterns come from two of our other codebases ([Borrowing from aava and sql-graph](https://claude.ai/artifact/EwDWN23VzWG9z2NgZw3C9t)): explained decisions with the options they beat, filters before scores, weight presets, stability rules against dithering, and a confidence label from the top score and the gap to second.

## H1: brain log and dev overlay

Each `AIController` has a `BrainLog` (`Assets/Game/Scripts/AI/BrainLog.cs`):

- **Decisions.** The last 48 decisions, each with the time, the topic, what was chosen, why, and the options it beat with their reasons. Topics so far: `launch`, `retreat`, `defend` (a defence starts, or the attack is recalled), `raid`, `expand`, `research`, and from H2 on `strategy`.
- **Live board.** One line per topic about what the AI is weighing right now, for example `launch: hold: power 80 vs known 120, supply 14/16, idle 20/75s` or `target: Hub 0.82 over Foundry 0.41` (rivals).
- **Counts by topic** for the whole match.

Recording only reads the AI's state. It draws no random numbers and changes no decision, so a match plays the same with it on or off. Every call site checks `brain.Enabled` before building any text, so a disabled log costs nothing on the phone.

**Overlay.** In the editor and development builds, **F7** shows what each computer player is weighing and its last eight decisions. Showing it switches recording on for the match.

**Self-play.** `-rts-brain` (or `BRAIN=1 tools/selfplay.sh ...`) records both sides and logs one line per match:

```
RTS aitest brain: seed=3 p0 decisions=14 defend:2 expand:2 launch:4 research:4 retreat:2 last=9:41_launch:_attack_at_Hub | p1 ...
```

Matches are deterministic by seed, so the log is also the replay: rerun the seed with `-rts-brain -rts-trace 10` to step through any moment of a match.

## H2: utility strategy layer

`strategyLayer` (an `AIProfile` switch, off by default) makes the AI pick one of six stances each think and act on it (`AI/StrategyLayer.cs`, `AI/AIController.Brain.cs`):

| Stance | Ruled out when | Scored on | What it does |
| --- | --- | --- | --- |
| Defend | no attack at home | how big the attack is | Always wins while attacked at home, for every preset: attack, expand and raid are ruled out and the rest count half |
| Attack | locked (first attack time, retreat lock, cooldown), or under `moveOutMinSupply` | odds (power edge, or the fight predictor's chance) x army size (or boredom after idling); a maxed-out army, or one past `moveOutSupply`, counts full odds and goes whatever the odds, as the classic AI does | Launches the attack (looking first on old news, as before) |
| Expand | a base on the way, at the base cap, too early, no free site, main base adrift | saturation or ore bank x safety | Starts the next base (replaces `ExpansionPlanner.ShouldExpand`) |
| Tech | nothing left, no free research structure, too early | bank x safety | Holds production back for research (as `prioritiseResearch`) |
| Raid | doesn't raid (only Hard sets `harass`, so Easy and Normal never raid, as before), a raid is out, too early, too few raiders, enemy base unknown | time since the last raid | Sends the raid (replaces the raid timer) |
| Build up | never | stronger when behind | Nothing leaves; the army gathers |

How it is built, after aava's carer matcher:

- **Filters before scores.** A stance that can't happen scores 0 and carries the reason, which the brain log shows.
- **Weight presets.** Every AI uses the same considerations; a rival differs only by six weights (`StrategyPreset`: classic even, Unsung attack-heavy, Dane tech and build-up, Rhee raids and expands). Self-play search can tune six numbers per rival.
- **No dithering.** `StanceKeeper` keeps the held stance unless a new one beats it by `stanceSwitchMargin` (0.1) and the held one has lasted `stanceCommitSeconds` (15 s). A stance that becomes impossible is left at once, and defending is never delayed.
- **Confidence.** High when the top score is over 0.75 and leads the second by over 0.10, low under 0.5, else medium. Logged with every stance change; H6 will use it for telegraphing.

The classic launch rules, ratio tests and raid timer are bypassed while the layer is on. The army's fight and retreat logic, micro, production and scouting are unchanged.

## H5: fight predictor

`fightPredictor` (off by default) replaces power ratios with odds (`AI/FightPredictor.cs`). A unit's power is already sqrt(hp x dps), so a side's summed power squared is its strength under Lanchester's square law. The chance of winning is a logistic curve over the log of the power ratio: 50% when even, 67% at 1.2x, 83% at 1.5x, 94% at 2x. Stale news of the enemy army (older than the profile's intel freshness) counts their side up to 30% stronger.

| Where | Classic | With the predictor |
| --- | --- | --- |
| Ready to attack | power >= known enemy x `attackPowerRatio` | chance >= `predictCommit` (0.6) |
| Attack force retreats | power < enemy x `retreatRatio` | chance < `predictRetreat` (0.25; lower for the Drift's salvage) |
| Between the two | keeps pushing to the next target | **holds**: fights where it stands, picks no new target, stragglers close up, reinforcements still join; after 20 s it retreats below 50% or pushes on |
| No enemy near the attack | pushes on | pushes on (even if the group is strung out) |
| Flank group | ratio test | same retreat bar |
| Strategy layer's attack odds | power edge curve | the chance |

The overlay's `fight` line shows the call, the chance and the share of the army expected to survive a win (sqrt(1 - (theirs/ours)^2)).

## Turning them on

```
# tuning file (tools/tune, -rts-tuning, TUNING=...)
ai.all.strategyLayer = 1
ai.all.fightPredictor = 1
slot0.predictCommit = 0.65
```

Keys take the `ai.all.`, `ai.<difficulty>.` or `slotN.` prefix; a bare `ai.<field>` is refused.

```sh
TUNING=brain.txt BRAIN=1 RIVAL0=dane tools/selfplay.sh brain-dane 10
```

Both are tuned in training round T3 (plan v2.2). Until then nothing ships with them on.

## Not yet

- H3 squads with jobs (the regret-ordered job allocator from aava's roster builder goes here), H4 signature plans, H6 telegraphing, H7 league search follow the plan.
- A "contest objective" stance. The first skirmish objective, the Seam Surge node ([docs/selfplay/seam-surge.md](../selfplay/seam-surge.md)), is held by the home army while it gathers, for every AI, so it needs no stance yet.
- Shared flow fields for squads (sql-graph's bounded search) are queued with H3.
