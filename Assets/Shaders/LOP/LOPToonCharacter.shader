//  선수 캐릭터 전용 툰(ADR-0023): 그늘은 제 색을 진하게, 경계는 부드럽게, 외곽선은 제 색을 어둡게 한 얇은 선.
//  소품·맵은 LOP/Toon을 그대로 쓴다. 연출이 렌더러 블록으로 넣는 값(_BaseColor·_Rim*·_FxTint·_FaceMap_ST·영역 색)은 이름을 LOP/Toon·LOP/ToonDecal과 같게 둔다.
Shader "LOP/ToonCharacter"
{
    Properties
    {
        [MainTexture] _BaseMap ("Detail (tinted) / Fixed Color", 2D) = "white" {}
        [NoScaleOffset] _RegionMask ("Region Mask (R skin, G top or hair, B bottom)", 2D) = "black" {}
        [Toggle] _HairInGreen ("Green Is Hair", Float) = 0
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        [Toggle] _UseFace ("Draw Face", Float) = 0
        _FaceMap ("Face Atlas (this cell draws the mouth)", 2D) = "black" {}
        [HideInInspector] _FaceEyes_ST ("Cell For The Eyes", Vector) = (0.3333333, 0.3333333, 0, 0.6666667)
        [HideInInspector] _EyeMove ("Eye Scale, Gap, Up, Mouth Border", Vector) = (0, 0, 0, 0.2725)
        [HideInInspector] _MouthMove ("Mouth Scale, -, Up, -", Vector) = (0, 0, 0, 0)
        [NoScaleOffset] _FaceMask ("Face Atlas Mask (R skin, G hair and brows)", 2D) = "black" {}
        _SkinColor ("Skin", Color) = (0.988, 0.729, 0.604, 1)
        _TopColor ("Top", Color) = (1, 1, 1, 1)
        _BottomColor ("Bottom", Color) = (1, 1, 1, 1)
        _HairColor ("Hair", Color) = (1, 1, 1, 1)
        _OwnSkinColor ("Painted Skin", Color) = (0.988, 0.729, 0.604, 1)
        _OwnTopColor ("Painted Top", Color) = (1, 1, 1, 1)
        _OwnBottomColor ("Painted Bottom", Color) = (1, 1, 1, 1)
        _OwnHairColor ("Painted Hair", Color) = (1, 1, 1, 1)
        _ShadowSkip ("Ignore Shadows Cast Within (m)", Range(0, 2)) = 0.9
        _ShadeDepth ("Shade Depth", Range(0, 1)) = 0.8
        _Threshold ("Shade Threshold", Range(0, 1)) = 0.48
        _Softness ("Shade Softness", Range(0.001, 0.4)) = 0.09
        _Smooth ("Gradient Mix", Range(0, 1)) = 0.5
        _Ambient ("Ambient", Range(0, 1)) = 0.3
        _RimColor ("Rim Color", Color) = (1, 0.96, 0.88, 1)
        _RimPower ("Rim Power", Range(0.5, 8)) = 2.8
        _RimStrength ("Rim Strength", Range(0, 1)) = 0.26
        _Gloss ("Gloss", Range(0, 1)) = 0.03
        _GlossPower ("Gloss Power", Range(1, 128)) = 18
        _OutlineWidth ("Outline Width (px at 1080)", Range(0, 4)) = 1.6
        _OutlineInset ("Outline Inset (m)", Range(0, 0.05)) = 0.012
        _FxTint ("Effect Tint (a = amount)", Color) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _FaceMap_ST;
            float4 _FaceEyes_ST;
            float4 _EyeMove;
            float4 _MouthMove;
            half4 _BaseColor;
            half4 _SkinColor;
            half4 _TopColor;
            half4 _BottomColor;
            half4 _HairColor;
            half4 _OwnSkinColor;
            half4 _OwnTopColor;
            half4 _OwnBottomColor;
            half4 _OwnHairColor;
            half4 _RimColor;
            half4 _FxTint;
            half _HairInGreen;
            half _ShadowSkip;
            half _UseFace;
            half _ShadeDepth;
            half _Threshold;
            half _Softness;
            half _Smooth;
            half _Ambient;
            half _RimPower;
            half _RimStrength;
            half _Gloss;
            half _GlossPower;
            half _OutlineWidth;
            half _OutlineInset;
        CBUFFER_END
        TEXTURE2D(_BaseMap);    SAMPLER(sampler_BaseMap);
        TEXTURE2D(_RegionMask); SAMPLER(sampler_RegionMask);
        TEXTURE2D(_FaceMap);    SAMPLER(sampler_FaceMap);
        TEXTURE2D(_FaceMask);   SAMPLER(sampler_FaceMask);

        //  그림에 칠해진 색(own)을 고른 색(want)으로 바꿀 때 더할 값. 고르지 않았으면(want = own) 0이라 그림 그대로다.
        //  밝아지는 채널은 그 자리 밝기만큼 더하고, 어두워지는 채널은 같은 비율로 줄인다 — 더하기만 하면 어두운 색에서 색이 뒤집힌다.
        half3 Swap(half3 base, half3 own, half3 want)
        {
            const half3 luma = half3(0.2126h, 0.7152h, 0.0722h);
            //  어두운 그림의 하이라이트는 바탕보다 몇 배 밝다 — 그대로 곱하면 밝은 색이 흰색을 넘어 타므로, 고른 색이 흰색에 닿는 데서 멈춘다.
            half gain = min(dot(base, luma) / max(dot(own, luma), 0.01h), 1.0h / max(max(want.r, max(want.g, want.b)), 0.01h));
            half3 up = min((want - own) * gain, max(1.0h - base, 0.0h));
            half3 down = base * (want / max(own, 0.001h) - 1.0h);
            return want > own ? up : down;
        }

        //  구역이 칠해진 곳(살·머리·윗옷·바지)만 색을 바꾸고, 아닌 곳(줄무늬·배지·신발·눈)은 그림에 적힌 색 그대로.
        half3 CharacterAlbedo(float2 uv)
        {
            half3 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb;
            half3 w = SAMPLE_TEXTURE2D(_RegionMask, sampler_RegionMask, uv).rgb;
            half3 green = lerp(Swap(base, _OwnTopColor.rgb, _TopColor.rgb), Swap(base, _OwnHairColor.rgb, _HairColor.rgb), _HairInGreen);
            half3 color = base + w.r * Swap(base, _OwnSkinColor.rgb, _SkinColor.rgb) + w.g * green
                               + w.b * Swap(base, _OwnBottomColor.rgb, _BottomColor.rgb);
            return color * _BaseColor.rgb;
        }

        //  멀리서도 눈이 보이게 얼굴은 두 단계 또렷한 밉을 읽는다 — 제 밉이면 눈동자가 살색에 섞여 사라진다.
        #define FACE_SHARPEN 0.25

        //  얼굴 그림판의 한 칸. 칸 경계에서 작은 밉이 섞이지 않게 기울기는 얼굴 좌표로 잰다.
        half4 SampleFace(float2 f, float2 at, float4 st, out half2 mask)
        {
            float2 uv = saturate(at) * st.xy + st.zw;
            float2 dx = ddx(f) * st.xy * FACE_SHARPEN;
            float2 dy = ddy(f) * st.xy * FACE_SHARPEN;
            mask = SAMPLE_TEXTURE2D_GRAD(_FaceMask, sampler_FaceMask, uv, dx, dy).rg;
            return SAMPLE_TEXTURE2D_GRAD(_FaceMap, sampler_FaceMap, uv, dx, dy);
        }
        //  얼굴형의 눈·입 항목(ChibiFacePlacement)만큼 그림을 읽을 자리를 옮긴다. 돌려주는 값이 0이면 그 자리엔 그림이 없다.
        //  눈은 눈마다 제 가운데에서 커지고, 볼의 홍조는 눈을 따라간다. 홍조는 눈과 입의 경계에 걸쳐 있어 얼굴 옆쪽의 경계만 낮다.
        half PlaceFace(float2 f, out float2 at, out float4 st)
        {
            float side = f.x < 0.5 ? -1.0 : 1.0;
            float2 eye = f + (f - float2(0.5 + side * 0.205, 0.4)) * _EyeMove.x - float2(side * _EyeMove.y, _EyeMove.z);
            float2 mouth = f + (f - float2(0.5, 0.22)) * _MouthMove.x - float2(0.0, _MouthMove.z);
            bool onEye = abs(eye.x - 0.5) > 0.2 ? eye.y > 0.235 : f.y > _EyeMove.w;
            bool empty = onEye ? (eye.x - 0.5) * side < 0.0
                               : mouth.y > (abs(mouth.x - 0.5) > 0.2 ? 0.235 : 0.2725);
            at = onEye ? eye : mouth;
            st = onEye ? _FaceEyes_ST : _FaceMap_ST;
            return empty ? 0.0h : 1.0h;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardToon"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 faceUV : TEXCOORD1; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float4 uv : TEXCOORD2;
                half fog : TEXCOORD3;
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = float4(TRANSFORM_TEX(i.uv, _BaseMap), i.faceUV);
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 albedo = CharacterAlbedo(i.uv.xy);
                albedo = lerp(albedo, _FxTint.rgb, _FxTint.a);

                //  표정: 얼굴 앞에서 본 좌표(둘째 UV)가 0~1인 곳에만 표정 칸을 얹는다. 칠(_FxTint) 위에 남아 표정이 보인다.
                //  칸 경계를 넘나들지 않게 밉 단계는 칸으로 옮기기 전 좌표로 정한다.
                //  얼굴 위쪽(눈)과 아래쪽(입)은 칸을 따로 고른다 — 웃는 입 그대로 눈만 깜박인다. 표정 그림은 이 경계에 걸치지 않게 그린다.
                float2 f = i.uv.zw;
                float2 at;
                float4 cell;
                half drawn = PlaceFace(f, at, cell);
                half2 faceMask;
                half4 face = SampleFace(f, at, cell, faceMask);
                half3 faceColor = face.rgb + faceMask.r * Swap(face.rgb, _OwnSkinColor.rgb, _SkinColor.rgb)
                                           + faceMask.g * Swap(face.rgb, _OwnHairColor.rgb, _HairColor.rgb);
                half inside = (f.x > 0.0 && f.x < 1.0 && f.y > 0.0 && f.y < 1.0) ? _UseFace * drawn : 0.0h;
                albedo = lerp(albedo, faceColor * _BaseColor.rgb, face.a * inside);

                half3 n = normalize(i.normalWS);
                half3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                //  큰 머리가 제 몸에, 앞머리가 제 얼굴에 드리우는 그림자는 지저분하다 — 해 쪽으로 옮긴 자리에서 재서 남이 만든 그림자만 받는다.
                Light light = GetMainLight();
                light.shadowAttenuation = GetMainLight(TransformWorldToShadowCoord(i.positionWS + light.direction * _ShadowSkip)).shadowAttenuation;
                half ndl = dot(n, light.direction) * 0.5h + 0.5h;
                half lit = ndl * lerp(0.35h, 1.0h, light.shadowAttenuation);

                //  그늘 색 = 제 색에서 옅은 성분을 뺀 진한 색(살은 붉게, 파랑은 짙은 파랑). 회색·흰색은 아주 옅은 보라로 떨어진다.
                half peak = max(max(albedo.r, albedo.g), max(albedo.b, 0.02h));
                half3 self = pow(max(albedo / peak, 0.02h), 0.55h);
                half3 shade = lerp(half3(1.0h, 1.0h, 1.0h), self * half3(0.93h, 0.92h, 1.0h), _ShadeDepth) * 0.8h;
                half band = smoothstep(_Threshold - _Softness, _Threshold + _Softness, lit);
                half grad = smoothstep(0.12h, 0.88h, lit);
                half3 color = albedo * lerp(shade, half3(1.0h, 1.0h, 1.0h), lerp(band, grad, _Smooth)) * light.color;
                color += albedo * SampleSH(n) * _Ambient;

                half rim = pow(1.0h - saturate(dot(n, v)), _RimPower);
                color += _RimColor.rgb * rim * _RimStrength * smoothstep(0.3h, 0.8h, lit);
                half gloss = pow(saturate(dot(n, normalize(v + light.direction))), _GlossPower);
                color += gloss * _Gloss * light.shadowAttenuation;
                return half4(MixFog(color, i.fog), 1.0h);
            }
            ENDHLSL
        }

        //  외곽선: 뒷면을 화면 픽셀만큼 밀어 칠하고, 몸 안쪽으로 조금 물려 깊이를 준다.
        //  물리지 않으면 머리 다발 사이 얕은 골마다 선이 점선처럼 끊겨 나온다 — 바깥 윤곽과 크게 겹친 곳에만 남긴다.
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half fog : TEXCOORD1; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(i.positionOS.xyz);
                float4 cs = TransformWorldToHClip(ws);
                float2 n = mul((float3x3)GetWorldToHClipMatrix(), TransformObjectToWorldNormal(i.normalOS)).xy;
                n.x *= _ScreenParams.x / _ScreenParams.y;   // 화면 비율을 풀어 어느 방향이든 같은 굵기
                n /= max(length(n), 1e-5);
                float px = max(_OutlineWidth * _ScreenParams.y / 1080.0, 1.0);   // 해상도가 달라도 화면에서 같은 굵기
                float w = cs.w;
                cs.xy += n * px * 2.0 / _ScreenParams.xy * w;

                float3 away = -GetWorldSpaceNormalizeViewDir(ws);
                float4 pushed = TransformWorldToHClip(ws + away * _OutlineInset);
                cs.z = pushed.z / pushed.w * w;
                o.positionCS = cs;
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                o.fog = ComputeFogFactor(cs.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                clip(_OutlineWidth - 0.01h);
                half3 a = lerp(CharacterAlbedo(i.uv), _FxTint.rgb, _FxTint.a);
                return half4(MixFog(a * a * 0.42h, i.fog), 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };

            float4 vert(Attributes i) : SV_POSITION
            {
                float3 ws = TransformObjectToWorld(i.positionOS.xyz);
                float3 nws = TransformObjectToWorldNormal(i.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 ld = normalize(_LightPosition - ws);
            #else
                float3 ld = _LightDirection;
            #endif
                float4 p = TransformWorldToHClip(ApplyShadowBias(ws, nws, ld));
            #if UNITY_REVERSED_Z
                p.z = min(p.z, UNITY_NEAR_CLIP_VALUE);
            #else
                p.z = max(p.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                return p;
            }

            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
