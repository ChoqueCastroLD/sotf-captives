using Sons.Gui;
using TheForest.Items.Inventory;
using TheForest.Utils;
using UnityEngine;

namespace Captives;

// More pages of a colony: what it can learn at its altar, who goes out for it, what lies in its storehouse and what its
// workshop always has ready. And what there is to do in front of those, the cooking pot and the graves.
public static partial class Camp
{
    // The storehouse's first column.
    const int STake = 0, SPut = 1, SList = 2, STown = 3;
    // The columns behind it, and those for learning and sending out. (A column keeps its place on the page for good: up to
    // 79 they are the second one, from 80 on the third.)
    const int Lessons = 10, SendOut = 11, Grab = 12, Stow = 13, Keeps = 64, Much = 101;
    // On the list of journeys, behind the plain ones: for a new member of a certain kind.
    const int Kind_ = 10;

    static readonly List<int> Unlearnt = new();
    // What lies in the storehouse, and what this player could add to it.
    static readonly List<(int Item, int N)> Here_ = new(), Mine_ = new();
    static (int, int) _hinted;

    static int InBag(int item) => LocalPlayer.Inventory.AmountOf(item, true, false);

    // A page is about what the pencil is on: what a lesson is good for, who goes on a journey, what a thing is made of.
    static bool Hinted()
    {
        var now = (_pad._selectedCarousel, _pad.GetSelection(_pad._selectedCarousel));
        if (now == _hinted) return false;
        _hinted = now;
        return true;
    }

    static string Hint(Town t)
    {
        var at = _pad._selectedCarousel;
        if (at == Lessons)
        {
            var w = Learning.All[Mathf.Clamp(_pad.GetSelection(Lessons), 0, Learning.All.Length - 1)];
            return w.Does + "\n" + (Learning.Lacks(t, w) ?? Learning.Short(t, w, InBag) ?? "for " + string.Join(" and ", w.Cost.Select(c => Towns.Named(c.Item, c.Count))));
        }
        if (at != SendOut) return null;
        var (kind, want) = Bound_();
        return Trips.Takes[kind] + "\n" + (Trips.Reasons[Trips.Lacks(t, kind)] ?? (want > 0 ? Trips.Chance(want) : "ready to go"));
    }

    // ---- what it can learn ----

    static int Learnable(Town t)
    {
        Unlearnt.Clear();
        for (var i = 0; i < Learning.All.Length; i++) if (!t.Knows(Learning.All[i].Of)) Unlearnt.Add(i);
        int Rate(int i) => Learning.Lacks(t, Learning.All[i]) != null ? 2 : Learning.Short(t, Learning.All[i], InBag) != null ? 1 : 0;
        // What it could learn right now first, what it isn't ready for last.
        var by = Unlearnt.OrderBy(Rate).ToList();
        Unlearnt.Clear();
        Unlearnt.AddRange(by);
        var k = 7;
        foreach (var i in Unlearnt) k = HashCode.Combine(k, i, Rate(i));
        return k;
    }

    static void WriteLessons(Action<int, int, string, int> add, Town t)
    {
        foreach (var i in Unlearnt)
        {
            var w = Learning.All[i];
            add(Lessons, i, Learning.Lacks(t, w) == null && Learning.Short(t, w, InBag) == null ? w.Title : "<alpha=#70>" + w.Title, -1);
        }
    }

    // What the storehouse has goes first, the rest comes out of the bag.
    static void Teach(Town t, int i)
    {
        var w = Learning.All[Mathf.Clamp(i, 0, Learning.All.Length - 1)];
        if (t.Knows(w.Of) || Learning.Lacks(t, w) != null || Learning.Short(t, w, InBag) != null) return;
        var gave = new List<(int Item, int N)>();
        foreach (var (item, count) in w.Cost) if (count - Goods.Count(t, item) is var n and > 0) { Lose(item, n); gave.Add((item, n)); }
        if (Net.Client) t.Learnt |= 1 << (int)w.Of;
        Tell(Net.Req.Learn, t, i, s: string.Join(" ", gave.Select(g => g.Item + " " + g.N)), refund: () => { foreach (var (item, n) in gave) GiveBack(item, n); });
    }

    // ---- who goes out for it ----

    static void WriteTrips(Action<int, int, string, int> add, Town t)
    {
        for (var k = 0; k < Trips.Count; k++) add(SendOut, k, (Trips.Lacks(t, k) == 0 ? "" : "<alpha=#70>") + Trips.Texts[k], -1);
        if (Trips.Lacks(t, Trips.Recruit) == 0) for (var i = 1; i < Trips.Sorts.Length; i++) add(SendOut, Kind_ + i, Trips.Sorts[i].Text, -1);
    }

    // What the pencil is on there: which journey, and whom for.
    static (int Kind, int Want) Bound_()
    {
        var o = _pad.GetSelection(SendOut);
        return o >= Kind_ ? (Trips.Recruit, Mathf.Clamp(o - Kind_, 0, Trips.Sorts.Length - 1)) : (Mathf.Clamp(o, 0, Trips.Count - 1), 0);
    }

    // ---- the storehouse ----

    static bool ByStore(Town t)
    {
        var me = LocalPlayer.Transform.position;
        foreach (var b in t.Built) if (b.Root && b.Kind == Site.Storehouse && (b.Pos - me).sqrMagnitude < 64) return true;
        return false;
    }

    static int StoreKey(Town t)
    {
        Here_.Clear();
        Mine_.Clear();
        var by = Towns.Leads(Net.Me, t) && ByStore(t);
        var k = HashCode.Combine(by, t.Name, t.Count(Site.Storehouse));
        foreach (var (_, items) in Goods.Kinds)
            foreach (var i in items)
            {
                if (Goods.Count(t, i) is var n and > 0) { Here_.Add((i, n)); k = HashCode.Combine(k, i, n); }
                if (!by || Goods.Room(t, i) <= 0 || Spare_(i) is not (var m and > 0)) continue;
                Mine_.Add((i, m));
                k = HashCode.Combine(k, i, -m);
            }
        return k;
    }

    // What this player could do without: a blade with solafite on it stays out of the list.
    static int Spare_(int item)
    {
        var n = InBag(item);
        if (n <= 0 || !Captive.Weapons.ContainsKey(item)) return n;
        if (LocalPlayer.Inventory.GetItemInstancesOfType(item) is { } l) foreach (var ii in l) if (Plated(ii)) return 0;
        return n;
    }

    static void Stores(Town t, int on = -1)
    {
        _page = Page.Store;
        _on = null;
        _town = t;
        _key = StoreKey(t);
        Choices(ui => WriteStore(ui, t), ui => { if (on > 0) Column(ui, Main)?.TrySetCurrentOptionId(on); });
        Gaze(OrderDown, OrderView);
        Talk(null);
    }

    static void WriteStore(RobbyWorldUi ui, Town t)
    {
        ui.ClearMenu();
        void Add(int page, int option, string text, int next = -1) => ui.AddMenuItem(page, option, Lang.Tr(text), next);
        var by = Towns.Leads(Net.Me, t) && ByStore(t);
        if (by && Here_.Count > 0) Add(Main, STake, "Take", Grab);
        if (Mine_.Count > 0) Add(Main, SPut, "Put away", Stow);
        Add(Main, SList, "What is here");
        Add(Main, STown, t.Name);
        if (by) for (var i = 0; i < Here_.Count; i++) Add(Grab, i, Towns.Named(Here_[i].Item, Here_[i].N), Here_[i].N > 1 ? Much : -1);
        // (Weapons and armour only one by one: nobody wants to hand in their own by mistake.)
        if (Mine_.Count(m => Goods.Of(m.Item) != Goods.Sort.Gear) > 1) Add(Stow, Every, "everything but my gear");
        for (var i = 0; i < Mine_.Count; i++) Add(Stow, i, Towns.Named(Mine_[i].Item, Mine_[i].N), Mine_[i].N > 1 ? Much : -1);
        if (by && Here_.Any(h => h.N > 1) || Mine_.Any(m => m.N > 1))
        {
            Add(Much, 0, "all of it");
            Add(Much, 1, "half of it");
            Add(Much, 2, "just one");
        }
    }

    static string BriefStore(Town t)
    {
        var n = 0;
        foreach (var x in t.Store.Values) n += x;
        return $"Storehouse\n<size=66%>{t.Name}, {(n == 0 ? "nothing here yet" : n == 1 ? "1 thing" : n + " things")}</size>";
    }

    // True: the notebook stays open.
    static bool ChosenStore(RobbyWorldUi ui, Town t, bool done)
    {
        if (!done)
        {
            if (Trail.Count == 0) return false;
            Behind();
            return true;
        }
        var first = ui.GetSelection(Main);
        switch (first)
        {
            case SList: On(new Leaf(Page.Stock, null, t, 0)); return true;
            case STown: On(new Leaf(Page.Town, null, t, 0)); return true;
        }
        Rustle(Pencil);
        int Some(int n) => ui._carouselMenus.ContainsKey(Much) && n > 1 ? ui.GetSelection(Much) switch { 1 => (n + 1) / 2, 2 => 1, _ => n } : n;
        if (first == STake && Here_.Count > 0)
        {
            var (item, n) = Here_[Mathf.Clamp(ui.GetSelection(Grab), 0, Here_.Count - 1)];
            TakeOut(t, item, Some(n));
            // (An armful needs both hands.)
            if (item is Design.Log or 395 or 640) return false;
        }
        else if (first == SPut && Mine_.Count > 0)
        {
            var what = ui.GetSelection(Stow);
            foreach (var (item, n) in Mine_.Where((m, i) => what == Every ? Goods.Of(m.Item) != Goods.Sort.Gear : what == i).ToList()) PutAway(t, item, what == Every ? n : Some(n));
        }
        Stores(t, first);
        return true;
    }

    static void TakeOut(Town t, int item, int n)
    {
        var inv = LocalPlayer.Inventory;
        // (What doesn't fit in the bag, like logs, comes one armful at a time.)
        n = Mathf.Min(n, Mathf.Max(inv.HasRoomFor(item) ? 1 : 0, inv.GetMaxAmountOf(item) - InBag(item)));
        if (n <= 0) return;
        if (Net.Client) Goods.Take(t, item, n);
        Tell(Net.Req.Fetch, t, item, n);
    }

    static void PutAway(Town t, int item, int n)
    {
        n = Mathf.Min(n, Goods.Room(t, item));
        if (n <= 0) return;
        Lose(item, n);
        if (Net.Client) Goods.Add(t, item, n);
        Tell(Net.Req.Put, t, item, n, refund: () => GiveBack(item, n));
    }

    // Everything there is, to read.
    static void Stock(Town t)
    {
        _page = Page.Stock;
        _on = null;
        _town = t;
        Blank(t.Name);
        Scribble();
        Gaze(ReadDown, ReadView);
        Talk(null);
    }

    static string Contents(Town t)
    {
        var sb = new System.Text.StringBuilder();
        var l = new List<string>();
        foreach (var (_, items) in Goods.Kinds) foreach (var i in items) if (Goods.Count(t, i) is var n and > 0) l.Add(Lang.Tr(Towns.Named(i, n)));
        // (Three columns are written smaller, all but the title.)
        sb.Append($"<size={(l.Count > 20 ? 160 : 125)}%>What we have</size>\n");
        if (l.Count == 0) return sb.Append("Nothing yet.\n\nWhat they find and don't need\nthemselves goes in here, and so\ndoes whatever you put away.").ToString();
        var wide = l.Count > 20 ? 3 : 2;
        for (var i = 0; i < l.Count; i++) sb.Append(i % wide == 0 ? "" : $"<pos={i % wide * 100 / wide}%>").Append(Short(l[i], wide == 3 ? 22 : 26)).Append(i % wide == wide - 1 || i == l.Count - 1 ? "\n" : "");
        return sb.ToString();
    }

    // ---- the workshop ----

    static int ShopKey(Town t)
    {
        var k = HashCode.Combine(t.Level, t.Name, t.Barn != null);
        foreach (var g in Goods.Made) k = HashCode.Combine(k, t.Keep.GetValueOrDefault(g.Item), Goods.Cap(t, g.Item));
        return k;
    }

    static void Shop(Town t, int on = -1)
    {
        _page = Page.Shop;
        _on = null;
        _town = t;
        _key = ShopKey(t);
        Choices(ui => WriteShop(ui, t), ui =>
        {
            for (var i = 0; i < Goods.Made.Length; i++) if (t.Level >= Goods.Made[i].Level) Column(ui, Keeps + i)?.TrySetCurrentOptionId(t.Keep.GetValueOrDefault(Goods.Made[i].Item));
            if (on > 0) Column(ui, Main)?.TrySetCurrentOptionId(on);
        });
        Gaze(OrderDown, OrderView);
        Talk(null);
    }

    static void WriteShop(RobbyWorldUi ui, Town t)
    {
        ui.ClearMenu();
        void Add(int page, int option, string text, int next = -1) => ui.AddMenuItem(page, option, Lang.Tr(text), next);
        for (var i = 0; i < Goods.Made.Length; i++)
        {
            var g = Goods.Made[i];
            var open = t.Level >= g.Level;
            Add(Main, i, (open ? "" : "<alpha=#70>") + Towns.Called(g.Item), Keeps + i);
            if (!open) { Add(Keeps + i, 0, "in a " + Towns.Kinds[g.Level]); continue; }
            Add(Keeps + i, 0, "none for now");
            var most = Mathf.Max(g.Steps, Goods.Cap(t, g.Item));
            var now = t.Keep.GetValueOrDefault(g.Item);
            for (var n = g.Steps; n <= most && n <= g.Steps * 6; n += g.Steps)
            {
                if (now > 0 && now < n && now > n - g.Steps) Add(Keeps + i, now, "always have " + now);
                Add(Keeps + i, n, "always have " + n);
            }
        }
    }

    static string BriefShop(Town t)
    {
        var g = Goods.Made[Mathf.Clamp(_pad.GetSelection(Main), 0, Goods.Made.Length - 1)];
        var here = Goods.Count(t, g.Item);
        var what = t.Barn == null ? "it needs a storehouse to work from" : $"{(here == 0 ? "none" : here)} here, {(g.Makes == 1 ? "one" : g.Makes)} from {Goods.Recipe(g)}";
        return $"Workshop\n<size=66%>{what}</size>";
    }

    static bool ChosenShop(RobbyWorldUi ui, Town t, bool done)
    {
        if (!done)
        {
            if (Trail.Count == 0) return false;
            Behind();
            return true;
        }
        var i = Mathf.Clamp(ui.GetSelection(Main), 0, Goods.Made.Length - 1);
        var g = Goods.Made[i];
        if (t.Level >= g.Level && Towns.Leads(Net.Me, t))
        {
            Rustle(Pencil);
            var n = ui.GetSelection(Keeps + i);
            if (Net.Client) { if (n > 0) t.Keep[g.Item] = n; else t.Keep.Remove(g.Item); }
            Tell(Net.Req.Keep, t, g.Item, n);
        }
        Shop(t, i);
        return true;
    }

    // ---- in front of them ----

    static int _whom;

    // What is on this player's shoulder, or in their hand and of use to a colony.
    static (int Item, int N, bool Lifted) Holding_(PlayerInventory inv)
    {
        if (inv.HeldOnlyItemController is { } h && h.HasItem && h.HeldItem is { } ii) return (ii._itemID, Mathf.Max(1, h.Amount), true);
        var id = inv.RightHandItem?._itemID ?? 0;
        return id > 0 && Goods.Takes(id) && Goods.Of(id) != Goods.Sort.Gear ? (id, inv.AmountOf(id, true, false), false) : default;
    }

    // The storehouse, the workshop, the pot and the graves. (Everyone can see what they are; only its leaders use them.)
    static Pick Place_(Building b, PlayerInventory inv)
    {
        var at = Mark(b) + Vector3.up * 0.25f;
        var t = b.Town;
        if (b.Kind == Site.Grave)
        {
            if (Graves.In(b) is { } d) return new Pick { At = at, Text = Graves.Stone(d) };
            if (t == null) return new Pick { At = at, Text = "Only for those who die on a colony's ground" };
            if (!Towns.Leads(Net.Me, t) || Graves.For(t, Folk.Me) is not { Count: > 0 } dead) return new Pick { At = at, Text = "An empty grave" };
            var who = dead[_whom % dead.Count];
            return new Pick
            {
                At = at, Hold = 1.5f, Text = $"Hold to lay {who.Name} to rest" + (dead.Count > 1 ? "\n<size=80%>tap: somebody else</size>" : ""),
                Tap = dead.Count > 1 ? () => _whom++ : null, Act = () => Tell(Net.Req.Bury, t, who.Id, v: b.Pos),
            };
        }
        var title = b.D.Title;
        if (t == null) return new Pick { At = at, Text = title + ": of no use without a colony around it" };
        if (b.Kind == Site.Kitchen)
        {
            var meals = t.Meals;
            if (meals == 0) return new Pick { At = at, Text = "The pot is empty" };
            var left = meals == 1 ? "1 meal left" : meals + " meals left";
            return LocalPlayer.Vitals.GetFullnessFactor() < 0.93f ? new Pick { At = at, Text = "Eat with them\n<size=80%>" + left + "</size>", Act = () => Dine(t, b) } : new Pick { At = at, Text = left };
        }
        if (!Towns.Leads(Net.Me, t)) return new Pick { At = at, Text = $"{title} of {t.Name}" };
        if (b.Kind == Site.Workshop) return new Pick { At = at, Text = title, Act = () => { Raise(); Shop(t); } };
        Action open = () => { Raise(); Stores(t); };
        var (item, n, lifted) = Holding_(inv);
        if (item == 0) return new Pick { At = at, Text = title, Act = open };
        n = Mathf.Min(n, Goods.Room(t, item));
        if (!Goods.Takes(item) || n <= 0) return new Pick { At = at, Text = Goods.Takes(item) ? $"No room for more {Towns.Called(item)}" : title, Act = Goods.Takes(item) ? null : open };
        return new Pick
        {
            At = at, Item = item, Hold = 0.45f, Text = $"Put away {Towns.Named(item, n)}\n<size=80%>hold: look inside</size>", Act = open,
            Tap = () =>
            {
                if (!lifted) { PutAway(t, item, n); return; }
                for (var i = 0; i < n; i++) inv.HeldOnlyItemController.PutDown(false, false, true, null, 0, 0);
                if (Net.Client) Goods.Add(t, item, n);
                Tell(Net.Req.Put, t, item, n, refund: () => GiveBack(item, n));
            },
        };
    }

    // A bowl from the same pot.
    static void Dine(Town t, Building pot)
    {
        var v = LocalPlayer.Vitals;
        var full = v.GetFullnessFactor() is var f and > 0.01f ? v.GetFullness() / f : 100;
        v.SetFullness(Mathf.Min(full, v.GetFullness() + full * 0.35f));
        v.SetHydration(v.GetHydration() + full * 0.08f);
        Fx.PlayLocal(Fx.Eating, LocalPlayer.MainCamTr.position);
        if (Net.Client && t.Built.Find(b => b.Food.Count > 0) is { } trough) { trough.Food.RemoveAt(trough.Food.Count - 1); Scenery.Serve(trough); }
        Tell(Net.Req.Dine, t, v: pot.Pos);
    }

    // Host: somebody sat down with them.
    internal static void Dined(Town t, Vector3 at)
    {
        Building trough = null;
        foreach (var b in t.Built) if (b.Root && b.Food.Count > 0 && (trough == null || b.Food.Count > trough.Food.Count)) trough = b;
        if (trough == null || Buildings.Take(trough) <= 0) return;
        foreach (var c in All) if (c.A && c.R.Town == t.Id && c.R.Stage == Stage.Thrall && (c.Pos - at).sqrMagnitude < 12 * 12) { c.Company = Time.time + 300; c.Feels(Feeling.Happy, 120); }
    }
}
