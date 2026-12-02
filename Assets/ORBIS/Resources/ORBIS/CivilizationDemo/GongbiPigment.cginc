#ifndef ORBIS_GONGBI_PIGMENT
#define ORBIS_GONGBI_PIGMENT
// 工笔设色 (EmpireCraft GongbiGrade): authored model colours (people, buildings, roofs) pulled onto the mineral
// pigments the world is painted in, so pure primaries read as 朱砂, 石青, 石绿, 赭石, 藤黄. Gamma-space colour in and
// out; strength from the 工笔设色 setting (0 when off).
float _GongbiModels;
half3 GongbiPigment(half3 c)
{
    [branch] if (_GongbiModels <= 0) return c;
    const half3 pig[6] = { half3(.42h,.60h,.50h), half3(.30h,.46h,.58h), half3(.64h,.46h,.30h), half3(.72h,.28h,.20h), half3(.82h,.68h,.38h), half3(.86h,.81h,.70h) };
    half L = dot(c, half3(.2126h, .7152h, .0722h));
    half3 chroma = c - L, target = 0; half total = 0;
    [unroll] for (int k = 0; k < 6; k++)
    {
        half3 pc = pig[k] - dot(pig[k], half3(.2126h, .7152h, .0722h));
        half w = exp(-dot(chroma - pc, chroma - pc) / .06h);
        target += w * (L + pc); total += w;
    }
    // Pull towards pigments only; the screen grade does the one desaturation, so team colours and banners stay legible.
    half3 g = total > 1e-3h ? lerp(c, target / total, saturate(total) * .7h) : c;
    return lerp(c, g, _GongbiModels);
}

// 人物描边 (工笔 铁线描): 1 when the 工笔设色 grade and its ink lines are on. Character ink shells then draw in
// ink rather than a darker garment tone, and stay a hairline at a distance instead of vanishing.
float _GongbiInkLine;
static const half3 GongbiInkColour = half3(.17h, .13h, .11h);
#endif
