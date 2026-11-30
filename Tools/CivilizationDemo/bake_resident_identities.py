"""Bake fitted civilian clothes and under-helmet hair without duplicating a uniform, horse or cart."""
import copy
import struct
import sys
import zlib
import numpy as np

from bake_resident_wardrobe import HAN, common_body, read_source
from resident_outfits import OUTFITS, MAIN, SECOND, EDGE, LINEN, TROUSER
from resident_identities import PATTERNS, HEIGHTS, SHAPES, Clothes, cut, finish, hair
from verify_guard_models import load as read_shipped_guards


def compress(data):
    codec=zlib.compressobj(9,wbits=-15)
    return codec.compress(data)+codec.flush()


def measure(vertices,atlas,look):
    p=vertices[:,:3].copy()
    handles=vertices[:,6].astype(int)
    use=handles<283
    original_y=p[use,1].copy()
    shape=SHAPES[look]
    p[use,0]=.026+(p[use,0]-.026)*np.interp(original_y,HEIGHTS,shape[:,0])
    p[use,2]*=np.interp(original_y,HEIGHTS,shape[:,1])
    p[use,1]+=np.interp(original_y,HEIGHTS,shape[:,2])
    p=np.c_[p,np.ones(len(p))]
    lower,upper=np.full(3,np.inf),np.full(3,-np.inf)
    for frame in atlas:
        posed=np.einsum("vij,vj->vi",frame[handles],p)
        lower=np.minimum(lower,posed.min(axis=0))
        upper=np.maximum(upper,posed.max(axis=0))
    return np.array([lower,upper],dtype="<f4")


def clothes(family,look,core,register):
    if family=="Huaxia":
        start,leg,hem,flare,silhouette,cuff,sleeve=6,"pants",.64,.207,"wrap",.077,.89
    else:
        _,_,leg,hem,flare,silhouette,cuff,sleeve,sew=OUTFITS[family]
        start=25+6*register.index(family)
    pattern,style=PATTERNS[family][look-1]
    w=Clothes(core,start,leg if pattern!="trousers" else "pants")
    if family=="Huaxia":
        w.roles.update({MAIN:6,SECOND:14,EDGE:17,LINEN:16,TROUSER:12})
    sleeve=min(sleeve) if isinstance(sleeve,tuple) else sleeve
    cut(w,pattern,hem,flare,silhouette,cuff,sleeve)
    w.retain_headgear=look in (1,4)
    if family!="Huaxia":
        sew(w)
    else:
        w.strap(-.084,1.373,.129,1.085,.051,LINEN,.005)
        w.strap(.081,1.373,-.033,1.225,.046,SECOND,.008)
    w.retain_headgear=True
    finish(w,pattern)
    hair(w,style)
    under=copy.copy(w)
    under.vertices,under.faces=[],[]
    hair(under,style,True)
    uv=np.array(under.vertices,dtype="<f4")
    uv[:,6]=242
    return w,uv,np.array(under.faces,dtype="<u2")


def bake():
    v,f,atlas=read_source()
    core=common_body(v,f)
    guards,duty_atlas,_=read_shipped_guards()
    register=sorted(OUTFITS)
    assert set(PATTERNS)==set(register)|{"Huaxia"}
    entries=[]
    for family in sorted(PATTERNS):
        for look in range(1,6):
            w,hv,hf=clothes(family,look,core,register)
            full=np.array(w.vertices,dtype="<f4")
            extra=full[len(core[0]):]
            faces=np.array(w.faces[len(core[1]):],dtype="<u2")
            bounds=measure(full,atlas,look)
            civil=compress(struct.pack("<II",len(extra),faces.size)+bounds.tobytes()+w.limb_pigments+extra.tobytes()+faces.tobytes())
            head=compress(struct.pack("<II",len(hv),hf.size)+hv.tobytes()+hf.tobytes())
            duty=[]
            for role in range(1,5):
                draw_hair=hv.copy()
                if role==3:
                    draw_hair[:,6]=280
                duty.append(measure(np.concatenate([guards[family,role][0],draw_hair]),duty_atlas,look))
            entries.append((family.encode("ascii"),look,civil,head,np.array(duty,dtype="<f4").tobytes()))
    prefix=struct.pack("<4sII",b"RIP1",len(entries),len(HEIGHTS))+HEIGHTS.tobytes()+SHAPES.tobytes()
    at=len(prefix)+sum(1+len(family)+17+96 for family,*_ in entries)
    directory=bytearray()
    payload=bytearray()
    for family,look,civil,head,boxes in entries:
        directory.extend(bytes([len(family)])+family+struct.pack("<B4I",look,at,len(civil),at+len(civil),len(head))+boxes)
        payload.extend(civil)
        payload.extend(head)
        at+=len(civil)+len(head)
    return prefix+directory+payload


if __name__=="__main__":
    data=bake()
    path=HAN/"ResidentIdentities.bytes"
    if "--check" in sys.argv:
        assert path.read_bytes()==data, "Resident identity bake differs"
    else:
        path.write_bytes(data)
    print(f"{len(PATTERNS)} families x six distinct male/female identities; {len(data):,} bytes")
