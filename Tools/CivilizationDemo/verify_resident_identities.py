"""Validate six real silhouettes per family, stable shared anatomy and all uniform fits."""
import hashlib
import struct
import zlib

import numpy as np

from verify_guard_models import load as guards
from verify_resident_wardrobe import HAN, read_wardrobe, source


def read_identities():
    path = HAN / "ResidentIdentities.bytes"
    assert path.is_file(), "Missing the male/female resident identity wardrobe"
    data = path.read_bytes()
    magic, count, bands = struct.unpack_from("<4s2I", data)
    assert magic == b"RIP1" and count == 140
    at = 12
    heights = np.frombuffer(data,"<f4",bands,at)
    at += heights.nbytes
    shapes = np.frombuffer(data,"<f4",6*bands*3,at).reshape(6,bands,3)
    at += shapes.nbytes
    entries = {}
    for _ in range(count):
        size = data[at]
        family = data[at+1:at+1+size].decode("ascii")
        at += size+1
        look,co,cn,ho,hn = struct.unpack_from("<B4I",data,at)
        at += 17
        bounds = np.frombuffer(data,"<f4",24,at).reshape(4,2,3)
        at += bounds.nbytes
        civil=zlib.decompress(data[co:co+cn],-15)
        nv,ni=struct.unpack_from("<II",civil)
        civbounds=np.frombuffer(civil,"<f4",6,8).reshape(2,3)
        pigments=np.frombuffer(civil,"u1",35,32)
        v=np.frombuffer(civil,"<f4",14*nv,67).reshape(-1,14)
        f=np.frombuffer(civil,"<u2",ni,67+v.nbytes).reshape(-1,3)
        hair=zlib.decompress(data[ho:ho+hn],-15)
        nv,ni=struct.unpack_from("<II",hair)
        hv=np.frombuffer(hair,"<f4",14*nv,8).reshape(-1,14)
        hf=np.frombuffer(hair,"<u2",ni,8+hv.nbytes).reshape(-1,3)
        assert len(civil)==67+v.nbytes+f.nbytes and len(hair)==8+hv.nbytes+hf.nbytes
        entries[family,look]=(v,f,civbounds,pigments,hv,hf,bounds)
    return heights, shapes, entries


def deform(v, heights, shape):
    v=v.copy()
    person=v[:,6]<283
    for coordinate,profile,pivot in [(0,0,.026),(2,1,0)]:
        scale=np.interp(v[person,1],heights,shape[:,profile])
        v[person,coordinate]=pivot+(v[person,coordinate]-pivot)*scale
    v[person,1]+=np.interp(v[person,1],heights,shape[:,2])
    return v


def posed_bounds(v,atlas):
    h=v[:,6].astype(int)
    p=np.c_[v[:,:3],np.ones(len(v))]
    low,high=np.full(3,np.inf),np.full(3,-np.inf)
    for frame in atlas:
        q=np.einsum("vij,vj->vi",frame[h],p)
        low=np.minimum(low,q.min(axis=0))
        high=np.maximum(high,q.max(axis=0))
    return np.stack([low,high])


def body():
    data=(HAN/"ResidentWardrobe.bytes").read_bytes()
    _,_,rows=struct.unpack_from("<4sHH",data)
    at=8+rows*16
    nv,ni,size=struct.unpack_from("<3I",data,at)
    raw=zlib.decompress(data[at+12:at+12+size],-15)
    core=np.frombuffer(raw,"<f4",nv*14).reshape(-1,14)
    faces=np.frombuffer(raw,"<u2",ni,core.nbytes).reshape(-1,3)
    return core,faces


def verify():
    heights,shapes,entries=read_identities()
    outfits,_=read_wardrobe()
    families=set(outfits)|{"Huaxia"}
    assert set(entries)=={(family,look) for family in families for look in range(1,6)}
    assert np.all(np.diff(heights)>0) and len(np.unique(shapes.reshape(6,-1),axis=0))==6
    guard,atlas,_=guards()
    core,core_faces=body()
    feet=core[:,1]<=.25
    base,faces,_,civil_atlas=source()
    for family in families:
        silhouettes=set()
        default_v,default_f=(base,faces) if family=="Huaxia" else outfits[family][:2]
        silhouettes.add(hashlib.sha256(default_v[:,:3].tobytes()+default_f.tobytes()).digest())
        legacy=default_v if family=="Huaxia" else default_v[len(core):]
        haircuts=[{hashlib.sha256(legacy[legacy[:,6]==242,:3].tobytes()).digest()},set()]
        clothes=[{hashlib.sha256(legacy[legacy[:,6]!=242,:3].tobytes()).digest()},set()]
        for idx in range(1,6):
            v,f,bounds,pigments,hv,hf,duty_bounds=entries[family,idx]
            assert len(hv)>24 and len(hf)>12 and (hv[:,6]==242).all()
            assert f.max()<len(v)+len(core) and hf.max()<len(hv)
            assert len(v)+len(core)<65536 and len(f)+len(core_faces)<=len(faces),(family,idx,"civilian budget")
            assert np.isfinite(v).all() and np.isfinite(hv).all() and len(pigments)==35
            # Geometry before body shaping or pigmentation must already distinguish
            # the hair and garments within each sex, including helmet-compatible hair.
            haircuts[idx%2].add(hashlib.sha256(hv[:,:3].tobytes()).digest())
            clothes[idx%2].add(hashlib.sha256(v[v[:,6]!=242,:3].tobytes()).digest())
            dressed=deform(np.concatenate([core,v]),heights,shapes[idx])
            assert np.allclose(dressed[:len(core)][feet,:3],core[feet,:3],rtol=0,atol=2e-8),(family,idx,"foot contact")
            signature=hashlib.sha256(dressed[:,:3].tobytes()+f.tobytes()).digest()
            assert signature not in silhouettes,(family,idx,"duplicate mesh")
            silhouettes.add(signature)
            measured=posed_bounds(dressed,civil_atlas)
            assert np.allclose(measured,bounds,atol=.0005),(family,idx,"civilian bounds")
            for role in range(1,5):
                gv,gf=guard[family,role][:2]
                assert len(gv)+len(hv)<65536 and len(gf)+len(hf)<=len(faces),(family,idx,role,"uniform budget")
                hair=hv.copy()
                if role==3:
                    hair[:,6]=280
                dressed=deform(np.concatenate([gv,hair]),heights,shapes[idx])
                fixed=gv[:,6]>=283
                assert np.array_equal(dressed[:len(gv)][fixed,:3],gv[fixed,:3]), (family,idx,"equipment warp")
                sampled=posed_bounds(dressed,atlas)
                bound=duty_bounds[role-1]
                assert (sampled[0]>=bound[0]-.0005).all() and (sampled[1]<=bound[1]+.0005).all(),(family,idx,role)
        assert all(len(group)==3 for group in haircuts),(family,"repeated hair geometry")
        assert all(len(group)==3 for group in clothes),(family,"repeated garment cut")
    print(f"{len(families)} families x 3 male and 3 female identities. All 140 alternative meshes, 560 uniform fittings "
          f"and all {len(atlas)} animation samples verified; original appearances remain covered by the wardrobe and guard checks.")


if __name__=="__main__":
    verify()
