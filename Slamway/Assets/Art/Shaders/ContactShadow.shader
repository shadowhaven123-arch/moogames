// The dark patch under a car, where hardly any light gets in. Multiplies whatever is below it.
Shader "Slamway/ContactShadow"
{
    Properties
    {
        _Strength ("Strength", Range(0, 1)) = .8
        _Size ("Width, length, softness in metres", Vector) = (2.8, 5.4, .8, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-60" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Cull Off ZWrite Off Offset -2, -2
        Blend DstColor Zero
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _Size;
            half _Strength;
            CBUFFER_END
            struct A { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 position : SV_POSITION; float2 at : TEXCOORD0; };

            V Vert(A i)
            {
                V o;
                o.position = TransformObjectToHClip(i.vertex.xyz);
                o.at = (i.uv - .5) * _Size.xy;
                return o;
            }

            half4 Frag(V i) : SV_Target
            {
                // Distance from the edge of a rounded box, faded over the softness.
                float2 q = abs(i.at) - (_Size.xy * .5 - _Size.z * 1.6);
                float d = length(max(q, 0)) + min(max(q.x, q.y), 0);
                half dark = 1 - smoothstep(-_Size.z * .6, _Size.z * 1.5, d);
                return half4((1 - dark * _Strength).xxx, 1);
            }
            ENDHLSL
        }
    }
}
