"""Run the real parchment territory vote and derivatives on the D3D11 software rasterizer.

Flat relief and integer ID fixtures replace external map textures. The political shader code,
including its warp, both 4x4 votes and per-quad screen derivatives, runs as a pixel shader.
An optional output pathname saves the resulting province and city strokes side by side.
"""
import ctypes as c
from pathlib import Path
import sys

import numpy as np
from PIL import Image
from verify_wildlife_art import VOID, UINT, HRESULT, MappedResource, blob_data, check, method, release


ROOT = Path(__file__).resolve().parents[2]
WIDTH, HEIGHT = 416, 192


class Texture(c.Structure):
    _fields_ = [(k, UINT) for k in ('width', 'height', 'mips', 'layers', 'format',
                                    'samples', 'quality', 'usage', 'bind', 'cpu', 'misc')]


def rasterize(source):
    verts = b"""float4 vert(uint id : SV_VertexID) : SV_POSITION {
        float2 uv=float2((id<<1)&2,id&2); return float4(uv*float2(2,-2)+float2(-1,1),0,1); }"""
    compile_shader = c.WinDLL("d3dcompiler_47.dll").D3DCompile
    compile_shader.argtypes = [VOID,c.c_size_t,c.c_char_p,VOID,VOID,c.c_char_p,c.c_char_p,UINT,UINT,
                               c.POINTER(VOID),c.POINTER(VOID)]
    create = c.WinDLL("d3d11.dll").D3D11CreateDevice
    create.argtypes = [VOID,UINT,VOID,UINT,VOID,UINT,UINT,c.POINTER(VOID),c.POINTER(UINT),c.POINTER(VOID)]
    device, ctx, vs, ps, target, view, staging = (VOID() for _ in range(7))
    level = UINT()
    try:
        check(create(None, 5, None, 0, None, 0, 7, c.byref(device),c.byref(level),c.byref(ctx)), "WARP device")
        for data, entry, profile, slot, shader in (
                (verts,b"vert",b"vs_5_0",12,vs),(source.encode(),b"frag",b"ps_5_0",15,ps)):
            code, errors = VOID(), VOID()
            try:
                status = compile_shader(data,len(data),b"ParchmentBorders",None,None,entry,profile,0x1000,0,
                                        c.byref(code),c.byref(errors))
                if status < 0:
                    raise RuntimeError(blob_data(errors).decode(errors="replace"))
                binary = blob_data(code)
                check(method(device,slot,HRESULT,VOID,c.c_size_t,VOID,c.POINTER(VOID))(
                    device,binary,len(binary),None,c.byref(shader)), "shader")
            finally:
                release(code)
                release(errors)
        desc = Texture(WIDTH, HEIGHT, 1, 1, 2, 1, 0, 0, 32, 0, 0)  # RGBA32F RTV
        texture = method(device,5,HRESULT,c.POINTER(Texture),VOID,c.POINTER(VOID))
        check(texture(device,c.byref(desc),None,c.byref(target)), "colour")
        desc.usage, desc.bind, desc.cpu = 3, 0, 0x20000
        check(texture(device,c.byref(desc),None,c.byref(staging)), "readback")
        check(method(device,9,HRESULT,VOID,VOID,c.POINTER(VOID))(device,target,None,c.byref(view)), "RTV")
        method(ctx,33,None,UINT,c.POINTER(VOID),VOID)(ctx,1,c.byref(view),None)
        viewport = (c.c_float * 6)(0,0,WIDTH,HEIGHT,0,1)
        method(ctx,44,None,UINT,VOID)(ctx,1,viewport)
        method(ctx,24,None,UINT)(ctx,4)  # triangle list
        method(ctx,11,None,VOID,VOID,UINT)(ctx,vs,None,0)
        method(ctx,9,None,VOID,VOID,UINT)(ctx,ps,None,0)
        method(ctx,13,None,UINT,UINT)(ctx,3,0)
        method(ctx,47,None,VOID,VOID)(ctx,staging,target)
        mapped = MappedResource()
        check(method(ctx,14,HRESULT,VOID,UINT,UINT,UINT,c.POINTER(MappedResource))(
            ctx,staging,0,1,0,c.byref(mapped)), "read pixels")
        try:
            data = c.string_at(mapped.data, mapped.row_pitch * HEIGHT)
            return np.frombuffer(data,dtype='<f4').reshape(HEIGHT,-1)[:,:WIDTH*4].reshape(HEIGHT,WIDTH,4)
        finally:
            method(ctx,15,None,VOID,UINT)(ctx,staging,0)
    finally:
        for resource in (staging,view,target,ps,vs,ctx,device):
            release(resource)


def fixture():
    text = (ROOT/"Assets/ORBIS/Resources/ORBIS/FlatWorld/FlatTerritory.cginc").read_text(encoding="utf-8-sig")
    vote = text[text.index("struct FlatTerritory"):text.index("// Paints the territory")]
    vote = vote.replace("cities.Load(", "FixtureCity(")
    return """
static const float4 _MapSize=float4(32,16,1./32,1./16);
static const float _Ck3Atlas=1;
#define FlatField(cell) (float4(0,0,0,0))
#define FlatVisualSample(uv) (float4(0,0,0,0))
int Area(int2 t) {
    int x=t.x+(t.y>=5 ? 1:0)+(t.y>=9 ? 1:0);
    return x<6 ? 1 : x<10 ? 2 : x<17 ? 3 : 4;
}
int Region(int a) { return a==1 ? 913 : a==2 ? 127122 : a==3 ? 7 : 4720008; }
float4 FixtureOwner(float4 uv) {
    int id=Region(Area((int2)(uv.xy*_MapSize.xy)));
    return float4(1,1,1,(1+(id-1)%255)/255.);
}
float4 FixtureCity(int3 t) {
    int a=Area(t.xy),hi=(Region(a)-1)/255;
    int sub=a==1 ? 52411 : a==2 ? 4 : a==3 ? 177 : 90;
    return float4(sub%256,sub/256,hi/256,hi%256)/255.;
}
#define tex2Dlod(tex,uv) FixtureOwner(uv)
""" + vote + """
sampler2D owners;
Texture2D cities;
float4 frag(float4 position : SV_POSITION) : SV_TARGET {
    float2 cell=position.xy/16.+float2(.37,1.21);
    FlatTerritory t=FlatTerritoryAt(owners,cities,cell);
    return float4(t.regionId,t.edge,t.city,1);
}
"""


def main():
    data = rasterize(fixture())
    assert np.isfinite(data).all() and np.all(data[:,:,3]==1), "invalid readback"
    ids = data[:,:,0]
    assert len(np.unique(ids)) == 4, "missing fixture region"
    # City and realm IDs have different ordering, over identical sets of cells. Both
    # projected boundaries must therefore follow the same observed winner transitions.
    near = np.zeros_like(ids,dtype=bool)
    for y in range(-3,4):
        for x in range(-3,4):
            near |= ids != np.roll(ids,(y,x),axis=(0,1))
    interior = np.ones_like(near)
    interior[:4] = interior[-4:] = False
    interior[:,:4] = interior[:,-4:] = False
    errors = []
    for channel, name in ((1,"realm"),(2,"city")):
        distance = data[:,:,channel]
        phantom = int(((distance<1.5)&~near&interior).sum())
        missing = 0
        for axis in (0,1):
            real = (ids != np.roll(ids,1,axis=axis)) & interior
            missing += int((real & (np.minimum(distance,np.roll(distance,1,axis=axis))>1.05)).sum())
        print(f"{name}: false interior stroke pixels={phantom}, gaps at real crossings={missing}")
        if phantom or missing: errors.append(name)
    if len(sys.argv)>1:
        panels = [np.uint8(255*np.clip(data[:,:,i]/2.0,0,1)) for i in (1,2)]
        Image.fromarray(np.concatenate(panels,axis=1)).save(sys.argv[1])
    if errors:
        raise AssertionError("Incorrect border strokes: "+", ".join(errors))
    print("PASS production territory vote and derivatives on D3D11 WARP")


if __name__ == "__main__":
    main()
