"""Bake compact duty kits sharing the town residents' body and GPU animation atlas."""
import struct
import sys
import zlib
import numpy as np

from bake_resident_wardrobe import HAN, common_body, ramp, read_source
from resident_outfits import OUTFITS, MAIN, SECOND, EDGE, LINEN, TROUSER, LEATHER
from guard_outfits import (LIVERIES, GuardArt, PIGMENTS, helmet, coat_armor,
                          infantry, archery, horse, carriage)
from guard_rig import AXLE, WHEEL, build_atlas, mounted_handles


def packed(data):
    comp=zlib.compressobj(9,wbits=-15)
    return comp.compress(data)+comp.flush()


def bake():
    v,f,body_atlas=read_source()
    core=common_body(v,f)
    extra_atlas=build_atlas(body_atlas)
    atlas=np.concatenate([body_atlas,extra_atlas],axis=1)
    register=sorted(OUTFITS)
    assert set(LIVERIES)==set(register)|{"Huaxia"}
    # Huaxia normally wears the archived straw hat. Its duty coat uses the
    # same head, hemp, dark wrap and cinnabar dyes with a crossed front closure.
    blocks=[]
    for family,kit in sorted(LIVERIES.items()):
        if family=="Huaxia":
            start,leg,hem,flare,cut,cuff,end=6,"boots",.684,.20,"wrap",.071,.847
        else:
            start=25+6*register.index(family)
            _,_,leg,hem,flare,cut,cuff,end,_=OUTFITS[family]
        for role in range(1,5):
            w=GuardArt(core,start,"bare" if leg=="bare" and role in (1,2) else "boots")
            if family=="Huaxia":
                w.roles.update({MAIN:6,SECOND:14,EDGE:15,LINEN:16,TROUSER:12})
            sleeve=min(end) if isinstance(end,tuple) else end
            length=max(.64 if role!=3 else .762,min(.857,hem))
            w.coat(length,flare,cut,cuff,min(1.13,sleeve+.07) if role==2 else min(.931,sleeve))
            coat_armor(w,kit,role)
            helmet(w,kit,role)
            if family=="Huaxia":
                w.strap(-.081,1.371,.090,1.179,.036,LINEN,.021)
            if role==1:
                infantry(w,kit)
            elif role==2:
                archery(w,kit)
            elif role==3:
                # Transform the skin, clothing and headwear together. Horse and
                # tack vertices appended afterwards already carry equine channels.
                for p in w.vertices:
                    p[6]=int(mounted_handles(p[6]))
                horse(w,kit)
            else:
                carriage(w,kit)
            vertices=np.array(w.vertices,dtype="<f4")
            if role==4:
                wheel=vertices[:,6]==WHEEL
                vertices[wheel,9]=5
                vertices[wheel,10:12]=AXLE[1:3]
            faces=np.array(w.faces,dtype="<u2")
            if len(vertices)>=65536:
                raise ValueError((family,role,"16-bit indices"))
            h=vertices[:,6].astype(int)
            rest=np.c_[vertices[:,:3],np.ones(len(vertices))]
            lower=np.full(3,np.inf)
            upper=-lower
            for frame in atlas:
                posed=np.einsum("vij,vj->vi",frame[h],rest)
                lower=np.minimum(lower,posed.min(axis=0))
                upper=np.maximum(upper,posed.max(axis=0))
            extra_v,extra_f=vertices[len(core[0]):],faces[len(core[1]):]
            chunk=(struct.pack("<2I6f",len(extra_v),extra_f.size,*lower,*upper)+w.limb_pigments
                   +extra_v.tobytes()+extra_f.tobytes())
            blocks.append((family.encode("ascii"),role,packed(chunk)))
    palette=np.array([ramp(color) for color in PIGMENTS],dtype="u1")
    # Bronze and metal highlights use the same specular pigment channel as the Han export.
    palette[[0,1,2,12],:,3]=255
    movement=packed(extra_atlas.tobytes())
    root=(struct.pack("<4s4I",b"GRD1",extra_atlas.shape[1],len(atlas),len(palette),len(blocks))
          +palette.tobytes()+struct.pack("<I",len(movement))+movement)
    offset=len(root)+sum(1+len(name)+9 for name,_,_ in blocks)
    directory=bytearray()
    for name,role,chunk in blocks:
        directory.extend(bytes([len(name)])+name+struct.pack("<BII",role,offset,len(chunk)))
        offset+=len(chunk)
    return root+directory+b"".join(block[2] for block in blocks)


if __name__=="__main__":
    asset=HAN/"TownGuardKit.bytes"
    result=bake()
    if "--check" in sys.argv:
        assert result==asset.read_bytes(),"Rebaked town duty art differs"
    else:
        asset.write_bytes(result)
    print(f"{len(LIVERIES)*4} duty meshes; {len(result):,} bytes")
