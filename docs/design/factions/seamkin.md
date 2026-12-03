# The Seamkin

## Fantasy

A non-human species that lives inside the Seam, the folded space the gates pass through. Every lit gate tears their home, so they want gate travel stopped and the gates quiet. They are a people, with an elder (the Cantor of Nine Silences), a young one learning human speech (Vey) and an extremist splinter (the Unsung). They hold territory with resonance fields and are at their best inside them.

Tone: patient, strange and sad. They are an answer to the story's mystery, not monsters.

## How it earns

- **Economy.** Carders comb debris from nodes like every faction's workers, and the Quietfold takes the drop-off. The Seamkin's edge is the field. Sounding Posts used to make 0.2 ore a second from a debris pool of 300; balance round 5 (docs/selfplay/round-5.md) set that to 0.
- **Trait.** Inside their fields (Quietfold radius 11, Sounding Post radius 8) they deal 25% more damage and regenerate 1.5% a second. Outside, that bonus stops and their slightly lower base stats show.
- **Power: Resonance.** Earned by holding ground: 0.5 per field structure per second. Spent on **Hush**, a 3.5 s stun in a radius of 4 after 0.3 s.
- **Keystones.** Tier 2: Still Point (Knells reach 1.5 further) or Spinning Hall (Carders bring back 10% more). Tier 3: Hollow Bell (8% more damage) or Swift Thread (8% faster).

## Kit as built

- **Units:** Carder (worker, Darning), Thrum (light, Dissonance), Purl (raider, Phase, the signature: vanishes into the Seam, cannot be targeted or attack, and comes out elsewhere), Bourdon (heavy, Toll).
- **Buildings:** Quietfold, Sounding Post, Tenter, Belfry, Knell.
- **Commander:** the Cantor of Nine Silences, Undertone.
- **Upgrades:** Keener Pitch, Close Weave.
- **Weakness:** weaker outside their fields.

## Not built yet

From the story outline: lit gates damaging the Seamkin, and collapsing a gate for a power surge. Both need match-level gates.

## What it never does

- **No hive mind, no swarm, no psionics.** Each Seamkin is a person. Units are few and deliberate, not cheap and endless. Nothing reads minds or controls enemy units.
- Never spreads ground cover that buildings must sit on. Fields are areas around buildings, not a carpet.
- Never earns power from killing. Resonance comes from fields standing, so a Seamkin player wins by holding, not by trading.
- Never fights at full strength away from its fields. A drop that lets them carry their field bonus into the open breaks the faction.
- Never treated as pure evil in the story. Even the Unsung have a reason.

## Naming rules

- Music and cloth. Sound words (Thrum, Bourdon, Toll, Knell, Belfry, Keener Pitch, Dissonance) and textile words (Carder, Purl, Tenter, Darning, Close Weave, Swift Thread).
- Quiet over loud: names suggest stillness and hush (Quietfold, Still Point, Hush).
- Borrowed terms are banned, including creep, warp, blink, psi, brood, hive, overmind, nexus, pylon, swarm and queen. The full list is in `SeamkinTests.SeamkinNamesAvoidBorrowedTerms`, which checks unit, building, ability, upgrade, keystone, commander and power text. Add a term to the test when a new near miss turns up.
- No names from the checked games, and no "void", "shadow" or "dark" clichés.
