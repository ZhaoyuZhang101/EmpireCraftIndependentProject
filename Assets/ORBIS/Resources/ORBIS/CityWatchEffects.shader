Shader "Hidden/ORBIS/CityWatchEffects"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual
            Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex WatchVertex
            #pragma fragment WatchFragment
            #pragma target 3.5
            #include "UnityCG.cginc"

            float4x4 _CityClip;
            float4 _WatchCurrent;
            struct App
            {
                float4 vertex : POSITION;
                half4 color : COLOR;
                float4 effect : TEXCOORD0;
            };
            struct Varyings
            {
                float4 screen : SV_POSITION;
                float4 effect : TEXCOORD0;
                float2 ground : TEXCOORD1;
                half4 tint : COLOR0;
            };
            Varyings WatchVertex(App v)
            {
                Varyings o;
                o.screen=mul(_CityClip,v.vertex);
                o.effect=v.effect;
                o.ground=v.vertex.xz;
                o.tint=half4(GammaToLinearSpace(v.color.rgb),v.color.a);
                return o;
            }

            float Hash(float2 p)
            {
                float3 q=frac(p.xyx*float3(.1031,.1030,.0973));
                q+=dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z);
            }
            float Vapour(float2 p)
            {
                float2 i=floor(p),u=frac(p);
                u=u*u*(3-2*u);
                return lerp(lerp(Hash(i),Hash(i+float2(1,0)),u.x),
                            lerp(Hash(i+float2(0,1)),Hash(i+1),u.x),u.y);
            }
            half4 WatchFragment(Varyings i) : SV_Target
            {
                float2 p=i.effect.xy;
                float mode=i.effect.z, phase=i.effect.w;
                float r2=dot(p,p);
                float edge=saturate(1-r2);
                if(mode>6.5)
                {
                    float n=Vapour(i.ground*1.32)*.61+Vapour(i.ground*4.33)*.39;
                    float d=r2+.43*(n-.5);
                    float amount=(1-smoothstep(.32,1.02,d))*i.tint.a;
                    return half4(i.tint.rgb*amount*(.44+n),amount);
                }
                if (mode > 5.5)
                {
                    // Reflect the sky in short, broken wave crests. Coordinates
                    // are in city metres, independent of the survey's bank cuts.
                    float2 xy=i.ground;
                    float fall=1-smoothstep(.72,.99,max(abs(p.x),abs(p.y)));
                    float2 drift=_WatchCurrent.xy;
                    float2 flow=normalize(float2(.37,.94)+drift*.33);
                    float2 crossFlow=float2(flow.y,-flow.x);
                    float wobble=Vapour(xy*float2(1.13,1.83)+float2(phase*.43,-phase*.53));
                    float bend=dot(xy,flow)*7.8+phase*(1.66+length(drift))+wobble*3.6;
                    float crossWave=sin(dot(xy,crossFlow)*5.7-phase*1.03+wobble*2.04);
                    float antialias=1-smoothstep(.68,2.52,fwidth(bend));
                    float crest=smoothstep(.82,1.34,sin(bend)+crossWave*.46)*(.38+.62*wobble);
                    float glint=crest*antialias*(1+.41*_WatchCurrent.z)+.17*wobble;
                    return half4(i.tint.rgb*(fall*glint*i.tint.a),0);
                }
                if (mode < .5)
                {
                    // One rising lick. Its base is broad and the crest moves
                    // with the plume while its silhouette remains band limited.
                    float rise=p.y*.5+.5;
                    float wind=sin(6*p.y-phase*4)*rise*.25;
                    float f=abs(p.x+wind)*lerp(1.08,4.5,rise)+pow(rise,2.5);
                    float dist=f+.57*(Vapour(p*3.6-float2(0,phase*1.52))-.5);
                    float heat=(1-smoothstep(.48,1.12,dist))*smoothstep(0,.17,rise);
                    half3 colour=lerp(i.tint.rgb,half3(1,.68,.19),heat*(1-rise));
                    half a=heat*i.tint.a;
                    return half4(colour*a*1.65,a*.51);
                }
                if (mode < 1.5)
                {
                    // Advect both frequencies. Mip-free analytic fading avoids
                    // the small, stationary grain of a repeating noise texture.
                    float2 uv=p*1.65+float2(phase*.11,-phase*.24);
                    float curls=Vapour(uv)*.71+Vapour(uv*2.25+phase*.12)*.29;
                    float fall=smoothstep(0,.69,edge+.65*(curls-.52))*smoothstep(0,.47,edge);
                    half a=fall*i.tint.a*(.49+.66*curls);
                    return half4(i.tint.rgb*(.78+.45*curls)*a,a);
                }
                if (mode < 2.5)
                {
                    // A light halo adds radiance, never a painted opaque disc.
                    float shape=edge*edge*rcp(1+17*r2);
                    return half4(i.tint.rgb*(shape*i.tint.a),0);
                }
                if (mode < 3.5)
                {
                    float ring=abs(sqrt(r2)-.83);
                    float spread=clamp(fwidth(ring),.025,.17);
                    float fall=1-smoothstep(.01,spread+.018,ring);
                    return half4(i.tint.rgb*(i.tint.a*fall),0);
                }
                if (mode < 4.5)
                {
                    float narrow=p.x*(1.31+.64*p.y);
                    float streak=1-smoothstep(.03,.94,abs(narrow));
                    float waves=.73+.27*Vapour(float2(p.x*3.1,p.y*17+phase));
                    return half4(i.tint.rgb*(streak*edge*edge*waves*i.tint.a),0);
                }
                return half4(i.tint.rgb*(i.tint.a*edge*edge),0);
            }
            ENDCG
        }
    }
}
