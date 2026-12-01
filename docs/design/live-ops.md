# Live game plan: subscription, weekly and monthly content, leaderboards, playtest tracking

This note turns the SC2 research report's lessons (section 5) and Trevor's decisions (section 6, approved 2 December 2026) into rules for the game. Some parts are built. Others are designs to build later. Each section says which.

As of this note, the 18-a-side cap (#11) is merged. The other pieces named "built" below are in pull requests being reviewed and merged in turn:
- pause and slow motion (#9);
- commanders and squads (#14);
- worker automation (#15);
- thumb controls (#16);
- the trial gate (#17);
- checkpoints (#18);
- weekly mutations (#20).

## 1. Everything is in the subscription

- One entitlement covers the whole game: every chapter, every monthly drop, every commander and faction, and every weekly mutation. Nothing playable is sold on its own. SC2's $4.99 single commanders and Stormgate's piecemeal sales both drew pushback.
- If anything is ever sold separately, it is cosmetic only.
- The trial is chapter 1, skirmish and holdout (`Entitlements.cs`). Weekly mutations stay in the trial too, because they are what brings people back.
- The store hook is `IEntitlementSource`. Today `StubEntitlements` unlocks with a test button and takes no payment. A real receipt check (App Store subscription status) replaces the stub and keeps the same rules.

## 2. Weekly mutations (built)

- `Mutations.cs` defines them: a Last Light holdout of 10 to 15 minutes, at Normal, with set factions and two mutators.
- The mutation is picked by ISO week, so every player gets the same one. Five rotate.
- Scores: a win beats any loss, then a faster win or a longer stand, then kills. The best score per week is kept on the device.
- How to add a mutator: add it to the `Mutator` enum and give it a number in `Mutators`. Then apply that number in `GameManager.ApplyMutation`, describe it, and add it to `MutationTests`. A mutation must stay between 10 and 15 minutes (`WeeklyMutations.ExpectedMinutes`, which is tested). Saves store the mutation's id, so never rename or reuse an id.
- Changing the rotation: `ForDate` picks by the count of weeks, so adding or reordering mutations changes the current week's pick. Only change `Rotation` in a release that ships at an ISO week boundary. Key local bests (and later the leaderboard) by week and mutation id, so a mid-week change can't mix two mutations' scores.

## 3. Monthly drops (scaffolding next)

Each month brings 2 to 3 missions or one new commander, alongside the weekly mutation. The content pipeline:

1. **A drop manifest.** A `ContentDrop` record has an id (`2027-01`), a release date (the first of the month), and the mission ids or commander ids it adds. `ContentDrops.Available(now)` lists what is out. A mission or commander whose drop isn't out yet is hidden, not locked, so nobody sees a teaser they can't play.
2. **Mission data stays in `CampaignDefs`.** A drop's missions are ordinary `MissionDef`s with a `drop` id, appended after every mission already released. Unlocks need the mission before to be won (`CampaignProgress.IsUnlocked`), so a hidden mission in the middle would lock everything after it. The validator checks drops are append-only. Saves keep storing mission ids by name, so a drop can never break an old save.
3. **Commanders.** Squad games give each faction one `FactionDef.commander` (#14). A drop that adds a commander turns it into a list, and players pick one on the menu.
4. **Checks in CI.** A validator test covers several things:
   - every drop id is unique and dated on the 1st;
   - every id it names exists;
   - no two drops claim the same mission;
   - every drop mission has a briefing, a debrief, a defeat line and at least one primary objective;
   - the campaign test (`-rts-campaigntest`) plays every released mission to a win.
5. **Cadence.** Draft the next month's drop by the 10th, play it through `verify.sh` and a playtest by the 20th, and merge by the 25th. The date in the manifest releases it, with no app update needed for missions already in the build. Content that needs new code ships in the app update before its drop date.

## 4. Opt-in weekly leaderboards (design only; no backend yet)

- **Scope:** weekly mutations only. There is no ranked play, no global rating and no 1v1. The report's ladder lesson is that a permanent public record of losses drives people away.
- **Opt-in:** off by default. Turning it on asks once, and it can be turned off at any time. That stops new submissions and hides the player from friends' views. Game Center may not delete scores already submitted, so check GameKit before promising deletion.
- **What is shown:** the week's top 100 and the player's own rank among friends, not a percentile of everyone. Only wins are submitted, so a loss never appears, even though the local best also scores how long a lost stand lasted. Only a player's best win of the week is listed.
- **Identity:** Game Center on iPhone, using its own leaderboards and its own friends and privacy rules. That needs no server of our own. A second platform would get a small service with the same rules, keyed by an anonymous id plus a display name.
- **Submission:** the week id, the mutation id, the score from `WeeklyMutations.Score`, the game build, and a short summary of the run (time, waves, kills, units lost) for sanity checks. A score the summary can't produce is dropped.
- **Reset:** each ISO week. Past weeks stay readable as "your best".
- **Build order:** local bests (done), then Game Center submission behind the opt-in, then a friends view.

## 5. Playtest tracking: do people come back? (design; logging next)

Battle Aces was well liked in testing and cancelled because players didn't return. We measure return visits, not just enjoyment.

- **What we log** (on the device, playtest builds only, never sent anywhere without the tester's say-so):
  - first launch date;
  - each session's start, end and length;
  - each mission started, won, lost or quit, with the objective reached at the time;
  - weekly mutation runs;
  - pause and slow-motion use;
  - the army size setting.
- **What we compute:**
  - **D1 return:** played again on the day after first launch.
  - **D7 return:** played on day 7, give or take one day.
  - **Campaign reach:** the furthest mission won.
  - **Where people quit:** the objective a quit happened at, and which missions are retried most from a checkpoint.
- **How we use it:** each playtest round reports D1 and D7 return next to the fun scores. Missions where many quit or retry get the next tuning pass.
- **Built next:** a `PlaytestLog` that appends JSON lines to `persistentDataPath/playtest.jsonl`, plus a small script in `tools/` that turns a folder of testers' logs into the numbers above.

## 6. Units per faction: 6 to 10 types

Each faction has a worker, a light unit, a raider and a heavy unit today, plus a commander in squad games: five types. The phone target is 6 to 10, each with its own silhouette.

- **Next three per faction:** a support unit (healer or buffer), a long-range unit (siege or artillery) and a specialist that shows off the signature (Gate Anchor runners for the Compact, a Mooring tug for the Drift, a field-builder for the Seamkin). That makes eight types a faction.
- **Rules:** each new unit gets a mission that teaches it, and the very next mission uses it. That lesson is from the SC2 campaign. Units are added in monthly drops when there is something new to teach.

## 7. Controls and teaching (built, and next)

- **Built (see the pull requests above):**
  - pause and slow motion with orders (P, `-`, `=`), at every difficulty;
  - the 18-a-side army cap with commanders and squads;
  - worker automation;
  - hold-and-drag box select;
  - select-by-type buttons;
  - retry from a checkpoint;
  - the HUD on the screen edges, with a folding touch HUD.
- **Heavier automation on phones** comes from three things:
  - the squad follows its commander and fights on its own;
  - new soldiers join the squad;
  - workers go back to mining without being told.
- **Rallies:** in squad games the army's rally is the commander. In full-size games structures keep their manual rally points. An automatic army rally (to the newest base or the front line) is next.
- **Next:** plain-language tips in the game. The first time something happens (supply blocked, army cap reached, a lost fight, an idle production structure), the game says what to do about it. After a defeat the debrief gives one tip. Each tip shows once and is remembered.
