// 넉백 바닥 조준 표시(조준선·터짐 고리·대상 고리)용 반투명 단색.
// 스텐실 비트 8은 URP가 사용자 몫으로 남긴 아래 4비트(0x0F) 안이다 — 위 비트는 디퍼드 재질 표시가 쓴다.
// 겹친 조각이 두 번 섞여 진해지지 않게 스텐실로 한 픽셀에 한 번만 칠한다 — 산탄 세 줄이 발밑에서 겹쳐도 한 겹 색이다.
Shader "LOP/KnockbackAimDecal"
{
    Properties
    {
        [MainColor] _BaseColor ("Color", Color) = (1, 1, 1, 0.45)
        _StencilBit ("Stencil Bit", Int) = 8
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "AimDecal"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Stencil
            {
                Ref [_StencilBit]
                ReadMask [_StencilBit]
                WriteMask [_StencilBit]
                Comp NotEqual
                Pass Replace
            }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                return _BaseColor;
            }
            ENDHLSL
        }
    }
}
