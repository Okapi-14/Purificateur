// Greybox shader: world-space triplanar grid (1 m thin lines, 4 m thick lines).
// Lets you read distances and speed without any texture asset.
Shader "Purificateur/Greybox"
{
    Properties
    {
        _Color ("Color", Color) = (0.6, 0.6, 0.6, 1)
        _LineColor ("Line Color (alpha = strength)", Color) = (0, 0, 0, 0.35)
        _Glossiness ("Smoothness", Range(0, 1)) = 0.1
        _Metallic ("Metallic", Range(0, 1)) = 0
        [HDR] _Emission ("Emission", Color) = (0, 0, 0, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0

        struct Input
        {
            float3 worldPos;
            float3 worldNormal;
        };

        fixed4 _Color;
        fixed4 _LineColor;
        half _Glossiness;
        half _Metallic;
        fixed4 _Emission;

        float GridLine(float2 p, float scale, float width)
        {
            float2 q = p / scale;
            float2 g = abs(frac(q - 0.5) - 0.5) * scale;
            float2 fw = max(fwidth(p), 1e-4);
            float2 l = 1.0 - saturate((g - width * 0.5) / fw);
            return max(l.x, l.y);
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float3 n = abs(IN.worldNormal);
            float3 p = IN.worldPos;
            float2 uv = (n.y > n.x && n.y > n.z) ? p.xz : ((n.x > n.z) ? p.zy : p.xy);
            float l1 = GridLine(uv, 1.0, 0.015);
            float l4 = GridLine(uv, 4.0, 0.05);
            float l = max(l1 * 0.45, l4);
            o.Albedo = lerp(_Color.rgb, _LineColor.rgb, l * _LineColor.a);
            o.Smoothness = _Glossiness;
            o.Metallic = _Metallic;
            o.Emission = _Emission.rgb;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
