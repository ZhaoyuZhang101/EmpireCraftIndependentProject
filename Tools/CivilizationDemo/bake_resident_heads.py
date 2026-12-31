"""Fit the CC0 MakeHuman hm08 head to EmpireCraft's resident rig.

Usage: python Tools/CivilizationDemo/bake_resident_heads.py /path/to/mpfb2/src/mpfb/data
Accepts the pinned MPFB asset tree or one directory containing the seven
named input files. Only NumPy and the Python standard library are required.
No game/editor network access, Blender add-on or runtime OBJ importer.
"""
from collections import defaultdict
from hashlib import sha256
from pathlib import Path
import argparse
import struct
import numpy as np

# makehumancommunity/mpfb2 commit 33c2ef9af463d4e3c245026dfb5e27902584102c.
# See Documentation/ThirdPartyNotices.md and Documentation/MakeHuman-CC0.md.
SOURCES = {
    'base.obj': '8e761e6624b8f54536409135d1636da63b32486a90d4897f84e121d144f6fb4c',
    'african-female-young.target.gz': '1147ae55ecb0f66bade3f45176b3af187e265878322db172ad1090e9f3108e84',
    'african-male-young.target.gz': '05ed84d6df36e788cdfa8da0be15376850524b960cf2f17f3e592b9cf7d21c85',
    'asian-female-young.target.gz': 'ee17da733288434e5b6fa120497f1fa6e72bf7faad5d694b0431d7275139170d',
    'asian-male-young.target.gz': '0928ed8b9f08f60afb9884cf9e9f33a939ed3a85d7f136de9ccc88a76981d6d7',
    'caucasian-female-young.target.gz': 'e9d6212373ac5f1e2c596fa145e363385f4d169c3c6c88ede3bab93b681af041',
    'caucasian-male-young.target.gz': 'ffe69537e53148edff2776204ba48cf3bf1f3cbc72966592c8a562ab80b07333',
}

# Landmark loops in the upstream topology. Trace the vermilion border,
# not an inferred line on a texture. The last point on the mouth lies
# on the centre plane, while the eyelid and nostril close on themselves.
LID = [1,0,6,9,12,15,18,21,24,27,5078,30,33,36,41,44,47,50,5080,53,72,69,66,63,102,60,57,54]
MOUTH = [474,473,472,471,470,5362,469,419,418,433,3732,431,432,3707,444,437,475,481,487,493]
NOSTRIL = [324,321,365,327,328,329,330,331,332,334,320,325]
UPPER = [467,464,461,458,452,5352,448,415,414,427,3735]
LOWER = [495,489,483,477,439,442,3704,426,425]
RIDGE = [509,508,507,506,505,5361,504,497,498,499,3734,500,501,3705,503,502,510,511,512,513]
CREASE = [468,465,462,459,453,5353,449,417,416,430,3733,428,429,3706,443,438,476,482,488,494]


def checked(directory, name):
    source = directory / name
    if not source.exists():
        folder = '3dobjs' if name.endswith('.obj') else 'targets/macrodetails'
        source = directory / folder / name
    if sha256(source.read_bytes()).hexdigest() != SOURCES[name]:
        raise ValueError(f'Unexpected hm08 input {source}. Check upstream revision and topology.')
    return source


def read_base(directory):
    points, quads = [], []
    group = ''
    for line in checked(directory, 'base.obj').read_text().splitlines():
        if line.startswith('v '):
            points.append([float(v) for v in line.split()[1:]])
        elif line.startswith('g '):
            group = line[2:].strip()
        elif group == 'body' and line.startswith('f '):
            quads.append([int(v.split('/')[0])-1 for v in line.split()[1:]])
    return np.array(points), np.array(quads)


def edges(loop):
    return zip(loop, loop[1:]+loop[:1])


def skin(points, faces):
    # Work on a single half. The three boundaries separate hidden oral,
    # nasal and orbital cavities. Do not load any helpers or body below the neck.
    barrier = {frozenset(e) for loop in (LID, MOUTH, NOSTRIL) for e in edges(loop)}
    eligible = faces[(points[faces, 1].min(1)>6.09) & (points[faces, 0].max(1)<=0)]
    owner = {e:i for i,row in enumerate(eligible.tolist()) for e in edges(row)}
    region = set()
    queue = [int(np.flatnonzero((eligible==297).any(1))[0])]
    while queue:
        here = queue.pop()
        if here in region:
            continue
        region.add(here)
        for a,b in edges(eligible[here].tolist()):
            if (b,a) in owner and frozenset((a,b)) not in barrier:
                queue.append(owner[b,a])
    if len(region)!=1450:
        raise ValueError('Head component mismatch')
    return eligible[sorted(region)]


def smooth(a, b, value):
    t = np.clip((value-a)/(b-a),0,1)
    return t*t*(3-2*t)


def fit(points, look):
    """Align the eyes, jaw, ears and temples to the existing head joint, in mm."""
    female = look%2
    shape = look//2
    x,y,z = points.T.copy()
    y -= y[LID].mean()
    z -= z[LID].mean()
    y *= (103+2*(shape==1)+3*(shape==2)-4*female)/-y[991]
    x *= (30.5 + (shape-1)*.6)/-x[1]
    z = z*96+81
    front = smooth(38,80,z)
    # Relax the upper lids and preserve a slight rise at the mouth corners.
    mouth = front*np.exp(-((y+59)/15)**2)
    y += mouth*smooth(6,24,-x)*(1-smooth(24,44,-x))*(4.22+female*.71)
    # The stocky build is widened again by the game rig. Keep the corners
    # of the lips and the sides of the nose inside the cheekbones.
    if shape==2:
        x *= 1-front*(.096-.059*female)*np.exp(-((y+48)/31)**2)*(1-smooth(17,54,-x))
        x *= 1-(.063-.039*female)*smooth(-1,-59,y)
        z -= (1.74-female)*smooth(91,112,z)
    x *= 1+mouth*.085*(1-smooth(20,45,-x))
    socket = front*np.exp(-((x+31)/20)**4-(y/18)**4)
    x += socket*smooth(0,12,-x)*(x+30.5)*(.119-.018*shape)
    y += (.45-.111*shape)*socket*np.exp(-((y-4)/5)**2)
    x *= 1-.044*(shape==2)*smooth(1498,1465,y+1551)
    x *= 1+((shape-1)*.048+(1-female)*.073+.072*female)*smooth(-22,-80,y)
    # Narrow the neck cut inside the joint shared with the shirt. Keep the jaw
    # outside it. The nape and hidden crown tuck under all the haircuts.
    nape = (1-smooth(30,61,z))*(1-smooth(-72,-43,y))
    x *= 1-.35*nape
    z = z*(1-.42*nape)
    y += 1551
    y += (1-smooth(22,57,z))*(1-smooth(1445,1483,y))*10
    y += (1-smooth(40,70,z))*.44*np.maximum(0,1458-y)
    dome = smooth(1556+37*front,1616+26*front,y)
    x *= 1-.23*dome
    z *= 1-.20*dome
    y -= .35*np.maximum(0,y-1594)
    return np.stack((x,y,z),axis=1)


def identities(directory, base):
    # Vary builds within every population. No culture selects a face.
    targets = {}
    for name in SOURCES:
        if not name.endswith('.gz'):
            continue
        delta = np.loadtxt(checked(directory,name))
        offsets = np.zeros_like(base)
        offsets[delta[:,0].astype(int)] = delta[:,1:]
        targets[name.split('-young')[0]] = offsets
    fits = []
    for i in range(6):
        sex = 'female' if i%2 else 'male'
        weights = ((.24,.53,.23),(.18,.20,.62),(.56,.19,.25))[i//2]
        inputs = ['african','asian','caucasian']
        data = base+sum(w*targets[key+'-'+sex] for w,key in zip(weights,inputs))
        fits.append(fit(data,i))
    return np.array(fits)


def pigments(n):
    # First two interpolants are vermilion and local occlusion. Keep dark
    # creases and lip ridges through reduction. Third carries the original height above the jaw.
    colour = np.zeros((n,3))
    colour[:,1] = 1
    colour[UPPER,0] = .38
    colour[LOWER,0] = .27
    colour[RIDGE,0] = 1
    colour[CREASE,0] = 1
    colour[CREASE,1] = .86
    colour[MOUTH,0] = .85
    colour[MOUTH,1] = .53
    colour[LID,1] = .83
    colour[LID[:8]+LID[24:],1] = .36
    colour[4847:4855,1] = .68
    colour[4865:4868,1] = .71
    colour[NOSTRIL,1] = .63
    return colour


def tri_normal(p):
    return np.cross(p[...,1,:]-p[...,0,:],p[...,2,:]-p[...,0,:])


def triangulate(positions,quads):
    a,b,c,d = quads.T
    length = lambda v: (v*v).sum(1)
    swap = length(positions[a]-positions[c])>length(positions[b]-positions[d])
    q = np.where(swap[:,None],np.roll(quads,-1,axis=1),quads)
    return np.vstack([q[:,[0,1,2]],q[:,[0,2,3]]])

def simplify(fits, triangles, tint, far=False):
    """Symmetric edge decimation. Reject collapses that fold over any build."""
    pos = fits.mean(0)
    count = len(pos)
    locked = np.zeros(count,dtype=bool)
    # Keep the iris aperture, mouth split, chin point and profile landmarks.
    pins = [1,9,21,33,44,50,63,57,474,493,432,297,991,320,328,330,857,791]
    if not far:
        pins += [0,6,15,27,36,41,47,53,69,60,54,470,469,437,475,481,467,495,509,
                 513,491,324,327,332,201,317,133,4847,4849,4851,4865,5225,732,783,464,461,458,452,489,483,477,475,493]
    locked[pins] = True
    tags = np.zeros(count,dtype=int)
    tags[pos[:,0]==0] = 1
    tags[LID] = 2
    tags[MOUTH] = 3
    tags[NOSTRIL] = 4
    faces = triangles.copy()
    oriented = {e for f in faces.tolist() for e in edges(f)}
    for a,b in oriented:
        if (b,a) not in oriented and tags[a]==0:
            tags[a] = 5
    p = pos[faces]
    normals = tri_normal(p)
    area = np.linalg.norm(normals,axis=1)
    normals /= area[:,None]
    plane = np.column_stack([normals,-(normals*p[:,0]).sum(1)])
    q = plane[:,:,None]*plane[:,None,:]*np.sqrt(area)[:,None,None]
    # Spend more of the budget around the mouth and brows than on hidden
    # folds behind the ear or under headwear.
    x,y,z = p.mean(1).T
    q *= (.19+2.4*smooth(24,74,z)+.5*smooth(50,75,-x))[:,None,None]
    q *= (1-.92*smooth(1580,1620,y))[:,None,None]
    quadrics = np.zeros((count,4,4))
    for k in range(3):
        np.add.at(quadrics,faces[:,k],q)
    homog = np.column_stack([pos,np.ones(count)])
    target = 80 if far else 562
    while len(faces)>target:
        adjacent = defaultdict(set)
        incident = defaultdict(list)
        for k,face in enumerate(faces.tolist()):
            for a,b in edges(face):
                adjacent[a].add(b)
                adjacent[b].add(a)
                incident[a].append(k)
        src,dst = np.asarray([(a,b) for a,link in adjacent.items() if not locked[a]
                              for b in sorted(link) if tags[a]==0 or tags[a]==tags[b]]).T
        delta = pos[src]-pos[dst]
        cost = np.einsum('ni,nij,nj->n',homog[dst],quadrics[src],homog[dst])
        cost += (delta*delta).sum(1)*.021
        cost += ((tint[src]-tint[dst])**2).sum(1)*(1.8 if far else 15)
        order = np.argsort(cost,kind='stable')
        remap = np.arange(count)
        blocked = set()
        total = len(faces)
        for k in order:
            a,b = int(src[k]),int(dst[k])
            if a in blocked or b in blocked:
                continue
            shared = adjacent[a]&adjacent[b]
            bridge = [i for i in incident[a] if b in faces[i]]
            if len(bridge)!=len(shared):
                continue
            remaining = [i for i in incident[a] if i not in bridge]
            if not remaining:
                continue
            f = faces[remaining]
            before = tri_normal(fits[:,f])
            after = tri_normal(fits[:,np.where(f==a,b,f)])
            if np.any((before*after).sum(-1)<=.003*(before*before).sum(-1)):
                continue
            remap[a] = b
            quadrics[b] += quadrics[a]
            blocked.update(adjacent[a])
            blocked.update(adjacent[b])
            total -= len(bridge)
            if total<=target:
                break
        if total==len(faces):
            print('constrained at',total)
            break
        faces = remap[faces]
        faces = faces[(faces!=np.roll(faces,1,axis=1)).all(1)]
    return faces

def unit(v):
    return v/np.maximum(np.linalg.norm(v,axis=-1,keepdims=True),1.e-10)


def areas_and_normals(points, tris):
    normals = np.zeros_like(points)
    facet = tri_normal(points[tris])
    for k in range(3):
        np.add.at(normals,tris[:,k],facet)
    # Reflections share normal and pigment at the mid-sagittal seam.
    normals[points[:,0]==0,0] = 0
    return unit(normals),facet


def ambient(p, tris, full, used):
    # Form factors of short-range oriented discs. The other half contributes
    # to occlusion along the nasal crease, under the chin and in the ears.
    n,facet = areas_and_normals(p,full)
    lo,_ = areas_and_normals(p,tris)
    # Retain the eyelid and lip relief, soften faceting on the longer
    # polygons spanning the cheeks and brow bone.
    avg = np.zeros_like(p)
    for i in range(3):
        np.add.at(avg,tris[:,i],lo[tris[:,(i+1)%3]]+lo[tris[:,(i+2)%3]])
    avg[p[:,0]==0,0] = 0
    x,y,z = p[used].T
    strength = .26*(1+smooth(8,35,-x))*smooth(23,69,z)
    strength *= 1-smooth(14,6,abs(y-1551))
    strength *= 1-.86*smooth(16,6,abs(y-1490))
    strength += .67*(1-smooth(1466,1486,y))
    strength += .24*smooth(1548,1563,y)*smooth(23,68,z)
    normal = unit(n[used]*.87+lo[used]*.13+unit(avg[used])*strength[:,None])
    # Thin creases can survive as an isolated normal spanning an entire
    # cheek triangle. Filter over the full surface by physical radius at
    # the philtrum and between the brows, leaving lid/lip edges untouched.
    bridge = np.exp(-((y-1563)/14)**2-(x/17)**2)
    lip = np.exp(-((y-1501)/7)**2-(x/13)**2)
    blend = smooth(54,82,z)*np.minimum(1,1.29*lip+1.06*bridge)
    source = np.unique(full)
    centers = p[source]
    source_normals = n[source]
    both = np.vstack((centers,centers*[-1,1,1]))
    directions = np.vstack((source_normals,source_normals*[-1,1,1]))
    for i in np.flatnonzero(blend>.005):
        distance = (both-p[used[i]])/[6,4,5]
        weights = np.exp(-np.sum(distance**2,axis=1)*.51)
        filtered = unit(weights @ directions)
        normal[i] = unit((1-blend[i])*normal[i]+blend[i]*filtered)
    centres = p[full].mean(axis=1)
    mirror = [-1,1,1]
    centres = np.concatenate((centres,centres*mirror))
    surface = np.concatenate((facet,facet*mirror))*.5
    ao = []
    for batch in np.array_split(used,max(1,len(used)//36)):
        d = centres[None,:,:]-p[batch,None,:]
        r2 = np.sum(d*d,axis=-1)
        a = np.maximum(0,(d*n[batch,None,:]).sum(2))
        b = np.maximum(0,(-d*surface[None,:,:]).sum(2))
        ao.extend(np.sum(a*b/(.6+r2)**2*np.clip(1-r2/1480,0,1),axis=1)/np.pi)
    shading = 1-.47*np.array(ao)
    return normal, np.clip(shading+.079*blend,.64,1)


def forehead_z(face, x, y):
    a,b,c = face.transpose(1,0,2)
    ab,ac = b-a,c-a
    dx,dy = x-a[:,0],y-a[:,1]
    det = ab[:,0]*ac[:,1]-ab[:,1]*ac[:,0]
    det[abs(det)<1e-12] = 1e-12
    s,t = (dx*ac[:,1]-dy*ac[:,0])/det,(dy*ab[:,0]-dx*ab[:,1])/det
    z = a[:,2]+s*ab[:,2]+t*ac[:,2]
    return np.max(z[(s>=0)&(t>=0)&(s+t<=1)])


def assemble(p, look, tris, full, colours, far, template):
    # In-memory record: position, normal, three pigment channels and part.
    used, indices = np.unique(tris.flatten(),return_inverse=True)
    normal, shade = ambient(p,tris,full,used)
    pigment = colours[used].copy()
    pigment[:,1] *= shade
    # The game applies a height curve *before* the vertex shader runs.
    # Preserve the original y for expressions, blush and facial hair.
    pigment[:,2] = p[used,1]*.001
    outfit = np.column_stack((p[used],normal,pigment,np.zeros(len(used))))
    vertices = [row for row in outfit]
    faces = indices.reshape(-1,3).tolist()
    ids = {index:i for i,index in enumerate(used)}

    def add(pos, n, colour, part=0):
        vertices.append(np.array([*pos,*n,*colour,part]))
        return len(vertices)-1

    opening = [i for i in MOUTH if i in ids]
    a,b = 0,len(opening)-1
    while b>a+1:
        if abs(template[opening[a+1],0]) < abs(template[opening[b-1],0]):
            faces.append([ids[opening[a]],ids[opening[a+1]],ids[opening[b]]])
            a += 1
        else:
            faces.append([ids[opening[a]],ids[opening[b-1]],ids[opening[b]]])
            b -= 1
    nose = [i for i in NOSTRIL if i in ids]
    deep = add(p[nose].mean(0)+[0,2,-1.3],[0,-1,0],[0,.25,p[nose,1].mean()*.001+.002])
    for i,j in edges(nose):
        faces.append([deep,ids[j],ids[i]])

    # The visible cornea occupies only the lid opening. Its rim coincides
    # with every surviving lid sample, even on the small street LOD.
    rim = [i for i in LID if i in ids]
    centre = p[1]*.49+p[44]*.51
    centre[2] += 1.6
    def cornea(at):
        delta = at-centre
        n = unit(np.array([delta[0]*.065-.13,delta[1]*.062,1.]))
        return add(at,n,[(delta[0]-.41)/6.23,(delta[1]-.03)/6.23,at[1]*.001],1)
    pole = cornea(centre)
    inner = None
    for r in ([1] if far else [.62,1]):
        row = []
        for i in rim:
            at = centre*(1-r)+p[i]*r
            at[2] += (1-r)*r*(1.3+.032*(p[i,0]-centre[0])**2)
            row.append(cornea(at))
        for j in range(len(row)):
            k = (j+1)%len(row)
            if inner is None:
                faces.append([pole,row[j],row[k]])
            else:
                faces.extend([[inner[j],row[j],row[k]],[inner[j],row[k],inner[k]]])
        inner = row

    # Tapered brows sweep around the actual brow ridge. Sample the reduced
    # face so they follow the forehead even on a strongly foreshortened LOD.
    female = look%2
    steps = 3 if far else 7
    last = None
    for j in range(steps+1):
        t = j/steps
        width = (.43+(2.14 if female else 3.26)*(1-.48*t)*np.sin(np.pi*t**.72)**.52)
        x = -12.8-t*39
        y = 1565.8+female*2.8+np.sin(t**1.22*3.17)*(3.3+look//2*.69+female)-3.05*t+.83*(1-look//2)
        row = []
        for s in ([-1,1] if far else [-1,0,1]):
            yy = y+s*width
            zz = forehead_z(p[tris],x,yy)+.54+(1-abs(s))*.85
            row.append(add([x,yy,zz],unit(np.array([x/75,.45*s,1.])),[t,s,0],2))
        if last is not None:
            for k in range(len(row)-1):
                faces.extend([[last[k],last[k+1],row[k]],[row[k],last[k+1],row[k+1]]])
        last = row

    # Reflect the half-mesh. Midline skin vertices are shared.
    reverse = []
    for i,item in enumerate(vertices[:]):
        if item[0]==0:
            reverse.append(i)
        else:
            other = item.copy()
            other[0] *= -1
            other[3] *= -1
            if item[9]==1:
                other[6] *= -1
            reverse.append(len(vertices))
            vertices.append(other)
    faces += [[reverse[c],reverse[b],reverse[a]] for a,b,c in faces]
    return np.array(vertices),np.array(faces)


def write(directory, dest, portrait_dest):
    points,quads = read_base(directory)
    fits = identities(directory,points)
    if np.any(fits[:,points[:,0]==0,0] != 0):
        raise ValueError("An eye or jaw correction split the centre seam")
    full = triangulate(fits.mean(0),skin(points,quads))
    tint = pigments(len(points))
    def layer(body, triangles, far, name):
        reference = None
        for i,p in enumerate(fits[:2 if far else 6]):
            vertices,indices = assemble(p,i,triangles,full,tint,far,fits.mean(0))
            if i==0:
                reference = indices
                print(name,len(vertices),'vertices',len(indices),'triangles')
                body.extend(struct.pack('<2H',len(vertices),len(indices)))
                body.extend(indices.astype('<u2').tobytes())
            elif not np.array_equal(indices,reference):
                raise ValueError('Inconsistent topology')
            vertices[:,1] -= 1550
            packed = np.rint(vertices*np.array([128]*3+[8192]*6+[1])).astype('<i2')
            restored = packed[:,:3].astype(float)/128
            if np.min(np.linalg.norm(tri_normal(restored[indices]),axis=1))<.0004:
                raise ValueError('Collapsed face')
            body.extend(packed.tobytes())

    def save(file, data):
        file.write_bytes(data)
        print(file.name, len(data), 'bytes', sha256(data).hexdigest())

    body = bytearray(b'RHD1')
    for far in (False, True):
        layer(body, simplify(fits,full,tint,far), far, 'street' if far else 'detail')
    save(dest, body)
    # The uncollapsed face is a separate, lazily loaded resource. An
    # ordinary street or field encounter never loads the studio data.
    portrait = bytearray(b'RHP1')
    layer(portrait, full, False, 'portrait')
    save(portrait_dest, portrait)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('data',type=Path)
    parser.add_argument('--output',type=Path,default=Path(__file__).resolve().parents[2] /
                        'Assets/ORBIS/Resources/ORBIS/CivilizationDemo/Han/ResidentHeads.bytes')
    parser.add_argument('--portraits',type=Path,
                        help='Defaults to ResidentPortraits.bytes next to the crowd data')
    args = parser.parse_args()
    portrait_file = args.portraits or args.output.with_name('ResidentPortraits.bytes')
    if args.output.resolve() == portrait_file.resolve():
        parser.error('Crowd and portrait output names must differ')
    write(args.data,args.output,portrait_file)
