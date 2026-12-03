"""Exercise ORBIS's live land-survey blend, land lighting and printed hillshade on D3D11 WARP."""
import argparse
from pathlib import Path
import re
import struct
import subprocess
import zlib

import numpy as np
from verify_parchment_border_pixels import rasterize


ROOT = Path(__file__).resolve().parents[2] / "Assets/ORBIS/Resources/ORBIS"
MAP = ROOT / "FlatWorld"


def function(source, name):
    match = re.search(r"^float[234]? " + name + r"\(", source, re.MULTILINE)
    start = source.index("{", match.start())
    count = 1
    for end in range(start + 1, len(source)):
        count += (source[end] == "{") - (source[end] == "}")
        if count == 0:
            return source[match.start():end + 1] + "\n"
    raise ValueError(name)


def real_mountain_samples():
    data = (MAP / "EarthLandOverview.bytes").read_bytes()
    tag, w, h = struct.unpack_from("<4sII", data)
    assert (tag, w, h) == (b"OLO1", 3600, 1800)
    earth = np.frombuffer(zlib.decompress(data[12:], -15), "<u2").reshape(h, w).astype(float) - 32768
    data = (ROOT / "WorldAtlas/Default.bytes").read_bytes()
    tag, w, h, _ = struct.unpack_from("<4sIII", data)
    assert tag == b"OAT1"
    generated = np.frombuffer(data, "<i2", offset=16).reshape(h, w).astype(float)
    groups = []
    for bed, window in ((earth, (5, 16, 44, 48)), (generated, (-180, 180, -57, 57))):
        h, w = bed.shape
        lat = (np.arange(h) + .5) * 180 / h - 90
        lon = (np.arange(w) + .5) * 360 / w - 180
        eligible = ((lon > window[0]) & (lon < window[1]))[None, :] & (
            (lat > window[2]) & (lat < window[3]))[:, None] & (bed > 1200)
        y, x = np.nonzero(eligible)
        take = np.linspace(0, len(x) - 1, 48).astype(int)
        y, x = y[take], x[take]
        east = (bed[y, (x+1) % w] - bed[y, (x-1) % w]) * w / (2*40030.2*np.cos(np.deg2rad(lat[y])))
        north = (bed[y+1, x] - bed[y-1, x]) * h / 40030.2
        groups.extend(zip(east, north))
    return groups


def fixture(revision=None):
    def source(name):
        path = MAP / name
        if revision is None:
            return path.read_text("utf-8-sig")
        location = path.relative_to(ROOT.parents[3]).as_posix()
        return subprocess.check_output(["git", "show", f"{revision}:{location}"], cwd=MAP).decode("utf-8-sig")

    field = source("FlatSurfaceField.cginc")
    earth = source("FlatEarthRelief.cginc")
    paper = source("FlatParchmentSurface.cginc")
    blend = function(earth, "FlatEarthLandRelief")
    # Reading an older checkout gives a measurable baseline with that checkout's actual shader.
    fixed = bool(re.search(r"\bout float2", blend))
    helpers = function(earth, "FlatGridRiseScale") + function(field, "FlatLandformNormal") if fixed else ""
    get_rise = ("FlatEarthLandRelief(uv,1-water,height,gradient,rise);" if fixed else
                "FlatEarthLandRelief(uv,1-water,height,gradient);rise=gradient;")
    values = ",".join("float2(%.8f,%.8f)" % xy for xy in real_mountain_samples())
    return """
static float4 _MapSize;
static float2 grade,gridRise;
static float survey;
static const float _FieldReady=1,_Relief=1,_EarthPolarReady=1;
static const float4 _EarthLandOverview_TexelSize=float4(0,0,3600,0),_EarthLandPages_TexelSize=0;
#define FlatColor(x) (x)
#define FlatPresentationSample(tex,uv,lod) float4(survey,0,0,0)
float FlatDetailNoise(float3 p){return .5;}
float3 FlatEarthOverviewLand(float2 uv,float lod){return float3(1500,grade.x*cos((uv.y-.5)*3.14159265),grade.y);}
float3 FlatEarthNativeLand(float2 uv,inout float fine){return FlatEarthOverviewLand(uv,0);}
void FlatGroundSamples(float2 uv,float stepSize,out float4 w,out float4 e,out float4 s,out float4 n){
    w=1500-stepSize*gridRise.x;e=1500+stepSize*gridRise.x;
    s=1500-stepSize*gridRise.y;n=1500+stepSize*gridRise.y;
}
""" + helpers + function(earth, "FlatEarthGroundFootprint") + blend + function(field, "FlatRadial") + \
        function(field, "FlatTerrainRelief") + paper + "\nstatic const float2 samples[96]={" + values + """};
float4 frag(float4 p:SV_POSITION):SV_TARGET {
    uint col=(uint)p.x/26, row=(uint)p.y/12, dataset=col/5;
    float width=256*(1u<<(col%5));
    _MapSize=float4(width,width/2,1/width,2/width);
    bool real=row>=7;
    float latitude=(dataset==1 ? 54 : dataset==2 ? 31 : 82)*(col%2==0 ? 1 : -1);
    float km=row<2 || row==4 || row>=7 ? 22 : .24;
    float2 uv=float2(.5+(frac(p.x/26)*26-13)*km/(40030.2*cos(radians(latitude))),
                     latitude/180+.5+(frac(p.y/12)*12-6)*km/20015.1);
    grade=real ? samples[(dataset==2 ? 0 : 48)+min((uint)(p.y-84)/2,47u)] :
                 float2(row==4 || row==5 ? 0 : (row%2==0 ? 5 : -5),0);
    survey=dataset>0 ? 1 : 0;
    gridRise=grade*(40030.2/width);
    float2 gradient=gridRise,rise=0;
    float height=1500,water=row==6 ? 1 : 0;
""" + get_rise + """
    float coverage, light, hill;
    float3 key=normalize(float3(-.50,.58,.64));
    float3 colr=FlatParchmentSheet(.6,1,uv*_MapSize.xy,1,.6,height,rise,water,30,10,0,0,0,coverage,light,hill);
    float weight=dataset==2 ? 1 : dataset==1 ? .5 : 0;
    float natural=FlatTerrainRelief(uv*_MapSize.xy,1500,rise,float4(key,1),float3(0,0,1),0,weight""" + (
        ",40030.2*FlatEarthGroundFootprint(uv)" if fixed else "") + """).r;
    return float4(hill,natural,colr.r,height);
}
"""


def measure(image):
    assert np.isfinite(image).all() and np.all(image[:, :, 3] == 1500)
    shades = image[np.arange(7)*12+6][:, np.arange(15)*26+13]
    print("5 m/km distant east/west, printed and sunlit", (shades[0]-shades[1])[[0,5,10],:2].round(4))
    print("5 m/km close east/west, printed and sunlit", (shades[2]-shades[3])[[0,5,10],:2].round(4))
    ranges = [float(np.ptp(np.percentile(image[84:180:2,i*26+13,0], [10,90]))) for i in (11,1)]
    print("Alps / generated uplands, far printed 10-90 percentile range", *np.round(ranges,4))
    return shades, ranges


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--compare", metavar="GIT_REV", help="also render the previous shader revision as a baseline")
    args = parser.parse_args()
    if args.compare:
        print("Baseline", args.compare)
        measure(rasterize(fixture(args.compare)))
        print("Working source")
    shades, ranges = measure(rasterize(fixture()))
    # Convexity and valley sky occlusion are separate physical-height cues. Compare
    # opposite-face *contrast* to isolate the normal on the natural path.
    for positive, negative in ((0,1), (2,3)):
        contrast = shades[positive,:,0] - shades[negative,:,0]
        assert np.ptp(contrast) < .003, "the same printed slope changes with grid width, latitude or survey blend"
        daylight = shades[positive,:,1] - shades[negative,:,1]
        assert np.ptp(daylight) < .003, "daylit slope contrast depends on survey or world resolution"
    assert min(shades[0,:,0] - shades[1,:,0]) > .12, "broad slopes disappear at globe distance"
    assert min(shades[2,:,1] - shades[3,:,1]) > .09, "opposite faces cannot be read close up"
    assert np.max(abs(shades[4:6,:,0]-1)) < .0001, "a level plateau gained directional ink"
    assert np.ptp(shades[6,:,2]) < .0001, "underwater topography changed the printed lake colour"
    assert all(.26 < width <= .47 for width in ranges), "shipped mountain faces lost readable, bounded contrast"
    print("PASS metric hillshade on grid, partial survey and surveyed land at five resolutions.")


if __name__ == "__main__":
    main()
