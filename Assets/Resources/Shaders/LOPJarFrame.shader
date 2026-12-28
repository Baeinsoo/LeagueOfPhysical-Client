// 글자판 테두리 — 남은 시간만큼 금빛이 남는다. uv는 0~1, _Size는 판 크기(m)
Shader "LOP/JarFrame"
{
  Properties { _Size("Size",Vector)=(1,.4,.09,.03) _Fill("Fill",Range(0,1))=1 [HDR]_On("On",Color)=(1.6,1.1,.3,1) _Off("Off",Color)=(.18,.14,.2,1) _Plate("Plate",Color)=(.05,.035,.08,1) _Flash("Flash",Range(0,1))=0 }
  SubShader { Tags{"RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20"}
    Pass { Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Back
      HLSLPROGRAM
      #pragma vertex vert
      #pragma fragment frag
      #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
      CBUFFER_START(UnityPerMaterial) float4 _Size; float _Fill; half4 _On; half4 _Off; half4 _Plate; float _Flash; CBUFFER_END
      struct A{float4 p:POSITION;float2 uv:TEXCOORD0;}; struct V{float4 p:SV_POSITION;float2 uv:TEXCOORD0;};
      V vert(A i){V o;o.p=TransformObjectToHClip(i.p.xyz);o.uv=i.uv;return o;}
      half4 frag(V i):SV_Target{
        float2 h=_Size.xy*.5,q=(i.uv-.5)*_Size.xy; float2 d=abs(q)-h+_Size.z; float s=length(max(d,0))+min(max(d.x,d.y),0)-_Size.z;
        float aa=max(fwidth(s),1e-4); float a=saturate(-s/aa); float edge=saturate((s+_Size.w)/aa);
        // 아래 가운데에서 시작해 양쪽으로 줄어든다(위쪽이 마지막까지 남지 않게 대칭)
        float ang=abs(atan2(q.x/h.x,q.y/h.y))/3.14159; float on=step(ang,_Fill);
        half3 c=lerp(_Plate.rgb,lerp(_Off.rgb,_On.rgb,on),edge); c=lerp(c,half3(1,1,1),_Flash*edge);
        return half4(c,a);}
      ENDHLSL } }
}
