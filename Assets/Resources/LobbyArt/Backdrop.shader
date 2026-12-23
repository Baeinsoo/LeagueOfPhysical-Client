Shader "LOP/LobbyBackdrop"
{
    Properties { _MainTex ("Stage", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Opaque" }
        Pass
        {
            Cull Off ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            struct Output { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Output vert(float3 positionOS : POSITION, float2 uv : TEXCOORD0)
            {
                Output o;
                o.positionCS = TransformObjectToHClip(positionOS);
                o.uv = uv;
                return o;
            }
            float4 _Foot;
            float _Podium;
            half4 frag(Output i) : SV_Target
            {
                float2 uv = i.uv;
                uv.y -= _Podium * saturate(min(uv.y / .17, (1 - uv.y) / .44));
                uv.x = .5 + (uv.x - .5) * min(1., _Foot.z / 1.77778);
                half4 stage = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                float2 d = (i.uv - _Foot.xy) * float2(_Foot.z, 1) / _Foot.w;
                float2 cast = (d + float2(.018, .009)) / float2(.17, .035);
                float2 contact = float2(abs(d.x) - .066, d.y + .021) / float2(.053, .012);
                float shade = .53 * exp2(-dot(cast, cast)) + .42 * exp2(-dot(contact, contact));
                stage.rgb *= 1 - shade * float3(.98, .98, .76);
                return stage;
            }
            ENDHLSL
        }
    }
}
