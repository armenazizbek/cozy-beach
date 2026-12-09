// The open sea (src/world/Ocean.ts): MeshStandardMaterial plus its onBeforeCompile patch. Three long swells lift the surface (the
// same sums as Ocean.swellAt in C#), ripples from a tiling bump texture tilt the normal at three sizes, and the colour follows
// the sea-bed depth (aDepth, in TEXCOORD2.x): clear turquoise over the sand at the water's edge, the open sea's blue beyond.
// The sky lies in the water (Cozy/SkyDome's own colours, more of them the flatter the water is looked across), the sun's
// glint is held back to a sheen with a glitter of sparks in it, thin lace of foam gathers where the swell crests, and the
// haze is lighter than over the land.
Shader "Cozy/Ocean"
{
    Properties
    {
        _Color ("Color (linear) + opacity", Vector) = (1, 1, 1, 1)
        _Emissive ("Emissive", Vector) = (0, 0, 0, 0)
        _Rough ("Roughness", Float) = 0.22
        _Metal ("Metalness", Float) = 0.15
        _Flags ("Flags", Vector) = (0, 0, 0, 0)
        _Flags2 ("Flags2", Vector) = (1, 1, 0, 1)
        _Params ("Params", Vector) = (1, 0, 0, 1)
        uRipple ("Ripple", 2D) = "grey" {}
        uTime ("Time", Float) = 0
        uShadow ("Receive shadows", Float) = 1
        uShallow ("Shallow", Vector) = (0, 0.3, 0.4, 1)
        uMid ("Mid", Vector) = (0, 0.2, 0.5, 1)
        uDeep ("Deep", Vector) = (0, 0.1, 0.4, 1)
        uSkyTop ("Sky top", Vector) = (0.2, 0.45, 0.85, 1)
        uSkyLow ("Sky bottom", Vector) = (0.7, 0.85, 0.95, 1)
        uSkyGlow ("Sky horizon band", Vector) = (1, 0.85, 0.7, 1)
        uSkyGlowAmount ("Sky horizon band strength", Float) = 0
        [HideInInspector] _Cull ("Cull", Float) = 2
        [HideInInspector] _ShadowCull ("Shadow Cull", Float) = 1
        [HideInInspector] _ZWrite ("ZWrite", Float) = 1
        [HideInInspector] _ZTest ("ZTest", Float) = 4
        [HideInInspector] _SrcBlend ("Src", Float) = 5
        [HideInInspector] _DstBlend ("Dst", Float) = 10
        [HideInInspector] _SrcBlendA ("SrcA", Float) = 1
        [HideInInspector] _DstBlendA ("DstA", Float) = 10
        [HideInInspector] _ColorMask ("ColorMask", Float) = 15
        [HideInInspector] _OffsetFactor ("OffsetFactor", Float) = 0
        [HideInInspector] _OffsetUnits ("OffsetUnits", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            ZWrite [_ZWrite]
            ZTest [_ZTest]
            Blend [_SrcBlend] [_DstBlend], [_SrcBlendA] [_DstBlendA]
            ColorMask [_ColorMask]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "CozyCore.hlsl"

            TEXTURE2D(uRipple); SAMPLER(sampleruRipple);

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _Emissive;
                float _Rough;
                float _Metal;
                float4 _Flags;
                float4 _Flags2;
                float4 _Params;
                float4 uRipple_ST;
                float uTime;
                float uShadow;
                float4 uShallow;
                float4 uMid;
                float4 uDeep;
                float4 uSkyTop;
                float4 uSkyLow;
                float4 uSkyGlow;
                float uSkyGlowAmount;
                float _Cull, _ShadowCull, _ZWrite, _ZTest, _SrcBlend, _DstBlend, _SrcBlendA, _DstBlendA, _ColorMask, _OffsetFactor, _OffsetUnits;
            CBUFFER_END

            static const float4 uSwell[3] = { float4(0.1, 0.1, 0.16, 0.9), float4(0.07, -0.17, 0.23, 1.2), float4(0.045, 0.31, 0.21, 1.6) };

            float swellHeight(float2 p, float t)
            {
                float h = 0.0;
                [unroll] for (int k = 0; k < 3; k++) h += uSwell[k].x * sin(dot(p, uSwell[k].yz) + t * uSwell[k].w);
                return h;
            }

            float2 swellSlope(float2 p, float t)
            {
                float2 g = 0;
                [unroll] for (int k = 0; k < 3; k++) g += uSwell[k].x * uSwell[k].yz * cos(dot(p, uSwell[k].yz) + t * uSwell[k].w);
                return g;
            }

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 extra0 : TEXCOORD2;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 sea : TEXCOORD1;     // Three's world x, lift, Three's world z
                float seaDepth : TEXCOORD2;
                float fogDepth : TEXCOORD3;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                float2 seaAt = float2(ws.x, -ws.z);
                float lift = swellHeight(seaAt, uTime) * smoothstep(0.05, 0.7, v.extra0.x);
                ws.y += lift;
                o.positionWS = ws;
                o.sea = float3(seaAt.x, lift, seaAt.y);
                o.seaDepth = v.extra0.x;
                o.positionCS = TransformWorldToHClip(ws);
                o.fogDepth = -TransformWorldToView(ws).z;
                return o;
            }

            float beachSmooth(float a, float b, float x)
            {
                float t = saturate((x - a) / (b - a));
                return t * t * (3.0 - 2.0 * t);
            }

            // The undisturbed sand of the diggable beach, in Three's x and z: the slope and the low dunes of Beach.rawHeight
            // (its ridge and hills lie further inland than anyone can dig, and the sea never reaches them). The two must agree.
            float beachSand(float x, float z)
            {
                float slope = 0.95 - (z + 22.5) * 0.02;
                float calm = 1.0 - beachSmooth(22.0, 36.0, z) * 0.85;
                float dune = (sin(x * 0.23 + z * 0.11) * 0.07 + sin(x * 0.09 - z * 0.17) * 0.06 + sin(x * 0.5 + z * 0.41) * 0.015) * calm;
                return slope + dune;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 seaP = i.sea.xz;
                // The sea seen from the cave under the dunes (SeaCave) is a sheet of this same water, sixty metres below
                // the real one (UG.y): the beach is nowhere near it, and it has a shore of its own to wash.
                bool caveSea = i.positionWS.y < -30.0;
                // No water in a hole. The sea's surface runs on under the beach, hidden by the sand; a hole dug below the water
                // line opened a window onto it. So the sea is not drawn anywhere the beach's own sand, as it lay before any
                // digging, stands above it. Out to z = 38 (as far as the trowel reaches, Beach.canDig) even a finger of water
                // over the sand is left out, so the highest tide cannot fill a hole either; past that the margin fades away
                // and the real waterline is untouched.
                if (!caveSea && abs(seaP.x) < 70.0 && seaP.y > -70.0 && seaP.y < 40.5)
                {
                    float margin = 0.07 * (1.0 - beachSmooth(38.0, 40.0, seaP.y));
                    if (i.positionWS.y < beachSand(seaP.x, seaP.y) + margin) discard;
                }
                float3 seaWide = SAMPLE_TEXTURE2D(uRipple, sampleruRipple, seaP / 34.0 + uTime * float2(0.006, -0.011)).xyz;
                float3 seaMid = SAMPLE_TEXTURE2D(uRipple, sampleruRipple, seaP / 11.0 + uTime * float2(-0.017, -0.026)).xyz;
                float3 seaFine = SAMPLE_TEXTURE2D(uRipple, sampleruRipple, seaP / 4.1 + uTime * float2(0.035, -0.052)).xyz;
                float seaD = clamp(i.seaDepth, 0.0, 40.0);
                float3 seaColor = lerp(uShallow.rgb, uMid.rgb, smoothstep(0.02, 1.0, seaD));
                seaColor = lerp(seaColor, uDeep.rgb, smoothstep(1.0, 4.5, seaD) * 0.85);
                seaColor *= 0.8 + 0.2 * seaWide.z + 0.14 * seaMid.z + 0.06 * seaFine.z;
                seaColor += float3(0.05, 0.09, 0.11) * smoothstep(0.0, 0.2, i.sea.y);
                // foam where the swell crests: near the eye a lace of thin lines, further off (where the lines are too fine to
                // see) the soft flecks it always was
                float seaWeb = 1.0 - abs(seaFine.z * 2.0 - 1.0) + (seaMid.x - 0.5) * 0.3;
                float seaLace = smoothstep(0.8, 0.95, seaWeb) * smoothstep(0.56, 0.74, seaMid.z * 0.62 + seaWide.z * 0.2 + i.sea.y * 0.6);
                seaLace *= (1.0 - smoothstep(30.0, 90.0, i.fogDepth)) * 0.45;
                float seaFoam = smoothstep(0.74, 0.84, seaMid.z * 0.62 + seaFine.z * 0.32 + i.sea.y * 0.5 + 0.04) * 0.3;
                seaFoam = max(seaFoam, seaLace) * smoothstep(0.3, 0.9, seaD);
                // clear at the very edge, where the sand shows through it
                float alpha = lerp(0.68, 0.96, smoothstep(0.0, 0.5, seaD));
                if (caveSea)
                {
                    // no foam strip follows the cave's shore (Cozy/OceanFoam is the beach's), so its wash is drawn here: a
                    // lace of foam that slides a little way up the sand and back, thickest right at the edge
                    float wash = 0.5 + 0.5 * sin(uTime * 0.7 + seaP.y * 0.23 + seaWide.z * 4.0);
                    float reach = 0.03 + 0.06 * wash;
                    float band = 1.0 - smoothstep(reach * 0.35, reach, seaD);
                    float lace = smoothstep(0.42, 0.7, seaFine.z * 0.5 + seaMid.z * 0.5 + band * 0.3);
                    float shore = band * (0.35 + 0.65 * lace);
                    seaFoam = max(seaFoam, shore * 0.9);
                    alpha = max(alpha, shore * 0.92);
                }
                float3 albedo = lerp(seaColor, float3(0.92, 0.96, 0.98), seaFoam);

                float3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float3 flatN = float3(0, 1, 0);
                float2 tilt = swellSlope(i.sea.xz, uTime) * smoothstep(0.05, 0.7, i.seaDepth);
                tilt += (seaWide.xy - 0.5) * 0.18 + (seaMid.xy - 0.5) * 0.24 + (seaFine.xy - 0.5) * 0.2;
                float3 n3 = normalize(float3(-tilt.x, 1.0, -tilt.y));
                float3 N = float3(n3.x, n3.y, -n3.z);

                CozySurface s = CozyMakeSurface(albedo, _Metal, _Rough, flatN, 0);
                float3 diffuse, directSpec, indirectSpec;
                CozyShadeSplit(i.positionWS, N, V, GetNormalizedScreenSpaceUV(i.positionCS), s, _Params.x, uShadow > 0.5, diffuse, directSpec, indirectSpec);
                // keep the sun's reflection a sheen on the water rather than a white sheet across it. What the water shows of
                // its surroundings is the sky (below), not the pale room the land's materials are lit by: only a little of that
                // is left, or the sea would be milky wherever it is looked across
                directSpec *= 0.3;
                float3 outgoing = diffuse + directSpec + indirectSpec * 0.3 + _Emissive.rgb;
                // and its glitter: sparks where a ripple's slope throws the sun (or the moon) straight at the eye; the fine
                // ripples count for more in them, so they are small and many
                Light seaSun = GetMainLight();
                float2 sparkTilt = tilt + (seaFine.xy - 0.5) * 0.3 + (seaMid.xy - 0.5) * 0.1;
                float3 s3 = normalize(float3(-sparkTilt.x, 1.0, -sparkTilt.y));
                float spark = pow(saturate(dot(float3(s3.x, s3.y, -s3.z), normalize(seaSun.direction + V))), 520.0);
                outgoing += seaSun.color * spark * 0.9 * (1.0 - seaFoam);

                float3 c = outgoing;
                if (_Flags2.y > 0.5 && _CozyTone.x > 0.5) c = CozyACESFilmic(c);
                float3 sc = CozyLinearToSRGB(max(c, 0.0));
                // the sky lies in the water: more of it the flatter the water is looked across, and a higher part of it off the
                // slopes of the ripples (Cozy/SkyDome's colours, as it shows them, with its warm band low on the horizon)
                float3 R = reflect(-V, N);
                float skyY = max(R.y, 0.0);
                float3 skyAt = lerp(uSkyLow.rgb, uSkyTop.rgb, pow(saturate((skyY + 0.16) * 1.6 + 0.12), 0.7));
                skyAt = lerp(skyAt, uSkyGlow.rgb, uSkyGlowAmount * exp(-8.0 * skyY));
                float fres = pow(1.0 - saturate(dot(N, V)), 5.0);
                sc = lerp(sc, skyAt, fres * 0.6 * (1.0 - seaFoam));
                if (_CozyFogParams.w > 0.5)
                {
                    // the haze sits over the land: the sea keeps its colour far longer than the beach does
                    float haze = max(_CozyFogParams.z * 0.16, 0.0031);
                    haze = 1.0 - exp(-haze * haze * i.fogDepth * i.fogDepth);
                    sc = lerp(sc, _CozyFogColor.rgb, haze);
                }
                c = CozySRGBToLinear(sc);
                return half4(c, alpha);
            }
            ENDHLSL
        }
    }
}
