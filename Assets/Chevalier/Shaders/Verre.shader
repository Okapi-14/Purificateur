// Verre de la fiole d'énergie : transparent, bords éclairés (Fresnel), deux reflets verticaux,
// et fêlures lumineuses qui s'étendent quand la main serre (_Crack, piloté par FlaskCrush).
Shader "Purificateur/Chevalier/Verre"
{
    Properties
    {
        _Tint ("Teinte du verre", Color) = (0.45, 0.65, 0.85, 1)
        [HDR] _CrackColor ("Couleur des fêlures", Color) = (0.7, 1.3, 3.2, 1)
        _Crack ("Fêlures (piloté par script)", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend One OneMinusSrcAlpha
        ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            half4 _Tint, _CrackColor;
            float _Crack;

            struct v2f { float4 pos : SV_POSITION; float3 oPos : TEXCOORD0; float3 n : TEXCOORD1; float3 v : TEXCOORD2; };

            v2f vert(appdata_base a)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(a.vertex);
                o.oPos = a.vertex.xyz;
                o.n = UnityObjectToWorldNormal(a.normal);
                o.v = WorldSpaceViewDir(a.vertex);
                return o;
            }

            float2 Hash(float2 p)
            {
                p = float2(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3)));
                return frac(sin(p) * 43758.5453);
            }

            // écart entre les deux cellules les plus proches : proche de 0 sur les arêtes, donc sur les fêlures
            float Edge(float2 p)
            {
                float2 c = floor(p), f = p - c;
                float d1 = 8.0, d2 = 8.0;
                for (int y = -1; y <= 1; y++)
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 g = float2(x, y);
                        float2 r = g + Hash(c + g) - f;
                        float d = dot(r, r);
                        if (d < d1) { d2 = d1; d1 = d; }
                        else if (d < d2) d2 = d;
                    }
                return sqrt(d2) - sqrt(d1);
            }

            half4 frag(v2f i) : SV_Target
            {
                float3 n = normalize(i.n), v = normalize(i.v);
                float nv = saturate(dot(n, v));
                float rim = pow(1.0 - nv, 2.5);
                float side = dot(n, normalize(cross(v, UnityObjectToWorldDir(float3(0, 1, 0)))));
                float streak = smoothstep(0.1, 0.0, abs(side - 0.55)) * 0.5 + smoothstep(0.05, 0.0, abs(side + 0.7)) * 0.3;
                float2 q = float2(atan2(i.oPos.x, i.oPos.z) * 2.2, i.oPos.y * 130.0);
                float reach = saturate(_Crack * 1.5 - abs(i.oPos.y) * 14.0);   // les fêlures partent du milieu
                float crack = smoothstep(0.09, 0.0, Edge(q)) * reach;
                half3 col = _Tint.rgb * (rim * 0.7 + 0.03) + streak * half3(0.8, 0.9, 1.0) + _CrackColor.rgb * crack;
                return half4(col, saturate(rim * 0.45 + 0.05 + streak * 0.3));
            }
            ENDCG
        }
    }
}
