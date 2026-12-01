"""Which matches a run plays. Mirrors tools/selfplay.sh: batches of 5 seeds, sides swapped every other match."""
import math
from dataclasses import dataclass

FACTION_PAIRS = [(0, 1), (0, 2), (1, 2)]   # 0 Compact, 1 Drift, 2 Seamkin
DIFF_PAIRS = [("easy", "easy"), ("normal", "normal"), ("hard", "hard"), ("hard", "normal"), ("normal", "easy"), ("hard", "easy")]
BATCH = 5
FIRST_SEED = 1000
TIME_LIMIT = 1500


@dataclass
class Job:
    d0: str
    d1: str
    f0: int        # slot 0's faction for the first match of the batch (the player swaps every other match)
    f1: int
    seed: int
    count: int

    def args(self, tuning_path, perturb):
        a = ["-batchmode", "-nographics", "-rts-aitest", str(TIME_LIMIT), "-rts-ai-p0", self.d0, "-rts-ai-p1", self.d1,
             "-rts-faction", str(self.f0), "-rts-faction1", str(self.f1), "-rts-seed", str(self.seed), "-rts-matches", str(self.count)]
        if perturb and perturb != "off":
            a += ["-rts-perturb", perturb]
        if tuning_path:
            a += ["-rts-tuning", tuning_path]
        return a

    @property
    def name(self):
        return f"f{self.f0}{self.f1}-{self.d0}-vs-{self.d1}-seed{self.seed}"


def jobs_for(fpairs, dpairs, per_pairing, first_seed=FIRST_SEED):
    if per_pairing % 2:
        raise ValueError("matches per pairing must be even so both seats play both factions equally")
    jobs = []
    for a, b in fpairs:
        for d0, d1 in dpairs:
            for start in range(0, per_pairing, BATCH):
                count = min(BATCH, per_pairing - start)
                f0, f1 = (a, b) if start % 2 == 0 else (b, a)
                jobs.append(Job(d0, d1, f0, f1, first_seed + start, count))
    return jobs


def full(per_pairing=20):
    """The round report's run: 3 faction pairings x 6 difficulty pairings (360 matches at 20 a pairing)."""
    return jobs_for(FACTION_PAIRS, DIFF_PAIRS, per_pairing)


def screen_per_pairing(n):
    """About n matches over the three faction pairings, rounded up to an even count per pairing."""
    m = math.ceil(n / len(FACTION_PAIRS))
    return m + (m % 2)


def screen(phase, n=40, difficulty="normal", confirm=False):
    """A quick look at one tweak: mirror-difficulty matches over every faction pairing. For the AI and exploit
    phases slot 0 carries the tweak (or the exploit build) and slot 1 is the untweaked AI."""
    # confirms play on seeds the screen never saw, so a lucky screen can't confirm itself
    return jobs_for(FACTION_PAIRS, [(difficulty, difficulty)], screen_per_pairing(n), first_seed=FIRST_SEED + (2000 if confirm else 500))


def count(jobs):
    return sum(j.count for j in jobs)
