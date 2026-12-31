using UnityEngine;
using Random = UnityEngine.Random;

namespace Captives;

// A colony: a place with an altar, the people who belong to it and the players who lead it.
public sealed class Town
{
    public int Id;
    public string Name = "";
    public float X, Y, Z;
    public int Level = 1, Colour = 1, Day, Area;
    public float Faith = 20;
    // Steam ids, the founder first, and what they are called.
    public List<ulong> Leaders = new();
    public List<string> Who = new();
    // What was offered towards the next level, by item (0: sacrifices).
    public Dictionary<int, int> Given = new();
    // What lies in its storehouses, and what its workshop always has ready: how many of each.
    public Dictionary<int, int> Store = new(), Keep = new();
    // What it has learnt at the altar, a bit each.
    public int Learnt;
    // Who is away for it, and where they have got to.
    public Trip Trip;

    // (Not saved from here on.)
    internal Building Altar;
    internal readonly List<Building> Built = new();
    internal float Alarm, TellAt, TellAgain, StoreAt, StoreAgain;
    internal int TellLeft = 3, StoreLeft = 2;
    // When each of its leaders was last at home.
    internal readonly Dictionary<ulong, float> Seen = new();
    // On clients: why nobody can be sent out, by the host's word.
    internal readonly int[] Barred = new int[Trips.Count];

    internal Vector3 Pos => new(X, Y, Z);
    internal float Range => Towns.Ranges[Mathf.Clamp(Level, 1, Towns.Top)];
    internal int Most => Mathf.Max(1, Mathf.RoundToInt(Towns.People[Mathf.Clamp(Level, 1, Towns.Top)] * Towns.Size));
    internal string Kind => Towns.Kinds[Mathf.Clamp(Level, 1, Towns.Top)];
    internal string Founder => Who.Count > 0 && Who[0].Length > 0 ? Who[0] : "someone";
    internal Color Dye => Wardrobe.Bands[Mathf.Clamp(Colour, 1, Wardrobe.Bands.Length - 1)].Tint;

    internal bool Has(Vector3 p, float more = 0) => Fx.Flat(p - Pos).sqrMagnitude < (Range + more) * (Range + more);

    // How many of each building stand (counted once a second, or when one is added or gone).
    readonly int[] _count = new int[32];
    float _countAt = -1;
    int _countOf;

    internal int Count(Site s)
    {
        if (Time.time > _countAt || Built.Count != _countOf)
        {
            _countAt = Time.time + 1;
            _countOf = Built.Count;
            Array.Clear(_count);
            foreach (var b in Built) if (b.Root) _count[(int)b.Kind]++;
        }
        return _count[(int)s];
    }

    internal int Beds
    {
        get
        {
            var n = 0;
            foreach (var b in Built) if (b.Root && b.Kind is Site.Tent or Site.Hut) n += b.D.Beds.Length;
            return n;
        }
    }

    // Everyone who belongs here, whoever is tied at its stakes included.
    internal int Folk
    {
        get
        {
            var n = 0;
            foreach (var c in Camp.All) if (c.R.Town == Id && c.R.Stage != Stage.Escaped) n++;
            return n;
        }
    }

    internal bool Room => Folk < Most;
    internal bool Knows(Lore l) => (Learnt >> (int)l & 1) != 0;
    internal Building Barn => First(Site.Storehouse);
    internal Building First(Site s)
    {
        foreach (var b in Built) if (b.Root && b.Kind == s) return b;
        return null;
    }
    internal int Meals { get { var n = 0; foreach (var b in Built) if (b.Root) n += b.Food.Count; return n; } }

    // One meal out of the fullest trough.
    internal bool Meal()
    {
        Building trough = null;
        foreach (var b in Built) if (b.Root && b.Kind == Site.Trough && b.Food.Count > (trough?.Food.Count ?? 0)) trough = b;
        return trough != null && Buildings.Take(trough) > 0;
    }
}

public static class Towns
{
    public const int Top = 5;
    public const float Apart = 122;
    public static readonly string[] Kinds = { "", "camp", "settlement", "village", "stronghold", "kingdom" };
    public static readonly int[] People = { 0, 4, 6, 8, 10, 12 };
    public static readonly float[] Ranges = { 0, 25, 33, 42, 50, 60 };

    // What a colony has to have, and what has to be offered at its altar, before it can become more (by the level it is at).
    sealed record Step(int Beds, Site[] Built, (int Item, int Count)[] Gifts, int Blood, int Learnt = 0);

    static readonly Step[] Steps =
    {
        null,
        new(2, new[] { Site.Trough }, new[] { (Design.Stick, 20), (Design.Rock, 10) }, 3),
        new(4, new[] { Site.Storehouse, Site.Infirmary, Site.Stake }, new[] { (Design.Cloth, 10), (Design.Rope, 6), (Design.Bone, 12) }, 6),
        new(6, new[] { Site.Workshop, Site.Temple, Site.Tower }, new[] { (Design.Bone, 16), (Design.Hide, 5) }, 10),
        new(10, new[] { Site.Kitchen }, new[] { (664, 12), (Design.Cloth, 30), (479, 20) }, 15, 6),
        null,
    };

    // What counts as a sacrifice, and for how much.
    public static readonly Dictionary<int, int> Blood = new() { [482] = 2, [Design.Skull] = 1, [480] = 1, [481] = 1 };
    public const int Life = 5;

    public static List<Town> All = new();
    public static float Size => Net.Client ? Net.HostSize : Config.ColonySize;
    public static int Limit => Net.Client ? Net.HostColonies : Config.Colonies;

    public static Town ById(int id)
    {
        foreach (var t in All) if (t.Id == id) return t;
        return null;
    }

    public static Town Of(Captive c) => c.R.Town == 0 ? null : ById(c.R.Town);

    // The colony a place lies in.
    public static Town At(Vector3 p)
    {
        foreach (var t in All) if (t.Has(p)) return t;
        return null;
    }

    public static bool Leads(ulong player, Town t) => !Net.Online || Camp.Open || t.Leaders.Contains(Folk.Of(player));
    public static bool Founded(ulong player, Town t) => !Net.Online || t.Leaders.Count == 0 || t.Leaders[0] == Folk.Of(player);

    // The one this player leads that is closest to them (or the only one).
    public static Town Mine(ulong player, Vector3 near)
    {
        Town best = null;
        var d = float.MaxValue;
        foreach (var t in All)
            if (Leads(player, t) && (t.Pos - near).sqrMagnitude is var x && x < d) { d = x; best = t; }
        return best;
    }

    // ---- what it takes to grow ----

    public readonly record struct Want(string Text, bool Done, int Item, int Left);

    public static List<Want> Wants(Town t)
    {
        var l = new List<Want>();
        if (t.Level >= Top) return l;
        var s = Steps[t.Level];
        var beds = t.Beds;
        l.Add(new Want($"beds for {s.Beds} ({Mathf.Min(beds, s.Beds)})", beds >= s.Beds, 0, 0));
        foreach (var b in s.Built) l.Add(new Want(A(b), t.Count(b) > 0, 0, 0));
        if (s.Learnt > 0) l.Add(new Want($"{s.Learnt} things learnt ({Mathf.Min(Learning.Known(t), s.Learnt)})", Learning.Known(t) >= s.Learnt, 0, 0));
        foreach (var (item, count) in s.Gifts)
        {
            var got = t.Given.GetValueOrDefault(item);
            l.Add(new Want($"{Named(item, count)} ({Mathf.Min(got, count)})", got >= count, item, Mathf.Max(0, count - got)));
        }
        var blood = t.Given.GetValueOrDefault(0);
        l.Add(new Want($"{s.Blood} sacrifices ({Mathf.Min(blood, s.Blood)})", blood >= s.Blood, -1, Mathf.Max(0, s.Blood - blood)));
        return l;
    }

    public static string A(Site b) => (b == Site.Infirmary ? "an " : "a ") + Design.All[(int)b].Title.ToLowerInvariant();

    public static bool Ready(Town t)
    {
        if (t.Level >= Top || t.Altar is not { Up: true }) return false;
        foreach (var w in Wants(t)) if (!w.Done) return false;
        return true;
    }

    static readonly Dictionary<int, (string One, string Many)> Words = new()
    {
        [Design.Stick] = ("stick", "sticks"), [Design.Rock] = ("rock", "rocks"), [Design.Cloth] = ("cloth", "cloth"), [Design.Rope] = ("rope", "ropes"), [Design.Bone] = ("bone", "bones"),
        [Design.Hide] = ("deer hide", "deer hides"), [Design.Skull] = ("skull", "skulls"), [664] = ("solafite ore", "solafite ore"), [479] = ("feather", "feathers"), [482] = ("severed head", "severed heads"),
        [480] = ("severed arm", "severed arms"), [481] = ("severed leg", "severed legs"), [78] = ("log", "logs"), [640] = ("stone", "stones"), [395] = ("plank", "planks"), [484] = ("leaf", "leaves"),
        [506] = ("turtle shell", "turtle shells"), [476] = ("small rock", "small rocks"), [414] = ("vodka", "vodka"), [419] = ("duct tape", "duct tape"), [418] = ("wire", "wire"),
        [416] = ("circuit board", "circuit boards"), [527] = ("battery", "batteries"), [433] = ("meat", "meat"), [436] = ("fish", "fish"), [401] = ("turtle egg", "turtle eggs"),
        [445] = ("blueberry", "blueberries"), [446] = ("twinberry", "twinberries"), [447] = ("salmonberry", "salmonberries"), [448] = ("snowberry", "snowberries"), [594] = ("guarana berry", "guarana berries"), [595] = ("blackberry", "blackberries"),
        [397] = ("shiitake", "shiitakes"), [398] = ("king oyster", "king oysters"), [399] = ("hydnum", "hydnums"), [451] = ("aloe vera", "aloe vera"), [452] = ("yarrow", "yarrow"), [449] = ("devil's club", "devil's club"),
        [450] = ("horsetail", "horsetail"), [453] = ("fireweed", "fireweed"), [454] = ("arrowleaf", "arrowleaf"), [465] = ("chicory", "chicory"), [437] = ("medicine", "medicine"), [455] = ("remedy", "remedies"),
        [507] = ("arrow", "arrows"), [474] = ("spear", "spears"), [477] = ("club", "clubs"), [503] = ("torch", "torches"), [388] = ("fire bomb", "fire bombs"), [473] = ("leaf armour", "leaf armour"), [494] = ("bone armour", "bone armour"),
        [519] = ("hide armour", "hide armour"), [Radio.Id] = ("radio", "radios"),
        [596] = ("aloe seed", "aloe seeds"), [597] = ("arrowleaf seed", "arrowleaf seeds"), [598] = ("blackberry seed", "blackberry seeds"), [599] = ("blueberry seed", "blueberry seeds"), [600] = ("devil's club seed", "devil's club seeds"),
        [601] = ("fireweed seed", "fireweed seeds"), [602] = ("guarana seed", "guarana seeds"), [603] = ("horsetail seed", "horsetail seeds"), [604] = ("salmonberry seed", "salmonberry seeds"), [605] = ("chicory seed", "chicory seeds"),
        [606] = ("yarrow seed", "yarrow seeds"), [724] = ("twinberry seed", "twinberry seeds"), [725] = ("snowberry seed", "snowberry seeds"),
    };

    static readonly Dictionary<int, string> Titles = new();

    // (What has no word of our own goes by the game's.)
    static string Word(int item, int n)
    {
        if (Words.TryGetValue(item, out var w)) return n == 1 ? w.One : w.Many;
        if (Titles.TryGetValue(item, out var s)) return s;
        try { s = Sons.Items.Core.ItemDatabaseManager.ItemById(item) is { } d ? (d._uiData?._title is { Length: > 0 } title ? title : d._name) : null; }
        catch (Exception e) { Captives.Once(e); }
        // (Some titles are missing and only the inner name is there: "SnowberrySeed".)
        Titles[item] = s is { Length: > 0 } ? System.Text.RegularExpressions.Regex.Replace(s, "(?<=[a-z])(?=[A-Z])", " ").ToLowerInvariant() : "things";
        if (s is { Length: > 0 }) Lang.Thing(Titles[item], item);
        return Titles[item];
    }

    public static string Named(int item, int n) => n + " " + Word(item, n);
    public static string Called(int item) => Word(item, 2);
    public static string One(int item) => Word(item, 1);

    // What of this item the altar still takes.
    public static int Takes(Town t, int item)
    {
        if (t.Level >= Top) return Blood.ContainsKey(item) ? 99 : 0;
        if (Blood.ContainsKey(item)) return 99;
        foreach (var w in Wants(t)) if (w.Item == item) return w.Left;
        return 0;
    }

    // ---- on the host ----

    // Every name fits on a signpost.
    static readonly string[] Places =
    {
        "Raven's Rest", "Bone Hollow", "Ashwater", "Mudgate", "Crow Landing", "Salt Hollow", "Grimford", "Black Pines", "Red Cove", "Last Fire", "Stillwater", "Wolf's Tooth", "Old Marrow", "Thornwick", "Cinder Bay", "Skullbrook", "Deadfall", "Gallows Green",
    };

    public static string Suggest()
    {
        var free = Places.Where(p => All.All(t => t.Name != p)).ToArray();
        return free.Length == 0 ? "New Hollow" : free[Random.Range(0, free.Length)];
    }

    // Why a colony can't be founded at an altar (null: it can).
    public static string Refused(Vector3 at)
    {
        if (All.Count >= Limit) return Limit == 0 ? "no colonies on this island" : Limit == 1 ? "there already is a colony" : $"there already are {Limit} colonies";
        foreach (var t in All) if (Fx.Flat(t.Pos - at).magnitude < Apart) return $"too close to {t.Name}";
        return null;
    }

    public static void Dirty(Town t)
    {
        t.TellLeft = 3;
        t.TellAt = 0;
        Scenery.Dirty();
    }

    static void Found(ulong player, Vector3 at, string name)
    {
        if (Buildings.Near(at, 1.5f, b => b.Kind == Site.Altar) is not { } altar || Refused(altar.Pos) != null) return;
        name = Names.Clean(name);
        if (name.Length == 0 || All.Any(t => t.Name == name)) name = Suggest();
        var me = Folk.Of(player);
        var colour = Enumerable.Range(1, Wardrobe.Bands.Length - 1).FirstOrDefault(c => All.All(t => t.Colour != c));
        var town = new Town { Id = All.Count == 0 ? 1 : All.Max(t => t.Id) + 1, Name = name, X = altar.Pos.x, Y = altar.Pos.y, Z = altar.Pos.z, Day = Camp.Day, Area = Fx.Area(altar.Pos, Camp.AreaOf(player)), Colour = Mathf.Max(1, colour), Leaders = { me }, Who = { Folk.NameOf(me) } };
        All.Add(town);
        Relink();
        Dirty(town);
        Fx.Sound(Fx.Drum, altar.Pos);
        Rite(town);
    }

    // What a player asks of a colony. True: it was about a colony.
    public static bool Handle(Net.Req req, ulong player, long target, int a, int b, Vector3 v, string s)
    {
        if (req == Net.Req.Found) { Found(player, v, s); return true; }
        if (req is not (Net.Req.Offer or Net.Req.Raise or Net.Req.Chief or Net.Req.Paint or Net.Req.Title or Net.Req.Abandon or Net.Req.Rally or Net.Req.Learn or Net.Req.Put or Net.Req.Fetch or Net.Req.Keep or Net.Req.Trip or Net.Req.Bury or Net.Req.Dine)) return false;
        var t = ById((int)target);
        if (req == Net.Req.Learn) { Learning.Learn(player, t, a, s); return true; }
        if (req == Net.Req.Put) { Goods.Put(player, t, a, b); return true; }
        // (Whoever is a guest eats, too.)
        if (req == Net.Req.Dine) { if (t != null) Camp.Dined(t, v); return true; }
        if (t == null || !Leads(player, t))
        {
            if (req == Net.Req.Offer && b > 0) Net.GiveTo(player, a, b);
            return true;
        }
        switch (req)
        {
            case Net.Req.Offer: Offer(player, t, a, b, int.TryParse(s, out var kept) ? kept : 0); break;
            case Net.Req.Raise when Ready(t): Raise(t); break;
            case Net.Req.Chief when Founded(player, t): Chief(t, (uint)a | (ulong)(uint)b << 32); break;
            case Net.Req.Paint: t.Colour = Mathf.Clamp(a, 1, Wardrobe.Bands.Length - 1); break;
            case Net.Req.Title when Names.Clean(s) is { Length: > 0 } name: t.Name = name; break;
            case Net.Req.Abandon when Founded(player, t): End(t); return true;
            case Net.Req.Rally: Rally(player, t, a, v, b == 1); break;
            case Net.Req.Fetch: Goods.Fetch(player, t, a, b); return true;
            case Net.Req.Keep: Goods.Order(t, a, b); return true;
            case Net.Req.Trip: Trips.Handle(t, a, b); break;
            case Net.Req.Bury: Graves.Bury(t, a, v); break;
        }
        Dirty(t);
        return true;
    }

    // Anyone who leads it can lay things on the altar; what it doesn't need goes back to them.
    // (kept: how much of it is to come out of what the colony has put by.)
    static void Offer(ulong player, Town t, int item, int n, int kept)
    {
        n = Mathf.Max(0, n);
        var most = t.Altar is { Up: true } ? Takes(t, item) : 0;
        var take = Mathf.Min(n, most);
        if (take < n) Net.GiveTo(player, item, n - take);
        if (kept > 0 && most > take) take += Camp.Spend(t, item, Mathf.Min(kept, most - take));
        if (take <= 0) return;
        var at = t.Altar.Pos;
        if (Blood.TryGetValue(item, out var worth))
        {
            Sacrifice(t, worth * take);
            Fx.Sound(Fx.Hit, at + Vector3.up);
        }
        else
        {
            t.Given[item] = t.Given.GetValueOrDefault(item) + take;
            t.Faith = Mathf.Min(100, t.Faith + 1);
            Fx.Sound(Fx.Drop, at + Vector3.up);
        }
    }

    // A captive died at the altar.
    public static void Sacrificed(Town t, Captive c)
    {
        Sacrifice(t, Life);
        foreach (var o in Camp.All) if (o.R.Town == t.Id && o.R.Stage == Stage.Thrall) o.Note(c.R.Name + " was given to the altar");
        Dirty(t);
    }

    static void Sacrifice(Town t, int worth)
    {
        t.Given[0] = t.Given.GetValueOrDefault(0) + worth;
        t.Faith = Mathf.Min(100, t.Faith + 3 * worth);
    }

    static void Raise(Town t)
    {
        t.Level++;
        t.Given.Clear();
        t.Faith = Mathf.Min(100, t.Faith + 15);
        Relink();
        Fx.Sound(Fx.Drum, t.Pos);
        foreach (var c in Camp.All) if (c.R.Town == t.Id && c.R.Stage == Stage.Thrall) { c.Note($"{t.Name} became a {t.Kind}"); c.Feels(Feeling.Proud, 600); c.Earn(8); }
        Rite(t);
    }

    // Everyone who can comes to the altar, kneels and cheers.
    static void Rite(Town t)
    {
        if (t.Altar is not { } altar) return;
        var n = 0;
        foreach (var c in Camp.All) if (c.A && (c.R.Town == t.Id || c.R.Town == 0) && c.R.Stage == Stage.Thrall && (c.Pos - t.Pos).sqrMagnitude < 40 * 40) c.Join(c.Worship(altar, n++, true), "rite");
    }

    static void Chief(Town t, ulong steam)
    {
        if (steam == 0) return;
        var i = t.Leaders.IndexOf(steam);
        if (i == 0) return;
        if (i > 0)
        {
            t.Leaders.RemoveAt(i);
            t.Who.RemoveAt(i);
            // (Whoever walked with them goes back to work.)
            foreach (var c in Camp.All) if (c.R.Town == t.Id && c.R.Stage == Stage.Thrall && c.R.Order == Order.Follow && c.R.Master == steam) Camp.Command(c, c.R.Job, false);
        }
        else if (t.Leaders.Count < 8) { t.Leaders.Add(steam); t.Who.Add(Folk.NameOf(steam)); }
    }

    // The altar goes with it.
    public static void End(Town t)
    {
        var altar = t.Altar;
        foreach (var c in Camp.All)
            if (c.R.Town == t.Id)
            {
                c.R.Town = 0;
                c.R.Master = t.Leaders.Count > 0 ? t.Leaders[0] : 0;
                c.R.MasterName = t.Who.Count > 0 ? t.Who[0] : "";
                if (c.R.Stage == Stage.Thrall && c.R.Order != Order.Follow) Camp.Command(c, Order.Stay, false);
                Net.Dirty(c);
            }
        All.Remove(t);
        Relink();
        Net.TownsGone();
        Buildings.Raze(altar);
    }

    // Everyone at once: back to work, along with you, or to arms.
    static void Rally(ulong player, Town t, int what, Vector3 at, bool radio)
    {
        if (what == 2) { t.Alarm = Time.time + 60; Fx.Sound(Fx.Horn, at + Vector3.up); }
        var n = 0;
        foreach (var c in Camp.All)
        {
            if (c.R.Town != t.Id || c.R.Stage != Stage.Thrall || c.Leaving || c.R.Down > 0 || c.R.Rest > 0 || c.R.Order == Order.Trip || !Camp.Hears(c, at, radio)) continue;
            if (what == 0) Camp.Command(c, c.R.Job, n++ < 2);
            else if (what == 1) { Camp.Claim(c, player); Camp.Command(c, Order.Follow, n++ < 2); }
            else if (c.A) c.Alarm(null);
        }
    }

    // One of yours joins the colony (or comes back to you).
    public static void Settle(ulong player, Captive c, int id)
    {
        if (id == 0)
        {
            if (Camp.Full(player)) return;
            c.R.Town = 0;
            c.R.Bed = null;
            Camp.Claim(c, player);
            if (c.R.Stage == Stage.Thrall) Camp.Command(c, Order.Follow);
            return;
        }
        if (ById(id) is not { } t || !Leads(player, t) || !t.Room || c.R.Town == id) return;
        c.R.Town = id;
        c.R.Bed = null;
        // (Off the rope: it goes to its place by the altar.)
        if (c.R.Stage == Stage.Bound) c.Waiting = float.MaxValue;
        if (c.R.Stage != Stage.Thrall) return;
        c.R.Job = c.R.Order is Order.Follow or Order.Stay or Order.Release or Order.Camp ? Order.Free : c.R.Order;
        c.Note("came to live in " + t.Name);
        c.Feels(Feeling.Proud, 300);
        Camp.Command(c, c.R.Job, false);
        if (t.Altar is { } altar && c.A && (c.Pos - altar.Pos).sqrMagnitude < 40 * 40) c.Join(c.Worship(altar, Camp.Index(c), false), "oath");
    }

    // ---- buildings come and go ----

    public static void Relink()
    {
        foreach (var t in All) { t.Built.Clear(); if (t.Altar is { Up: false }) t.Altar = null; }
        foreach (var b in Buildings.All)
        {
            b.Town = b.Root ? At(b.Pos) : null;
            if (b.Town is not { } t) continue;
            t.Built.Add(b);
            if (b.Kind == Site.Altar && (t.Altar == null || (b.Pos - t.Pos).sqrMagnitude < (t.Altar.Pos - t.Pos).sqrMagnitude)) t.Altar = b;
        }
        Scenery.Dirty();
    }

    public static void Raised(Building b)
    {
        Relink();
        // A colony whose altar was lost moves to its new one.
        if (Camp.Host && b.Kind == Site.Altar && b.Town is { } t && t.Altar == b && (b.Pos - t.Pos).sqrMagnitude > 1) { (t.X, t.Y, t.Z) = (b.Pos.x, b.Pos.y, b.Pos.z); Relink(); Dirty(t); }
    }

    public static void Fell(Building b)
    {
        if (Camp.Host) Graves.Gone(b);
        Relink();
    }

    // ---- the round ----

    static float _next;

    public static void Reset()
    {
        All = new();
        _next = 0;
    }

    // Host, once its save is read.
    public static void Load(Data d)
    {
        All = d.Towns ??= new();
        foreach (var t in All)
        {
            t.Leaders ??= new();
            t.Who ??= new();
            t.Given ??= new();
            t.Store ??= new();
            t.Keep ??= new();
            while (t.Who.Count < t.Leaders.Count) t.Who.Add("");
            t.Area = Fx.Area(t.Pos, t.Area);
        }
        Relink();
    }

    // Host, every couple of seconds.
    public static void Tick(float hours)
    {
        foreach (var t in All)
        {
            // (Those who lie where they fell weigh on everyone.)
            if (hours > 0) t.Faith = Mathf.Max(0, t.Faith - hours * ((4 + t.Faith * 0.06f) * (t.Knows(Lore.Sermons) ? 0.5f : 1) + Mathf.Min(6, Graves.Waiting(t) * 2)) / 24);
            if (t.Trip != null) Trips.Go(t, hours);
        }
        if (Time.time < _next) return;
        _next = Time.time + 1.5f;
        Graves.Tick();
        var here = Folk.Online();
        foreach (var t in All)
        {
            // Those who lead it are missed, and welcomed back.
            foreach (var x in here)
            {
                if (x.Steam == 0 || !t.Leaders.Contains(x.Steam) || Camp.Player(x.Player) is not { } p || !p || !t.Has(p.position)) continue;
                if (t.Seen.TryGetValue(x.Steam, out var was) && Time.time > was + 240) Camp.Welcome(t, p.position);
                t.Seen[x.Steam] = Time.time;
            }
            // Whoever comes near is seen from the tower long before, and the whole colony takes up arms.
            var foe = Camp.Foe(t.Pos, t.Pos, t.Range + (t.Count(Site.Tower) > 0 ? t.Knows(Lore.Watch) ? 40 : 18 : 4), t.Knows(Lore.Watch), out _);
            if (!foe) continue;
            if (Time.time > t.Alarm && Camp.Calls(t)) Fx.Sound(Fx.Horn, t.Altar is { } a ? a.Pos : t.Pos);
            t.Alarm = Time.time + 12;
        }
    }

    public static void Lost(Town t, float faith)
    {
        t.Faith = Mathf.Max(0, t.Faith - faith);
        Dirty(t);
    }

    public static void Pleased(Town t, float faith) => t.Faith = Mathf.Min(100, t.Faith + faith);
}

// The players by their Steam id: the only thing about them that is the same the next time they play.
public static class Folk
{
    static readonly Dictionary<ulong, (ulong Steam, string Name)> Known = new();
    static ulong _me;
    static string _name;

    // This machine's player.
    public static ulong Me
    {
        get
        {
            if (_me != 0 || Camp.Ds) return _me;
            try { _me = Steamworks.SteamUser.GetSteamID().m_SteamID; }
            catch (Exception e) { Captives.Once(e); }
            return _me == 0 ? _me = 1 : _me;
        }
    }

    public static string MyName
    {
        get
        {
            if (_name != null) return _name;
            try { _name = Names.Clean(Steamworks.SteamFriends.GetPersonaName()); }
            catch (Exception e) { Captives.Once(e); }
            return _name ??= "you";
        }
        set => _name = value;
    }

    public static ulong Of(ulong player) => player == 0 || player == Net.Me ? Me : Known.TryGetValue(player, out var x) ? x.Steam : 0;

    // The player's body in this game, if they are here.
    public static ulong Player(ulong steam)
    {
        if (steam == 0) return 0;
        if (!Camp.Ds && steam == Me) return Net.Me;
        foreach (var (id, x) in Known) if (x.Steam == steam) return id;
        return 0;
    }

    public static bool Here(ulong steam) => !Camp.Ds && steam == Me || Player(steam) != 0;

    public static string NameOf(ulong steam)
    {
        if (!Camp.Ds && steam == Me) return MyName;
        foreach (var x in Known.Values) if (x.Steam == steam) return x.Name;
        return "";
    }

    public static bool Tell(ulong player, ulong steam, string name)
    {
        var x = (steam, Names.Clean(name));
        if (Known.TryGetValue(player, out var was) && was == x) return false;
        Known[player] = x;
        return true;
    }

    // Everyone in the game right now: player, Steam id, name.
    public static List<(ulong Player, ulong Steam, string Name)> Online()
    {
        var l = new List<(ulong, ulong, string)>();
        if (!Camp.Ds) l.Add((Net.Me, Me, MyName));
        foreach (var (id, x) in Known) if (id != Net.Me && Camp.Player(id)) l.Add((id, x.Steam, x.Name));
        return l;
    }

    public static void Clear() => Known.Clear();
}
