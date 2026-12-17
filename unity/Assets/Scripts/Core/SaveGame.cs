using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

// Port of src/core/SaveGame.ts. The JSON shape is unchanged, so saves from the browser and desktop builds load here too.

public class SavedItem
{
    public string defId;
    public double x, z, targetDepth;
    public bool collected;
}

public class PlayerPose
{
    public double x, z, yaw, pitch;
}

public class CastleSave
{
    /// <summary>the middle of the site, how worn it is (1 fresh), and the seed of its name. `stage` is only read from old
    /// saves, which kept one of the four classic designs: such a castle loads as a single classic piece at that stage.</summary>
    public double x, z, stage, hp;
    public double? seed;
    /// <summary>what it is built of (null in saves from before pieces)</summary>
    public List<PieceSave> pieces;
    /// <summary>which arcs of the moat are cut (a bit each), the moat's radius, and how full of water it is (0..1)</summary>
    public int moat;
    public double moatR, water;
    /// <summary>when it was started (GameData.treeClock, in days), and whether it was raining then</summary>
    public double born;
    public bool rain;
}

/// <summary>One piece of a sandcastle (unity/SANDCASTLE_PLAN.md): see Piece in World/Sandcastles.cs.</summary>
public class PieceSave
{
    public int id;
    public string k;
    public double x, z, r;
    public int lv, on = -1, a = -1, b = -1, q = 1, s, st, c;
    public string sty;
}

public class DogSave
{
    public int target;
}

public class VehicleSave
{
    public double x, z, heading;
}

public class XZ
{
    public double x, z;
}

/// <summary>Everything needed to put the world back exactly as the player left it.</summary>
public class Snapshot
{
    public int v = 1;
    public double savedAt;
    public GameData data;
    public PlayerPose player;
    public int tool;
    public bool radio;
    /// <summary>which radio station was playing</summary>
    public int? radioTrack;
    /// <summary>time of day in [0,1)</summary>
    public double? dayTime;
    /// <summary>the beach resolution it was saved on; holes from another map size cannot be reused</summary>
    public int? size;
    /// <summary>where the player dug, for the map</summary>
    public List<double[]> holes;
    public XZ waypoint;
    /// <summary>planted marker flags</summary>
    public List<double[]> flags;
    /// <summary>sand castles on the beach, with how worn down they are</summary>
    public List<CastleSave> castles;
    /// <summary>the find the dog is working on: its index in the item list, or -1</summary>
    public DogSave dog;
    public VehicleSave cart;
    public VehicleSave boat;
    /// <summary>which sea chests have already been hauled in</summary>
    public List<bool> chests;
    public List<SavedItem> items = new List<SavedItem>();
    /// <summary>sparse list of [vertex index, dug depth] for every changed sand vertex</summary>
    public List<double[]> dug = new List<double[]>();
    /// <summary>the holes packed into one text (<see cref="Beach.exportDugPacked"/>); saves from older versions have the list above instead</summary>
    public string dugPacked;
}

/// <summary>The small summary shown in the save list; the heavy snapshot lives under its own key.</summary>
public class SaveMeta
{
    public string id, name;
    public double savedAt, coins, finds;
    /// <summary>the game it belongs to (null for saves made before games had ids), its number and the day it reached</summary>
    public string gameId;
    public int gameNo, day;
    /// <summary>made by the game itself, not by the player</summary>
    public bool auto;
}

public static class SaveGame
{
    private const string INDEX_KEY = "cozy-treasure-hunter-saves-v3";
    /// <summary>internal for SelfCheckSave, which reads the player's save folder itself</summary>
    internal const string SLOT_PREFIX = "cozy-treasure-hunter-slot-";
    private const string OLD_KEY = "cozy-treasure-hunter-save-v2";

    /// <summary>
    /// The single slot every game once shared for its autosave. Nothing writes to it now; a save that is still there is
    /// listed and loads like any other.
    /// </summary>
    public const string AUTOSAVE_ID = "autosave";

    /// <summary>How many autosaves each game keeps. They are written in turn, so a save cut off half-way leaves the other.</summary>
    public const int AUTOSAVES_PER_GAME = 2;

    /// <summary>The id of autosave `n` (0 or 1) of a game.</summary>
    public static string autosaveId(string gameId, int n) => $"auto-{gameId}-{n}";

    /// <summary>Gives a game that has never been saved its id and the next free number. Returns true if it was new.</summary>
    public static bool claimGameId(GameData data)
    {
        if (!string.IsNullOrEmpty(data.gameId)) return false;
        data.gameId = Base36((long)JS.DateNow()) + Base36((long)Math.Floor(JS.Random() * 1e6));
        var used = readIndex().Select(m => m.gameNo).DefaultIfEmpty(0).Max();
        data.gameNo = Math.Max(used, 0) + 1;
        return true;
    }

    /// <summary>The autosave slot to write next for a game: an empty one, or else the older of its two.</summary>
    public static string nextAutosaveId(string gameId)
    {
        var mine = readIndex().Where(m => m.gameId == gameId && m.auto).ToDictionary(m => m.id, m => m.savedAt);
        string best = null;
        double oldest = double.PositiveInfinity;
        for (int n = 0; n < AUTOSAVES_PER_GAME; n++)
        {
            var id = autosaveId(gameId, n);
            if (!mine.TryGetValue(id, out var at)) return id;
            if (at < oldest)
            {
                oldest = at;
                best = id;
            }
        }
        return best;
    }

    /// <summary>The words under a save's name in the save list: the game, the day, when, the purse and the finds.</summary>
    public static string describe(SaveMeta m)
    {
        var parts = new List<string>();
        if (m.gameNo > 0) parts.Add(Loc.F("save.game_no", m.gameNo));
        if (m.day > 0) parts.Add(Loc.F("save.day_no", m.day));
        parts.Add(timeLabel(m.savedAt));
        parts.Add($"{m.coins}g");
        parts.Add(Loc.F("save.kinds_found", m.finds));
        return string.Join(" · ", parts);
    }

    /// <summary>Display name of a save (localizes built-in "Autosave", keeps player-entered names verbatim).</summary>
    public static string displayName(SaveMeta m)
    {
        if (m == null) return "";
        if (m.auto && (string.IsNullOrEmpty(m.name) || m.name == "Autosave")) return Loc.T("save.autosave", "Autosave");
        if (m.name == "Earlier save") return Loc.T("save.earlier", "Earlier save");
        if (m.name == "Unnamed save") return Loc.T("save.unnamed", "Unnamed save");
        return m.name;
    }

    public static readonly JsonSerializerSettings Json = new JsonSerializerSettings
    {
        ObjectCreationHandling = ObjectCreationHandling.Replace,
        NullValueHandling = NullValueHandling.Ignore,
        MissingMemberHandling = MissingMemberHandling.Ignore,
    };

    private static List<SaveMeta> readIndex()
    {
        try
        {
            var raw = Storage.getItem(INDEX_KEY);
            return raw != null ? JsonConvert.DeserializeObject<List<SaveMeta>>(raw, Json) ?? new List<SaveMeta>() : new List<SaveMeta>();
        }
        catch
        {
            return new List<SaveMeta>();
        }
    }

    private static bool writeIndex(List<SaveMeta> list) => Storage.setItem(INDEX_KEY, JsonConvert.SerializeObject(list, Json));

    /// <summary>Brings the earlier single-slot save along, once.</summary>
    private static void migrateOld()
    {
        try
        {
            var raw = Storage.getItem(OLD_KEY);
            if (raw == null) return;
            var snap = JsonConvert.DeserializeObject<Snapshot>(raw, Json);
            Storage.removeItem(OLD_KEY);
            if (snap != null && snap.v == 1) writeSave(snap, "Earlier save");
        }
        catch
        {
            /* ignore */
        }
    }

    /// <summary>All saves, newest first.</summary>
    public static List<SaveMeta> listSaves()
    {
        migrateOld();
        return readIndex().OrderByDescending(m => m.savedAt).ToList();
    }

    public static Snapshot readSave(string id)
    {
        try
        {
            var raw = Storage.getItem(SLOT_PREFIX + id);
            if (raw == null)
            {
                UnityEngine.Debug.LogWarning($"Save '{id}': its data file is missing ({SLOT_PREFIX + id}.json).");
                return null;
            }
            var s = JsonConvert.DeserializeObject<Snapshot>(raw, Json);
            if (s == null || s.v != 1) UnityEngine.Debug.LogWarning($"Save '{id}': not a version 1 save.");
            return s != null && s.v == 1 ? s : null;
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogWarning($"Save '{id}' could not be read: {e.Message}");
            return null;
        }
    }

    /// <summary>True when the last load that was asked for found nothing it could use; the game says so instead of quietly starting fresh.</summary>
    public static bool lastLoadFailed { get; private set; }

    private static string Base36(long n)
    {
        const string digits = "0123456789abcdefghijklmnopqrstuvwxyz";
        if (n == 0) return "0";
        var s = "";
        while (n > 0) { s = digits[(int)(n % 36)] + s; n /= 36; }
        return s;
    }

    /// <summary>Saves a snapshot as a new entry, or over the entry `id`. Returns null if storage refused.</summary>
    public static SaveMeta writeSave(Snapshot snap, string name, string id = null, bool auto = false)
    {
        var meta = metaFor(snap, name, id, auto);
        return store(meta, JsonConvert.SerializeObject(snap, Json)) ? meta : null;
    }

    /// <summary>
    /// The autosave: the snapshot becomes text and its files are written on a worker thread, so the game stops for neither.
    /// Its game data is the live one, so only that is written as text here, now, and read back into a copy on the worker;
    /// everything else in it must be its own copy already (Game.autoSave sees to it).
    /// </summary>
    public static void writeSaveInBackground(Snapshot snap, string name, string id = null, bool auto = false)
    {
        var meta = metaFor(snap, name, id, auto);
        string dataJson = JsonConvert.SerializeObject(snap.data, Json);
        snap.data = null;
        System.Threading.ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                snap.data = JsonConvert.DeserializeObject<GameData>(dataJson, Json);
                string json = JsonConvert.SerializeObject(snap, Json);
                if (!store(meta, json)) UnityEngine.Debug.LogWarning($"Autosave '{meta.id}' could not be written.");
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning($"Autosave '{meta.id}' could not be written: {e.Message}");
            }
        });
    }

    /// <summary>
    /// Has the JSON library learn the save's types now, on a worker thread under the loading screen: the first time it meets
    /// a type it looks the type over by reflection, which made the first autosave of a session several milliseconds slower.
    /// </summary>
    public static void warmUp()
    {
        System.Threading.ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                var data = JsonConvert.DeserializeObject<GameData>("{}", Json);
                var snap = new Snapshot { data = data, player = new PlayerPose(), holes = new List<double[]>(), flags = new List<double[]>(), castles = new List<CastleSave>(), chests = new List<bool>() };
                JsonConvert.SerializeObject(snap, Json);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("Save warm-up: " + e.Message);
            }
        });
    }

    /// <summary>Saves and the index are written one at a time (an autosave on its thread and a save from the menu can overlap).</summary>
    private static readonly object writeGate = new object();

    private static bool store(SaveMeta meta, string json)
    {
        lock (writeGate)
        {
            if (!Storage.setItem(SLOT_PREFIX + meta.id, json)) return false;
            var list = readIndex().Where(m => m.id != meta.id).ToList();
            list.Add(meta);
            return writeIndex(list);
        }
    }

    private static SaveMeta metaFor(Snapshot snap, string name, string id, bool auto)
    {
        return new SaveMeta
        {
            id = id ?? Base36((long)JS.DateNow()) + Base36((long)Math.Floor(JS.Random() * 1e4)),
            name = string.IsNullOrWhiteSpace(name) ? "Unnamed save" : name.Trim(),
            savedAt = snap.savedAt,
            coins = snap.data.coins,
            finds = snap.data.found.Count,
            gameId = snap.data.gameId,
            gameNo = snap.data.gameNo,
            day = snap.data.day,
            auto = auto,
        };
    }

    public static void deleteSave(string id)
    {
        lock (writeGate)
        {
            Storage.removeItem(SLOT_PREFIX + id);
            writeIndex(readIndex().Where(m => m.id != id).ToList());
        }
    }

    /// <summary>Loading swaps the whole world, so we remember which save and rebuild the game into it.</summary>
    private static string pendingLoad;

    public static void requestLoad(string id) => pendingLoad = id;

    /// <summary>Returns the save to start from, if the player asked to load one before the game was rebuilt.</summary>
    public static Snapshot takePendingLoad()
    {
        var id = pendingLoad;
        pendingLoad = null;
        var snap = id != null ? readSave(id) : null;
        lastLoadFailed = id != null && snap == null;
        return snap;
    }

    public static string timeLabel(double t)
    {
        var d = DateTimeOffset.FromUnixTimeMilliseconds((long)t).LocalDateTime;
        return d.ToString("MMM d, HH:mm", Loc.Culture);
    }
}
