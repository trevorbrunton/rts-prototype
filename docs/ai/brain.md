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

## Not yet

- H2 utility strategy layer and H5 fight predictor (next two PRs).
- H3 squads, H4 signature plans, H6 telegraphing, H7 league search follow the plan.
