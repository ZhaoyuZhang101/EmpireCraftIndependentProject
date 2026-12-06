"""Bake ORBIS's original, faceted tabletop machines, aircraft and ships. Forward is +Z."""
import argparse
import math
import struct
from pathlib import Path
import zlib

import numpy as np

ROOT=Path(__file__).resolve().parents[2]
ASSET=ROOT/"Assets/ORBIS/Resources/ORBIS/CivilizationDemo/EpochMiniatures.bytes"
# The last channel marks heraldic cloth, enamel and recognition stripes for the realm dye.
WOOD=(137,88,54,0); OAK=(186,140,86,0); GOLD=(217,175,94,0); LINEN=(230,217,181,0)
INK=(47,51,55,0); IRON=(83,91,92,0); STEEL=(146,157,158,0); PLATE=(137,145,124,40)
GLASS=(102,167,175,0); TEAL=(111,212,216,0); MARK=(194,153,125,205); BRICK=(149,76,58,0)
HIDE=(145,104,77,0); WHITE=(231,225,200,0); DECK=(172,133,94,0); BRONZE=(166,128,76,0)
SKIN=(190,139,102,0)
V=np.array


class Form:
    def __init__(self,compact):
        self.fine=not compact
        self.n=10 if self.fine else 6
        self.xyz=[]; self.faces=[]; self.colors=[]

    def face(self,points,color,out):
        points=np.asarray(points,dtype=float)
        cross=np.cross(points[1]-points[0],points[2]-points[0])
        if np.linalg.norm(cross)<1.e-7:return
        if np.dot(cross,out)<0:points=points[::-1]
        at=len(self.xyz)
        self.xyz.extend(points); self.colors.extend([color]*len(points))
        self.faces.extend((at,at+i,at+i+1) for i in range(1,len(points)-1))

    def skins(self,rings,center,color):
        for a,b in zip(rings,rings[1:]):
            for i in range(len(a)):
                j=(i+1)%len(a); points=[a[i],a[j],b[j],b[i]]
                self.face(points,color,np.mean(points,0)-center)
        self.face(rings[0],color,np.mean(rings[0],0)-center)
        self.face(rings[-1],color,np.mean(rings[-1],0)-center)

    def tube(self,a,b,r,color,r2=None,n=None):
        a,b=V(a,dtype=float),V(b,dtype=float); d=b-a
        axis=d/np.linalg.norm(d); ref=(1,0,0) if abs(axis[1])>.8 else (0,1,0)
        u=np.cross(axis,ref);u/=np.linalg.norm(u);v=np.cross(axis,u)
        rings=[]
        for p,width in [(a,r),(b,r if r2 is None else r2)]:
            rx,ry=(width,width) if np.isscalar(width) else width
            rings.append([p+u*(rx*math.cos(t))+v*(ry*math.sin(t)) for t in np.arange(n or self.n)*math.tau/(n or self.n)])
        self.skins(rings,(a+b)/2,color)

    def body(self,stations,color,x=0):
        # Each chine station is (z, bottom, upper deck, half beam). Flat deck and keel
        # give a broad silhouette, with sloping sides that catch different daylight.
        rings=[]
        for z,b,t,w in stations:
            rings.append([V((x+dx*w,b+dy*(t-b),z)) for dx,dy in
                [(-.55,0),(.55,0),(.99,.38),(1,.73),(.76,1),(-.76,1),(-1,.73),(-.99,.38)]])
        self.skins(rings,np.mean(rings,axis=(0,1)),color)

    def box(self,c,d,color):
        x,y,z=c; dx,dy,dz=V(d)*.5
        rings=[[V((x+i*dx,y+j*dy,zz)) for i,j in [(-1,-1),(1,-1),(1,1),(-1,1)]] for zz in (z-dz,z+dz)]
        self.skins(rings,V(c),color)

    def plate(self,xz,y,thickness,color):
        # A swept-back wing and a notched tail are concave. Clip convex ears
        # in the section plane so the top and bottom follow every trailing edge.
        def turn(a,b,c):
            return (b[0]-a[0])*(c[1]-a[1])-(b[1]-a[1])*(c[0]-a[0])
        section=list(xz)
        if sum(a[0]*b[1]-a[1]*b[0] for a,b in zip(section,section[1:]+section[:1]))<0:
            section.reverse()
        ring=[[V((x,yy,z)) for x,z in section] for yy in (y-thickness/2,y+thickness/2)]
        for i,a in enumerate(section):
            j=(i+1)%len(section); b=section[j]
            self.face((ring[0][i],ring[0][j],ring[1][j],ring[1][i]),color,(b[1]-a[1],0,a[0]-b[0]))
        remain=list(range(len(section)))
        while len(remain)>2:
            for k,b in enumerate(remain):
                a=remain[k-1]; c=remain[(k+1)%len(remain)]
                p,q,r=(section[t] for t in (a,b,c))
                signed=turn(p,q,r)
                if abs(signed)<1e-8:
                    del remain[k]
                    break
                if signed<0 or any(min(turn(p,q,section[v]),turn(q,r,section[v]),turn(r,p,section[v]))>=-1.e-8
                                   for v in remain if v not in (a,b,c)):
                    continue
                for face,normal in ((ring[0],(0,-1,0)),(ring[1],(0,1,0))):
                    self.face((face[a],face[b],face[c]),color,normal)
                del remain[k]
                break
            else:
                raise ValueError(f"Cannot triangulate plate {section}")

    def pod(self,c,r,color):
        x,y,z=c; w,h,l=r
        self.body([(z+l*a,y-h*k,y+h*k,w*k) for a,k in
            [(-1,.16),(-.72,.80),(-.22,1),(.44,.94),(.78,.62),(1,.10)]],color,x)

    def wheel(self,x,y,z,r,color=INK,spokes=False):
        sign=1 if x>0 else -1
        self.tube((x-.065,y,z),(x+.065,y,z),r,color,n=self.n)
        self.tube((x,y,z),(x+sign*.081,y,z),r*.69,OAK if spokes else IRON,n=self.n)
        if self.fine:
            outer=x+sign*.087
            if spokes:
                for i in range(4):
                    dy=math.sin(i*math.pi/4)*r*.75; dz=math.cos(i*math.pi/4)*r*.75
                    self.tube((outer,y-dy,z-dz),(outer,y+dy,z+dz),.018,OAK,n=4)
            self.tube((outer,y,z),(outer+sign*.035,y,z),r*.23,GOLD if spokes else STEEL,n=8)

    def pennant(self,x,y,z,h,span):
        self.tube((x,y,z),(x,y+h,z),.024,WOOD,n=5)
        a=(x,y+h*.96,z);b=(x,y+h*.66,z);c=(x+span*.48,y+h*.68,z+.045);d=(x+span,y+h*.82,z-.035)
        for poly in [(a,b,c),(a,c,d)]:
            self.face(poly,MARK,(0,0,1));self.face(poly,MARK,(0,0,-1))


def mount(m,x,z):
    # A harnessed horse in profile, with separate ears, neck, nose and four planted legs.
    m.pod((x,.88,z),(.23,.25,.48),HIDE)
    m.tube((x,.95,z+.26),(x,1.39,z+.52),.19,HIDE,.115)
    m.pod((x,1.41,z+.62),(.11,.13,.20),HIDE)
    for side in (-1,1):
        m.tube((x+side*.065,1.49,z+.51),(x+side*.09,1.66,z+.47),.044,INK,.012,5)
        for front in (-1,1):
            knee=(x+side*.135,.41,z+.26*front+.06*side)
            m.tube((x+side*.13,.83,z+.24*front),knee,.075,HIDE,.047)
            m.tube(knee,(x+side*.15,.06,z+.32*front+.05*side),.047,INK,.05)
    m.tube((x,.96,z-.37),(x,.44,z-.59),.089,INK,.036)
    m.box((x,1.03,z+.08),(.475,.10,.11),MARK)


def crew(m,x,ground,z,modern=False):
    def point(dx,y,dz):return (x+dx,ground+y,z+dz)
    # Planted boots, bent elbow and the forward hand remain legible at field scale.
    cloth=PLATE if modern else MARK
    for s in (-1,1):
        m.tube(point(s*.072,.63,0),point(s*.11,.075,s*.055),.073,IRON if modern else WOOD,.047,n=6)
        if m.fine:m.pod(point(s*.11,.055,s*.055+.04),(.058,.05,.088),INK)
    m.tube(point(0,.55,0),point(0,.94,.03),(.133,.108),cloth,(.176,.115),n=8)
    m.tube(point(0,.61,.003),point(0,.65,.008),(.138,.112),INK,n=8)
    m.tube(point(0,.92,.03),point(0,1.02,.035),.066,SKIN,n=6)
    m.pod(point(0,1.085,.045),(.107,.139,.105),SKIN)
    m.tube(point(0,1.14,.04),point(0,1.22,.028),.126,IRON if modern else BRONZE,.077,n=8)
    for s in (-1,1):
        elbow=point(s*.15,.76,.10); hand=point(s*.14,.82,.25+(.04 if s>0 else 0))
        m.tube(point(s*.135,.90,.03),elbow,.057,cloth,.047,n=6)
        m.tube(elbow,hand,.049,SKIN,.033,n=6)


def land(m,i):
    if i==18:
        for s in (-1,1): mount(m,s*.35,.73)
        m.body([(-1.36,.44,1.02,.43),(-1.22,.39,1.08,.58),(-.54,.39,.92,.53)],WOOD)
        m.box((0,.96,-.64),(1.12,.12,.14),MARK)
        for s in (-1,1):
            m.wheel(s*.62,.46,-.95,.44,INK,True)
            m.tube((s*.47,.59,-.72),(s*.43,.84,.69),.037,OAK)
        m.pennant(-.42,.93,-1.10,.85,.30)
        crew(m,0,.59,-.96)
        if m.fine:
            for s in (-1,1):m.tube((s*.14,1.42,-.66),(s*.35,1.40,1.34),.011,HIDE,n=4)
    elif i==26:
        m.box((0,.16,0),(1.10,.16,1.52),WOOD)
        for s in (-1,1):
            m.tube((s*.46,.12,-.66),(s*.28,1.22,-.13),.075,OAK,.048,6)
            m.tube((s*.47,.12,.67),(s*.28,1.22,-.13),.065,WOOD,.043,6)
        m.tube((-.31,1.20,-.13),(.31,1.20,-.13),.073,HIDE,n=6)
        m.tube((0,.49,-.74),(0,1.56,.53),.061,WOOD,.045,6)
        m.pod((0,1.53,.54),(.216,.092,.203),HIDE)
        m.pod((0,1.60,.54),(.108,.084,.099),IRON)
        m.box((0,.28,.58),(1.02,.10,.09),MARK)
        if m.fine:
            for x,z in [(.25,-.49),(.0,-.35),(-.25,-.47)]:m.pod((x,.29,z),(.13,.12,.14),IRON)
        crew(m,-.70,0,-.56)
    elif i in (27,28):
        for s in (-1,1):
            for z in (-.69,.56):m.wheel(s*.57,.27,z,.25,INK,True)
            m.box((s*.43,.41,0),(.16,.18,1.98),WOOD)
            m.tube((s*.44,.43,-.73),(s*.37,1.48,.04),.069,OAK,n=5)
            m.tube((s*.44,.43,.82),(s*.37,1.48,.04),.064,OAK,n=5)
        m.box((0,.41,0),(1.04,.14,1.72),OAK)
        m.box((0,.49,-.69),(1.06,.095,.095),MARK)
        if i==27:
            m.tube((-.57,.76,-.23),(.57,.76,-.23),.19,LINEN)
            m.tube((0,.71,-.22),(0,1.45,.70),.087,WOOD,.060)
            m.pod((0,1.46,.73),(.21,.11,.19),OAK)
            m.tube((-.52,.95,.32),(.52,.95,.32),.08,BRICK)
        else:
            m.tube((-.5,1.44,.04),(.5,1.44,.04),.09,IRON)
            m.tube((0,1.19,-.47),(0,2.14,1.22),.096,WOOD,.052)
            m.box((0,.96,-.39),(.49,.49,.42),INK)
            m.tube((0,2.13,1.21),(0,1.73,1.40),.022,LINEN)
            m.pod((0,1.69,1.42),(.11,.10,.14),HIDE)
        if m.fine: m.pennant(-.42,.57,-.8,.65,.27)
        crew(m,-.77,0,-.65)
    elif i in (29,30,31):
        r=.45 if i==29 else .40 if i==30 else .48
        for s in (-1,1):
            m.wheel(s*.57,r,-.04,r,INK,i==29)
            m.tube((s*.23,.45,-.03),(s*(.22 if i==29 else .54),.10,-1.18),.084,WOOD if i==29 else PLATE)
        m.box((0,.47,-.08),(.8,.23,1.1),WOOD if i==29 else PLATE)
        m.box((0,.58,-.30),(.74,.065,.14),MARK)
        h=.93 if i!=31 else 1.33; l=1.33 if i!=31 else .95
        m.tube((0,.62,-.36),(0,h,l),.175 if i!=31 else .24,BRONZE if i==29 else IRON,.11 if i!=31 else .17)
        for t in (.12,.40,.91):
            z=-.36+(l+.36)*t; y=.62+(h-.62)*t
            m.tube((0,y,z-.045),(0,y+.016,z+.045),.18 if i==29 else .163, GOLD if i==29 else STEEL)
        if i>=30:
            for s in (-1,1):m.box((s*.29,.81,.02),(.43,.53,.11),PLATE)
        crew(m,-.70,0,-.78,i!=29)
    elif i in (9,25):
        big=i==25
        m.pod((0,1.33,0),(.49 if big else .36,.38,.39),PLATE if big else STEEL)
        m.pod((0,1.85,.09),(.22,.20,.23),IRON)
        m.box((0,1.87,.30),(.31,.055,.07),TEAL)
        for s in (-1,1):
            m.pod((s*.52,1.51,-.01),(.22,.18,.23),MARK)
            m.tube((s*.46,1.44,0),(s*.57,1.10,.19),.106,IRON)
            m.tube((s*.57,1.10,.14),(s*.58,1.10,.61 if big else .44),.115,STEEL,.07)
            if big:m.pod((s*.58,.40,0),(.25,.24,.75),PLATE);m.box((s*.59,.28,.08),(.42,.06,.78),TEAL)
            else:
                m.tube((s*.2,1.02,0),(s*.245,.57,.10),.12,PLATE)
                m.tube((s*.245,.57,.10),(s*.28,.17,-.02),.102,IRON)
                m.pod((s*.28,.13,.09),(.14,.11,.23),STEEL)
        if m.fine:m.box((0,1.38,.32),(.35,.18,.10),MARK)
    else:
        tracked=i in (23,24); modern=i==24; rocket=i==32
        m.body([(-1.19,.31,.64,.38),(-.94,.25,.76,.59),(.48,.24,.72,.61),
                (1.11,.30,.58,.50),(1.23,.38,.46,.34)],PLATE)
        for s in (-1,1):
            if tracked:
                m.body([(-1.17,.20,.42,.11),(-.95,.035,.57,.17),(.87,.035,.56,.17),(1.13,.22,.40,.12)],INK,x=s*.61)
                if m.fine:
                    for z in np.linspace(-.79,.78,6):m.wheel(s*.69,.29,z,.19,IRON)
            else:
                for z in ((-.78,-.20,.72) if rocket else (-.74,.70)):m.wheel(s*.62,.27,z,.26)
        if rocket:
            m.body([(.22,.61,1.13,.47),(.63,.60,1.21,.52),(1.04,.54,.96,.45)],PLATE)
            m.box((0,1.01,.99),(.83,.16,.045),GLASS)
            for x in (-.34,-.11,.11,.34):
                m.tube((x,.88,-.89),(x,1.22,.32),.105,IRON)
                if m.fine:m.tube((x,1.18,.21),(x,1.24,.34),.110,MARK)
        else:
            if i==22:
                m.body([(-.74,.66,.88,.32),(-.46,.65,1.13,.39),(.23,.66,.98,.34),(.50,.65,.74,.27)],MARK)
                m.box((0,.98,.20),(.52,.14,.06),GLASS)
                m.tube((0,.93,-.02),(0,1.28,-.02),.191,IRON,.165)
                m.tube((0,1.18,.11),(0,1.20,.76),.043,IRON,.031)
                for s in (-1,1):
                    m.box((s*.41,.63,.88),(.18,.09,.11),LINEN)
            elif not modern:
                m.pod((0,.94,-.08),(.49,.286,.55),MARK)
                m.tube((0,1.12,-.19),(0,1.31,-.19),.193,PLATE,.162)
                m.box((0,.93,.35),(.36,.24,.18),PLATE)
                m.tube((0,.96,.36),(0,1.00,1.52),.090,IRON,.056)
            else:
                m.body([(-1.07,.73,.95,.35),(-.72,.69,1.06,.56),(.12,.69,1.01,.59),
                        (.67,.73,.88,.25)],MARK)
                m.tube((0,.88,.50),(0,.93,2.04),.099,IRON,.048)
                m.tube((0,.90,1.03),(0,.915,1.29),.099,PLATE,.081)
                for s in (-1,1):
                    m.body([(-1.1,.39,.65,.092),(-.89,.31,.72,.100),(.71,.32,.71,.100),(1.07,.45,.62,.07)],
                           PLATE,x=s*.70)
                    for z in ((-.56,-.17,.22,.61) if m.fine else (-.41,.41)):
                        m.box((s*.79,.52,z),(.04,.19,.29),IRON)
                m.box((.27,1.09,-.21),(.22,.15,.24),GLASS)
            if m.fine:m.tube((-.22,1.03,-.28),(-.23,1.51,-.32),.013,INK,n=4)


def sail(m,x,y,z,width,height,dyed=False):
    # Cambered cloth with a lower scallop; the two faces are lit independently.
    n=6 if m.fine else 3
    for i in range(n):
        def edge(j,top):
            u=j/n;a=(u-.5)*2
            return (x+a*width*(.50 if top else .45),y+(height if top else .09*a*a),z+.18*(1-a*a))
        p=[edge(i,False),edge(i+1,False),edge(i+1,True),edge(i,True)]
        c=MARK if dyed and i in (n//2,n//2-1) else LINEN
        m.face(p,c,(0,0,1));m.face(p,c,(0,0,-1))
    m.tube((x-width*.54,y+height,z),(x+width*.54,y+height,z),.025,WOOD,n=5)


def sea(m,i):
    early=i in (33,34,35,39,40,44)
    if i==33:
        for x in np.linspace(-.53,.53,7 if m.fine else 5):
            m.tube((x,.14,-1.12),(x,.17,1.22-abs(x)*.4),.122,WOOD,n=7)
        for z in (-.74,.66):m.box((0,.25,z),(1.30,.09,.11),OAK)
        m.tube((0,.22,0),(0,1.71,.025),.038,WOOD,n=6);sail(m,0,.65,.04,1.06,.85,True)
        return
    if i==45:
        m.pod((0,.32,0),(.52,.44,2.0),IRON);m.pod((0,.81,-.14),(.21,.34,.44),STEEL)
        m.tube((0,.98,-.11),(0,1.32,-.11),.037,INK)
        m.plate([(-.81,-1.43),(0,-1.32),(.81,-1.43),(.58,-1.62),(0,-1.62),(-.58,-1.62)],.33,.07,PLATE)
        m.box((0,1.04,-.14),(.34,.045,.39),MARK)
        for s in (-1,1):
            m.plate([(s*.09,.32),(s*.77,.22),(s*.66,-.04),(s*.10,.04)],.62,.07,IRON)
        m.body([(-1.89,.28,.68,.035),(-1.62,.28,.88,.051),(-1.40,.30,.63,.033)],IRON)
        if m.fine:
            for z in (-.9,.74):m.box((0,.73,z),(.12,.028,.25),STEEL)
        return
    length={34:1.97,35:1.94,36:1.79,37:1.79,38:2.01,39:2.02,40:2.14,41:2.32,42:2.27,43:2.36,44:1.50,46:2.38}[i]
    width=(.48 if i in (34,37,38,44) else .63 if i!=46 else .74)
    deck=.55 if early else .62
    def hull(y0,y1,w,color):
        m.body([(length*z,y0+lift,y1+lift,width*k*w) for z,k,lift in
                [(-1,.37,.05),(-.80,.88,.035),(-.38,1,0),(.31,1,0),(.70,.73,.03),(1,.045,.14)]],color)
    hull(.012,deck,1,WOOD if early else IRON)
    hull(deck*.70,deck*.85,1.024,MARK if early else BRICK)
    hull(deck-.008,deck+.055,.90,DECK if early or i==41 else STEEL)
    if i in (34,44,39):
        for s in (-1,1):
            for z in np.linspace(-length*.64,length*.50,6 if m.fine else 3):
                m.tube((s*width*.75,deck+.05,z),(s*(width+.52),.20,z-.28),.033,OAK,.045,5)
        if i==34:
            m.tube((0,.36,length*.84),(0,.31,length+.42),.12,GOLD,.025)
            m.tube((0,deck,-.06),(0,2,-.06),.043,WOOD,n=6);sail(m,0,1.08,-.06,1.42,.80,True)
        elif i==44:
            for z in (-.62,-.10,.43):m.pod((0,.75,z),(.31,.26,.24),BRICK)
            m.pennant(0,.67,-.89,1.05,.45)
        else:
            for y,w,l in ((.90,1.01,1.68),(1.36,.64,1.03)):
                m.box((0,y,-.18),(w,.48,l),MARK)
                m.body([(-.18-l*.61,y+.21,y+.33,w*.45),(-.18-l*.45,y+.21,y+.47,w*.56),
                        (-.18+l*.45,y+.21,y+.47,w*.56),(-.18+l*.61,y+.21,y+.33,w*.45)],INK)
            m.pennant(0,1.77,-.25,.67,.42)
        return
    if i in (35,40):
        count=3 if i==40 else 2
        for j,z in enumerate(np.linspace(-length*.47,length*.46,count)):
            h=2.46 if j==count//2 else 2.10
            m.tube((0,deck,z),(0,h+.20,z),.044,WOOD,.024)
            sail(m,0,.92,z+.04,1.60-(j%2)*.10,.78,j==0)
            sail(m,0,1.75,z+.03,1.07,h-1.77)
            if m.fine:
                for s in (-1,1):m.tube((0,h,z),(s*width*.88,deck,z-.33),.010,HIDE,n=4)
        m.box((0,.83,-length*.64),(width*1.38,.39,.64),MARK)
        if m.fine:
            for s in (-1,1):
                for z in np.linspace(-length*.6,length*.55,7):m.box((s*width*.93,.47,z),(.085,.09,.12),INK)
        return
    if i==46:
        m.plate([(-.83,-2.12),(.70,-2.12),(.86,-1.60),(.86,1.62),(.66,2.07),(-.72,2.08),(-.94,.60)],.71,.14,IRON)
        for z in np.linspace(-1.69,1.65,8 if m.fine else 4):
            m.box((-.32,.792,z),(.049,.018,.23),WHITE)
        m.box((.51,.99,-.22),(.32,.45,.91),STEEL);m.box((.50,1.29,-.17),(.40,.17,.62),GLASS)
        for x,z in ((-.59,-1.04),(-.57,-.47),(.16,1.22)):
            m.plate([(x-.205,z-.14),(x,z+.20),(x+.205,z-.14),(x,z-.047)],.84,.045,LINEN)
            m.pod((x,.86,z+.01),(.045,.052,.20),MARK)
        if m.fine:m.tube((.5,1.38,-.25),(.5,1.79,-.25),.034,IRON)
        return
    modern=i in (38,42,43); capital=i in (41,42,43)
    m.body([(-.97,deck,.93,.34),(-.55,deck,1.22 if modern else 1.06,.40),(.25,deck,1.19,.39),(.62,deck,.98,.23)],PLATE)
    m.box((0,1.22,.012),(.48,.18,.32),MARK)
    if i==36:
        m.tube((0,.93,0),(0,1.60,-.01),.151,INK,.124)
        for s in (-1,1):m.wheel(s*.59,.52,-.15,.32,IRON,True)
    elif i==38:
        m.body([(-.52,1.05,1.35,.34),(-.20,1.06,1.60,.36),(.27,1.04,1.49,.28)],STEEL)
        for s in (-1,1):
            m.face([(s*.33,1.29,-.28),(s*.27,1.49,-.17),(s*.28,1.48,.04),(s*.355,1.30,.105)],
                   GLASS,(s,0,0))
        m.tube((0,1.49,-.12),(0,1.96,-.12),.09,IRON,.035,n=4)
        m.box((0,1.94,-.12),(.48,.06,.07),STEEL)
    elif i==42:
        m.tube((0,1.24,.02),(0,1.89,.00),.151,STEEL,.055,n=4)
        for s in (-1,1):
            for z in (-.80,-.52,-.24):
                m.tube((s*.16,.95,z),(s*.56,1.27,z+.12),.116,IRON,.096,n=6)
                m.tube((s*.49,1.208,z+.10),(s*.565,1.275,z+.122),.112,MARK,.101,n=6)
        m.box((0,1.70,-.03),(.48,.09,.13),GLASS)
    elif i==43:
        m.body([(-.78,1.03,1.13,.36),(-.38,1.03,1.62,.29),(.07,1.03,1.73,.14),(.48,1.03,1.20,.18)],IRON)
        for s in (-1,1):
            m.face([(s*.34,1.04,-.61),(s*.25,1.32,-.38),(s*.17,1.46,-.02),(s*.26,1.17,-.07)],TEAL,(s,0,0))
            m.plate([(s*.25,-1.18),(s*.72,-1.36),(s*.79,-.89),(s*.31,-.63)],.89,.095,IRON)
    else:
        for z in ((-.64,-.27) if capital else (-.69,-.24)):m.tube((0,.95,z),(0,1.60,z-.075),.14,INK,.10)
        m.tube((0,1.13,.12),(0,1.92,.12),.045,IRON,.018)
        if i==41:
            for s in (-1,1):
                m.tube((s*.29,1.02,.34),(0,1.95,.21),.037,STEEL,.023,n=5)
            m.box((0,1.82,.20),(.48,.16,.24),IRON)
            m.tube((-.45,2.00,.20),(.45,2.00,.20),.022,WOOD,n=5)
    positions=[(length*.54,1,0),(-length*.61,-1,0)]
    if i==41:positions=[(1.60,1,0),(.90,1,.19),(-.94,-1,.17),(-1.71,-1,0)]
    for z,direction,lift in positions:
        base=deck+lift
        m.tube((0,deck+.04,z),(0,base+.30,z),.26 if capital else .16,STEEL,.21 if capital else .115)
        guns=3 if i==41 else 2 if i in (42,43) else 1
        for x in np.linspace(-(guns-1)*.078,(guns-1)*.078,guns):
            reach=1.08 if i==43 else .66 if capital else .40
            m.tube((x,base+.23,z),(x,base+.29,z+reach*direction),.056 if i==43 else .039,TEAL if i==43 else INK,.035,n=6)
            if i==43:m.box((x,base+.34,z+reach*direction*.47),(.068,.055,.83),IRON)
    if i in (38,42,43):
        for z in (-.89,-.70):m.box((0,deck+.15,z),(.63,.14,.12),MARK if i==43 else INK)
    if m.fine:m.pennant(-.09,1.25,-.11,.45,.19)


def air(m,i):
    if i==52:
        m.pod((0,.57,.23),(.39,.36,.78),PLATE);m.pod((0,.63,.64),(.34,.28,.46),GLASS)
        m.tube((0,.54,-.31),(0,.83,-1.64),.21,MARK,.082)
        m.box((0,.83,-1.61),(.08,.54,.29),PLATE)
        m.tube((0,.77,.04),(0,1.10,.04),.065,IRON)
        for ang in (0,math.pi/2):
            c,s=math.cos(ang),math.sin(ang)
            m.plate([(x*c-z*s,.04+x*s+z*c) for x,z in [(-1.56,-.06),(-.10,-.10),(1.51,.02),(1.58,.08),(.04,.10),(-1.52,.04)]],1.105,.034,INK)
        for s in (-1,1):
            m.tube((s*.34,.17,-.47),(s*.34,.17,.60),.037,IRON)
            if m.fine:m.tube((s*.22,.4,.20),(s*.34,.17,.20),.031,STEEL)
        return
    prop=i in (47,48,51); bomber=i==51; stealth=i==50
    if stealth:
        m.plate([(-1.68,-.91),(-.77,-.62),(-.65,-.96),(-.27,-.69),(0,-.92),
                 (.27,-.69),(.65,-.96),(.77,-.62),(1.68,-.91),(0,1.62)],.41,.12,IRON)
        m.body([(-.93,.34,.46,.42),(-.16,.36,.62,.34),(1.43,.39,.50,.035)],PLATE)
    else:
        length=1.63 if bomber else 1.22
        m.body([(-length,.42,.57,.065),(-.72*length,.36,.67,.12),(-.16*length,.28,.79,.26),
                (.48*length,.29,.74,.29),(.86*length,.37,.65,.19),(length,.43,.57,.095)],MARK if i==47 else PLATE)
        span=2.04 if bomber else 1.56
        if prop:
            for y in ([.31, .98] if i==47 else [.43]):
                m.plate([(-span,-.21),(-span,.17),(-.72,.38),(.72,.38),(span,.17),(span,-.21),
                        (.76,-.35),(-.76,-.35)],y,.076,LINEN if i==47 else (PLATE if bomber else MARK))
            if i==47:
                for s in (-1,1):
                    for z in (-.11,.13):m.tube((s*1.13,.35,z),(s*1.22,.94,z),.031,WOOD,n=5)
        else:
            m.plate([(-1.67,-.71),(-1.56,-.30),(-.28,.64),(.28,.64),(1.56,-.30),(1.67,-.71),
                     (.38,-.44),(-.38,-.44)],.43,.085,STEEL)
            for s in (-1,1):
                m.tube((s*.24,.48,-1.14),(s*.27,.49,.27),.13,IRON,.11)
                m.tube((s*.27,.49,.27),(s*.28,.49,.32),.10,INK)
        m.plate([(-.63,-length+.01),(0,-length+.43),(.63,-length+.01),(.55,-length-.10),(-.55,-length-.10)],.51,.058,MARK)
        m.body([(-length,.50,.70,.039),(-length+.18,.51,1.03,.044),(-length+.41,.49,.57,.028)],MARK)
    m.pod((0,.71,.18 if prop else .51),(.18,.145,.30),GLASS)
    if prop:
        for x in ((-.67,.67) if bomber else (0,)):
            z= .67 if bomber else 1.15
            if bomber:m.pod((x,.45,.12),(.17,.16,.58),PLATE)
            m.tube((x-.06,.28,z),(x+.065,.79,z),.038,INK,.059,n=5)
            m.tube((x,.53,z-.05),(x,.53,z+.13),.116,GOLD,.052,n=8)
    if m.fine:
        for x in (-.92,.92):m.box((x,.995 if i==47 else .477,-.09),(.18,.018,.34),MARK if i==47 else WHITE)


def packed(data):
    d=zlib.compressobj(9,wbits=-15)
    return d.compress(data)+d.flush()


def bake():
    orders=[9,18,22,23,24,25,*range(26,53)]
    rows=[]
    for i in orders:
        for low in (False,True):
            form=Form(low)
            (air if i>=47 else sea if i>=33 else land)(form,i)
            xyz=np.asarray(form.xyz,"<f4"); colors=np.asarray(form.colors,"u1")
            faces=np.asarray(form.faces,"<u2")
            assert 0<len(xyz)<18000 and np.isfinite(xyz).all()
            assert np.any(colors[:,3]),("missing livery",i)
            rows.append((i,low,packed(struct.pack("<II",len(xyz),faces.size)+xyz.tobytes()+colors.tobytes()+faces.tobytes())))
    offset=8+10*len(rows);table=bytearray(struct.pack("<4sI",b"EMU1",len(rows)))
    for i,low,chunk in rows:
        table.extend(struct.pack("<BBII",i,low,offset,len(chunk)));offset+=len(chunk)
    return table+b"".join(chunk for _,_,chunk in rows)


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument("--check",action="store_true")
    args=parser.parse_args();data=bake()
    if args.check: assert ASSET.read_bytes()==data
    else: ASSET.write_bytes(data)
    print(f"33 original miniatures with detail and strategic meshes, {len(data):,} bytes")
