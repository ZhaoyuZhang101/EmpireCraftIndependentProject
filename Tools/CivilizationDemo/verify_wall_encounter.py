"""Check the shipping Han MMO actions, climbing contacts, and every fitted infantry mesh."""
import struct
import zlib
import argparse
from pathlib import Path

import numpy as np

from verify_guard_models import load
from verify_resident_identities import body, deform, read_identities
from verify_resident_wardrobe import HAN


def check_contacts(vertices, frames):
    for handles in ((27, 32), (8, 17)):
        contacts = [set(), set()]
        for i, frame in enumerate(frames):
            t = i / (len(frames)-1)
            if t > .65:
                break
            nearest_side = []
            for side, handle in enumerate(handles):
                points = vertices[vertices[:,6] == handle, :3]
                p = np.c_[points, np.ones(len(points))] @ frame[handle].T
                p[:,1] += t * 8.5/3
                p[:,2] -= .225
                rung = np.clip(np.round(p[:,1]*3-.5), 0, 8)
                p[:,1] -= (rung+.5)/3
                p[:,2] += .025
                gap = np.linalg.norm(np.maximum(np.abs(p) - [.28, .022, .0385], 0), axis=1)
                j = np.argmin(gap)
                nearest_side.append(gap[j])
                if gap[j] < .026:
                    contacts[side].add(int(rung[j]))
            assert min(nearest_side) < .001, (t, handles, nearest_side, "Skin or toe missed the rung")
        assert all(len(touches) >= 3 for touches in contacts), (handles, contacts, "Each limb must use successive rungs")


def verify(path=None, source=None):
    data = (path or HAN / "WallEncounterPoses.bytes").read_bytes()
    magic, clip_count, controls, count = struct.unpack_from("<4s3H", data)
    assert magic == b"WEP4", "Missing Han source recoil samples"
    at, frame_count, clips = 10, 0, {}
    for _ in range(clip_count):
        length = data[at]
        name = data[at+1:at+1+length].decode("ascii")
        at += 1 + length
        seconds, n, loop = struct.unpack_from("<fH?", data, at)
        at += 7
        assert name not in clips and n > 1 and controls == 40 and count == 168
        clips[name] = (slice(frame_count, frame_count+n), seconds, loop)
        frame_count += n
    expected = {"atk1": .933, "atk2": .68, "atk3": .80, "atk4": .85, "atk5": 1.15,
                "dashAtk": .70, "spinAtk": .75, "hurt": .5, "guard": 1.6, "block": .30,
                "idleCombat": 1.6, "dodge": .46, "dodgeBack": .42, "death": 1.17, "climb": 1.0}
    assert set(clips) == set(expected)
    for name, (_, duration, loop) in clips.items():
        assert abs(duration - expected[name]) < 1e-6 and loop == (name in ("guard", "idleCombat"))
    ids = np.frombuffer(data, "<u2", controls, at)
    at += controls*2
    assert np.array_equal(ids, [*range(35), 242, 243, 244, 301, 302])
    raw = zlib.decompress(data[at:], -15)
    frames = np.frombuffer(raw, "<f4", frame_count * controls * 12).reshape(frame_count, controls, 3, 4)
    assert np.isfinite(frames).all()
    determinants = np.linalg.det(frames[:, :, :, :3])
    assert determinants.min() > .25 and determinants.max() < 2
    if source:
        from bake_wall_encounter import combat_samples
        for name, duration, loop, actual in combat_samples(source):
            region, seconds, looping = clips[name]
            assert abs(duration - seconds) < 1e-6 and loop == looping
            assert np.allclose(frames[region], actual, atol=1e-6, rtol=0), (name, "Han source rig matrices differ")
    palm = np.array([.272, .771, .014, 1])
    left = np.array([-.212, .771, .014, 1])
    tip = np.array([.307, 1.903, .107, 1])
    for name in ("atk1", "atk2", "atk3", "atk4", "atk5", "dashAtk", "spinAtk"):
        sample = frames[clips[name][0]]
        assert np.linalg.norm(np.ptp(sample[:, 32] @ palm, axis=0)) > .36, (name, "swinging hand")
        assert np.linalg.norm(np.ptp(sample[:, -1] @ tip, axis=0)) > .8, (name, "moving prop")
    assert np.max(np.abs(frames[clips["guard"][0]] - frames[clips["idleCombat"][0]])) > .15
    assert np.allclose(determinants[:, -2:], 1., atol=1e-5), "rigid shield and right-hand prop"
    climb = frames[clips["climb"][0]]
    hands = climb[:, 32] @ palm - climb[:, 27] @ left
    assert hands[:, 1].min() < -.20 and hands[:, 1].max() > .20
    shield = np.array([-.248, .984, .117, 1])
    for idx, sample in enumerate(climb):
        # Check actual grip positions against actual 3 m mesh rung centres with
        # the same root travel as the view. The last third is a mantle onto the crest.
        t = idx / (len(climb)-1)
        hands = np.stack([sample[27] @ left, sample[32] @ palm])
        if t < .66:
            rail_height = t * 3 * (8.5/9) + hands[:, 1]
            nearest = np.abs((rail_height*3-.5) - np.round(rail_height*3-.5))/3
            on_rung = (nearest < .014) & (np.abs(hands[:,2]-.225)<.015)
            assert np.any(on_rung), (t, hands, nearest, "No hand on a rung")
            assert np.all(np.abs(hands[:,0]) < .27)
        # Shoulder carriage is rigid even as the hands and legs alternate.
        assert (sample[-2] @ shield)[2] < -.12 and (sample[-1] @ palm)[2] < -.14
    guards, _, _ = load()
    heights, shapes, identities = read_identities()
    core = body()[0]
    core_count = len(core)
    for look, shape in enumerate(shapes):
        check_contacts(deform(core, heights, shape) if look else core, climb)
    at = frames.nbytes
    seen = set()
    lower = np.full((controls,3), np.inf)
    upper = -lower.copy()
    for _ in range(count):
        length = raw[at]
        family = raw[at + 1:at + 1 + length].decode("ascii")
        look = raw[at + 1 + length]
        at += 2 + length
        box = np.frombuffer(raw, "<f4", frame_count * 6, at).reshape(frame_count, 2, 3)
        at += box.nbytes
        vertices = guards[family, 1][0]
        duty_count = len(vertices)
        if look:
            vertices = deform(np.concatenate([vertices, identities[family, look][4]]), heights, shapes[look])
        seen.add((family, look))
        handles = vertices[:,6].astype(int)
        gear = handles[core_count:duty_count]
        gear[gear == 27] = 301
        gear[gear == 32] = 302
        unique = np.unique(np.c_[vertices[:, :3], handles], axis=0)
        h = np.searchsorted(ids, unique[:, 3])
        assert np.all(ids[h] == unique[:, 3])
        np.minimum.at(lower, h, unique[:,:3])
        np.maximum.at(upper, h, unique[:,:3])
        points = np.c_[unique[:, :3], np.ones(len(unique))]
        for i, frame in enumerate(frames):
            posed = np.einsum("vij,vj->vi", frame[h], points)
            assert np.allclose([posed.min(0), posed.max(0)], box[i], atol=.002), (family, look, i, "fitted click and cull bounds")
    active = clips["climb"][0].start
    pads = np.frombuffer(raw, "<f4", active*3, at).reshape(active,3)
    at += pads.nbytes
    variants = np.frombuffer(raw, "<f4", active*6*controls*12, at).reshape(active,6,controls,3,4)
    assert len(seen) == count and at + variants.nbytes == len(raw)
    feet = [7,8,16,17]
    # Check every corner of each rigid body part across all bound appearances,
    # independently of how conservative a fitted box is for a particular weapon.
    corners = np.array([np.where([x,y,z], upper, lower) for x in (0,1) for y in (0,1) for z in (0,1)])
    corners = np.concatenate((corners, np.ones((*corners.shape[:2], 1))), axis=2)
    for group, (amplitude, side) in enumerate((a,s) for a in (-.6,.6,1.2) for s in (-1,1)):
        poses = variants[:,group]
        assert np.array_equal(poses[:,feet], frames[:active,feet]), "Source recoil moved planted footwear"
        delta = poses - frames[:active]
        assert np.max(np.abs(delta[:,35])) > .1, "Head did not respond to impact"
        extent = np.max(np.abs(np.einsum("fhij,khj->fkhi", delta, corners)), axis=(1,2))
        assert np.all(extent <= pads * abs(amplitude) + 1e-5), "Recoil can escape renderer or shadow bounds"
        if source:
            original = np.concatenate([clip[3] for clip in combat_samples(source,amplitude,side)])
            original[:,feet] = frames[:active,feet]
            assert np.allclose(poses, original, atol=1e-6, rtol=0), "Baked recoil differs from original Character.pose"
    if source:
        # Verify blends at the live controller's light/heavy victim and attacker
        # amplitudes, between the reference samples. Head and gear are metres.
        for amplitude, side, a, b, t in ((.7,-1,2,4,1/6), (1.,1,3,5,2/3), (-.4,1,-1,1,2/3)):
            original = np.concatenate([clip[3] for clip in combat_samples(source,amplitude,side)])
            low = frames[:active] if a < 0 else variants[:,a]
            diff = low * (1-t) + variants[:,b] * t - original
            for handle, point in ((35, [.02,1.62,0,1]), (39, tip)):
                assert np.max(np.linalg.norm(diff[:,handle] @ point, axis=1)) < .01
    print(f"{count} infantry models, {len(clips)-1} Han actions, {frame_count-len(climb)} source frames, "
          f"{len(climb)} climbing frames, {active*6} signed source recoil samples, planted feet, "
          "per-frame culling and shadow envelopes, and original rung contacts passed.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--asset", type=Path)
    parser.add_argument("--han-source", type=Path, help="Also compare every combat matrix with the Han MMO checkout")
    args = parser.parse_args()
    verify(args.asset, args.han_source)
