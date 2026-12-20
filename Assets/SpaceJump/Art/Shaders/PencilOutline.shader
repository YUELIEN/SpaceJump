// The hand-drawn layer: pencil outlines where depth or surface direction changes,
// and pencil hatching in the darker areas. Runs as a full-screen pass before post-processing.
Shader "SpaceJump/PencilOutline"
{
    Properties
    {
        _LineColor ("Pencil Colour", Color) = (0.227, 0.239, 0.259, 1)
        _Thickness ("Line Thickness (px at 1080p)", Range(0.5, 6)) = 2.2
        _DepthThreshold ("Depth Step (world units)", Range(0.01, 1)) = 0.11
        _NormalThreshold ("Crease Step", Range(0.05, 2)) = 0.42
        _Wobble ("Hand Wobble (px)", Range(0, 6)) = 1.6
        _LineStrength ("Line Strength", Range(0, 1)) = 0.86
        _HatchStart ("Hatching Starts Below Brightness", Range(0, 1)) = 0.3
        _CrossStart ("Cross-Hatching Starts Below Brightness", Range(0, 1)) = 0.12
        _HatchSpacing ("Hatch Spacing (px at 1080p)", Range(3, 30)) = 9
        _HatchStrength ("Hatch Strength", Range(0, 1)) = 0.34
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off
        Blend Off

        Pass
        {
            Name "PencilOutline"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"

            half4 _LineColor;
            float _Thickness;
            float _DepthThreshold;
            float _NormalThreshold;
            float _Wobble;
            float _LineStrength;
            float _HatchStart;
            float _CrossStart;
            float _HatchSpacing;
            float _HatchStrength;

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            // Distance from the camera in world units, for orthographic and perspective cameras.
            float SceneDistance(float2 uv)
            {
                float raw = SampleSceneDepth(uv);
                if (unity_OrthoParams.w > 0.5)
                {
                #if UNITY_REVERSED_Z
                    raw = 1.0 - raw;
                #endif
                    return lerp(_ProjectionParams.y, _ProjectionParams.z, raw);
                }
                return LinearEyeDepth(raw, _ZBufferParams);
            }

            // One set of pencil strokes: parallel lines along a direction, a little uneven.
            float Strokes(float2 p, float2 dir, float spacing)
            {
                float along = dot(p, dir);
                float jitter = ValueNoise(p / 70.0) * 0.7;
                float tri = abs(frac(along / spacing + jitter) - 0.5) * 2.0; // 0 on a stroke, 1 between strokes
                float stroke = 1.0 - smoothstep(0.22, 0.42, tri);
                float grain = 0.55 + 0.45 * ValueNoise(p / 2.2);
                return stroke * grain;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 color = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);

                float scale = _ScreenParams.y / 1080.0;
                float2 texel = 1.0 / _ScreenParams.xy;
                float2 p = uv * _ScreenParams.xy / scale; // position in 1080p pixels

                // A slow wobble, so the lines are not ruler-straight.
                float2 wobble = float2(ValueNoise(p / 80.0), ValueNoise(p / 80.0 + 37.7)) - 0.5;
                float2 u = uv + wobble * _Wobble * scale * texel;

                // Roberts cross: compare the two diagonals around the pixel.
                float2 o = _Thickness * scale * 0.5 * texel;
                float2 uv0 = u + float2(-o.x, -o.y);
                float2 uv1 = u + float2(o.x, o.y);
                float2 uv2 = u + float2(o.x, -o.y);
                float2 uv3 = u + float2(-o.x, o.y);

                float depthStep = abs(SceneDistance(uv0) - SceneDistance(uv1)) + abs(SceneDistance(uv2) - SceneDistance(uv3));
                float3 n0 = SampleSceneNormals(uv0);
                float3 n1 = SampleSceneNormals(uv1);
                float3 n2 = SampleSceneNormals(uv2);
                float3 n3 = SampleSceneNormals(uv3);
                float creaseStep = length(n0 - n1) + length(n2 - n3);

                float edge = max(
                    smoothstep(_DepthThreshold, _DepthThreshold * 1.8, depthStep),
                    smoothstep(_NormalThreshold, _NormalThreshold * 1.5, creaseStep));

                // Pencil lines are grainy and vary in pressure.
                float pressure = 0.75 + 0.25 * ValueNoise(p / 45.0);
                float grain = 0.7 + 0.3 * ValueNoise(p / 2.0);
                float lineAmount = edge * pressure * grain * _LineStrength;

                // Hatching where the picture is dark; cross-hatching where it is darker still.
                float brightness = dot(color.rgb, float3(0.2126, 0.7152, 0.0722));
                float hatch = smoothstep(_HatchStart, _HatchStart * 0.55, brightness) * Strokes(p, normalize(float2(1.0, 1.0)), _HatchSpacing);
                float cross = smoothstep(_CrossStart, _CrossStart * 0.5, brightness) * Strokes(p + 13.0, normalize(float2(1.0, -1.4)), _HatchSpacing * 1.15);
                float hatchAmount = saturate(hatch + cross) * _HatchStrength;

                float amount = saturate(max(lineAmount, hatchAmount));
                color.rgb = lerp(color.rgb, _LineColor.rgb, amount);
                return color;
            }
            ENDHLSL
        }
    }
}
