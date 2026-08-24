// The depot's sky: a vertical gradient and a star field, and deliberately no sun.
//
// Unity's default procedural skybox draws a sun disc wherever the directional light points, which put a
// second, brighter sun in the window every time the light swung across the day. The light still moves -
// it is what turns the shadows across the floor - but the sky no longer draws it. What changes overhead
// is colour, and after dusk, stars.
//
// Stars are generated rather than textured: one per cell of a grid laid over the view direction, kept
// inside its cell so none is ever clipped in half, and hashed for position, brightness and twinkle rate.
// A texture would need authoring and a cubemap would need six.
Shader "BOXCO/DepotSky"
{
    Properties
    {
        _ZenithColor ("Zenith", Color) = (0.18, 0.30, 0.52, 1)
        _HorizonColor ("Horizon", Color) = (0.62, 0.72, 0.86, 1)
        _GroundColor ("Below horizon", Color) = (0.11, 0.11, 0.12, 1)

        _HorizonFalloff ("Horizon falloff", Range(0.2, 8)) = 2.2
        _StarStrength ("Star strength", Range(0, 2)) = 0

        // Density and size travel together: stars smaller than a pixel crawl and flicker when the camera
        // turns, so raising one without the other is how a night sky starts to sparkle like noise.
        _StarDensity ("Star density", Range(20, 200)) = 70
        _StarSize ("Star size", Range(0.02, 0.14)) = 0.1
        _StarChance ("Star chance", Range(0, 0.5)) = 0.09
        _StarTwinkle ("Star twinkle", Range(0, 1)) = 0.3
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Background"
            "RenderType" = "Background"
            "PreviewType" = "Skybox"
            "RenderPipeline" = "UniversalPipeline"
        }

        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _HorizonColor;
                half4 _GroundColor;
                float _HorizonFalloff;

                // Full precision, not half. The star grid multiplies the view direction by the density,
                // and at 70 a half has only about 0.07 of resolution left - the cell that a pixel falls
                // into would quantise, and the sky would come out in visible blocks instead of points.
                float _StarStrength;
                float _StarDensity;
                float _StarSize;
                float _StarChance;
                float _StarTwinkle;
            CBUFFER_END

            float Hash(float3 p)
            {
                p = frac(p * 0.3183099 + float3(0.71, 0.113, 0.419));
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float Stars(float3 direction)
            {
                float3 p = direction * _StarDensity;
                float3 cell = floor(p);
                float3 inCell = p - cell;

                // Most cells hold nothing; the rest hold one star each.
                float gate = step(1.0 - _StarChance, Hash(cell));

                // Kept in the middle of its cell, so a star is never cut off at the seam.
                float3 star = 0.15 + 0.7 * float3(
                    Hash(cell + 11.3), Hash(cell + 27.7), Hash(cell + 41.1));

                float core = smoothstep(_StarSize, 0.0, length(inCell - star));
                float brightness = 0.35 + 0.65 * Hash(cell + 5.5);

                float rate = 1.5 + 3.0 * Hash(cell + 8.2);
                float twinkle = 1.0 - _StarTwinkle * (0.5 + 0.5 * sin(_Time.y * rate + Hash(cell) * 30.0));

                return gate * core * brightness * twinkle;
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);

                // The skybox mesh is handed to us already oriented in world space, so its object space
                // position is the view direction. This is what every skybox shader does.
                output.direction = input.positionOS.xyz;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 direction = normalize(input.direction);
                float up = direction.y;

                float height = pow(saturate(up), 1.0 / max(0.2, _HorizonFalloff));
                half3 sky = lerp(_HorizonColor.rgb, _ZenithColor.rgb, height);

                // A soft band rather than a hard line, because a razor edge at eye level reads as a seam.
                half3 color = lerp(_GroundColor.rgb, sky, saturate(up * 14.0 + 0.5));

                // Stars fade out towards the horizon, where a real sky has haze and this one has a wall.
                color += Stars(direction) * _StarStrength * saturate(up * 6.0);

                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
