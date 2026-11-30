"""Bake original Han RT combat, rung contacts and per-frame bounds for each infantry uniform."""
import json
import hashlib
import math
import struct
import subprocess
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
CLIMBS = 43
RAIL_LENGTH, RUNGS, GRIP_DEPTH = 3.0, 9, .225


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


def climb_frame(phase):
    pose = {h: IDENTITY for h in CONTROLS}
    sway = .015 * math.cos(math.tau * phase * 4.25)
    hip_shift = np.array([sway, -.026, .012 * .72])
    torso = translate(hip_shift) @ turn_x(math.radians(3), [.026, .91, 0])
    for h in (18, 19, 20, 21, 22, 33, 34, 242, 243, 244):
        # The eyes, hair and helmet all follow the same three-dimensional head.
        pose[h] = torso
    for side in (-1, 1):
        left = side == -1
        arm, leg = (23, 0) if left else (28, 9)
        shoulder = np.array([-.146 if left else .203, 1.382, -.014])
        elbow = np.array([-.180 if left else .237, 1.088, -.012])
        palm = np.array([-.212 if left else .272, .771, .014])
        sh = transform(torso, shoulder)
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
        height, depth = rail_target(phase, side, False)
        knee_target = knee + [sway*.55, .05 + .27*height, .11+.17*height]
        # Keep the toe pad over the rung, accounting for the original staggered feet.
        foot = ankle + [0, height + .011, depth - (.18 if left else .10)]
        for i in range(9):
            pose[leg+i] = (aim(hip, knee, hi, knee_target) if i < 4 else
                           aim(knee, ankle, knee_target, foot) if i < 7 else translate(foot-ankle))
    center = np.array([-.248, .984, .117])
    pose[SHIELD] = torso @ translate([-.035, 1.16, -.205]) @ rotate_axis(189, 1) @ translate(-center)
    pose[STAFF] = torso @ translate([.153, .795, -.225]) @ rotate_axis(-11, 2) @ translate([-.272, -.771, -.014])
    return [pose[h][:3] for h in CONTROLS]


def fitted_handles(v, core_count, duty_count):
    handles = v[:,6].astype(int)
    held = handles[core_count:duty_count]
    held[held == 27] = SHIELD
    held[held == 32] = STAFF
    return handles


def combat_samples(source, recoil=0, side=1):
    sampler = Path(__file__).with_name("sample_han_combat.cjs")
    sample = json.loads(subprocess.check_output(["node", str(sampler), str(source), str(recoil), str(side)]))
    inverse_bind = np.linalg.inv(sample["bind"])
    clips = []
    for clip in sample["clips"]:
        frames = (np.asarray(clip["frames"]) @ inverse_bind)[:, :, :3, :].astype("<f4")
        clips.append((clip["name"], clip["duration"], clip["loop"], frames))
    return clips


RECOIL_LEVELS = (-.6, .6, 1.2)
FEET = (7, 8, 16, 17)


def recoil_samples(source, base, lower, upper):
    # A linear affine displacement reaches its extrema at a corner of each
    # handle's bind-space box. These boxes include every vertex of all 168 kits.
    axes = np.array([[i & 1, i & 2, i & 4] for i in range(8)], dtype=bool)
    positions = np.where(axes[None,:,:], upper[:,None,:], lower[:,None,:])
    corners = np.concatenate((positions, np.ones((*positions.shape[:2], 1))), axis=2)
    pads = np.zeros((len(base), 3))
    variants = []
    for level in RECOIL_LEVELS:
        for side in (-1, 1):
            posed = np.concatenate([clip[3] for clip in combat_samples(source, level, side)])
            # The source IK may clamp the ankle when a leg reaches full extension.
            # The town keeps the underlying clip's boots at their original footing.
            posed[:, FEET] = base[:, FEET]
            displacement = np.einsum("fhij,hqj->fhqi", posed-base, corners)
            pads = np.maximum(pads, np.max(np.abs(displacement), axis=(1,2)) / abs(level))
            variants.append(posed)
    return pads.astype("<f4").tobytes(), np.stack(variants, axis=1).astype("<f4").tobytes()


def build(source, destination=None):
    clips = combat_samples(source)
    climb = np.array([climb_frame(i / (CLIMBS-1)) for i in range(CLIMBS)], dtype="<f4")
    clips.append(("climb", 1., False, climb))
    frames = np.concatenate([clip[3] for clip in clips])
    models, _, _ = load()
    heights, shapes, identities = read_identities()
    families = sorted(family for (family, role) in models if role == 1)
    core_count = len(body()[0])
    blocks = [frames.tobytes()]
    lower = np.full((len(CONTROLS),3), np.inf)
    upper = -lower.copy()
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
            np.minimum.at(lower, h, vh[:,:3])
            np.maximum.at(upper, h, vh[:,:3])
            pts = np.c_[vh[:, :3], np.ones(len(vh))]
            bounds = []
            for sample in frames:
                posed = np.einsum("vij,vj->vi", sample[h], pts)
                bounds.extend([posed.min(0), posed.max(0)])
            name = family.encode("ascii")
            blocks.extend([bytes([len(name)]) + name + bytes([look]), np.asarray(bounds, dtype="<f4").tobytes()])
    assert np.all(np.isfinite(lower)) and np.all(np.isfinite(upper))
    blocks.extend(recoil_samples(source, frames[:-CLIMBS], lower, upper))
    compressor = zlib.compressobj(9, wbits=-15)
    content = compressor.compress(b"".join(blocks)) + compressor.flush()
    header = struct.pack("<4s3H", b"WEP4", len(clips), len(CONTROLS), len(families)*6)
    for name, duration, loop, samples in clips:
        encoded = name.encode("ascii")
        header += bytes([len(encoded)]) + encoded + struct.pack("<fH?", duration, len(samples), loop)
    path = destination or HAN / "WallEncounterPoses.bytes"
    path.write_bytes(header + np.asarray(CONTROLS, dtype="<u2").tobytes() + content)
    upstream = "game/apps/web/src/han3d/"
    inputs = ["core.js", "body.js", "daobing.js", "classes.js", "character.js", "palette.js", "cloth_fast.js"]
    commit = subprocess.check_output(["git", "-C", str(source), "rev-parse", "HEAD"], text=True).strip()
    manifest = {
        "source": "https://github.com/monpai-lover/han-mmo",
        "commit": commit,
        "directory": upstream,
        "sourceGitBlobs": {name: subprocess.check_output(["git", "-C", str(source), "hash-object",
                            upstream + name], text=True).strip() for name in inputs},
        "clips": {name: {"seconds": duration, "samples": len(samples), "loop": loop}
                  for name, duration, loop, samples in clips if name != "climb"},
        "defence": "guard uses the original held upper-body layer. block is the shield class clip. guardBreak starts hurt at 0.075 s.",
        "impact": {"source": "Character.pose with live rec and recSide", "levels": list(RECOIL_LEVELS),
                   "sides": [-1,1], "feet": "Original clip's foot and toe channels stay planted."},
        "models": len(families) * 6,
        "sha256": hashlib.sha256(path.read_bytes()).hexdigest()
    }
    report = path.with_suffix(".source.json") if destination else Path(__file__).with_name("HanCombatPoses.source.json")
    report.write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf8")
    print(f"{path.name} {path.stat().st_size:,} bytes, {len(frames)} frames and {manifest['models']} fitted models")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--han-source", type=Path, required=True, help="Han MMO checkout containing game/apps/web/src/han3d")
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    build(args.han_source, args.output)
