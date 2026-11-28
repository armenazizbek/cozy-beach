#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Command-line and menu build entry points. Both write `Builds/Windows/Tidefinder.exe`.
///   BuildScript.BuildWindows      the release build: IL2CPP (C# compiled to native code) when Unity's IL2CPP module is
///                                 installed, otherwise Mono with a warning
///   BuildScript.BuildWindowsDevelopment  the release build as a development player, for the Unity Profiler
///   BuildScript.BuildWindowsMono  a quick Mono build for testing changes; several minutes faster to make, slower to run
/// </summary>
public static class BuildScript
{
    private const string SCENE_PATH = "Assets/Scenes/Main.unity";
    private const string WINDOWS_OUT = "Builds/Windows/Tidefinder.exe";

    [MenuItem("Tidefinder/Build Windows (x64)")]
    public static void BuildWindows() => Build(preferIl2Cpp: true);

    [MenuItem("Tidefinder/Build Windows (x64, quick Mono)")]
    public static void BuildWindowsMono() => Build(preferIl2Cpp: false);

    [MenuItem("Tidefinder/Build Windows (x64, IL2CPP development, for the Profiler)")]
    public static void BuildWindowsDevelopment() => Build(preferIl2Cpp: true, development: true);

    private static void Build(bool preferIl2Cpp, bool development = false)
    {
        ProjectSetup.Apply();
        EmojiSpriteAssetBuilder.Rebuild();
        // the UI's drawings, rasterised now instead of while the game runs (UI/Native/IconAtlas.cs)
        IconBaker.Bake();
        UiSkinImporter.Apply();
        bool il2cpp = preferIl2Cpp && Il2CppInstalled();
        if (preferIl2Cpp && !il2cpp)
            Debug.LogWarning("IL2CPP is not installed for Windows, so this build uses Mono. Add \"Windows Build Support (IL2CPP)\" in Unity Hub for the faster build.");
        UseBackend(il2cpp);

        var dir = Path.GetDirectoryName(WINDOWS_OUT);
        // Unity will not build IL2CPP over a Mono build or the other way round, so a change of backend starts the
        // (generated, git-ignored) output folder afresh
        bool wasMono = Directory.Exists(Path.Combine(dir, "MonoBleedingEdge"));
        bool wasIl2Cpp = File.Exists(Path.Combine(dir, "GameAssembly.dll"));
        if ((il2cpp && wasMono) || (!il2cpp && wasIl2Cpp)) Directory.Delete(dir, true);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        if (scenes.Length == 0) scenes = new[] { SCENE_PATH };

        var opts = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = WINDOWS_OUT,
            target = BuildTarget.StandaloneWindows64,
            // a development build can be profiled over the network (Unity Profiler on a Steam Deck) and shows GC allocations
            options = development ? BuildOptions.Development | BuildOptions.ConnectWithProfiler : BuildOptions.None,
        };

        var report = BuildPipeline.BuildPlayer(opts);
        var summary = report.summary;
        if (summary.result == BuildResult.Succeeded)
        {
            WriteThirdPartyNotices(dir);
            Debug.Log($"Windows build succeeded ({(il2cpp ? "IL2CPP" : "Mono")}): {Path.GetFullPath(WINDOWS_OUT)} ({summary.totalSize / (1024 * 1024)} MB)");
        }
        else
        {
            throw new Exception($"Windows build failed: {summary.result} ({summary.totalErrors} errors)");
        }
    }

    /// <summary>True when Unity Hub's "Windows Build Support (IL2CPP)" module is installed for this editor.</summary>
    private static bool Il2CppInstalled()
    {
        var engine = BuildPipeline.GetPlaybackEngineDirectory(BuildTarget.StandaloneWindows64, BuildOptions.None);
        return !string.IsNullOrEmpty(engine) && Directory.Exists(Path.Combine(engine, "Variations", "win64_player_nondevelopment_il2cpp"));
    }

    private static void UseBackend(bool il2cpp)
    {
        var target = NamedBuildTarget.Standalone;
        PlayerSettings.SetScriptingBackend(target, il2cpp ? ScriptingImplementation.IL2CPP : ScriptingImplementation.Mono2x);
        if (!il2cpp) return;
        PlayerSettings.SetIl2CppCompilerConfiguration(target, Il2CppCompilerConfiguration.Release);
        // saves are read with Newtonsoft JSON through reflection, so the game's own types must not be stripped away
        PlayerSettings.SetManagedStrippingLevel(target, ManagedStrippingLevel.Minimal);
    }

    /// <summary>The UI's colour emoji and bundled Noto fonts carry open licences that travel with the game.</summary>
    private static void WriteThirdPartyNotices(string buildDir)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Tidefinder uses the following third-party material.");
        const string FLUENT = "Tools/Emoji/LICENSE-fluentui-emoji.txt";
        if (File.Exists(FLUENT))
        {
            sb.AppendLine();
            sb.AppendLine("Fluent Emoji (https://github.com/microsoft/fluentui-emoji), the colour emoji in the menus and HUD:");
            sb.AppendLine();
            sb.AppendLine(File.ReadAllText(FLUENT));
        }
        const string NOTO_OFL = "Assets/Resources/UI/Fonts/OFL-NotoArmenianCJK.txt";
        if (File.Exists(NOTO_OFL))
        {
            sb.AppendLine();
            sb.AppendLine("Noto Sans Armenian, Noto Serif Armenian, and Noto Sans CJK (https://fonts.google.com/noto), bundled for Armenian, Chinese, Japanese, and Korean typography:");
            sb.AppendLine();
            sb.AppendLine(File.ReadAllText(NOTO_OFL));
        }
        if (sb.Length > 60)
            File.WriteAllText(Path.Combine(buildDir, "ThirdPartyNotices.txt"), sb.ToString());
    }
}
#endif
