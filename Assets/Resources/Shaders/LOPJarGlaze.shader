Shader "LOP/JarGlaze"
{
    Properties
    {
        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _ShadowColor ("Shadow Color", Color) = (0.62, 0.64, 0.86, 1)
        _MidThreshold ("Mid Threshold", Range(0, 1)) = 0.45
        _LightThreshold ("Light Threshold", Range(0, 1)) = 0.72
        _Softness ("Softness", Range(0.001, 0.2)) = 0.04
        _RimColor ("Rim Color", Color) = (1, 0.96, 0.88, 1)
        _RimPower ("Rim Power", Range(0.5, 8)) = 3
        _RimStrength ("Rim Strength", Range(0, 1)) = 0.35
        _OutlineWidth ("Outline Width (px)", Range(0, 4)) = 1.5
        _OutlineColor ("Outline Color", Color) = (0.25, 0.2, 0.3, 1)
        [Toggle] _UseRegions ("Use Vertex Regions", Float) = 0
        _SkinColor ("Region Skin", Color) = (0.97, 0.82, 0.68, 1)
        _TopColor ("Region Top", Color) = (1, 1, 1, 1)
        _SleeveColor ("Region Sleeve", Color) = (1, 1, 1, 1)
        _BottomColor ("Region Bottom", Color) = (0.23, 0.2, 0.31, 1)
        _ShoeColor ("Region Shoe", Color) = (1, 1, 1, 1)
        _HairColor ("Region Hair", Color) = (0.29, 0.2, 0.13, 1)
        _TopGrid ("Top Grid Tile (m, 0 = off)", Float) = 0
        _TopGridSpace ("Top Grid In Mesh UV (1 = moves with the object)", Float) = 0
        _SideGrid ("Side Masonry Course (m, 0 = off)", Float) = 0
        //  연출이 렌더러 블록으로 잠깐 씌우는 색(a = 양). 옷 무늬·영역 색과 상관없이 몸 전체를 한 색으로 덮는다.
        _Gloss ("Gloss", Range(0,2)) = 0.8
        [HDR] _Glow ("Glow", Color) = (0,0,0,0)
        _FxTint ("Effect Tint (a = amount)", Color) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        //  SRP 배처: 모든 패스가 같은 재질 버퍼를 본다.
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _ShadowColor;
            half4 _RimColor;
            half4 _OutlineColor;
            half _MidThreshold;
            half _LightThreshold;
            half _Softness;
            half _RimPower;
            half _RimStrength;
            half _OutlineWidth;
            half _UseRegions;
            half4 _SkinColor;
            half4 _TopColor;
            half4 _SleeveColor;
            half4 _BottomColor;
            half4 _ShoeColor;
            half4 _HairColor;
            float _TopGrid;
            float _TopGridSpace;
            float _SideGrid;
            half4 _FxTint;
            half _Gloss;
            half4 _Glow;
        CBUFFER_END

        //  정점 색 빨강 채널 = 옷 영역(0 피부 · 1 윗옷 · 2 소매 끝 · 3 바지 · 4 신발 · 5 머리카락). LookDevRegions와 같은 규칙.
        half3 LOPRegionColor(half code)
        {
            half r = round(code * 5.0h);
            half3 c = _SkinColor.rgb;
            c = r > 0.5h ? _TopColor.rgb : c;
            c = r > 1.5h ? _SleeveColor.rgb : c;
            c = r > 2.5h ? _BottomColor.rgb : c;
            c = r > 3.5h ? _ShoeColor.rgb : c;
            c = r > 4.5h ? _HairColor.rgb : c;
            return c;
        }
        //  윗면 무늬(월드 좌표 타일) — 크기를 가늠할 단서. 타일 하나 + 4칸마다 굵은 줄, 칸마다 밝기를 살짝 엇갈린다.
        //  화면에서 줄이 너무 촘촘해지면(멀면) 그 줄은 흐려 없앤다 — 안 그러면 모아레로 지글거린다.
        half LOPGridLine(float2 p, float width)
        {
            float2 w = fwidth(p);
            float2 d = abs(frac(p - 0.5) - 0.5) / max(w, 1e-4);
            half stroke = 1.0h - saturate(min(d.x, d.y) - width);
            half fade = 1.0h - saturate((max(w.x, w.y) - 0.15) * 4.0);
            return stroke * fade;
        }

        //  격자 좌표: 기본은 월드 xz(땅에 박힌 판). 도는 원판·움직이는 날개는 메시 UV(미터)로 — 월드면 판만 돌고 격자는 멈춰 있다.
        half LOPTopGrid(float3 positionWS, half3 n, float2 meshUV)
        {
            if (_TopGrid <= 0.0) return 1.0h;
            half up = saturate((n.y - 0.6h) * 5.0h);
            float2 p = (_TopGridSpace > 0.5 ? meshUV : positionWS.xz) / _TopGrid;
            float2 cell = floor(p);
            half checker = fmod(abs(cell.x + cell.y), 2.0) < 0.5 ? 0.0h : 1.0h;
            half shade = checker * 0.07h + LOPGridLine(p, 0.6) * 0.14h + LOPGridLine(p * 0.25, 1.2) * 0.2h;
            return 1.0h - shade * up;
        }

        //  옆면 줄눈(돌 쌓은 결) — 가로 줄은 높이마다, 세로 이음은 한 줄씩 엇갈린다. 거대한 민짜 벽에 크기감을 준다.
        half LOPSideGrid(float3 positionWS, half3 n)
        {
            if (_SideGrid <= 0.0) return 1.0h;
            half side = saturate((0.55h - abs(n.y)) * 4.0h);
            float row = positionWS.y / _SideGrid;
            float course = floor(row);
            float along = (abs(n.x) > abs(n.z) ? positionWS.z : positionWS.x) / (_SideGrid * 2.0) + fmod(abs(course), 2.0) * 0.5;
            half block = fmod(abs(course + floor(along)), 3.0) < 0.5 ? 1.0h : 0.0h;
            half shade = LOPGridLine(float2(row, 0.5), 0.8) * 0.2h + LOPGridLine(float2(along, 0.5), 0.8) * 0.14h + block * 0.06h;
            return 1.0h - shade * side;
        }

        //  비치기(스카이다이브): 내 몸보다 위 — 이미 지나간 것 — 을 점 무늬로 비워 내려다보는 시야를 안 가리게 한다.
        //  재질 값이 아니라 전역 값이다(SkydiveSeeThrough가 매 프레임 준다) — 켜지 않은 모드에선 0이라 그대로 그린다.
        //  재질 버퍼 밖에 두어야 SRP 배처가 깨지지 않는다.
        float _LOPSeeThroughOn;
        float _LOPSeeThroughY;

        //  몸 위 2.5 m(머리 위)부터 6 m에 걸쳐 점점 비워 80%까지. 4×4 점 무늬라 정렬 없는 불투명 그대로 그린다.
        //  캐릭터 몸(정점 영역으로 칠하는 재질)은 비우지 않는다 — 남의 몸은 보간이라 실제보다 위에 그려지고,
        //  내 몸도 다이브로 기울면 머리·발이 기준보다 올라가 지워진다. 그림자 패스는 비우지 않는다(그림자는 그대로).
        void LOPSeeThroughClip(float3 positionWS, float4 positionCS)
        {
            if (_LOPSeeThroughOn < 0.5 || _UseRegions > 0.5h) return;
            half hide = saturate((positionWS.y - _LOPSeeThroughY - 2.5) / 6.0) * 0.8h;
            if (hide <= 0.0h) return;
            uint2 p = uint2(positionCS.xy) & 3u;
            static const half bayer[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
            clip((bayer[p.y * 4u + p.x] + 0.5h) / 16.0h - hide);
        }

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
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
            #include "Assets/Shaders/LOP/LOPToonLighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half fog : TEXCOORD3;
                nointerpolation half region : TEXCOORD4;   // 영역 번호는 섞지 않는다 — 섞으면 사이 영역 색이 줄무늬로 낀다
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                o.fog = ComputeFogFactor(p.positionCS.z);
                o.region = i.color.r;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                LOPSeeThroughClip(i.positionWS, i.positionCS);
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                albedo *= _UseRegions > 0.5h ? LOPRegionColor(i.region) : half3(1.0h, 1.0h, 1.0h);
                half3 n = normalize(i.normalWS);
                albedo *= LOPTopGrid(i.positionWS, n, i.uv) * LOPSideGrid(i.positionWS, n);
                albedo = lerp(albedo, _FxTint.rgb, _FxTint.a);
                half3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half3 c = LOPToonShade(i.positionWS, n, v, albedo, _ShadowColor.rgb, _MidThreshold, _LightThreshold,
                                       _Softness, _RimColor.rgb, _RimPower, _RimStrength);
                // 유약 반짝임: 또렷한 하이라이트 하나 + 옆에서 비치는 얇은 띠. 겉면(영역 1)만
                half outer = _UseRegions > 0.5h ? step(0.1h, i.region) * step(i.region, 0.3h) : 1.0h;
                Light ml = GetMainLight();
                half3 hv = normalize(ml.direction + v);
                half sp = smoothstep(0.955h, 0.975h, dot(n, hv)) * 0.85h;
                half3 h2 = normalize(half3(-0.75h, 0.55h, -0.35h) + v);
                sp += smoothstep(0.93h, 0.96h, dot(n, h2)) * 0.28h;
                c += sp * _Gloss * outer;
                c += _Glow.rgb * (0.35h + 0.65h * pow(1.0h - saturate(dot(n, v)), 1.5h));
                return half4(MixFog(c, i.fog), 1.0h);
            }
            ENDHLSL
        }

        //  외곽선: 뒷면을 법선 방향으로 화면 픽셀만큼 밀어 칠한다. 캐릭터 아닌 재질은 이 패스를 끈다.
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

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; half fog : TEXCOORD0; float3 positionWS : TEXCOORD1; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                float4 cs = TransformObjectToHClip(i.positionOS.xyz);
                float3 nWS = TransformObjectToWorldNormal(i.normalOS);
                float2 nCS = mul((float3x3)GetWorldToHClipMatrix(), nWS).xy;
                float len = max(length(nCS), 1e-5);
                cs.xy += nCS / len * (_OutlineWidth * 2.0 / _ScreenParams.xy) * cs.w;
                o.positionCS = cs;
                o.fog = ComputeFogFactor(cs.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                LOPSeeThroughClip(i.positionWS, i.positionCS);
                return half4(MixFog(_OutlineColor.rgb, i.fog), 1.0h);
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
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };
            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                return o;
            }
            //  깊이도 색과 같은 점을 비워야 한다 — 안 그러면 비운 자리 뒤가 깊이에 막혀 구멍으로 보인다.
            half frag(Varyings i) : SV_Target { LOPSeeThroughClip(i.positionWS, i.positionCS); return 0; }
            ENDHLSL
        }
    }
}
