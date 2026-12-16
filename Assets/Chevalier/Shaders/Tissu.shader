// Tissu du Chevalier (cape simulée, tabards) : double face, bords déchirés en découpe alpha.
// L'alpha de la texture contient un bruit : plus on descend (uv.y -> 1), plus le tissu est rongé.
Shader "Purificateur/Chevalier/Tissu"
{
    Properties
    {
        _MainTex ("Couleur (alpha = bruit de déchirure)", 2D) = "white" {}
        [Normal] _BumpMap ("Normale", 2D) = "bump" {}
        _Tint ("Teinte", Color) = (1,1,1,1)
        _Tiling ("Répétitions (u, v)", Vector) = (2, 3, 0, 0)
        _TearFrom ("Début des déchirures (v)", Range(0, 1)) = 0.55
        _TearHoles ("Trous dans le tissu", Range(0, 1)) = 0.12
        _Smooth ("Lissé", Range(0, 1)) = 0.15
        _Slit ("Fente au milieu (cape)", Range(0, 0.3)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }
        LOD 300
        Cull Off

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0

        sampler2D _MainTex, _BumpMap;
        half4 _Tint, _Tiling;
        half _TearFrom, _TearHoles, _Smooth, _Slit;

        struct Input
        {
            float2 uv_MainTex;
            float facing : VFACE;
        };

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float2 uv = IN.uv_MainTex * _Tiling.xy;
            half4 c = tex2D(_MainTex, uv);
            half tearNoise = tex2D(_MainTex, float2(IN.uv_MainTex.x * 1.7, 0.37)).a;
            half edge = saturate((IN.uv_MainTex.y - _TearFrom) / max(0.001, 1.0 - _TearFrom));
            clip(tearNoise * 0.9 + 0.12 - edge * edge * 1.05);
            clip(c.a - _TearHoles * (0.4 + edge));
            clip(abs(IN.uv_MainTex.x - 0.5) - _Slit * (0.35 + 0.65 * IN.uv_MainTex.y) + (tearNoise - 0.5) * 0.05);
            o.Albedo = c.rgb * _Tint.rgb * lerp(1.0, 0.55, edge);
            half3 nm = UnpackNormal(tex2D(_BumpMap, uv));
            o.Normal = IN.facing > 0 ? nm : half3(nm.xy, -nm.z);
            o.Smoothness = _Smooth;
            o.Metallic = 0;
        }
        ENDCG
    }
    FallBack "Legacy Shaders/Transparent/Cutout/VertexLit"
}
