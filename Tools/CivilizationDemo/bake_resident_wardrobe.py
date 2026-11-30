"""Bake civilian clothes onto the shipped Han RT rest pose. Requires NumPy.

Run from any directory, or add --check for a byte-for-byte reproducibility check.
Only this offline tool constructs geometry. An active town decompresses one mesh
per visible culture and all use the original animation atlas and one material.
"""

import math
from pathlib import Path
import struct
import sys
import zlib

import numpy as np

from resident_outfits import EDGE, LEATHER, LINEN, MAIN, OUTFITS, SECOND, SKIN, TROUSER


HAN = Path(__file__).resolve().parents[2] / "Assets/ORBIS/Resources/ORBIS/CivilizationDemo/Han"
# Stable IDs in the Han RT export; the head and eyes have different pose handles.
HEAD, LEFT_EYE, RIGHT_EYE = 242, 243, 244
CENTER = .026


def read_source():
    data = (HAN / "Pingmin.bytes").read_bytes()
    magic, nv, ni, handles, frames, rows, clips = struct.unpack_from("<4s6I", data)
    assert (magic, handles, rows, clips) == (b"HNV1", 245, 22, 3)
    offset = 52 + clips * 12 + rows * 16
    v = np.frombuffer(data, "<f4", nv * 14, offset).reshape(nv, 14)
    indices = np.frombuffer(data, "<u2", ni, offset + v.nbytes).reshape(-1, 3)
    atlas = np.frombuffer(data, "<f4", frames * handles * 12, offset + v.nbytes + indices.nbytes)
    return v, indices, atlas.reshape(frames, handles, 3, 4)


def normals(value):
    return value / np.maximum(1e-9, np.linalg.norm(value, axis=-1, keepdims=True))


def common_body(v, triangles):
    # Keep the source limb volumes, joints and face coordinates. At town scale
    # every second source latitude and longitude describes the same silhouette.
    output, faces = [], []
    for handle in [*range(35), HEAD, LEFT_EYE, RIGHT_EYE]:
        indices = np.flatnonzero(v[:, 6] == handle)
        part = v[indices]
        tris = triangles[v[triangles[:, 0], 6] == handle].astype(int) - indices[0]
        if handle < 35:
            around = 7
            samples = [0] + [1 + (j - 1) * 14 + i for j in [2, 4, 6, 8] for i in range(0, 14, 2)] + [127]
            part = part[samples]
            tris = []
            def at(ring, i):
                if ring == 0:
                    return 0
                if ring == 5:
                    return len(part) - 1
                return 1 + (ring - 1) * around + i % around
            for j in range(5):
                for i in range(around):
                    if j:
                        tris.append((at(j, i), at(j, i + 1), at(j + 1, i)))
                    if j < 4:
                        tris.append((at(j, i + 1), at(j + 1, i + 1), at(j + 1, i)))
        elif handle == HEAD:
            # Retain locally averaged FaceGen coordinates for the pixel face shader.
            cells = np.floor(part[:, :3] / .013).astype(int)
            _, remap = np.unique(cells, axis=0, return_inverse=True)
            groups = np.bincount(remap)
            low = np.zeros((len(groups), part.shape[1]))
            np.add.at(low, remap, part)
            low /= groups[:, None]
            low[:, 3:6] = normals(low[:, 3:6])
            tris = remap[tris]
            tris = tris[(tris[:, 0] != tris[:, 1]) & (tris[:, 1] != tris[:, 2]) & (tris[:, 0] != tris[:, 2])]
            _, distinct = np.unique(np.sort(tris, axis=1), axis=0, return_index=True)
            tris = tris[np.sort(distinct)]
            part = low
        faces.extend(np.asarray(tris, dtype=int) + len(output))
        output.extend(part)
    core = np.array(output,dtype="<f4")
    core[core[:,6] < 35, 9:] = 0
    return core, np.array(faces,dtype="<u2")


def limb(x, y):
    if y >= 1.22:
        return 18
    if y >= 1.04:
        return 19
    if y >= .86:
        return 20
    # The skirt spans both legs. Follow the thigh above the knee and the shin below.
    group = 0 if x < CENTER else 9
    return group + (0 if y > .73 else 1 if y > .60 else 2 if y > .49 else 4 if y > .34 else 5)


class Tailor:
    def __init__(self, core, palette_start, leg):
        core_v, indices = core
        v = core_v.copy()
        self.roles = {MAIN: 6, SECOND: palette_start + 2, EDGE: palette_start + 3,
                      LINEN: palette_start + 4, TROUSER: palette_start + 5}
        handles = v[:, 6].astype(int)
        for h in range(35):
            part = handles == h
            if h < 18:
                local = h % 9
                pigment = 11 if local >= 7 else SKIN if leg == "bare" else self.color(TROUSER)
                if leg == "boots" and 3 < local < 7:
                    pigment = LEATHER
            elif h <= 21:
                pigment = self.color(MAIN)
            elif h == 22:
                pigment = LEATHER
            elif h in (23,28):
                pigment = self.color(MAIN)
            else:
                pigment = SKIN
            v[part, 7:9] = pigment
            v[part, 9:] = 0
        self.limb_pigments = bytes(int(v[handles == h, 7][0]) for h in range(35))
        self.vertices = v.tolist()
        self.faces = indices.tolist()
        self.front = []

    def color(self, role):
        return self.roles.get(role, role)

    def polygon(self, points, pigment, handle, outside, optional=False):
        points = np.asarray(points, dtype=float)
        n = np.cross(points[1] - points[0], points[2] - points[0])
        if np.linalg.norm(n) < .00000005:
            return
        if np.dot(n, outside) < 0:
            points = points[::-1]
            n = -n
        n = normals(n)
        first = len(self.vertices)
        row = self.color(pigment)
        for p in points:
            joint = handle(*p) if callable(handle) else handle
            self.vertices.append([*p, *n, joint, row, row, 4 if optional else 0, 0, 0, 0, 0])
        for k in range(1, len(points) - 1):
            self.faces.append([first, first + k, first + k + 1])

    def shell(self, levels, colors, handle, sectors=10, arc=(0, 360), profile=None, optional=False):
        # A ring is (metre height, two radii, x centre, z centre). A profile may
        # cut a notch or vary drape along the hem without changing the rig.
        angle = np.linspace(math.radians(arc[0]), math.radians(arc[1]), sectors + 1)
        rings = []
        for level, (y, rx, rz, cx, cz) in enumerate(levels):
            ring = []
            for a in angle:
                x, z = math.sin(a), math.cos(a)
                lift = profile(level, a) if profile else 0
                ring.append((cx + rx * x, y + lift, cz + rz * z))
            rings.append(ring)
        for j, col in enumerate(colors):
            for k in range(sectors):
                a = .5 * (angle[k] + angle[k + 1])
                pigment = col(k) if callable(col) else col
                self.polygon([rings[j][k], rings[j][k+1], rings[j+1][k+1], rings[j+1][k]],
                             pigment, handle, [math.sin(a), 0, math.cos(a)], optional)
        if arc[1] - arc[0] == 360:
            for j, sign, col in [(0, -1, colors[0]), (-1, 1, colors[-1])]:
                y, _, _, cx, cz = levels[j]
                for k in range(sectors):
                    self.polygon([(cx, y, cz), rings[j][k], rings[j][k + 1]], col(k) if callable(col) else col,
                                 handle, (0, sign, 0), optional)

    def coat(self, hem, flare, cut, sleeve_width, sleeve_end):
        # Section widths are half-widths across the figure. The hem cut is visible
        # in the silhouette and has an actual thickness/contrasting woven border.
        hip_z = min(.110, max(0, (.96 - hem) * .23))
        depth = .133 + (flare - .17) * .46
        base = [(hem, flare, depth, CENTER, hip_z), (hem+.037, flare*.995, depth, CENTER, hip_z),
                (max(.965, hem+.065), .165, .126, CENTER, -.002),
                (1.038, .158, .115, CENTER, -.004), (1.25, .179, .126, CENTER, -.002),
                (1.347, .184, .109, CENTER, -.004), (1.397, .068, .062, CENTER, -.006)]
        self.front = base
        def profile(level, a):
            if level > 1:
                return 0
            if cut == "split":
                return .13 * max(0, math.cos(2*a)) ** 10
            if cut == "wrap":
                return .11 * math.sin(a) - .025 * math.cos(a)
            if cut == "petal":
                return .055 * math.cos(5*a)
            if cut == "tails":
                return .12 * math.cos(a)
            if cut == "point":
                return .075 * abs(math.sin(a)) - .04
            return 0
        self.shell(base, [EDGE, MAIN, MAIN, MAIN, MAIN, MAIN],
                   lambda x, y, z: limb(x, y), 16, profile=profile)
        for side in [-1, 1]:
            end = sleeve_end[(side + 1) // 2] if isinstance(sleeve_end,tuple) else sleeve_end
            def arm_x(y):
                return CENTER + side * (.171 + (1.38-y) * .12)
            def arm(_x, y, _z):
                return (23 if side < 0 else 28) + (0 if y > 1.23 else 1 if y > 1.093 else 2 if y > .947 else 3)
            mid = (end + 1.345) * .5
            sleeve = [(end, sleeve_width), (end+.032, sleeve_width), (mid, sleeve_width*.84),
                      (1.35, .062), (1.39, .033)]
            self.shell([(y, rx, rx*.90, arm_x(y), -.010 + (1.34-y)*.023) for y, rx in sleeve],
                       [EDGE, MAIN, MAIN, MAIN], arm, 8)

    def surface(self, x, y):
        ry = [level[0] for level in self.front]
        rx, rz, cz = [np.interp(y, ry, [level[k] for level in self.front]) for k in (1, 2, 4)]
        return cz + rz * math.sqrt(max(.08, 1 - (x / rx) ** 2)) + .013

    def panel(self, corners, pigment, depth=0):
        points = [(CENTER+x, y, self.surface(x, y) + depth) for x, y in corners]
        self.polygon(points, pigment, lambda x,y,z: limb(x,y), (0,0,1))

    def strap(self, x0, y0, x1, y1, width, pigment, depth=.003):
        # Splitting the ribbon at the waist and chest keeps it against rounded
        # cloth and lets each end follow its own joint when the resident bends.
        cuts = sorted([y0, y1] + [y for y in [.82, .96, 1.04, 1.18, 1.25, 1.345] if min(y0,y1)<y<max(y0,y1)])
        def x(y):
            return x0 + (x1-x0) * (y-y0) / (y1-y0)
        for lo, hi in zip(cuts, cuts[1:]):
            self.panel([(x(lo)-width/2,lo),(x(lo)+width/2,lo),(x(hi)+width/2,hi),(x(hi)-width/2,hi)],pigment,depth)

    def sash(self, y, width, color, slope=0):
        levels = []
        for h in (y, y+width):
            ry = [r[0] for r in self.front]
            rx, rz, cz = [np.interp(h, ry, [r[k] for r in self.front]) for k in (1,2,4)]
            levels.append((h,rx+.011,rz+.014,CENTER,cz))
        self.shell(levels, [color], lambda x,y,z:limb(x,y), 12, profile=lambda j,a:slope*math.sin(a))

    def mantle(self, drop, width=.23, opening=33, slope=0, color=SECOND):
        levels = [(1.37-drop,width,.151,CENTER,-.022),(1.40-drop,width,.15,CENTER,-.021),
                  (1.315,max(.229,width*.94),.150,CENTER,-.010),(1.402,.078,.074,CENTER,-.005)]
        def drape(j, a):
            return ((1+math.cos(a))*.22*drop + slope*math.sin(a)) if j<2 else 0
        self.shell(levels,[EDGE,color,color],lambda x,y,z:limb(x,y),12,(opening,360-opening),drape)

    def hat(self, profile, colors, sides=12, shift=0):
        # Measurements above the hairline. A fifth field can offset each individual
        # ring for a folded cap, slouched hood or the hanging end of a knitted hat.
        levels = []
        for level in profile:
            y, rx, rz, *offset = level
            levels.append((1.602+y,rx,rz,.030+shift+(offset[0] if offset else 0),
                           -.004+(offset[1] if len(offset)>1 else 0)))
        self.shell(levels, colors, HEAD, sides)

    def headcloth(self, length, radius=.12, opening=46, pigment=LINEN):
        self.shell([(1.63-length,radius*1.29,.12,CENTER,-.020),(1.66-length,radius*1.27,.12,CENTER,-.019),
                    (1.604,radius,.111,CENTER,-.003),(1.675,.088,.094,CENTER,-.003)],
                   [EDGE,pigment,pigment],lambda x,y,z:HEAD if y>1.44 else 18,12,(opening,360-opening),
                   lambda j,a:.034*math.cos(a) if j<2 else 0)

    def leaf(self, a, b, width, color, handle=HEAD, optional=False):
        # A creased pointed leaf, ear, quill or tie. The ridge remains visible in
        # profile; both panels are ordinary posed triangles in all shader passes.
        a, b = np.array(a, dtype=float), np.array(b, dtype=float)
        a[0] += CENTER
        b[0] += CENTER
        mid = a*.42 + b*.58
        breadth = normals(np.cross(b-a, (0,0,1))) * width
        ridge = mid + (0,0,width*.48)
        for side in [-1,1]:
            corner = mid + side*breadth
            self.polygon([a,corner,ridge],color,handle,(0,0,1),optional)
            self.polygon([ridge,corner,b],color,handle,(0,0,1),optional)
            self.polygon([a,b,corner],color,handle,(0,0,-1),optional)

    def box(self, x, y, z, w, h, d, color, handle=18, optional=False):
        centers = np.array([CENTER+x,y,z])
        dims = np.array([w,h,d])*.5
        corners = np.array([centers+dims*[i,j,k] for i in [-1,1] for j in [-1,1] for k in [-1,1]])
        for face in [[0,1,3,2],[4,6,7,5],[0,4,5,1],[2,3,7,6],[0,2,6,4],[1,5,7,3]]:
            points = corners[face]
            self.polygon(points,color,handle,points.mean(axis=0)-centers,optional)

    def pouch(self, side, width=.112, optional=True):
        x = side*.166
        self.box(x,.912,.073,width,.146,.071,LEATHER,20,optional)
        self.box(x,.945,.111,width*.98,.053,.016,EDGE,20,optional)


def ramp(hex_color):
    color = np.frombuffer(bytes.fromhex(hex_color), dtype="u1").astype(float)
    return np.array([np.r_[np.clip(np.round(color*factor+offset),0,255),0]
                     for factor,offset in [(.47,0),(.73,0),(1,0),(.83,41)]],dtype="u1")


def bake():
    v, f, atlas = read_source()
    core = common_body(v, f)
    # Three additional pigments extend the existing complexion selection.
    extra = [ramp(color) for color in ("9d6b50","81523a","694533")]
    blocks = []
    for family, (colors, skins, leg, hem, flare, cut, cuff, end, sew) in sorted(OUTFITS.items()):
        start = 22 + len(extra)
        extra += [ramp(col) for col in colors.split()]
        assert len(colors.split()) == 6 and len(skins) == 4
        art = Tailor(core,start,leg)
        art.coat(hem,flare,cut,cuff,end)
        sew(art)
        points = np.array(art.vertices,dtype="<f4")
        faces = np.array(art.faces,dtype="<u2")
        handles = points[:,6].astype(int)
        p = np.c_[points[:,:3],np.ones(len(points))]
        posed = np.stack([np.einsum("vij,vj->vi", frame[handles], p) for frame in atlas])
        bounds = np.array([posed.min(axis=(0,1)),posed.max(axis=(0,1))],dtype="<f4")
        # The common face and limbs have the same topology across every culture.
        # Store them once, plus 35 pigment choices and the tailored surfaces.
        extra_v, extra_f = points[len(core[0]):], faces[len(core[1]):]
        raw = (struct.pack("<2I",len(extra_v),extra_f.size)+bounds.tobytes()+art.limb_pigments
               +extra_v.tobytes()+extra_f.tobytes())
        comp = zlib.compressobj(9,wbits=-15)
        blocks.append((family.encode("ascii"),(start,start+1,*skins),comp.compress(raw)+comp.flush()))
    palette = np.array(extra,dtype="u1").tobytes()
    common = core[0].tobytes() + core[1].tobytes()
    comp = zlib.compressobj(9,wbits=-15)
    packed = comp.compress(common) + comp.flush()
    prefix = (struct.pack("<4sHH",b"RWT2",len(blocks),len(extra)) + palette
              + struct.pack("<3I",len(core[0]),core[1].size,len(packed)) + packed)
    position = len(prefix) + sum(1+len(name)+20 for name,_,_ in blocks)
    index = bytearray()
    for name, look, payload in blocks:
        index.extend(bytes([len(name)]) + name + struct.pack("<6H2I",*look,position,len(payload)))
        position += len(payload)
    return prefix + index + b"".join(block[2] for block in blocks)


if __name__ == "__main__":
    path = HAN / "ResidentWardrobe.bytes"
    content = bake()
    if "--check" in sys.argv:
        assert content == path.read_bytes(), "Resident wardrobe differs from its authored source"
    else:
        path.write_bytes(content)
    print(f"{len(OUTFITS)} compact resident meshes, {len(content):,} bytes")
