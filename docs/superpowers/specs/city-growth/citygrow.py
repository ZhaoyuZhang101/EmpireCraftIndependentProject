"""街网生长法原型：同一座临河城从聚落长到现代都市，五期各出一张谷歌地图风格的图。
单位米，世界 2400x2400，y 向下。用法: python citygrow.py <输出目录> [seed]
"""
import math, random, sys, os, heapq, copy
import numpy as np
from shapely.geometry import LineString, Point, Polygon, MultiPolygon, box, MultiLineString
from shapely.ops import unary_union, polygonize
from shapely.prepared import prep
from shapely import affinity
from PIL import Image, ImageDraw, ImageFont

OUT = sys.argv[1] if len(sys.argv) > 1 else "out"
SEED = int(sys.argv[2]) if len(sys.argv) > 2 else 7
os.makedirs(OUT, exist_ok=True)
W = 2400.0
C = (1200.0, 1200.0)
LANE, STREET, ART, TRUNK, HWY, RAIL, WALL = range(7)
HW = {LANE: 3, STREET: 6, ART: 11, TRUNK: 9, HWY: 16, RAIL: 5, WALL: 7}

# ---------------- 地形 ----------------
def river_y(x):
    return 1495 + 90 * math.sin(x / 380.0 - 3.16) + 40 * math.sin(x / 150.0 + 1)
river_line = LineString([(x, river_y(x)) for x in range(-100, 2520, 20)])
river = river_line.buffer(42)
mountain = affinity.scale(Point(1950, 560).buffer(1, 64), 330, 260)
nobuild = unary_union([river, mountain])
NB = prep(nobuild)
RIV = prep(river)

def north_bank(p):
    return p[1] < river_y(p[0]) - 48

# ---------------- 路网 ----------------
class Net:
    CELL = 60.0
    def __init__(s):
        s.segs = []   # dict(a,b,cls,era,alive)
        s.grid = {}
        s.nodes = {}  # key -> (pt, [neighbour pts])
    def _cells(s, a, b):
        x0, x1 = sorted((a[0], b[0])); y0, y1 = sorted((a[1], b[1]))
        for i in range(int(x0 // s.CELL), int(x1 // s.CELL) + 1):
            for j in range(int(y0 // s.CELL), int(y1 // s.CELL) + 1):
                yield (i, j)
    def _key(s, p):
        return (round(p[0], 1), round(p[1], 1))
    def _node(s, p):
        k = s._key(p)
        if k not in s.nodes: s.nodes[k] = (p, [])
        return s.nodes[k]
    def put(s, a, b, cls, era):
        idx = len(s.segs)
        s.segs.append(dict(a=a, b=b, cls=cls, era=era, alive=True))
        for c in s._cells(a, b): s.grid.setdefault(c, []).append(idx)
        s._node(a)[1].append(b); s._node(b)[1].append(a)
        return idx
    def polyline(s, pts, cls, era):
        for a, b in zip(pts, pts[1:]): s.put(tuple(a), tuple(b), cls, era)
    def near_segs(s, a, b, pad=0):
        seen = set()
        x0, x1 = sorted((a[0], b[0])); y0, y1 = sorted((a[1], b[1]))
        for i in range(int((x0 - pad) // s.CELL), int((x1 + pad) // s.CELL) + 1):
            for j in range(int((y0 - pad) // s.CELL), int((y1 + pad) // s.CELL) + 1):
                for k in s.grid.get((i, j), ()):
                    if k not in seen and s.segs[k]['alive']:
                        seen.add(k); yield k
    def near_node(s, p, r):
        best, bd = None, r
        ci, cj = int(p[0] // s.CELL), int(p[1] // s.CELL)
        for i in range(ci - 1, ci + 2):
            for j in range(cj - 1, cj + 2):
                for k in s.grid.get((i, j), ()):
                    sg = s.segs[k]
                    if not sg['alive']: continue
                    for q in (sg['a'], sg['b']):
                        d = math.dist(p, q)
                        if d < bd: best, bd = q, d
        return best

    def add(s, a, b, cls, era, water=False):
        """局部约束：撞上已有路就截断成丁字路口，靠近路口就吸附，角度太小或进水进山就不要"""
        if not (0 < b[0] < W and 0 < b[1] < W): return None
        if not water:
            ln = LineString([a, b])
            if NB.intersects(ln):
                # 缩到岸边
                lo, hi = 0.0, 1.0
                for _ in range(8):
                    m = (lo + hi) / 2
                    if NB.intersects(LineString([a, lerp(a, b, m)]).buffer(0.01)): hi = m
                    else: lo = m
                b = lerp(a, b, lo * 0.92)
                if math.dist(a, b) < 18: return None
        stop = False
        # 与已有路相交
        best_t, best_p, best_k = 1.0, None, None
        ext = lerp(a, b, 1.35)  # 稍微往前探，探到路就接上
        for k in s.near_segs(a, ext):
            sg = s.segs[k]
            r = inter(a, ext, sg['a'], sg['b'])
            if r and r[0] > 1e-4 and r[0] < best_t * 1.35 + 1e-9:
                t = r[0] * 1.35  # 换回 a->b 的参数
                if t < best_t * 1.35 and (best_p is None or t < best_t):
                    best_t, best_p, best_k = t, r[2], k
        if best_p is not None and best_t <= 1.35:
            sg = s.segs[best_k]
            if angle_between(sub(b, a), sub(sg['b'], sg['a'])) < math.radians(28): return None
            b = best_p; stop = True
        else:
            q = s.near_node(b, 0.45 * math.dist(a, b))
            if q is not None and q != a:
                b = q; stop = True
        if math.dist(a, b) < 10: return None
        # 间距：离不相连的路太近又近乎平行就不要(街区不能比一排房子还窄)
        if cls in (LANE, STREET):
            m = lerp(a, b, .5); clear = 26 if cls == LANE else 34
            for k in s.near_segs(m, m, pad=clear):
                sg = s.segs[k]
                if sg['a'] in (a, b) or sg['b'] in (a, b): continue
                if seg_dist(m, sg['a'], sg['b']) < clear and angle_between(sub(b, a), sub(sg['b'], sg['a'])) < math.radians(40):
                    return None
        # 起点处夹角
        na = s.nodes.get(s._key(a))
        if na:
            d = sub(b, a)
            for o in na[1]:
                if angle_between(d, sub(o, a), directed=True) < math.radians(34): return None
        nb = s.nodes.get(s._key(b))
        if nb:
            d = sub(a, b)
            for o in nb[1]:
                if angle_between(d, sub(o, b), directed=True) < math.radians(30): return None
            if a in nb[1]: return None
        s.put(a, b, cls, era)
        return b, stop
    def kill(s, pred):
        for sg in s.segs:
            if sg['alive'] and pred(sg): sg['alive'] = False

def seg_dist(p, a, b):
    ab = sub(b, a); L2 = ab[0] ** 2 + ab[1] ** 2
    t = 0 if L2 == 0 else max(0, min(1, ((p[0] - a[0]) * ab[0] + (p[1] - a[1]) * ab[1]) / L2))
    return math.dist(p, (a[0] + ab[0] * t, a[1] + ab[1] * t))
def lerp(a, b, t): return (a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t)
def sub(a, b): return (a[0] - b[0], a[1] - b[1])
def angle_between(u, v, directed=False):
    nu, nv = math.hypot(*u), math.hypot(*v)
    if nu < 1e-9 or nv < 1e-9: return math.pi
    c = max(-1, min(1, (u[0] * v[0] + u[1] * v[1]) / nu / nv))
    ang = math.acos(c)
    return ang if directed else min(ang, math.pi - ang)
def inter(p, p2, q, q2):
    r = sub(p2, p); s_ = sub(q2, q)
    den = r[0] * s_[1] - r[1] * s_[0]
    if abs(den) < 1e-9: return None
    qp = sub(q, p)
    t = (qp[0] * s_[1] - qp[1] * s_[0]) / den
    u = (qp[0] * r[1] - qp[1] * r[0]) / den
    if 0 <= t <= 1 and -1e-6 <= u <= 1 + 1e-6:
        return t, u, (p[0] + t * r[0], p[1] + t * r[1])
    return None

# ---------------- 生长 ----------------
def grow(net, seeds, rng, era, budget, pot, area, lens, jit, pbr, delay, maxdepth=40):
    heap, cnt, made = [], 0, 0
    for a, ang, cls in seeds:
        heapq.heappush(heap, (rng.random(), cnt, a, ang, cls, 0)); cnt += 1
    while heap and made < budget:
        t, _, a, ang, cls, depth = heapq.heappop(heap)
        L = rng.uniform(*lens[cls])
        b = (a[0] + L * math.cos(ang), a[1] + L * math.sin(ang))
        if not area(b): continue
        if pot(b) < rng.random():
            if depth < maxdepth and rng.random() < .5:
                heapq.heappush(heap, (t + 4, cnt, a, ang + rng.gauss(0, jit), cls, depth + 1)); cnt += 1
            continue
        res = net.add(a, b, cls, era)
        if not res: continue
        b2, stop = res; made += 1
        if stop or depth > maxdepth: continue
        heapq.heappush(heap, (t + 1, cnt, b2, ang + rng.gauss(0, jit), cls, depth + 1)); cnt += 1
        for side in (1, -1):
            if rng.random() < pbr[cls]:
                ncls = max(LANE, cls - 1) if rng.random() < .75 else cls
                heapq.heappush(heap, (t + delay[ncls] + rng.random(), cnt, b2,
                                      ang + side * math.pi / 2 + rng.gauss(0, jit * .6), ncls, depth + 1)); cnt += 1
    return made

def grow_rounds(net, rng, era, target, seed_pred, within, step, rounds=8, **kw):
    """按轮次从已有街道上补种子，城由里向外一圈圈填满，直到本期新增够 target 段"""
    total = 0
    for _ in range(rounds):
        if total >= target: break
        sd = seeds_along(net, seed_pred, step, rng, STREET if rng.random() < .5 else LANE, .35, within=within)
        sd += seeds_along(net, lambda sg: sg['era'] == era and sg['cls'] in (LANE, STREET), step * .8, rng, LANE, .3, within=within)
        rng.shuffle(sd)
        total += grow(net, sd, rng, era, min(target - total, max(30, target // 3)), **kw)
    return total

def tidy(net, era, maxext=48, minlen=40):
    """死胡同：往前探 maxext 米能接上就接上，接不上又太短就拆掉"""
    deg = {}
    for sg in net.segs:
        if sg['alive']:
            for q in (sg['a'], sg['b']): k = net._key(q); deg[k] = deg.get(k, 0) + 1
    for i in range(len(net.segs)):
        sg = net.segs[i]
        if not sg['alive'] or sg['era'] != era or sg['cls'] not in (LANE, STREET): continue
        for end, other in ((sg['b'], sg['a']), (sg['a'], sg['b'])):
            if deg.get(net._key(end), 0) != 1: continue
            if not (40 < end[0] < W - 40 and 40 < end[1] < W - 40): continue
            L = math.dist(end, other); d = ((end[0] - other[0]) / L, (end[1] - other[1]) / L)
            n0 = len(net.segs)
            res = net.add(end, (end[0] + d[0] * maxext, end[1] + d[1] * maxext), sg['cls'], era)
            if res and res[1]:
                deg[net._key(end)] = 2; continue
            if res: net.segs[n0]['alive'] = False
            if L < minlen: sg['alive'] = False
            break

def seeds_along(net, pred, step, rng, cls, p_side=.8, within=None):
    out = []
    for sg in net.segs:
        if not sg['alive'] or not pred(sg): continue
        a, b = sg['a'], sg['b']
        L = math.dist(a, b); n = int(L // step)
        ang = math.atan2(b[1] - a[1], b[0] - a[0])
        for i in range(1, n + 1):
            p = lerp(a, b, (i - rng.random() * .4) * step / L)
            if within and not within(p): continue
            for side in (1, -1):
                if rng.random() < p_side:
                    out.append((p, ang + side * math.pi / 2 + rng.gauss(0, .08), cls))
    return out

def chaikin(pts, n=3, closed=True):
    for _ in range(n):
        q = []
        m = len(pts) if closed else len(pts) - 1
        for i in range(m):
            a, b = pts[i], pts[(i + 1) % len(pts)]
            q += [lerp(a, b, .25), lerp(a, b, .75)]
        pts = q
    return pts

# ---------------- 五期 ----------------
rng = random.Random(SEED)
net = Net()
trunk_ns = [(1180, 2), (1190, 400), (1205, 700), (1200, 890), (1200, 1202), (1200, 1410), (1210, 1700), (1235, 2000), (1250, 2398)]
trunk_ew = [(2, 1160), (400, 1185), (880, 1202), (1200, 1202), (1520, 1202), (1900, 1225), (2398, 1250)]
trunk_sw = [(1210, 1700), (900, 2000), (500, 2398)]
net.polyline(trunk_ns, TRUNK, 0); net.polyline(trunk_ew, TRUNK, 0); net.polyline(trunk_sw, TRUNK, 0)
trunks = unary_union([LineString(trunk_ns), LineString(trunk_ew), LineString(trunk_sw)])
TR = trunks
def dtr(p): return TR.distance(Point(p))
def dc(p): return math.dist(p, C)

snap = []   # 每期的快照
over = dict(inner=None, outer=None, palace=None, grid=None, ring=None, cbd=None, parks=[], ind=None, superarea=None)
def snapshot(stage):
    snap.append((stage, [dict(sg) for sg in net.segs if sg['alive']], copy.copy(over)))

# 1 聚落
s1 = seeds_along(net, lambda sg: sg['cls'] == TRUNK, 38, rng, STREET, .5, within=lambda p: dc(p) < 150)
grow(net, s1, rng, 1, 26,
     pot=lambda p: math.exp(-dc(p) / 150) + .5 * math.exp(-dtr(p) / 40) * math.exp(-dc(p) / 260),
     area=lambda p: north_bank(p), lens={LANE: (28, 50), STREET: (45, 75)}, jit=.35,
     pbr={LANE: .3, STREET: .55}, delay={LANE: 3, STREET: 1})
def sig(d, r, w): return 1 / (1 + math.exp((d - r) / w))
grow_rounds(net, rng, 1, 45, lambda sg: sg['cls'] == TRUNK, lambda p: dc(p) < 240, 40,
            pot=lambda p: sig(dc(p), 170, 30) + .6 * math.exp(-dtr(p) / 40) * sig(dc(p), 260, 30),
            area=lambda p: north_bank(p), lens={LANE: (28, 50), STREET: (45, 75)}, jit=.35,
            pbr={LANE: .3, STREET: .55}, delay={LANE: 3, STREET: 1})
tidy(net, 1); tidy(net, 1)
snapshot(1)

# 2 古城：坊市方格 + 城墙 + 关厢
core = box(880, 890, 1520, 1410)
over['inner'] = core
CORE = prep(core.buffer(8))
net.kill(lambda sg: sg['era'] >= 1 and CORE.contains(Point(lerp(sg['a'], sg['b'], .5))))
xs = [880, 1008, 1136, 1264, 1392, 1520]; ys = [890, 994, 1098, 1202, 1306, 1410]
palace = box(1136, 994, 1264, 1098); over['palace'] = palace
for x in xs[1:-1]:
    if x in (1136, 1264):
        net.polyline([(x, 890), (x, 1410)], STREET, 2)
    else:
        net.polyline([(x, 890), (x, 1410)], STREET, 2)
for y in ys[1:-1]:
    if y == 1202: continue
    net.polyline([(880, y), (1520, y)], STREET, 2)
for i in range(5):
    for j in range(5):
        x0, x1, y0, y1 = xs[i], xs[i + 1], ys[j], ys[j + 1]
        if palace.contains(Point((x0 + x1) / 2, (y0 + y1) / 2)): continue
        mx, my = (x0 + x1) / 2 + rng.uniform(-8, 8), (y0 + y1) / 2 + rng.uniform(-8, 8)
        net.polyline([(x0, my), (x1, my)], LANE, 2); net.polyline([(mx, y0), (mx, y1)], LANE, 2)
net.polyline([(880, 890), (1520, 890), (1520, 1410), (880, 1410), (880, 890)], WALL, 2)
gates = [(1200, 890), (1200, 1410), (880, 1202), (1520, 1202)]
s2 = seeds_along(net, lambda sg: sg['cls'] == TRUNK, 42, rng, LANE, .75,
                 within=lambda p: not CORE.contains(Point(p)) and min(math.dist(p, g) for g in gates) < 280)
grow(net, s2, rng, 2, 80,
     pot=lambda p: math.exp(-dtr(p) / 45) * math.exp(-min(math.dist(p, g) for g in gates) / 320),
     area=lambda p: north_bank(p) and not CORE.contains(Point(p)), lens={LANE: (30, 55), STREET: (50, 80)},
     jit=.3, pbr={LANE: .35, STREET: .5}, delay={LANE: 2, STREET: 1})
grow_rounds(net, rng, 2, 120, lambda sg: sg['cls'] == TRUNK, lambda p: not CORE.contains(Point(p)) and min(math.dist(p, g) for g in gates) < 380, 42,
            pot=lambda p: math.exp(-dtr(p) / 70) * sig(min(math.dist(p, g) for g in gates), 300, 50),
            area=lambda p: north_bank(p) and not CORE.contains(Point(p)), lens={LANE: (30, 55), STREET: (50, 80)},
            jit=.3, pbr={LANE: .35, STREET: .5}, delay={LANE: 2, STREET: 1})
tidy(net, 2); tidy(net, 2)
snapshot(2)

# 3 扩城：城外自然生长 + 沿河街 + 外郭
rv = [(x, river_y(x) - 75) for x in range(620, 1900, 40)]
net.polyline(rv, STREET, 3)
diag = []
for cx, cy, ang in [(880, 890, -2.36), (1520, 890, -.79), (880, 1410, 2.6), (1520, 1410, .55)]:
    diag.append(((cx, cy), ang, STREET))
s3 = seeds_along(net, lambda sg: sg['cls'] in (TRUNK, STREET) and sg['era'] in (0, 3), 55, rng, STREET, .55,
                 within=lambda p: not CORE.contains(Point(p)) and dc(p) < 900)
s3 += seeds_along(net, lambda sg: sg['cls'] == LANE and sg['era'] == 2 and not CORE.contains(Point(lerp(sg['a'], sg['b'], .5))), 45, rng, LANE, .4)
grow(net, diag + s3, rng, 3, 460,
     pot=lambda p: .9 * math.exp(-dc(p) / 560) + .6 * math.exp(-dtr(p) / 110) * math.exp(-dc(p) / 900)
     + .5 * math.exp(-river_line.distance(Point(p)) / 110) * math.exp(-dc(p) / 700),
     area=lambda p: north_bank(p) and not CORE.contains(Point(p)), lens={LANE: (30, 55), STREET: (55, 95)},
     jit=.28, pbr={LANE: .3, STREET: .5}, delay={LANE: 2.5, STREET: 1})
grow_rounds(net, rng, 3, 560, lambda sg: sg['era'] in (0, 2, 3) and sg['cls'] in (TRUNK, STREET, LANE) and not CORE.contains(Point(lerp(sg['a'], sg['b'], .5))),
            lambda p: dc(p) < 850 and north_bank(p) and not CORE.contains(Point(p)), 50, rounds=10,
            pot=lambda p: sig(dc(p), 600, 60) + .6 * math.exp(-dtr(p) / 90) * sig(dc(p), 820, 60)
            + .3 * math.exp(-river_line.distance(Point(p)) / 100) * sig(dc(p), 750, 60),
            area=lambda p: north_bank(p) and not CORE.contains(Point(p)), lens={LANE: (30, 55), STREET: (55, 95)},
            jit=.28, pbr={LANE: .3, STREET: .5}, delay={LANE: 2.5, STREET: 1})
built = unary_union([LineString([sg['a'], sg['b']]).buffer(70) for sg in net.segs
                     if sg['alive'] and sg['cls'] in (LANE, STREET)] + [core.buffer(40)])
built = built.buffer(120).buffer(-110)
if isinstance(built, MultiPolygon): built = max(built.geoms, key=lambda g: g.area)
built = built.difference(river.buffer(12))
if isinstance(built, MultiPolygon): built = max(built.geoms, key=lambda g: g.area)
ring = built.exterior.simplify(60)
pts = chaikin(list(ring.coords)[:-1], 3)
outer = Polygon(pts).difference(river.buffer(10)).difference(mountain.buffer(50))
if isinstance(outer, MultiPolygon): outer = max(outer.geoms, key=lambda g: g.area)
over['outer'] = outer
oc = list(outer.exterior.coords)
net.polyline(oc, WALL, 3)
OUTER = prep(outer)
tidy(net, 3); tidy(net, 3)
snapshot(3)

# 4 近代：拆墙改环路、铁路车站、工厂、方格新区、过河
net.kill(lambda sg: sg['cls'] == WALL)
net.polyline([(880, 890), (1520, 890), (1520, 1410), (880, 1410), (880, 890)], ART, 4)
net.polyline(oc, ART, 4)
over['inner_gone'] = True
minY = outer.bounds[1]
rail_ctrl = [(-50, 760), (500, minY - 70), (1250, minY - 120), (1700, minY - 60), (1980, 900), (2450, 1060)]
def catmull(ps, n=16):
    out = []
    ps = [ps[0]] + ps + [ps[-1]]
    for i in range(1, len(ps) - 2):
        p0, p1, p2, p3 = ps[i - 1], ps[i], ps[i + 1], ps[i + 2]
        for k in range(n):
            t = k / n; t2, t3 = t * t, t * t * t
            out.append(tuple(.5 * ((2 * p1[d]) + (-p0[d] + p2[d]) * t + (2 * p0[d] - 5 * p1[d] + 4 * p2[d] - p3[d]) * t2
                                   + (-p0[d] + 3 * p1[d] - 3 * p2[d] + p3[d]) * t3) for d in (0, 1)))
    out.append(ps[-2]); return out
rail = catmull(rail_ctrl)
rail = [p for p in rail if 0 < p[0] < W]
net.polyline(rail, RAIL, 4)
station = min(rail, key=lambda p: math.dist(p, (1250, minY - 120)))
over['station'] = station
gate_n = min(oc, key=lambda p: math.dist(p, (1200, minY)))
net.polyline([station, (station[0], (station[1] + gate_n[1]) / 2), gate_n], ART, 4)
railline = LineString(rail)
# 方格新区：外郭以西
gx0, gx1, gy0, gy1 = 150, 900, 640, 1400
grid_area = box(gx0, gy0, gx1, gy1).difference(outer.buffer(40)).difference(nobuild.buffer(40)).difference(railline.buffer(40))
grid_area = grid_area.intersection(Polygon([(x, 0) for x in range(0, 2401, 100)] + [(x, river_y(x) - 50) for x in range(2400, -1, -40)]))
over['grid'] = grid_area
GA = prep(grid_area.buffer(1))
for i, x in enumerate(np.arange(gx0, gx1 + 1, 150)):
    ln = LineString([(x, gy0), (x, gy1)]).intersection(grid_area)
    for g in getattr(ln, 'geoms', [ln]):
        if g.length > 20: net.polyline(list(g.coords), ART if i % 3 == 0 else STREET, 4)
for j, y in enumerate(np.arange(gy0, gy1 + 1, 120)):
    ln = LineString([(gx0, y), (gx1, y)]).intersection(grid_area)
    for g in getattr(ln, 'geoms', [ln]):
        if g.length > 20: net.polyline(list(g.coords), ART if j % 3 == 1 else STREET, 4)
# 过河：桥 + 南岸新区
for bx in (860, 1560):
    y0 = river_y(bx) - 75; y1 = river_y(bx) + 110
    net.polyline([(bx, y0), (bx, y1)], ART, 4)
south = Polygon([(x, river_y(x) + 60) for x in range(0, 2401, 40)] + [(2400, 2400), (0, 2400)])
sgrid = Point(C).buffer(860).intersection(south).difference(nobuild.buffer(30))
th = math.radians(-6)
def rot(p): return (C[0] + (p[0] - C[0]) * math.cos(th) - (p[1] - C[1]) * math.sin(th), C[1] + (p[0] - C[0]) * math.sin(th) + (p[1] - C[1]) * math.cos(th))
for i, x in enumerate(np.arange(300, 2100, 150)):
    ln = LineString([rot((x, 1500)), rot((x, 2200))]).intersection(sgrid)
    for g in getattr(ln, 'geoms', [ln]):
        if g.length > 30: net.polyline(list(g.coords), ART if i % 3 == 0 else STREET, 4)
for j, y in enumerate(np.arange(1500, 2200, 125)):
    ln = LineString([rot((250, y)), rot((2150, y))]).intersection(sgrid)
    for g in getattr(ln, 'geoms', [ln]):
        if g.length > 30: net.polyline(list(g.coords), ART if j % 3 == 1 else STREET, 4)
grid_area = unary_union([grid_area, sgrid]); over['grid'] = grid_area; GA = prep(grid_area.buffer(1))
south_seed = []
grow(net, south_seed, rng, 4, 0,
     pot=lambda p: .95 * math.exp(-dc(p) / 700),
     area=lambda p: p[1] > river_y(p[0]) + 50, lens={LANE: (35, 60), STREET: (60, 100)},
     jit=.18, pbr={LANE: .35, STREET: .55}, delay={LANE: 2, STREET: 1})
grow_rounds(net, rng, 4, 90, lambda sg: sg['era'] == 4 and sg['cls'] in (ART, STREET), lambda p: p[1] > river_y(p[0]) + 50 and dc(p) < 980 and not GA.contains(Point(p)), 60,
            pot=lambda p: sig(dc(p), 760, 70), area=lambda p: p[1] > river_y(p[0]) + 50,
            lens={LANE: (35, 60), STREET: (60, 100)}, jit=.18, pbr={LANE: .35, STREET: .55}, delay={LANE: 2, STREET: 1})
s4 = seeds_along(net, lambda sg: sg['era'] in (0, 3) and sg['cls'] in (TRUNK, STREET), 70, rng, STREET, .35,
                 within=lambda p: not OUTER.contains(Point(p)) and not GA.contains(Point(p)) and dc(p) < 1000)
grow(net, s4, rng, 4, 160,
     pot=lambda p: .8 * math.exp(-dc(p) / 750),
     area=lambda p: north_bank(p) and not OUTER.contains(Point(p)) and not GA.contains(Point(p)),
     lens={LANE: (35, 60), STREET: (60, 100)}, jit=.22, pbr={LANE: .3, STREET: .5}, delay={LANE: 2, STREET: 1})
grow_rounds(net, rng, 4, 200, lambda sg: sg['cls'] in (TRUNK, ART, STREET) and not OUTER.contains(Point(lerp(sg['a'], sg['b'], .5))),
            lambda p: not OUTER.contains(Point(p)) and not GA.contains(Point(p)) and dc(p) < 950 and north_bank(p), 60,
            pot=lambda p: sig(dc(p), 850, 70),
            area=lambda p: north_bank(p) and not OUTER.contains(Point(p)) and not GA.contains(Point(p)),
            lens={LANE: (35, 60), STREET: (60, 100)}, jit=.22, pbr={LANE: .3, STREET: .5}, delay={LANE: 2, STREET: 1})
ind = unary_union([river_line.buffer(230).intersection(box(1480, 0, 2400, 2400)), railline.buffer(130)])
ind = ind.difference(outer.buffer(30)).difference(grid_area)
over['ind'] = ind
tidy(net, 4); tidy(net, 4)
snapshot(4)

# 5 都市：快速环路、放射快速路、超级街区、商务区、郊区、公园
R = 1020
ringpts = []
for k in range(96):
    a = k / 96 * 2 * math.pi
    r = R
    while r > 600 and mountain.buffer(70).contains(Point(C[0] + r * math.cos(a), C[1] + r * math.sin(a))): r -= 10
    ringpts.append((C[0] + r * math.cos(a), C[1] + r * math.sin(a)))
ringpts = chaikin(ringpts, 2)
ringpoly = Polygon(ringpts)
over['ring'] = ringpoly
for i in range(len(ringpts)):
    net.put(ringpts[i], ringpts[(i + 1) % len(ringpts)], HWY, 5)
for tr in (trunk_ns, trunk_ew):
    ln = LineString(tr).difference(ringpoly)
    for g in getattr(ln, 'geoms', [ln]):
        net.polyline(list(g.coords), HWY, 5)
for sg in net.segs:
    if sg['alive'] and sg['cls'] == TRUNK and ringpoly.contains(Point(lerp(sg['a'], sg['b'], .5))): sg['cls'] = ART
superarea = ringpoly.buffer(-25).difference(outer.buffer(60)).difference(grid_area.buffer(30)).difference(nobuild.buffer(40))
over['superarea'] = superarea
SA = prep(superarea)
clipper = ringpoly.buffer(-20).difference(core.buffer(15)).difference(nobuild.buffer(30)).difference(grid_area.buffer(15))
for i, x in enumerate(np.arange(200, 2300, 480)):
    ln = LineString([(x, 0), (x, W)]).intersection(clipper)
    for g in getattr(ln, 'geoms', [ln]):
        if g.length > 60: net.polyline(list(g.coords), ART, 5)
for j, y in enumerate(np.arange(140, 2300, 440)):
    ln = LineString([(0, y), (W, y)]).intersection(clipper)
    for g in getattr(ln, 'geoms', [ln]):
        if g.length > 60: net.polyline(list(g.coords), ART, 5)
s5 = seeds_along(net, lambda sg: sg['era'] == 5 and sg['cls'] == ART, 150, rng, STREET, .7,
                 within=lambda p: SA.contains(Point(p)))
grow(net, s5, rng, 5, 520,
     pot=lambda p: 1.0 if SA.contains(Point(p)) else 0,
     area=lambda p: SA.contains(Point(p)), lens={LANE: (55, 85), STREET: (90, 140)},
     jit=.06, pbr={LANE: .15, STREET: .45}, delay={LANE: 2, STREET: 1}, maxdepth=5)
sub_seed = []
for tr in (trunk_ns, trunk_ew, trunk_sw):
    for p in LineString(tr).difference(ringpoly.buffer(60)).interpolate(np.arange(0, 1, .08), normalized=True).geoms if False else []:
        pass
outside = seeds_along(net, lambda sg: sg['era'] == 5 and sg['cls'] == HWY and not ringpoly.buffer(-5).contains(Point(lerp(sg['a'], sg['b'], .5))) and False, 120, rng, STREET, .5)
for p in [(1215, 2280), (1200, 120), (120, 1170), (2280, 1240), (640, 2240), (2120, 1820), (420, 520), (1980, 1960)]:
    for a in (0, math.pi / 2, math.pi, -math.pi / 2):
        outside.append((p, a + rng.gauss(0, .2), STREET))
grow(net, outside, rng, 5, 260,
     pot=lambda p: 1.0 if not ringpoly.buffer(30).contains(Point(p)) else 0,
     area=lambda p: not ringpoly.buffer(30).contains(Point(p)) and not NB.contains(Point(p)),
     lens={LANE: (30, 50), STREET: (50, 80)}, jit=.5, pbr={LANE: .25, STREET: .45}, delay={LANE: 1.5, STREET: 1}, maxdepth=9)
over['cbd'] = Point(1640, 1120).buffer(330).difference(core)
over['parks'] = [palace, river.buffer(70).difference(river).intersection(box(700, 0, 1750, 2400))]
tidy(net, 5); tidy(net, 5)
snapshot(5)

# ---------------- 街区与地块 ----------------
def split(poly, target, r, depth=0):
    if poly.area < target * 1.7 or depth > 12: return [poly]
    obb = poly.minimum_rotated_rectangle
    c = list(obb.exterior.coords)
    e1, e2 = sub(c[1], c[0]), sub(c[2], c[1])
    long = e1 if math.hypot(*e1) >= math.hypot(*e2) else e2
    o = c[0] if long is e1 else c[1]
    L = math.hypot(*long); u = (long[0] / L, long[1] / L); v = (-u[1], u[0])
    f = r.uniform(.4, .6)
    m = (o[0] + u[0] * L * f, o[1] + u[1] * L * f)
    big = 5000
    half = Polygon([(m[0] + v[0] * big, m[1] + v[1] * big), (m[0] - v[0] * big, m[1] - v[1] * big),
                    (m[0] - v[0] * big - u[0] * big, m[1] - v[1] * big - u[1] * big),
                    (m[0] + v[0] * big - u[0] * big, m[1] + v[1] * big - u[1] * big)])
    out = []
    for piece in (poly.intersection(half), poly.difference(half)):
        for g in getattr(piece, 'geoms', [piece]):
            if isinstance(g, Polygon) and g.area > 30: out += split(g, target, r, depth + 1)
    return out

def zone_of(stage, ov, c, rb):
    P = Point(c)
    if ov['palace'] is not None and stage >= 2 and ov['palace'].contains(P): return 'park' if stage >= 5 else 'palace'
    if stage >= 5 and any(pk.contains(P) for pk in ov['parks']): return 'park'
    if stage >= 4 and ov['ind'] is not None and ov['ind'].contains(P) and not (ov['outer'] and ov['outer'].contains(P)): return 'ind'
    if stage >= 5 and ov['cbd'].contains(P): return 'cbd'
    if stage >= 4 and ov['grid'] is not None and ov['grid'].contains(P): return 'mid' if stage >= 5 and rb < .45 else 'grid'
    if stage >= 5 and ov['superarea'].contains(P): return 'slab'
    if stage >= 5 and not ov['ring'].contains(P): return 'suburb'
    if stage >= 5 and ov['outer'].contains(P) and not ov['inner'].contains(P) and rb < .45: return 'mid'
    if stage >= 4 and P.y > river_y(P.x): return 'mid'
    return 'old'
TARGET = dict(old=520, palace=99999, grid=1700, mid=1100, ind=7000, slab=16000, cbd=2600, suburb=800, park=1e9)

def buildings(z, lot, r):
    inner = lot.buffer(-{'old': 1.2, 'grid': 3, 'mid': 4, 'ind': 7, 'slab': 5, 'cbd': 7, 'suburb': 5, 'palace': 14}[z])
    if inner.is_empty: return []
    if z in ('old', 'grid', 'mid'):
        return [inner]
    if z == 'palace':
        c = lot.centroid; return [box(c.x - 40, c.y - 22, c.x + 40, c.y + 22), box(c.x - 25, c.y - 60, c.x + 25, c.y - 38), box(c.x - 25, c.y + 38, c.x + 25, c.y + 58)]
    if z == 'ind':
        return [affinity.scale(lot.minimum_rotated_rectangle, .72, .72).intersection(inner)]
    if z == 'cbd':
        c = inner.representative_point(); s = r.uniform(16, 26)
        t = box(c.x - s, c.y - s, c.x + s, c.y + s)
        return [t] if inner.contains(t) else [inner.buffer(-4)]
    if z == 'suburb':
        c = inner.representative_point(); t = box(c.x - 6, c.y - 7, c.x + 6, c.y + 7)
        return [t] if inner.contains(t) else []
    if z == 'slab':
        obb = lot.minimum_rotated_rectangle; cc = list(obb.exterior.coords)
        e = max((sub(cc[1], cc[0]), sub(cc[2], cc[1])), key=lambda v: math.hypot(*v))
        ang = math.degrees(math.atan2(e[1], e[0]))
        ang = (ang + 90) % 180 - 90
        if abs(ang) > 35: ang = ang - 90 if ang > 0 else ang + 90
        if abs(ang) > 35: ang = 0
        c0 = inner.centroid
        rin = affinity.rotate(inner, -ang, origin=c0)
        x0, y0, x1, y1 = rin.bounds; out = []
        for (sw, sd, gx, gy) in ((40, 12, 47, 29), (16, 16, 26, 26)):
            y = y0 + 4
            while y + sd < y1:
                x = x0 + 4
                while x + sw < x1:
                    t = box(x, y, x + sw, y + sd)
                    if rin.contains(t): out.append(affinity.rotate(t, ang, origin=c0))
                    elif sw > 20 and rin.contains(box(x, y, x + 16, y + sd)): out.append(affinity.rotate(box(x, y, x + 16, y + sd), ang, origin=c0))
                    x += gx
                y += gy
            if len(out) >= 3: break
        return out
    return []

def city(stage, segs, ov):
    lines = [LineString([s['a'], s['b']]) for s in segs]
    lines.append(box(0, 0, W, W).exterior)
    faces = list(polygonize(unary_union(lines)))
    roadbuf = unary_union([LineString([s['a'], s['b']]).buffer(HW[s['cls']], cap_style='flat' if s['cls'] == RAIL else 'round') for s in segs])
    urban_parts = [LineString([s['a'], s['b']]).buffer(48) for s in segs if s['cls'] in (LANE, STREET)]
    if stage >= 2: urban_parts.append(ov['inner'])
    if stage >= 3: urban_parts.append(ov['outer'])
    if stage >= 4: urban_parts.append(ov['grid'])
    if stage >= 5:
        urban_parts.append(ov['superarea'])
        urban_parts += [LineString([s['a'], s['b']]).buffer(40) for s in segs if s['cls'] == ART]
    urban = unary_union(urban_parts).difference(roadbuf).difference(nobuild)
    U = prep(urban)
    blocks = []
    for f in faces:
        if not U.intersects(f): continue
        g = f.intersection(urban)
        for p in getattr(g, 'geoms', [g]):
            if isinstance(p, Polygon) and p.area > 150: blocks.append(p)
    lots = []
    for b in blocks:
        c = b.representative_point()
        rb = random.Random(int(c.x) * 7919 + int(c.y)).random()
        z = zone_of(stage, ov, (c.x, c.y), rb)
        r = random.Random(int(c.x) * 31 + int(c.y) * 17 + stage)
        if z == 'park':
            lots.append((z, b, [])); continue
        for lot in split(b, TARGET[z], r):
            lots.append((z, lot, buildings(z, lot, r)))
    return blocks, lots, roadbuf

# ---------------- 画图 ----------------
PX = 2400  # 画布像素(画完缩一半抗锯齿)
S = PX / W
COL = dict(land=(245, 244, 240), urban=(238, 235, 229), bld=(222, 217, 208), bldo=(206, 200, 190),
           water=(170, 211, 245), mount=(205, 228, 196), park=(197, 231, 201),
           old=(225, 214, 199), slab=(206, 205, 218), cbd=(176, 172, 194), ind=(226, 218, 232),
           lane=(255, 255, 255), lane_o=(222, 222, 222), art=(255, 236, 168), art_o=(236, 198, 110),
           hwy=(251, 191, 119), hwy_o=(226, 150, 74), rail=(150, 150, 150), wall=(150, 118, 98))
FONT = ImageFont.truetype("C:/Windows/Fonts/msyhbd.ttc", 46)
FONT_S = ImageFont.truetype("C:/Windows/Fonts/msyh.ttc", 30)
def P_(p): return (p[0] * S, p[1] * S)
def poly(d, g, fill, outline=None, w=1):
    for p in getattr(g, 'geoms', [g]):
        if isinstance(p, Polygon) and not p.is_empty:
            d.polygon([P_(c) for c in p.exterior.coords], fill=fill, outline=outline, width=w)
            for h in p.interiors: d.polygon([P_(c) for c in h.coords], fill=COL['land'])
TITLES = {1: '一期 聚落', 2: '二期 古城', 3: '三期 扩城', 4: '四期 近代', 5: '五期 都市'}
SUBS = {1: '十字路口长出集市，房子沿路排开', 2: '坊市方格、城墙四门，门外长出关厢', 3: '城外顺大路和河岸自然生长，再圈外郭',
        4: '拆墙改环路，铁路车站、河边工厂、方格新区、过河', 5: '快速环路、超级街区、商务区高楼、郊区，旧城街巷不动'}
imgs = []
for stage, segs, ov in snap:
    blocks, lots, roadbuf = city(stage, segs, ov)
    im = Image.new('RGB', (PX, PX), COL['land']); d = ImageDraw.Draw(im)
    poly(d, mountain, COL['mount'])
    for b in blocks: poly(d, b, COL['urban'])
    for z, lot, bl in lots:
        if z == 'park': poly(d, lot, COL['park']); continue
        fill = COL['old'] if z in ('old', 'palace') else COL['slab'] if z == 'slab' else COL['cbd'] if z == 'cbd' else COL['ind'] if z == 'ind' else COL['bld']
        for g in bl:
            if z == 'cbd':
                poly(d, affinity.translate(g, 7, 7), (190, 186, 196))
            poly(d, g, fill, COL['bldo'], 1)
    poly(d, river, COL['water'])
    W_ = {LANE: 4, STREET: 7, ART: 12, TRUNK: 10, HWY: 18}
    for pass_ in (0, 1):
        for cls in (LANE, STREET, TRUNK, ART, HWY):
            for s in segs:
                if s['cls'] != cls: continue
                w = W_[cls] * S / 1.0
                if pass_ == 0:
                    if cls == LANE: continue
                    col = COL['hwy_o'] if cls == HWY else COL['art_o'] if cls in (ART, TRUNK) else COL['lane_o']
                    d.line([P_(s['a']), P_(s['b'])], fill=col, width=int(w + 4))
                else:
                    col = COL['hwy'] if cls == HWY else COL['art'] if cls in (ART, TRUNK) else COL['lane']
                    d.line([P_(s['a']), P_(s['b'])], fill=col, width=int(w))
            # 圆头接缝
            if pass_ == 1:
                for s in segs:
                    if s['cls'] == cls and cls != LANE:
                        rr = W_[cls] * S / 2
                        col = COL['hwy'] if cls == HWY else COL['art'] if cls in (ART, TRUNK) else COL['lane']
                        for q in (s['a'], s['b']):
                            x, y = P_(q); d.ellipse([x - rr, y - rr, x + rr, y + rr], fill=col)
    for s in segs:
        if s['cls'] == RAIL:
            d.line([P_(s['a']), P_(s['b'])], fill=COL['rail'], width=6)
            a, b = P_(s['a']), P_(s['b'])
            L = math.dist(a, b); n = int(L // 22)
            for k in range(n):
                p = lerp(a, b, (k + .5) / max(n, 1))
                d.line([p, lerp(p, b, 9 / L)], fill=(255, 255, 255), width=3)
        if s['cls'] == WALL:
            d.line([P_(s['a']), P_(s['b'])], fill=COL['wall'], width=int(14 * S))
    if stage >= 4 and 'station' in ov:
        x, y = P_(ov['station']); d.rectangle([x - 40, y - 18, x + 40, y + 18], fill=(218, 220, 224), outline=(150, 150, 150), width=2)
    small = im.resize((1200, 1200), Image.LANCZOS)
    dd = ImageDraw.Draw(small)
    dd.rectangle([0, 0, 1200, 96], fill=(255, 255, 255))
    dd.text((24, 8), TITLES[stage], font=FONT, fill=(60, 64, 67))
    dd.text((300, 26), SUBS[stage], font=FONT_S, fill=(95, 99, 104))
    dd.rectangle([40, 1150, 290, 1158], fill=(95, 99, 104)); dd.text((40, 1112), '500 米', font=FONT_S, fill=(95, 99, 104))
    small.save(os.path.join(OUT, f'stage{stage}.png'))
    imgs.append(small)
    print('stage', stage, 'segs', len(segs), 'blocks', len(blocks), 'lots', len(lots))

sheet = Image.new('RGB', (1800, 1200), (255, 255, 255))
for i, im in enumerate(imgs):
    t = im.resize((600, 600), Image.LANCZOS)
    sheet.paste(t, ((i % 3) * 600, (i // 3) * 600))
lg = ImageDraw.Draw(sheet)
items = [('小巷/街道', COL['lane'], COL['lane_o']), ('主干道', COL['art'], COL['art_o']), ('快速路', COL['hwy'], COL['hwy_o']),
         ('城墙', COL['wall'], COL['wall']), ('铁路', COL['rail'], COL['rail']), ('河', COL['water'], COL['water']),
         ('公园/山林', COL['park'], COL['park']), ('古城民居', COL['old'], COL['bldo']), ('住宅楼', COL['slab'], COL['bldo']),
         ('商务区', COL['cbd'], COL['bldo']), ('工厂', COL['ind'], COL['bldo'])]
f2 = ImageFont.truetype("C:/Windows/Fonts/msyh.ttc", 24)
for k, (t, c, o) in enumerate(items):
    y = 640 + k * 46
    lg.rectangle([1230, y, 1290, y + 26], fill=c, outline=o, width=2)
    lg.text((1306, y - 4), t, font=f2, fill=(60, 64, 67))
sheet.save(os.path.join(OUT, 'sheet.png'))
print('done')
