Shader "IronCrown/Shore"
{
    Properties
    {
        _GrassTex ("Grass", 2D) = "white" {}
        _MudTex ("Mud", 2D) = "white" {}
        _GrassColor ("Grass Tint", Color) = (0.98, 1.04, 0.92, 1)
        _MudColor ("Mud Tint", Color) = (0.92, 0.94, 0.90, 1)
        _WaterColor ("Water Tint", Color) = (0.33, 0.63, 0.76, 1)
        _Glossiness ("Smoothness", Range(0, 1)) = 0.18
        _Metallic ("Metallic", Range(0, 1)) = 0.0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0

        sampler2D _GrassTex;
        sampler2D _MudTex;
        fixed4 _GrassColor;
        fixed4 _MudColor;
        fixed4 _WaterColor;
        half _Glossiness;
        half _Metallic;

        struct Input
        {
            float3 worldPos;
            float4 color : COLOR;
        };

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float t = saturate(IN.color.r);
            float2 uv = IN.worldPos.xz * 0.5;
            fixed3 g = tex2D(_GrassTex, uv).rgb * _GrassColor.rgb;
            fixed3 mud = tex2D(_MudTex, uv).rgb * _MudColor.rgb;
            fixed3 c = lerp(g, mud, smoothstep(0.05, 0.48, t));
            c = lerp(c, _WaterColor.rgb, smoothstep(0.78, 1.0, t) * 0.75);
            o.Albedo = c;
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
            o.Occlusion = 1.0;
            o.Alpha = 1.0;
        }
        ENDCG
    }
    FallBack "Standard"
}
