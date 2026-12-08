// The surf's spray (Mechanics/Surfing.cs): the particle pool of Cozy/Particles as white water in the hour's light, white all
// day and the moon's dim blue at night, where the plain points stay as bright as they were sent out. With uPuff 1 a soft cloud
// that opens out and thins away as it drifts; with 0 a round drop of one size, as Cozy/Particles draws it. aAlpha is how
// much of the particle's life is left.
Shader "Cozy/ParticlesMist"
{
    Properties
    {
        uSize ("Size", Float) = 0.5
        uPuff ("Puff", Float) = 1
        [HideInInspector] _ZWrite ("ZWrite", Float) = 0
        [HideInInspector] _ZTest ("ZTest", Float) = 4
        [HideInInspector] _SrcBlend ("Src", Float) = 5
        [HideInInspector] _DstBlend ("Dst", Float) = 10
        [HideInInspector] _SrcBlendA ("SrcA", Float) = 1
        [HideInInspector] _DstBlendA ("DstA", Float) = 10
        [HideInInspector] _ColorMask ("ColorMask", Float) = 15
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }

        Pass
        {
            Name "Particles"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite [_ZWrite]
            ZTest [_ZTest]
            Blend [_SrcBlend] [_DstBlend], [_SrcBlendA] [_DstBlendA]
            ColorMask [_ColorMask]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex mistVert
            #pragma fragment frag
            #include "CozyParticlesPass.hlsl"

            Varyings mistVert(Attributes v)
            {
                Varyings o;
                float3 vs = TransformWorldToView(TransformObjectToWorld(v.positionOS.xyz));
                float4 cs = TransformWViewToHClip(vs);
                // a puff opens out as it drifts, from under half its size to nearly twice it; a drop keeps its size
                float left = saturate(v.aAlpha.x), age = 1.0 - left;
                float sizePx = uSize * lerp(1.0, 0.4 + 1.5 * age, uPuff) * (500.0 / max(0.1, -vs.z));
                float2 offset = (v.corner - 0.5) * sizePx / _CozyScreen.xy * 2.0;
                offset.y *= _ProjectionParams.x;
                cs.xy += offset * cs.w;
                o.positionCS = cs;
                o.uv = v.corner;
                // a puff is there at once, then thins away, and is never solid; a drop fades as its life runs out
                o.alpha = lerp(left, smoothstep(0.0, 0.08, age) * left * sqrt(left) * 0.55, uPuff);
                // the light a white thing gets this hour: some of the sun's or the moon's, the sky's, and the soft light all round
                Light sun = GetMainLight();
                float3 lit = (0.6 * sun.color + _CozyHemiSky.rgb) * COZY_RECIPROCAL_PI + (_CozyEnv.x + 0.5 * _CozyEnv.y) * _CozyEnv.z;
                o.color = CozySRGBToLinear(v.aColor.xyz) * saturate(lit);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float d = length(i.uv - 0.5) * 2.0;
                clip(1.0 - d);
                float soft = 1.0 - d * d;
                return half4(i.color, lerp(soft, soft * soft, uPuff) * i.alpha);
            }
            ENDHLSL
        }
    }
}
