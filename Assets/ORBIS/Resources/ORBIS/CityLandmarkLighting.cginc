#ifndef ORBIS_CITY_LANDMARK_LIGHTING
#define ORBIS_CITY_LANDMARK_LIGHTING

// Reserved UV codes of the landmark meshes. No extra material slots, camera
// or samples. The transit dial uses local solar time, the show uses the same
// pause-aware street clock as the vehicle and pedestrian animations.
float4 _CityDialHands;
float4 _CityLandmarkEye;

// Glazed curtain walls reflect the hemisphere already sampled for this
// neighbourhood. The light falls with weather, twilight and elevation. A
// small per-bay tint prevents featureless black slabs in cloudy conditions.
// Evaluated on the pane's four vertices, with no additional texture fetch.
half3 CityFacadeSky(float2 uv,half3 normal,half3 light,float height,half night)
{
    half grazing=1-saturate(abs(dot(normal,_CityLandmarkEye.xyz)));
    half fresnel=.128h+.269h*grazing*grazing;
    half edge=lerp(.66h,1.h,saturate(uv.x));
    half pane=lerp(.759h,1.h,frac(-uv.y*.31831));
    half horizon=.45h+.55h*saturate(height*.034h);
    half strength=(1-night)*(1-abs(normal.y))*fresnel*edge*pane*horizon;
    return light*half3(.517h,.713h,.872h)*strength;
}

float4 CityLandmarkData(float2 uv)
{
    if (uv.y==-192) return float4(0,0,0,1);
    if (uv.y>=-226 && uv.y<=-225)
    {
        float3 eye=mul((float3x3)unity_WorldToObject,_CityLandmarkEye.xyz);
        return float4(uv.x,uv.y+226,clamp((eye.x+eye.z)*.68,-1,1),2);
    }
    if (uv.y>=-212 && uv.y<=-211) return float4(uv.x,uv.y+212,0,3);
    return 0;
}

half CityDialHand(float2 p,float2 end,float edge)
{
    float t=saturate(dot(p,end)/max(.01,dot(end,end)));
    return 1-smoothstep(.031,.031+edge,length(p-t*end));
}

half3 CityClockFace(float2 uv,half3 material,half night)
{
    float2 p=(uv-.5)*2;
    float edge=max(.014,length(fwidth(p))*.7);
    float hour=CityDialHand(p,_CityDialHands.xy*.563,edge);
    float minute=CityDialHand(p,_CityDialHands.zw*.792,edge);
    half3 face=material+half3(.96,.759,.482)*(.639*night);
    return lerp(face,half3(.016,.023,.025),max(hour,minute));
}

// A continuous folded display. The recessed frame, luminous orbit and
// central glass planet have different depths. Only the screen pixels pay
// this cost. The rim behind the sphere disappears and the front crosses it.
half3 CityCornerDisplay(float3 panel,half3 material,half night)
{
    float2 p=(panel.xy-.5)*float2(2.486,1);
    float pixel=clamp(length(fwidth(p))*.7,.001,.083);
    float t=_CityClock*.597;
    float yaw=panel.z;
    float2 farPlane=p+float2(.194*yaw,0);
    float2 wall=abs(farPlane)*float2(.818,1.965);
    float inset=max(wall.x,wall.y);
    float lines=abs(frac(inset*4.5)-.5);
    float glow=(1-smoothstep(.009,.012+min(.223,pixel*6),lines))*
               (1-smoothstep(.009,.041,pixel));
    half3 backdrop=lerp(half3(.004,.017,.046),half3(.028,.194,.226),
                    saturate(1-inset*.81));
    backdrop+=half3(.036,.149,.17)*(glow*.63);
    float2 q=p-float2(.257*sin(t)-yaw*.105,.034+.045*cos(t*1.316));
    // The tilting orbit is projected separately from the opaque globe.
    float slope=.263*sin(.57*t);
    float2 ellipse=float2(q.x,q.y+slope*q.x);
    float ring=abs(length(ellipse*float2(1,3.22))-.625);
    float band=1-smoothstep(.034,.034+pixel*2.5,ring);
    float radius=.309+.033*sin(t*.818);
    float2 xy=q/radius;
    float z=sqrt(saturate(1-dot(xy,xy)));
    float3 n=float3(xy,z);
    float direct=saturate(dot(n,float3(-.482,.716,.507)));
    float silk=smoothstep(-.31,.31,sin(15*xy.y+3*sin(xy.x*2.6+t)+2.25*z));
    half3 body=lerp(half3(.032,.258,.373),half3(.089,.593,.616),silk);
    body*=.38+.62*direct;
    body+=half3(.463,.331,.141)*pow(saturate(1-z),2.16);
    float2 spark=xy+float2(.36,-.476);
    body+=half3(.619,.742,.747)*saturate(1-dot(spark,spark)*28);
    half3 orbit=half3(.926,.539,.212);
    float silhouette=1-smoothstep(radius-pixel,radius+pixel,length(q));
    half3 colour=lerp(backdrop,orbit,band);
    colour=lerp(colour,body,silhouette);
    colour=lerp(colour,orbit,band*step(ellipse.y,0));
    // Keep the modern screen legible at dusk without blooming through fog.
    return material*.158+colour*lerp(.893,.317,night);
}

half3 CityLandmarkLight(float4 paint,half3 rgb,half3 pigment,half night)
{
    [branch] if(paint.w<1.5)
        return rgb+pigment*night*_CityWindowLight.w*lerp(.246,.938,saturate(_CityWindowLight.y*4));
    [branch] if(paint.w<2.5)
        return CityCornerDisplay(paint.xyz,rgb,night);
    return CityClockFace(paint.xy,rgb,night*_CityWindowLight.w);
}
#endif
