Shader "ORBIS/FlatWorld/TownRailStation"
{
    // Screen-aligned station pictograms. They sit above connecting tracks
    // and use a paper outline for contrast on snow, rooftops and dark terrain.
    SubShader
    {
        Tags { "Queue"="Geometry+14" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            struct In { float4 pos : POSITION; float4 corner : TEXCOORD0; };
            struct Out { float4 pos : SV_POSITION; float4 uv : TEXCOORD0; };
            Out vert(In v)
            {
                Out o;
                o.pos=UnityObjectToClipPos(v.pos);
                o.pos.xy+=v.corner.xy*float2(1,_ProjectionParams.x)*(2.0*abs(v.corner.z))*o.pos.w/_ScreenParams.xy;
                o.uv=v.corner;
                return o;
            }

            float Box(float2 p,float2 halfSize,float r)
            {
                float2 e=abs(p)-halfSize+r;
                return length(max(e,0))+min(max(e.x,e.y),0)-r;
            }

            fixed4 frag(Out i) : SV_Target
            {
                float2 p=i.uv.xy;
                float r=length(p);
                // Negative signed radius tags a covered platform. Its portal
                // and indigo surround share the surface station mesh batch.
                float aa=.55/abs(i.uv.z);
                float edge=1-smoothstep(.96-aa,.96+aa,r);
                float border=smoothstep(.81-aa,.81+aa,r);
                float body=Box(p-float2(0,.115),float2(.458,.445),.135);
                float window=Box(p-float2(0,.219),float2(.324,.169),.052);
                float lamp=length(float2(abs(p.x)-.25,p.y+.15))-.061;
                float glyph=max(body,-min(window,lamp));
                float2 foot=float2(abs(p.x)-.282,p.y+.42);
                glyph=min(glyph,Box(float2(foot.x+.59*foot.y,foot.y),float2(.070,.15),.017));
                half3 blue=lerp(half3(.045,.303,.609),half3(.073,.501,.818),saturate(p.y*.61+.5));
                if(i.uv.z<0)
                {
                    float arch=length(float2(p.x,max(0,p.y-.03)))-.633;
                    glyph=min(glyph,max(abs(arch)-.047,-p.y-.31));
                    blue=lerp(half3(.209,.156,.483),half3(.285,.331,.697),saturate(p.y*.61+.5));
                }
                float white=max(border,1-smoothstep(-aa,aa,glyph));
                half3 ink=lerp(blue,half3(.988,.996,1),white);
                // The map uses the same linear intermediate in either colour
                // space. Match its blue stroke instead of a washed-out cyan.
                return fixed4(GammaToLinearSpace(ink),i.uv.w*edge);
            }
            ENDCG
        }
    }
    Fallback Off
}
