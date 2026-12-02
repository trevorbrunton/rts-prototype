#!/usr/bin/env python3
"""Playtest return report (days are the tester's local calendar days, logged by the game) (docs/design/live-ops.md, section 5).

Usage:  tools/playtest_report.py FOLDER       one playtest.jsonl per tester (any *.jsonl in FOLDER)
        tools/playtest_report.py --selftest   checks the maths on built-in examples

Prints, for the group: testers, D1 return (played again the calendar day after their first launch), D7 return
(played 6 to 8 days after it), the furthest campaign mission won, and where missions were quit or lost.
"""
import collections, datetime, glob, json, os, sys


def parse(lines):
    """Events that parse as JSON objects with an event name and a readable UTC time; anything else is skipped."""
    events = []
    for line in lines:
        line = line.strip()
        if not line:
            continue
        try:
            e = json.loads(line)
            if not isinstance(e, dict) or "event" not in e:
                continue
            when(e)
        except (json.JSONDecodeError, ValueError, KeyError, TypeError):
            continue
        events.append(e)
    return events


def when(e):
    return datetime.datetime.strptime(e["utc"], "%Y-%m-%dT%H:%M:%SZ")


def day(e):
    """The tester's own calendar day: the local date the game logged, else the UTC date."""
    try:
        return datetime.date.fromisoformat(e["local"])
    except (KeyError, ValueError, TypeError):
        return when(e).date()


def returns(events):
    days = sorted(day(e) for e in events if e.get("event") == "session_start")
    if not days:
        return False, False
    offsets = {(d - days[0]).days for d in days}
    return 1 in offsets, any(6 <= o <= 8 for o in offsets)


def where_of(e):
    return (e.get("mission") or e.get("scenario", "?")) + (" @ " + e["objective"] if e.get("objective") else "")


def summarise(testers):
    n = len(testers)
    d1 = d7 = 0
    reach = collections.Counter()
    stops = collections.Counter()
    for events in testers.values():
        a, b = returns(events)
        d1 += a
        d7 += b
        # furthest by campaign order (the logged index), not the last win: replays of early missions don't count down
        won = [e for e in events if e.get("event") == "match_end" and e.get("result") == "victory" and e.get("mission")]
        best = max(won, key=lambda e: int(e.get("index") or -1), default=None)
        reach[best["mission"] if best else "(none)"] += 1
        open_match = None
        for e in events:
            ev = e.get("event")
            if ev == "match_start":
                if open_match is not None:   # started another without ending this one: the app was closed or killed
                    stops[("match_abandoned", where_of(open_match))] += 1
                open_match = e
            elif ev in ("match_end", "match_quit"):
                open_match = None
                if ev == "match_quit" or e.get("result") == "defeat":
                    stops[(ev, where_of(e))] += 1
            elif ev == "session_start" and open_match is not None:
                stops[("match_abandoned", where_of(open_match))] += 1
                open_match = None
        if open_match is not None:
            stops[("match_abandoned", where_of(open_match))] += 1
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
    a = parse([ev("session_start", "2026-12-01T22:00:00Z", local="2026-12-02"), ev("session_start", "2026-12-02T21:00:00Z", local="2026-12-03"),
               ev("match_start", "2026-12-02T21:01:00Z", mission="first_light", index="2"),
               ev("match_end", "2026-12-02T21:20:00Z", mission="first_light", index="2", result="victory"),
               ev("match_end", "2026-12-02T21:40:00Z", mission="landfall", index="0", result="victory"),
               ev("session_start", "2026-12-08T20:00:00Z", local="2026-12-09"),
               ev("match_quit", "2026-12-08T20:10:00Z", mission="hold_the_line", objective="anchors"),
               ev("match_start", "2026-12-08T20:20:00Z", mission="cold_salvage", objective="cast_off")])
    # UTC days differ but the tester's local day is the same: not a day-1 return
    b = parse([ev("session_start", "2026-12-01T10:00:00Z", local="2026-12-01"), ev("session_start", "2026-12-01T23:30:00Z", local="2026-12-01"),
               ev("match_end", "2026-12-01T12:10:00Z", mission="landfall", result="defeat", objective="bunkhouse"),
               "not json", "[1, 2]", '{"event": "x", "utc": "2026/12/01"}'])
    assert len(b) == 3, b
    assert returns(a) == (True, True), returns(a)
    assert returns(b) == (False, False), returns(b)
    s = summarise({"a": a, "b": b})
    assert s["testers"] == 2 and s["d1"] == 1 and s["d7"] == 1, s
    assert s["reach"]["first_light"] == 1 and s["reach"]["(none)"] == 1, s["reach"]
    assert s["stops"][("match_quit", "hold_the_line @ anchors")] == 1, s["stops"]
    assert s["stops"][("match_end", "landfall @ bunkhouse")] == 1, s["stops"]
    assert s["stops"][("match_abandoned", "cold_salvage @ cast_off")] == 1, s["stops"]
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
