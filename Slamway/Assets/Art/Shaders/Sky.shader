Shader "Slamway/Sky"
{
    Properties
    {
        [HDR] _Zenith ("Overhead", Color) = (.2, .4, .7, 1)
        [HDR] _Horizon ("Horizon", Color) = (.7, .8, .9, 1)
        [HDR] _CloudLight ("Cloud lit side", Color) = (1, 1, 1, 1)
        [HDR] _CloudShade ("Cloud shaded side", Color) = (.5, .55, .6, 1)
        [HDR] _SunColor ("Sun", Color) = (10, 9, 8, 1)
        _SunSize ("Sun size", Float) = .009
        _SunDirection ("Sun direction", Vector) = (0, 1, 0, 0)
        _Clouds ("Cloud cover", Range(0, 1)) = .4
        _Stars ("Stars", Range(0, 1)) = 0
        _Noise ("Cloud noise", 2D) = "grey" {}
        _Drift ("Cloud drift", Float) = .0012
    }
    SubShader
    {
        Tags { "RenderType" = "Background" "Queue" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Noise); SAMPLER(sampler_Noise);
            CBUFFER_START(UnityPerMaterial)
            half4 _Zenith, _Horizon, _CloudLight, _CloudShade, _SunColor;
            float4 _SunDirection, _Noise_ST;
            float _SunSize, _Clouds, _Stars, _Drift;
            CBUFFER_END
            struct V { float4 position : SV_POSITION; float3 ray : TEXCOORD0; };

            V Vert(float4 vertex : POSITION)
            {
                V o;
                o.position = TransformObjectToHClip(vertex.xyz);
                o.ray = vertex.xyz;
                return o;
            }

            float Hash(float3 p) { p = frac(p * .1031); p += dot(p, p.yzx + 33.33); return frac((p.x + p.y) * p.z); }

            float Density(float2 uv, float time)
            {
                float4 a = SAMPLE_TEXTURE2D_LOD(_Noise, sampler_Noise, uv * .11 + time, 0);
                float4 b = SAMPLE_TEXTURE2D_LOD(_Noise, sampler_Noise, uv * .37 + time * 2.1, 0);
                float4 c = SAMPLE_TEXTURE2D_LOD(_Noise, sampler_Noise, uv * 1.3 - time, 0);
                float d = a.r * .58 + b.g * .28 + c.b * .14;
                return saturate((d - lerp(.68, .30, _Clouds)) * 4.2);
            }

            half4 Frag(V i) : SV_Target
            {
                float3 ray = normalize(i.ray), sun = normalize(_SunDirection.xyz);
                float up = saturate(ray.y);
                half3 colour = lerp(_Horizon.rgb, _Zenith.rgb, pow(up, .52));
                float toSun = saturate(dot(ray, sun));
                half3 sunTint = _SunColor.rgb / max(.001, max(_SunColor.r, max(_SunColor.g, _SunColor.b)));
                float strength = saturate(_SunColor.r * .08);
                colour += sunTint * (pow(toSun, 6) * .16 + pow(toSun, 60) * .35) * strength;

                if (_Stars > 0 && ray.y > 0)
                {
                    float3 grid = ray * 190;
                    float star = Hash(floor(grid));
                    float spot = smoothstep(.42, .05, length(frac(grid) - .5));
                    colour += step(.9972, star) * spot * _Stars * 1.6 * smoothstep(.08, .5, ray.y);
                }
                float disc = smoothstep(cos(_SunSize * 1.6), cos(_SunSize), dot(ray, sun));
                colour += _SunColor.rgb * disc;

                if (ray.y > .01)
                {
                    float2 uv = ray.xz / (ray.y + .16);
                    float time = _Time.y * _Drift;
                    float d = Density(uv, time);
                    // Step towards the sun: thinner that way means a brighter edge.
                    float ahead = Density(uv + sun.xz * .16, time);
                    half3 cloud = lerp(_CloudLight.rgb, _CloudShade.rgb, saturate(ahead * .85 + d * .25));
                    cloud += sunTint * pow(toSun, 9) * (1 - d) * .7 * strength;
                    colour = lerp(colour, lerp(_Horizon.rgb, cloud, smoothstep(.0, .28, ray.y)), d * smoothstep(.01, .16, ray.y));
                }
                return half4(colour, 1);
            }
            ENDHLSL
        }
    }
}
