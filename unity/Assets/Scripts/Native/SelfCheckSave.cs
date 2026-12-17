using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

/// <summary>
/// -autoshot-selfcheck: the save format has a version number (Snapshot.v) but nothing to prove a change to the save
/// classes still loads the saves players already have. Two checks:
/// - "a committed v1 save still loads": reads Assets/SaveFixtures/save-v1-2026.json, a real save made by a past build
///   (day 6), with MissingMemberHandling.Error: a key in the old file the save classes no longer know throws, so a
///   renamed or removed field fails the check whatever its name. When the format changes on purpose, re-save in game
///   and commit the new fixture. The fixture is not packed into builds; see FindFixture for where the check looks
///   for it, and "-savefixtures <dir>" for a build run away from the project.
/// - "every save in the folder still loads": whatever is in Storage.Folder is read with readSave. The test setup points
///   Storage at the autoshot folder (AutoShot.cs), so this reads saves earlier test runs left there, not the player's
///   own; on a fresh machine it passes, saying how many it checked.
/// </summary>
internal static class SelfCheckSave
{
    internal static IEnumerable<(string name, Func<string> run)> Checks()
    {
        yield return ("A committed v1 save still loads", FixtureCheck);
        yield return ("Every save in the folder still loads", RealSavesCheck);
    }

    /// <summary>
    /// Read with MissingMemberHandling.Error instead of Ignore: a key in the old file that the save classes no longer
    /// know throws, so renaming a field fails the check even where the empty-value assertions below would not see it.
    /// </summary>
    private static readonly JsonSerializerSettings StrictJson = new JsonSerializerSettings
    {
        ObjectCreationHandling = ObjectCreationHandling.Replace,
        NullValueHandling = NullValueHandling.Ignore,
        MissingMemberHandling = MissingMemberHandling.Error,
    };

    private static string FixtureCheck()
    {
        // outside Resources on purpose: everything there is packed into every build, and this 54 KB dev save has no
        // business in the Steam build. The self-check runs in built games as well, so the fixture is found by
        // searching for the project rather than assumed to sit under Application.dataPath (see FindFixture).
        string path = FindFixture();
        if (path == null) return "the fixture (Assets/SaveFixtures/save-v1-2026.json) was not found; run with \"-savefixtures <dir>\" if this build is away from the project";
        string text;
        try { text = File.ReadAllText(path); }
        catch (Exception e) { return "the fixture could not be read: " + e.Message; }

        Snapshot snap;
        try { snap = JsonConvert.DeserializeObject<Snapshot>(text, StrictJson); }
        catch (Exception e) { return "the committed save has a key the save classes no longer know (a field was renamed or removed?): " + e.Message; }
        if (snap == null) return "the committed save deserialized to null";
        if (snap.v != 1) return $"the committed save says version {snap.v}, expected 1";

        // the values a rename or a retype would quietly lose: MissingMemberHandling.Ignore drops a field the classes no
        // longer know, and the save would load "fine" with the player's progress gone
        var d = snap.data;
        var bad = new List<string>();
        void need(bool ok, string what) { if (!ok) bad.Add(what); }
        need(d != null, "the game data is gone");
        if (d != null)
        {
            need(d.day >= 1, "day");
            need(!string.IsNullOrEmpty(d.gameId), "gameId");
            need(d.found != null && d.found.Count > 0, $"found (it has {d.found?.Count ?? 0} entries)");
            need(d.inventory != null, "inventory");
            need(d.tiers != null && d.tiers.Count == 4, "tiers");
            need(d.pages != null && d.pages.Count > 0, "journal pages");
        }
        need(snap.player != null && !double.IsNaN(snap.player.x), "the player's position");
        need(snap.holes != null, "the dug holes");
        need(snap.items != null, "the buried items");
        if (bad.Count > 0)
            return $"loaded but empty where the save had content ({string.Join(", ", bad)}) — a field was renamed or retyped";

        // and it must survive the write side too: serialize and read back the same values
        try
        {
            var json = JsonConvert.SerializeObject(snap, SaveGame.Json);
            var back = JsonConvert.DeserializeObject<Snapshot>(json, SaveGame.Json);
            if (back == null || back.data == null) return "the save did not survive a round trip";
            if (Math.Abs(back.data.coins - d.coins) > 1e-9) return "coins changed in the round trip";
            if (back.player == null || Math.Abs(back.player.x - snap.player.x) > 1e-9) return "the player's position changed in the round trip";
            if ((back.items?.Count ?? -1) != (snap.items?.Count ?? -1)) return "the buried items changed count in the round trip";
        }
        catch (Exception e) { return "the round trip threw: " + e.Message; }
        return null;
    }

    /// <summary>
    /// Where the fixture is. It lives in Assets/SaveFixtures, which is not packed into builds, but this check runs in
    /// built games too (the -autoshot harness runs the whole self-check there), and in a build Application.dataPath is
    /// the game's own data folder, not the project's. So: "-savefixtures <dir>" first, for a build copied somewhere
    /// without the project — the folder that holds SaveFixtures, or the SaveFixtures folder itself; then the data
    /// folder itself, which is the project's Assets folder in the editor; then upward from it, looking for a folder
    /// that holds SaveFixtures, Assets/SaveFixtures or unity/Assets/SaveFixtures (a build under unity/Builds finds the
    /// project three levels up; the copy npm run dist:unity lays out in release/unity-win-unpacked finds it beside
    /// release, in the repository's unity folder).
    /// </summary>
    private static string FindFixture()
    {
        const string file = "save-v1-2026.json";
        string In(string dir) => File.Exists(Path.Combine(dir, file)) ? Path.Combine(dir, file) : null;
        // the folder that holds SaveFixtures, or the SaveFixtures folder itself
        string From(string dir) => In(dir) ?? (Directory.Exists(Path.Combine(dir, "SaveFixtures")) ? In(Path.Combine(dir, "SaveFixtures")) : null);

        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-savefixtures");
        if (i >= 0 && i + 1 < args.Length) return From(args[i + 1]);

        string up = Application.dataPath;
        for (int level = 0; level < 6 && up != null; level++, up = Path.GetDirectoryName(up))
        {
            var hit = From(up) ?? From(Path.Combine(up, "Assets")) ?? From(Path.Combine(up, "unity", "Assets"));
            if (hit != null) return hit;
        }
        return null;
    }

    private static string RealSavesCheck()
    {
        string dir;
        try { dir = Storage.Folder; }
        catch (Exception e) { return "the saves folder could not be found: " + e.Message; }
        var files = Directory.GetFiles(dir, SaveGame.SLOT_PREFIX + "*.json");
        int read = 0, failed = 0;
        string firstFailure = null;
        foreach (var f in files)
        {
            var id = Path.GetFileNameWithoutExtension(f).Substring(SaveGame.SLOT_PREFIX.Length);
            var snap = SaveGame.readSave(id);
            if (snap == null) { failed++; if (firstFailure == null) firstFailure = id; }
            else read++;
        }
        if (files.Length == 0)
        {
            AutoShot.Trace("the folder holds no saves; nothing was read");
            return null;
        }
        if (failed > 0) return $"{failed} of {files.Length} saves did not load (first: '{firstFailure}')";
        AutoShot.Trace($"{read} saves from the folder all loaded");
        return null;
    }
}