// Armure du Chevalier : PBR (Standard) en projection triplanaire dans l'espace objet (les pièces n'ont pas d'UV),
// usure des arêtes et creux lus dans les couleurs de sommets, veines émissives à pulsations.
// Couleurs de sommets (calculées à l'export Blender) : R = arête vive, G = dégagé (1) / creux (0),
// B = masque des veines lumineuses, A = distance au cœur (retard de l'onde de pulsation).
Shader "Purificateur/Chevalier/Armure"
{
    Properties
    {
        _MainTex ("Couleur (BaseColor)", 2D) = "white" {}
        [Normal] _BumpMap ("Normale", 2D) = "bump" {}
        _MaskMap ("Masque (R métal, G occlusion, A lissé)", 2D) = "white" {}
        _Tint ("Teinte", Color) = (1,1,1,1)
        _Scale ("Répétitions par mètre", Float) = 3
        _NormalStrength ("Force du relief", Range(0, 2)) = 1
        _Metal ("Métal", Range(0, 1)) = 1
        _Smooth ("Lissé", Range(0, 2)) = 1
        _Wear ("Usure des arêtes", Range(0, 3)) = 1
        _WearColor ("Couleur de l'acier à nu", Color) = (0.32, 0.32, 0.34, 1)
        _Cavity ("Saleté dans les creux", Range(0, 1)) = 0.7
        [HDR] _VeinColor ("Couleur des pulsations", Color) = (0.35, 0.85, 3.2, 1)
        _VeinBase ("Lueur au repos", Range(0, 1)) = 0.18
        _EmitScale ("Part émissive du matériau", Range(0, 3)) = 1
        _BeatDelay ("Retard de l'onde (battements / distance)", Float) = 0.9
        [Toggle] _IsRune ("Gorge de l'épée (piloté par _Rune)", Float) = 0
        _Glow ("Intensité (piloté par script)", Float) = 1
        _BeatTime ("Temps du battement (piloté par script)", Float) = 0
        _Rune ("Lueur de la lame (piloté par script)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        LOD 300

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert addshadow
        #pragma target 3.5

        sampler2D _MainTex, _BumpMap, _MaskMap;
        half4 _Tint, _WearColor, _VeinColor;
        half _Scale, _NormalStrength, _Metal, _Smooth, _Wear, _Cavity, _VeinBase, _EmitScale, _BeatDelay, _IsRune;
        float _Glow, _BeatTime, _Rune;

        struct Input
        {
            float3 oPos;
            float3 oNrm;
            float3 oTan;
            float3 oBin;
            float4 color : COLOR;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.oPos = v.vertex.xyz;
            o.oNrm = v.normal;
            o.oTan = v.tangent.xyz;
            o.oBin = cross(v.normal, v.tangent.xyz) * v.tangent.w;
        }

        float BeatShape(float x)
        {
            x = frac(x);
            return exp(-x * 14.0) + step(0.22, x) * 0.55 * exp(-max(0.0, x - 0.22) * 14.0);
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float3 n = normalize(IN.oNrm);
            float3 w = pow(abs(n), 4);
            w /= (w.x + w.y + w.z);
            float3 p = IN.oPos * _Scale;
            float2 uvX = p.zy, uvY = p.xz, uvZ = p.xy;

            half4 cX = tex2D(_MainTex, uvX), cY = tex2D(_MainTex, uvY), cZ = tex2D(_MainTex, uvZ);
            half4 mX = tex2D(_MaskMap, uvX), mY = tex2D(_MaskMap, uvY), mZ = tex2D(_MaskMap, uvZ);
            half4 col = cX * w.x + cY * w.y + cZ * w.z;
            half4 mask = mX * w.x + mY * w.y + mZ * w.z;

            // normales triplanaires (« whiteout »), recomposées dans l'espace objet puis passées en espace tangent
            half3 tX = UnpackNormal(tex2D(_BumpMap, uvX));
            half3 tY = UnpackNormal(tex2D(_BumpMap, uvY));
            half3 tZ = UnpackNormal(tex2D(_BumpMap, uvZ));
            tX = half3(tX.xy + n.zy, abs(tX.z) * n.x);
            tY = half3(tY.xy + n.xz, abs(tY.z) * n.y);
            tZ = half3(tZ.xy + n.xy, abs(tZ.z) * n.z);
            float3 nObj = normalize(tX.zyx * w.x + tY.xzy * w.y + tZ.xyz * w.z);
            nObj = normalize(lerp(n, nObj, _NormalStrength));
            float3 T = normalize(IN.oTan), B = normalize(IN.oBin);
            o.Normal = normalize(float3(dot(nObj, T), dot(nObj, B), dot(nObj, n)));

            half edge = saturate(IN.color.r * _Wear * (0.55 + col.r * 6.0));
            half open = IN.color.g;
            half3 albedo = col.rgb * _Tint.rgb;
            albedo = lerp(albedo, _WearColor.rgb, edge);
            albedo *= lerp(1.0, open, _Cavity);
            o.Albedo = albedo;
            o.Metallic = saturate(mask.r * _Metal);
            o.Smoothness = saturate(mask.a * _Smooth + edge * 0.2 - (1.0 - open) * 0.2);
            o.Occlusion = mask.g * lerp(1.0, open, 0.8);

            float beat = BeatShape(_BeatTime - IN.color.a * _BeatDelay);
            float e = IN.color.b * _EmitScale * _Glow * (_VeinBase + beat);
            e *= lerp(1.0, _Rune, _IsRune);
            o.Emission = _VeinColor.rgb * e;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
