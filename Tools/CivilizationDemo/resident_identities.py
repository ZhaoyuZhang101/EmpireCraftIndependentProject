"""Garment patterns and hair dressing for the six residents in each town roster.

The first man wears the existing culture costume. The remaining columns follow
the roster order F1, M2, F2, M3, F3. The same person's hair under a duty helmet
is tied nearer the nape, clear of the saddle, quiver and collar.
"""
import math
import numpy as np

from bake_resident_wardrobe import CENTER, HEAD, limb
from guard_outfits import GuardArt
from resident_outfits import MAIN, SECOND, EDGE, LINEN, TROUSER, LEATHER, HAIR, SKIN


# Each entry chooses an actual garment cut and a modelled hairstyle.
PATTERNS={family:[tuple(pair.split("/")) for pair in choices.split()] for family,choices in {
    "Neutral":"apron/bob vest/crop trousers/plait longcoat/part dress/knot",
    "Aosong":"jacket/pony vest/part trousers/bob overshirt/crop apron/roll",
    "Arab":"robe/plait vest/curls trousers/coil longcoat/tied drape/scarf",
    "Aztec":"weave/crown short/crop huipil/twobraids mantle/tied wrap/bun",
    "Bantu":"wrap/coil short/coils trousers/wreath drape/shortfro skirt/plait",
    "China":"jacket/bob overshirt/part trousers/pony longcoat/crop blouse/roll",
    "Corporate":"blazer/bob vest/part trousers/knot jacket/waves longcoat/coil",
    "Egypt":"dress/bob wrap/crop linen/twobraids drape/part skirt/roll",
    "ElfFancy":"petals/wreath longcoat/longtail trousers/twobraids mantle/tied robe/plait",
    "Emperor":"robe/crown vest/curls trousers/roll mantle/part tabard/bun",
    "Frankish":"dress/plait short/crop apron/twobraids mantle/waves robe/wreath",
    "Germanic":"wrap/twobraids vest/braidtail apron/plait mantle/tied longcoat/knot",
    "Huaxia":"ruqun/highbun short/topknot trousers/plait robe/tied layers/twobuns",
    "India":"drape/plait short/curls trousers/knot longcoat/tied skirt/crown",
    "Japan":"layers/bun short/topknot trousers/bob mantle/part apron/roll",
    "Kosher":"dress/scarf vest/curls apron/plait longcoat/part drape/knot",
    "Manzhou":"robe/twobuns vest/braidtail trousers/plait longcoat/tied layers/knot",
    "Ojibwe":"dress/twobraids short/braidtail trousers/plait mantle/tied wrap/knot",
    "Persepolis":"layers/wreath vest/curls trousers/plait mantle/tied robe/roll",
    "Roma":"drape/roll short/curls linen/bun tabard/part dress/crown",
    "Shanhai":"petals/twobuns robe/topknot trousers/plait mantle/longtail layers/wreath",
    "Slavonic":"dress/wreath short/crop apron/plait longcoat/waves layers/scarf",
    "Swahili":"drape/scarf short/coils trousers/coil robe/crop wrap/roll",
    "Viking":"apron/twobraids vest/braidtail trousers/plait mantle/tied dress/knot",
    "Western":"layers/waves vest/crop trousers/plait mantle/longtail robe/crown",
    "Xizang":"wrap/twobraids short/braidtail trousers/knot longcoat/tied drape/plait",
    "Youmu":"robe/plait vest/braidtail trousers/twobraids mantle/tied longcoat/knot",
    "Zulu":"weave/coil short/shortfro trousers/coils mantle/crop skirt/crown",
}.items()}

# Unisex overlapping builds, with separate jaw, cheek, shoulder, waist and hip
# measurements. The curves leave both feet on the original animation contacts.
HEIGHTS=np.array([-.10,.25,.57,.84,1.02,1.25,1.38,1.465,1.553,1.669,2.00],dtype="<f4")
SHAPES=np.array([
    [(1,1,0)]*len(HEIGHTS),
    [(1,1,0),(1,1,0),(.98,1.01,-.007),(1.10,1.07,-.018),(.90,.96,-.025),(.95,1.025,-.038),(.91,.95,-.043),(.86,.92,-.043),(.94,1,-.044),(.97,1,-.048),(.97,1,-.048)],
    [(1,1,0),(1,1,0),(.96,.97,.017),(.97,.97,.036),(.91,.94,.052),(.99,.98,.067),(1.02,.98,.082),(.92,.96,.084),(.95,.98,.090),(.97,.98,.095),(.97,.98,.095)],
    [(1,1,0),(1,1,0),(1.02,1.04,.008),(1.05,1.085,.018),(.98,1,.026),(1.02,1.06,.035),(.985,1.00,.042),(.91,.96,.048),(.99,1.01,.048),(1,1.01,.052),(1,1.01,.052)],
    [(1,1,0),(1,1,0),(1.06,1.05,-.015),(1.08,1.10,-.040),(1.07,1.11,-.057),(1.12,1.14,-.072),(1.10,1.07,-.080),(1.10,1.04,-.082),(1.05,1.055,-.082),(1.04,1.04,-.080),(1.04,1.04,-.080)],
    [(1,1,0),(1,1,0),(1.05,1.03,-.011),(1.11,1.12,-.023),(1.04,1.08,-.036),(1.045,1.085,-.045),(1.015,1.01,-.052),(.93,.96,-.050),(1.025,1.045,-.052),(1.02,1.02,-.049),(1.02,1.02,-.049)],
],dtype="<f4")


class Clothes(GuardArt):
    retain_headgear=True

    def hat(self,*args,**kwargs):
        if self.retain_headgear:
            super().hat(*args,**kwargs)

    def headcloth(self,*args,**kwargs):
        if self.retain_headgear:
            super().headcloth(*args,**kwargs)

    def leaf(self,a,b,width,color,handle=HEAD,optional=False):
        if self.retain_headgear or handle!=HEAD or color==SKIN:
            super().leaf(a,b,width,color,handle,optional)

    def box(self,x,y,z,w,h,d,color,handle=18,optional=False):
        if self.retain_headgear or handle!=HEAD:
            super().box(x,y,z,w,h,d,color,handle,optional)


def hair(w,style,duty=False):
    def bead(x,y,z,dim,pigment=HAIR):
        w.ball((CENTER+x,y,z),dim,pigment,HEAD,8)
    # The original painted hairline complements the shaped front and nape.
    w.hat([(-.017,.086,.092),(.023,.096,.100),(.056,.082,.086),(.073,.049,.054)],
          [HAIR,HAIR,HAIR],10)
    for s in [-1,1]:
        w.leaf((s*.071,1.622,.060),(s*.083,1.528,.061),.018,HAIR)
    if style in ("crop","part","tied","topknot","highbun","twobuns","knot","bun","roll","ponytail","pony"):
        side=-1 if style in ("part","roll","pony") else 1
        w.leaf((side*.061,1.650,.044),(-side*.044,1.598,.100),.035,HAIR)
        if style=="crop":
            bead(-.025,1.661,.015,(.068,.024,.074))
        elif style=="part":
            bead(.025,1.653,.018,(.078,.038,.077))
        elif style=="roll":
            for s in [-1,1]:
                bead(s*.074,1.557,-.041,(.039,.067,.056))
            bead(0,1.528,-.105,(.069,.050,.043))
        elif style=="twobuns":
            for s in [-1,1]:
                bead(s*(.092 if duty else .108),1.610 if duty else 1.666,-.044,(.053,.054,.057))
        elif style in ("bun","highbun","topknot","knot"):
            high=style in ("highbun","topknot") and not duty
            y=1.685 if high else 1.538 if style=="knot" else 1.585
            z=-.057 if high else -.112
            bead(0,y,z,(.066,.059,.057))
            if style in ("highbun","bun"):
                w.beam((-.073,y-.009,z),(.147,y+.023,z+.002),.009,EDGE,HEAD,5)
        else:
            bead(0,1.56,-.105,(.042,.040,.043))
            w.beam((CENTER,1.561,-.107),(CENTER+.024,1.403 if duty else 1.302,-.138),
                   (.050,.041),HAIR,HEAD,8,(.018,.023))
    elif style in ("bob","waves","longtail","scarf"):
        radius=.105 if style!="waves" else .123
        length=(.21 if style in ("bob","scarf") else .30)-(.05 if duty else 0)
        w.headcloth(length,radius,60 if style!="scarf" else 48,LINEN if style=="scarf" else HAIR)
        if style=="waves":
            for s in [-1,1]:
                bead(s*.095,1.451,-.039,(.051,.084,.057))
        elif style=="scarf":
            bead(0,1.509,-.122,(.049,.047,.043),SECOND)
            w.leaf((.015,1.522,-.105),(.075,1.359,-.122),.035,SECOND)
        else:
            w.leaf((-.059,1.651,.054),(.043,1.591,.091),.034,HAIR)
    elif style in ("braidtail","plait","twobraids","wreath","crown"):
        if style in ("wreath","crown"):
            for i in range(10):
                a=i*math.tau/10
                bead(math.sin(a)*.091,1.639+.015*math.cos(a),math.cos(a)*.093,
                     (.034,.031,.034))
        sides=[-1,1] if style in ("twobraids","wreath") else [1]
        nape=style=="braidtail"
        for s in sides:
            for j in range(5 if duty else 7):
                t=j/(5 if duty else 7)
                x=(.010 if nape else .092)*s + .011*math.sin(j*2.3)
                y=1.569-j*.033
                z=(-.124-t*.022 if nape else -.025+t*.084)
                bead(x,y,z,(.032-.009*t,.030,.028-.007*t))
            bead(x,y-.021,z,(.026,.015,.024),EDGE)
    else:
        # Close curls, short textured hair, a coiled updo and a wrapped cluster.
        scale=.90 if style=="coils" else 1.14 if style=="shortfro" else 1
        for level in range(2):
            for i in range(9):
                a=(i+level*.46)*math.tau/9
                r=(.087-level*.029)*scale
                bead(math.sin(a)*r,1.61+.040*level,math.cos(a)*r-.015,(.043,.043,.046))
        if style=="coil":
            bead(0,1.575 if duty else 1.689,-.072,(.075,.075,.073))


def cut(w,pattern,hem,flare,base_cut,cuff,sleeve):
    short=pattern in ("short","jacket","overshirt","vest","blazer","trousers","blouse")
    long=pattern in ("robe","dress","skirt","ruqun","layers","petals")
    h=max(.80,hem) if short else min(.48,hem) if long else max(.52,min(.72,hem))
    if pattern=="ruqun": h=.317
    r=min(flare,.184) if short else max(flare,.237) if long else max(flare,.205)
    shape=("split" if pattern in ("longcoat","trousers","blazer") else "wrap" if pattern in ("wrap","drape")
           else "petal" if pattern=="petals" else "straight" if long else base_cut)
    wrist=(1.120 if pattern in ("short","vest","weave","trousers") else .865 if pattern in ("dress","robe","longcoat")
           else min(1.10,.042+sleeve))
    width=.097 if pattern in ("robe","ruqun","layers","petals") else .057 if short else cuff
    w.coat(h,r,shape,width,wrist)


def finish(w,pattern):
    if pattern in ("trousers","vest","blazer","jacket","overshirt","blouse","short"):
        if pattern in ("trousers","short","blouse"):
            for side in [-1,1]:
                cx=CENTER+side*.092
                levels=[(.30,.059,.069,cx+side*.032,.085),(.36,.084,.097,cx+side*.033,.095),
                        (.55,.097,.110,cx+side*.023,.116),(.738,.105,.116,cx+side*.010,.064),
                        (.87,.090,.099,cx,.023)]
                w.shell(levels,[EDGE,TROUSER,TROUSER,TROUSER],lambda x,y,z:limb(x,y),8)
        for s in [-1,1]:
            if pattern in ("blazer","vest","jacket"):
                w.panel([(s*.080,1.37),(s*.147,1.328),(s*.104,1.245),(s*.010,1.104)],SECOND,.017)
            if pattern in ("overshirt","jacket","blouse"):
                w.box(s*.092,1.071,.100,.085,.088,.038,SECOND,19)
        w.sash(.974,.053,EDGE)
    elif pattern in ("robe","ruqun","dress","layers","skirt","petals"):
        w.sash(1.024,.109 if pattern in ("ruqun","skirt") else .083,SECOND,.013)
        for s in [-1,1]:
            w.strap(s*.101,1.353 if pattern!="ruqun" else .995,s*.135,.547,.027,EDGE,.012)
        if pattern=="layers":
            w.mantle(.309,.244,48,.077,SECOND)
        elif pattern=="dress":
            w.panel([(-.098,1.308),(.095,1.308),(.081,1.160),(-.081,1.16)],LINEN,.013)
        elif pattern=="petals":
            for s in [-1,1]:
                w.leaf((s*.126,1.34,.072),(s*.25,1.164,.013),.048,SECOND,18)
    elif pattern in ("mantle","drape","wrap","longcoat"):
        w.mantle(.46 if pattern!="longcoat" else .32,.263,49,.075,SECOND)
        w.strap(-.124,1.352,.147,.939,.092 if pattern=="drape" else .041,LINEN,.016)
        w.sash(.963,.072,EDGE)
    else:
        w.panel([(-.105,1.269),(.096,1.269),(.163,.659),(.026,.575),(-.169,.642)],LINEN,.015)
        w.strap(-.116,1.369,-.070,1.245,.029,SECOND,.018)
        w.strap(.122,1.366,.068,1.245,.029,SECOND,.018)
        w.sash(.962,.062,SECOND)
        if pattern in ("huipil","weave","linen"):
            for y in [.665,.718]:
                w.panel([(-.143,y),(.138,y),(.138,y+.026),(-.143,y+.026)],EDGE,.022)
