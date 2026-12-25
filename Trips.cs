using System.Collections;
using Sons.Ai.Vail;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Captives;

// Two of them away on the colony's business.
public class Trip
{
    public int Kind, Want, Target, New;
    // Who went (and, on the way back, who came along), by record.
    public List<int> Who = new();
    public float X, Z, GoalX, GoalZ, Wait, Far;
    public bool Back;
    public Dictionary<int, int> Got = new();

    internal Vector3 Pos => new(X, 0, Z);
    // Since when the rest of the way has been waiting for those who walk it.
    internal float Held;
}

// Journeys take two who know their trade: a priest and a warrior win over others of their people, a gatherer and a guard
// bring what the altar still needs, a digger and a guard come back from the caves with solafite.
public static class Trips
{
    public const int Recruit = 0, Supplies = 1, Ore = 2, Count = 3;
    public static readonly string[] Texts = { "a new member", "supplies", "solafite" };
    public static readonly string[] Takes = { "a master priest and a master warrior", "a good gatherer and a good guard", "a good digger and a good guard" };

    static readonly (Trade A, int GradeA, Trade B, int GradeB, int Level)[] Pairs =
    {
        (Trade.Priest, 3, Trade.Warrior, 3, 3), (Trade.Gatherer, 2, Trade.Guard, 2, 2), (Trade.Digger, 2, Trade.Guard, 2, 3),
    };

    // Whom they can be sent for, and how likely two masters are to talk them round.
    public static readonly (string Text, Func<string, bool> Is, float Luck)[] Sorts =
    {
        ("a new member", _ => true, 0), ("a muddy", k => k == "muddy", 0.95f), ("a cannibal", k => k == "cannibal", 0.9f), ("a painted one", k => k == "painted cannibal", 0.7f),
        ("a gold mask", k => k == "gold mask", 0.55f), ("a veteran", k => k == "veteran", 0.65f), ("a giant", k => k is "giant" or "brute" or "faceless giant", 0.5f),
    };

    // How easily one of them is talked round.
    public static string Chance(int want) => Sorts[want].Luck switch { >= 0.85f => "easy to win over", >= 0.6f => "not easy to win over", _ => "hard to win over" };

    const float Out = 420, Home = 270, Cost = 15;
    static float Speed(Town t) => (t.Trip.Back ? Home : Out) * (t.Knows(Lore.Paths) ? 1.4f : 1);

    // Hours until they are back, as far as anyone can tell.
    public static float Left(Town t)
    {
        if (t.Trip is not { } x) return 0;
        if (Net.Client) return x.Wait;
        var k = t.Knows(Lore.Paths) ? 1.4f : 1;
        var home = Fx.Flat(x.Pos - t.Pos).magnitude;
        return x.Back ? home / Home / k : Fx.Flat(new Vector3(x.GoalX, 0, x.GoalZ) - x.Pos).magnitude / Out / k + x.Wait + Fx.Flat(new Vector3(x.GoalX, 0, x.GoalZ) - t.Pos).magnitude / Home / k;
    }

    static Captive Free(Town t, Trade trade, int grade, Captive but)
    {
        Captive best = null;
        foreach (var c in Camp.All)
            if (c != but && c.R.Town == t.Id && c.R.Stage == Stage.Thrall && c.Grade(trade) >= grade && c.R.Down <= 0 && c.R.Rest <= 0 && c.R.Hunger < 85 && c.Life > 0.6f && !c.Leaving && c.R.Order is not (Order.Trip or Order.Release) && !(c.R.Order == Order.Follow && Camp.Player(c.Owner)))
                if (best == null || c.R.Skill[(int)trade] > best.R.Skill[(int)trade]) best = c;
        return best;
    }

    // What the page says when they can't go (0: they can). The host works it out; clients are told.
    public static readonly string[] Reasons =
    {
        null, "others are away already", "in a village", "in a settlement", "needs a master priest", "needs a master warrior", "needs a good gatherer", "needs a good guard", "needs a good digger", "no room for more", "needs more faith",
    };

    public static int Lacks(Town t, int kind)
    {
        if (Net.Client) return t.Barred[kind];
        var (a, ga, b, gb, level) = Pairs[kind];
        if (t.Trip != null) return 1;
        if (t.Level < level) return level == 3 ? 2 : 3;
        var first = Free(t, a, ga, null);
        if (first == null) return kind == Recruit ? 4 : kind == Supplies ? 6 : 8;
        // (One who is good at both can only be one of them.)
        var second = Free(t, b, gb, first);
        if (second == null && Free(t, b, gb, null) is { } both && Free(t, a, ga, both) == null) return kind == Recruit ? 5 : 7;
        if (second == null && Free(t, b, gb, null) == null) return kind == Recruit ? 5 : 7;
        if (kind == Recruit && (!t.Room || Camp.Crowded)) return 9;
        return t.Faith < (kind == Recruit ? 40 : 20) ? 10 : 0;
    }

    public static void Handle(Town t, int kind, int want)
    {
        if (kind < 0 || kind >= Count || Lacks(t, kind) != 0) return;
        var (ta, ga, tb, gb, _) = Pairs[kind];
        var a = Free(t, ta, ga, null);
        var b = Free(t, tb, gb, a);
        if (b == null) { b = a; a = Free(t, ta, ga, b); }
        if (a == null || b == null) return;
        var trip = new Trip { Kind = kind, Want = Mathf.Clamp(want, 0, Sorts.Length - 1), X = t.X, Z = t.Z };
        if (kind == Recruit)
        {
            if (Seek(trip, t.Pos, 0) is not { } ws) { a.Voice("idle_calm_exhales"); a.Note("found nobody to bring home"); return; }
            var p = ws.Position();
            (trip.Target, trip.GoalX, trip.GoalZ) = (ws.UniqueId, p.x, p.z);
        }
        else
        {
            var goal = Somewhere(t.Pos, kind == Ore ? 700 : 500);
            (trip.GoalX, trip.GoalZ) = (goal.x, goal.z);
        }
        trip.Far = Fx.Flat(new Vector3(trip.GoalX, 0, trip.GoalZ) - t.Pos).magnitude;
        t.Faith -= kind == Recruit ? Cost : 5;
        foreach (var c in new[] { a, b })
        {
            trip.Who.Add(c.R.Id);
            c.Deliver(t);
            c.R.Order = Order.Trip;
            c.ResetTask();
            c.Feels(Feeling.Proud, 600);
            c.Note(kind == Recruit ? "set out to bring one more home" : kind == Ore ? "set out for the caves" : "set out for supplies");
            Net.Dirty(c);
        }
        t.Trip = trip;
        Fx.Sound(Fx.Horn, t.Pos + Vector3.up);
        var n = 0;
        foreach (var c in Camp.All) if (!trip.Who.Contains(c.R.Id) && c.A && a.A && c.R.Town == t.Id && (c.Pos - a.Pos).sqrMagnitude < 25 * 25 && n++ < 4) c.Join(c.Cheer(a.Pos), "cheer");
    }

    // The nearest wild one of the kind they were sent for.
    static WorldSimActor Seek(Trip x, Vector3 from, int not)
    {
        var sim = VailWorldSimulation.Instance();
        if (!sim) return null;
        WorldSimActor best = null;
        var d = float.MaxValue;
        foreach (var ws in sim._actors)
        {
            if (ws == null || ws.UniqueId == not || ws.ClassId != VailActorClassId.Cannibal || ws.TypeId == VailActorTypeId.Andy || (int)ws._areaMask != 0 || !ws.IsLiving() || ws.IsDead()) continue;
            var kind = global::Captives.Kind.Of((int)ws.TypeId);
            if (!Sorts[x.Want].Is(kind.Name) || Camp.ByRec(ws.UniqueId) != null) continue;
            var p = ws.Position();
            var q = Fx.Flat(p - from).sqrMagnitude;
            if (q >= d || q < 60 * 60 || Towns.At(p) != null) continue;
            d = q;
            best = ws;
        }
        return best;
    }

    static Vector3 Somewhere(Vector3 from, float far)
    {
        for (var i = 0; i < 16; i++)
        {
            var p = Fx.Land(from + Quaternion.Euler(0, Random.value * 360, 0) * Vector3.forward * far * Random.Range(0.8f, 1.2f));
            if (p.y > 3 && !Jobs.Wet(p) && Mathf.Abs(p.y - from.y) < 160) return p;
        }
        return from + Vector3.forward * far * 0.5f;
    }

    // Host: a little further with every hour.
    public static void Go(Town t, float hours)
    {
        var x = t.Trip;
        for (var i = x.Who.Count - 1; i >= 0; i--) if (Camp.ByRec(x.Who[i]) is not { R: { Order: Order.Trip } }) x.Who.RemoveAt(i);
        if (x.Who.Count == 0) { t.Trip = null; Towns.Dirty(t); return; }
        if (hours <= 0) return;
        // Where somebody sees them they walk on their own feet, and the rest of the way waits for them.
        var behind = false;
        foreach (var id in x.Who) if (Camp.ByRec(id) is { A: var a } c && a && Fx.Flat(a.transform.position - x.Pos).sqrMagnitude > 18 * 18 && c.Seen()) behind = true;
        if (!behind) x.Held = 0;
        else if (x.Held == 0) x.Held = Time.time;
        if (behind && Time.time < x.Held + 45) return;
        if (!x.Back && x.Kind == Recruit && x.Wait <= 0) Hunt(t, x);
        var goal = x.Back ? Fx.Flat(t.Pos) : new Vector3(x.GoalX, 0, x.GoalZ);
        var way = goal - x.Pos;
        var step = Speed(t) * hours;
        // (They call out to a stranger from a distance: too close, and it would come to blows first.)
        if (way.magnitude > step + (x.Kind == Recruit && !x.Back ? 26 : 6))
        {
            var p = x.Pos + way.normalized * step;
            (x.X, x.Z) = (p.x, p.z);
            return;
        }
        if (x.Back) { Return(t, x); return; }
        if (x.Wait <= 0)
        {
            x.Wait = x.Kind == Recruit ? 0.4f : 3;
            // Whoever listens to them kneels down with them before they all go home.
            if (x.Kind == Recruit) { (x.GoalX, x.GoalZ) = (x.X, x.Z); Persuade(t, x); Towns.Dirty(t); }
        }
        x.Wait -= hours;
        if (x.Wait > 0) return;
        x.Wait = 0;
        x.Back = true;
        if (x.Kind != Recruit) Load(t, x);
        Towns.Dirty(t);
    }

    // Whoever they are after walks about, or is dead by the time they get there.
    static void Hunt(Town t, Trip x)
    {
        var sim = VailWorldSimulation.Instance();
        var ws = sim ? sim.FindWorldActor(x.Target) : null;
        if (ws == null || ws.IsDead() || Camp.ByRec(x.Target) != null)
        {
            ws = Seek(x, x.Pos, x.Target);
            if (ws == null) { x.Back = true; Tell(x, "found nobody to bring home"); Towns.Dirty(t); return; }
            x.Target = ws.UniqueId;
        }
        var p = ws.Position();
        (x.GoalX, x.GoalZ) = (p.x, p.z);
    }

    static void Tell(Trip x, string what)
    {
        foreach (var id in x.Who) Camp.ByRec(id)?.Note(what);
    }

    static void Persuade(Town t, Trip x)
    {
        var sim = VailWorldSimulation.Instance();
        var ws = sim ? sim.FindWorldActor(x.Target) : null;
        if (ws == null || ws.IsDead() || !t.Room || Camp.Crowded) { Tell(x, "found nobody to bring home"); return; }
        var kind = global::Captives.Kind.Of((int)ws.TypeId);
        var luck = Array.Find(Sorts, s => s.Luck > 0 && s.Is(kind.Name)).Luck + (t.Knows(Lore.Paths) ? 0.1f : 0) + (t.Faith - 50) * 0.002f;
        if (Random.value < luck)
        {
            var c = Camp.Recruit(ws, t);
            if (c == null) return;
            x.Who.Add(x.New = c.R.Id);
            Tell(x, $"on the way home with {c.R.Name}");
            c.Note("talked round, on the way to " + t.Name);
            return;
        }
        // It came to blows.
        Tell(x, $"a {kind.Name} would not listen");
        foreach (var id in x.Who)
            if (Camp.ByRec(id) is { } c)
            {
                c.R.Rest = Mathf.Max(c.R.Rest, t.Knows(Lore.Paths) ? 5 : 10);
                if (c.A) c.A.DamageActor(c.A.GetHealth() * 0.5f, true);
                c.Feels(Feeling.Shaken, 900);
            }
    }

    static void Load(Town t, Trip x)
    {
        var good = 1 + 0.25f * x.Who.Sum(id => Camp.ByRec(id) is { } c ? c.Grade(x.Kind == Ore ? Trade.Digger : Trade.Gatherer) : 0);
        void Add(int item, float n) { var k = Mathf.RoundToInt(n * good * Random.Range(0.8f, 1.2f)); if (k > 0) x.Got[item] = x.Got.GetValueOrDefault(item) + k; }
        if (x.Kind == Ore) { Add(664, 3); Add(640, 3); Add(Design.Bone, 2); return; }
        // What the altar is waiting for first, then whatever is always of use.
        var left = 2;
        foreach (var w in Towns.Wants(t)) if (w.Item > 0 && w.Left > 0 && w.Item != 664 && left-- > 0) Add(w.Item, Mathf.Min(6, w.Left));
        Add(Design.Cloth, 3);
        Add(Design.Rope, 1.5f);
        if (left > 0) Add(479, 4);
        if (Random.value < 0.4f) Add(Random.value < 0.5f ? 416 : 527, 1);
        if (Random.value < 0.3f) Add(418, 1);
    }

    static void Return(Town t, Trip x)
    {
        t.Trip = null;
        var got = x.Got.Where(g => g.Value > 0).ToList();
        foreach (var (item, n) in got)
        {
            var left = n - Goods.Add(t, item, n);
            for (var i = 0; i < Mathf.Min(left, 12); i++) Jobs.Drop(item, Fx.Ground(t.Pos + Quaternion.Euler(0, i * 40, 0) * Vector3.forward * 3) + Vector3.up * 0.4f, t.Pos);
        }
        Captive fresh = null;
        foreach (var id in x.Who)
        {
            if (Camp.ByRec(id) is not { } c) continue;
            c.R.Order = c.R.Job = c.R.Job == Order.Trip ? Order.Free : c.R.Job;
            c.Anchor = t.Pos;
            c.R.Area = t.Area;
            c.ResetTask();
            if (id == x.New) fresh = c;
            else
            {
                c.R.Trips++;
                c.Earn(15, x.Kind == Recruit ? c.Grade(Trade.Priest) >= 3 ? Trade.Priest : Trade.Warrior : c.Grade(Trade.Digger) >= 2 && x.Kind == Ore ? Trade.Digger : c.Grade(Trade.Guard) >= 2 ? Trade.Guard : Trade.Gatherer, 8);
            }
            Net.Dirty(c);
        }
        if (fresh != null)
        {
            fresh.Note("came to live in " + t.Name);
            Towns.Pleased(t, 12);
            Fx.Sound(Fx.Drum, t.Pos + Vector3.up);
            if (t.Altar is { } altar) { var n = 0; foreach (var c in Camp.All) if (c.A && c.R.Town == t.Id && c.R.Stage == Stage.Thrall && (c.Pos - t.Pos).sqrMagnitude < 40 * 40) c.Join(c.Worship(altar, n++, c != fresh), "oath"); }
        }
        else if (got.Count > 0) Tell(x, "brought home " + string.Join(", ", got.OrderByDescending(g => g.Value).Take(2).Select(g => Towns.Named(g.Key, g.Value))));
        Towns.Dirty(t);
    }

    // For the colony's page: who is away for it (null: nobody), what for, and when they will be back.
    public static string Who(Town t)
    {
        if (t.Trip is not { } x) return null;
        var who = string.Join(" and ", x.Who.Take(2).Select(id => Camp.ByRec(id)?.R.Name).Where(n => n != null));
        return who.Length > 0 ? who : "two of us";
    }

    public static string When(Town t)
    {
        var x = t.Trip;
        var h = Mathf.CeilToInt(Left(t));
        return (x.Back ? "on the way home" : "for " + (x.Kind == Recruit ? Sorts[x.Want].Text : Texts[x.Kind])) + (h <= 1 ? ", back within the hour" : $", back in {h} hours");
    }
}

public partial class Captive
{
    // Where the two of them are by now: side by side, a few steps apart.
    Vector3 OnTrip(Trip x)
    {
        var i = Mathf.Max(0, x.Who.IndexOf(R.Id));
        var way = (x.Back ? Fx.Flat(Home_.Pos) : new Vector3(x.GoalX, 0, x.GoalZ)) - x.Pos;
        var side = Vector3.Cross(Vector3.up, way.sqrMagnitude > 1 ? way.normalized : Vector3.forward);
        return Fx.Land(x.Pos + side * (i % 2 == 0 ? 1.2f : -1.2f) - way.normalized * (i / 2 * 2));
    }

    IEnumerator Journey(Trip x)
    {
        // Straight on across the woods, a stretch at a time. (Far from everybody the game hardly moves them.)
        var goal = OnTrip(x);
        if (Fx.Flat(goal - Pos).magnitude > 18 && !Seen()) Teleport(goal);
        var ahead = (x.Back ? Fx.Flat(Home_.Pos) : new Vector3(x.GoalX, 0, x.GoalZ)) - Fx.Flat(goal);
        if (ahead.magnitude > 8) goal = Fx.Land(goal + ahead.normalized * 8);
        yield return Walk(OnMap(goal) ?? goal, Pace.Trot, 3, 14);
        var off = Fx.Flat(OnTrip(x) - Pos).magnitude;
        if (!_there && !Seen() || off > 45) Teleport(OnTrip(x));
        else if (ahead.magnitude < 12) yield return Hold(x.Back ? "LookAround" : x.Kind == Trips.Recruit ? "Pray" : "InvestigateBush", 5);
    }
}
