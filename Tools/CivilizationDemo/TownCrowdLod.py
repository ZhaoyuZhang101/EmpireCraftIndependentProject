"""Bake animated street LODs from the shipped cultural outfits and Han pose rig."""
import struct
import sys
import zlib

import numpy as np

from verify_resident_identities import body, deform, read_identities
from verify_resident_wardrobe import HAN, source


def simplify(vertices, triangles):
    # Retain the rigid pose handle and all three flat pigment/pattern channels.
    # Never average across a cuff, a patch of skin, or a different animated limb.
    cell = np.where(vertices[:, 1] < .14, .04, np.where(vertices[:, 1] > 1.45, .061, .105))
    cells = np.rint(vertices[:, :3] / cell[:, None])
    keys = np.column_stack((vertices[:, 6:10], cells)).astype(np.int32)
    _, mapping = np.unique(keys, axis=0, return_inverse=True)
    counts = np.bincount(mapping)
    result = np.column_stack([np.bincount(mapping, vertices[:, i]) / counts for i in range(14)])
    normal = result[:, 3:6]
    normal /= np.maximum(np.linalg.norm(normal, axis=1)[:, None], 1e-8)
    faces = mapping[triangles]
    keep = np.all(faces != np.roll(faces, 1, axis=1), axis=1)
    faces = faces[keep]
    _, first = np.unique(np.sort(faces, axis=1), axis=0, return_index=True)
    faces = faces[np.sort(first)]
    used, remapped = np.unique(faces, return_inverse=True)
    return result[used].astype("<f4"), remapped.astype("<u2").reshape(-1, 3)


def delivery_basket(vertices, triangles):
    """A tapered woven carrier tied to the right hand; the porter sets it down at the delivery stop."""
    grip = vertices[vertices[:, 6] == 32, :3].mean(axis=0)
    center = grip + np.array([.065, -.13, 0])
    points, faces = [], []

    def quad(a, b, c, d, pigment):
        n = np.cross(b-a, c-a)
        n /= np.linalg.norm(n)
        start = len(vertices) + len(points)
        for p in (a, b, c, d):
            points.append([*p, *n, 32, pigment, pigment, 19, 0, 0, 0, 0])
        faces.extend([(start, start+1, start+2), (start, start+2, start+3)])

    angle = np.arange(8) * np.pi / 4
    ring = np.column_stack((np.cos(angle)*.13, np.zeros(8), np.sin(angle)*.12))
    levels = [center + ring*.73 - [0, .17, 0], center + ring, center + ring*1.01 + [0,.022,0]]
    for i in range(8):
        j = (i+1) % 8
        quad(levels[0][i], levels[1][i], levels[1][j], levels[0][j], 10 if i%2 else 21)
        quad(levels[1][i], levels[2][i], levels[2][j], levels[1][j], 13)
    for side in (2, 6):
        edge = levels[2][side]
        thickness = np.array([.011, 0, 0])
        quad(edge-thickness, grip-thickness, grip+thickness, edge+thickness, 21)
    return np.concatenate((vertices, np.array(points, dtype="<f4"))), np.concatenate((triangles, np.array(faces, dtype="<u2")))


def animated_bounds(vertices, source_bounds, atlas):
    handles = vertices[:, 6].astype(int)
    rest = np.column_stack((vertices[:, :3], np.ones(len(vertices))))
    posed = np.stack([np.einsum("vij,vj->vi", frame[handles], rest) for frame in atlas])
    body = vertices[:, 9] != 19
    assert np.max(np.min(posed[:, body, 1], axis=1)) < .075, "Floating feet"
    assert np.ptp(posed[48:68, handles == 7, 2].mean(axis=1)) > .36, "Missing walk stride"
    assert np.ptp(posed[68:, (handles == 32) & body].mean(axis=1), axis=0).max() > .15, "Missing work gesture"
    assert np.ptp(posed[:48, vertices[:, 9] == 3], axis=0).max() > .025, "Missing idle head turn"
    lower = np.minimum(source_bounds[0], posed.min(axis=(0, 1)))
    upper = np.maximum(source_bounds[1], posed.max(axis=(0, 1)))
    return np.array((lower, upper), dtype="<f4")


def bake():
    heights, shapes, entries = read_identities()
    core, core_faces = body()
    atlas = source()[3]
    blocks = []
    sizes = []
    for (family, look), (clothes, faces, bounds, pigments, *_) in sorted(entries.items()):
        if look not in (1, 2):
            continue
        full = np.concatenate((core, clothes))
        skin = np.where((np.arange(len(full)) < len(core)) & (full[:, 6] < len(pigments)))[0]
        full[skin, 7:9] = pigments[full[skin, 6].astype(int), None]
        source_faces = np.concatenate((core_faces, faces))
        lod, indices = delivery_basket(*simplify(deform(full, heights, shapes[look]), source_faces))
        assert len(indices) < len(source_faces) * .53 and len(indices) <= 2700, (family, look, len(indices))
        assert np.isfinite(lod).all() and indices.max() < len(lod) and len(lod) < 65536
        assert len(set(lod[:, 6])) >= 25 and np.all(lod[indices, 7:10] == lod[indices[:, :1], 7:10])
        bounds = animated_bounds(lod, bounds, atlas)
        raw = struct.pack("<II", len(lod), indices.size) + bounds.tobytes() + lod.tobytes() + indices.tobytes()
        compressor = zlib.compressobj(9, zlib.DEFLATED, -15)
        block = compressor.compress(raw) + compressor.flush()
        blocks.append((family.encode("ascii"), look, block))
        sizes.append(len(indices))
    assert len(blocks) == 56
    cursor = 8 + sum(1 + len(family) + 9 for family, _, _ in blocks)
    header = bytearray(struct.pack("<4sI", b"CRD1", len(blocks)))
    for family, look, block in blocks:
        header.extend(bytes([len(family)]) + family + struct.pack("<BII", look, cursor, len(block)))
        cursor += len(block)
    return bytes(header) + b"".join(block for _, _, block in blocks), sizes


if __name__ == "__main__":
    packed, counts = bake()
    path = HAN / "TownCrowdLod.bytes"
    if "--check" in sys.argv:
        if path.read_bytes() != packed:
            raise ValueError("Street LOD data differs from the shipped wardrobe")
    else:
        path.write_bytes(packed)
    print(f"{len(counts)} cultural street meshes, {min(counts)}–{max(counts)} triangles, {len(packed):,} bytes")
