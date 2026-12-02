"""Original fitted epoch uniforms and handheld silhouettes on the ORBIS Han rig."""
import argparse
import math
import struct
from concurrent.futures import ProcessPoolExecutor

import numpy as np
from bake_guard_kit import packed
from bake_resident_wardrobe import CENTER, HAN, HEAD, common_body, read_source
from guard_outfits import (GuardArt, LIVERIES, BRONZE, STEEL, OAK, DARKWOOD, IRON, GOLD,
                          OLIVE, PAPER, coat_armor, helmet, shield, horse, archery)
from guard_rig import mounted_handles, build_atlas, HORSE, HORSE_HEAD
from resident_outfits import OUTFITS, MAIN, SECOND, EDGE, LINEN, TROUSER, LEATHER

# IDs are the stable serialized EeUnitId values. Siege pieces and powered vehicles use the
# miniature bank. These figures share the original face, gait, mount and material palette.
ORDERS = (0, 1, 2, 3, 4, 5, 6, 7, 8, 10, 11, 12, 13, 14, 15, 16, 17, 19, 20, 21, 53)


def equipment(w, unit, kit):
    hand = 32
    def shaft(start, end, radius=.021, color=OAK):
        w.beam(start, end, radius, color, hand, 7)
    if unit == 0:
        shaft((.307,.69,-.05),(.34,1.38,.13),.042,DARKWOOD)
        w.ball((.34,1.41,.14),(.090,.165,.083),OAK,hand,8)
        w.mantle(.25,.235,70,-.08,LEATHER)
    elif unit == 1:
        shaft((.31,.49,-.05),(.325,1.49,.09),.026)
        w.placard([(-.48,-1),(.44,-.72),(1,-.26),(.96,.95),(-.39,.72),(-.85,.22)],
                  (.35,1.44,.14),(.132,0,.128),(0,.155,0),(-.70,0,.71),.024,BRONZE,GOLD,hand)
        disc=[(math.cos(q*math.tau/12),math.sin(q*math.tau/12)) for q in range(12)]
        w.placard(disc,(-.25,.97,.095),(.215,0,.10),(0,.245,0),(-.42,0,.91),.028,BRONZE,LEATHER,27)
        w.ball((-.275,.97,.16),(.058,.058,.048),BRONZE,27,8)
    elif unit in (2,4,19,20):
        high = {2:1.93,4:2.58,19:1.86,20:2.28}[unit]
        tip = (.34,high-.2,.15)
        shaft((.30,.23,-.084),tip,.020)
        w.leaf((tip[0]-CENTER,tip[1]-.015,tip[2]),(.317,high,.178),
               .041 if unit==2 else .033,BRONZE if unit==2 else STEEL,hand)
        if unit in (2,20): shield(w,kit)
        if unit==2:w.leaf((.31,high-.19,.14),(.53,high-.19,.16),.046,BRONZE,hand)
        if unit in (4,20):
            w.polygon([tip,(.346,high-.29,.14),(.354,high-.31,-.158)],SECOND,hand,(1,0,0))
    elif unit in (3,21):
        shaft((.31,.75,-.08),(.313,.99,.012),.029,DARKWOOD)
        shaft((.25,.975,.001),(.37,.975,.009),.023,BRONZE)
        w.leaf((.312-CENTER,.975,.007),(.295,1.67,.14),.051,STEEL,hand)
        if unit==3: shield(w,kit)
        if unit==21:
            w.beam((-.16,.83,-.14),(.16,1.54,-.16),.038,OAK,18,7)
            w.beam((.15,1.49,-.16),(.22,1.70,-.17),.019,IRON,18,7)
    elif unit == 10:
        for dx in [-.02,.025]:
            shaft((.31+dx,.91,-.01),(.39+dx,1.245,.24),.011,LEATHER)
        w.ball((.41,1.26,.25),(.056,.057,.06),IRON,hand,7)
        w.pouch(-1,.155,False)
    elif unit in (11,12):
        if unit == 12:
            archery(w,kit)
        else:
            points=[(-.26,.42,.00),(-.24,.62,.14),(-.23,.88,.19),(-.22,1.14,.14),(-.205,1.37,-.015)]
            for a,b in zip(points,points[1:]): w.beam(a,b,.020,OAK,27,6)
            w.beam(points[0],points[-1],.008,PAPER,27,5)
        w.strap(-.14,1.363,.13,.955,.052,LEATHER)
    elif unit == 13:
        shaft((.305,.85,-.16),(.31,.94,.58),.039)
        w.beam((.31,.94,.45),(.035,.93,.285),.025,IRON,hand,7)
        w.beam((.31,.94,.45),(.585,.93,.285),.025,IRON,hand,7)
        w.beam((.035,.93,.285),(.585,.93,.285),.010,PAPER,hand,5)
        w.box(.28,.89,.02,.065,.12,.26,LEATHER,hand)
    elif unit in (5,6,7,8,14,15,16,17):
        # Slung wooden stocks, shorter service rifles and shouldered support tubes read
        # differently even on a full formation. All are solid silhouette props.
        big = unit in (15,16,17)
        length = {5:1.15,6:1.04,7:.90,8:.64,14:.55,15:.81,16:.88,17:.75}[unit]
        raised = unit in (5,6,14,16,17)
        bottom = np.array([.305,.71,-.18])
        upper = bottom + [.085 if raised else .04,length*(.86 if raised else .39),length*(.71 if raised else .92)]
        shaft(bottom,bottom+(upper-bottom)*.54,.058 if big else .042,LEATHER if unit in (5,6,7,14) else IRON)
        radius = .105 if unit==16 else .080 if unit in (14,15,17) else .026
        shaft(bottom+(upper-bottom)*.47,upper,radius,BRONZE if unit==14 else IRON)
        if unit==5: w.leaf((upper[0]-CENTER,upper[1],upper[2]),(.40,upper[1]+.20,upper[2]+.16),.032,STEEL,hand)
        if unit in (6,7): w.strap(-.128,1.38,.112,.966,.054,LINEN)
        if unit>=8:
            w.box(.0,1.20,-.155,.24,.32,.15,OLIVE,18)
            for x in (-.092,0,.092):
                w.box(x,1.04,.125,.07,.095,.055,OLIVE if unit!=17 else STEEL,18)
        if unit in (16,17):
            top=bottom+(upper-bottom)*.86
            w.beam(top,upper,.115 if unit==16 else .081,STEEL if unit==16 else EDGE,hand,8)
            w.box(.339,1.14,.205,.11,.09,.13,EDGE,hand)
        if unit==15:
            w.box(.36,.88,.09,.12,.20,.15,OLIVE,hand)
            for dx in (-.10,.10):
                w.beam((.332,.99,.41),(.335+dx,.75,.44),.017,IRON,hand,5)
    elif unit == 53:
        w.strap(-.13,1.355,.13,.95,.048,LEATHER)
        w.pouch(1,.14,False)


def prepare():
    global core, atlas
    vertices, faces, base = read_source()
    core = common_body(vertices, faces)
    atlas = np.concatenate((base, build_atlas(base)), axis=1)


def family_blocks(family):
    kit = LIVERIES[family]
    start = 6 if family == "Huaxia" else 25 + 6 * sorted(OUTFITS).index(family)
    records = []
    for unit in ORDERS:
        mounted = unit in (19,20,21,53)
        primitive = unit in (0,10,53)
        modern = unit in (7,8,15,16,17)
        w = GuardArt(core,start,"bare" if primitive else "boots")
        if family=="Huaxia": w.roles.update({MAIN:6,SECOND:14,EDGE:15,LINEN:16,TROUSER:12})
        w.coat(.78 if primitive or mounted else .85 if modern else .66, .18 if primitive else .21,
               "split" if modern or mounted else "wrap", .065, 1.17 if primitive else .91)
        if primitive:
            w.hat([(.002,.10,.107),(.024,.11,.115),(.047,.105,.110)],[LEATHER,EDGE],10)
            w.sash(.965,.06,LEATHER)
            if unit==53:
                w.mantle(.30,.246,36,-.11,LEATHER)
            elif unit==10:
                w.strap(-.12,1.34,.125,.891,.076,LEATHER)
        elif modern:
            brim=.176 if unit==7 else .13
            w.hat([(-.012,brim,brim*.97),(.009,brim*1.03,brim),(.064,.115,.120),(.116,.075,.085),(.128,.027,.03)],
                  [IRON,OLIVE,OLIVE,IRON],12)
            w.mantle(.15,.22,64,-.03,OLIVE)
            if unit!=7:
                w.panel([(-.14,1.31),(-.09,1.38),(.10,1.38),(.15,1.30),(.137,1.01),(-.13,1.01)],
                        STEEL if unit==17 else OLIVE,.026)
                for xpos in (-.092,0,.092):
                    w.box(xpos,1.111,.155,.07,.119,.049,LEATHER if unit in (8,15) else IRON,18)
            if unit==17:
                for side in (-1,1):
                    w.ball((CENTER+side*.20,1.33,-.014),(.102,.081,.112),STEEL,23 if side<0 else 28,8)
                w.box(0,1.58,.102,.198,.062,.042,IRON,HEAD)
                w.box(0,1.583,.128,.158,.022,.014,EDGE,HEAD)
        else:
            armor_role=2 if unit in (11,12,13,14) else 3 if mounted else 1
            coat_armor(w,kit,armor_role)
            if unit in (6,21):
                w.hat([(-.008,.166,.17),(.009,.161,.17),(.042,.096,.105),(.139,.085,.09)],
                      [EDGE,SECOND,MAIN],10)
            else: helmet(w,kit,armor_role)
            if unit in (3,4,20):
                w.leaf((0,1.70,-.008),(.033,1.91,-.16),.053,SECOND,HEAD)
                for side in (-1,1):
                    for j in range(3):
                        x=side*(.07+j*.052)
                        w.panel([(x-.027,.967),(x+.027,.967),(x+.023,.755),(x-.022,.735)],IRON,.031)
            if unit in (6,21):
                w.strap(.126,1.347,-.129,.969,.061,LINEN,.037)
        equipment(w,unit,kit)
        if mounted:
            for p in w.vertices: p[6]=int(mounted_handles(p[6]))
            horse(w,kit,standard=unit==20,plain=unit==53)
            if unit==20:
                w.beam((0,1.29,.36),(0,1.625,.61),(.235,.232),IRON,HORSE_HEAD,10,(.142,.143))
                for side in (-1,1):
                    for j in range(4):
                        w.box(side*.27,1.06,-.45+j*.23,.07,.32,.22,BRONZE if j==0 else IRON,HORSE)
        v=np.asarray(w.vertices,dtype="<f4"); faces=np.asarray(w.faces,dtype="<u2")[len(core[1]):]
        # Conservative posed bounds: bound each handle's vertices in bind space, then
        # transform the eight corners through every shipped idle/walk/work frame.
        lo=np.full(3,np.inf); hi=-lo
        for h in np.unique(v[:,6]).astype(int):
            points=v[v[:,6]==h,:3]; mn=points.min(0); mx=points.max(0)
            corners=np.array([[x,y,z,1] for x in (mn[0],mx[0]) for y in (mn[1],mx[1]) for z in (mn[2],mx[2])])
            transformed=atlas[:,h] @ corners.T
            lo=np.minimum(lo,transformed.min((0,2))); hi=np.maximum(hi,transformed.max((0,2)))
        v=v[len(core[0]):]
        data=struct.pack("<2I6f",len(v),faces.size,*lo,*hi)+w.limb_pigments+v.tobytes()+faces.tobytes()
        records.append((family,unit,packed(data)))
    return records


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check",action="store_true"); parser.add_argument("--jobs",type=int,default=4)
    args=parser.parse_args()
    with ProcessPoolExecutor(max_workers=args.jobs,initializer=prepare) as pool:
        rows=[r for group in pool.map(family_blocks,sorted(LIVERIES)) for r in group]
    header=struct.pack("<4sI",b"EUK1",len(rows))
    offset=len(header)+sum(1+len(k)+9 for k,_,_ in rows)
    table=bytearray()
    for family,unit,chunk in rows:
        k=family.encode("ascii")
        table.extend(bytes([len(k)])+k+struct.pack("<BII",unit,offset,len(chunk)))
        offset+=len(chunk)
    result=header+table+b"".join(r[2] for r in rows)
    path=HAN/"EpochBattleDress.bytes"
    if args.check: assert path.read_bytes()==result
    else: path.write_bytes(result)
    print(f"{len(rows)} fitted kits, {len(result):,} bytes")
