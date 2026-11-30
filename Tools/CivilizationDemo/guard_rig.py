"""Additional GPU pose handles for the seated civilian, walking mount and rolling cart."""
import math
import numpy as np

from bake_resident_wardrobe import normals


RIDER = 245
GROUND, WHEEL, HORSE, LEGS, NECK, HORSE_HEAD, TAIL = 283, 284, 285, 286, 298, 299, 300
CONTROL_COUNT = 301
AXLE = np.array([0, .385, .78])
IDENTITY = np.eye(4)


def mounted_handles(handles):
    return np.where(handles < 35, RIDER + handles, 280 + handles - 242)


def translate(offset):
    m = IDENTITY.copy()
    m[:3,3] = offset
    return m


def turn_x(angle, pivot):
    c,s = math.cos(angle),math.sin(angle)
    r = IDENTITY.copy()
    r[:3,:3] = [[1,0,0],[0,c,-s],[0,s,c]]
    return translate(pivot) @ r @ translate(-np.array(pivot))


def aim(a, b, c, d):
    """Map a rest segment to a posed segment. Scale only *along* the bone."""
    a,b,c,d = np.array([a,b,c,d])
    u,v = normals(b-a),normals(d-c)
    w = np.cross(u,v)
    cross = np.array([[0,-w[2],w[1]],[w[2],0,-w[0]],[-w[1],w[0],0]])
    rotation = np.eye(3) + cross + cross@cross/(1+max(-.9999,np.dot(u,v)))
    scale = np.linalg.norm(d-c)/np.linalg.norm(b-a)
    m=IDENTITY.copy()
    m[:3,:3]=rotation@(np.eye(3)+(scale-1)*np.outer(u,u))
    m[:3,3]=c-m[:3,:3]@a
    return m


def leg_joints(leg):
    side = -1 if leg % 2 == 0 else 1
    front = leg < 2
    layout = [(1.15,.355),(.66,.330),(.203,.325),(.08,.394)] if front else [
        (1.12,-.422),(.775,-.242),(.427,-.532),(.082,-.416)]
    return np.array([[side*(.185 if front else .198),y,z] for y,z in layout])


def build_atlas(source):
    poses = []
    for frame in range(len(source)):
        walking = 48 <= frame < 68
        cycle = ((frame-48)/20 if walking else frame/48 if frame<48 else (frame-68)/30) * math.tau
        step = math.sin(cycle)
        body_y = (.023 * math.cos(2*cycle) if walking else .007 * step)
        body_z = (.012*step if walking else 0)
        horse = translate([0,body_y,body_z])
        rider = translate([-.013,.560 + body_y, -.113+body_z])
        samples = {h: IDENTITY for h in range(RIDER,CONTROL_COUNT)}
        samples[GROUND]=IDENTITY
        samples[WHEEL]=turn_x(cycle if walking else 0,AXLE)
        samples[HORSE]=horse
        samples[NECK]=horse @ turn_x((.032 if walking else .018)*step,[0,1.34,.32])
        samples[HORSE_HEAD]=samples[NECK] @ turn_x(.023*math.sin(cycle+.45),[0,1.685,.65])
        samples[TAIL]=horse @ turn_x((.13 if walking else .072)*math.sin(cycle+.9),[0,1.23,-.70])
        for leg in range(4):
            rest=leg_joints(leg)
            target=rest.copy()
            phase=cycle+leg*math.pi*.94 + (math.pi if leg>=2 else 0)
            wave=math.sin(phase)
            lift=max(0, math.cos(phase))
            target[:,1] += body_y*np.array([1,.40,.10,0])
            target[:,2] += body_z*np.array([1,.55,.18,0])
            if walking:
                target[:,2] += .255*wave*np.array([0,.40,.84,1])
                target[:,1] += .132*lift**1.5*np.array([0,.71,1.0,1])
                target[1,2] += (.052 if leg <2 else -.052)*lift
            for j in range(3):
                samples[LEGS+leg*3+j]=aim(rest[j],rest[j+1],target[j],target[j+1])

        # The rider uses the same head volumes, limb geometry and idle breathing
        # as the townsperson. Each thigh and shin now rests on a side of the saddle.
        idle=int((cycle/math.tau%1)*48)%48
        for h in [18,19,20,21,22,33,34,242,243,244]:
            local=IDENTITY.copy()
            local[:3]=source[idle,h]
            samples[int(mounted_handles(h))]=rider @ (IDENTITY+(local-IDENTITY)*.48)
        for side in [-1,1]:
            left=side<0
            leg=0 if left else 9
            arm=23 if left else 28
            hip=[-.074 if left else .108,.914,.002]
            knee=[-.133 if left else .141,.488 if left else .465,.167 if left else .147]
            ankle=[-.122 if left else .106,.084,.055 if left else .001]
            hip2=np.array([side*.104,1.492,-.118])+[0,body_y,body_z]
            knee2=np.array([side*.334,1.175,.112])+[0,body_y,body_z]
            ankle2=np.array([side*.335,.834,-.060])+[0,body_y,body_z]
            for h in range(9):
                if h<4:
                    joint=aim(hip,knee,hip2,knee2)
                elif h<7:
                    joint=aim(knee,ankle,knee2,ankle2)
                else:
                    joint=translate(ankle2-np.array(ankle))
                samples[RIDER+leg+h]=joint
            shoulder=[-.146 if left else .203,1.382,-.014]
            elbow=[-.18 if left else .237,1.088,-.012]
            palm=[-.212 if left else .272,.771,.014]
            shoulder2=(rider@[*shoulder,1])[:3]
            elbow2=np.array([side*.236,1.698,-.091])+[0,body_y,body_z]
            palm2=np.array([side*.156,1.598,.172])+[0,body_y,body_z]
            for h in range(5):
                samples[RIDER+arm+h]=(aim(shoulder,elbow,shoulder2,elbow2) if h<2 else
                                        aim(elbow,palm,elbow2,palm2))
        poses.append([samples[h][:3] for h in range(RIDER,CONTROL_COUNT)])
    return np.array(poses,dtype="<f4")
