# usage: python3 -I tools/selfplay_trace.py LOGDIR [EVERY=30]: a compact timeline per match from "RTS aitest trace:" lines (TRACE=10 tools/selfplay.sh)
import sys, re, glob, os
d = sys.argv[1]; every = int(sys.argv[2]) if len(sys.argv) > 2 else 30
kv = re.compile(r'(\w+)=([^\s|]+)')
for f in sorted(glob.glob(os.path.join(d, '*.log'))):
    seeds = {}; fac = {}
    for line in open(f, errors='replace'):
        if 'RTS aitest trace:' in line:
            parts = line.split('|'); h = dict(kv.findall(parts[0])); a = dict(kv.findall(parts[1])); b = dict(kv.findall(parts[2]))
            t = int(h['t'])
            if t % every: continue
            seeds.setdefault(h['seed'], []).append(f"{t}:{a['workers']}w/{a['army']}a/{a['power']}p/{a['plan'][:3]} {b['workers']}w/{b['army']}a/{b['power']}p/{b['plan'][:3]}")
        elif 'RTS aitest result:' in line:
            parts = line.split('|'); h = dict(kv.findall(parts[0])); a = dict(kv.findall(parts[1])); b = dict(kv.findall(parts[2]))
            fac[h['seed']] = f"{a['faction']} vs {b['faction']} winner={h['winner']} t={h['time']} p0[mined={a['mined']} lost={a['lost']} kills={a['kills']} mix={a['mix']} {' '.join(k+'='+v for k,v in a.items() if k in ('firstAttack','attacks','retreats','defences','expansions','relocations','transits','idleArmy','keystones','researched'))}] p1[mined={b['mined']} lost={b['lost']} kills={b['kills']} salv={b.get('salvaged')} mix={b['mix']} {' '.join(k+'='+v for k,v in b.items() if k in ('firstAttack','attacks','retreats','defences','expansions','relocations','transits','idleArmy','keystones','researched'))}]"
    name = os.path.basename(f)
    for s in sorted(set(seeds) | set(fac)):
        print(f"{name} seed {s}: {fac.get(s, '?')}")
        print("   " + (" | ".join(seeds.get(s, [])) or "(no trace samples)"))
