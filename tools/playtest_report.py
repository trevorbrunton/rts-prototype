#!/usr/bin/env python3
"""Playtest return report (docs/design/live-ops.md, section 5).

Usage:  tools/playtest_report.py FOLDER       one playtest.jsonl per tester (any *.jsonl in FOLDER)
        tools/playtest_report.py --selftest   checks the maths on built-in examples

Prints, for the group: testers, D1 return (played again the calendar day after their first launch), D7 return
(played 6 to 8 days after it), the furthest campaign mission won, and where missions were quit or lost.
"""
import collections, datetime, glob, json, os, sys


def parse(lines):
    events = []
    for line in lines:
        line = line.strip()
        if not line:
            continue
        try:
            events.append(json.loads(line))
        except json.JSONDecodeError:
            continue
    return events


def when(e):
    return datetime.datetime.strptime(e["utc"], "%Y-%m-%dT%H:%M:%SZ")


def returns(events):
    starts = sorted(when(e) for e in events if e.get("event") == "session_start")
    if not starts:
        return False, False
    first = starts[0].date()
    days = {(s.date() - first).days for s in starts}
    return 1 in days, any(6 <= d <= 8 for d in days)


def summarise(testers):
    n = len(testers)
    d1 = d7 = 0
    reach = collections.Counter()
    stops = collections.Counter()
    for events in testers.values():
        a, b = returns(events)
        d1 += a
        d7 += b
        won = [e.get("mission") for e in events if e.get("event") == "match_end" and e.get("result") == "victory" and e.get("mission")]
        reach[won[-1] if won else "(none)"] += 1
        for e in events:
            if e.get("event") in ("match_quit",) or (e.get("event") == "match_end" and e.get("result") == "defeat"):
                where = (e.get("mission") or e.get("scenario", "?")) + (" @ " + e["objective"] if e.get("objective") else "")
                stops[(e["event"], where)] += 1
    return {"testers": n, "d1": d1, "d7": d7, "reach": reach, "stops": stops}


def report(s):
    n = max(1, s["testers"])
    out = ["Testers: %d" % s["testers"],
           "D1 return: %d (%.0f%%)" % (s["d1"], 100.0 * s["d1"] / n),
           "D7 return: %d (%.0f%%)" % (s["d7"], 100.0 * s["d7"] / n),
           "Furthest mission won:"]
    out += ["  %s: %d" % kv for kv in s["reach"].most_common()]
    out.append("Quits and defeats (where):")
    out += ["  %s %s: %d" % (k[0], k[1], v) for k, v in s["stops"].most_common(15)]
    return "\n".join(out)


def selftest():
    def ev(event, utc, **kw):
        d = {"event": event, "utc": utc}
        d.update(kw)
        return json.dumps(d)
    a = parse([ev("session_start", "2026-12-01T22:00:00Z"), ev("session_start", "2026-12-02T09:00:00Z"),
               ev("match_end", "2026-12-02T09:20:00Z", mission="landfall", result="victory"),
               ev("session_start", "2026-12-08T20:00:00Z"),
               ev("match_quit", "2026-12-08T20:10:00Z", mission="hold_the_line", objective="anchors")])
    b = parse([ev("session_start", "2026-12-01T10:00:00Z"), ev("session_start", "2026-12-01T12:00:00Z"),
               ev("match_end", "2026-12-01T12:10:00Z", mission="landfall", result="defeat", objective="bunkhouse"), "not json"])
    assert returns(a) == (True, True), returns(a)
    assert returns(b) == (False, False), returns(b)
    s = summarise({"a": a, "b": b})
    assert s["testers"] == 2 and s["d1"] == 1 and s["d7"] == 1, s
    assert s["reach"]["landfall"] == 1 and s["reach"]["(none)"] == 1, s["reach"]
    assert s["stops"][("match_quit", "hold_the_line @ anchors")] == 1, s["stops"]
    assert s["stops"][("match_end", "landfall @ bunkhouse")] == 1, s["stops"]
    assert "D1 return: 1 (50%)" in report(s)
    print("playtest_report selftest: PASS")


def main(argv):
    if len(argv) == 2 and argv[1] == "--selftest":
        selftest()
        return 0
    if len(argv) != 2 or not os.path.isdir(argv[1]):
        print(__doc__)
        return 2
    testers = {}
    for path in sorted(glob.glob(os.path.join(argv[1], "*.jsonl"))):
        with open(path, encoding="utf-8") as f:
            testers[os.path.basename(path)] = parse(f)
    print(report(summarise(testers)))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
