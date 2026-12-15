// Shader d'effets additifs (halos, rayons de lumière, pluie, poussière). Compatible Built-in et URP.
Shader "Paris1890/FX Additif"
{
    Properties
    {
        _MainTex ("Texture (alpha)", 2D) = "white" {}
        [HDR] _Color ("Couleur", Color) = (1, 1, 1, 1)
        [Toggle] _Billboard ("Face à la caméra (halo)", Float) = 0
        _NearFade ("Fondu près de la caméra (m)", Float) = 1
        _EdgeFade ("Fondu vu de profil (rayons)", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "DisableBatching" = "True" "PreviewType" = "Plane" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            half4 _Color;
            float _Billboard, _NearFade, _EdgeFade;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; float fade : TEXCOORD1; };

            v2f vert (appdata v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                v2f o;
                float3 wpos;
                if (_Billboard > 0.5)
                {
                    float3 center = mul(unity_ObjectToWorld, float4(0, 0, 0, 1)).xyz;
                    float sx = length(unity_ObjectToWorld._m00_m10_m20);
                    float sy = length(unity_ObjectToWorld._m01_m11_m21);
                    float3 right = UNITY_MATRIX_V[0].xyz;
                    float3 up = UNITY_MATRIX_V[1].xyz;
                    wpos = center + right * v.vertex.x * sx + up * v.vertex.y * sy;
                }
                else
                {
                    wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                }
                o.pos = mul(UNITY_MATRIX_VP, float4(wpos, 1));
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color;
                o.fade = saturate(distance(_WorldSpaceCameraPos, wpos) / max(_NearFade, 0.001));
                if (_EdgeFade > 0.001)
                {
                    float3 n = UnityObjectToWorldNormal(v.normal);
                    float3 viewDir = normalize(_WorldSpaceCameraPos - wpos);
                    float facing = abs(dot(normalize(n + 1e-5), viewDir));
                    o.fade *= lerp(1, facing * facing, _EdgeFade);
                }
                return o;
            }

            half4 frag (v2f i) : SV_Target
            {
                half4 t = tex2D(_MainTex, i.uv);
                half4 c = _Color * i.color;
                c.a *= t.a * i.fade;
                return c;
            }
            ENDCG
        }
    }
}
