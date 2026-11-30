"""Check the shipping encounter atlas, every fitted infantry mesh, and the three readable poses."""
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


def verify(path=None):
    data = (path or HAN / "WallEncounterPoses.bytes").read_bytes()
    magic, n, m, controls, count = struct.unpack_from("<4s4H", data)
    assert magic == b"WEP2" and n >= 16 and m >= 32 and controls == 40 and count == 168
    at = 12 + controls*2
    ids = np.frombuffer(data, "<u2", controls, 12)
    assert np.array_equal(ids, [*range(35), 242, 243, 244, 301, 302])
    raw = zlib.decompress(data[at:], -15)
    frames = np.frombuffer(raw, "<f4", (n + m) * controls * 12).reshape(n + m, controls, 3, 4)
    assert np.isfinite(frames).all()
    determinants = np.linalg.det(frames[:, :, :, :3])
    assert determinants.min() > .4 and determinants.max() < 1.8
    palm = np.array([.272, .771, .014, 1])
    left = np.array([-.212, .771, .014, 1])
    tip = np.array([.307, 1.903, .107, 1])
    brace, strike, recover = [int(n * t) for t in (.17, .48, .77)]
    grips = frames[:n, 32] @ palm
    tips = frames[:n, 32] @ tip
    assert grips[strike, 2] > grips[brace, 2] + .26 and grips[strike, 2] > grips[recover, 2] + .20
    assert tips[strike, 2] > tips[brace, 2] + .55 and tips[strike, 2] > tips[recover, 2] + .45
    assert np.max(np.ptp(frames[:n, 27] @ left, axis=0)) > .10
    hands = frames[n:, 32] @ palm - frames[n:, 27] @ left
    assert hands[:, 1].min() < -.20 and hands[:, 1].max() > .20
    assert np.abs(frames[0] - frames[n-1]).max() < .25, "The standing exchange wraps smoothly"
    assert np.array_equal(frames[:n, -2], frames[:n, 27]) and np.array_equal(frames[:n, -1], frames[:n, 32])
    shield = np.array([-.248, .984, .117, 1])
    for idx, sample in enumerate(frames[n:]):
        # Check actual grip positions against actual 3 m mesh rung centres with
        # the same root travel as the view. The last third is a mantle onto the crest.
        t = idx / (m-1)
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
        check_contacts(deform(core, heights, shape) if look else core, frames[n:])
    at = frames.nbytes
    seen = set()
    for _ in range(count):
        length = raw[at]
        family = raw[at + 1:at + 1 + length].decode("ascii")
        look = raw[at + 1 + length]
        at += 2 + length
        box = np.frombuffer(raw, "<f4", (n + m) * 6, at).reshape(n + m, 2, 3)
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
        h = np.searchsorted(ids, handles)
        assert np.all(ids[h] == handles)
        points = np.c_[vertices[:, :3], np.ones(len(vertices))]
        for i, frame in enumerate(frames):
            posed = np.einsum("vij,vj->vi", frame[h], points)
            assert np.allclose([posed.min(0), posed.max(0)], box[i], atol=.002), (family, look, i, "fitted click and cull bounds")
            if i < n:
                assert -.03 < posed[:, 1].min() < .07, (family, look, i, "boots on the walkway")
    assert len(seen) == count and at == len(raw)
    print(f"{count} infantry models, {n} melee and {m} continuous climb samples; fitted bounds, "
          "planted combat boots, alternating rung contact, rigid slung gear and restored hand grips passed.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--asset", type=Path)
    verify(parser.parse_args().asset)
