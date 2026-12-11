// Potion Pals – flowing tear stream (Last Chance crying cat), URP 2D Renderer unlit pass.
// The ribbon mesh (TearStreamRibbon) gives uv.x across the stream and uv.y = distance along it. The water texture
// (a straight stretch of Tear_Stream_Wide, _VRange) scrolls downward with two samples half a period apart, cross-faded
// by a triangle weight, so the non-tileable art never shows a seam. A soft highlight band travels down the middle.
// Premultiplied alpha output, vertex alpha = soft ends, _Alpha = character fade (MaterialPropertyBlock).
Shader "PotionPals/VFX/TearStream"
{
    Properties
    {
        _MainTex ("Water Texture", 2D) = "white" {}
        _VRange ("Texture V range (min, max)", Vector) = (0.22, 0.78, 0, 0)
        _Tint ("Tint", Color) = (0.85, 0.97, 1, 1)
        _Highlight ("Highlight", Range(0, 2)) = 0.55
        _EdgeSoftness ("Edge softness", Range(0.01, 0.5)) = 0.16
        _FlowTime ("Flow time (script, unscaled)", Float) = 0
        _Alpha ("Alpha", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" "RenderPipeline"="UniversalPipeline" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 vertex : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            sampler2D _MainTex; float4 _VRange; float4 _Tint; float _Highlight; float _EdgeSoftness; float _FlowTime; float _Alpha;

            v2f vert(appdata v)
            {
                v2f o; o.vertex = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.color = v.color; return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                float pa = frac(i.uv.y - _FlowTime);
                float pb = frac(i.uv.y - _FlowTime + 0.5);
                float wa = 1.0 - abs(pa * 2.0 - 1.0);           // 0 at A's seam, 1 in the middle (wa + wb = 1)
                float4 a = tex2D(_MainTex, float2(i.uv.x, lerp(_VRange.x, _VRange.y, pa)));
                float4 b = tex2D(_MainTex, float2(i.uv.x, lerp(_VRange.x, _VRange.y, pb)));
                float4 c = a * wa + b * (1.0 - wa);
                c *= _Tint;
                // travelling shine in the middle of the stream
                float across = 1.0 - saturate(abs(i.uv.x * 2.0 - 1.0) * 1.6);
                float band = pow(saturate(sin((i.uv.y * 1.7 - _FlowTime * 1.3) * 6.2831) * 0.5 + 0.5), 10.0);
                float glint = pow(saturate(sin((i.uv.y * 4.1 - _FlowTime * 2.6 + i.uv.x * 0.6) * 6.2831) * 0.5 + 0.5), 18.0);
                float side = smoothstep(0.55, 0.9, 1.0 - abs(i.uv.x * 2.0 - 0.7));   // a thin highlight line off-centre
                c.rgb += (band * across + glint * side * 0.8) * _Highlight * c.a;
                // soft side edges on top of the art's own alpha
                float edge = smoothstep(0.0, _EdgeSoftness, i.uv.x) * smoothstep(0.0, _EdgeSoftness, 1.0 - i.uv.x);
                c.a *= edge * i.color.a * _Alpha;
                return float4(c.rgb * c.a, c.a);
            }
            ENDCG
        }
    }
}
