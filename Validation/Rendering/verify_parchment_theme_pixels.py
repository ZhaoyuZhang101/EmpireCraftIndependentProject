"""Exercise theme lookup, coast masking and hover in the actual D3D11 parchment wash."""
from pathlib import Path

import numpy as np
from verify_parchment_border_pixels import rasterize


def main():
    folder = Path(__file__).resolve().parents[2] / "Assets/ORBIS/Resources/ORBIS/FlatWorld"
    paint = (folder / "FlatParchmentThemes.cginc").read_text(encoding="utf-8-sig")
    # Supply exact texels for an atlas with city zero, city 257, an unheld tile and a
    # city without a religion. The Unity Play Mode probe checks the real bound textures.
    for texture, load in (("_ParchmentDistricts", "District"), ("_ParchmentThemeColors", "Palette")):
        paint = paint.replace("Texture2D " + texture + ";", "")
        paint = paint.replace(texture + ".Load(", load + "(")
    paint = paint.replace("float4 _ParchmentTheme;", "static float4 _ParchmentTheme;")
    source = """
static const float4 _MapSize = float4(4,2,.25,.5);
#define FlatColor(x) (x)
float3 FlatParchmentRealm(float3 p, float3 light, float4 relief, float paper, float brightness, float hill)
{ return p * brightness; }
float4 District(int3 p) {
    if(p.x==0 && p.y==1) return float4(1,1,0,0)/255.;
    if(p.x==0) return 0;
    if(p.x==1) return float4(1,1,0,0)/255.;
    if(p.x==2) return 1;
    return float4(2,0,0,0)/255.;
}
float4 Palette(int3 p) {
    if(all(p.xy==int2(0,0))) return float4(.8,.15,.12,1);
    if(all(p.xy==int2(1,16))) return float4(.12,.2,.8,2);
    return 0;
}
""" + paint + """
float4 frag(float4 pos:SV_POSITION):SV_TARGET {
    uint row=(uint)pos.y/24;
    _ParchmentTheme=float4(row==1 ? 1 : 2,16,258,0);
    float2 cell=float2((pos.x-.5)/52.-1.5,.5);
    if(row==6) cell=float2(pos.x<200 ? .92 : .68, pos.x<200 ? .92 : .68);
    float water=row==2 ? 1 : row==3 ? .5 : 0;
    float2 focus=float2(row==4 ? 2 : 0,row==5 ? 2 : 0);
    return float4(FlatParchmentThemeWash(.6,cell,water,1,1,1,1,1,focus),1);
}
"""
    image = rasterize(source)[:, :, :3]
    land = image[8]
    red, blue = land[104], land[156]
    assert red[0] - red[2] > .5 and blue[2] - blue[0] > .5, "city IDs 0 and 257 must resolve distinct colors"
    assert np.allclose(land[:208], land[208:]), "district ink must wrap at the longitude seam"
    assert np.allclose(land[[0, 52]], .6), "unheld and unsurveyed land must retain the printed base"
    assert np.allclose(image[[32, 56]], .6), "terrain mode and open water must retain the printed base"
    assert np.allclose(image[80], (land + .6) / 2), "surveyed coast coverage must blend continuously"
    assert np.allclose(image[104], image[128]) and not np.allclose(image[104, 156], blue), "hover and selection must pick the same city color"
    assert np.allclose(image[104, 104], red), "highlight must stay within the selected category"
    assert np.allclose(image[152,80], blue) and np.allclose(image[152,240], red), "a rounded three-to-one corner must follow the dominant region and preserve its minority tile"
    print("PASS D3D11 parchment themes: city 0, high ID, missing data, terrain, seam, coast, water, hover and selection.")


if __name__ == "__main__":
    main()
