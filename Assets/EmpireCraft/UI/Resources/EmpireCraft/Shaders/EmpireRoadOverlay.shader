Shader "ORBIS/EmpireCraft/RoadOverlay"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off ZTest Always ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        CGINCLUDE
        #include "UnityCG.cginc"
        struct VertexData
        {
            float4 vertex : POSITION;
            float4 metric : TEXCOORD0;
            float2 outline : TEXCOORD1;
            fixed4 ink : COLOR;
        };
        struct PixelData
        {
            float4 pos : SV_POSITION;
            float4 metric : TEXCOORD0;
            float2 outline : TEXCOORD1;
            fixed4 ink : COLOR;
        };
        PixelData vert(VertexData v)
        {
            PixelData o;
            // Input XY is the camera's viewport projection, already normalized to clip space.
            // Unity flips the render-target projection on platforms which start at the top.
            o.pos = float4(v.vertex.x,v.vertex.y*_ProjectionParams.x,0,1);
            o.metric = v.metric;
            o.outline = v.outline;
            o.ink = v.ink;
            return o;
        }
        float DistanceToStroke(float4 metric)
        {
            return length(float2(max(0,max(-metric.x,metric.x-metric.z)),metric.y));
        }
        half3 DisplayInk(half3 colour)
        {
            #ifndef UNITY_COLORSPACE_GAMMA
            return GammaToLinearSpace(colour);
            #else
            return colour;
            #endif
        }
        half4 casing(PixelData i) : SV_Target
        {
            float alpha = saturate(i.metric.w+i.outline.x+.5-DistanceToStroke(i.metric));
            return half4(DisplayInk(half3(110,92,74)/255.0h),alpha*step(.01,i.outline.x)*i.ink.a*.68);
        }
        half4 fill(PixelData i) : SV_Target
        {
            float d = DistanceToStroke(i.metric);
            float alpha = saturate(i.metric.w+.5-d);
            // Silk: a pale centre band inside the violet ribbon, so it never reads as a war line.
            float band = i.outline.y*saturate(i.metric.w*.42+.5-d);
            half3 colour = lerp(i.ink.rgb,half3(250,240,214)/255.0h,band);
            return half4(DisplayInk(colour),alpha*i.ink.a);
        }
        ENDCG
        Pass
        {
            Name "CASING"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment casing
            ENDCG
        }
        Pass
        {
            Name "ROAD_INK"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fill
            ENDCG
        }
    }
}
