// The surf's breaking waves (Mechanics/Surfing.cs): MeshStandardMaterial lit as usual, with the colour worked out here instead
// of read from vertex colours. The water is the open sea's own blue (Cozy/Ocean's ripple texture, scrolled up the face so the
// water seems drawn up it), turns a clear turquoise where the face thins toward the lip and glows when the sun is behind it,
// and the broken water is foam: solid where it is thick, lacy at its edges, tumbling down the face toward the beach.
// aWave (TEXCOORD2): x how much foam, y how thin the water is (0 at the foot, 1 at the lip), z metres along the wave's profile
// from in front of it, w how far the lip is throwing.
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
    #define COZY_EXTRA_PROPERTIES float4 uRipple_ST; float uTime; float4 uSea; float4 uGlass; float4 uFoam; float uGlow;
    #define COZY_EXTRA_DECLARATIONS TEXTURE2D(uRipple); SAMPLER(sampleruRipple);
    #define COZY_VERTEX_END_HOOK o.custom = input.extra0;

    // the colour: the sea's blue with the ripples' light and shade, clearer and greener up the face, and foam over it
    #define COZY_ALBEDO_HOOK \
        float4 swW = i.custom; \
        float2 swP = float2(i.positionWS.x, swW.z); \
        float3 swA = SAMPLE_TEXTURE2D(uRipple, sampleruRipple, float2(swP.x / 9.0, swP.y / 2.8 - uTime * 0.21)).xyz; \
        float3 swB = SAMPLE_TEXTURE2D(uRipple, sampleruRipple, float2(swP.x / 3.2 + 0.37, swP.y / 1.15 - uTime * 0.47)).xyz; \
        float3 swF1 = SAMPLE_TEXTURE2D(uRipple, sampleruRipple, float2(swP.x / 4.2 + 0.11, swP.y / 2.2 + uTime * 0.85)).xyz; \
        float3 swF2 = SAMPLE_TEXTURE2D(uRipple, sampleruRipple, float2(swP.x / 1.7 + 0.53, swP.y / 0.95 + uTime * 1.6)).xyz; \
        float swGlass = saturate(swW.y); \
        float3 swWater = uSea.rgb * (0.74 + 0.3 * swA.z + 0.16 * swB.z); \
        swWater = lerp(swWater, uGlass.rgb * (0.82 + 0.3 * swA.z + 0.12 * swB.z), swGlass * swGlass * 0.85); \
        float swStreak = smoothstep(0.6, 0.78, swA.z * 0.5 + swB.z * 0.5) * swGlass; \
        swWater += swStreak * float3(0.03, 0.06, 0.06); \
        float swLace = swF1.z * 0.62 + swF2.z * 0.38; \
        float swFoam = smoothstep(0.46, 0.6, saturate(swW.x) * 1.12 + (swLace - 0.5) * 0.85); \
        float3 swFoamCol = uFoam.rgb * (0.8 + 0.2 * swF2.z) * lerp(float3(0.84, 0.92, 0.97), float3(1, 1, 1), swF1.z);         swFoamCol *= lerp(0.8, 1.0, saturate(swGlass * 1.4)); \
        diffuseColor.rgb = lerp(swWater, swFoamCol, swFoam);

    // the ripples tilt the light on the clear water; the foam is rough and barely tilted
    #define COZY_SURFACE_HOOK \
        { \
            float3 swT = normalize(float3(1, 0, 0) - N * N.x + float3(0, 1e-4, 0)); \
            float3 swBt = cross(N, swT); \
            float swBump = lerp(0.55, 0.32, swFoam); \
            N = normalize(N + (swT * ((swA.x - 0.5) + (swB.x - 0.5) * 0.7) + swBt * ((swA.y - 0.5) + (swB.y - 0.5) * 0.7)) * swBump); \
            roughness = lerp(_Rough, 0.8, swFoam); \
        }

    // light coming through the thin water near the lip: some always, far more with the sun behind the wave
    #define COZY_OUTGOING_HOOK \
        { \
            Light swL = GetMainLight(); \
            float swBack = pow(saturate(dot(swL.direction, -V) * 0.5 + 0.5), 4.0); \
            float swThin = swGlass * swGlass * (1.0 - swFoam); \
            outgoing += uGlass.rgb * swThin * (0.22 + 1.1 * swBack) * swL.color * uGlow; \
        }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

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

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex depthVert
            #pragma fragment shadowFrag
            #include "CozyStandardPass.hlsl"
            #include "CozyShadowPass.hlsl"
            ENDHLSL
        }
    }
}
