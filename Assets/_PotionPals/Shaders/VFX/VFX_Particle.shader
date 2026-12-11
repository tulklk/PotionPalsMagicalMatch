// Potion Pals – particle / trail shader for URP (2D Renderer, unlit pass).
// Premultiplied output so one shader serves both modes:
//   Additive : _SrcBlend = One, _DstBlend = One
//   Alpha    : _SrcBlend = One, _DstBlend = OneMinusSrcAlpha
// _Intensity > 1 → HDR → Bloom. Tint comes from particle vertex colour (per effect instance, no material copies).
// Flipbooks use the Particle System Texture Sheet Animation module (UV0).
// Optional soft clipping to the gameplay VFX area (combo spells): _VfxClipOn = 1 per renderer (MaterialPropertyBlock), the
// area is the global _PP_VfxClip (world xMin, yMin, xMax, yMax) with a soft edge of _PP_VfxClipFeather world units.
Shader "PotionPals/VFX/Particle"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Intensity ("Intensity (HDR)", Range(0, 8)) = 1.5
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 1
        [Toggle] _VfxClipOn ("Clip to VFX area", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" "RenderPipeline"="UniversalPipeline" }
        Blend [_SrcBlend] [_DstBlend]
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 vertex : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; float2 wpos : TEXCOORD1; };
            sampler2D _MainTex; float4 _MainTex_ST; float _Intensity; float _VfxClipOn;
            float4 _PP_VfxClip; float _PP_VfxClipFeather;
            v2f vert(appdata v)
            {
                v2f o; o.vertex = UnityObjectToClipPos(v.vertex); o.uv = TRANSFORM_TEX(v.uv, _MainTex); o.color = v.color;
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xy; return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                float4 c = tex2D(_MainTex, i.uv) * i.color;
                if (_VfxClipOn > 0.5 && _PP_VfxClip.z > _PP_VfxClip.x)
                {
                    float f = max(_PP_VfxClipFeather, 1e-4);
                    float2 lo = smoothstep(_PP_VfxClip.xy, _PP_VfxClip.xy + f, i.wpos);
                    float2 hi = 1.0 - smoothstep(_PP_VfxClip.zw - f, _PP_VfxClip.zw, i.wpos);
                    c.a *= lo.x * lo.y * hi.x * hi.y; // soft edges: never a hard cut at the tray / boosters
                }
                return float4(c.rgb * c.a * _Intensity, c.a);
            }
            ENDCG
        }
    }
}
