Shader "Hand AR/Surface Effect"
{
    Properties
    {
        _Tint("Color", Color) = (1, 1, 1, 1)
        _Progress("Progress", Range(0, 1)) = 0
        _Burst("Burst", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+10" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                half _Progress;
                half _Burst;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Interpolators
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Interpolators Vert(Attributes input)
            {
                Interpolators output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Interpolators input) : SV_Target
            {
                float2 offset = input.uv * 2.0 - 1.0;
                half radius = length(offset);
                half shadow = 1.0 - smoothstep(0.08, 0.94, radius);
                half ring = 1.0 - smoothstep(0.035, 0.16, abs(radius - lerp(0.28, 0.81, _Progress)));
                half core = (1.0 - smoothstep(0.06, 0.61, radius)) * (1.0 - smoothstep(0.05, 0.42, _Progress));
                half angle = atan2(offset.y, offset.x + 0.00001);
                half sparks = smoothstep(0.88, 0.996, cos(angle * 9.0 + cos(angle * 4.0))) *
                    smoothstep(0.22, 0.49, radius) * (1.0 - smoothstep(0.61, 0.99, radius));
                half burst = saturate(ring * 0.72 + core + sparks * 0.48) * (1.0 - _Progress);
                half3 color = lerp(_Tint.rgb, lerp(_Tint.rgb, half3(1, 0.94, 0.73), core), _Burst);
                return half4(color, _Tint.a * lerp(shadow * shadow, burst, _Burst));
            }
            ENDHLSL
        }
    }
}
