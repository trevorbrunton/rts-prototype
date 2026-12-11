# LLM tuning loop

Self-play tells us what is out of balance. This loop asks a model for tweaks, tests each one on the same seeds as the unchanged game, and keeps only the ones that measurably help.

## A round

`tools/tune.sh round --round N --phase balance|ai|exploit --provider claude-cli|anthropic|replay:FILE --budget 6`

1. **Baseline.** 360 matches (every faction pairing × every difficulty pairing × 20) with everything accepted so far in force (`accepted.tuning`).
2. **Proposals.** The model gets the baseline report, the numbers in force (compiled values with `accepted.tuning` applied), the phase's goal, every key it may change (`catalog.txt`, written by the player), and what earlier rounds tried. It returns about 20 proposals of 1 to 3 changes each. Unknown keys, wrong-phase keys, jumps over 35%, fractional whole numbers and duplicates are refused before any match is played.
3. **Screen.** Each proposal plays about 40 Normal-vs-Normal matches over every faction pairing, on the same seeds and perturbations as a baseline screen. Positive gains are ranked.
4. **Confirm.** The best 3 are played again on more seeds (never the screen's), paired with the baseline, and count only if at least 95% of the planned matches finished: a full 360 for balance; three times the screen head to head for AI and exploits (and, for AI tweaks that win, a full 360 to check balance and the difficulty order).
5. **Accept.** A tweak is accepted only if it improved on the same seeds with p < 0.05 (sign test on the matches whose result changed), no difficulty pairing fell more than 5 points below min(60%, the baseline's rate), no match threw an exception, and (balance) the faction furthest from 50% moved toward it. The report says which check a rejected tweak failed. Non-overlapping accepted tweaks are combined if a combined full run is at least as good as the best alone.
   If the model call fails (refusal, budget, unreadable reply), the round still writes its report with the baseline and stops. A proposal the game refuses while playing is dropped, not the round.
6. **Report.** `round-N.md` and `round-N.json` here; `accepted.tuning` grows. Accepted tweaks still have to be ported into `Defs.cs` / `AIProfile.cs` in a normal PR.

`tools/tune.sh estimate --phase balance` prints the worst-case match count and Mac time first. At 6 matches at once a balance round is up to about 2,700 matches (about 5 hours); `--confirm 2` and `--par 8` bring it to about 3. AI rounds cost more because winning AI tweaks get a full run too. The budget caps the model's cost per round: no call starts once spending reaches it, `claude-cli` passes what is left as `--max-budget-usd`, and the `anthropic` provider limits each reply's length so a full-length reply fits in what is left (the prompt's size is estimated, so treat it as a close cap, not an exact one). Failed and refused calls still count.

### Phases (from the plan)

- **Rounds 1-2, balance.** Unit, structure and faction numbers. Judged on the faction furthest from 50% in mirror-difficulty matches.
- **Rounds 3-4, AI behaviour.** `ai.<difficulty>.*` profile numbers. Screened head to head: one tweaked AI against the unchanged one at the same difficulty.
  - Screens are 80 matches by default in this phase (40 in the others): T3's 42-match screens were too coarse to show AI tweaks.
  - To tune the AI brain, pass `--base docs/selfplay/tuning/t3-base.tuning` (strategy layer and fight predictor on). A base is in force under every match but is never written to `accepted.tuning`, so nothing in it is ported by mistake.
  - While a difficulty's `strategyLayer` is on, its `moveOutRatio` and `pushWindow` are left out of the catalogue the model sees and refused if proposed (the stance decides the launch); while `fightPredictor` is on, `retreatRatio` is (the predicted odds decide retreats). The switches themselves are left out too. The stance tilts `stanceBuildUp`, `stanceAttack`, `stanceExpand`, `stanceTech` and `stanceRaid` (1 = as the preset has it) are the strategy layer's own numbers.
- **Rounds 5-6, exploiter.** The model plays against the game: rush and cheese builds as `slot0.*` overrides of the Normal profile, against the unchanged Normal AI. Slot lines are applied after the sampled opening and personality, so a build plays as written. Builds that win more than half go into `exploits.json`; every later round replays them against the game as it then is, so the third stop criterion tracks fixes.

### Stop criteria

Every report checks them: no faction above 55% in mirror-difficulty matches; each higher difficulty beats each lower one at least 60% of the time; no exploit beats Normal more than 70%. If round 3 isn't moving these numbers, rethink the approach before spending more.

## Balance search

`tools/tune.sh balance --dials key:lo:hi,...` searches a few balance numbers for values that bring every faction matchup to a win-rate target, with a Gaussian-process model and Expected Improvement. See [balance.md](balance.md).

## Perturbations (domain randomisation)

`-rts-perturb` on the player (and `PERTURB=` for `tools/selfplay.sh`, `--perturb` for the loop). Everything is drawn from each match's seed, a separate random stream per part, so a tweak and its baseline meet exactly the same variations. With perturbations off, a match is identical to one played before this harness existed.

| Part | What changes |
|---|---|
| `map` | 0-4 extra rocks, each with its mirrored twin, at least 13 cells from every base site, never cutting a site off |
| `starts` | the two slots swap corners half the time (separates slot bias from map bias) |
| `resources` | starting ore 30-90 per side; ore crystals at each base site pair ×0.9-1.1 (mains) or ×0.75-1.25 (expansions), alike for both sides' copies (flux vents unchanged) |
| `noise` | human-like slips per side, one sloppiness level 0-1: up to 1.5 s extra reaction time, misclicked attack orders (up to 25%, within 4 cells), skipped micro and abilities (up to 40% of decisions), forgotten workers (up to 30%) |
| `builds` | an opening per side from a pool: standard, fast-expand, two-rax, tech, turtle |
| `personality` | aggression, risk and patience dials per side, each -1..1 (`-rts-personality0 A,R,P` to set them, e.g. for a named commander) |
| `jitter` | every unit and structure stat ±5% per faction per match (training only) |
| `events` | 0-2 mid-match events that hit both sides alike: windfall, depletion, reinforcements. `-rts-events windfall@0` forces one as a mutator |

Presets: `eval` is map, starts, resources, noise, builds and personality (the game's own rules); `train` adds jitter and events. The loop uses `eval` by default. The result line gains a `| var ...` part listing what each match got.

## Tuning overrides

`-rts-tuning FILE` (and `TUNING=` for `tools/selfplay.sh`): one change per line, `key = value` or `key *= factor`. Keys: `drift.salvageShare`, `drift.deckhand.hp`, `seamkin.purl.ability.cooldown`, `ai.normal.attackPowerRatio` (or `ai.all.`), `slot0.firstAttackTime` (one seat only, applied after the sampled opening and personality: exploit builds), `seat0.firstAttackTime` (one seat only, in the shared position: AI tweaks screened head to head exactly as they would be accepted). Unknown keys stop the run with `RTS aitest error:`; they are never ignored. `-rts-tuning-catalog FILE` writes every key with its value and type.

## Providers

- `claude-cli`: the Claude Code CLI on this Mac (`claude -p`, structured output, restricted tools, the round's remaining budget passed as `--max-budget-usd`). Uses the signed-in Claude account.
- `anthropic`: the Anthropic API with the official SDK (`pip install -U anthropic`), Claude Opus 5.5 by default, structured output, server-side fallback on refusals. Needs `ANTHROPIC_API_KEY` or `ant auth login`.
- `replay:FILE`: a saved reply, no model call (tests, re-running a round).

## Tests

`python3 -m unittest discover -s tools -p 'test_*.py'` (the loop, with a fake game and a fake model) and the EditMode tests in `SelfPlayVariationTests.cs` (perturbations and overrides).
