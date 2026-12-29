using System.Collections;
using Sons.Ai.Vail;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Captives;

// What a thrall does with its day, step by step. A step yields null to go on next tick, or another plan to run first.
sealed class Plan
{
    readonly Stack<IEnumerator> _s = new();
    public readonly string Name;

    public Plan(IEnumerator e, string name)
    {
        _s.Push(e);
        Name = name;
    }

    public bool Step()
    {
        for (var i = 0; i < 12 && _s.Count > 0; i++)
        {
            var e = _s.Peek();
            if (!e.MoveNext()) _s.Pop();
            else if (e.Current is IEnumerator sub) _s.Push(sub);
            else return true;
        }
        return _s.Count > 0;
    }
}

public partial class Captive
{
    Plan _plan;
    string _doing2 => _plan?.Name ?? "-";
    // A shared moment (a ceremony, sparring, mourning) goes before the order it was given.
    bool _scene;
    bool _there;

    // Lets go of whatever it was doing.
    public void Drop()
    {
        _actUntil = 0;
        GetUp();
        if (_plan == null && CarryId == 0 && !_scene) return;
        _plan = null;
        _scene = false;
        Unclaim();
        Spill();
        _carryOff = 0;
        if (A && _pose != null) Pose(null);
        Hops(true);
        if (A) Halt();
    }

    // What is in its arms, on the way to its pile or a storage.
    int _sticks, _rocks;

    // Interrupted with its hands full: nothing of it gets lost.
    void Spill()
    {
        R.Sticks += _sticks;
        R.Rocks += _rocks;
        _sticks = _rocks = 0;
        PutBack();
        // (What it had for the storehouse it brings there later.)
        if (CarryId == 0) return;
        if (A && CarryId == Log) Jobs.Drop(Log, Pos + A.transform.right * 0.8f + Vector3.up * 1.1f, Anchor);
        if (CarryId == 436 && _carryOff == 0) R.Fish++;
        Carry(0);
    }

    public void ResetTask()
    {
        _errand = default;
        _sicUntil = 0;
        Drop();
        _trail.Clear();
        _marching = false;
        _poseAt = 0;
        _straightUntil = 0;
        _fails = _stuck = 0;
    }

    void Do(IEnumerator e, string name) => _plan = new Plan(e, name);

    // Asks it for a moment together, unless it is busy with something that matters more.
    public bool Join(IEnumerator e, string name)
    {
        if (Net.Client || !A || Brain || _scene || R.Down > 0 || Leaving || Asleep || R.Stage != Stage.Thrall) return false;
        Drop();
        Do(e, name);
        _scene = true;
        return true;
    }

    float _sickAt;

    void Thrall()
    {
        if (Watchful()) return;
        if (_actUntil > 0)
        {
            Speed(0);
            if (Time.time < _actUntil) return;
            _actUntil = 0;
            if (_plan == null) Do(Rise(), "rise");
        }
        if (Listening()) return;
        if (_promoted && Promote()) return;
        if (R.Order == Order.Release && Time.time > _until) { StartLeaving(); return; }
        // Badly hurt it leaves whatever it is at for a bed in the infirmary.
        if (Time.time > _sickAt)
        {
            _sickAt = Time.time + 2;
            if (Life < 0.45f && _plan is { Name: not ("recover" or "eat") } && !(R.Order == Order.Follow && Leader) && R.Order is not (Order.Stay or Order.Release or Order.Trip) && Home_ is { } home && Sickbed(home) != null) Drop();
        }
        if (_plan != null)
        {
            if (_plan.Step()) return;
            _plan = null;
            _scene = false;
            GetUp();
        }
        if (_boast) { _boast = false; Do(Boast(), "boast"); return; }
        if (R.Order == Order.Follow && Leader is { } l && l) { if (!Runs(l)) Follow(); return; }
        // Those with a home live by its hours. (So does one whose leader isn't here.)
        if (Home_ is { } t && R.Order is not (Order.Stay or Order.Release)) { Member(t); return; }
        if (Home_ == null) Shed();
        switch (R.Order)
        {
            case Order.Guard: Do(Guard(), "guard"); break;
            case Order.Patrol: Do(Patrol(), "patrol"); break;
            default:
                if (Camp.Night && !Is(Trait.NightOwl)) Do(Sleep(), "sleep");
                else if (R.Hunger >= 60 && Config.Hunger && Larder() is { } food) Do(EatFrom(food), "eat");
                else if (Camp.Dusk && R.Order != Order.Camp && Fire(R.Order == Order.Stay ? 12 : 25) is { } f) { Idle = false; Do(ByTheFire(f), "fire"); }
                else
                    switch (R.Order)
                    {
                        case Order.Gather: Do(Gather(), "gather"); break;
                        case Order.Chop: Do(Chop(), "chop"); break;
                        case Order.Haul: Do(Haul(), "haul"); break;
                        case Order.Fish: Do(Fish(), "fish"); break;
                        case Order.Build: Do(Build(), "build"); break;
                        case Order.Camp: Do(Live(), "camp"); break;
                        default: Do(Wait(), "wait"); break;
                    }
                break;
        }
    }

    // Spoken to: it stops and turns to whoever has its page open. (With a limit: a "done" lost on the way never holds it
    // for long.)
    ulong _talker;
    float _listenUntil;

    public void Listen(ulong player, bool on)
    {
        _talker = player;
        _listenUntil = on && !_scene && !Asleep ? Time.time + 40 : 0;
    }

    // Another one is on its way to it with something that takes both of them: it stands still until then.
    Captive _visitor;
    float _visitUntil;

    public void Await(Captive who, float secs)
    {
        _visitor = who;
        _visitUntil = Time.time + secs;
    }

    bool Listening()
    {
        if (Time.time < _visitUntil)
        {
            if (_visitor is { A: not null } v && !_scene && !Asleep && R.Order != Order.Follow && (v.Pos - Pos).sqrMagnitude < 50 * 50)
            {
                Halt();
                _stuckAt = Time.time + 4;
                if (Low) return true;
                Up();
                Face(v.Pos);
                return true;
            }
            _visitUntil = 0;
        }
        if (Time.time > _listenUntil) return false;
        var t = Camp.Player(_talker);
        if (!t || Fx.Flat(t.position - Pos).sqrMagnitude > 64) { _listenUntil = 0; return false; }
        Halt();
        _stuckAt = Time.time + 4;
        if (Low) return true;
        Up();
        Face(t.position);
        return true;
    }

    // ---- steps every plan is made of ----

    IEnumerator Walk(Vector3 goal, Pace pace, float stop, float secs = 60)
    {
        GetUp();
        Unstick();
        _there = false;
        _stuck = _edges = 0;
        _leftGoal = default;
        _stuckAt = Time.time + 4;
        _last = Pos;
        var end = Time.time + secs;
        while (Time.time < end && _stuck < 3)
        {
            if (Move(goal, pace, stop)) { _there = true; _lost = 0; yield break; }
            yield return null;
        }
        _lost += OffMap ? 2 : 1;
        Halt();
    }

    IEnumerator Hold(string pose, float secs, Vector3? at = null)
    {
        Halt();
        if (at is { } p) Face(p);
        Pose(pose, secs);
        var end = Time.time + secs;
        while (Time.time < end) yield return null;
        yield return Rise();
    }

    // To its place at a building, turned to what it does there.
    IEnumerator At(Building b, int place, Vector3? look = null, float secs = 60, Pace pace = Pace.Walk)
    {
        var spot = Fx.Ground(b.Round(place));
        yield return Walk(spot, pace, 0.5f, secs);
        if (_there && b.Root) yield return Station(spot, look ?? b.Pos);
    }

    // Works on exactly this spot until it walks on: its gestures would carry it a metre about, and up onto the table.
    // (Not where somebody else already is: two bodies in one would be worse.)
    IEnumerator Station(Vector3 spot, Vector3 look)
    {
        var way = Fx.Flat(look - spot);
        if (!A || way.sqrMagnitude < 0.01f || Fx.Flat(spot - Pos).sqrMagnitude > 2.6f || Mathf.Abs(spot.y - Pos.y) > 1) yield break;
        if (_put is { } p && (p.At - spot).sqrMagnitude < 0.01f) yield break;
        foreach (var c in Camp.All) if (c != this && c.A && (c._put is { } q ? q.At : c.Pos) is var at && Fx.Flat(at - spot).sqrMagnitude < 0.3f) yield break;
        Halt();
        Lay(spot, Quaternion.LookRotation(way), 0.4f);
        yield return Wait_(0.4f);
    }

    // Back on its feet before anything else.
    IEnumerator Rise()
    {
        if (_pose == null) yield break;
        var (clip, low, left) = (_an.GetCurrentAnimatorStateInfo(0).fullPathHash, Low, _pose == "Sleep" ? 1.3f : -1);
        Pose(null);
        if (left < 0)
        {
            yield return Wait_(0.2f);
            for (var end = Time.time + 4; (left = Loose(clip, low)) < 0 && Time.time < end;) yield return null;
        }
        yield return Wait_(left);
        _posed = false;
    }

    bool Low => _pose is "Sit" or "Sleep" or "Pray" or "Crouch" or "EatFood" or "MournBody" or "InjuredSit" or "DrinkWater";

    IEnumerator Pause(float secs)
    {
        Halt();
        var end = Time.time + secs;
        while (Time.time < end) yield return null;
    }

    // The floor at a point: under a cave's roof it is looked for from just above its spot.
    Vector3 Floor(Vector3 p, float y, float up = 4) => Fx.Ground(p, y + (R.Area != 0 ? Mathf.Min(up, 1.5f) : up));

    Vector3 Ring(Vector3 c, float min, float max)
    {
        var d = Random.insideUnitCircle.normalized * Random.Range(min, max);
        var p = c + new Vector3(d.x, 0, d.y);
        return OnMap(p) is { } at && Fx.Flat(at - c).magnitude < max * 1.4f ? at : Floor(p, c.y);
    }

    // Its own spot around a place, so a camp never sits in one heap.
    Vector3 Mine(Vector3 c, float r)
    {
        var i = Camp.Index(this);
        var a = i * 137.5f + R.Id % 40;
        return c + Quaternion.Euler(0, a, 0) * Vector3.forward * (r + i % 3 * 0.5f);
    }

    // ---- standing orders ----

    IEnumerator Wait()
    {
        yield return Walk(Mine(Anchor, 0.2f), Pace.Walk, 1.2f);
        yield return Hold(Resting(), Random.Range(14f, 32f));
    }

    IEnumerator Guard()
    {
        yield return Walk(Mine(Anchor, 0), Pace.Walk, 1.2f);
        Face(Pos + Quaternion.Euler(0, Random.Range(0, 360f), 0) * Vector3.forward * 5);
        yield return Hold(Pick("IdleLook", "IdleLook", null, "IdleFidget", "LookAround"), Random.Range(10f, 24f));
    }

    IEnumerator Patrol()
    {
        // Round the camp, a corner at a time, always the same way round.
        _beat = (_beat + 1) % 6;
        var r = 22f * Mathf.Clamp(Config.Aggro, 0.5f, 1.5f);
        var goal = Anchor + Quaternion.Euler(0, _beat * 60 + R.Id % 60, 0) * Vector3.forward * r;
        yield return Walk(OnMap(goal) ?? Floor(goal, Anchor.y, 12), Pace.Walk, 1.6f);
        yield return Hold(Pick("IdleLook", "LookAround", null), Random.Range(3f, 8f), Pos + (Pos - Anchor));
    }

    int _beat;

    IEnumerator Sleep()
    {
        // In a bed of its own, if it has one.
        if (Bedroom() is { } home)
        {
            yield return Lie(home, _bed, () => Bedtime);
            yield break;
        }
        var bed = Mine(Fire(18) is { } f ? f : Anchor, Fire(18) != null ? 2.2f : 0.8f);
        yield return Walk(Floor(bed, Anchor.y, 3), Pace.Walk, 0.7f);
        Halt();
        Pose("Sleep");
        while (Bedtime) yield return null;
        yield return Rise();
        yield return Hold("CatchBreath", 4);
    }

    static string Pick(params string[] l) => l[Random.Range(0, l.Length)];

    // ---- hunger ----

    Camp.Shelf Larder() => Camp.StorageWith(Anchor, Around(30), Camp.Food);

    IEnumerator EatFrom(Camp.Shelf s)
    {
        var at = s.Pos;
        yield return Walk(at, Pace.Walk, 2f);
        if (!_there) { yield return Hold("CatchBreath", 6); yield break; }
        Face(at);
        yield return Hold("InvestigateBush", 1.5f);
        if (!Camp.TakeFrom(s, Camp.Food, out var food)) yield break;
        // Its own meal, from what you stocked: it fills it, but it isn't a gift from your hand.
        R.Hunger = 0;
        Heal(20);
        yield return Walk(Mine(at, 2.5f), Pace.Walk, 0.6f, 8);
        Eat(food);
        while (Time.time < _poseAt) yield return null;
        yield return Rise();
    }

    // ---- what it earns ----

    bool _promoted;

    // Deeds bring it closer to its next rank, and practice makes it better at a trade.
    public void Earn(float deeds, Trade trade = Trade.None, float practice = 1)
    {
        if (R.Stage != Stage.Thrall) return;
        R.Deeds += deeds * Config.Progress * (R.Cowed ? 0.8f : 1.2f) * (Is(Trait.Cheerful) ? 1.2f : 1) * (1 + 0.25f * Feelings.Spirit(Heart));
        if (Due) _promoted = true;
        if (trade != Trade.None) Practise(trade, practice);
    }

    // It has done enough for its next rank, and lives the way it takes.
    bool Due => R.Rank < Ceiling && Ranks.For(R.Deeds) > R.Rank;

    // A new rank is a small ceremony, once you are there to see it: it comes to you, kneels, and stands up wearing its token.
    bool Promote()
    {
        if (_scene) return false;
        var p = Leader;
        if (!p || Fx.Flat(p.position - Pos).magnitude > 14 || Mathf.Abs(p.position.y - Pos.y) > 4 || Camp.Night && Asleep) return false;
        _promoted = false;
        Join(Kneel(p), "kneel");
        return false;
    }

    IEnumerator Kneel(Transform p)
    {
        yield return Walk(p.position, Pace.Trot, 2.4f, 8);
        if (!p) yield break;
        Face(p.position);
        Voice("idle_praying", 5);
        foreach (var o in Camp.All) if (o != this && o.A && o.R.Rank >= Rank.Servant && Fx.Flat(o.Pos - Pos).magnitude < 14) o.Join(o.Cheer(Pos), "cheer");
        yield return Hold("Pray", 4.5f, p.position);
        R.Rank = (Rank)Mathf.Min((int)Ranks.For(R.Deeds), (int)R.Rank + 1);
        _promoted = Due;
        Token();
        Feels(Feeling.Proud, 600);
        Note("became " + Ranks.Names[(int)R.Rank]);
        Fx.Sound(Fx.RopeBind, Chest);
        yield return Hold(R.Rank >= Rank.Trusted ? "TauntFullbody" : "IdleFidget", 3, p ? p.position : null);
    }

    public IEnumerator Cheer(Vector3 at)
    {
        yield return Pause(Random.Range(1.5f, 3f));
        yield return Hold(Can("Clapping") ? "Clapping" : "Taunt", 4.5f, at);
    }

    // ---- down, but not dead ----

    // Damage about to land on a thrall (host). It never kills outright: at the end of its strength it goes down.
    public float Wound(float damage)
    {
        if (R.Down > 0) { R.Down = Mathf.Max(1, R.Down - damage * 0.5f); return 0; }
        // Every rank makes it harder to bring down, and so does having a home that is worth something.
        damage *= (Is(Trait.Tough) ? 0.7f : 1) * (0.9f - 0.1f * (int)R.Rank) * (Home_ is { } t ? (1 - 0.03f * t.Level) * (t.Knows(Lore.Hides) ? 0.8f : 1) : 1);
        var left = A.GetHealth() - 1;
        if (damage < left) return damage;
        _falls = true;
        return Mathf.Max(0, left);
    }

    bool _falls;
    float _fellAt;
    bool _unnoticed;

    // Enemies leave a body that has stopped moving, and turn on whoever still stands.
    void Noticed(bool on)
    {
        _unnoticed = !on;
        if (_changed?.Now is { } s && s) s.SetValid(on);
    }

    public void Fall()
    {
        _falls = false;
        _fellAt = Time.time;
        if (Brain) Disengage();
        Drop();
        _tries = 0;
        R.Down = Is(Trait.Tough) ? 240 : 180;
        A.InterruptCurrentAction(InterruptReason.Unknown);
        A.ClearActiveAction();
        Set("Sit", false);
        A.SetCurrentState(State.Dying, false);
        Set("Dying", true);
        if (!Can("Dying")) Pose("Sit");
        Voice("dying_on_ground", 6);
        Fx.Sound(Fx.BodyFall, Pos);
        Note("struck down");
        Camp.CallHelp(this);
    }

    float _downTick, _moanAt;

    void Fallen()
    {
        if (_falls || !A.IsDying() && Can("Dying")) { _falls = false; A.SetCurrentState(State.Dying, false); Set("Dying", true); }
        Speed(0);
        if (!_unnoticed && Time.time > _fellAt + 4) Noticed(false);
        var dt = _downTick > 0 ? Mathf.Min(0.5f, Time.time - _downTick) : 0;
        _downTick = Time.time;
        R.Down -= dt;
        if (A.GetHealth() < 2) Heal(1);
        if (Time.time > _moanAt) { _moanAt = Time.time + Random.Range(9f, 16f); Voice("dying_on_ground", 5); }
        if (R.Down > 0) return;
        if (Config.Mortal && Carried()) return;
        _downTick = 0;
        R.Down = 0;
        if (Config.Mortal) Camp.Die(this);
        else GetUp(0.2f);
    }

    // Helped up by a player or by another thrall (by = who), or on its own.
    public void GetUp(float health, string by = null)
    {
        Feels(by == null ? Feeling.Shaken : Feeling.Grateful, by == null ? 150 : 420);
        if (by != null) Note($"struck down, {by} helped");
        R.Down = 0;
        _downTick = 0;
        Heal(A.GetMaxHealth() * health - A.GetHealth());
        if (_pose == "Sit") Pose(null);
        StandUp();
        Voice("dying_to_recover");
        _truce = Time.time + 6;
        Net.Dirty(this);
    }

    // A friend is down nearby and this one isn't fighting: it drops what it is doing and helps it up.
    Captive _helper;
    int _tries;
    public bool NeedsHelp => A && R.Down > 0 && _tries < 4 && _helper is not { _doing2: "help up" };
    public bool CanHelp => A && !Brain && R.Stage == Stage.Thrall && R.Rank >= Rank.Servant && R.Down <= 0 && !Leaving && _doing2 != "help up";

    public void GoHelp(Captive c)
    {
        c._helper = this;
        c._tries++;
        Drop();
        Do(HelpUp(c), "help up");
        _scene = true;
    }

    IEnumerator HelpUp(Captive c)
    {
        yield return Walk(c.Pos, Pace.Run, 1.5f, 20);
        if ((_there || Fx.Flat(c.Pos - Pos).magnitude < 4) && c.A && c.R.Down > 0)
        {
            Halt();
            Face(c.Pos);
            Pose("InvestigateBush", 4);
            var end = Time.time + 4;
            while (Time.time < end && c.A && c.R.Down > 0) yield return null;
            if (c.A && c.R.Down > 0) { c.GetUp(0.3f, R.Name); Camp.Closer(this, c, 12); Earn(4); }
            yield return Rise();
        }
    }
}
