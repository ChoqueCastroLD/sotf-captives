using UnityEngine;

namespace Captives;

// The storehouse: what the whole colony has, in one place. Everyone brings what they find there and takes from it what
// their work needs, and so do its leaders.
public static class Goods
{
    // In the order they are listed. Bulky things take more room.
    public enum Sort { Stuff, Food, Herbs, Gear }

    public static readonly (Sort Sort, int[] Items)[] Kinds =
    {
        (Sort.Stuff, new[] { 392, 393, 640, 78, 395, 403, 415, 405, 430, 472, 479, 484, 506, 664, 476, 414, 419, 418, 416, 527, 482, 480, 481 }),
        (Sort.Food, new[] { 433, 436, 434, 425, 569, 570, 571, 438, 466, 421, 401, 445, 446, 447, 448, 594, 595, 397, 398, 399 }),
        (Sort.Herbs, new[] { 451, 437, 449, 450, 452, 453, 454, 465, 455, 456 }),
        (Sort.Gear, new[] { 507, 474, 477, 503, 388, 473, 494, 519, 593, 554, 727, 379, 356, 431, 359, 380, 367, Radio.Id }),
        (Sort.Stuff, new[] { 596, 597, 598, 599, 600, 601, 602, 603, 604, 605, 606, 724, 725, 7401, 7402, 7403, 7404 }),
    };

    static Dictionary<int, Sort> _sorts;
    static Dictionary<int, Sort> Sorts
    {
        get
        {
            if (_sorts != null) return _sorts;
            _sorts = new();
            foreach (var (s, items) in Kinds) foreach (var i in items) _sorts[i] = s;
            return _sorts;
        }
    }

    public static bool Takes(int item) => Sorts.ContainsKey(item);
    public static Sort Of(int item) => Sorts.GetValueOrDefault(item);

    // How many of one thing fit.
    public static int Cap(Town t, int item)
    {
        var sheds = t.Count(Site.Storehouse);
        if (sheds == 0 || !Takes(item)) return 0;
        var each = item is 78 or 640 ? 16 : Of(item) == Sort.Gear && item != 507 ? 12 : 60;
        return each * sheds * (t.Knows(Lore.Stores) ? 2 : 1);
    }

    public static int Count(Town t, int item) => t.Store.GetValueOrDefault(item);
    public static int Room(Town t, int item) => Mathf.Max(0, Cap(t, item) - Count(t, item));

    // Returns how many went in.
    public static int Add(Town t, int item, int n)
    {
        n = Mathf.Min(n, Room(t, item));
        if (n <= 0) return 0;
        t.Store[item] = Count(t, item) + n;
        Changed(t);
        return n;
    }

    public static bool Take(Town t, int item, int n = 1)
    {
        var has = Count(t, item);
        if (has < n) return false;
        if (has == n) t.Store.Remove(item);
        else t.Store[item] = has - n;
        Changed(t);
        return true;
    }

    // The first of these there is any of (0: none).
    public static int Any(Town t, int[] items)
    {
        foreach (var i in items) if (Count(t, i) > 0) return i;
        return 0;
    }

    public static int Sum(Town t, int[] items)
    {
        var n = 0;
        foreach (var i in items) n += Count(t, i);
        return n;
    }

    static void Changed(Town t)
    {
        t.StoreLeft = 2;
        Scenery.Heaps(t);
    }

    // ---- what is made in the workshop ----

    // Things that can stand in for each other: any berries make spirits, any two herbs a remedy.
    public const int Berries = -1, Herbs = -2;
    static readonly int[] Berry = { 445, 446, 447, 448, 594, 595 }, Herb = { 452, 454, 449, 450, 453, 465, 451 };
    static int[] Means(int item) => item switch { Berries => Berry, Herbs => Herb, _ => null };

    // Steps: how many more of it the page asks for with each pick. Bench: how long it takes, in blows.
    public sealed record Good(int Item, int Makes, int Level, int Steps, int Bench, (int Item, int Count)[] From);

    public static readonly Good[] Made =
    {
        new(403, 2, 2, 5, 5, new[] { (472, 1) }), new(477, 1, 2, 2, 5, new[] { (392, 2), (405, 2) }), new(503, 2, 2, 4, 3, new[] { (392, 2), (415, 1) }),
        new(507, 5, 2, 20, 5, new[] { (392, 2), (479, 1), (393, 1) }), new(474, 1, 3, 2, 6, new[] { (392, 3), (393, 1), (403, 1) }), new(494, 1, 3, 2, 8, new[] { (405, 6), (403, 1) }),
        new(414, 1, 3, 4, 5, new[] { (Berries, 8) }), new(455, 1, 3, 3, 4, new[] { (Herbs, 3) }), new(519, 1, 4, 2, 8, new[] { (472, 2), (403, 1) }),
        new(388, 1, 4, 4, 3, new[] { (414, 1), (415, 1) }), new(Radio.Id, 1, 4, 1, 9, new[] { (416, 1), (527, 1), (418, 1) }),
    };

    public static Good ByItem(int item) => Array.Find(Made, g => g.Item == item);

    static bool Has(Town t, Good g)
    {
        foreach (var (item, n) in g.From) if ((Means(item) is { } any ? Sum(t, any) : Count(t, item)) < n) return false;
        return true;
    }

    // What the workshop is short of and could make now: the emptiest first.
    public static Good Wanted(Town t)
    {
        Good best = null;
        var least = 1f;
        foreach (var g in Made)
        {
            if (t.Level < g.Level || t.Keep.GetValueOrDefault(g.Item) is not (var keep and > 0)) continue;
            var full = (float)Count(t, g.Item) / keep;
            if (full >= least || Room(t, g.Item) < g.Makes || !Has(t, g)) continue;
            least = full;
            best = g;
        }
        return best;
    }

    // Takes what goes into it out of the storehouse.
    public static bool Use(Town t, Good g)
    {
        if (!Has(t, g)) return false;
        foreach (var (item, count) in g.From)
        {
            var any = Means(item) ?? new[] { item };
            for (var n = 0; n < count; n++) if (Any(t, any) is var i and > 0) Take(t, i);
        }
        return true;
    }

    public static string Recipe(Good g) => string.Join(" + ", g.From.Select(f => f.Item switch { Berries => f.Count + " berries", Herbs => f.Count + " herbs", _ => Towns.Named(f.Item, f.Count) }));

    // ---- what players put in and take out (on the host) ----

    public static void Put(ulong player, Town t, int item, int n)
    {
        n = Mathf.Clamp(n, 1, 200);
        var got = t != null && Towns.Leads(player, t) ? Add(t, item, n) : 0;
        if (got < n) Net.GiveTo(player, item, n - got);
        if (got > 0 && t.Barn is { } b) Fx.Sound(Fx.Drop, b.Pos + Vector3.up);
    }

    public static void Fetch(ulong player, Town t, int item, int n)
    {
        n = Mathf.Min(Mathf.Clamp(n, 1, 200), Count(t, item));
        if (n <= 0 || !Towns.Leads(player, t) || !Take(t, item, n)) return;
        Net.GiveTo(player, item, n);
    }

    // "Always keep this many of it."
    public static void Order(Town t, int item, int n)
    {
        if (ByItem(item) == null) return;
        n = Mathf.Clamp(n, 0, Mathf.Max(0, Cap(t, item)));
        if (n == 0) t.Keep.Remove(item);
        else t.Keep[item] = n;
        t.StoreLeft = 2;
    }
}
