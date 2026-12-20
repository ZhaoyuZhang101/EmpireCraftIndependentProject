#ifndef ORBIS_CITY_STREET_PAVING_INCLUDED
#define ORBIS_CITY_STREET_PAVING_INCLUDED

// All coordinates are metres in a fixed street or parcel frame. Input and output are sRGB.
float CityPavingHash(float2 p)
{
    float3 h = frac(float3(p.xyx) * float3(.1031, .1030, .0973));
    h += dot(h, h.yzx + 33.33);
    return frac((h.x + h.y) * h.z);
}

float CityPavingNoise(float2 p)
{
    float2 base = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(CityPavingHash(base), CityPavingHash(base + float2(1, 0)), f.x),
                lerp(CityPavingHash(base + float2(0, 1)), CityPavingHash(base + 1), f.x), f.y);
}

// Coverage of a stripe under a box filter. Thin paint and mortar lose energy gradually.
float CityPavingStripe(float d, float radius, float footprint)
{
    float halfPixel = .5 * footprint;
    return saturate((min(radius, d + halfPixel) - max(-radius, d - halfPixel)) / footprint);
}

float CityPavingBlocks(float2 uv, float2 pixel, float2 size, float joint, float uneven, float wear)
{
    float row = floor(uv.y / size.y);
    float stagger = CityPavingHash(float2(row, 19.4)) - .5;
    size.x *= 1 + uneven * .32 * stagger;
    float2 grid = uv / size;
    grid.x += frac(row * .5) + stagger * uneven;
    float tone = CityPavingHash(floor(grid)) - .5;

    // Slightly chipped corners, a dark joint and a worn bevel, with the bond fading
    // before there are fewer than two pixels per course.
    float2 edge = (.5 - abs(frac(grid) - .5)) * size;
    float d = min(min(edge.x, edge.y), edge.x + edge.y - .038 * uneven);
    float aa = max(pixel.x, pixel.y);
    float lod = 1 - smoothstep(.21, .62, max(pixel.x / size.x, pixel.y / size.y));
    float seam = CityPavingStripe(d, joint * (1 + .58 * wear), aa);
    float bevel = CityPavingStripe(d - joint - .016, .013, aa);
    return 1 + lod * (tone * (.077 + .104 * uneven) + bevel * .066 - seam * .235);
}

// The accessibility line follows the same 51% kerb offset as the sidewalk
// graph. At each actual zebra, change to a wide warning pad and turn out to
// the kerb. Close detail fades to the area-weighted tile pigment.
float3 CityTactile(float3 ground, float2 uv, float d, float4 marks, float footprint, float edgeAA)
{
    float width=marks.w*10;
    float across=d-.51*width;
    float2 ab=abs(marks.x+float2(uv.x,-uv.x)-marks.yz);
    float along=min(ab.x+(marks.y<.01?1000:0),ab.y+(marks.z<.01?1000:0));
    float stripe=CityPavingStripe(across,.158,edgeAA);
    float pad=CityPavingStripe(along,.615,footprint)*CityPavingStripe(d-.347*width,.255*width,edgeAA);
    float fork=CityPavingStripe(along,.208,footprint)*CityPavingStripe(across,.24,edgeAA);
    float shape=max(stripe,max(pad,fork))*(1-smoothstep(.20,.49,footprint));
    float2 pattern=(frac(float2(uv.x,d)*13.333)-.5)*.075;
    float ribs=CityPavingStripe(pattern.y,.015,edgeAA);
    float dots=CityPavingStripe(length(pattern),.021,footprint);
    float seam=CityPavingStripe((frac(uv.x/.3)-.5)*.3,.008,footprint);
    float relief=lerp(ribs,dots,max(fork,pad));
    relief=(relief-.42)*(1-smoothstep(.018,.065,footprint));
    float3 ochre=lerp(float3(.84,.67,.309),float3(.947,.755,.326),pad);
    return lerp(ground,ochre*(1+.23*relief-.23*seam),shape*.90);
}

float CityInletDistance(float2 uv,float drive)
{
    // Offset left and right inlets along the kerb in opposite directions.
    float2 q=abs(float2((frac(uv.x/18.5+sign(uv.y)*.13+.5)-.5)*18.5,abs(uv.y)-drive+.25));
    return max(q.x-.368,q.y-.17);
}

float3 CityIronwork(float3 ground,float2 uv,float drive,float clear,float px)
{
    float inlet=CityInletDistance(uv,drive);
    float2 centre=float2((frac(uv.x/32.5+.5)-.5)*32.5,uv.y-min(1.01,drive*.36));
    float cover=length(centre)-.333;
    float d=min(cover,inlet);
    float aa=1-smoothstep(.105,.34,px);
    float edge=CityPavingStripe(d+.027,.026,px);
    float slot=CityPavingStripe((frac(uv.x/.083+.5)-.5)*.083,.026,px);
    float2 ribs=abs(frac(float2(uv.x+uv.y,uv.x-uv.y)*10)-.5)*.10;
    float plate=CityPavingStripe(min(ribs.x,ribs.y),.012,px);
    float detail=(cover<inlet?(plate-.5)*.20:(slot-.6)*-.37)*(1-smoothstep(.031,.10,px));
    float3 tone=float3(.247,.248,.238)+edge*.124+detail;
    float solid=saturate(.5-d/px);
    return lerp(ground,tone,solid*aa*clear);
}

float CityCycleGlyph(float2 p,float px)
{
    // Wheels, frame, fork and handlebars. Suppress subpixel linework.
    float wheel=abs(length(float2(abs(p.x)-.441,p.y+.141))-.241);
    float frame=abs(abs(p.x+.112)*1.08+abs(p.y-.018)*2.3-.339)*.423;
    float fork=abs(p.x-.4+p.y*.23)+max(abs(p.y-.085)-.213,0);
    float bars=max(abs(p.x-.4)-.128,abs(p.y-.315));
    float sketch=min(min(abs(frame),wheel),min(fork,bars));
    return CityPavingStripe(sketch,.038,px)*(1-smoothstep(.088,.26,px));
}

half3 CityPavingAlbedo(float2 uv, float2 data, float4 marks, half3 srgb, float2 city)
{
    float2 pixel = max(fwidth(uv), .001);
    float edgeAA = max(fwidth(data.y), .002);
    float footprint = max(pixel.x, pixel.y);
    float surface = data.x;
    if (surface < .5) return srgb;

    // Road markings follow stationing. Aggregate has no preferred bearing:
    // sampling that texture in each short bend's local axes produces radial
    // wedges. Use the shared city plane for mineral grain on both sheets.
    float2 grain = (surface > 9.5 && surface < 13.5) ? city : uv;
    float2 grad = fwidth(grain);
    float grainPixel = max(grad.x, grad.y);
    float coarse = (CityPavingNoise(grain * .137) - .5) * (1 - smoothstep(2, 7, grainPixel));
    float fine = (CityPavingNoise(grain * .94) - .5) * (1 - smoothstep(.34, 1.18, grainPixel));
    float flecks = (CityPavingHash(floor(grain * 8.1)) - .5) * (1 - smoothstep(.038, .155, grainPixel));
    float wear = .65 * coarse + .35 * fine;
    float tone = 1 + .114 * coarse + .088 * fine + .075 * flecks;

    // An unlined alley gets a course of contrasting pavers where it
    // crosses a main sidewalk. Mark the actual surveyed span, including on
    // inherited stone lanes. No highway median or turn arrows on an alley.
    if (marks.w > 2.5)
    {
        float2 d=abs(data.y+float2(uv.x,-uv.x)-marks.yz);
        float along=min(d.x+(marks.y<.01?1000:0),d.y+(marks.z<.01?1000:0));
        float table=CityPavingStripe(along,1.23,pixel.x);
        float rim=CityPavingStripe(along-1.17,.073,pixel.x);
        float gutter=CityPavingStripe(along-1.31,.045,pixel.x);
        float3 base=srgb*tone;
        if(surface<7.5)
        {
            float joints=CityPavingBlocks(uv+float2(.049*wear,.041*fine),pixel,
                                          float2(.56,.35),.016,1,wear);
            base*=joints*(1-.17*CityPavingStripe(abs(uv.y)-marks.x+.129,.128,pixel.y));
        }
        float blocks=CityPavingBlocks(uv.yx,pixel.yx,float2(.48,.39),.012,.32,wear);
        float band=CityPavingStripe((frac(uv.y/.76+.5)-.5)*.76,.185,pixel.y);
        band=lerp(band,.49,smoothstep(.29,.63,pixel.y));
        float3 apron=lerp(float3(.63,.56,.46),float3(.89,.86,.79),band)*blocks*tone;
        base=lerp(base,apron,table);
        base=lerp(base,float3(.86,.79,.65),rim*.78);
        return saturate(base*(1-.25*gutter));
    }

    if (surface < 3.5) // packed soil, park, cultivated plots
    {
        tone += .105 * wear;
        if (surface > 2.5)
        {
            float furrow = (frac((uv.y + .08 * fine) / .82) - .5) * .82;
            tone -= .17 * CityPavingStripe(furrow, .113, pixel.y) * (1 - smoothstep(.22, .65, pixel.y));
        }
        return saturate(srgb * tone + half3(.033, .012, -.017) * coarse);
    }

    if (surface < 7.5) // setts, dressed flags, clay bricks and concrete slabs
    {
        float2 size = surface < 4.5 ? float2(.56, .35) : surface < 5.5 ? float2(.98, .61)
                    : surface < 6.5 ? float2(.46, .236) : float2(1.48, 1.19);
        float rough = surface < 4.5 ? 1.0 : surface < 5.5 ? .67 : surface < 6.5 ? .24 : .04;
        float joint = surface < 5.5 ? .016 : .009;
        uv += rough * float2(.049 * wear, .041 * fine);
        tone *= CityPavingBlocks(uv, pixel, size, joint, rough, wear);
        // Signed kerb distance, shared through mitres and curved end caps. On a walk,
        // the first course is a pale coping stone. On the road, a rain-darkened runnel.
        if (data.y > -3)
        {
            float channel = CityPavingStripe(data.y + .129, .128, edgeAA);
            float coping = CityPavingStripe(data.y - .157, .136, edgeAA);
            tone += .072 * coping - .172 * channel - .135 * CityPavingStripe(data.y - .30, .021, edgeAA);
        }
        float3 paving=srgb * tone + half3(.016, .003, -.015) * fine;
        [branch] if (surface>6.5 && marks.w>.05 && marks.w<.5 && footprint<.49)
            paving=CityTactile(paving,uv,data.y,marks,footprint,edgeAA);
        return saturate(paving);
    }

    if (surface < 8.5) // a continuous compacted-earth surface, including junctions
    {
        tone -= .132 * smoothstep(-.70 - edgeAA, .02 + edgeAA, data.y + .28 * wear);
        return saturate(srgb * (tone + .13 * wear));
    }
    if (surface < 9.5) // transverse timber bridge decking
    {
        tone *= CityPavingBlocks(uv.yx, pixel.yx, float2(3.85, .39), .015, .4, wear);
        return saturate(srgb * tone);
    }
    if (surface < 13.5) // macadam, residential asphalt, avenues and expressways
    {
        float3 base = srgb * (tone + .055 * flecks);
        if (surface < 10.5 || marks.w < .5) return saturate(base);
        float lateral = abs(uv.y);
        // A narrow resurfaced strip follows the surveyed light rail bed.
        // Ease each yellow stripe outside the 675 mm semicircular kerb.
        // W = 2.44 is distinct from bridge (.25) and pitch (.001-.1).
        if (marks.w > 2.40)
        {
            float inside = data.y - abs(uv.x);
            float offset = .154 + .675 * smoothstep(-1.28, .02, inside);
            float yellow = CityPavingStripe(lateral - offset, .072, pixel.y);
            return saturate(lerp(base, float3(.95,.77,.37), yellow*.90));
        }
        float2 along = data.y + float2(uv.x,-uv.x);
        // Positive distances are zebras. A short signal-controlled
        // approach can carry a stop bar alone (negative station, seam = -1).
        float2 zebraMask = step(.01,marks.yz);
        float2 crossing = lerp(marks.yz,-marks.yz,step(1.5,-marks.yz));
        float highway = step(12.5, surface);
        float2 has = step(.01, crossing);
        float2 margin = lerp((4.0 + 7.0*highway).xx, crossing + 2.6, has);
        // A through bend can have several very short chords. Only a real
        // junction interrupts the paint, including at the outer arc where
        // the road extends past the end plane of each centreline.
        float2 seam = step(.5,-crossing);
        margin *= 1-seam;
        float2 free = along-margin + 32*seam;
        float room = min(free.x,free.y);
        float usable = 2*data.y - margin.x - margin.y + 5*max(seam.x,seam.y);
        float clear = smoothstep(-pixel.x, pixel.x, room) * smoothstep(2.5,5.0,usable);
        float primary = step(1.5,marks.w);
        // Same cross-section as CityStreetTransit.OutsideLane. A full-width
        // avenue reserves its outer 1.55 m without moving either sidewalk.
        float cycle=marks.x>=8.5 && marks.x<10 && highway<.5 ? 1.55 : 0;
        float drive=marks.x-.18-cycle;
        float lanes = clamp(floor(drive/2.91),1,4);
        float laneWidth = drive/lanes;
        float centre = CityPavingStripe(lateral - .154*primary, .072, pixel.y) * step(2.65,marks.x);
        // StripePitch supplies the continuous station shift in W. Decks
        // (.25) and existing intercity curves keep their surveyed origin.
        float sub = frac(marks.w+.5)-.5;
        float station=uv.x+((sub>.001 && sub<.1)?sub*1024-32:0);
        float dash = CityPavingStripe((frac(station/6.4)-.5)*6.4, 1.55, pixel.x);
        dash *= 1 - smoothstep(1.45, 3.2, pixel.x);
        float lane = CityPavingStripe(lateral - laneWidth, .078, pixel.y) * step(2,lanes)
                   + CityPavingStripe(lateral - 2*laneWidth, .078, pixel.y) * step(3,lanes)
                   + CityPavingStripe(lateral - 3*laneWidth, .078, pixel.y) * step(4,lanes);
        float edge = CityPavingStripe(lateral - marks.x + .23, .077, pixel.y) * step(3.35,marks.x);
        // Unsigned edge distance alone would break both sidewalks at a
        // narrow side road. Release only the contacted cycle lane and lip.
        float2 opening=-marks.yz-1;
        float2 sideRoad=step(.005,opening)*(1-step(.49,opening));
        float2 left=step(.25,opening);
        sideRoad*=1-abs(left-step(0,uv.y));
        float2 endRoom=along-100*(opening-left*.25-.01);
        float2 bypass=lerp(64.0.xx,endRoom,sideRoad);
        float border=smoothstep(-pixel.x,pixel.x,min(bypass.x,bypass.y));
        float white = (lane*dash + edge*border) * clear;
        [branch] if (cycle>0)
        {
            float band=CityPavingStripe(lateral-drive-cycle*.5,cycle*.5,pixel.y);
            base=lerp(base,float3(.254,.475,.425)*tone,band*clear*border*.69);
            white+=clear*border*CityPavingStripe(lateral-drive,.082,pixel.y);
            float2 glyph=float2((frac(uv.x/24+.5)-.5)*24,lateral-drive-.775);
            if(abs(glyph.x)<1 && abs(glyph.y)<.7 && footprint<.26 && data.y>7 && min(along.x,along.y)>1.1)
                white+=clear*border*CityCycleGlyph(float2(-sign(uv.y)*glyph.x,glyph.y),footprint);
        }
        [branch] if(footprint<.34 && clear>0 && sub<.1 && data.y>5 && min(along.x,along.y)>.7)
            base=CityIronwork(base,uv,marks.x,clear*border,footprint);
        if (has.x + has.y > .5)
        {
            float2 arm = along - crossing;
            float bars = CityPavingStripe((frac(uv.y/.86)-.5)*.86, .227, pixel.y);
            bars = lerp(bars, .528, smoothstep(.29,.72,pixel.y));
            float zebra = zebraMask.x*CityPavingStripe(arm.x,1.40,pixel.x)
                        + zebraMask.y*CityPavingStripe(arm.y,1.40,pixel.x);
            white += zebra*bars*smoothstep(.06,.30,marks.x-lateral);
            // Right-hand traffic. Each stop bar controls its own approaching lanes.
            float2 side = uv.y > 0 ? float2(1,0) : float2(0,1);
            float toward = dot(arm,side);
            float limit = dot(has,side)*smoothstep(.05,.25,min(lateral,marks.x-lateral));
            white += limit*CityPavingStripe(toward-2.30,.18,pixel.x);
            if (primary > .5 && room > 1.0 && toward < 9.0 && lateral < drive)
            {
                float y = abs((frac(lateral/laneWidth)-.5)*laneWidth);
                float x = toward-4.45;
                float shaft = CityPavingStripe(x-2.02,1.18,pixel.x)*CityPavingStripe(y,.112,pixel.y);
                float tip = saturate((min(min(x,1.32-x),x*.48-y))/footprint+.5);
                white += limit*max(shaft,tip)*(1-smoothstep(.42,1.1,footprint));
            }
        }
        base = lerp(base,float3(.95,.77,.37),centre*clear*.90);
        return saturate(lerp(base,float3(.96,.95,.90),saturate(white)*(.91+.08*wear)));
    }

    // The raised steel rails are geometry. Sleepers sit in the gravel below road level.
    float sleeper = CityPavingStripe((frac(uv.x / .731) - .5) * .731, .119, pixel.x);
    sleeper *= CityPavingStripe(uv.y, 1.42, pixel.y) * (1 - smoothstep(.215, .61, pixel.x));
    return saturate(lerp(srgb * (tone + .238 * flecks), half3(.32, .25, .19) * tone, sleeper));
}
#endif
