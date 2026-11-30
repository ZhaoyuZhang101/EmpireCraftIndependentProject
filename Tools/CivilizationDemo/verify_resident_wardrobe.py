"""Check the shipping resident meshes against the registered families and the real pose atlas."""

from pathlib import Path
import hashlib
import re
import struct
import zlib

import numpy as np


ROOT = Path(__file__).resolve().parents[2]
HAN = ROOT / "Assets/ORBIS/Resources/ORBIS/CivilizationDemo/Han"
RULES = ROOT / "Assets/EmpireCraft/Data/Locales/Cultures"


def read_wardrobe():
    data = (HAN / "ResidentWardrobe.bytes").read_bytes()
    magic, count, rows = struct.unpack_from("<4sHH", data)
    assert magic == b"RWT2" and len(data) < 650000
    palette = np.frombuffer(data, "u1", rows * 16, 8).reshape(rows, 4, 4)
    offset = 8 + palette.nbytes
    base_v, base_i, size = struct.unpack_from("<3I",data,offset)
    offset += 12
    shared = zlib.decompress(data[offset:offset+size],-15)
    core = np.frombuffer(shared,"<f4",base_v*14).reshape(-1,14)
    core_faces = np.frombuffer(shared,"<u2",base_i,core.nbytes).reshape(-1,3)
    assert len(shared) == core.nbytes + core_faces.nbytes
    offset += size
    outfits = {}
    for _ in range(count):
        size = data[offset]
        family = data[offset + 1:offset + 1 + size].decode("ascii")
        offset += 1 + size
        main, other, *skin, start, compressed = struct.unpack_from("<6H2I", data, offset)
        offset += struct.calcsize("<6H2I")
        chunk = zlib.decompress(data[start:start + compressed], -15)
        nv, ni = struct.unpack_from("<2I", chunk)
        bounds = np.frombuffer(chunk, "<f4", 6, 8).reshape(2, 3)
        pigments = np.frombuffer(chunk,"u1",35,32)
        body = core.copy()
        limbs = body[:,6] < 35
        body[limbs,7:9] = pigments[body[limbs,6].astype(int),None]
        extra_v = np.frombuffer(chunk, "<f4", nv * 14, 67).reshape(nv, 14)
        extra_f = np.frombuffer(chunk, "<u2", ni, 67 + extra_v.nbytes).reshape(-1, 3)
        assert len(chunk) == 67 + extra_v.nbytes + extra_f.nbytes
        vertices = np.concatenate([body,extra_v])
        faces = np.concatenate([core_faces,extra_f])
        assert family not in outfits
        outfits[family] = (vertices, faces, bounds, (main, other, *skin))
    return outfits, palette


def source():
    data = (HAN / "Pingmin.bytes").read_bytes()
    _, nv, ni, controls, frames, rows, clips = struct.unpack_from("<4s6I", data)
    offset = 52 + 12 * clips
    palette = np.frombuffer(data, "u1", rows * 16, offset).reshape(rows, 4, 4)
    offset += palette.nbytes
    vertices = np.frombuffer(data, "<f4", nv * 14, offset).reshape(nv, 14)
    offset += vertices.nbytes
    faces = np.frombuffer(data, "<u2", ni, offset).reshape(-1, 3)
    offset += faces.nbytes
    atlas = np.frombuffer(data, "<f4", frames * controls * 12, offset).reshape(frames, controls, 3, 4)
    return vertices, faces, palette, atlas


def verify():
    names = {re.search(r'"name"\s*:\s*"([^"]+)"', path.read_text("utf-8-sig")).group(1)
             for path in RULES.glob("Culture_*/CultureRule.jsonc")}
    outfits, extra = read_wardrobe()
    assert set(outfits) == (names - {"Huaxia"}) | {"Neutral"}, (names, outfits.keys())
    _, _, original, atlas = source()
    palette = np.concatenate([original, extra])
    signatures, tunics = set(), set()
    tris, points = [], []
    for family, (v, f, bounds, look) in outfits.items():
        assert np.isfinite(v).all() and f.max() < len(v) and np.all(f[:, 0] != f[:, 1]), family
        assert np.allclose(np.linalg.norm(v[:, 3:6], axis=1), 1, atol=.003), family
        assert len(f) < 6500, (family, len(f))
        assert max(look) < len(palette) and np.all((v[:, 7:9] >= 0) & (v[:, 7:9] < len(palette))), family
        assert np.all(v[f, 7:10] == v[f[:, :1], 7:10]), (family, "mixed flat material")
        assert len(set(v[:, 7])) >= 8 and look[0] != look[1] and look[0] not in tunics, family
        tunics.add(look[0])
        handles = v[:, 6].astype(int)
        assert handles.min() >= 0 and handles.max() < atlas.shape[1] and len(set(handles)) >= 28, family
        rest = np.c_[v[:, :3], np.ones(len(v))]
        posed = np.stack([np.einsum("vij,vj->vi", frame[handles], rest) for frame in atlas])
        assert np.all(posed >= bounds[0] - .0001) and np.all(posed <= bounds[1] + .0001), family
        assert np.all(posed[:, :, 1].min(axis=1) < .045), (family, "floating feet")
        hand = handles == 32
        foot = handles == 7
        head = v[:, 9] == 3
        assert np.ptp(posed[48:68, foot, 2].mean(axis=1)) > .4, (family, "walk")
        assert np.ptp(posed[68:, hand].mean(axis=1), axis=0).max() > .18, (family, "work")
        assert np.ptp(posed[:48, head], axis=0).max() > .03, (family, "idle")
        signature = hashlib.sha256(v[:, :3].tobytes() + f.tobytes()).digest()
        assert signature not in signatures, (family, "identical geometry")
        signatures.add(signature)
        tris.append(len(f))
        points.append(len(v))
    print(f"{len(names)} registered cultures and neutral fallback; {len(outfits)} wardrobe meshes plus original Huaxia.")
    print(f"{min(points)}–{max(points)} vertices, {min(tris)}–{max(tris)} triangles per wardrobe mesh; "
          f"all {len(atlas)} posed bounds, grounded feet, walk, work and idle checked.")


if __name__ == "__main__":
    verify()
