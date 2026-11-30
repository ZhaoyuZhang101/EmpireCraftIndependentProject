"""Bake two infantry performances and the fitted bounds of each shipping uniform and identity."""
import math
import struct
import zlib
import argparse
from pathlib import Path

import numpy as np

from guard_rig import IDENTITY, aim, translate, turn_x
from verify_guard_models import load
from verify_resident_identities import body, deform, read_identities
from verify_resident_wardrobe import HAN


SHIELD, STAFF = 301, 302
CONTROLS = [*range(35), 242, 243, 244, SHIELD, STAFF]
STRIKES, CLIMBS = 24, 43
RAIL_LENGTH, RUNGS, GRIP_DEPTH = 3.0, 9, .225
# A planted guard winds up behind the shield, extends, then brings both hands back.
# Each key is (time, torso pitch, rear hand upper/forearm pitch, prop pitch,
# shield upper/forearm pitch, shield pitch, lateral and forward weight shift).
BEATS = np.array([
    (0,     3,   8,-46, 17, -30,-59,  2, -.008, .00),
    (.18,  -7,  22,-34, -8, -44,-83, -8, -.040,-.06),
    (.31,  -6,  19,-36, -4, -44,-82, -8, -.036,-.05),
    (.47,  12, -58,-85, 66, -24,-51,  9,  .032, .11),
    (.54,  11, -55,-83, 64, -24,-51,  9,  .030, .10),
    (.77,   1,  -6,-40, 29, -28,-56,  5,  .008, .01),
    (1,     3,   8,-46, 17, -30,-59,  2, -.008, .00),
])


def beat(phase):
    k = min(len(BEATS) - 2, np.searchsorted(BEATS[1:, 0], phase))
    t = (phase - BEATS[k, 0]) / (BEATS[k+1, 0] - BEATS[k, 0])
    t = t * t * (3 - 2*t)
    return BEATS[k, 1:] * (1-t) + BEATS[k+1, 1:] * t


def offset_pitch(degrees, displacement):
    return turn_x(math.radians(degrees), [0, 0, 0])[:3, :3] @ displacement


def transform(matrix, p):
    return matrix[:3, :3] @ p + matrix[:3, 3]


def ease(start, end, at):
    t = np.clip((at-start)/(end-start), 0, 1)
    return t*t*(3-2*t)


def swing(cycle):
    p = cycle % 1
    release = np.clip(2*p-1, 0, 1)
    return 2*ease(.5, 1, p) - 2*p, math.sin(math.pi*release)


def rail_target(progress, side, hand):
    # Each half cycle moves the body up exactly one rung. While a hand is
    # planted its world height is constant. The other hand passes it to the next rung.
    shifted = progress*4.25 + (0 if (side == -1) == hand else .5)
    offset, withdrawing = swing(shifted)
    pitch = RAIL_LENGTH / RUNGS
    height = ((5.5 if hand else 1.5) + offset) * pitch
    height = min(height, (1 - progress) * 8.5 * pitch)
    return height, GRIP_DEPTH - .058*withdrawing


def elbow_between(shoulder, palm, side):
    line = palm - shoulder
    length = np.linalg.norm(line)
    axis = line / length
    along = (.298**2 - .320**2 + length**2) / (2*length)
    out = np.array([side*.85, -.46, -.58])
    out -= np.dot(out, axis) * axis
    return shoulder + axis*along + out/np.linalg.norm(out)*math.sqrt(max(.001, .298**2 - along**2))


def rotate_axis(degrees, axis):
    m = IDENTITY.copy()
    i,j = ((1,2),(2,0),(0,1))[axis]
    c,s = math.cos(math.radians(degrees)), math.sin(math.radians(degrees))
    m[i,i] = m[j,j] = c
    m[i,j],m[j,i] = -s,s
    return m


def frame(phase, climbing):
    pose = {h: IDENTITY for h in CONTROLS}
    pitch, upper, lower, tool, shield_upper, shield_lower, shield, sway, lean = beat(phase)
    wave = math.cos(math.tau * phase * 4.25)
    if climbing:
        pitch, sway, lean = 3, .015 * wave, .012
    hip_shift = np.array([sway, -.026, lean * .72])
    torso = translate(hip_shift) @ turn_x(math.radians(pitch), [.026, .91, 0])
    for h in (18, 19, 20, 21, 22, 33, 34, 242, 243, 244):
        # The eyes, hair and helmet all follow the same three-dimensional head.
        pose[h] = torso
    for side in (-1, 1):
        left = side == -1
        arm, leg = (23, 0) if left else (28, 9)
        shoulder = np.array([-.146 if left else .203, 1.382, -.014])
        elbow = np.array([-.180 if left else .237, 1.088, -.012])
        palm = np.array([-.212 if left else .272, .771, .014])
        a, b, wrist = (shield_upper, shield_lower, shield) if left else (upper, lower, tool)
        sh = transform(torso, shoulder)
        el = sh + offset_pitch(a, elbow - shoulder)
        pa = el + offset_pitch(b, palm - elbow)
        if climbing:
            height, depth = rail_target(phase, side, True)
            crest = ease(.65 if left else .72, .88 if left else .94, phase)
            grip = np.array([side*.19, height, depth])
            pa = grip * (1-crest) + np.array([side*.23, 1.00, .18]) * crest
            el = elbow_between(sh, pa, side)
            wrist = -30 + 18*crest
        for i in range(2):
            pose[arm + i] = aim(shoulder, elbow, sh, el)
        for i in (2, 3):
            pose[arm + i] = aim(elbow, palm, el, pa)
        pose[arm + 4] = translate(pa - palm) @ turn_x(math.radians(wrist), palm)

        hip = np.array([-.074 if left else .108, .914, .002])
        knee = np.array([-.133 if left else .141, .488 if left else .465, .167 if left else .147])
        ankle = np.array([-.122 if left else .106, .084, .055 if left else .001])
        hi = hip + hip_shift
        if climbing:
            height, depth = rail_target(phase, side, False)
            knee_target = knee + [sway*.55, .05 + .27*height, .11+.17*height]
            # Keep the toe pad over the rung, accounting for the original staggered feet.
            foot = ankle + [0, height + .011, depth - (.18 if left else .10)]
        else:
            knee_target = knee + [sway*.50 + side*.012, -.018, .035 + lean*.65 - side*.045]
            foot = ankle + [side*.018, 0, -side*.085]
        for i in range(9):
            pose[leg+i] = (aim(hip, knee, hi, knee_target) if i < 4 else
                           aim(knee, ankle, knee_target, foot) if i < 7 else translate(foot-ankle))
    if climbing:
        center = np.array([-.248, .984, .117])
        pose[SHIELD] = torso @ translate([-.035, 1.16, -.205]) @ rotate_axis(189, 1) @ translate(-center)
        pose[STAFF] = torso @ translate([.153, .795, -.225]) @ rotate_axis(-11, 2) @ translate([-.272, -.771, -.014])
    else:
        pose[SHIELD], pose[STAFF] = pose[27], pose[32]
    return [pose[h][:3] for h in CONTROLS]


def fitted_handles(v, core_count, duty_count):
    handles = v[:,6].astype(int)
    held = handles[core_count:duty_count]
    held[held == 27] = SHIELD
    held[held == 32] = STAFF
    return handles


def build(destination=None):
    frames = np.array([frame(i / (n-1 if clip else n), clip) for clip, n in ((False, STRIKES), (True, CLIMBS))
                       for i in range(n)], dtype="<f4")
    models, _, _ = load()
    heights, shapes, identities = read_identities()
    families = sorted(family for (family, role) in models if role == 1)
    core_count = len(body()[0])
    blocks = [frames.tobytes()]
    for family in families:
        for look in range(6):
            v = models[family, 1][0]
            duty_count = len(v)
            if look:
                v = deform(np.concatenate([v, identities[family, look][4]]), heights, shapes[look])
            # Rigid handles let us measure the actual triangle extrema. Discarding
            # duplicate vertices per handle makes even the full wardrobe cheap to bake.
            vh = np.unique(np.c_[v[:, :3], fitted_handles(v, core_count, duty_count)], axis=0)
            h = np.searchsorted(CONTROLS, vh[:, 3])
            pts = np.c_[vh[:, :3], np.ones(len(vh))]
            bounds = []
            for sample in frames:
                posed = np.einsum("vij,vj->vi", sample[h], pts)
                bounds.extend([posed.min(0), posed.max(0)])
            name = family.encode("ascii")
            blocks.extend([bytes([len(name)]) + name + bytes([look]), np.asarray(bounds, dtype="<f4").tobytes()])
    compressor = zlib.compressobj(9, wbits=-15)
    content = compressor.compress(b"".join(blocks)) + compressor.flush()
    header = struct.pack("<4s4H", b"WEP2", STRIKES, CLIMBS, len(CONTROLS), len(families)*6)
    path = destination or HAN / "WallEncounterPoses.bytes"
    path.write_bytes(header + np.asarray(CONTROLS, dtype="<u2").tobytes() + content)
    print(f"{path.name} {path.stat().st_size:,} bytes")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path)
    build(parser.parse_args().output)
