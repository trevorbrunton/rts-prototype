"""Self-play result lines ("RTS aitest result: ...") as plain records."""
import glob
import os
import sys
from dataclasses import dataclass, field

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import selfplay_report  # noqa: E402  (shared parser: old ids, sides, snapshots)

MARK = "RTS aitest result:"


@dataclass
class Match:
    seed: int
    winner: str          # "p0", "p1" or "draw"
    reason: str
    time: float
    d0: str
    d1: str
    f0: str
    f1: str
    var: dict = field(default_factory=dict)
    sides: dict = field(default_factory=dict)
    exceptions: int = 0   # exceptions logged during the match (a tweak that breaks the game must not count)
    fun: dict = field(default_factory=dict)   # the match's "RTS aitest fun:" line (FunMeter), if the log has one

    @property
    def key(self):
        """What pairs this match with the same match in another run: difficulties, factions by seat, seed."""
        return (self.d0, self.d1, self.f0, self.f1, self.seed)


def parse(line):
    head, sides, _ = selfplay_report.parse_line(line)
    var = {}
    for part in line.split(MARK, 1)[1].split("|"):
        part = part.strip()
        if part.startswith("var "):
            var = selfplay_report.parse_kv(part[4:])
    return Match(seed=int(head["seed"]), winner=head["winner"], reason=head.get("reason", ""),
                 time=selfplay_report.num(head.get("time")),
                 d0=sides["p0"]["difficulty"], d1=sides["p1"]["difficulty"],
                 f0=sides["p0"]["faction"], f1=sides["p1"]["faction"], var=var, sides=sides,
                 exceptions=int(selfplay_report.num(head.get("exceptions"))))


def read_lines(lines):
    lines = list(lines)
    fun = selfplay_report.parse_fun(lines)   # by seed; one log's seeds are distinct
    out = [parse(l) for l in lines if MARK in l]
    for m in out:
        m.fun = fun.get(str(m.seed)) or {}
    return out


def read_dir(d):
    out = []
    for path in sorted(glob.glob(os.path.join(d, "*.log"))):
        with open(path, errors="replace") as f:
            out += read_lines(f)
    return out
