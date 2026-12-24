Shader "IronCrown/Water"
{
    Properties
    {
        _Color ("Water Color", Color) = (0.16, 0.34, 0.46, 1)
        _MainTex ("Detail", 2D) = "white" {}
        _WaveScale ("Wave Scale", Float) = 0.85
        _WaveSpeed ("Wave Speed", Float) = 0.55
        _WaveHeight ("Wave Height", Float) = 0.055
        _Glossiness ("Smoothness", Range(0, 1)) = 0.82
        _Metallic ("Metallic", Range(0, 1)) = 0.0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #pragma target 3.0

        sampler2D _MainTex;
        fixed4 _Color;
        half _WaveScale;
        half _WaveSpeed;
        half _WaveHeight;
        half _Glossiness;
        half _Metallic;

        struct Input
        {
            float2 uv_MainTex;
            float3 worldPos;
            float3 viewDir;
        };

        void vert (inout appdata_full v)
        {
            float3 w = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.0)).xyz;
            float t = _Time.y * _WaveSpeed;
            float wave = sin(w.x * 1.25 + t * 1.15 + sin(w.z * 0.75 + t * 0.45))
                       + 0.55 * sin(w.z * 1.85 - w.x * 0.45 - t * 0.85);
            v.vertex.y += wave * _WaveHeight;
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float t = _Time.y * _WaveSpeed;
            float2 p = IN.worldPos.xz * _WaveScale;
            float wx = sin(p.x * 1.7 + t * 1.3 + sin(p.y * 0.9 + t * 0.4))
                     + 0.5 * sin(p.x * 3.1 - p.y * 1.4 + t * 2.0);
            float wz = cos(p.y * 1.9 + t * 1.1 + sin(p.x * 0.8 - t * 0.5))
                     + 0.5 * cos(p.y * 2.7 + p.x * 1.2 - t * 1.7);
            float3 n = normalize(float3(-wx * 0.16, 1.0, -wz * 0.16));
            float fres = pow(saturate(1.0 - dot(normalize(IN.viewDir), n)), 3.0);
            fixed3 deep = _Color.rgb * 0.86;
            fixed3 shallow = _Color.rgb * 1.52 + fixed3(0.08, 0.15, 0.16);
            fixed3 c = lerp(deep, shallow, saturate(fres * 0.8 + 0.15));
            fixed3 detail = tex2D(_MainTex, IN.worldPos.xz * 0.12
                                         + float2(t * 0.01, -t * 0.008)).rgb;
            c *= lerp(fixed3(1, 1, 1), detail, 0.035);
            float glint = pow(saturate(wx * 0.55 + 0.45), 5.0) * 0.16;
            c += fixed3(0.55, 0.78, 0.82) * glint;
            o.Albedo = c;
            o.Normal = n;
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
            o.Occlusion = 1.0;
            o.Alpha = 1.0;
            o.Emission = c * 0.08;
        }
        ENDCG
    }
    FallBack "Standard"
}
