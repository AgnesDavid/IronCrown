Shader "IronCrown/Overlay"
{
    // 屏幕上的血条 / 选中光环用这个着色器。
    // 故意**不用** GPU 实例化：颜色要逐个变化（血条是红→绿渐变），
    // 而不同版本的 CG 实例化宏并不总是可用（曾在打包时报 UNITY_INSTANCING_BUFFER_ENTRY 未定义）。
    // 覆盖层的绘制量很小（几十个四边形），逐个 DrawMesh + MaterialPropertyBlock 足够。
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Ring ("Ring Mode", Range(0,1)) = 0
        _Solid ("Solid Mode", Range(0,1)) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        ZTest LEqual
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Color;
            float _Ring;
            float _Solid;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 c = _Color;

                if (_Solid > 0.5)
                {
                    // 建筑放置预览：就是一个半透明的实心方块，不做任何形状处理
                    return c;
                }

                if (_Ring > 0.5)
                {
                    // 地面选中光环：UV 半径在 0.72~1.0 之间画一圈
                    float2 d = i.uv - 0.5;
                    float r = length(d) * 2.0;
                    float ring = smoothstep(0.72, 0.86, r) * (1.0 - smoothstep(0.92, 1.0, r));
                    c.a *= ring;
                }
                else
                {
                    // 血条：左右两端各留一点圆角感
                    float edge = smoothstep(0.0, 0.06, i.uv.x) * (1.0 - smoothstep(0.94, 1.0, i.uv.x));
                    c.a *= edge;
                }

                if (c.a < 0.004) discard;
                return c;
            }
            ENDCG
        }
    }

    Fallback Off
}
