// Potion Pals – particle / trail shader for URP (2D Renderer, unlit pass).
// Premultiplied output so one shader serves both modes:
//   Additive : _SrcBlend = One, _DstBlend = One
//   Alpha    : _SrcBlend = One, _DstBlend = OneMinusSrcAlpha
// _Intensity > 1 → HDR → Bloom. Tint comes from particle vertex colour (per effect instance, no material copies).
// Flipbooks use the Particle System Texture Sheet Animation module (UV0).
Shader "PotionPals/VFX/Particle"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Intensity ("Intensity (HDR)", Range(0, 8)) = 1.5
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 1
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
            struct v2f { float4 vertex : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            sampler2D _MainTex; float4 _MainTex_ST; float _Intensity;
            v2f vert(appdata v) { v2f o; o.vertex = UnityObjectToClipPos(v.vertex); o.uv = TRANSFORM_TEX(v.uv, _MainTex); o.color = v.color; return o; }
            float4 frag(v2f i) : SV_Target
            {
                float4 c = tex2D(_MainTex, i.uv) * i.color;
                return float4(c.rgb * c.a * _Intensity, c.a);
            }
            ENDCG
        }
    }
}
