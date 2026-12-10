# Self-play round support-1: support units (10 Dec 2026)

360 matches at c473894 on Mousey (`FIGHTS=1`), the first round with the Fettler, Bosun and Chorister. Full data: `support-1-data.md` on Mousey (`~/Projects/rts-test-9ajuqj/docs/selfplay/`).

## Balance: inside the band
Mirror difficulty, decided matches: Compact 47%, Drift 51%, Seamkin 52% (fights-1 before the support units: 48 / 50 / 52). All inside the 45 to 55% band.
Pairings at mirror difficulty: Compact 53-47 Drift, Compact 41-59 Seamkin, Drift 55-45 Seamkin. Slot 0 won 45% (fights-1: 44%). The higher difficulty won 177 of 180 cross matches.

## The AI uses them, but casts two of the abilities rarely
Each side trains 3 to 4 of its support unit (more in wins than losses for every faction). Ability uses per side: All Hands (Bosun) 4.9, Overhaul (Fettler) 1.3, Swell (Chorister) 0.7.
Support units keep clear of the front, so three hurt units (Overhaul) or three allies plus two foes (Swell) inside the radius rarely happen; Swell also needs a field.
Change after this round: Overhaul at two hurt, Swell at two near and one foe. A second round (support-2) checks that balance stays in the band.

## Fight predictor
With committed power the held-out accuracy fell from 93.0% (fights-1) to 90.8%, plausibly because unarmed support units add power but don't shoot. The fitted Steep 2.60 has slightly lower log loss than the shipped 4 (0.250 vs 0.259) but a worse Brier score (0.077 vs 0.074): still no case to change it. The square law still beats the linear one (0.103 vs 0.206).
