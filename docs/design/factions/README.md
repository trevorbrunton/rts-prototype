# Faction charter

One page per faction: [the Compact](compact.md), [the Drift](drift.md) and [the Seamkin](seamkin.md). Each page says what the faction is about, how it earns, what it never does, and how its things are named. The pages describe the game as built on `main`, including the keystones (the tier 2 and tier 3 picks) and the faction powers. Where the story outline promises something the build doesn't have yet, the page says so under "Not built yet".

The story itself lives in [docs/story/outline.md](../../story/outline.md) and [docs/story/names.md](../../story/names.md). This charter is narrower: it is the test a new unit, building, mission or commander has to pass before it ships.

## Checking a monthly drop

Every drop in the [live game plan](../live-ops.md) gets checked against the page of each faction it touches, before it is merged by the 25th. For each new thing, answer four questions in the PR:

1. **Fantasy.** Would a player who knows the faction guess this belongs to it? If it would fit another faction just as well, rework it.
2. **Earning.** Does it pay into the faction's own way of earning (its trait, its edge on the shared economy and its power currency)? A new thing may lean on that way of earning. It must not add a second, unrelated one.
3. **Never list.** Does it break anything on the faction's "never does" list? If it does, it does not ship, or the charter is changed first in its own PR with Trevor's yes.
4. **Names.** Does each new name follow the faction's naming rules and the shared checks below?

## Shared rules for all three factions

- **One shared economy, three different edges.** Every faction's workers gather ore and flux from nodes and carry it to a drop-off. What differs is the edge on top: the Compact holds ground, the Drift salvages kills, the Seamkin grow fields.
- **Small, readable edges.** A keystone, ship, crew or doctrine perk is 10% or less, or one flat step such as turret range +1.5 or one extra soldier. Stacked ship and crew perks are held to 10% in total. Gauntlet boons are a separate run-based mode and may go further (Keen Eyes is +15% sight). A drop that wants a bigger number in the main game needs a self-play balance round first.
- **Keystones follow one template.** Tier 2 offers Fortress (turret +1.5 range) or Logistics (workers bring back 10% more). Tier 3 offers Arsenal (+8% damage) or Mobility (+8% speed). The player picks one at each tier. A drop adds flavour and names, not a fifth slot.
- **Powers follow one template.** Each faction earns its own currency, capped at 300, and spends it on one area power. It costs 100, then 1.5 times more per use, up to 300.
- **Every faction can lose.** Each page lists the faction's weakness. A drop may soften it for one mission, never for good.
- **Names are checked** against StarCraft, Warcraft, Command and Conquer, Age of Empires, Halo, Warhammer 40k, Supreme Commander, Homeworld, Stellaris, Mass Effect, Gears of War, Destiny and Overwatch, as in [names.md](../../story/names.md). Plain English words are fine. A distinctive coined term or a famous unit or hero name is not. A mechanic that copies another game's signature (a Nydus-style tunnel, Terran lift-off) needs its own shape and its own name.
- **Tests cover part of this.** `FactionTests.RetiredNamesAreGoneFromTheFactions` and `RetiredNamesAreGoneFromTheCampaignText` keep retired names out of faction, unit, building, ability and upgrade text and campaign text ("Anchor" is only allowed inside "Gate Anchor"). `SeamkinTests.SeamkinNamesAvoidBorrowedTerms` does the same for Seamkin borrowed terms. Neither checks keystone, commander or power names yet, so check those by hand.

## Known gaps on `main`

- The Compact keystone **Bastion** is a retired name (an Overwatch hero, see names.md) that slipped in because the tests don't read keystones. It should be renamed and the tests extended.
- The Drift's Cast Off button says "lift off" in its subtitle and tooltip. The ability name is fine; that wording echoes Terran lift-off and should change.
