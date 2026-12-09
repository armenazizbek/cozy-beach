// Footprints, paw prints and tyre tracks (src/world/Tracks.ts VERT / FRAG). Instances are baked by the bridge; each mark's
// aAge (when it was laid, when it left the trail) arrives in TEXCOORD2.xy and its fade is worked out here (World/Tracks.cs).
// A mark is a dent in the sand, not a stain. The alpha of its picture is how the sand lies: GROUND where it is untouched,
// more where it is pressed down, less where it is heaped up round the edge. The slope of that is lit from the sun: the side
// of a print turned from the sun is drawn in the colour of shade (uColor), the side turned to it in the colour of lit sand
// (uLight), and the pressed floor is a touch darker. In a palm's shadow the same is drawn softer.
Shader "Cozy/Tracks"
{
    Properties
    {
        uMap ("Map", 2D) = "white" {}
        uColor ("Shade", Vector) = (0.4, 0.3, 0.2, 1)
        uLight ("Lit", Vector) = (1, 1, 1, 1)
        uTexel ("One pixel of the map", Vector) = (0.01, 0.01, 0, 0)
        uDepth ("Depth of the mark, m", Float) = 0.02
        uClock ("Clock", Float) = 0
        uLife ("Life", Float) = 1
        uStrength ("Strength", Float) = 1
        [HideInInspector] _Cull ("Cull", Float) = 0
        [HideInInspector] _ZWrite ("ZWrite", Float) = 0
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
            Name "Tracks"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            ZWrite [_ZWrite]
            ZTest [_ZTest]
            Blend [_SrcBlend] [_DstBlend], [_SrcBlendA] [_DstBlendA]
            ColorMask [_ColorMask]
            Offset [_OffsetFactor], [_OffsetUnits]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            // drawn after the solid things, so the sun's shadow is read from its map, not from the screen
            #define _SURFACE_TYPE_TRANSPARENT 1
            #include "CozyCore.hlsl"

            // how much of the map's range is untouched sand (World/Tracks.cs GROUND)
            #define GROUND 0.3

            TEXTURE2D(uMap); SAMPLER(sampleruMap);

            CBUFFER_START(UnityPerMaterial)
                float4 uMap_ST;
                float4 uColor;
                float4 uLight;
                float4 uTexel;
                float uClock, uLife, uStrength, uDepth;
                float _Cull, _ZWrite, _ZTest, _SrcBlend, _DstBlend, _SrcBlendA, _DstBlendA, _ColorMask, _OffsetFactor, _OffsetUnits;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float4 inst : TEXCOORD2; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float alpha : TEXCOORD1; float depth : TEXCOORD2; float3 positionWS : TEXCOORD3; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                float3 vs = TransformWorldToView(ws);
                o.depth = -vs.z;
                o.positionWS = ws;
                o.positionCS = TransformWViewToHClip(vs);
                o.uv = v.uv;
                // inst.x: when the mark was laid; inst.y: when newer marks pushed it out of the trail, after which it ages five
                // times as fast. Visible for most of its life, then it smooths away.
                float age = uClock - v.inst.x;
                if (uClock > v.inst.y) age = (v.inst.y - v.inst.x) + (uClock - v.inst.y) * 5.0;
                float t = max(0, age / uLife);
                o.alpha = t > 1.0 ? 0.0 : max(0, t < 0.55 ? 1.0 : 1.0 - (t - 0.55) / 0.45) * uStrength;
                return o;
            }

            float sandAt(float2 uv) { return SAMPLE_TEXTURE2D(uMap, sampleruMap, uv).a; }

            half4 frag(Varyings i) : SV_Target
            {
                float far = 1.0 - smoothstep(30.0, 55.0, i.depth);
                float fade = i.alpha * far;
                clip(fade - 0.004);
                // which way the picture's two axes run on the ground, and how many metres each spans
                float3 dpx = ddx(i.positionWS), dpy = ddy(i.positionWS);
                float2 dux = ddx(i.uv), duy = ddy(i.uv);
                float det = dux.x * duy.y - dux.y * duy.x;
                clip(abs(det) - 1e-12);
                float3 T = (dpx * duy.y - dpy * dux.y) / det;
                float3 B = (dpy * dux.x - dpx * duy.x) / det;
                float3 N = normalize(cross(T, B));
                if (N.y < 0) N = -N;
                // the slope of the sand: how fast it rises along each axis (pressed down is a higher value, so the sign turns)
                float here = sandAt(i.uv);
                float rise = uDepth / (1.0 - GROUND);
                float eu = -(sandAt(i.uv + float2(uTexel.x, 0)) - sandAt(i.uv - float2(uTexel.x, 0))) / (2.0 * uTexel.x) * rise;
                float ev = -(sandAt(i.uv + float2(0, uTexel.y)) - sandAt(i.uv - float2(0, uTexel.y))) / (2.0 * uTexel.y) * rise;
                float3 n = normalize(N - T * (eu / dot(T, T)) - B * (ev / dot(B, B)));
                // its light against the flat sand's beside it: below 0 on a slope turned from the sun, above 0 on one turned to it,
                // and exactly 0 on the untouched sand, so nothing of the mark's own square ever shows. A sun (or moon) on the
                // horizon is taken as standing a little way up: the light still comes from its side, but the flat sand is not
                // left in the dark by it, and the dents do not turn harsh at dawn and dusk
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float3 L = sun.direction;
                L.y = max(L.y, 0.45);
                L = normalize(L);
                float level = dot(N, L);
                float facing = clamp((saturate(dot(n, L)) - saturate(level)) / max(level, 0.25), -1.0, 1.0);
                // in a palm's shadow the dent is still there, lit by the sky: the same shape drawn softer (its bright side
                // most of all), so a print half in shadow stays one print and does not go flat where the shadow crosses it
                facing *= lerp(facing > 0 ? 0.35 : 0.6, 1.0, sun.shadowAttenuation);
                float pressed = saturate((here - GROUND) / (1.0 - GROUND));
                float s = facing * 0.85 - pressed * 0.2;
                float a = saturate(abs(s)) * fade;
                clip(a - 0.004);
                return half4(s > 0 ? uLight.rgb : uColor.rgb, a);
            }
            ENDHLSL
        }
    }
}
