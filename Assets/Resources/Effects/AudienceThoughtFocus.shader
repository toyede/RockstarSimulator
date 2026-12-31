Shader "ContextStage/Effects/Audience Thought Focus"
{
    Properties { _FocusWindow ("Viewport center, amount, age", Vector) = (0.5,0.5,0,0) }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_CameraSortingLayerTexture);
            SAMPLER(sampler_CameraSortingLayerTexture);
            CBUFFER_START(UnityPerMaterial)
                float4 _FocusWindow;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 screenPos : TEXCOORD0;
            };

            Varyings Vert(float3 positionOS : POSITION)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(positionOS);
                output.screenPos = ComputeScreenPos(output.positionCS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.screenPos.xy / input.screenPos.w;
                float2 offset = uv - _FocusWindow.xy;
                float aspect = _ScreenParams.x / max(_ScreenParams.y, 1.0);
                float r = length(offset * float2(aspect, 1.0));
                float weight = saturate(_FocusWindow.z);
                float ripple = sin(r * 21.0 - _FocusWindow.w * 5.5) * exp(-_FocusWindow.w * 2.8);
                float bend = (0.035 * smoothstep(0.08, 1.0, r) +
                    0.017 * ripple * smoothstep(0.025, 0.23, r)) * weight;
                half3 scene = SAMPLE_TEXTURE2D(_CameraSortingLayerTexture,
                    sampler_CameraSortingLayerTexture, saturate(uv - offset * bend)).rgb;
                half grey = dot(scene, half3(0.2126, 0.7152, 0.0722));
                return half4(half3(grey, grey, grey) * lerp(0.70, 0.45, smoothstep(0.1, 1.15, r)), weight);
            }
            ENDHLSL
        }
    }
}
