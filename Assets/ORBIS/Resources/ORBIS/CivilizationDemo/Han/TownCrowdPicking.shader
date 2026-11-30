Shader "Hidden/ORBIS/Town crowd pixel identity"
{
    Properties
    {
        _HanAtlas ("Bone atlas", 2D) = "white" {}
        _TownReadbackId ("Identity color", Vector) = (0,0,0,0)
        _TownRawIds ("Raw linear target", Float) = 0
        [PerRendererData] _BuildProgress ("Building progress", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            Cull Off ZWrite On
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "Assets/ORBIS/Resources/ORBIS/CivilizationDemo/Han/HanTownPose.cginc"
            UNITY_INSTANCING_BUFFER_START(TownReadback)
                UNITY_DEFINE_INSTANCED_PROP(float4, _TownReadbackId)
            UNITY_INSTANCING_BUFFER_END(TownReadback)
            float _TownRawIds;
            struct Pixel
            {
                float4 position : SV_POSITION;
                nointerpolation float3 color : TEXCOORD0;
                nointerpolation float visible : TEXCOORD1;
            };
            Pixel vert(HanVertex v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                applyPose(v, currentPose());
                Pixel o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.color = UNITY_ACCESS_INSTANCED_PROP(TownReadback, _TownReadbackId).rgb;
                o.visible = visiblePart(v.part.w, UNITY_ACCESS_INSTANCED_PROP(HanPeople, _HanLook).w);
                return o;
            }
            float4 frag(Pixel i) : SV_Target
            {
                clip(i.visible);
                #ifndef UNITY_COLORSPACE_GAMMA
                return float4(_TownRawIds > .5 ? i.color : GammaToLinearSpace(i.color), 1);
                #else
                return float4(i.color, 1);
                #endif
            }
            ENDCG
        }
        Pass
        {
            ColorMask 0 ZWrite On Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _BuildProgress;
            struct Input { float4 vertex : POSITION; float2 height : TEXCOORD0; };
            struct Occluder { float4 position : SV_POSITION; float visible : TEXCOORD0; };
            Occluder vert(Input v)
            {
                Occluder o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.visible = _BuildProgress - v.height.x;
                return o;
            }
            float4 frag(Occluder i) : SV_Target { clip(i.visible); return 0; }
            ENDCG
        }
    }
}
