Shader "Hand AR/Recall Beam"
{
    Properties
    {
        [HDR] _Tint("Beam Color", Color) = (1, 0.08, 0.018, 1)
        _Intensity("Intensity", Range(0, 4)) = 1.6
        _FlowSpeed("Flow Speed", Float) = 5
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+25" "RenderType" = "Transparent" }

        Pass
        {
            Name "RecallBeam"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex BeamVertex
            #pragma fragment BeamFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float _Intensity;
                float _FlowSpeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings BeamVertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 BeamFragment(Varyings input) : SV_Target
            {
                float across = abs(input.uv.y * 2.0 - 1.0);
                float glow = 1.0 - smoothstep(0.13, 1.0, across);
                float core = 1.0 - smoothstep(0.05, 0.24, across);
                float flow = 0.65 + 0.35 * sin((input.uv.x * 5.0 - _Time.y * _FlowSpeed) * 6.283185);
                float ends = smoothstep(0.0, 0.065, input.uv.x) *
                    (1.0 - smoothstep(0.97, 1.0, input.uv.x));
                half3 color = _Tint.rgb * glow * glow * flow + half3(1.0, 0.58, 0.33) * core;
                return half4(color * ends * _Intensity * _Tint.a, 0.0);
            }
            ENDHLSL
        }
    }
}
