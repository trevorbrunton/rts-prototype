# arXiv papers for the AI and gameplay

22 papers found on arXiv on 3 December 2026 (Melbourne) and ranked by how directly we can apply them to Shattered Meridian. The ranked report with the roadmap board is https://claude.ai/artifact/GZ753EU8WaxtrqoS77qTWU (copy in the project files, `rts-research/arxiv-papers.html`).

- **What to build from them:** [build-plan.md](build-plan.md). Items A to C are approved for the queue (Trevor, 3 Dec). Everything else is a recommendation, not yet decided.
- **Index:** [papers.tsv](papers.tsv) lists every paper with its licence, tier and verdict.
- **PDFs:** `tools/fetch_papers.sh` downloads them into `docs/research/arxiv/pdf/`. Only the CC BY 4.0 papers (8 of them) may be committed. The rest are under arXiv's non-exclusive licence (only arXiv may redistribute them), and one is CC BY-NC-SA, which doesn't fit a commercial game, so those stay as links and are git-ignored when downloaded. Run it on the Mac (arxiv.org is blocked from the cloud sessions and from the Mac's sandboxed shell).

How each note was made: papers 1, 2, 3, 4, 6, 7, 8, 9, 11 were read in their arXiv HTML full text (method and results sections). The rest are from the abstract and, for paper 5, from what we know of the work; read the method section before building on those.

## Notes per paper

Each note gives the method, the result we care about, and how it maps to our code. `tune` means `tools/tune/`.

### 1. Metagame Autobalancing for Competitive Multiplayer Games (2006.04419, 2020)
https://arxiv.org/abs/2006.04419 · Hernandez, Gbadamosi, Goodman, Walker
- **Method.** The designer writes a target "response graph": for each pair of strategies (or factions), how much one should beat the other. Agents play every pair, the empirical win-rate matrix is turned into the same graph, and the loss is the mean squared difference between the two. A black-box optimizer (Tree-structured Parzen Estimator, via the Optuna library) searches game parameters within designer bounds to minimise it.
- **Result.** Hits rock-paper-scissors style targets and a target for an asymmetric fighting game. Mean squared and mean absolute distance behaved the same.
- **For us.** The target is our matchup matrix: every faction pair at each mirror difficulty, plus rival-vs-rival cells. Scoring becomes "distance to the matrix" instead of `metrics.balance_loss` on faction totals. Build item A.

### 2. RuleSmith: Multi-Agent LLMs for Automated Game Balancing (2602.06232, 2026, CC BY 4.0)
https://arxiv.org/abs/2602.06232 · Zeng, Wang, Liu et al. (Yale, Texas A&M); NeurIPS 2026
- **Method.** 12 parameters of a two-faction strategy game, LLM agents play both sides, a Gaussian-process surrogate of the balance loss (scikit-optimize in the paper; we'd use Optuna), and Expected Improvement to pick the next setting. Its key trick: each candidate gets between 16 and 64 games depending on its Expected Improvement, so promising settings get more evidence.
- **Result.** From 100% and 11% Empire win rates to 51/49 over 100 held-out games and 47.6/52.4 over 500. Adaptive BO reached near-balance with about 3,500 games; fixed 64 games per candidate needed about 6,400; random search and a (1+1) evolution strategy with the same budget did not get there (single runs).
- **For us.** Our players are the classic AI and rivals, not LLMs, and our tools budget 4.8 s of wall time per match at 8 at once, so 3,500 matches is about 4.7 hours, one night. Use their adaptive-replication rule with the target loss from paper 1. The LLM coach stays as the explainer and bound-setter. Build item A.

### 3. Where Does Balance Break? (2608.28364, 2026, CC BY 4.0)
https://arxiv.org/abs/2608.28364 · Mukai, Kato, Yoshida, Makihara, Inoue; ASE 2026
- **Method.** BBExplorer: from a balanced setting, step each dial up and down (2d candidates), screen each with a few simulations, run the most boundary-like few in full, move there, and shrink the step. It maps where the win rate crosses the "balanced" threshold.
- **Result.** Found the boundary in every 2-D trial and beat fixed-step and random baselines in higher dimensions on the same budget.
- **For us.** After round 5, map each balance dial's safe range (how far `compact.picket.ore` or turret damage can drift before a matchup leaves 45-55%). Gives monthly drops a guard rail. Build item D.

### 4. How Gold to Make the Golden Snitch (2405.19843, 2024)
https://arxiv.org/abs/2405.19843 · Huang, Lu, Guo, Kong
- **Method.** Models a match as a Markov chain and picks the reward of a "game changer" objective (Roshan, Baron, the Snitch) that maximises expected surprise.
- **Result.** In a fixed-odds game the best reward between equal sides is zero. In MOBA models fitted to LoL and Dota 2 data, it is **not** zero (about 2,800 gold in LoL, 5,200 in Dota 2) because early wins snowball, and it rises as the skill gap widens.
- **For us.** RTS fights snowball like MOBAs, so a comeback objective should have a real base reward that grows with the gap. Correction to the first report, which said "zero between equal sides". Build item C.

### 5. Combat Models for RTS Games (1605.05305, 2016)
https://arxiv.org/abs/1605.05305 · Uriarte, Ontañón
- **Method.** Three forward models for attrition fights (a Lanchester-style model and two damage-per-second models that differ in how a side's damage falls as its units die), with parameters learned from StarCraft replays, compared on predicting fight outcomes and as input to tactical choices.
- **For us.** H5's fight predictor uses square-law power with a fixed logistic curve. Fit its slope and a "damage falls as units die" variant from self-play fights before turning `fightPredictor` on by default. Build item E.

### 6. Schedule, Rank, Profile (2611.28368, 2026, CC BY 4.0)
https://arxiv.org/abs/2611.28368 · Plomecka, Yan et al. (Google DeepMind, Kaggle)
- **Method.** Every ordered pair starts with a match target T. Periodically a Bradley-Terry model is fitted, each pair gets a confidence that its order is settled, and a cubic rule lowers that pair's target as confidence grows. Ratings are fitted by minorization-maximization, put on the Elo scale with bootstrap intervals, anchored to unchanged baselines across refreshes.
- **For us.** League and rival ranking: report each version's rating with an interval, and stop scheduling pairs whose order is already clear. Build item B.

### 7. Choosing Well Your Opponents (2307.04893, 2023)
https://arxiv.org/abs/2307.04893 · Moraes, Aleixo, Ferreira, Lelis; IJCAI 2023
- **Method.** Local Learner (2L): keep only "helpful" opponents. While the search evaluates candidates, record which opponent best-responds to each; the smallest opponent set that still beats every candidate seen (greedy set cover) is kept, the rest are dropped as redundant.
- **Result.** Fewer games for the same progress than iterated best response, fictitious play and double oracle; best in a simulated microRTS competition.
- **For us.** Our league plays every candidate against up to 8 opponents every generation. Opponents that every candidate beats (or loses to) the same way tell the search nothing. Score each opponent by how much it separates candidates and drop the flat ones. Build item B.

### 8. Generating Diverse and Competitive Play-Styles for Strategy Games (2104.08641, 2021, CC BY 4.0)
https://arxiv.org/abs/2104.08641 · Perez-Liebana, Guerrero-Romero, Dockhorn, Xu, Hurtado, Jeurissen; IEEE CoG 2021
- **Method.** MAP-Elites over the weights a portfolio AI gives its scripts. Behaviour features come from game logs (score, units, buildings, tiles, production, tech); the grid keeps the best agent per cell.
- **For us.** Our rivals are already "weights over authored behaviour". A MAP-Elites mode for the league fills a grid (for example first-attack time by army share) with the most fun version in each cell: a stock of distinct rivals for monthly drops. Build item F.

### 9. LLMs May Not Be Human-Level Players, But They Can Be Testers (2410.02829, 2024, CC BY 4.0)
https://arxiv.org/abs/2410.02829 · Xiao, Yang
- **Method.** The LLM plays Wordle and Slay the Spire through a text interface; its success rate tracks human difficulty.
- **For us, after reading.** It needs the LLM to play the game turn by turn. Ours is real time, so this is not practical now. Downgraded from "use now" to "later".

### 10. Automated Playtesting with Procedural Personas (1802.06881, 2018)
https://arxiv.org/abs/1802.06881 · Holmgård, Green, Liapis, Togelius
- Archetypal players (MCTS with evolved utility weights) play the same content differently. For us: player-seat persona profiles (turtle, spammer, never-micros newcomer) for campaign chapter checks. Later (L).

### 11. Command-Conditioned RL with Bandit Strategy Selection (2610.11663, 2026, CC BY 4.0)
https://arxiv.org/abs/2610.11663 · Leenders, Lindelauf, van Oijen, Cule
- **Method.** A strategist picks a four-slot command (economy, composition, posture, workers; 192 tuples) for an executor. It keeps a payoff table of discounted wins and losses indexed by opponent class, context (game stage, relative military strength) and command, samples with Thompson sampling, and revisits its choice at the start, about every 150 ticks and when new scouting evidence holds. The opponent class is a Dirichlet-smoothed belief built from scouted evidence (structures, unit types, worker counts, time), not from the opponent's identity.
- **For us.** Keep only the strategist: a Thompson-sampling table over our six utility stances, by context, with a scouting-based belief about the player's style. No neural net; our authored executor stays. Build item G (H6, off by default).

### 12. Fast Game Content Adaptation Through Bayesian Player Modelling (2105.08484, 2021, CC BY 4.0)
https://arxiv.org/abs/2105.08484 · González-Duque, Palm, Risi
- Bayesian optimisation finds content at a target difficulty in 5 to 15 tries and leaves room for deliberately easy or hard moments. For us: mid-campaign difficulty once SkillEstimate has real player data. Later (K).

### 13. Interpretable Real-Time Win Prediction for Honor of Kings (2008.06313, 2020)
https://arxiv.org/abs/2008.06313 · Yang, Pan, Wang et al.
- An interpretable live win estimate for a mobile game from a few features. For us: a hand-built win estimate (army power, income, bases), half of which the fight predictor already computes. Build item I.

### 14. AlphaDDA (2111.06266, 2021)
https://arxiv.org/abs/2111.06266 · Fujita
- The AI uses its own estimate of who is winning to play weaker or stronger. For us: feed the win estimate from item I into DifficultyFeel so Easy and Normal relax when crushing. Build item I.

### 15. PaceMaker (2408.15001, 2024)
https://arxiv.org/abs/2408.15001 · Geheeb, Dyrda, Geheeb
- Pacing as state diagrams with an intensity per node. For us: a design practice, write an intended intensity curve per weekly mutation. No code.

### 16. STRATA (2609.38881, 2026)
https://arxiv.org/abs/2609.38881 · Tian, Zhang et al.
- A review agent turns traces into "experience cards" and keeps a lesson only once later matches support it. For us: a confirmed-lessons file for the tuning coach. Build item J.

### 17. StarAlgo (1812.11371, 2018)
https://arxiv.org/abs/1812.11371 · Viazovskyi, Certicky
- Squad movement planned over a region graph with MCTS and negamax. For us: the region-graph framing only; the search is too heavy for the phone. Idea for H3.

### 18. Terrain Analysis as Combinatorial Optimization (2205.08683, 2022, CC BY-NC-SA 4.0)
https://arxiv.org/abs/2205.08683 · Richoux; IEEE CEC 2022
- Regions and chokepoints found by solving an optimisation problem. For us: precompute regions and chokes per map in the editor for H3 squads and H4 rival plans. Build item H.

### 19 to 22. Later or caution
- **19. Generating RTS units with search-based PCG and MCTS** (https://arxiv.org/abs/2212.03387): stat search for new units in monthly drops.
- **20. Generational Adversarial MAP-Elites** (https://arxiv.org/abs/2505.06617): co-evolve exploit bots and counters for T5/T6.
- **21. Play style identification in microRTS** (https://arxiv.org/abs/2507.10172, CC BY 4.0): fold into item F by clustering FunMeter and BrainLog features instead of training an autoencoder.
- **22. It might be balanced, but is it good?** (https://arxiv.org/abs/2407.11396): automatically balanced levels were not always rated better by people. Always confirm tuned content in a playtest.

## Set aside

Deep RL and live-LLM RTS agents (2402.08112, 2312.11865, 2401.17749, 2603.23875), deep-net fog prediction (2003.01927, 1812.00054), RL with influence maps (2606.30092) and per-player imitation plus RL difficulty (2408.06818). They need a shipped neural net or an LLM in the match, which we decided against.
