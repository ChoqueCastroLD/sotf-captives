using System.IO;
using RedLoader;
using SonsSdk;
using UnityEngine;
using UnityEngine.Localization.Settings;

namespace Captives;

// Everything the mod shows, in the language the player has chosen for the game (Assets/Words.txt; English when the game's
// language is not in there).
//
// Inside, everything stays English: what is saved, what goes over the network and what the mod compares. A text is only
// translated on its way to the screen. That way everyone on a server reads their own language, and an old note is in the
// new one as soon as the player changes it.
static class Lang
{
    // The columns of the list, by the language they are for. (0: English, nothing to do.)
    static readonly string[] Codes = { "en", "es", "fr", "pt", "zh", "zh-Hant" };
    static int _own, _read = -1;
    static bool _known;

    static readonly Dictionary<string, string> Words = new(), Done = new();
    static readonly List<Form> Forms = new(), Last = new();
    // Things that only have the game's own name, by that name.
    static readonly Dictionary<string, int> Things = new();

    // A text with gaps: "Feed {1}". Bits has one more entry than Gaps.
    sealed class Form
    {
        public string[] Bits;
        // (Which number a gap has, and what may stand in it: ' ' a name, '#' a number, '~' something from the list, '?' anything.)
        public (int No, char Is)[] Gaps;
        public string To;
    }

    static readonly List<object> Pinned = new();
#if DEBUG
    // (For testing: what it had no words for.)
    public static readonly HashSet<string> Missed = new();
#endif

    // Listens for the player changing the language. (At the title, once: a dedicated server shows nothing.)
    public static void Init()
    {
        if (Camp.Ds || Pinned.Count > 0) return;
        try
        {
            Il2CppSystem.Action<UnityEngine.Localization.Locale> on = (Action<UnityEngine.Localization.Locale>)(_ => Later().RunCoro());
            Pinned.Add(on);
            LocalizationSettings.Instance.add_OnSelectedLocaleChanged(on);
        }
        catch (Exception e) { Pinned.Add(e); Captives.Once(e); }
        Changed();
    }

    // (Not in the middle of the game's own change: its tables are only there once that is over.)
    static System.Collections.IEnumerator Later()
    {
        yield return null;
        yield return null;
        Captives.Safe(Changed);
    }

    static void Changed()
    {
        _known = false;
        Done.Clear();
        if (Own != _read) Read();
        Config.Label();
        Buildings.Label();
        Radio.Label();
    }

    static int Own
    {
        get
        {
            if (_known) return _own;
            _known = true;
            if (Camp.Ds) return _own = 0;
            try
            {
                var code = LocalizationSettings.SelectedLocale?.Identifier.Code ?? "en";
                _own = Array.IndexOf(Codes, code);
                if (_own < 0) _own = Mathf.Max(0, Array.IndexOf(Codes, code.Split('-')[0]));
            }
            catch (Exception e) { _own = 0; Captives.Once(e); }
            return _own;
        }
    }

    static void Read()
    {
        _read = Own;
        Words.Clear();
        Forms.Clear();
        Last.Clear();
        if (_read <= 0) return;
        using var s = typeof(Lang).Assembly.GetManifestResourceStream("Captives.Words.txt");
        using var r = new StreamReader(s);
        while (r.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var c = line.Split(" | ");
            if (c.Length <= _read) continue;
            var (from, to) = (c[0].Replace("\\n", "\n"), c[_read].Replace("\\n", "\n"));
            var last = from[0] == '@';
            if (last) from = from[1..];
            if (from.Contains('{')) (last ? Last : Forms).Add(Make(from, to));
            else Words.TryAdd(from, to);
        }
    }

    static Form Make(string from, string to)
    {
        var bits = new List<string>();
        var gaps = new List<(int, char)>();
        var at = 0;
        while (from.IndexOf('{', at) is var i and >= 0)
        {
            var end = from.IndexOf('}', i);
            bits.Add(from[at..i]);
            gaps.Add((from[end - 1] - '0', end - i > 2 ? from[i + 1] : ' '));
            at = end + 1;
        }
        bits.Add(from[at..]);
        return new Form { Bits = bits.ToArray(), Gaps = gaps.ToArray(), To = to };
    }

    // The game's handwriting only has the Chinese characters of the game's own notes, and leaves the others blank. Its plain
    // one has them all. (Null: the usual one will do.)
    static TMPro.TMP_FontAsset _font;
    static int _fontOf;
    public static TMPro.TMP_FontAsset Font
    {
        get
        {
            if (Own < 4) return null;
            if (_fontOf == _own && _font) return _font;
            _fontOf = _own;
            var name = _own == 4 ? "NotoSansSC-Regular SDF" : "NotoSansTC-Regular SDF";
            foreach (var f in Resources.FindObjectsOfTypeAll<TMPro.TMP_FontAsset>()) if (f.name == name) return _font = f;
            return _font = null;
        }
    }

    // What has no word of ours goes by the name the game has for it, in its language as well.
    public static void Thing(string word, int item) => Things[word] = item;

    // ---- a text, on its way to the screen ----

    public static string Tr(string s)
    {
        if (Own <= 0 || string.IsNullOrEmpty(s)) return s;
        if (Done.TryGetValue(s, out var t)) return t;
        if (Done.Count > 600) Done.Clear();
        return Done[s] = Marked(s);
    }

    // What stands between the tags, one piece after the other.
    static string Marked(string s)
    {
        if (!s.Contains('<')) return Spaced(s);
        var sb = new System.Text.StringBuilder();
        for (var at = 0; at < s.Length;)
        {
            var i = s.IndexOf('<', at);
            if (i < 0) i = s.Length;
            if (i > at) sb.Append(Spaced(s[at..i]));
            if (i == s.Length) break;
            var end = s.IndexOf('>', i);
            end = end < 0 ? s.Length : end + 1;
            sb.Append(s, i, end - i);
            at = end;
        }
        return sb.ToString();
    }

    // The spaces and empty lines around it stay as they are; what isn't known as a whole goes line by line.
    static string Spaced(string s)
    {
        var from = 0;
        var to = s.Length;
        while (from < to && char.IsWhiteSpace(s[from])) from++;
        while (to > from && char.IsWhiteSpace(s[to - 1])) to--;
        if (from == to) return s;
        var core = s[from..to];
        var whole = true;
        string One(string l) { var t = Find(l, out var all); whole &= t != null && all; return t ?? l; }
        var t = core.Contains('\n') && !Words.ContainsKey(core) ? string.Join("\n", core.Split('\n').Select(l => l.Length == 0 ? l : One(l))) : One(core);
#if DEBUG
        if (!whole) Missed.Add(core);
#endif
        return s[..from] + t + s[to..];
    }

    // Null: nothing in it is known. (all: every word of it is.)
    static string Find(string s, out bool all)
    {
        all = true;
        if (Words.TryGetValue(s, out var t)) return t;
        if (Things.TryGetValue(s, out var item) && Title(item) is { } title) return title;
        if (!s.Any(char.IsLetter)) return s;
        foreach (var f in Forms) if (Fit(f, s) is { } x) return x;
        if ((Parts(s, ", ", _own >= 4 ? "，" : ", ", out all) ?? Parts(s, " + ", " + ", out all) ?? Parts(s, " and ", null, out all)) is { } y) return y;
        all = true;
        foreach (var f in Last) if (Fit(f, s) is { } x) return x;
        all = false;
        return null;
    }

    static string Parts(string s, string by, string with, out bool all)
    {
        all = false;
        if (!s.Contains(by)) return null;
        var l = s.Split(by);
        var some = false;
        all = true;
        for (var i = 0; i < l.Length; i++)
        {
            var t = Find(l[i], out var whole);
            all &= t != null && whole;
            if (t == null) continue;
            some |= l[i].Any(char.IsLetter);
            l[i] = t;
        }
        return some ? with != null ? string.Join(with, l) : l.Aggregate(And) : null;
    }

    static string And(string a, string b) => _own switch
    {
        // (Spanish has another one in front of an i.)
        1 => a + (b.StartsWith("i", StringComparison.OrdinalIgnoreCase) || b.StartsWith("hi") && !b.StartsWith("hie") ? " e " : " y ") + b,
        2 => a + " et " + b, 3 => a + " e " + b, _ => a + "和" + b,
    };

    static string Fit(Form f, string s)
    {
        if (!s.StartsWith(f.Bits[0], StringComparison.Ordinal) || !s.EndsWith(f.Bits[^1], StringComparison.Ordinal)) return null;
        var got = new string[10];
        if (!Gap(f, s, 0, f.Bits[0].Length, got)) return null;
        var t = f.To;
        for (var i = 1; i < got.Length; i++)
        {
            if (got[i] == null) continue;
            // (French: "de Rook", but "d'Ashwater".)
            if (t.Contains("de~{" + i)) t = t.Replace("de~", got[i].Length > 0 && "aeiouyhéèêâîôûAEIOUYHÉÈÊÂÎÔÛ".Contains(got[i][0]) ? "d'" : "de ");
            t = t.Replace("{" + i + "}", got[i]);
        }
        return t;
    }

    // Fills one gap after the other, each with as little as will do.
    static bool Gap(Form f, string s, int k, int at, string[] got)
    {
        if (k == f.Gaps.Length) return at == s.Length;
        var next = f.Bits[k + 1];
        var end = k == f.Gaps.Length - 1;
        for (var i = at + 1; i <= s.Length - next.Length; i++)
        {
            if (end) i = s.Length - next.Length;
            else { i = s.IndexOf(next, i, StringComparison.Ordinal); if (i < 0) return false; }
            if (i > at && Fill(f.Gaps[k].Is, s[at..i]) is { } word)
            {
                got[f.Gaps[k].No] = word;
                if (Gap(f, s, k + 1, i + next.Length, got)) return true;
            }
            if (end) return false;
        }
        return false;
    }

    static string Fill(char what, string s)
    {
        switch (what)
        {
            case ' ': return s;
            case '#': return s.All(char.IsDigit) ? s : null;
            case '?': return Find(s, out _) ?? s;
            default: return Find(s, out var all) is { } t && all && s.Any(char.IsLetter) ? t : null;
        }
    }

    static string Title(int item)
    {
        try
        {
            var key = Sons.Items.Core.ItemDatabaseManager.ItemById(item)?._uiData?._translationKey;
            return string.IsNullOrEmpty(key) ? null : LocalizationTools.ItemsTable?.GetEntry(key)?.LocalizedValue is { Length: > 0 } s ? s.ToLowerInvariant() : null;
        }
        catch (Exception e) { Captives.Once(e); return null; }
    }
}
