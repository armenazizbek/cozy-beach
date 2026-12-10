using THREE;
// inside THREE these names meant its own types; kept so after the move to NativeRender
using Color = THREE.Color;
using Vector2 = THREE.Vector2;
using Vector3 = THREE.Vector3;
using Vector4 = THREE.Vector4;
using Quaternion = THREE.Quaternion;
using Camera = THREE.Camera;
using Texture = THREE.Texture;
using Material = THREE.Material;
using Mesh = THREE.Mesh;
using Light = THREE.Light;
using Sprite = THREE.Sprite;
using Plane = THREE.Plane;
using Ray = THREE.Ray;
using ColorSpace = THREE.ColorSpace;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NativeRender
{
    /// <summary>The few things that talk to URP directly: render scale, shadows, camera setup and drawing into a texture.</summary>
    internal static class UrpSettings
    {
        public static bool ShadowsOn = true;

        private static UniversalRenderPipelineAsset Asset => GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;

        public static void SetRenderScale(double r)
        {
            var a = Asset;
            if (a == null) return;
            float s = Mathf.Clamp((float)r, 0.25f, 2f);
            if (!Mathf.Approximately(a.renderScale, s)) a.renderScale = s;
        }

        public static void SetShadows(bool on)
        {
            if (ShadowsOn == on) return;
            ShadowsOn = on;
            var a = Asset;
            if (a != null) a.shadowDistance = on ? ShadowDistance : 0f;
        }

        /// <summary>How far shadows reach; set from the sun's shadow camera.</summary>
        public static float ShadowDistance = 60f;

        public static void SetShadowDistance(float d)
        {
            ShadowDistance = d;
            var a = Asset;
            if (a != null && ShadowsOn && !Mathf.Approximately(a.shadowDistance, d)) a.shadowDistance = d;
        }

        /// <summary>Soft (filtered) or hard shadow edges for the game's lights (Lights.Shadows).</summary>
        public static bool SoftShadows = true;

        /// <summary>
        /// The graphics quality the player picked: "low", "medium" or "high" (high is how the game always looked). Low and
        /// medium trade antialiasing, shadow detail and shadow softness for speed on slower graphics chips.
        /// </summary>
        /// <summary>things whose bounding box diagonal is smaller than this (metres) cast no shadow; 0 = all cast (medium, high)</summary>
        public static float SmallCasterCutoff;

        /// <summary>bumped when the cutoff changes, so every object looks again</summary>
        public static int CasterVersion;

        public static void SetQuality(string q)
        {
            var a = Asset;
            if (a == null) return;
            int msaa, shadowRes, cascades;
            float reach = 60f;
            var softQuality = SoftShadowQuality.Medium;
            switch (q)
            {
                case "low": msaa = 1; shadowRes = 1024; cascades = 1; SoftShadows = false; reach = 40f; break;
                // the Steam Deck: half the antialiasing, one smaller shadow map over a shorter reach, cheaper soft edges
                case "handheld": msaa = 2; shadowRes = 2048; cascades = 1; SoftShadows = true; softQuality = SoftShadowQuality.Low; reach = 35f; break;
                // The shadow map is cut into pieces by distance, each as many pixels across as before, and the nearest covers
                // only the few metres round the player: their own shadow and the shadows of what stands by them are several
                // times finer than when one piece covered the first 15 m (they showed as soft blocks), and nothing further
                // off is coarser than it was
                case "medium": msaa = 2; shadowRes = 2048; cascades = 3; SoftShadows = true; break;
                default: msaa = 4; shadowRes = 4096; cascades = 4; SoftShadows = true; softQuality = SoftShadowQuality.High; break;
            }
            // where each piece ends, as a share of the reach: 6 m and 20 m on medium; 4.5 m, 12 m and 28 m on high
            var split3 = new UnityEngine.Vector2(0.1f, 0.33f);
            var split4 = new UnityEngine.Vector3(0.075f, 0.2f, 0.467f);
            if (a.cascade3Split != split3) a.cascade3Split = split3;
            if (a.cascade4Split != split4) a.cascade4Split = split4;
            float cutoff = q == "low" || q == "handheld" ? 0.5f : 0f;
            if (cutoff != SmallCasterCutoff)
            {
                SmallCasterCutoff = cutoff;
                CasterVersion++;
            }
            // MSAA only smooths the outlines of shapes; the stairs left inside them (the net fence's thin lines, far pier
            // posts and palms, bright edges in the shading) are smoothed over the finished picture by SMAA. Not on low or
            // the Deck, where the extra full-screen pass costs more than it gives.
            EdgeSmoothing = q == "high" ? AntialiasingQuality.High : q == "medium" ? AntialiasingQuality.Medium : (AntialiasingQuality?)null;
            // the colour grade and the glow: not on low; a cheaper glow on the Deck and medium
            Grade = q != "low";
            cheapGlow = q == "handheld" || q == "medium";
            ApplyGlow();
            SetSoftShadowQuality(a, softQuality);
            SetShadowDistance(reach);
            if (a.msaaSampleCount != msaa) a.msaaSampleCount = msaa;
            if (a.mainLightShadowmapResolution != shadowRes) a.mainLightShadowmapResolution = shadowRes;
            if (a.shadowCascadeCount != cascades) a.shadowCascadeCount = cascades;
        }

        private static System.Reflection.FieldInfo softField;

        /// <summary>The asset has no public setter for how soft the shadow edges are, only its serialized field.</summary>
        private static void SetSoftShadowQuality(UniversalRenderPipelineAsset a, SoftShadowQuality q)
        {
            try
            {
                softField ??= typeof(UniversalRenderPipelineAsset).GetField("m_SoftShadowQuality", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                softField?.SetValue(a, q);
            }
            catch
            {
                /* keep the asset's own */
            }
        }

        /// <summary>How soft the shadow edges are now, for the smoke test's log.</summary>
        public static string SoftShadowQualityName()
        {
            try
            {
                softField ??= typeof(UniversalRenderPipelineAsset).GetField("m_SoftShadowQuality", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                return softField?.GetValue(Asset)?.ToString() ?? "?";
            }
            catch
            {
                return "?";
            }
        }

        /// <summary>How hard SMAA smooths the edges left over the finished picture, or null for none (SetQuality).</summary>
        public static AntialiasingQuality? EdgeSmoothing = AntialiasingQuality.High;

        /// <summary>
        /// The colour grade and the soft glow round the brightest things (fire, lamps, lit windows, the sun on the water), on
        /// every preset but low (SetQuality). A light touch: a little more contrast and colour, a touch warmer, shadows a
        /// little cool and highlights a little warm. The glow is for dusk and night only (SetGlowMood).
        /// </summary>
        public static bool Grade = true;
        private static Volume gradeVolume;
        private static Bloom bloom;
        /// <summary>the glow at a quarter of the screen's size, with fewer steps (the Deck, medium)</summary>
        private static bool cheapGlow;
        private static float glowNight;

        private static void EnsureGrade()
        {
            if (gradeVolume != null) return;
            var go = new GameObject("Colour grade and glow");
            UnityEngine.Object.DontDestroyOnLoad(go);
            gradeVolume = go.AddComponent<Volume>();
            gradeVolume.isGlobal = true;
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            var adjust = p.Add<ColorAdjustments>(true);
            adjust.contrast.Override(6f);
            adjust.saturation.Override(8f);
            p.Add<WhiteBalance>(true).temperature.Override(2f);
            var tone = p.Add<SplitToning>(true);
            tone.shadows.Override(new UnityEngine.Color(0.45f, 0.5f, 0.62f));
            tone.highlights.Override(new UnityEngine.Color(0.56f, 0.53f, 0.49f));
            bloom = p.Add<Bloom>(true);
            bloom.scatter.Override(0.65f);
            bloom.tint.Override(new UnityEngine.Color(1f, 0.93f, 0.82f));
            bloom.highQualityFiltering.Override(false);
            bloom.threshold.Override(0.95f);
            bloom.intensity.Override(0f);
            bloom.downscale.Override(BloomDownscaleMode.Half);
            bloom.maxIterations.Override(6);
            gradeVolume.sharedProfile = p;
            ApplyGlow();
        }

        /// <summary>The colour grade and glow on or off whatever the preset (for the -autoshot-glow test, which times both).</summary>
        public static void SetGrade(bool on)
        {
            Grade = on;
            ApplyGlow();
        }

        /// <summary>0 by day, 1 at night: the glow is a night thing (by day the white sand is as bright as the lights), starting lower as it grows.</summary>
        public static void SetGlowMood(double night)
        {
            float n = Mathf.Clamp01((float)night);
            if (Mathf.Abs(n - glowNight) < 0.002f) return;
            glowNight = n;
            ApplyGlow();
        }

        /// <summary>
        /// The glow on, as at night, while the loading screen draws the world (true), then as the time of day has it again
        /// (false). By day the glow is off and URP skips it, so its shaders were compiled at the first dusk: 9 programs and
        /// about 4.5 ms in one frame.
        /// </summary>
        public static void WarmUpGlow(bool on)
        {
            if (on) EnsureGrade();
            warmingGlow = on;
            ApplyGlow();
        }
        private static bool warmingGlow;

        private static void ApplyGlow()
        {
            if (bloom == null) return;
            gradeVolume.enabled = Grade;
            float night = warmingGlow ? 1f : glowNight;
            bloom.threshold.value = Mathf.Lerp(0.95f, 0.72f, night);
            // by day the white sand is as bright as any lamp, so there is no glow: it would only haze the sand
            bloom.intensity.value = Mathf.Lerp(0f, 0.65f, night * night);
            bloom.downscale.value = cheapGlow ? BloomDownscaleMode.Quarter : BloomDownscaleMode.Half;
            bloom.maxIterations.value = cheapGlow ? 4 : 6;
        }

        /// <summary>
        /// Turns SMAA on or off for a camera. A camera that draws a picture of its own on the screen gets it; one stacked
        /// over another is smoothed with the picture underneath (URP takes the stack's smoothing from its base camera).
        /// </summary>
        public static void SetEdgeSmoothing(UnityEngine.Camera cam, bool onScreen)
        {
            var data = cam.GetUniversalAdditionalCameraData();
            if (data == null) return;
            bool on = onScreen && EdgeSmoothing.HasValue;
            var mode = on ? AntialiasingMode.SubpixelMorphologicalAntiAliasing : AntialiasingMode.None;
            if (data.antialiasing != mode) data.antialiasing = mode;
            if (on && data.antialiasingQuality != EdgeSmoothing.Value) data.antialiasingQuality = EdgeSmoothing.Value;
            // URP runs its smoothing in the post-processing pass, with the colour grade and the glow (the one Volume)
            bool post = on || onScreen && Grade;
            if (post && Grade) EnsureGrade();
            if (data.renderPostProcessing != post) data.renderPostProcessing = post;
            // a faint noise over the finished picture breaks up the steps in smooth gradients (the sky at dusk and night
            // showed bands); free once the post-processing pass runs
            if (data.dithering != post) data.dithering = post;
        }

        public static void SetupCamera(UnityEngine.Camera cam)
        {
            var data = cam.GetUniversalAdditionalCameraData();
            if (data == null) return;
            data.renderShadows = true;
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            data.requiresDepthOption = CameraOverrideOption.Off;
            data.requiresColorOption = CameraOverrideOption.Off;
        }

        /// <summary>Makes a camera draw on its own again (a base camera), if it was last stacked over another.</summary>
        public static void MakeBase(UnityEngine.Camera cam)
        {
            var data = cam.GetUniversalAdditionalCameraData();
            if (data != null && data.renderType != CameraRenderType.Base) data.renderType = CameraRenderType.Base;
        }

        /// <summary>Stacks a camera over a base camera: it draws into the same picture after it, its depth cleared first.</summary>
        public static void StackOver(UnityEngine.Camera overlay, UnityEngine.Camera under)
        {
            var od = overlay.GetUniversalAdditionalCameraData();
            var ud = under.GetUniversalAdditionalCameraData();
            if (od == null || ud == null) return;
            // an overlay camera clears the depth first by default (its clearDepth, which only the inspector sets)
            if (od.renderType != CameraRenderType.Overlay) od.renderType = CameraRenderType.Overlay;
            var stack = ud.cameraStack;
            if (stack != null && !stack.Contains(overlay)) stack.Add(overlay);
        }

        /// <summary>Takes the cameras that were not stacked over this one this frame off its stack.</summary>
        public static void KeepStacked(UnityEngine.Camera cam, System.Collections.Generic.HashSet<UnityEngine.Camera> stacked)
        {
            var data = cam.GetUniversalAdditionalCameraData();
            var stack = data != null && data.renderType == CameraRenderType.Base ? data.cameraStack : null;
            if (stack == null || stack.Count == 0) return;
            // a loop, not RemoveAll with a lambda: the lambda's capture of `stacked` made an object on every call, for every
            // camera every frame, even when the stack was empty
            for (int i = stack.Count - 1; i >= 0; i--)
                if (stack[i] == null || !stacked.Contains(stack[i])) stack.RemoveAt(i);
        }

        public static void RenderTo(UnityEngine.Camera cam, RenderTexture rt)
        {
            var req = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
            else
            {
                cam.targetTexture = rt;
                cam.Render();
                cam.targetTexture = null;
            }
        }
    }
}
