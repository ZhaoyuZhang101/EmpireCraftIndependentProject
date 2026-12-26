Shader "ORBIS/CivilizationDemo/TownBattleTrails"
{
    Properties { [NoScaleOffset] _Wear ("Packed footprints and scorch", 2D) = "black" {} }
    SubShader
    {
        Tags { "Queue"="Transparent-60" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            ZWrite Off
            Offset -1,-1
            Blend DstColor Zero
            ColorMask RGB
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _Wear;
            float4 _Patch;
            struct TrackInput { float4 position:SV_POSITION; float2 uv:TEXCOORD0; };
            TrackInput vert(float4 pos:POSITION,float2 uv:TEXCOORD0)
            {
                TrackInput o;
                o.position=UnityObjectToClipPos(pos);
                o.uv=uv;
                return o;
            }
            float Grain(float2 xy)
            {
                float3 q=frac(xy.xyx*float3(.1031,.1030,.0973));
                q+=dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z);
            }
            float Meadow(float2 p)
            {
                float2 a=floor(p), b=frac(p);
                b=b*b*(3-2*b);
                return lerp(lerp(Grain(a),Grain(a+float2(1,0)),b.x),
                    lerp(Grain(a+float2(0,1)),Grain(a+1),b.x),b.y);
            }
            float4 frag(TrackInput f):SV_Target
            {
                float2 loc=f.uv*2-1;
                float2 metres=loc*_Patch.xy;
                float2 p=float2(metres.x+.3*metres.y,metres.y-.3*metres.x)+_Patch.z;
                float density=Meadow(p*.43);
                float shade=Meadow(p*1.73+density*.64);
                float fine=Meadow(p*5.67+density);
                float nearby=1-smoothstep(.055,.24,max(length(ddx(p)),length(ddy(p))));
                float2 wear=tex2D(_Wear,f.uv).rg;
                float disturbance=saturate(wear.r*(.58+shade*.54+fine*.23));
                float charred=saturate(wear.g*(.72+fine*.5));
                float fade=1-smoothstep(.53,.99,dot(loc*loc,loc*loc));
                float tufts=.12*(density-.50)+.13*(shade-.5)+nearby*.17*(fine-.5);
                float3 earth=lerp(float3(1,1,1),float3(1.29,.79,.64),disturbance);
                earth=(earth+tufts)*(1-.68*charred);
                // A multiplicative pigment preserves the underlying day/night,
                // cloud coverage, elevation and terrain material.
                return float4(lerp(1,earth,fade),1);
            }
            ENDCG
        }
    }
}
