# usage: python3 -I funscan.py LOGROOT...   (each LOGROOT holds Logs/selfplay/<round>/*.log)
import sys, os, re, glob, statistics as st
kv = re.compile(r'(\w+)=([^\s|]+)')
def q(xs, p):
    xs = sorted(xs); return xs[min(len(xs)-1, int(p*len(xs)))] if xs else None
for root in sys.argv[1:]:
    for d in sorted(glob.glob(os.path.join(root, 'Logs/selfplay/*'))):
        res = []
        for f in glob.glob(os.path.join(d, '*.log')):
            cur = {}
            for line in open(f, errors='replace'):
                if 'RTS aitest result:' in line:
                    parts = line.split('|')
                    h = dict(kv.findall(parts[0])); p0 = dict(kv.findall(parts[1])) if len(parts) > 1 else {}; p1 = dict(kv.findall(parts[2])) if len(parts) > 2 else {}
                    cur[h.get('seed')] = {'h': h, 'p0': p0, 'p1': p1, 'raw': line.strip()}
                elif 'RTS aitest fun:' in line:
                    g = dict(kv.findall(line)); m = cur.get(g.get('seed'))
                    if m: m['fun'] = g; res.append(m)
        res = [m for m in res if 'fun' in m]
        if not res: continue
        wl = [float(m['fun']['winnerLowest']) for m in res]
        l75 = [float(m['fun']['lead75']) for m in res]
        lc = [int(m['fun']['leadChanges']) for m in res]
        lp = [min(float(m['fun']['peak0']), float(m['fun']['peak1'])) for m in res]  # the smaller of the two peaks ~ how far the eventual loser led
        print(f"== {os.path.relpath(d, root)}  matches={len(res)} comeback={sum(m['fun']['comeback']=='1' for m in res)} close={sum(m['fun']['close']=='1' for m in res)} leadChanges_mean={st.mean(lc):.2f}")
        print(f"   winnerLowest p10/p50/p90 = {q(wl,.1)} {q(wl,.5)} {q(wl,.9)}  min={min(wl)}  share<=-0.1: {sum(x<=-0.1 for x in wl)}  <=-0.05: {sum(x<=-0.05 for x in wl)}")
        print(f"   lead75 p10/p50/p90 = {q(l75,.1)} {q(l75,.5)} {q(l75,.9)}   smaller-peak p50/p90 = {q(lp,.5)} {q(lp,.9)}")
        cd = [m for m in res if {m['p0'].get('faction'), m['p1'].get('faction')} == {'compact','drift'} and m['p0'].get('difficulty') == m['p1'].get('difficulty') == 'normal']
        if cd and len(cd) <= 40:
            print("   normal compact-vs-drift matches:")
            for m in sorted(cd, key=lambda m: int(m['h']['seed'])):
                at = re.findall(r'\| (at5|at10) p0 (\S+) p1 (\S+)', m['raw'])
                print("    ", m['h']['seed'], m['p0']['faction'], 'vs', m['p1']['faction'], 'win', m['h']['winner'], 't', m['h']['time'],
                      'wl', m['fun']['winnerLowest'], 'l75', m['fun']['lead75'], 'pk', m['fun']['peak0'], m['fun']['peak1'], 'fl', m['fun']['firstLoss'], at)
