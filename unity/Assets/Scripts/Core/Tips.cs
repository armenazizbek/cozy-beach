using System;
using Newtonsoft.Json;

/// <summary>
/// The first-run tips record (unity/TUTORIAL_PLAN.md, G): whether this profile has been asked about tips, and whether the
/// guide is to run. One small file in the saves folder beside the achievements, so Steam Cloud carries it with the saves;
/// not in PlayerPrefs, which the cloud does not carry and the test runs do not redirect.
///
/// Under -first-run (and after the Editor's "Ask about tips at the next New Game") the question is asked whatever is on
/// disk, and the answer is kept in memory for that launch only, so the real record is never touched. -autoshot runs never
/// read or write it, except -autoshot-tutorial, which starts from its own empty folder.
/// </summary>
public static class Tips
{
    public const string KEY = "tidefinder-tutorial-v1";
    /// <summary>The Editor's SessionState flag for "Ask about tips at the next New Game" (Assets/Editor/TipsMenu.cs).</summary>
    public const string EDITOR_ASK = "Tidefinder.AskAboutTips";

    public class Record
    {
        /// <summary>"tips", "play" or "returning"</summary>
        public string choice;
        /// <summary>"pending" (the guide runs), "done" or "off"</summary>
        public string guide;
    }

    private static bool? firstRunArg;
    /// <summary>Set by the Editor's menu item and by the tutorial test: ask as -first-run does, until the game is closed.</summary>
    internal static bool forceAsk;
    private static Record memory;
    /// <summary>the record as last read from disk or written: the guide asks for it every frame</summary>
    private static Record cached;
    private static bool cacheValid;

    /// <summary>True when the question is asked whatever the record on disk says, and answers are kept in memory.</summary>
    public static bool FirstRun
    {
        get
        {
            firstRunArg ??= Array.IndexOf(Environment.GetCommandLineArgs(), "-first-run") >= 0;
            return firstRunArg.Value || forceAsk;
        }
    }

    /// <summary>False in the test runs, which must leave no record behind and must not depend on one.</summary>
    public static bool Stored => !AutoShot.Active || AutoShot.TutorialRun;

    /// <summary>The record, or null when there is none (or it cannot be read: then the player counts as never asked).</summary>
    public static Record Read()
    {
        if (FirstRun) return memory;
        if (!Stored) return null;
        if (cacheValid) return cached;
        try
        {
            var json = Storage.getItem(KEY);
            var r = string.IsNullOrEmpty(json) ? null : JsonConvert.DeserializeObject<Record>(json);
            cached = r != null && !string.IsNullOrEmpty(r.choice) ? r : null;
        }
        catch
        {
            cached = null;
        }
        cacheValid = true;
        return cached;
    }

    /// <summary>Reads the record from disk again next time (for the tests, which remove it behind the game's back).</summary>
    internal static void ClearCache() => cacheValid = false;

    public static void Write(string choice, string guide)
    {
        var r = new Record { choice = choice, guide = guide };
        if (FirstRun) memory = r;
        else if (Stored)
        {
            Storage.setItem(KEY, JsonConvert.SerializeObject(r));
            cached = r;
            cacheValid = true;
        }
    }

    /// <summary>For the tutorial test: forget the in-memory answer, so the next New Game asks again.</summary>
    internal static void ForgetMemory() => memory = null;

    /// <summary>Takes up the Editor's "Ask about tips at the next New Game", once.</summary>
    public static void TakeEditorAsk()
    {
#if UNITY_EDITOR
        if (UnityEditor.SessionState.GetBool(EDITOR_ASK, false))
        {
            UnityEditor.SessionState.EraseBool(EDITOR_ASK);
            forceAsk = true;
            memory = null;
        }
#endif
    }
}
