"""Independently decode the Unity resource and check its mesh and all three loops."""

from pathlib import Path
import struct
import sys

import numpy as np


DEFAULT_ASSET = (Path(__file__).resolve().parents[2] / "Assets/ORBIS/Resources"
                 / "ORBIS/CivilizationDemo/Han/Pingmin.bytes")


def validate(path):
    data = path.read_bytes()
    magic, vertices, indices, controls, frames, rows, clips = struct.unpack_from("<4s6I", data)
    assert magic == b"HNV1" and 3500 < vertices < 65000
    assert indices % 3 == 0 and 100 < controls < 1000
    assert clips == 3 and 16 < rows <= 64
    lower, upper = np.frombuffer(data, "<f4", 6, 28).reshape(2, 3)
    offset = 52
    timeline = []
    for _ in range(clips):
        timeline.append(struct.unpack_from("<IIf", data, offset))
        offset += 12
    assert [clip[0] for clip in timeline] == [0, timeline[0][1], frames - timeline[2][1]]
    assert [clip[2] for clip in timeline[:2]] == [4.0, 1.0]
    assert sum(clip[1] for clip in timeline) == frames
    palette = np.frombuffer(data, "u1", rows * 16, offset).reshape(rows, 4, 4)
    assert palette[6, :, :3].tolist() == [[74, 69, 60], [113, 106, 92], [154, 146, 127], [189, 181, 160]]
    offset += palette.nbytes
    mesh = np.frombuffer(data, "<f4", vertices * 14, offset).reshape(vertices, 14)
    offset += mesh.nbytes
    tris = np.frombuffer(data, "<u2", indices, offset).reshape(-1, 3)
    offset += tris.nbytes
    atlas = np.frombuffer(data, "<f4", controls * frames * 12, offset).reshape(frames, controls, 3, 4)
    assert offset + atlas.nbytes == len(data)
    assert np.isfinite(mesh).all() and np.isfinite(atlas).all()
    assert tris.max() < vertices and len(np.unique(tris)) > vertices * 0.97
    assert np.allclose(np.linalg.norm(mesh[:, 3:6], axis=1), 1, atol=.002)
    handles = mesh[:, 6].astype(int)
    assert np.array_equal(np.unique(handles), np.arange(controls))
    # Unity's clockwise front faces have a geometric Vector3.Cross aligned with
    # the outward normal. Swapping the source Y/Z axes requires reversing winding.
    shell = tris[handles[tris[:, 0]] < 36]
    shell_vertices = mesh[shell]
    winding = np.cross(shell_vertices[:, 1, :3] - shell_vertices[:, 0, :3],
                       shell_vertices[:, 2, :3] - shell_vertices[:, 0, :3])
    assert (np.einsum("ij,ij->i", winding, shell_vertices[:, :, 3:6].mean(axis=1)) > 0).all()
    assert np.all((mesh[:, 7:9] >= 0) & (mesh[:, 7:9] < rows))
    assert np.allclose(atlas[0], np.c_[np.eye(3), np.zeros(3)], atol=.0002)
    rest = np.c_[mesh[:, :3], np.ones(vertices)]
    posed = np.stack([np.einsum("vij,vj->vi", frame[handles], rest) for frame in atlas])
    assert np.all(posed >= lower - .002) and np.all(posed <= upper + .002)
    assert -.07 < lower[1] < .04 and 1.65 < upper[1] < 1.88
    assert np.all(posed.min(axis=1)[:, 1] < .045)
    head = mesh[:, 9] == 3
    hat = mesh[:, 9] == 4
    assert head.sum() > 1000 and hat.sum() > 45
    assert np.ptp(mesh[head, 1]) > .18 and np.ptp(mesh[hat, 0]) > .5
    feet = (mesh[:, 7] == 11) & (mesh[:, 0] < -.03)
    hands = (mesh[:, 7] == 2) & (mesh[:, 0] > .15) & (mesh[:, 1] < 1.35)
    assert feet.any() and hands.any()
    foot_motion = np.ptp(posed[:, feet, 2].mean(axis=1)[timeline[1][0]:timeline[2][0]])
    work_motion = np.ptp(posed[timeline[2][0]:, hands].mean(axis=1), axis=0)
    idle_head_motion = np.max(np.ptp(posed[:timeline[1][0], head], axis=0))
    assert foot_motion > .45 and work_motion.max() > .18 and idle_head_motion > .03
    for start, length, _ in timeline:
        motion = posed[start:start + length]
        seam = np.linalg.norm(motion[0] - motion[-1], axis=1).max()
        stride = np.linalg.norm(motion[1:] - motion[:-1], axis=2).max()
        assert seam < stride * 1.5 + .012, (seam, stride)
    print(f"{vertices:,} vertices, {indices // 3:,} triangles, {controls} tracked parts, "
          f"{frames} samples, {rows} palette ramps, {len(data):,} bytes")
    print("clips (first frame, samples, seconds)", timeline)
    print("all-frame bounds (m)", lower.round(4), upper.round(4))
    print(f"walk foot travel {foot_motion:.3f} m, idle head travel {idle_head_motion:.3f} m, "
          f"working hand travel {work_motion.max():.3f} m")


if __name__ == "__main__":
    validate(Path(sys.argv[1]) if len(sys.argv) > 1 else DEFAULT_ASSET)
