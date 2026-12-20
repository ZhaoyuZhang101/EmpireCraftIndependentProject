Shader "ORBIS/CityViewEvolution"
{
    Properties
    {
        [HideInInspector] _Chapter ("Progress", Float) = 1
        [HideInInspector] _Archive ("Batched outlines", Float) = 0
        [HideInInspector] _Scaffold ("Construction kit", Float) = 0
        [PerRendererData] _PlotCurve ("Ground, rise, start, end", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags {"RenderType"="Opaque" "Queue"="Geometry"}
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "CivilizationDemo/TownModelLighting.cginc"

            float _Chapter, _Archive, _Scaffold;
            UNITY_INSTANCING_BUFFER_START(Evolution)
                UNITY_DEFINE_INSTANCED_PROP(float4, _PlotCurve)
            UNITY_INSTANCING_BUFFER_END(Evolution)

            struct inputData
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 schedule : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct outputData
            {
                float4 pos : SV_POSITION;
                half3 lit : COLOR;
                float edge : TEXCOORD0;
                float haze : TEXCOORD1;
            };

            outputData vert(inputData v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                outputData o;
                float4 s = _Archive > .5 ? v.schedule : UNITY_ACCESS_INSTANCED_PROP(Evolution, _PlotCurve);
                float t = saturate((_Chapter - min(s.z,s.w)) / max(.001, abs(s.w-s.z)));
                float growth = s.z > s.w ? 1-t : t;
                float4 world = mul(unity_ObjectToWorld,v.vertex);
                float rise = s.y * growth;
                o.edge = growth <= 0 ? -1 : s.x + rise - world.y;
                if (s.y <= 0 || growth >= 1) o.edge = 3;
                // Work kit has a one metre Y scale. Its low fence stays on
                // the ground, uprights lengthen and the deck follows the cut.
                if (_Scaffold > .5)
                {
                    float start = s.z - .033;
                    float finish = s.w + .025;
                    float appear = saturate(min(_Chapter-start, finish-_Chapter) * 58);
                    float base = v.vertex.y;
                    if (v.color.a < .4) base += rise;
                    else if (v.color.a < .92) base *= rise + .85;
                    world.y = s.x + base * appear;
                    o.edge = appear > 0 ? 3 : -1;
                }
                o.pos = mul(UNITY_MATRIX_VP,world);
                float3 worldKey,worldUp;
                FlatModelLight light = TownModelLight(float3(0,0,0),worldKey,worldUp);
                half3 n = UnityObjectToWorldNormal(v.normal);
                half3 indirect,direct;
                half up=dot(n,worldUp), beam=dot(n,worldKey);
                if(v.uv.y==-74)FlatClothAngles(dot(worldKey,worldUp),dot(n,worldKey),up,beam);
                FlatModelDiffuseParts(light,up,beam,indirect,direct);
                half3 colour = GammaToLinearSpace(GongbiPigment(v.color.rgb));
                // Soft footing darkening also ties the model to an unlit street.
                float ambient = lerp(.74,1,saturate((world.y+30000.0)*.35));
                o.lit = colour*(indirect + direct)*ambient;
                o.haze = saturate((length(_WorldSpaceCameraPos-world.xyz)-3000)/23000)*.55;
                return o;
            }

            half4 frag(outputData i) : SV_Target
            {
                clip(i.edge);
                half3 c = lerp(i.lit,half3(.69,.56,.38),saturate(1-i.edge*3)*.5);
                return half4(lerp(c,half3(.604,.729,.848),i.haze),1);
            }
            ENDCG
        }
    }
}
