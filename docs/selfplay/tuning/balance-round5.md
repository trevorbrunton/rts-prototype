# Balance search, round 5 (4 Dec 2026)

The first real run of `tools/tune.sh balance` (build plan item A) on main 0f18949, on the Mac.

- **Dials:**
  - `seamkin.purl.bonusDamage:2:6:1`
  - `seamkin.purl.ore:60:90`
  - `seamkin.thrum.hp:40:60`
  - `compact.picket.ore:40:55`

  Compact Picket cost was added because the randomised baseline had Compact at 62%.
- **Run settings:** target.json (every pair 50% ±10 at easy, normal and hard mirrors), `--par 8 --hours 5.5 --check-seed 92000`, perturb eval, no accepted.tuning.
- **Run:** 01:18 to 07:50 AEDT, 6.5 h. 48 settings, 0 shortfalls, 0 exceptions, every check cell 40/40.

## Result: keep the shipped values

The model's best setting was Purl bonus 5, Purl 75 ore, Thrum 53 hp and Picket 42 ore. **It failed the check on fresh seeds:**
- loss 0.0047, against 0.0014 for the shipped values
- Compact beat Drift 75% on Hard (interval 62-84%, outside the band)

The shipped values' interval overlapped the band in every cell. On the stricter measured-rate test, only drift-seamkin on Normal (67.5%) was outside.

| Cell | Shipped | Best |
|---|---|---|
| compact-drift easy | 45.0% | 50.0% |
| compact-seamkin easy | 47.5% | 61.3% |
| drift-seamkin easy | 57.5% | 60.0% |
| compact-drift normal | 50.0% | 60.0% |
| compact-seamkin normal | 55.0% | 57.5% |
| drift-seamkin normal | 67.5% | 60.0% |
| compact-drift hard | 60.0% | 75.0% |
| compact-seamkin hard | 45.0% | 40.0% |
| drift-seamkin hard | 55.0% | 50.0% |

## Lessons

- The search spent its last 10 settings on 5/(74-76)/53/(41-42) at 8-10 matches per cell, with losses from 0.006 to 0.050. At that sample size the noise is as large as the differences it was chasing.
- The final check on the same fresh seeds for both settings is what caught it. Keep it.
- When the shipped values are already near the target, the next search should use more matches per setting (`--min-matches 12`) and fewer dials.

The raw report, best.tuning and state.json are on the Mac in `~/projects/rts-balance5/docs/selfplay/tuning/balance-round5/`.
