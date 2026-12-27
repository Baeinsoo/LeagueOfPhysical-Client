Shader "LOP/JarFx"
{
  Properties { [MainTexture] _BaseMap("Map",2D)="white"{} [MainColor][HDR] _BaseColor("Color",Color)=(1,1,1,1) _Dst("Dst",Float)=10 _Cull("Cull",Float)=0 _Erode("Erode",Float)=0 }
  SubShader { Tags{"RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent"}
    Pass { Blend SrcAlpha [_Dst] ZWrite Off Cull [_Cull]
      HLSLPROGRAM
      #pragma vertex vert
      #pragma fragment frag
      #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
      CBUFFER_START(UnityPerMaterial) float4 _BaseMap_ST; half4 _BaseColor; float _Dst; float _Cull; float _Erode; CBUFFER_END
      TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
      struct A{float4 p:POSITION;float2 uv:TEXCOORD0;half4 c:COLOR;}; struct V{float4 p:SV_POSITION;float2 uv:TEXCOORD0;half4 c:COLOR;};
      V vert(A i){V o;o.p=TransformObjectToHClip(i.p.xyz);o.uv=TRANSFORM_TEX(i.uv,_BaseMap);o.c=i.c;return o;}
      half4 frag(V i):SV_Target{half4 t=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv);half k=(1-i.c.a)*.95;t.a=lerp(t.a*i.c.a,smoothstep(k,k+.16,t.a),_Erode);return half4(t.rgb*_BaseColor.rgb*i.c.rgb,t.a*_BaseColor.a);}
      ENDHLSL } }
}
