// 絵を 1 ビット（四角い 1 マス）ずつ表示する（月王の登場演出。BossIntroView.Moon.cs）。
// マスごとに現れる順を決めておき、_Progress（0〜1）が進むと 1 マスずつ現れる。現れたばかりのマスは光る 1 色の四角で、少しすると絵になる
Shader "UltimateShogi/BitReveal"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Progress ("Progress", Range(0, 1)) = 0
        _Cells ("Cells", Vector) = (24, 28, 0, 0)
        _Glow ("Glow", Color) = (0.45, 1, 0.94, 1)
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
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

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Cells;
                half4 _Glow;
                float _Progress;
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
                p = frac(p * float2(0.1031, 0.1030));
                p += dot(p, p.yx + 33.33);
                return frac((p.x + p.y) * p.x * 17.0);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 cell = floor(i.uv * _Cells.xy);
                float2 inCell = frac(i.uv * _Cells.xy);
                // 現れる順：ばらばらに、おおよそ絵の下の端から（盤の上では画面の上から）
                float order = Hash(cell + 7.0) * 0.6 + (cell.y / _Cells.y) * 0.4;
                float age = (_Progress - order * 0.86) / 0.14;
                clip(age);
                half4 flat4 = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, (cell + 0.5) / _Cells.xy, 0);
                half4 art = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, i.uv, 0);
                float settle = saturate(age);
                float2 e = min(inCell, 1.0 - inCell);
                float box = step(0.09 * (1.0 - settle), min(e.x, e.y));  // 現れたばかりのマスは、すき間のある四角
                half4 bit4 = half4(lerp(flat4.rgb, _Glow.rgb, 0.75 * (1.0 - settle)), step(0.35, flat4.a) * box);
                half4 c = settle < 0.8 ? bit4 : art;
                c.rgb = lerp(c.rgb, _Glow.rgb, 0.8 * saturate(1.0 - settle * 3.0));
                c.a *= i.color.a;
                return c;
            }
            ENDHLSL
        }
    }
}
