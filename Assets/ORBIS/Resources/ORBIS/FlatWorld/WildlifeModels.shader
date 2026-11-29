Shader "ORBIS/FlatWorld/WildlifeModels"
{
    Properties
    {
        [HideInInspector] _FlatSun ("Geographic sun direction", Vector) = (0,1,0,0)
        [HideInInspector] _FlatDayNight ("Planetary day and night", Float) = 0
        [HideInInspector] _FlatNightAdaptation ("Local dark adaptation", Float) = 0
        [HideInInspector] _OrbisNightParams ("Night light settings", Vector) = (0,1,1,1)
        [HideInInspector] _OrbisMoon ("Moon direction and brightness", Vector) = (0,1,0,0)
        [HideInInspector] _OrbisMoonColor ("Moon colour and illuminated fraction", Vector) = (.90,.94,1,0)
        [HideInInspector] _OrbisNightSkyColor ("Linear night sky colour", Vector) = (.040,.055,.080,0)
        [HideInInspector] _OrbisAirglowColor ("Linear airglow colour", Vector) = (.014,.020,.028,0)
        [HideInInspector] _FlatCloudShadows ("Cloud shadows enabled", Float) = 1
        [HideInInspector] _SkyReady ("Sky cache ready", Float) = 0
        [HideInInspector] _SkyClock ("Sky time", Float) = 0
        [HideInInspector] _FlatAtmosphere ("Atmosphere enabled", Float) = 0
        [HideInInspector] _FaunaBones ("Baked joint poses", 2D) = "black" {}
        [HideInInspector] _FaunaSpecies ("Species", Float) = 0
        [HideInInspector] _SkyTex ("Geographic cloud column", 2D) = "black" {}
        [PerRendererData] _FaunaPose ("Current frames, interpolation, previous frame", Vector) = (0,1,0,0)
        [PerRendererData] _FaunaGeo ("Geographic UV, coat variation, transition", Vector) = (.5,.5,.5,1)
        [PerRendererData] _FaunaTrail ("Simulation time, speed, wetness, length", Vector) = (0,0,0,1)
        [PerRendererData] _FaunaLocalSun ("Sun in animal space", Vector) = (.4,.82,.4,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+12" }
        CGINCLUDE
        #include "UnityCG.cginc"
        #include "FlatSurfaceField.cginc"
        #include "FlatSkyComposite.cginc"
        sampler2D _FaunaBones;
        float4 _FaunaBones_TexelSize;
        float _FaunaSpecies;
        UNITY_INSTANCING_BUFFER_START(Fauna)
            UNITY_DEFINE_INSTANCED_PROP(float4, _FaunaPose)
            UNITY_DEFINE_INSTANCED_PROP(float4, _FaunaGeo)
            UNITY_DEFINE_INSTANCED_PROP(float4, _FaunaLocalSun)
            UNITY_DEFINE_INSTANCED_PROP(float4, _FaunaTrail)
        UNITY_INSTANCING_BUFFER_END(Fauna)
        struct AnimalVertex
        {
            float4 vertex : POSITION;
            float3 normal : NORMAL;
            fixed4 color : COLOR;
            float3 part : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        float4 JointRow(float joint,float axis,float frame)
        {
            return tex2Dlod(_FaunaBones,float4((float2(joint*3+axis,frame)+.5)*_FaunaBones_TexelSize.xy,0,0));
        }
        float4 BlendedRow(float joint,float axis,float4 pose,float transition)
        {
            float4 row=lerp(JointRow(joint,axis,pose.x),JointRow(joint,axis,pose.y),pose.z);
            UNITY_BRANCH if(transition<1) row=lerp(JointRow(joint,axis,pose.w),row,transition);
            return row;
        }
        void Skin(inout AnimalVertex v,float4 geo)
        {
            float4 pose=UNITY_ACCESS_INSTANCED_PROP(Fauna,_FaunaPose);
            float4 x=BlendedRow(v.part.x,0,pose,geo.w),y=BlendedRow(v.part.x,1,pose,geo.w),z=BlendedRow(v.part.x,2,pose,geo.w);
            v.vertex=float4(dot(x,v.vertex),dot(y,v.vertex),dot(z,v.vertex),1);
            float3 normal=float3(dot(cross(y.xyz,z.xyz),v.normal),dot(cross(z.xyz,x.xyz),v.normal),dot(cross(x.xyz,y.xyz),v.normal));
            v.normal=normal*rsqrt(max(dot(normal,normal),1e-12));
        }
        ENDCG

        Pass
        {
            Name "Field pigments"
            Tags { "LightMode"="ForwardBase" }
            Cull Back ZWrite On
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vertexBody
            #pragma fragment fragBody
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
            #include "AutoLight.cginc"
            struct Body { float4 pos:SV_POSITION; half3 diffuse:COLOR0; half2 shade:TEXCOORD0; SHADOW_COORDS(1) };
            Body vertexBody(AnimalVertex v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Body o=(Body)0;
                if(v.part.x<0){o.pos=float4(2,2,2,1);return o;}
                float4 geo=UNITY_ACCESS_INSTANCED_PROP(Fauna,_FaunaGeo);
                Skin(v,geo);
                o.pos=UnityObjectToClipPos(v.vertex);
                float3 radial=FlatRadial(geo.xy),sun=normalize(_FlatSun+float3(0,1e-7,0));
                half day=FlatDayWeight(radial);
                half3 sky=FlatDayLight(radial,geo.xy)*(1-.52h*day*FlatCloudShadowOpacity(geo.xy,sun,_FlatCloudShadows*_SkyReady));
                #ifdef UNITY_COLORSPACE_GAMMA
                    sky=GammaToLinearSpace(sky);
                #endif
                half3 pigment=v.color.rgb;
                if(_FaunaSpecies>3.5 && v.part.x>=12 && v.part.x<=13 && geo.z>.58)
                {
                    half marking=smoothstep(.16h,.34h,pigment.r-pigment.b)*smoothstep(.28h,.53h,pigment.r);
                    pigment=lerp(pigment,pigment.bgr*half3(1.05h,1.12h,.92h),marking);
                }
                half warm=geo.z-.5h;
                pigment*=1+warm*half3(.14h,.055h,-.085h);
                o.diffuse=GammaToLinearSpace(saturate(pigment))*sky;
                float3 key=normalize(lerp(float3(-.42,.83,.36),UNITY_ACCESS_INSTANCED_PROP(Fauna,_FaunaLocalSun).xyz,_FlatDayNight)+float3(0,1e-7,0));
                half up=saturate(.5+.5*v.normal.y);
                o.shade.x=lerp(.56h+.29h*up,.27h+.17h*up,day);
                o.shade.y=.63h*saturate(dot(v.normal,key))*day;
                TRANSFER_SHADOW(o);
                return o;
            }
            half4 fragBody(Body i):SV_Target { return half4(i.diffuse*(i.shade.x+i.shade.y*SHADOW_ATTENUATION(i)),1); }
            ENDCG
        }

        Pass
        {
            Name "Ground contact"
            Tags { "LightMode"="Always" }
            Cull Off ZWrite Off Offset -1,-1
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vertexContact
            #pragma fragment fragContact
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            struct Contact {float4 pos:SV_POSITION;half4 uvOpacity:TEXCOORD0;half3 pigment:TEXCOORD1;};
            Contact vertexContact(AnimalVertex v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Contact o=(Contact)0;
                if(v.part.x>=0){o.pos=float4(2,2,2,1);return o;}
                float4 geo=UNITY_ACCESS_INSTANCED_PROP(Fauna,_FaunaGeo);
                if(v.part.x < -1.5)
                {
                    float4 trail=UNITY_ACCESS_INSTANCED_PROP(Fauna,_FaunaTrail);
                    if(trail.y<=.001){o.pos=float4(2,2,2,1);return o;}
                    float eventIndex=-v.part.x-2;
                    float age=frac(trail.x*.8+eventIndex*.25+geo.z);
                    float side=frac(geo.z*17+eventIndex*1.618)*2-1;
                    v.vertex.xz+=float2(side*.12,-(.27+age*.67))*trail.w;
                    v.vertex.y+=age*trail.w*.013;
                    o.pos=UnityObjectToClipPos(v.vertex);
                    float amount=_FaunaSpecies<2.5?lerp(.35,.14,trail.z):.20;
                    o.uvOpacity=half4(v.part.yz,(1-age)*amount,1);
                    half3 art=_FaunaSpecies<2.5?lerp(half3(.65,.58,.43),half3(.37,.35,.27),trail.z):
                             _FaunaSpecies>3.5?half3(.81,.73,.45):half3(.71,.74,.69);
                    o.pigment=FlatColor(art)*FlatDayLight(FlatRadial(geo.xy),geo.xy);
                    #ifdef UNITY_COLORSPACE_GAMMA
                        o.pigment=GammaToLinearSpace(o.pigment);
                    #endif
                    return o;
                }
                float3 sun=UNITY_ACCESS_INSTANCED_PROP(Fauna,_FaunaLocalSun).xyz;
                float4 pose=UNITY_ACCESS_INSTANCED_PROP(Fauna,_FaunaPose);
                float rise=max(0,BlendedRow(0,1,pose,geo.w).w);
                float2 shift=-sun.xz/max(.4,sun.y)*min(.25,rise+.12*abs(v.vertex.z));
                v.vertex.xz=v.vertex.xz*(1+rise*.27)+shift;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.uvOpacity=half4(v.part.yz,lerp(.045,.31,FlatDayWeight(FlatRadial(geo.xy)))/(1+rise*1.3),0);
                o.pigment=half3(.003h,.004h,.005h);
                return o;
            }
            half4 fragContact(Contact i):SV_Target
            {
                half alpha=1-smoothstep(.15h,1,dot(i.uvOpacity.xy,i.uvOpacity.xy));
                return half4(i.pigment,lerp(alpha,1,i.uvOpacity.w)*i.uvOpacity.z);
            }
            ENDCG
        }

        Pass
        {
            Tags {"LightMode"="ShadowCaster"}
            Cull Back ZWrite On
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_shadowcaster
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            struct Shadow { V2F_SHADOW_CASTER; };
            Shadow vertShadow(AnimalVertex v)
            {
                UNITY_SETUP_INSTANCE_ID(v); Shadow o=(Shadow)0;
                if(v.part.x<0){o.pos=float4(2,2,2,1);return o;}
                Skin(v,UNITY_ACCESS_INSTANCED_PROP(Fauna,_FaunaGeo));
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                return o;
            }
            float4 fragShadow(Shadow i):SV_Target { SHADOW_CASTER_FRAGMENT(i) }
            ENDCG
        }
    }
    Fallback Off
}

