import itertools, math, sys
# Drawn blades per horizontal distance bin at the spawn (bench histogram, 2-segment blades).
edges = [0,1,1.5,2,2.5,3,3.5,4,5,6,7,8,10,12,14,16,20,24,28,32,40,48,56,64,80,96,112,128,160,180]
blades = [40,155,271,392,472,532,580,1384,1549,1303,1108,2486,3023,3487,3880,7014,5759,4885,4164,6889,4709,2994,2324,3661,4030,5946,7290,16452,7061]
EYE = 1.4  # eye over a blade's middle (m)
def need(d, c):  # segments for a fixed on-screen error, n = c / sqrt(eye distance)
    return c / math.sqrt(math.hypot(d, EYE))
def verts(tiers):  # tiers: [(segments, end)], last end inf; bins split at their middle
    v = 0
    for (a, b), n in zip(zip(edges, edges[1:]), blades):
        m = (a + b) / 2
        s = next(s for s, e in tiers if m < e)
        v += n * (2 * s + 1)
    return v
def tiers_for(segs, c):
    # Tier i reaches out to where tier i+1's segments are enough.
    out = []
    for i, s in enumerate(segs):
        if i + 1 < len(segs):
            nxt = segs[i + 1]
            d = math.sqrt(max((c / nxt) ** 4 - EYE ** 2, 0.01))  # need(d) == nxt
            out.append((s, d))
        else:
            out.append((s, math.inf))
    return out
def best(N, c, T, floor=1):
    # Last tier: where does its segment count hold? The last tier must reach the field's end.
    best = None
    for rest in itertools.combinations(range(N - 1, floor - 1, -1), T - 1):
        segs = (N,) + rest
        t = tiers_for(segs, c)
        v = verts(t)
        if best is None or v < best[0]:
            best = (v, t)
    return best
c = float(sys.argv[1]); N = int(sys.argv[2])
total = sum(blades)
print(f"c={c} near cap {N}: blades {total}")
for T in range(1, 9):
    if T > N: break
    v, t = best(N, c, T)
    spec = ",".join(f"{s}@{e:.3g}" if e != math.inf else f"{s}" for s, e in t)
    print(f"T={T}: {v/1000:7.0f}k vertices  {v/total:5.2f}/blade  {spec}")
