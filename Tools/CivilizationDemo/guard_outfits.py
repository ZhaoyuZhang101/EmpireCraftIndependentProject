"""Duty silhouettes belong to the game's cultures; each also has its own field livery."""
import math
from typing import NamedTuple
import numpy as np

from bake_resident_wardrobe import Tailor, normals, CENTER, HEAD, limb
from resident_outfits import MAIN, SECOND, EDGE, LINEN, TROUSER, LEATHER, HAIR, SKIN
from guard_rig import GROUND, WHEEL, HORSE, LEGS, NECK, HORSE_HEAD, TAIL, leg_joints


class Livery(NamedTuple):
    helmet: str
    shield: str
    coat: str
    badge: str
    horse: int
    saddle: str
    cart: str
    spokes: int


LIVERIES = {name:Livery(*settings.split()[:4], int(settings.split()[4]), *settings.split()[5:7],
                        int(settings.split()[7])) for name,settings in {
    "Neutral":"cap oval padded bar 2 scallop open 6",
    "Aosong":"brim hex vest chevron 3 tabs box 8",
    "Arab":"wrap crescent robe moon 2 sweep canopy 6",
    "Aztec":"fan round woven steps 0 tabs panel 5",
    "Bantu":"fold hide woven lozenge 3 fringe light 7",
    "China":"visor square vest star 1 straight box 8",
    "Corporate":"hard hex vest bar 1 straight covered 6",
    "Egypt":"veil oval linen sun 2 point shrine 6",
    "ElfFancy":"leaf leaf leaves leaf 4 leaf bower 7",
    "Emperor":"crest tower plate twin 1 sweep panel 8",
    "Frankish":"brow kite mail chevron 0 point panel 8",
    "Germanic":"ridge round mail cross 2 tabs open 6",
    "Huaxia":"lamellar tower lamellar cloud 0 tabs panel 8",
    "India":"pagri round scale sun 3 sweep canopy 9",
    "Japan":"kabuto fan lamellar twin 1 point panel 6",
    "Kosher":"coif notch robe twin 2 fringe open 7",
    "Manzhou":"tassel oval lamellar chevron 3 tabs covered 8",
    "Ojibwe":"band hide woven leaf 0 fringe light 5",
    "Persepolis":"felt scallop scale star 4 point shrine 8",
    "Roma":"roman tower plate bar 0 straight panel 8",
    "Shanhai":"antler leaf leaves cloud 4 leaf bower 9",
    "Slavonic":"spire kite mail lozenge 3 point open 7",
    "Swahili":"kofia round robe wave 4 fringe canopy 6",
    "Viking":"nose round mail cross 2 scallop open 8",
    "Western":"hood kite padded star 4 sweep covered 7",
    "Xizang":"fur notch padded wave 3 scallop shrine 6",
    "Youmu":"steppe oval scale bar 2 sweep light 7",
    "Zulu":"circlet hide woven steps 1 fringe light 5",
}.items()}

# Shared pigment slots follow the civilian's registered fabric ramps.
IRON, BRONZE, STEEL, OAK, DARKWOOD, STRING, HOOF, HORSE_START, GOLD, OLIVE, PAPER = (
    187,188,189,190,191,192,193,194,199,200,201)
PIGMENTS = ["77828a","ad8655","aeb9ba","9c7953","65503e","d4c199","453b38",
            "a56546","5d4842","a38a69","bb9a70","c3c1b4","dcb774","71827a","e7dbc2"]


class GuardArt(Tailor):
    def beam(self, a, b, r, color, joint, sides=6, radius_end=None):
        a,b=np.array(a),np.array(b)
        axis=normals(b-a)
        if np.linalg.norm(axis)<.5:
            return
        ref=[0,1,0] if abs(axis[1])<.90 else [1,0,0]
        u=normals(np.cross(ref,axis)); v=np.cross(axis,u)
        if np.isscalar(r): r=(r,r)
        end=r if radius_end is None else radius_end
        if np.isscalar(end): end=(end,end)
        circle=[(math.cos(i*math.tau/sides), math.sin(i*math.tau/sides)) for i in range(sides)]
        ring1=[a+u*(r[0]*x)+v*(r[1]*y) for x,y in circle]
        ring2=[b+u*(end[0]*x)+v*(end[1]*y) for x,y in circle]
        for i in range(sides):
            j=(i+1)%sides
            self.polygon([ring1[i],ring1[j],ring2[j],ring2[i]],color,joint,ring1[i]+ring1[j]-2*a)
        self.polygon(ring1,color,joint,-axis)
        self.polygon(ring2,color,joint,axis)

    def ball(self, center, dims, color, joint, sides=10):
        x,y,z=center
        rx,ry,rz=dims
        levels=[(y+ry*h,rx*r,rz*r,x,z) for h,r in [(-.97,.18),(-.68,.73),(-.14,1),(.43,.91),(.81,.60),(.98,.19)]]
        self.shell(levels,[color]*5,joint,sides)

    def placard(self, outline, center, u, v, normal, depth, border, face, joint):
        """A raised, rimmed panel with a closed edge and lightly convex front."""
        c=np.array(center);u=np.array(u);v=np.array(v);n=np.array(normal)
        base=[c+u*x+v*y for x,y in outline]
        front=[p+n*depth for p in base]
        inner=[c+(p-c)*.865+n*(depth+.007) for p in base]
        for i,p in enumerate(base):
            j=(i+1)%len(base)
            self.polygon([p,base[j],front[j],front[i]],border,joint,p+base[j]-2*c)
            self.polygon([front[i],front[j],inner[j],inner[i]],border,joint,n)
            self.polygon([c+n*(depth+.032),inner[i],inner[j]],face,joint,n)
            self.polygon([c,base[j],p],border,joint,-n)

    def badge(self, pattern,c,u,v,normal,joint,color=EDGE):
        c=np.array(c);u=np.array(u);v=np.array(v)
        def draw(points):
            self.polygon([c+u*x+v*y for x,y in points],color,joint,normal)
        if pattern in ("lozenge","leaf","sun","star","moon","cloud"):
            if pattern=="star":
                draw([(math.sin(i*math.pi/5)*(.50 if i%2 else 1), math.cos(i*math.pi/5)*(.50 if i%2 else 1))
                      for i in range(10)])
            elif pattern=="cloud":
                draw([(-1,-.22),(-.9,.16),(-.52,.17),(-.36,.63),(.11,.68),(.38,.27),(.72,.26),(.98,-.18)])
            elif pattern=="moon":
                draw([(-.72,.70),(-.83,.05),(-.43,-.58),(.39,-.65),(.86,-.20),(.34,-.21),(-.14,.03)])
            elif pattern=="sun":
                draw([(math.sin(i*math.pi/4),math.cos(i*math.pi/4)) for i in range(8)])
            else:
                draw([(0,.96),(.67,-.04),(0,-.95),(-.64,-.04)])
        elif pattern=="steps":
            draw([(-1,-.48),(-1,-.08),(-.63,-.08),(-.63,.31),(-.20,.31),(-.20,.68),(.22,.68),
                  (.22,.31),(.63,.31),(.63,-.08),(1,-.08),(1,-.48)])
        elif pattern in ("chevron","wave"):
            for dy in [-.34,.25]:
                draw([(-.96,dy-.26),(-.96,dy+.02),(0,dy+.46),(.96,dy+.02),(.96,dy-.26),(0,dy+.15)])
        elif pattern=="cross":
            draw([(-.19,-.90),(.19,-.90),(.19,.90),(-.19,.90)])
            draw([(-.88,-.18),(.88,-.18),(.88,.18),(-.88,.18)])
        else:
            for dx in ([-.39,.39] if pattern=="twin" else [0]):
                draw([(dx-.16,-.83),(dx+.16,-.83),(dx+.16,.83),(dx-.16,.83)])


def helmet(w,k,role):
    kind=k.helmet
    if kind in ("veil","coif","hood","wrap","fur","felt"):
        w.headcloth(.21 if kind!="veil" else .258,.109,51,LINEN if kind in ("veil","wrap") else SECOND)
    if kind in ("fan","band","circlet","leaf","antler"):
        w.hat([(-.013,.098,.108),(.019,.105,.112),(.051,.098,.104)],[EDGE,SECOND])
        if kind in ("fan","leaf","antler"):
            for side in [-1,1]:
                tip=.168 if kind=="fan" else .112
                w.leaf((side*.06,1.627,-.012),(side*tip,1.808 if kind=="antler" else 1.751,-.035),
                       .031,EDGE if kind!="leaf" else SECOND)
                if kind=="antler":
                    w.leaf((side*.089,1.712,-.024),(side*.18,1.766,-.040),.021,EDGE)
        return
    if kind in ("pagri","wrap","fold","kofia"):
        w.hat([(-.006,.110,.114),(.027,.126,.124),(.058,.121,.119,-.009),
               (.087,.123 if kind!="kofia" else .103,.110,.008),(.124,.078 if kind!="kofia" else .092,.092)],
              [SECOND,EDGE,LINEN if kind in ("kofia","wrap") else MAIN,SECOND],12)
        if kind in ("pagri","fold"):
            w.leaf((-.113,1.659,-.018),(-.154,1.468,-.065),.043,LINEN)
        return
    wide=kind in ("brim","kabuto","steppe","tassel","visor","hard","lamellar")
    high=kind in ("spire","felt","hood","steppe","tassel","kabuto","lamellar")
    fabric=kind in ("brim","soft","hood","felt","fur","cap")
    main=SECOND if fabric else (OLIVE if kind in ("visor","hard") else IRON)
    width=.177 if kind in ("brim","kabuto") else .138 if wide else .111
    top=.154 if high else .101
    w.hat([(-.016,width,width*.94),(.003,width*1.02,width*.96),(.026,.108,.116),
           (.067,.101,.105),(top,.048,.05,-.022 if kind in ("hood","felt") else 0), (top+.016,.026,.026)],
          [EDGE,main,main,main,EDGE],10)
    if k.helmet in ("roman","crest","ridge","brow"):
        w.beam((.027,1.704,-.104),(.027,1.75,.081),(.039,.057),SECOND,HEAD,8,(.038,.067))
    if k.helmet in ("nose","spire","brow","roman","lamellar","kabuto","crest"):
        for side in [-1,1]:
            w.leaf((side*.087,1.618,.022),(side*.092,1.483,.054),.033,IRON)
    if kind in ("nose","brow"):
        w.leaf((0,1.625,.103),(0,1.548,.121),.017,BRONZE)
    if kind in ("tassel","lamellar","steppe"):
        w.leaf((.006,1.755,-.005),(.059,1.671,-.096),.029,EDGE)


def coat_armor(w,k,role):
    metal=k.coat in ("plate","lamellar","scale","mail","modern")
    material=IRON if metal else SECOND
    if role==2:
        w.strap(-.14,1.37,.13,.938,.069,LEATHER)
        w.strap(.116,1.354,-.087,1.052,.055,SECOND)
        w.panel([(-.111,1.31),(-.028,1.35),(.067,1.24),(-.04,1.109),(-.115,1.16)],LEATHER,.010)
        w.mantle(.234,.224,77,-.06,SECOND)
    elif role==4:
        w.panel([(-.08,1.275),(.072,1.275),(.147,.773),(-.16,.739)],SECOND,.015)
        w.strap(-.108,1.37,-.064,1.246,.034,LEATHER)
        w.strap(.099,1.37,.063,1.246,.035,LEATHER)
        w.strap(-.129,1.354,.137,.94,.044,EDGE,.017)
    else:
        w.mantle(.161 if k.coat!="robe" else .316,.235,40,0,material)
        w.panel([(-.152,1.31),(-.094,1.374),(.094,1.374),(.151,1.31),(.134,1.048),
                 (0,.987),(-.137,1.048)],material,.014)
        if k.coat in ("lamellar","scale","plate","woven","quilt","padded"):
            for y in [1.092,1.163,1.235]:
                w.panel([(-.124,y),(.129,y),(.129,y+.022),(-.124,y+.022)],
                        BRONZE if metal else EDGE,.019)
        if k.coat=="leaves":
            for side in [-1,1]:
                w.leaf((side*.111,1.352,.039),(side*.242,1.228,-.015),.048,EDGE,18)
        if k.coat in ("vest","linen","robe","straps"):
            w.strap(-.122,1.361,.132,1.01,.056,EDGE,.019)
            w.box(.098,1.208,.135,.071,.088,.026,SECOND,18)
    w.sash(.970,.069,LEATHER)
    w.box(0,1.002,.144,.062,.040,.025,BRONZE,19)


def shield(w,k):
    shapes={
        "tower":[(-.8,1),(.8,1),(1,.78),(1,-.75),(.65,-1),(-.65,-1),(-1,-.75),(-1,.78)],
        "square":[(-.9,1),(.9,1),(1,.85),(1,-.83),(.88,-1),(-.88,-1),(-1,-.83),(-1,.85)],
        "kite":[(0,1),(.81,.75),(1,.36),(.65,-.44),(0,-1.16),(-.65,-.44),(-1,.36),(-.81,.75)],
        "leaf":[(0,1.18),(.74,.69),(1,-.01),(.66,-.62),(0,-1.12),(-.67,-.62),(-1,-.01),(-.74,.69)],
        "hide":[(0,1.15),(.68,.61),(.95,-.03),(.66,-.65),(0,-1.15),(-.66,-.65),(-.95,-.03),(-.68,.61)],
        "fan":[(-.81,1),(.81,1),(1,.67),(.84,-.43),(.32,-1),(-.32,-1),(-.84,-.43),(-1,.67)],
        "notch":[(-.96,.72),(-.36,.56),(0,1),(.37,.56),(.96,.72),(.9,-.45),(0,-1),(-.9,-.45)],
        "crescent":[(-1,.63),(-.39,.43),(0,.85),(.55,1),(1,.45),(.92,-.44),(0,-1),(-.85,-.48)],
    }
    sides=6 if k.shield=="hex" else 14
    outline=shapes.get(k.shield,[(math.sin(i*math.tau/sides)*(1 if k.shield!="scallop" or i%2 else .86),
                                      math.cos(i*math.tau/sides)) for i in range(sides)])
    broad=.248 if k.shield!="hide" else .180
    length=.27 if k.shield in ("round","hex") else .34 if k.shield=="oval" else .385
    center=np.array([-.248,.984,.117])
    u=np.array([.90,0,.435]); n=np.array([-.435,0,.90]); v=np.array([0,1,0])
    w.placard(outline,center,u*broad,v*length,n,.031,IRON if k.coat in ("plate","mail") else BRONZE,SECOND,27)
    w.badge(k.badge,center+n*.072,u*.127,v*.150,n,27)
    if k.shield in ("round","oval","hex"):
        w.ball(center+n*.093,(.044,.050,.034),BRONZE,27,8)


def infantry(w,k):
    shield(w,k)
    # A single solid stylized parade prop has no moving or functional internals.
    bottom=np.array([.302,.368,-.058]); top=np.array([.324,1.744,.084])
    w.beam(bottom,top,.019,DARKWOOD,32,7)
    w.leaf((top[0]-CENTER,top[1]-.012,top[2]),(.307,1.903,.107),.042,STEEL,32)
    if k.helmet in ("lamellar","kabuto","tassel","antler"):
        w.leaf((.298,1.732,.084),(.407,1.611,.067),.031,EDGE,32)
    w.pouch(1,.105,False)


def archery(w,k):
    # Bow, visible back quiver, feathers and a separate fitted forearm bracer.
    recurve=k.helmet in ("lamellar","kabuto","tassel","steppe","wrap","pagri","felt","spire")
    grip=np.array([-.218,.813,.048])
    knots=[]
    for y,bend in [(-.56,.232),(-.47,.227),(-.28,.083),(0,0),(.27,.081),(.47,.226),(.56,.230)]:
        curve=bend-(.048 if recurve and abs(y)>.50 else 0)
        knots.append(grip+[-curve-y*.16, y, .041+curve*.25+y*.25])
    for i,(a,b) in enumerate(zip(knots,knots[1:])):
        w.beam(a,b,.024 if i in (2,3) else .016,OAK if i in (1,2,3,4) else EDGE,27,6)
    w.beam(knots[0],knots[-1],.008,STRING,27,4)
    w.beam(grip+[-.005,-.048,.033],grip+[.005,.049,.059],.023,LEATHER,27,6)
    w.beam((-.117,.973,-.114),(.169,1.467,-.138),(.069,.062),LEATHER,18,8,(.087,.075))
    w.beam((.139,1.420,-.135),(.17,1.474,-.138),(.089,.077),EDGE,18,8)
    for j in range(3):
        dx=(j-1)*.041
        tip=(.20+dx,1.634+(.04 if j==1 else 0),-.157)
        w.beam((.158+dx,1.443,-.138),tip,.009,OAK,18,5)
        w.leaf((tip[0]-.042,tip[1]-.055,tip[2]),(tip[0]-.006,tip[1]+.038,tip[2]),.015,LINEN,18)
    w.beam((-.196,.861,.003),(-.184,1.039,-.007),(.063,.062),LEATHER,26,8,(.065,.062))


def horse(w,k,standard=True,plain=False):
    coat=HORSE_START+k.horse
    mane=DARKWOOD if k.horse!=4 else HOOF
    w.ball((0,1.112,-.058),(.269,.309,.658),coat,HORSE,14)
    w.ball((0,1.135,-.466),(.285,.315,.338),coat,HORSE,12)
    w.ball((0,1.158,.338),(.252,.310,.289),coat,HORSE,12)
    w.beam((0,1.282,.323),(0,1.694,.608),(.215,.218),coat,NECK,12,(.118,.133))
    w.ball((0,1.641,.635),(.139,.163,.190),coat,HORSE_HEAD,12)
    w.beam((0,1.641,.652),(0,1.466,.925),(.134,.131),coat,HORSE_HEAD,10,(.090,.083))
    w.ball((0,1.463,.920),(.094,.080,.087),mane,HORSE_HEAD)
    for side in [-1,1]:
        w.beam((side*.079,1.737,.606),(side*.113,1.905,.633),(.043,.038),coat,HORSE_HEAD,7,.009)
        w.ball((side*.117,1.659,.734),(.028,.031,.025),HAIR,HORSE_HEAD,7)
        w.beam((side*.119,1.735,.624),(side*.096,1.497,.912),.019,LEATHER,HORSE_HEAD,5)
        w.beam((side*.113,1.721,.663),(side*.140,1.638,.749),.016,EDGE,HORSE_HEAD,6)
        # Reins loop back to the mounted hand, joining two stable rig anchors.
        w.beam((side*.096,1.503,.906),(side*.190,1.435,.548),.012,LEATHER,HORSE,5)
        w.beam((side*.190,1.435,.548),(side*.156,1.600,.171),.012,LEATHER,HORSE,5)
        w.ball((side*.101,1.514,.902),(.026,.027,.025),BRONZE,HORSE_HEAD,7)
    w.beam((0,1.395,.235),(0,1.782,.574),(.060,.103),mane,NECK,8,(.047,.073))
    w.beam((0,1.208,-.682),(0,.974,-.821),(.084,.079),mane,TAIL,8,(.080,.093))
    w.beam((0,.976,-.820),(0,.623,-.887),(.08,.093),mane,TAIL,8,(.043,.032))
    for leg in range(4):
        points=leg_joints(leg)
        base=LEGS+leg*3
        for j,(a,b) in enumerate(zip(points,points[1:])):
            width=(.100,.069,.049)[j]
            width2=(.075,.046,.038)[j]
            w.beam(a,b,(width,width*1.16),coat if j<2 else mane,base+j,8,(width2,width2*1.17))
            if j:
                w.ball(a,(width*1.05,width*.98,width*1.14),coat if j==1 else mane,base+j,8)
        a=points[-1]
        w.ball(a+[0,-.015,.024],(.066,.063,.091),HOOF,base+2,8)
    # Visible saddle blanket, seams, tack and stirrups on both flanks.
    lowers={
        "scallop":[-.35,-.44,-.37,-.44,-.35], "sweep":[-.31,-.36,-.40,-.43,-.45],
        "tabs":[-.32,-.45,-.32,-.45,-.32], "fringe":[-.42,-.49,-.43,-.49,-.42],
        "leaf":[-.30,-.46,-.39,-.48,-.28], "point":[-.28,-.35,-.50,-.35,-.28],
        "straight":[-.36,-.36,-.36,-.36,-.36]}
    drop=lowers[k.saddle]
    z=[-.557,-.396,-.230,-.070,.125]
    for side in [-1,1]:
        normal=(side,0,0)
        for i in range(4):
            def at(j,dy):
                return (side*(.277 if dy<-.1 else .214),1.39+dy,z[j])
            w.polygon([at(i,0),at(i+1,0),at(i+1,drop[i+1]),at(i,drop[i])],LEATHER if plain else SECOND,HORSE,normal)
            w.polygon([at(i,drop[i]+.040),at(i+1,drop[i+1]+.040),at(i+1,drop[i+1]),at(i,drop[i])],
                      DARKWOOD if plain else EDGE,HORSE,normal)
        if plain: continue
        w.badge(k.badge,(side*.285,1.165,-.297),(0,0,.094),(0,.09,0),normal,HORSE)
        w.beam((side*.212,1.44,-.11),(side*.325,.844,-.035),.021,LEATHER,HORSE,6)
        for zoff in [-.049,.060]:
            w.beam((side*.329,.873,-.035),(side*.36,.795,-.035+zoff),.013,BRONZE,HORSE,5)
        w.beam((side*.36,.795,-.084),(side*.36,.795,.025),.014,BRONZE,HORSE,5)
    w.ball((0,1.421,-.133),(.226,.071,.255),LEATHER,HORSE,12)
    w.beam((-.184,1.451,-.326),(.184,1.451,-.326),(.055,.068),DARKWOOD,HORSE,8)
    w.beam((-.163,1.449,.071),(.163,1.449,.071),(.05,.065),LEATHER,HORSE,8)
    if not standard:return
    # A saddle targe and a standard carried behind the seat identify mounted
    # guards independently of horse colour and remain clear of the rider's knees.
    disc=[(math.sin(i*math.pi/6),math.cos(i*math.pi/6)) for i in range(12)]
    w.placard(disc,(.293,1.209,-.389),(0,0,.157),(0,.184,0),(1,0,0),.019,BRONZE,SECOND,HORSE)
    w.badge(k.badge,(.348,1.209,-.389),(0,0,.082),(0,.092,0),(1,0,0),HORSE)
    w.beam((-.162,1.14,-.39),(-.215,2.097,-.508),.014,DARKWOOD,HORSE,6)
    standard=[(-.215,2.082,-.505),(-.219,1.897,-.500),(-.228,1.850,-.779),
              (-.229,1.944,-.724),(-.234,2.011,-.808)]
    w.polygon(standard,SECOND,HORSE,(-1,0,0))
    w.polygon([(-.219,2.078,-.505),(-.223,2.040,-.504),(-.238,1.982,-.760),(-.237,2.012,-.807)],EDGE,HORSE,(-1,0,0))


def carriage(w,k):
    # Single solid art prop. The two broad wheels turn about the same transverse
    # axis; the axle, solid tube, field chest and coloured side panels stay level.
    cx=.408
    def box(x,y,z,dims,color,handle=GROUND):
        w.box(cx+x-CENTER,y,z,*dims,color,handle)
    wheel_r=.366
    modern=k.helmet in ("visor","hard","brim")
    for side in [-1,1]:
        x=cx+side*.373
        center=np.array([x,.385,.78])
        n=(side,0,0)
        segments=16
        for i in range(segments):
            a,b=math.tau*i/segments,math.tau*(i+1)/segments
            def point(angle,r,face):
                return center+[face*.042,math.sin(angle)*r,math.cos(angle)*r]
            for face in [-1,1]:
                w.polygon([point(a,wheel_r,face),point(b,wheel_r,face),point(b,wheel_r-.053,face),point(a,wheel_r-.053,face)],
                          OAK,WHEEL,(face,0,0))
            w.polygon([point(a,wheel_r,-1),point(b,wheel_r,-1),point(b,wheel_r,1),point(a,wheel_r,1)],IRON,WHEEL,
                      (0,math.sin((a+b)*.5),math.cos((a+b)*.5)))
        for j in range(k.spokes):
            theta=j*math.tau/k.spokes
            p=center+[0,math.sin(theta)*.321,math.cos(theta)*.321]
            w.beam(center,p,.022,DARKWOOD if k.cart=="box" else OAK,WHEEL,5)
        w.beam(center-[.062,0,0],center+[.062,0,0],.085,BRONZE,WHEEL,9)
        if modern:
            w.beam(center-[.038,0,0],center+[.038,0,0],.254,OLIVE,WHEEL,14)
            for j in range(6):
                a=math.tau*j/6
                p=center+[side*.041,.164*math.sin(a),.164*math.cos(a)]
                w.beam(p,p+[side*.010,0,0],.040,HOOF,WHEEL,6)
        # Cheeks, bed and handles are broader than the resident's normal outline.
        xrail=cx+side*.174
        w.beam((xrail,.209,.107),(xrail,.556,1.052),(.061,.074),OAK,GROUND,6)
        w.beam((xrail,.209,.130),(xrail,.603,-.25),.035,DARKWOOD,GROUND)
        panel=[(-.37,-.22),(.43,-.22),(.54,.12),(.39,.40),(-.20,.43),(-.48,.11)]
        if k.cart in ("shrine","covered","bower"):
            panel=[(-.5,-.20),(.5,-.20),(.43,.40),(0,.65),(-.45,.42)]
        w.placard(panel,(xrail+side*.027,.483,.742),(0,0,.55),(0,.31,0),n,.019,BRONZE,SECOND,GROUND)
        w.badge(k.badge,(xrail+side*.082,.505,.760),(0,0,.106),(0,.070,0),n,GROUND)
    w.beam((cx-.395,.385,.78),(cx+.395,.385,.78),.041,IRON,GROUND,8)
    box(0,.487,.773,(.372,.107,.645),DARKWOOD)
    tube=BRONZE if k.cart in ("shrine","canopy","bower","light") else IRON
    start=np.array([cx,.650,.519]); end=np.array([cx,.839,1.480])
    w.beam(start,end,(.136,.128),tube,GROUND,12,(.096,.101))
    for off,r in [(0,.146),(.35,.125),(.88,.114)]:
        a=start+(end-start)*off
        w.beam(a,a+(end-start)*.075,r,BRONZE if tube==IRON else IRON,GROUND,12)
    w.beam(end,end+[0,.004,.022],.101,HOOF,GROUND,12)
    box(0,.307,.23,(.309,.182,.268),SECOND)
    box(0,.406,.23,(.337,.033,.284),EDGE)
    if modern:
        # Broad angular silhouette of an industrial carriage's protective plate.
        outer=[(-1,-.72),(-.96,.62),(-.69,.97),(-.18,.97),(0,.74),(.18,.97),(.69,.97),(.96,.62),(1,-.72)]
        w.placard(outer,(cx,.745,.672),( .391,0,0),(0,.274,-.061),(0,.212,.976),.022,IRON,OLIVE,GROUND)
        w.badge(k.badge,(cx,.861,.695),(.088,0,0),(0,.071,-.015),(0,.212,.976),GROUND)
    if k.cart=="light":
        for side in [-1,1]:
            w.beam((cx+side*.146,.26,.175),(cx+side*.160,.45,-.01),.026,OAK,GROUND)
        w.ball((cx,.442,.125),(.180,.120,.145),SECOND,GROUND,8)
    if k.cart=="bower":
        for side in [-1,1]:
            a=(cx+side*.145,.55,.424)
            b=(cx+side*.286,.972,.24)
            w.leaf((a[0]-CENTER,a[1],a[2]),(b[0]-CENTER,b[1],b[2]),.089,SECOND,GROUND)
    if k.cart in ("covered","canopy","shrine","bower"):
        for side in [-1,1]:
            w.beam((cx+side*.145,.405,.150),(cx+side*.145,1.025,.132),.018,OAK,GROUND)
        if k.cart in ("canopy","bower"):
            for side in [-1,1]:
                w.polygon([(cx,1.077,-.012),(cx,1.077,.38),(cx+side*.253,.945,.413),(cx+side*.253,.945,-.046)],
                          SECOND,GROUND,(side*.2,1,0))
                w.polygon([(cx+side*.253,.945,.413),(cx+side*.253,.945,-.046),(cx+side*.253,.891,.02),
                           (cx+side*.253,.917,.163),(cx+side*.253,.880,.321)],EDGE,GROUND,(side,0,0))
        else:
            box(0,.999,.15,(.355,.053,.194),BRONZE)
    if k.cart in ("shrine","panel","covered"):
        w.beam((cx-.185,.47,.398),(cx-.185,1.035,.398),.012,DARKWOOD,GROUND)
        w.polygon([(cx-.185,1.027,.398),(cx-.185,.884,.398),(cx-.185,.838,.185),
                   (cx-.185,.937,.223),(cx-.185,.970,.144)],EDGE,GROUND,(1,0,0))
