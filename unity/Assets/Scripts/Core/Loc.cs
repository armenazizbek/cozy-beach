using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;
using UnityEngine;

/// <summary>
/// Runtime localization for Tidefinder. English ("en") is the default and permanent fallback for any missing key.
/// Language tables live at Resources/Localization/{code}.json as flat key -> string dictionaries.
/// </summary>
public static class Loc
{
    public sealed class LangDef
    {
        public string code;
        public string nativeName;
        public string steamCode;
        public string culture;
    }

    public static readonly LangDef[] LANGUAGES =
    {
        new LangDef { code = "en", nativeName = "English", steamCode = "english", culture = "en-US" },
        new LangDef { code = "ru", nativeName = "Русский", steamCode = "russian", culture = "ru-RU" },
        new LangDef { code = "hy", nativeName = "Հայերեն", steamCode = "armenian", culture = "hy-AM" },
        new LangDef { code = "de", nativeName = "Deutsch", steamCode = "german", culture = "de-DE" },
        new LangDef { code = "es", nativeName = "Español", steamCode = "spanish", culture = "es-ES" },
        new LangDef { code = "fr", nativeName = "Français", steamCode = "french", culture = "fr-FR" },
        new LangDef { code = "pt-BR", nativeName = "Português (Brasil)", steamCode = "brazilian", culture = "pt-BR" },
        new LangDef { code = "zh-CN", nativeName = "简体中文", steamCode = "schinese", culture = "zh-CN" },
        new LangDef { code = "ja", nativeName = "日本語", steamCode = "japanese", culture = "ja-JP" },
        new LangDef { code = "ko", nativeName = "한국어", steamCode = "koreana", culture = "ko-KR" },
    };

    public const string DEFAULT = "en";

    private static readonly Dictionary<string, Dictionary<string, string>> cache = new Dictionary<string, Dictionary<string, string>>();
    private static Dictionary<string, string> enTable;
    private static Dictionary<string, string> activeTable;
    private static Dictionary<string, string> uxmlByEnglish;
    private static bool initialized;

    public static string Current { get; private set; } = DEFAULT;
    public static bool IsEnglish => Current == DEFAULT;

    /// <summary>Raised whenever the active language changes.</summary>
    public static event Action Changed;

    /// <summary>Optional "-lang code" command-line override (used for automated multi-language verification).</summary>
    public static string CliLanguage()
    {
        try
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], "-lang", StringComparison.OrdinalIgnoreCase))
                    return Normalize(args[i + 1]);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Loc] reading the -lang argument failed: {e.Message}");
        }
        return null;
    }

    public static string Normalize(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return DEFAULT;
        string c = code.Trim();
        foreach (var l in LANGUAGES)
            if (string.Equals(l.code, c, StringComparison.OrdinalIgnoreCase)
                || string.Equals(l.steamCode, c, StringComparison.OrdinalIgnoreCase))
                return l.code;
        string low = c.ToLowerInvariant().Replace('_', '-');
        if (low.StartsWith("ru")) return "ru";
        if (low.StartsWith("hy") || low == "arm") return "hy";
        if (low.StartsWith("de")) return "de";
        if (low.StartsWith("es") || low == "latam") return "es";
        if (low.StartsWith("fr")) return "fr";
        if (low.StartsWith("pt")) return "pt-BR";
        if (low.StartsWith("zh") || low == "sc" || low == "chs") return "zh-CN";
        if (low.StartsWith("ja") || low == "jp") return "ja";
        if (low.StartsWith("ko") || low == "kr") return "ko";
        return DEFAULT;
    }

    /// <summary>Initializes localization once at startup (before the loading screen is built).</summary>
    public static void Init(string savedCode)
    {
        EnsureEnglish();
        string cli = CliLanguage();
        string target = cli ?? Normalize(savedCode);
        Apply(target, notify: false);
        initialized = true;
    }

    /// <summary>Switches the active language live and updates font fallbacks and caches.</summary>
    public static void SetLanguage(string code)
    {
        EnsureEnglish();
        string target = Normalize(code);
        if (initialized && target == Current && activeTable != null) return;
        Apply(target, notify: true);
    }

    private static void Apply(string code, bool notify)
    {
        Current = code;
        activeTable = code == DEFAULT ? enTable : (LoadTable(code) ?? enTable);
        UiRoot.ApplyLocaleFallbacks(code);
        CanvasFonts.SetLocale(code);
        Controls.ClearSayCache();
        PadText.ClearCache();
        padKeys.Clear();
        hintMemo.Clear();
        if (notify) Changed?.Invoke();
    }

    private static void EnsureEnglish()
    {
        if (enTable != null) return;
        enTable = LoadTable(DEFAULT) ?? new Dictionary<string, string>();
        uxmlByEnglish = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var kv in enTable)
            if (kv.Key.StartsWith("uxml.", StringComparison.Ordinal) && !string.IsNullOrEmpty(kv.Value))
                uxmlByEnglish[kv.Value] = kv.Key;
        if (activeTable == null) activeTable = enTable;
    }

    internal static Dictionary<string, string> LoadTable(string code)
    {
        if (cache.TryGetValue(code, out var hit)) return hit;
        try
        {
            var asset = Resources.Load<TextAsset>("Localization/" + code);
            if (asset == null || string.IsNullOrEmpty(asset.text))
            {
                Debug.LogWarning($"[Loc] Missing localization table Resources/Localization/{code}.json");
                return null;
            }
            var dict = JsonConvert.DeserializeObject<Dictionary<string, string>>(asset.text);
            if (dict == null) return null;
            cache[code] = dict;
            return dict;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Loc] Could not load Localization/{code}.json: {e.Message}");
            return null;
        }
    }

    public static bool HasKey(string key)
    {
        EnsureEnglish();
        return (activeTable != null && activeTable.ContainsKey(key)) || (enTable != null && enTable.ContainsKey(key));
    }

    public static string T(string key, string fallback = null)
    {
        EnsureEnglish();
        if (string.IsNullOrEmpty(key)) return fallback ?? "";
        if (activeTable != null && activeTable.TryGetValue(key, out var v) && !string.IsNullOrEmpty(v)) return v;
        if (enTable != null && enTable.TryGetValue(key, out var ev) && !string.IsNullOrEmpty(ev)) return ev;
        return fallback ?? key;
    }

    private static readonly HashSet<string> formatWarned = new HashSet<string>(StringComparer.Ordinal);
    private static readonly HashSet<string> formatWarnedEn = new HashSet<string>(StringComparer.Ordinal);

    public static string F(string key, params object[] args)
    {
        string fmt = T(key);
        if (args == null || args.Length == 0) return fmt;
        try
        {
            return string.Format(CultureInfo.InvariantCulture, fmt, args);
        }
        catch (FormatException)
        {
            if (enTable != null && enTable.TryGetValue(key, out var ev))
            {
                // the active language's wording does not format; the English one is tried. Either way the translation
                // is broken, and the player sees English for this line: say so once per key, or a bad format string in
                // a translation stays invisible behind text that looks fine.
                if (formatWarned.Add(key)) Debug.LogWarning($"[Loc] '{key}' does not format in '{Current}'; falling back to English for this line");
                try { return string.Format(CultureInfo.InvariantCulture, ev, args); }
                catch (Exception e) { if (formatWarnedEn.Add(key)) Debug.LogWarning($"[Loc] '{key}' does not format in English either ({e.Message}); showing the raw string"); }
            }
            return fmt;
        }
    }

    /// <summary>
    /// Resolves a gameplay hint, picking the controller variant ("key.pad") automatically when a controller is active.
    /// </summary>
    public static string Hint(string key, params object[] args)
    {
        string k = HintKey(key);
        return args != null && args.Length > 0 ? HintMemo(k, args) : T(k);
    }

    // The hint along the bottom is asked for every frame with the same words: the overloads below fill a kept array instead of
    // a new one per call, and the text is formatted again only when its key or its arguments change. Both caches are emptied
    // on a language switch.
    private static readonly object[][] hintArgs = { null, new object[1], new object[2], new object[3], new object[4], new object[5], new object[6], new object[7], new object[8] };
    private static readonly Dictionary<string, string> padKeys = new Dictionary<string, string>(StringComparer.Ordinal);
    private static readonly Dictionary<string, (object[] args, string text)> hintMemo = new Dictionary<string, (object[], string)>(StringComparer.Ordinal);

    public static string Hint(string key) => T(HintKey(key));
    public static string Hint(string key, object a) { var x = hintArgs[1]; x[0] = a; return HintMemo(HintKey(key), x); }
    public static string Hint(string key, object a, object b) { var x = hintArgs[2]; x[0] = a; x[1] = b; return HintMemo(HintKey(key), x); }
    public static string Hint(string key, object a, object b, object c) { var x = hintArgs[3]; x[0] = a; x[1] = b; x[2] = c; return HintMemo(HintKey(key), x); }
    public static string Hint(string key, object a, object b, object c, object d) { var x = hintArgs[4]; x[0] = a; x[1] = b; x[2] = c; x[3] = d; return HintMemo(HintKey(key), x); }
    public static string Hint(string key, object a, object b, object c, object d, object e) { var x = hintArgs[5]; x[0] = a; x[1] = b; x[2] = c; x[3] = d; x[4] = e; return HintMemo(HintKey(key), x); }
    public static string Hint(string key, object a, object b, object c, object d, object e, object f) { var x = hintArgs[6]; x[0] = a; x[1] = b; x[2] = c; x[3] = d; x[4] = e; x[5] = f; return HintMemo(HintKey(key), x); }
    public static string Hint(string key, object a, object b, object c, object d, object e, object f, object g) { var x = hintArgs[7]; x[0] = a; x[1] = b; x[2] = c; x[3] = d; x[4] = e; x[5] = f; x[6] = g; return HintMemo(HintKey(key), x); }
    public static string Hint(string key, object a, object b, object c, object d, object e, object f, object g, object h) { var x = hintArgs[8]; x[0] = a; x[1] = b; x[2] = c; x[3] = d; x[4] = e; x[5] = f; x[6] = g; x[7] = h; return HintMemo(HintKey(key), x); }

    /// <summary>The key a hint is read from: its ".pad" wording while a controller is in use, where there is one.</summary>
    private static string HintKey(string key)
    {
        if (!PadText.pad.on || string.IsNullOrEmpty(key)) return key;
        if (!padKeys.TryGetValue(key, out var k))
        {
            k = HasKey(key + ".pad") ? key + ".pad" : key;
            padKeys[key] = k;
        }
        return k;
    }

    private static string HintMemo(string k, object[] args)
    {
        if (k == null) return F(k, args);
        if (hintMemo.TryGetValue(k, out var m) && m.args.Length == args.Length)
        {
            bool same = true;
            for (int i = 0; i < args.Length && same; i++) same = Equals(m.args[i], args[i]);
            if (same) return m.text;
        }
        string text = F(k, args);
        hintMemo[k] = ((object[])args.Clone(), text);
        return text;
    }

    /// <summary>Translates static English text authored in UXML screens (Resources/UI/Screens/*.uxml).</summary>
    public static string Uxml(string englishText)
    {
        if (string.IsNullOrEmpty(englishText)) return englishText;
        EnsureEnglish();
        if (uxmlByEnglish != null && uxmlByEnglish.TryGetValue(englishText, out var key))
            return T(key, englishText);
        return englishText;
    }

    /// <summary>Culture matching the active language, for formatting save dates.</summary>
    public static CultureInfo Culture
    {
        get
        {
            foreach (var l in LANGUAGES)
            {
                if (l.code != Current) continue;
                try { return CultureInfo.GetCultureInfo(l.culture); }
                catch { break; }
            }
            return CultureInfo.InvariantCulture;
        }
    }

    /// <summary>Options array for the Settings Language selector: [code, nativeName].</summary>
    public static string[][] LanguageOptions()
    {
        var opts = new string[LANGUAGES.Length][];
        for (int i = 0; i < LANGUAGES.Length; i++)
            opts[i] = new[] { LANGUAGES[i].code, LANGUAGES[i].nativeName };
        return opts;
    }

    // ---- Domain helpers ----

    public static string ItemName(string id, string fb = null) => string.IsNullOrEmpty(id) ? (fb ?? "") : T("item." + id + ".name", fb);
    public static string ItemLore(string id, string fb = null) => string.IsNullOrEmpty(id) ? (fb ?? "") : T("item." + id + ".lore", fb);
    public static string ShardSetName(string id, string fb = null) => T("shard_set." + id + ".name", fb);
    public static string ShardSetLore(string id, string fb = null) => T("shard_set." + id + ".lore", fb);
    public static string QuestGiver(string id, string fb = null) => T("quest." + id + ".giver", fb);
    public static string QuestText(string id, string fb = null) => T("quest." + id + ".text", fb);
    public static string MailFrom(string id, string fb = null) => T("mail." + id + ".from", fb);
    public static string MailGreeting(string id, string fb = null) => T("mail." + id + ".greeting", fb);
    public static string MailText(string id, string fb = null) => T("mail." + id + ".text", fb);
    public static string MailSign(string id, string fb = null) => T("mail." + id + ".sign", fb);
    public static string StoryHeading(int idx, string fb = null) => T("story." + idx + ".heading", fb);
    public static string StoryText(int idx, string fb = null) => T("story." + idx + ".text", fb);
    public static string StorySign(int idx, string fb = null) => T("story." + idx + ".sign", fb);
    public static string AchName(string id, string fb = null) => T("ach." + id + ".name", fb);
    public static string AchDesc(string id, string fb = null) => T("ach." + id + ".desc", fb);
    public static string CatchName(string id, string fb = null) => T("catch." + id + ".name", fb);
    public static string CatchHint(string id, string fb = null) => T("catch." + id + ".hint", fb);
    public static string StarName(string id, string fb = null) => T("star." + id + ".name", fb);
    public static string StarLore(string id, string fb = null) => T("star." + id + ".lore", fb);
    public static string JournalGroup(string group) => T("journal.group." + group, group);
    public static string JournalTitle(string id, string fb = null) =>
        id != null && id.StartsWith("star_", StringComparison.Ordinal) ? StarName(id.Substring(5), fb) : T("journal." + id + ".title", fb);
    public static string JournalText(string id, string fb = null) =>
        id != null && id.StartsWith("star_", StringComparison.Ordinal) ? StarLore(id.Substring(5), fb) : T("journal." + id + ".text", fb);
    public static string LuxuryName(string id, string fb = null) => T("luxury." + id + ".name", fb);
    public static string LuxuryDesc(string id, string fb = null) => T("luxury." + id + ".desc", fb);
    public static string DecorName(string id, string fb = null) => T("decor." + id + ".name", fb);
    public static string DecorBlurb(string id, string fb = null) => T("decor." + id + ".blurb", fb);
    public static string TankDecorName(string id, string fb = null) => T("tank." + id + ".name", fb);
    public static string TankDecorBlurb(string id, string fb = null) => T("tank." + id + ".blurb", fb);
    public static string SignText(int idx, string fb = null) => T("sign." + idx, fb);
    public static string TierLabel(string key, string fb = null) => T("tier." + key + ".label", fb);
    public static string TierName(string key, int idx, string fb = null) => T("tier." + key + ".name." + idx, fb);
    public static string TierDesc(string key, int idx, string fb = null) => T("tier." + key + ".desc." + idx, fb);
    public static string StationName(int idx, string fb = null) => T("station." + idx, fb);
    public static string IslandName(int kind, string fb = null) => T("island." + kind, fb);
    public static string CategoryName(string cat) => T("cat." + cat, cat);
    public static string LightName(string mode) => T("light." + (mode ?? "cycle"), mode ?? "");
    public static string OpeningCaption(int idx, string fb = null) => T("opening." + idx, fb);
    public static string LighthouseCaption(int idx, string fb = null) => T("lighthouse.intro." + idx, fb);
    public static string ControlLabel(Act act, string fb = null) => T("ctrl." + act, fb);
    public static string HelpTopicTitle(string id, string fb = null) => T("help." + id + ".title", fb);
    public static string HelpHeading(string id, int bi, string fb = null) => T($"help.{id}.b{bi}.h", fb);
    public static string HelpPara(string id, int bi, string fb = null) => T($"help.{id}.b{bi}.p", fb);
    public static string HelpList(string id, int bi, int li, string fb = null) => T($"help.{id}.b{bi}.l{li}", fb);
    public static string HelpKey(string id, int bi, int ki, int col, string fb = null) => T($"help.{id}.b{bi}.k{ki}.{col}", fb);
}
