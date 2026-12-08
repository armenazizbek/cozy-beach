// The surf's breaking waves (Mechanics/Surfing.cs): MeshStandardMaterial lit as usual, with the colour worked out here instead
// of read from vertex colours. The water is the open sea's own blue (Cozy/Ocean's ripple texture, scrolled up the face so the
// water seems drawn up it), turns a clear turquoise where the face thins toward the lip and glows when the sun is behind it,
// and the broken water is foam: heaped and full of light where it is thick, lace and then a web of thin lines where it is
// thin, tumbling down the face toward the beach and left lying on the sea behind the wave. The inside of the barrel (the
// underside of the lip) has the daylight coming through it.
// The wave is drawn after the sea and over it: no part of it is ever under the sea's surface (the vertex stage lays its foot
// on the swell, which must agree with Cozy/Ocean's), its clear water fades in over the first of its height so that it rises
// out of the sea without a line, and its foam lies on the water in front of it and behind it.
// aWave (TEXCOORD2): x how much foam, y how thin the water is (0 at the foot, 1 at the lip), z metres along the wave's profile
// from in front of it, w how much this is the inside of the barrel (the underside of a lip thrown out over the face) or,
// below 0, how much it is the sea in front of the wave or behind it, where the foam stays where it lies.
Shader "Cozy/SurfWave"
{
    Properties
    {
        _Color ("Color (linear) + opacity", Vector) = (1, 1, 1, 1)
        _Emissive ("Emissive", Vector) = (0, 0, 0, 0)
        _Rough ("Roughness", Float) = 0.24
        _Metal ("Metalness", Float) = 0.08
        _MainTex ("Map", 2D) = "white" {}
        _AlphaMap ("Alpha Map", 2D) = "white" {}
        _EmissiveMap ("Emissive Map", 2D) = "white" {}
        _BumpMap ("Bump Map", 2D) = "black" {}
        _RoughMap ("Roughness Map", 2D) = "white" {}
        _Flags ("Flags", Vector) = (0, 0, 0, 0)
        _Flags2 ("Flags2", Vector) = (1, 1, 0, 1)
        _Params ("Params", Vector) = (1, 0, 0, 1)
        uRipple ("Ripple", 2D) = "grey" {}
        uTime ("Time", Float) = 0
        uSea ("Sea", Vector) = (0.01, 0.15, 0.5, 1)
        uGlass ("Glass", Vector) = (0.03, 0.45, 0.45, 1)
        uFoam ("Foam", Vector) = (0.88, 0.94, 0.96, 1)
        uGlow ("Glow", Float) = 1
        uLevel ("Sea level", Float) = 0
        [HideInInspector] _Cull ("Cull", Float) = 0
        [HideInInspector] _ShadowCull ("Shadow Cull", Float) = 0
        [HideInInspector] _ZWrite ("ZWrite", Float) = 1
        [HideInInspector] _ZTest ("ZTest", Float) = 4
        [HideInInspector] _SrcBlend ("Src", Float) = 1
        [HideInInspector] _DstBlend ("Dst", Float) = 0
        [HideInInspector] _SrcBlendA ("SrcA", Float) = 1
        [HideInInspector] _DstBlendA ("DstA", Float) = 0
        [HideInInspector] _ColorMask ("ColorMask", Float) = 15
        [HideInInspector] _OffsetFactor ("OffsetFactor", Float) = 0
        [HideInInspector] _OffsetUnits ("OffsetUnits", Float) = 0
    }

    HLSLINCLUDE
    #define COZY_EXTRA_PROPERTIES float4 uRipple_ST; float uTime; float4 uSea; float4 uGlass; float4 uFoam; float uGlow; float uLevel;
    #define COZY_EXTRA_DECLARATIONS TEXTURE2D(uRipple); SAMPLER(sampleruRipple);

    // the foot of the wave is laid on the sea, a hand's breadth over its swell (Ocean.SWELL, [amplitude, kx, kz, speed] each:
    // keep the two the same); custom2.x is how high over the sea the point then is
    #define COZY_VERTEX_HOOK \
        { \
            float swZ = _CozyThreeZ * positionOS.z; \
            float swSeaY = uLevel + 0.1 * sin(positionOS.x * 0.1 + swZ * 0.16 + uTime * 0.9) \
                + 0.07 * sin(positionOS.x * -0.17 + swZ * 0.23 + uTime * 1.2) \
                + 0.045 * sin(positionOS.x * 0.31 + swZ * 0.21 + uTime * 1.6); \
            positionOS.y = max(positionOS.y, swSeaY + 0.07); \
            o.custom2 = float4(positionOS.y - swSeaY, 0, 0, 0); \
        }
    #define COZY_VERTEX_END_HOOK o.custom = input.extra0;

    // the colour: the sea's blue with the ripples' light and shade, clearer and greener up the face, and foam over it
    #define COZY_ALBEDO_HOOK \
        float4 swW = i.custom; \
        float2 swP = float2(i.positionWS.x, swW.z); \
        float3 swA = SAMPLE_TEXTURE2D(uRipple, sampleruRipple, float2(swP.x / 9.0, swP.y / 2.8 - uTime * 0.21)).xyz; \
        float3 swB = SAMPLE_TEXTURE2D(uRipple, sampleruRipple, float2(swP.x / 3.2 + 0.37, swP.y / 1.15 - uTime * 0.47)).xyz; \
        float3 swF1 = SAMPLE_TEXTURE2D(uRipple, sampleruRipple, float2(swP.x / 4.2 + 0.11, swP.y / 2.2 + uTime * 0.85)).xyz; \
        float3 swF2 = SAMPLE_TEXTURE2D(uRipple, sampleruRipple, float2(swP.x / 1.7 + 0.53, swP.y / 0.95 + uTime * 1.6)).xyz; \
        /* the foam lying on the sea in front of the wave and behind it stays where it is: laid out over the sea, not */ \
        /* along the wave */ \
        float2 swSeaP = float2(i.positionWS.x, -i.positionWS.z); \
        float3 swF3 = SAMPLE_TEXTURE2D(uRipple, sampleruRipple, swSeaP / 4.6 + float2(0.23, 0.61)).xyz; \
        float3 swF4 = SAMPLE_TEXTURE2D(uRipple, sampleruRipple, swSeaP / 1.5 + float2(0.67, 0.19)).xyz; \
        /* thin lines drawn up the face: the same field pulled long up the wave */ \
        float swS = SAMPLE_TEXTURE2D(uRipple, sampleruRipple, float2(swP.x / 1.15 + 0.71, swP.y / 12.0 - uTime * 0.11)).z; \
        float swGlass = saturate(swW.y); \
        float swBarrel = saturate(swW.w); \
        float swTrail = saturate(-swW.w); \
        float swAmt = saturate(swW.x); \
        float3 swWater = uSea.rgb * (0.74 + 0.3 * swA.z + 0.16 * swB.z); \
        swWater = lerp(swWater, uGlass.rgb * (0.82 + 0.3 * swA.z + 0.12 * swB.z), swGlass * swGlass * 0.85); \
        swWater *= 0.93 + 0.14 * swS; \
        /* the foam: solid where there is a lot of it, lace where there is less, then a web of thin lines, and lines of it */ \
        /* drawn up the face */ \
        float swLace = lerp(swF1.z * 0.62 + swF2.z * 0.38, swF3.z * 0.6 + swF4.z * 0.4, swTrail); \
        float swFoam = smoothstep(0.46, 0.6, swAmt * 1.12 + (swLace - 0.5) * 0.85); \
        float swWeb = 1.0 - abs(lerp(swF1.z, swF3.z, swTrail) * 2.0 - 1.0) + (lerp(swF2.z, swF4.z, swTrail) - 0.5) * 0.2; \
        swFoam = max(swFoam, smoothstep(0.84, 0.96, swWeb) * smoothstep(0.06, 0.3, swAmt) * 0.9); \
        swFoam = max(swFoam, smoothstep(0.58, 0.92, swS) * smoothstep(0.04, 0.3, swAmt) * (1.0 - swTrail) * smoothstep(0.2, 0.7, i.custom2.x) * 0.5); \
        /* heaped foam: white on its lumps, blue between them */ \
        float swPuff = lerp(swF1.z * 0.6 + swF2.z * 0.4, swF3.z * 0.55 + swF4.z * 0.45, swTrail); \
        float3 swFoamCol = uFoam.rgb * lerp(float3(0.42, 0.68, 0.9), float3(1, 1, 1), smoothstep(0.32, 0.62, swPuff)); \
        swFoamCol *= lerp(0.9, 1.0, saturate(swGlass * 1.4 + swTrail)); \
        diffuseColor.rgb = lerp(swWater, swFoamCol, swFoam); \
        /* the clear water fades in over the first of the wave's height; the foam is there wherever it lies */ \
        diffuseColor.a = saturate(max(smoothstep(0.05, 0.32, i.custom2.x), swFoam)); \
        clip(diffuseColor.a - 0.02);

    // the ripples tilt the light on the clear water; the foam is rough, and heaped in lumps of its own
    #define COZY_SURFACE_HOOK \
        { \
            float3 swT = normalize(float3(1, 0, 0) - N * N.x + float3(0, 1e-4, 0)); \
            float3 swBt = cross(N, swT); \
            float2 swRip = (swA.xy - 0.5) + (swB.xy - 0.5) * 0.7; \
            float2 swLump = lerp((swF1.xy - 0.5) * 2.2 + (swF2.xy - 0.5) * 1.2, (swF3.xy - 0.5) * 1.0 + (swF4.xy - 0.5) * 0.7, swTrail); \
            float2 swTilt = swRip * 0.55 * (1.0 - swFoam) + swLump * swFoam; \
            N = normalize(N - swT * swTilt.x - swBt * swTilt.y); \
            roughness = lerp(_Rough, 0.9, swFoam); \
        }

    // light coming through the thin water near the lip: some always, far more with the sun behind the wave. And foam is full
    // of light: its shaded side is a pale blue, never grey
    #define COZY_OUTGOING_HOOK \
        { \
            Light swL = GetMainLight(); \
            float swBack = pow(saturate(dot(swL.direction, -V) * 0.5 + 0.5), 4.0); \
            float swThin = swGlass * swGlass * (1.0 - swFoam); \
            outgoing += uGlass.rgb * swThin * (0.22 + 1.1 * swBack) * swL.color * uGlow; \
            outgoing += (uGlass.rgb * 0.5 + float3(0.02, 0.06, 0.05)) * swBarrel * (1.0 - swFoam) * swL.color * uGlow; \
            float swShade = 1.0 - saturate(dot(N, swL.direction)); \
            outgoing += swFoamCol * float3(0.72, 0.88, 1.0) * swFoam * swShade * (0.05 * swL.color + 0.06 * _CozyHemiSky.rgb); \
        }
    ENDHLSL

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
            #include "CozyStandardPass.hlsl"
            ENDHLSL
        }
    }
}
