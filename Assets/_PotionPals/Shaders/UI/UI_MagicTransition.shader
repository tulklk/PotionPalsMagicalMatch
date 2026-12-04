// Potion Pals – full-screen magic wipe. _Progress 0 = clear, 1 = fully covered.
// A radial iris distorted by noise closes from the edges; the frontier burns with an HDR gold edge,
// the covered area is a violet gradient with drifting sparkle noise. One runtime material instance (owned by ScreenTransition).
Shader "PotionPals/UI/MagicTransition"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _NoiseTex ("Noise (R)", 2D) = "gray" {}
        _Progress ("Progress", Range(0, 1)) = 0
        _ColorTop ("Fill Top", Color) = (0.12, 0.07, 0.22, 1)
        _ColorBottom ("Fill Bottom", Color) = (0.30, 0.18, 0.48, 1)
        [HDR] _EdgeColor ("Edge Colour (HDR)", Color) = (2.2, 1.5, 0.6, 1)
        _EdgeWidth ("Edge Width", Range(0.01, 0.3)) = 0.08
        _NoiseAmount ("Noise Distortion", Range(0, 0.6)) = 0.28
        _Aspect ("Aspect (h/w)", Float) = 1.78
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #include "UnityCG.cginc"

            struct appdata_t { float4 vertex : POSITION; float4 color : COLOR; float2 texcoord : TEXCOORD0; };
            struct v2f { float4 vertex : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };

            sampler2D _NoiseTex; float _Progress; fixed4 _ColorTop; fixed4 _ColorBottom; float4 _EdgeColor;
            float _EdgeWidth; float _NoiseAmount; float _Aspect;

            v2f vert(appdata_t v) { v2f o; o.vertex = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord; o.color = v.color; return o; }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 p = (i.uv - 0.5) * float2(1.0, _Aspect);
                float d = length(p) / (0.5 * length(float2(1.0, _Aspect)));   // 0 centre .. 1 corner
                float n = tex2D(_NoiseTex, i.uv * float2(2.0, 2.0 * _Aspect) + _Time.y * 0.05).r;
                float field = (1.0 - d) + (n - 0.5) * _NoiseAmount;                // edges are reached first
                float t = _Progress * (1.0 + _EdgeWidth + _NoiseAmount) - _NoiseAmount * 0.5;
                float covered = step(field, t);
                float edge = saturate(1.0 - abs(field - t) / _EdgeWidth) * step(0.001, _Progress) * step(_Progress, 0.999);

                float sparkle = pow(tex2D(_NoiseTex, i.uv * float2(9.0, 9.0 * _Aspect) - _Time.y * 0.08).r, 12.0) * 6.0;
                float3 fill = lerp(_ColorBottom.rgb, _ColorTop.rgb, i.uv.y) + sparkle * _EdgeColor.rgb * 0.15;
                float3 rgb = lerp(fill, _EdgeColor.rgb, edge);
                float a = saturate(covered + edge);
                return fixed4(rgb, a * i.color.a);
            }
            ENDCG
        }
    }
}
