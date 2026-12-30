// ゆらめく闇の炎（大魔王の登場演出。BossIntroView.Fortress.cs）。四角い絵 1 枚を、下から立ちのぼる炎にする。
// _Power：炎の勢い（0 = 消えている・1 = 最大）／_Clock：時刻（秒。対局の時間の速さに合わせてスクリプトから渡す）／絵の色のアルファ：全体の濃さ
Shader "UltimateShogi/DarkFlame"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Power ("Power", Range(0, 1)) = 0
        _Clock ("Clock", Float) = 0
        _Deep ("Deep", Color) = (0.05, 0.01, 0.12, 1)
        _Mid ("Mid", Color) = (0.35, 0.06, 0.72, 1)
        _Core ("Core", Color) = (0.93, 0.76, 1, 1)
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "RenderPipeline" = "UniversalPipeline"
        }

        Cull Off
        ZWrite Off
        ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha

        // LightMode を付けない（WhiteSilhouette と同じ）
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Deep;
                half4 _Mid;
                half4 _Core;
                float _Power;
                float _Clock;
            CBUFFER_END

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                o.color = v.color * unity_SpriteColor;
                return o;
            }

            float Hash(float2 p)
            {
                float3 q = frac(float3(p.xyx) * 0.1031);
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            float Fbm(float2 p)
            {
                return Noise(p) * 0.5 + Noise(p * 2.03 + 17.1) * 0.27 + Noise(p * 4.1 + 5.3) * 0.15 + Noise(p * 8.3 + 9.7) * 0.08;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float x = i.uv.x * 2.0 - 1.0;
                float y = i.uv.y - 0.1 * x * x;                              // 足もとは丸い（盤の上の円の手前の縁）
                float t = _Clock;
                float sway = (Noise(float2(x * 1.6 + 3.0, y * 2.2 - t * 1.5)) - 0.5) * 0.55 * saturate(y * 2.0);
                float xs = x + sway;
                float n = Fbm(float2(xs * 4.2, y * 2.4 - t * 2.3) + 40.0);
                float tongue = Noise(float2(xs * 5.5, t * 0.9) + 80.0);      // 炎の舌ごとの高さの違い
                float reach = (0.45 + 0.6 * tongue) * _Power + 0.02;
                float d = n * 1.15 + 0.42 - (y / reach) * 0.82 - pow(abs(xs), 3.0) * 1.1;
                d *= smoothstep(0.0, 0.15, y);
                d -= (1.0 - _Power) * 0.35;
                half a = smoothstep(0.16, 0.36, d);
                half3 c = lerp(_Deep.rgb, _Mid.rgb, smoothstep(0.24, 0.55, d));
                c = lerp(c, _Core.rgb, smoothstep(0.66, 1.02, d));
                return half4(c, a * i.color.a);
            }
            ENDHLSL
        }
    }
}
