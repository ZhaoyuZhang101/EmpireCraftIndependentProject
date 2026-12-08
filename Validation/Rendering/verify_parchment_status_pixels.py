"""Render the production status strokes with a small deterministic table of live-region IDs."""
from pathlib import Path

import numpy as np
from verify_parchment_border_pixels import rasterize


ROOT = Path(__file__).resolve().parents[2]
BASE = np.array((.84, .80, .73))


def main():
    actual = (ROOT / "Assets/ORBIS/Resources/ORBIS/FlatWorld/FlatParchmentStatus.cginc").read_text(encoding="utf-8-sig")
    # The native surface compiler checks the actual R8 texture binding. The WARP fixture
    # supplies exact texel values at specific 2-D addresses, including IDs above 255.
    actual = actual.replace("Texture2D _ParchmentStates;", "").replace("_ParchmentStates.Load(", "FixtureLoad(")
    actual = actual.replace("float _ParchmentStateWidth;", "static float _ParchmentStateWidth;")
    source = """
#define FlatColor(x) (x)
float4 FixtureLoad(int3 p) {
    int bits = all(p.xy==int2(1,0)) ? 4 : all(p.xy==int2(2,0)) ? 2 : all(p.xy==int2(3,0)) ? 1 :
               all(p.xy==int2(1,16)) ? 28 : all(p.xy==int2(15,31)) ? 16 : 0;
    return float4(bits/255.,0,0,1);
}
""" + actual + """
float4 frag(float4 position : SV_POSITION) : SV_TARGET {
    uint col=(uint)position.x/46;
    uint ids[9]={0,11,1,2,3,257,511,257,257};
    _ParchmentStateWidth=col==8 ? 0 : 16;
    float owned=col==7 ? 0 : 1;
    return float4(FlatParchmentStatus(float3(.84,.80,.73),ids[min(col,8)],(position.y-.5)/8.,owned,1),1);
}
"""
    pixels = rasterize(source)
    lines = [pixels[:, col * 46 + 20, :3] for col in range(9)]
    for col in (0, 1, 7, 8):
        assert np.allclose(lines[col], BASE), "unowned, neutral, water or disabled selection gained ink"
    for col in range(9):
        assert np.allclose(lines[col][64:], BASE), "a border stroke reached the interior"
    red = lines[2][14]
    blue = lines[4][14]
    assert red[0] > red[1] + .35 and blue[2] > blue[0] + .25, "war and liege have no distinct stroke"
    teal = lines[3]
    assert teal[6, 1] > teal[6, 0] + .22 and teal[23, 1] > teal[23, 0] + .22 and np.allclose(teal[15], BASE, atol=.01), "the ally's two antialiased strokes merged"
    assert np.allclose(lines[5][14], red), "the disaster masked war"
    earth = lines[5][34]
    purple = lines[5][52]
    assert earth[0] > earth[1] > earth[2] and purple[2] > purple[1] + .25, "simultaneous drought and plague lost a line"
    assert np.allclose(lines[6][34], purple, atol=.012), "plague alone did not use the first hazard line"
    print("PASS D3D11 status ink: war, paired allies, fealty, stacked drought/plague, high IDs and four clear paths.")


if __name__ == "__main__":
    main()
