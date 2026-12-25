using System.Collections;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Captives;

// Days in a colony: everyone has a bed, a trade and hours for each thing. They get up, pray, eat, work where the colony
// needs them, sit by the fire in the evening and go to bed; half of the guards keep watch at night.
public partial class Captive
{
    Town Home_ => Towns.Of(this);
    // How far from its spot it works.
    float Around(float own) => Home_ is { } t ? Mathf.Max(own, t.Range + 5) : own;

    // Guards take turns: every other one sleeps in the morning instead.
    bool Nights => Is(Trait.NightOwl) || Duty is Order.Guard or Order.Patrol && Camp.Index(this) % 2 == 1;
    bool Bedtime => Nights ? Camp.Hour is >= 6 and < 12 : Camp.Night;

    int _prayed = -1;

    // What someone who lives in a colony does next.
    void Member(Town t)
    {
        if (R.Order == Order.Trip)
        {
            if (t.Trip is { } trip && trip.Who.Contains(R.Id)) { Idle = false; Do(Journey(trip), "journey"); }
            else R.Order = R.Job;
            return;
        }
        Anchor = t.Pos;
        if (R.Area == t.Area && Fx.Flat(Pos - t.Pos).magnitude > t.Range + 80) { Idle = false; Do(Homeward(t), "home"); return; }
        if ((R.Rest > 0 || Life < 0.45f) && Sickbed(t) is { } sick) { Do(Recover(sick.B, sick.N), "recover"); return; }
        if (_load.Count > 0) { Do(Bring(t), "bring"); return; }
        if (Bedtime) { Do(Sleep(), "sleep"); return; }
        var hour = Camp.Hour;
        if (Config.Hunger && R.Hunger >= (hour is >= 5.5f and < 8 or >= 18 and < 21.5f ? 25 : 50) && Trough(t) is { } trough) { Do(Dine(trough), "eat"); return; }
        if (Config.Hunger && R.Hunger >= 60 && Larder() is { } l) { Do(EatFrom(l), "eat"); return; }
        // Nothing to eat for days: it stops working, but it stays.
        if (R.Hunger >= 100) { Idle = true; Do(Starve(t), "starve"); return; }
        if (hour is >= 5.5f and < 9 && _prayed != Camp.Day && Shrine(t) is { } shrine) { _prayed = Camp.Day; Do(Worship(shrine, Camp.Index(this), false), "pray"); return; }
        if (hour is >= 19.75f and < 21.5f && !Nights) { Idle = false; Do((t.First(Site.Kitchen)?.Pos ?? Fire(t.Range)) is { } f ? ByTheFire(f) : Live(), "fire"); return; }
        // What the workshop made for those who fight.
        if (Time.time > _armAt)
        {
            _armAt = Time.time + 20;
            if (Better(t) is var gear and > 0) { Do(Outfit(t, gear), "arm"); return; }
        }
        var o = Duty == Order.Free ? Needed(t) : Duty;
        _now = o;
        switch (o)
        {
            case Order.Gather: Do(Gather(), "gather"); break;
            case Order.Chop: Do(Chop(), "chop"); break;
            case Order.Haul: Do(Haul(), "haul"); break;
            case Order.Fish: Do(Fish(), "fish"); break;
            case Order.Build: Do(Build(), "build"); break;
            case Order.Guard: Do(Watch(t), "guard"); break;
            case Order.Patrol: Do(Rounds(t), "patrol"); break;
            case Order.Heal: Do(Nurse(t), "heal"); break;
            case Order.Tend: Do(Tend(t), "tend"); break;
            case Order.Train: Do(Train(t), "train"); break;
            case Order.Farm: Do(Farm(t), "farm"); break;
            case Order.Hunt: Do(Hunt(t), "hunt"); break;
            case Order.Dig: Do(Dig(t), "dig"); break;
            case Order.Craft: Do(Craft(t), "craft"); break;
            case Order.Preach: Do(Preach(t), "preach"); break;
            case Order.Mend: Do(Tinker(t), "mend"); break;
            default: Do(Live(), "camp"); break;
        }
    }

    // Far from home with nobody to follow: before anything else it goes back.
    IEnumerator Homeward(Town t)
    {
        var way = Fx.Flat(t.Pos - Pos);
        var goal = Fx.Land(Pos + way.normalized * Mathf.Min(way.magnitude, 35));
        yield return Walk(OnMap(goal) ?? goal, Pace.Trot, 3, 30);
        if (!_there && !Seen()) Teleport(Lodging(t));
    }

    // What it has picked to do by itself. (On clients the host says what it is at.)
    Order _now = Order.Free;
    public Order Task;
    public Order Busy => Net.Client ? Task : R.Order == Order.Follow && Sent ? _errand.Do : Duty == Order.Free ? _now : Duty;
    // Its order, or its trade while whoever it follows isn't here.
    // What it is at apart from its work, in a word. (On clients the host says so.)
    static readonly string[] Habits = { null, "in the infirmary", "eating", "too hungry to work", "praying", "by the fire", "sparring", "cheering", "grieving", "swearing loyalty", "helping a friend", "on a journey", "arming up", "on the way home" };
    static readonly string[] Plans = { null, "recover", "eat", "starve", "pray", "fire", "spar", "cheer", "mourn", "kneel", "help up", "journey", "arm", "home" };
    public int Habit;
    public int Habit_ => Net.Client ? Habit : _plan == null ? 0 : Math.Max(0, Array.IndexOf(Plans, _plan.Name));
    public string Custom => Habits[Mathf.Clamp(Habit_, 0, Habits.Length - 1)];
    // Free for a game with a friend.
    public bool AtHome => R.Order is Order.Camp or Order.Stay || _plan?.Name is "camp" or "fire";

    Order Duty => R.Order == Order.Follow && Home_ != null && !Leader ? R.Job : R.Order;

    // ---- whatever is needed ----

    static readonly Order[] Chores = { Order.Tend, Order.Fish, Order.Preach, Order.Craft, Order.Mend, Order.Farm, Order.Build, Order.Haul, Order.Heal, Order.Hunt, Order.Dig, Order.Chop, Order.Gather };

    // The first thing that needs doing and that nobody else is on already.
    Order Needed(Town t)
    {
        int On(Order o) { var n = 0; foreach (var c in Camp.All) if (c != this && c.R.Town == t.Id && c.R.Stage == Stage.Thrall && c.Busy == o) n++; return n; }
        var folk = t.Folk;
        var hungry = t.Count(Site.Trough) > 0 && t.Meals < folk * 2;
        bool Wanted(Order o)
        {
            var others = On(o);
            return o switch
            {
                Order.Preach => others < 1 && Shrine(t) != null && (t.Faith < 75 || Graves.Waiting(t) > 0 && Graves.Free(t) != null || Prisoner(t) != null),
                Order.Craft => others < 1 && Goods.Wanted(t) != null,
                Order.Mend => others < 1 && (t.Built.Exists(b => b.Hurt) || Goods.Count(t, 414) > 0 && Motors.Dry(t.Pos, t.Range + 25) != null),
                Order.Farm => others < 1 + folk / 6 && Fields.Next(this, t, out _),
                Order.Hunt => others < 1 && (hungry || Goods.Room(t, 433) > 0 && Goods.Count(t, 433) < folk * 2),
                Order.Dig => others < 1 && Goods.Room(t, Rock) > 5,
                Order.Tend => (hungry || Prisoner(t) != null) && others < 1 + folk / 6,
                Order.Fish => hungry && others < 1 + folk / 6 && (Time.time > _dryUntil),
                Order.Build => others < 2 && Jobs.Site(t.Pos, t.Range + 5),
                Order.Haul => others < 1 && Jobs.Log(this, t.Range + 10, out _) > 0 && Camp.StorageFor(t.Pos, t.Range, Log) != null,
                Order.Heal => others < 1 && Patient(t) != null,
                Order.Chop => HasAxe && others < 1 && Camp.StorageFor(t.Pos, t.Range, Log) != null,
                _ => true,
            };
        }
        // What it was born for comes first; then whatever needs doing that it is any good at.
        foreach (var o in Chores) if (o != Order.Gather && Callings.Gifted(R, Callings.Of(o)) && Camp.Allowed(this, o) && Wanted(o)) return o;
        foreach (var o in Chores) if (Callings.Cap(R, Callings.Of(o)) >= (o is Order.Gather or Order.Tend or Order.Fish ? 1 : 2) && Camp.Allowed(this, o) && Wanted(o)) return o;
        return Order.Gather;
    }

    float _dryUntil;

    // ---- beds ----

    Building _home, _lying;
    int _bed;
    float _bedAt;
    // It is lying in a bed of its own (or in the infirmary).
    public Building Lying => _lying;
    public bool HasBed => !Net.Client && Bedroom() != null || R.Bed != null;

    static bool Slept(Building b, int n, Captive but)
    {
        foreach (var c in Camp.All) if (c != but && c.R.Stage != Stage.Escaped && c._home == b && c._bed == n) return true;
        return false;
    }

    // Its own bed: the one it had, or the nearest free one of its colony (without a colony, one close to its spot).
    public Building Bedroom()
    {
        var t = Home_;
        if (_home is { Up: true } && _home.Town == t) return _home;
        _home = null;
        if (Time.time < _bedAt) return null;
        _bedAt = Time.time + 6;
        if (R.Bed is { Length: >= 3 } was)
        {
            foreach (var b in Buildings.All)
                if (b.Root && b.D.Beds.Length > was[2] && b.Kind is Site.Tent or Site.Hut && b.Town == t && Mathf.Abs(b.Pos.x - was[0]) + Mathf.Abs(b.Pos.z - was[1]) < 1 && !Slept(b, (int)was[2], this)) { _bed = (int)was[2]; return _home = b; }
            // (While a save is loading, the tents may take a moment.)
            if (Time.timeSinceLevelLoad < 60) return null;
            R.Bed = null;
        }
        var d = float.MaxValue;
        var bed = 0;
        foreach (var b in Buildings.All)
        {
            if (!b.Root || b.Kind is not (Site.Tent or Site.Hut) || b.Town != t || t == null && (b.Pos - Anchor).sqrMagnitude > 30 * 30) continue;
            var x = (b.Pos - Anchor).sqrMagnitude;
            if (x >= d) continue;
            for (var n = 0; n < b.D.Beds.Length; n++) if (!Slept(b, n, this)) { d = x; _home = b; bed = n; break; }
        }
        if (_home == null) return null;
        _bed = bed;
        R.Bed = new[] { _home.Pos.x, _home.Pos.z, bed };
        Net.Dirty(this);
        return _home;
    }

    (Building B, int N)? Sickbed(Town t)
    {
        if (_lying is { Up: true, Kind: Site.Infirmary }) return (_lying, _sick);
        foreach (var b in t.Built)
        {
            if (!b.Root || b.Kind != Site.Infirmary) continue;
            for (var n = 0; n < b.D.Beds.Length; n++)
            {
                var taken = false;
                foreach (var c in Camp.All) if (c != this && c._lying == b && c._sick == n) { taken = true; break; }
                if (!taken) return (b, n);
            }
        }
        return null;
    }

    int _sick;

    static IEnumerator Wait_(float secs)
    {
        for (var end = Time.time + secs; Time.time < end;) yield return null;
    }

    // Lies down in a bed for as long as it wants to.
    IEnumerator Lie(Building b, int n, Func<bool> more)
    {
        var (at, yaw) = b.D.Beds[n];
        var way = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
        yield return Walk(Fx.Ground(b.At(at + way * 1.9f)), Pace.Walk, 0.7f, 70);
        if (!b.Root || !_there && Fx.Flat(b.At(at) - Pos).magnitude > 4) yield break;
        Halt();
        _lying = b;
        _sick = n;
        // Onto the middle of the hide, with its feet towards the way out. (Giants sit where the roof is high enough.)
        var (by, off) = Kind.Lies;
        if (Kind.Big && b.Kind == Site.Tent) off = new Vector3(0, 0, 0.3f);
        else if (Kind.Big && b.Kind == Site.Hut && Mathf.Abs(at.x) > 1.2f) off = new Vector3(0, 0, 1.25f);
        Pose("Crouch");
        Lay(b.At(at - way * 0.88f + Quaternion.Euler(0, yaw, 0) * off), b.Root.rotation * Quaternion.Euler(0, yaw + by, 0), 0.9f);
        yield return Wait_(0.9f);
        Pose("Sleep");
        while (b.Root && more()) yield return null;
        yield return Rise();
        if (b.Root)
        {
            Pose("Crouch");
            Lay(Fx.Ground(b.At(at + way * 1.6f)), Quaternion.LookRotation(Fx.Flat(b.Root.rotation * way)), 0.8f);
            yield return Wait_(0.8f);
        }
        GetUp();
        yield return Hold("CatchBreath", 2.5f);
    }

    // ---- hurt ----

    IEnumerator Recover(Building b, int n)
    {
        yield return Lie(b, n, () => (R.Rest > 0 || Life < 0.97f) && R.Hunger < 90);
        if (_lying == null && R.Rest <= 0) Feels(Feeling.Grateful, 300);
    }

    // Lying in the infirmary it mends, faster with a healer about.
    void Mend(float hours)
    {
        var nurse = 0;
        foreach (var c in Camp.All) if (c != this && c.R.Town == R.Town && c.Busy == Order.Heal && c.R.Stage == Stage.Thrall) nurse = Mathf.Max(nurse, 1 + c.Grade(Trade.Healer));
        if (Home_ is { } t && t.Knows(Lore.Herbs)) hours *= 2;
        R.Rest = Mathf.Max(0, R.Rest - hours * (1 + 0.5f * nurse));
        if (A) Heal(A.GetMaxHealth() * hours * (0.12f + 0.06f * nurse));
    }

    // It bled out, but its people have an infirmary: they carry it there. (Never while somebody is looking.)
    bool Carried()
    {
        if (Home_ is not { } t || Sickbed(t) is not { } bed) return false;
        if (Seen()) { R.Down = 4; return true; }
        R.Down = 0;
        _downTick = 0;
        R.Rest = 20;
        Heal(A.GetMaxHealth() * 0.2f - A.GetHealth());
        StandUp();
        Teleport(Fx.Ground(bed.B.At(bed.B.D.Beds[bed.N].At + Vector3.forward * 1.6f)));
        Feels(Feeling.Shaken, 600);
        Note("nearly died, now in the infirmary");
        Towns.Lost(t, 2);
        Net.Dirty(this);
        return true;
    }

    // ---- food ----

    Building Trough(Town t)
    {
        Building best = null;
        var d = float.MaxValue;
        foreach (var b in t.Built) if (b.Root && b.Kind == Site.Trough && b.Food.Count > 0 && (b.Pos - Pos).sqrMagnitude is var x && x < d) { d = x; best = b; }
        return best;
    }

    IEnumerator Dine(Building b)
    {
        var place = Camp.Index(this);
        yield return Walk(Fx.Ground(b.Round(place)), Pace.Walk, 0.5f, 60);
        if (!b.Root || !_there && Fx.Flat(b.Pos - Pos).magnitude > 3.5f) { yield return Hold("CatchBreath", 5); yield break; }
        Face(b.Pos);
        while (R.Hunger > 20 && b.Root && Buildings.Take(b) is var food and > 0)
        {
            Eat(food);
            // A cook's meals go further.
            R.Hunger = Mathf.Max(0, R.Hunger - 45 - 10 * Best(Trade.Cook));
            Heal(12);
            Will_(-2);
            while (Time.time < _poseAt) yield return null;
        }
        yield return Rise();
    }

    // Nobody is around to see it: its days go by all the same. It eats what there is and brings in a little.
    float _yield;
    Vector3 _lodge, _lodgeOf;
    bool _lodgeNight;

    void Absent(Town t, float hours)
    {
        if (R.Order == Order.Trip) return;
        Building trough = null;
        foreach (var b in t.Built) if (b.Root && b.Kind == Site.Trough && (trough == null || b.Food.Count > trough.Food.Count)) trough = b;
        while (R.Hunger >= 45 && trough != null && Buildings.Take(trough) > 0) R.Hunger = Mathf.Max(0, R.Hunger - 45);
        if (R.Hunger >= 100 || R.Rest > 0 || Camp.Night) return;
        _yield += hours;
        if (_yield >= 1 && Unseen(t)) { _yield = 0; return; }
        var food = R.Job is Order.Fish or Order.Tend || R.Job == Order.Free && t.Meals < t.Folk * 2;
        if (_yield < (food ? 2.2f : 1)) return;
        _yield = 0;
        if (food)
        {
            if (trough == null || trough.Food.Count >= Buildings.Portions) return;
            Buildings.Put(trough, R.Job == Order.Fish ? 436 : Wild[Random.Range(0, Wild.Length)]);
            Practise(R.Job == Order.Fish ? Trade.Fisher : Trade.Cook, 1);
        }
        else if (R.Job is Order.Gather or Order.Free && Stash < StashCap)
        {
            int s = Random.Range(1, 4), r = Random.Range(0, 2);
            R.Sticks += s - Goods.Add(t, Stick, s);
            R.Rocks += r - Goods.Add(t, Rock, r);
            Practise(Trade.Gatherer, 0.5f);
        }
    }

    // What it still carries goes into the store.
    public void Deliver(Town t)
    {
        if (t.Barn == null || _load.Count == 0) return;
        foreach (var (item, n) in _load) Goods.Add(t, item, n);
        _load.Clear();
        if (CarryId != 0) Carry(0);
    }

    // An hour's worth of the trades that fill the storehouse. True: it was at one of them.
    bool Unseen(Town t)
    {
        if (t.Barn == null) return false;
        Deliver(t);
        switch (R.Job)
        {
            case Order.Hunt:
                if (Random.value > 0.3f + 0.15f * Grade(Trade.Hunter)) break;
                Goods.Add(t, 433, t.Knows(Lore.Game) ? 2 : 1);
                if (Random.value < 0.3f) Goods.Add(t, Hide_, 1);
                R.Prey++;
                Practise(Trade.Hunter, 1);
                break;
            case Order.Dig:
                if (Random.value < 0.35f) Goods.Add(t, Bone_, 1); else Goods.Add(t, Rock, Random.Range(1, 3));
                Practise(Trade.Digger, 0.7f);
                break;
            case Order.Farm:
                Goods.Add(t, Wild[Random.Range(0, Wild.Length)], Random.Range(1, 3));
                Practise(Trade.Farmer, 0.7f);
                break;
            case Order.Craft:
                if (t.Count(Site.Workshop) == 0 || Goods.Wanted(t) is not { } g || !Goods.Use(t, g)) break;
                Goods.Add(t, g.Item, g.Makes);
                R.Goods += g.Makes;
                Practise(Trade.Crafter, 1.5f);
                break;
            case Order.Preach:
                Towns.Pleased(t, 0.5f + 0.25f * Grade(Trade.Priest));
                Practise(Trade.Priest, 0.7f);
                break;
            default: return false;
        }
        return true;
    }

    // Where it is found when somebody comes home.
    Vector3 Lodging(Town t)
    {
        if ((_lodgeOf - t.Pos).sqrMagnitude < 0.01f && _lodgeNight == Camp.Night) return _lodge;
        _lodgeOf = t.Pos;
        _lodgeNight = Camp.Night;
        var p = _lodgeNight && _home is { Up: true } ? _home.Door : Mine(t.Pos, 4);
        return _lodge = Fx.Ground(p, t.Y + (R.Area != 0 ? 1.5f : 8));
    }

    void Will_(float by) => R.Will = Mathf.Clamp(R.Will + by, 0, 100);

    // The best grade anyone of its colony has in a trade.
    int Best(Trade trade)
    {
        var g = 0;
        foreach (var c in Camp.All) if (c.R.Town == R.Town && c.R.Stage == Stage.Thrall) g = Mathf.Max(g, c.Grade(trade));
        return g;
    }

    IEnumerator Starve(Town t)
    {
        var b = t.Built.Find(x => x.Root && x.Kind == Site.Trough);
        yield return Walk(Fx.Ground(b != null ? b.Round(Camp.Index(this)) : Mine(Anchor, 2)), Pace.Walk, 1.2f, 60);
        yield return Hold(Pick("InjuredSit", "CatchBreath", "Sit"), Random.Range(12f, 22f), b?.Pos);
    }

    // The nearest tied captive of the colony that needs feeding.
    static Captive Prisoner(Town t)
    {
        foreach (var c in Camp.All) if (c.R.Town == t.Id && c.Detained && c.A && c.R.Hunger >= 45) return c;
        return null;
    }

    public static readonly int[] Wild = { 445, 446, 447, 448, 594, 595, 397, 398, 399 };

    // The cook: brings food from the stores to the trough, feeds whoever is tied up, and looks for more in the woods.
    IEnumerator Tend(Town t)
    {
        Idle = false;
        var trough = t.Built.Where(b => b.Root && b.Kind == Site.Trough && b.Food.Count < Buildings.Portions).OrderBy(b => b.Food.Count).FirstOrDefault();
        var hungry = Prisoner(t);
        if (hungry != null && Trough(t) is { } full)
        {
            yield return Walk(Fx.Ground(full.Round(Camp.Index(this))), Pace.Walk, 0.6f, 60);
            if (!full.Root || Buildings.Take(full) is not (var food and > 0)) yield break;
            Carry(food);
            yield return Walk(hungry.A ? hungry.Pos : full.Pos, Pace.Walk, 1.4f, 60);
            Carry(0);
            if (hungry.A && hungry.Detained && (hungry.Pos - Pos).sqrMagnitude < 9)
            {
                Face(hungry.Pos);
                hungry.R.Hunger = 0;
                hungry.Lower(8, 1);
                hungry.Eat(food);
                Earn(1.5f, Trade.Cook, 2);
                yield return Hold("InvestigateBush", 1.5f, hungry.Pos);
            }
            yield break;
        }
        if (trough == null) { yield return Walk(Ring(Anchor, 3, 9), Pace.Walk, 1, 25); yield return Nothing(); yield break; }
        if (Camp.StorageWith(t.Pos, t.Range, Camp.Food) is { } s && t.Meals < t.Folk * 4)
        {
            yield return Walk(s.Pos, Pace.Walk, 2f);
            var got = new List<int>();
            while (_there && got.Count < 3 + Grade(Trade.Cook) && Camp.TakeFrom(s, Camp.Food, out var item)) got.Add(item);
            if (got.Count > 0)
            {
                yield return Hold("InvestigateBush", 1.5f, s.Pos);
                if (t.First(Site.Kitchen) is { } pot) yield return Stew(pot, got);
                yield return Serve(trough, got);
                yield break;
            }
        }
        // The woods always have something for those who know where to look.
        var found = new List<int>();
        for (var i = 0; i < 2 + Grade(Trade.Cook); i++)
        {
            yield return Walk(Ring(t.Pos, Mathf.Min(12, t.Range * 0.5f), t.Range + 8), Pace.Walk, 1.2f, 45);
            yield return Hold("InvestigateBush", 5 * Pace1(Trade.Cook));
            if (Random.value < 0.75f) found.Add(Wild[Random.Range(0, Wild.Length)]);
        }
        if (found.Count > 0) yield return Serve(trough, found);
    }

    // Out of the pot there is twice as much of everything.
    IEnumerator Stew(Building pot, List<int> food)
    {
        Carry(food[0]);
        yield return Walk(Fx.Ground(pot.Round(Camp.Index(this) % 6)), Pace.Walk, 0.5f, 60);
        Carry(0);
        if (!pot.Root || !_there) yield break;
        Fx.Sound(Fx.Splash, pot.Pos + Vector3.up);
        yield return Hold("InvestigateBush", 9 * Pace1(Trade.Cook), pot.Pos);
        food.AddRange(food.ToArray());
    }

    IEnumerator Serve(Building b, List<int> food)
    {
        Carry(food[0]);
        yield return Walk(Fx.Ground(b.Round(Camp.Index(this) + 1)), Pace.Walk, 0.6f, 80);
        Carry(0);
        if (!b.Root) yield break;
        Face(b.Pos);
        Pose("InvestigateBush");
        foreach (var f in food)
        {
            if (!b.Root || b.Food.Count >= Buildings.Portions) break;
            Buildings.Put(b, f);
            Fx.Sound(Fx.Drop, b.Pos);
            yield return Pause(0.5f);
        }
        R.Loads++;
        Earn(1, Trade.Cook, 1.5f);
        yield return Rise();
    }

    // ---- faith ----

    static Building Shrine(Town t) => t.Built.Find(b => b.Root && b.Kind == Site.Temple) ?? (t.Altar is { Up: true } a ? a : null);

    public IEnumerator Worship(Building b, int place, bool feast)
    {
        yield return Walk(Fx.Ground(b.Round(place)), feast ? Pace.Trot : Pace.Walk, 0.6f, 60);
        if (!b.Root) yield break;
        if (Random.value < 0.4f || feast) Voice("idle_praying", 5);
        yield return Hold("Pray", feast ? 7 : Random.Range(9f, 18f), b.Pos);
        if (Home_ is { } t) Towns.Pleased(t, b.Kind == Site.Temple ? 2 : 1.2f);
        if (feast) yield return Hold(Can("DanceToMusic") ? "DanceToMusic" : "TauntFullbody", Random.Range(6f, 10f), b.Pos);
        else Earn(0.5f);
    }

    // Brought to the altar on the rope: it kneels down before it, and doesn't get up again.
    Building _altar;
    Town _for;
    float _dieAt, _walkEnd;
    Vector3 _kneel;
    // This player has just given it to the altar.
    public float Offered;

    public void Doom(Town t, Vector3 by)
    {
        if (t.Altar is not { Up: true } altar || !A || _altar != null) return;
        _altar = altar;
        _for = t;
        _dieAt = 0;
        _walkEnd = Time.time + 7;
        // Where whoever brought it can watch: beside them, not behind the altar.
        var best = float.MaxValue;
        for (var i = 0; i < altar.D.Round.Length; i++)
        {
            var at = altar.Round(i);
            var d = Fx.Flat(at - by).magnitude;
            d = (d < 1.5f ? 9 : d) + Fx.Flat(at - Pos).magnitude * 0.3f;
            if (d >= best) continue;
            best = d;
            _kneel = at;
        }
        _kneel = Fx.Ground(_kneel);
        _actUntil = 0;
        Voice("freakout", 3);
    }

    void Doomed()
    {
        if (!_altar.Up) { _altar = null; return; }
        if (_dieAt == 0)
        {
            Set("ScaredFace", true);
            if (!Move(_kneel, Pace.Leash, 0.6f) && Time.time < _walkEnd) return;
            Halt();
            Face(_altar.Pos);
            Pose("Pray");
            Voice("idle_praying", 5);
            Fx.Sound(Fx.Drum, _altar.Pos);
            _dieAt = Time.time + 5.5f;
            foreach (var c in Camp.All) if (c != this && c.A && c.R.Town == _for.Id && c.R.Stage == Stage.Thrall && (c.Pos - _altar.Pos).sqrMagnitude < 25 * 25) c.Join(c.Cheer(_altar.Pos), "cheer");
            return;
        }
        Speed(0);
        if (Time.time < _dieAt) return;
        Fx.Sound(Fx.Hit, Chest);
        Towns.Sacrificed(_for, this);
        _altar = null;
        Pose(null);
        A.DamageActor(A.GetHealth() + 100, false);
    }

    // ---- keeping watch ----

    // From one of the places that matter to the next, looking outwards.
    IEnumerator Watch(Town t)
    {
        _beat++;
        var posts = t.Built.Where(b => b.Root && b.Kind is not (Site.Trough or Site.Stake)).ToList();
        Vector3 at;
        var k = (_beat + R.Id) % (posts.Count + 3);
        if (k >= 0 && k < posts.Count) at = posts[k].Door;
        else at = t.Pos + Quaternion.Euler(0, _beat * 97 + R.Id % 360, 0) * Vector3.forward * (t.Range * 0.8f);
        at = OnMap(at) ?? Floor(at, t.Y, 12);
        yield return Walk(at, Pace.Walk, 1.4f);
        yield return Hold(Pick("IdleLook", "LookAround", null, "IdleFidget"), Random.Range(14f, 30f), Pos + Fx.Flat(Pos - t.Pos));
        Practise(Trade.Guard, 0.3f);
    }

    // Round the borders, pole by pole.
    IEnumerator Rounds(Town t)
    {
        _beat = (_beat + 1) % 9;
        var goal = t.Pos + Quaternion.Euler(0, _beat * 40 + R.Id % 40, 0) * Vector3.forward * (t.Range - 2);
        yield return Walk(OnMap(goal) ?? Floor(goal, t.Y, 14), Pace.Walk, 1.8f);
        if (_beat % 3 == 0) yield return Hold(Pick("IdleLook", "LookAround"), Random.Range(3f, 8f), Pos + Fx.Flat(Pos - t.Pos));
        Practise(Trade.Guard, 0.15f);
    }

    // ---- the healer ----

    // Who needs one most: whoever bleeds on the ground, then whoever is worst off.
    Captive Patient(Town t)
    {
        Captive best = null;
        var worst = 0.8f;
        foreach (var c in Camp.All)
        {
            if (c == this || !c.A || c.R.Stage != Stage.Thrall || c.Brain || (c.Pos - t.Pos).sqrMagnitude > (t.Range + 20) * (t.Range + 20)) continue;
            var life = c.R.Down > 0 ? -1 : c.Life;
            if (life < worst) { worst = life; best = c; }
        }
        return best;
    }

    static readonly int[] Medicine = { 451, 437 };
    int _dose;

    // What it had taken for a patient it never got to.
    void PutBack()
    {
        if (_dose == 0) return;
        if (Home_ is { } t) Camp.Store(t.Pos, t.Range, _dose, 1);
        if (CarryId == _dose) Carry(0);
        _dose = 0;
    }

    IEnumerator Nurse(Town t)
    {
        if (Patient(t) is not { } c)
        {
            Idle = false;
            // Nobody is hurt: it keeps to the infirmary, or gathers herbs.
            var b = t.Built.Find(x => x.Root && x.Kind == Site.Infirmary);
            yield return Walk(b != null && Random.value < 0.6f ? Fx.Ground(b.Round(Random.Range(0, 2))) : Ring(Anchor, 4, t.Range * 0.8f), Pace.Walk, 1, 50);
            yield return Hold(Pick("InvestigateBush", "Sit", "LookAround", "Pray"), Random.Range(8f, 18f));
            yield break;
        }
        Idle = false;
        if (c.R.Down > 0) { c._helper = this; yield return HelpUp(c); Practise(Trade.Healer, 4); yield break; }
        // Medicine from the stores, if there is any, does more than bare hands.
        var good = 0.18f;
        if (Camp.StorageWith(t.Pos, t.Range, Medicine) is { } s)
        {
            yield return Walk(s.Pos, Pace.Walk, 2f, 40);
            if (_there && Camp.TakeFrom(s, Medicine, out var item)) { good = 0.4f; _dose = item; Carry(item); yield return Pause(0.6f); }
        }
        for (var i = 0; i < 3 && c.A; i++)
        {
            c.Await(this, 22);
            yield return Walk(c.Pos, Pace.Trot, 1.3f, 20);
            if (!c.A || (c.Pos - Pos).sqrMagnitude < 6) break;
        }
        if (!c.A || (c.Pos - Pos).sqrMagnitude > 9) { c.Await(null, 0); PutBack(); yield break; }
        c.Listen(0, false);
        c.Await(this, 4 * Pace1(Trade.Healer) + 1);
        Carry(0);
        Face(c.Pos);
        yield return Hold("InvestigateBush", 4 * Pace1(Trade.Healer), c.Pos);
        c.Await(null, 0);
        if (!c.A || (c.Pos - Pos).sqrMagnitude > 12) { PutBack(); yield break; }
        _dose = 0;
        c.Heal(c.A.GetMaxHealth() * (good + 0.08f * Grade(Trade.Healer)));
        c.R.Rest = Mathf.Max(0, c.R.Rest - 4);
        c.Feels(Feeling.Grateful, 240);
        Camp.Closer(this, c, 5);
        Earn(2.5f, Trade.Healer, 3);
    }

    // ---- practice ----

    IEnumerator Train(Town t)
    {
        var free = t.Built.Where(b => b.Root && b.Kind == Site.Stake && !Camp.All.Any(c => c.R.Stage == Stage.Tied && (c.Anchor - b.Pos).sqrMagnitude < 2)).ToList();
        if (free.Count == 0) { yield return Nothing(); yield break; }
        Idle = false;
        var post = free[Mathf.Abs(R.Id) % free.Count];
        yield return Walk(Fx.Ground(post.Round(Camp.Index(this))), Pace.Trot, 0.6f, 60);
        if (!post.Root) yield break;
        for (var i = 0; i < 8 && post.Root; i++)
        {
            Face(post.Pos);
            SetInt("AttackType", 1 + Random.Range(0, 3));
            Set("Attack", true);
            yield return Pause(0.5f);
            Set("Attack", false);
            Fx.Sound(Fx.Chop, post.Pos + Vector3.up * 1.3f);
            yield return Pause(Random.Range(0.8f, 1.5f));
        }
        Earn(1, Trade.Warrior, 1.6f);
        yield return Hold(Pick("CatchBreath", "TauntFullbody", "IdleFidget"), Random.Range(4f, 9f), post.Pos);
    }

    // ---- how far it can rise ----

    // A band on the move makes loyal fighters. More than that takes a home, and the highest honour a temple.
    public Rank Ceiling
    {
        get
        {
            // (No colonies in this game: nobody is held back for lack of one.)
            if (Towns.Limit == 0) return Rank.Sworn;
            if (Home_ is not { } t) return Rank.Loyal;
            if (t.Level >= 3 && t.Faith >= 40 && t.Count(Site.Temple) > 0 && R.Bed != null) return Rank.Sworn;
            return R.Bed != null && t.Count(Site.Trough) > 0 && t.Level >= 2 ? Rank.Trusted : Rank.Loyal;
        }
    }

    // What it is still missing (null: nothing but time).
    public string Lacks
    {
        get
        {
            if (R.Rank < Ceiling || R.Rank >= Rank.Sworn) return null;
            if (Home_ is not { } t) return "needs a colony";
            if (R.Bed == null) return "needs a bed of its own";
            if (t.Count(Site.Trough) == 0) return "needs a trough to eat from";
            if (t.Level < 2) return "needs a bigger colony";
            if (R.Rank < Rank.Trusted) return null;
            return t.Count(Site.Temple) == 0 ? "needs a temple" : t.Level < 3 ? "needs a bigger colony" : "needs more faith";
        }
    }
}
