"""Decode every shipping duty mesh and evaluate it against all 98 actual GPU poses."""
import hashlib
import re
import struct
import zlib

import numpy as np

from verify_resident_wardrobe import HAN, RULES, source


def load():
    garment = (HAN / "ResidentWardrobe.bytes").read_bytes()
    _, _, rows = struct.unpack_from("<4sHH", garment)
    at = 8 + rows * 16
    nv, ni, n = struct.unpack_from("<3I", garment, at)
    core_bytes = zlib.decompress(garment[at+12:at+12+n], -15)
    core = np.frombuffer(core_bytes, "<f4", nv*14).reshape(nv,14)
    core_faces = np.frombuffer(core_bytes, "<u2", ni, core.nbytes).reshape(-1,3)
    path = HAN / "TownGuardKit.bytes"
    assert path.exists(), "Registered guards require the shipping kit and mount pose atlas"
    data = path.read_bytes()
    magic, controls, frames, new_rows, count = struct.unpack_from("<4s4I",data)
    assert magic == b"GRD1" and frames == 98 and len(data) < 4_000_000
    at = 20
    colors = np.frombuffer(data, "u1", new_rows*16, at).reshape(new_rows,4,4)
    at += colors.nbytes
    n, = struct.unpack_from("<I",data,at)
    extra = np.frombuffer(zlib.decompress(data[at+4:at+4+n],-15),"<f4").reshape(frames,controls,3,4)
    at += 4+n
    _, _, base_palette, body_atlas = source()
    atlas = np.concatenate([body_atlas, extra], axis=1)
    palette = np.concatenate([base_palette,np.frombuffer(garment,"u1",rows*16,8).reshape(rows,4,4),colors])
    models = {}
    for _ in range(count):
        length = data[at]
        family = data[at+1:at+1+length].decode("ascii")
        at += 1+length
        role, start, n = struct.unpack_from("<BII",data,at)
        at += 9
        chunk = zlib.decompress(data[start:start+n],-15)
        nv,ni = struct.unpack_from("<2I",chunk)
        bounds = np.frombuffer(chunk,"<f4",6,8).reshape(2,3)
        pigments = np.frombuffer(chunk,"u1",35,32)
        body = core.copy()
        limbs = body[:,6]<35
        body[limbs,7:9]=pigments[body[limbs,6].astype(int),None]
        if role==3:
            h = body[:,6].copy()
            body[:,6] = np.where(h<35,245+h,280+h-242)
        added = np.frombuffer(chunk,"<f4",nv*14,67).reshape(nv,14)
        faces = np.frombuffer(chunk,"<u2",ni,67+added.nbytes).reshape(-1,3)
        assert len(chunk) == 67+added.nbytes+faces.nbytes
        assert (family,role) not in models
        models[family,role] = (np.concatenate([body,added]),np.concatenate([core_faces,faces]),bounds)
    return models, atlas, palette


def verify():
    models,atlas,palette = load()
    families = {re.search(r'"name"\s*:\s*"([^"]+)"',file.read_text("utf-8-sig")).group(1)
                for file in RULES.glob("Culture_*/CultureRule.jsonc")} | {"Neutral"}
    assert set(models) == {(family,role) for family in families for role in range(1,5)}
    geometry = set()
    for (family,role),(v,f,bounds) in models.items():
        assert np.isfinite(v).all() and np.isfinite(bounds).all() and f.max()<len(v), (family,role)
        assert np.allclose(np.linalg.norm(v[:,3:6],axis=1),1,atol=.003)
        assert np.all(v[f,7:10] == v[f[:,:1],7:10]) and np.max(v[:,7:9])<len(palette)
        signature=hashlib.sha256(v[:,:3].tobytes()+f.tobytes()).digest()
        assert signature not in geometry,(family,role,"identical gear geometry")
        geometry.add(signature)
        h=v[:,6].astype(int)
        p=np.c_[v[:,:3], np.ones(len(v))]
        poses=np.stack([np.einsum("vij,vj->vi",frame[h],p) for frame in atlas])
        assert (poses>=bounds[0]-.0002).all() and (poses<=bounds[1]+.0002).all(), (family,role,"culling bounds")
        assert (poses[:,:,1].min(axis=1)<.07).all(), (family,role,"ground contact")
        assert np.max(np.ptp(poses[:48],axis=0))>.026 and np.max(np.ptp(poses[48:68],axis=0))>.20
        head=v[:,9]==3
        if role==3:
            assert set(range(286,298)).issubset(set(h)) and poses[:,head,1].mean()>2.0, (family,"saddle/horse")
            assert poses[49,h==252,0].mean() < -.24 and poses[49,h==261,0].mean() > .23, (family,"seated legs")
        if role==4:
            assert (h==284).sum()>55 and np.ptp(poses[48:68,h==284,2],axis=0).max()>.43, (family,"moving wheels")
            wheel = v[h==284]
            assert (wheel[:,9]==5).all() and np.allclose(wheel[:,10:12],[.385,.78]), (family,"rigid wheel crossfade pivot")
    print(f"{len(families)-1} registered cultures plus neutral x four duties: {len(models)} distinct meshes, "
          f"{len(atlas)} poses checked each, shared material and rig format, {len(palette)} pigments.")


if __name__ == "__main__":
    verify()
