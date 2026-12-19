// GPU vertex-animation (VAT) shader for IronCrown HD units.
// Mesh uv1.x carries the normalized vertex index; xy of _AnimTex are baked
// root-local positions for each animation row.  Per-instance _Anim is
// (rowA, rowB, blend, 0); _Tint is the cloth team colour.
Shader "IronCrown/VatUnit"
{
    Properties
    {
        _MainTex ("Albedo", 2D) = "white" {}
        _Color ("Base Color", Color) = (1,1,1,1)
        _AnimTex ("Animation", 2D) = "black" {}
        _FrameCount ("Animation Rows", Float) = 60
        _UseTint ("Use Team Tint", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Lambert vertex:vert addshadow fullforwardshadows
        #pragma target 3.5
        #pragma multi_compile_instancing

        sampler2D _MainTex;
        sampler2D _AnimTex;
        float _FrameCount;
        fixed4 _Color;
        float _UseTint;

        UNITY_INSTANCING_BUFFER_START(Props)
            UNITY_DEFINE_INSTANCED_PROP(float4, _Anim)
            UNITY_DEFINE_INSTANCED_PROP(float4, _Tint)
        UNITY_INSTANCING_BUFFER_END(Props)

        struct Input
        {
            float2 uv_MainTex;
            float4 tint;
        };

        void vert (inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            UNITY_SETUP_INSTANCE_ID(v);

            float4 anim = UNITY_ACCESS_INSTANCED_PROP(Props, _Anim);
            float u = v.texcoord1.x;
            float rowA = anim.x;
            float rowB = anim.y;
            float2 uvA = float2(u, (rowA + 0.5) / _FrameCount);
            float2 uvB = float2(u, (rowB + 0.5) / _FrameCount);
            float3 pa = tex2Dlod(_AnimTex, float4(uvA, 0, 0)).xyz;
            float3 pb = tex2Dlod(_AnimTex, float4(uvB, 0, 0)).xyz;
            v.vertex.xyz = lerp(pa, pb, anim.z);

            float4 tint = UNITY_ACCESS_INSTANCED_PROP(Props, _Tint);
            o.tint = lerp(float4(1, 1, 1, 1), tint, _UseTint);
        }

        void surf (Input IN, inout SurfaceOutput o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            o.Albedo = c.rgb * IN.tint.rgb;
            o.Alpha = c.a;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
