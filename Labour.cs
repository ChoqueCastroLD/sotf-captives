using System.Collections;
using HarmonyLib;
using Sons.Ai.Vail;
using Sons.Gameplay;
using Sons.Gameplay.Gardening;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Captives;

// The trades of a colony: fields, hunting grounds, pits, the workshop, the temple and whatever needs fuel. Like the rest
// of their work it is done with what is really there: your planters, the island's deer, what lies in the storehouse.
public static class Fields
{
    // A plot, and what it needed when somebody last looked.
    sealed class Bed
    {
        public GardenPlot P;
        public Vector3 At;
        public bool Open;
        public Need Need;
        public float Seen, Look, Off;
        // What grew there last, so that it is planted again.
        public int Seed;
    }

    static readonly Dictionary<IntPtr, Bed> All = new();
    static readonly List<IntPtr> Gone = new();

    [HarmonyPatch(typeof(GardenPlot), nameof(GardenPlot.Awake))]
    static class PlotSeen
    {
        static void Postfix(GardenPlot __instance) => All[__instance.Pointer] = new Bed { P = __instance };
    }

    public static void Clear()
    {
        foreach (var b in All.Values) (b.Seed, b.Off, b.Look, b.Seen) = (0, 0, 0, 0);
    }

    static Bed Of(GardenPlot p) => p && All.TryGetValue(p.Pointer, out var b) ? b : null;

    // Where it is, and whether it is there at all (now and then: they hardly ever move).
    static bool Stands(IntPtr key, Bed b)
    {
        if (Time.time < b.Seen) return b.Open;
        b.Seen = Time.time + 8 + Random.value * 4;
        if (!b.P) { Gone.Add(key); return b.Open = false; }
        b.At = b.P.transform.position;
        return b.Open = b.P.gameObject.activeInHierarchy;
    }

    static void Tidy()
    {
        foreach (var k in Gone) All.Remove(k);
        Gone.Clear();
    }

    static readonly int[] Sown = { 596, 597, 598, 599, 600, 601, 602, 603, 604, 605, 606, 724, 725 };

    public enum Need { None, Pick, Sow, Water, Feed }

    // What the nearest plot that needs anything needs. (Each is looked at again after a few seconds, and never more than
    // a dozen at once: gardens can be big.)
    public static GardenPlot Next(Captive c, Town t, out Need need)
    {
        Bed best = null;
        var least = float.MaxValue;
        var looks = 12;
        foreach (var (key, b) in All)
        {
            if (!Stands(key, b) || !t.Has(b.At, 5) || Time.time < b.Off || Jobs.Taken.Contains(key)) continue;
            if (Time.time > b.Look && looks-- > 0)
            {
                b.Look = Time.time + 3 + Random.value * 2;
                b.Need = b.P ? What(b, t) : Need.None;
            }
            if (b.Need == Need.None) continue;
            // (Ripe ones first, dry ones last.)
            var d = (b.At - c.Pos).sqrMagnitude + (int)b.Need * 400;
            if (d >= least) continue;
            least = d;
            best = b;
        }
        if (Gone.Count > 0) Tidy();
        need = best?.Need ?? Need.None;
        return best != null && best.P ? best.P : null;
    }

    static Need What(Bed b, Town t)
    {
        var p = b.P;
        if (p._plantData) b.Seed = p._plantData._seedItemId;
        if (p.IsEmpty()) return Seed(b, t) > 0 ? Need.Sow : Need.None;
        if (!p._isGrowing) return Fruit(p).Count > 0 ? Need.Pick : Need.None;
        if (Earth.Dry(b.At)) return Need.Water;
        return Earth.Poor(b.At) && Goods.Count(t, Design.Bone) > 0 ? Need.Feed : Need.None;
    }

    // The same again (a farmer keeps a seed of everything), or one from the storehouse.
    static int Seed(Bed b, Town t) => b.Seed > 0 ? b.Seed : Goods.Any(t, Sown);

    // Seeds from the woods, for a bed nobody has anything to put in.
    public static bool Found(Town t)
    {
        foreach (var (key, b) in All)
        {
            if (!Stands(key, b) || !t.Has(b.At, 5) || !b.P || !b.P.IsEmpty() || Seed(b, t) > 0) continue;
            b.Seed = Sown[Random.Range(0, Sown.Length)];
            b.Look = 0;
            return true;
        }
        return false;
    }

    public static bool Any(Town t)
    {
        var any = false;
        foreach (var (key, b) in All) if (Stands(key, b) && t.Has(b.At, 5)) { any = true; break; }
        if (Gone.Count > 0) Tidy();
        return any;
    }

    static List<PickUp> Fruit(GardenPlot p)
    {
        var l = new List<PickUp>();
        if (!p._grownPlant) return l;
        foreach (var x in p._grownPlant.GetComponentsInChildren<PickUp>(false)) if (x && x._itemId > 0 && !x._isCollected) l.Add(x);
        return l;
    }

    public static void Skip(GardenPlot p, float secs) { if (Of(p) is { } b) b.Off = Time.time + secs; }

    // Everything ripe on it, by item.
    public static Dictionary<int, int> Pick(GardenPlot p)
    {
        var got = new Dictionary<int, int>();
        if (!p || p._isGrowing || !p._plantData) return got;
        var fruit = Fruit(p);
        if (Of(p) is { } b) b.Look = 0;
        if (fruit.Count == 0) return got;
        if (p._plantData._harvestType.ToString() == "Produce")
        {
            // (A bush stays, and bears again.)
            foreach (var x in fruit)
            {
                got[x._itemId] = got.GetValueOrDefault(x._itemId) + 1;
                x._isCollected = true;
                p.OnProduceHarvested(x);
                (x._destroyTarget ? x._destroyTarget : x.gameObject).SetActive(false);
            }
            Skip(p, 240);
            return got;
        }
        var n = p._plantData._resultingItemCountOnHarvest;
        got[fruit[0]._itemId] = Mathf.Max(1, Random.Range(n.x, n.y + 1));
        p.ClearPlot();
        return got;
    }

    // Something was done there: it is looked at anew.
    public static void Done(GardenPlot p) { if (Of(p) is { } b) b.Look = 0; }

    public static bool Sow(GardenPlot p, Town t)
    {
        if (Of(p) is not { } b) return false;
        b.Look = 0;
        if (!p.IsEmpty() || Seed(b, t) is not (var s and > 0)) return false;
        if (b.Seed == 0 && !Goods.Take(t, s)) return false;
        p.PlantSeedId(s);
        b.Seed = s;
        return true;
    }
}

public partial class Captive
{
    // What its hands are full of, on the way to the storehouse.
    Dictionary<int, int> _load => R.Load ??= new();

    void Hold_(int item, int n = 1)
    {
        if (n <= 0) return;
        _load[item] = _load.GetValueOrDefault(item) + n;
        if (CarryId == 0) Carry(item);
    }

    // Puts it where it belongs: in the storehouse, in any other place for it, in the trough, or on the ground at home.
    IEnumerator Bring(Town t)
    {
        if (_load.Count == 0) { Carry(0); yield break; }
        var first = _load.Keys.First();
        if (CarryId == 0) Carry(first);
        var shelf = Camp.StorageFor(t.Pos, t.Range + 5, first);
        var trough = shelf == null && Camp.Fodder.Contains(first) ? t.Built.Find(b => b.Root && b.Kind == Site.Trough && b.Food.Count < Buildings.Portions) : null;
        yield return Walk(shelf?.Pos ?? (trough != null ? Fx.Ground(trough.Round(Camp.Index(this))) : Own), Pace.Walk, shelf != null ? 1.6f : 0.9f, 120);
        if (shelf != null) Face(shelf.Barn?.Pos ?? shelf.Pos);
        Unload(t);
        yield return SetDown();
        R.Loads++;
    }

    void Unload(Town t)
    {
        foreach (var (item, n) in _load)
        {
            var left = Camp.Store(t.Pos, t.Range + 5, item, n);
            if (left > 0 && Camp.Fodder.Contains(item)) foreach (var b in t.Built) while (left > 0 && b.Root && b.Kind == Site.Trough && b.Food.Count < Buildings.Portions) { Buildings.Put(b, item); left--; }
            if (item == Stick) { R.Sticks += left; continue; }
            if (item == Rock) { R.Rocks += left; continue; }
            if (A) for (var i = 0; i < Mathf.Min(left, 8); i++) Jobs.Drop(item, Pos + Vector3.up * 0.7f + Random.insideUnitSphere * 0.35f, Anchor);
        }
        _load.Clear();
    }

    // It has no home to bring it to any more: there it lies.
    public void Shed()
    {
        if (R.Load is not { Count: > 0 } all) return;
        if (A) foreach (var (item, n) in all) for (var i = 0; i < Mathf.Min(n, 6); i++) Jobs.Drop(item, Pos + Vector3.up * 0.7f + Random.insideUnitSphere * 0.3f, Pos + Vector3.forward);
        all.Clear();
    }

    // ---- the farmer ----

    IEnumerator Farm(Town t)
    {
        if (Fields.Next(this, t, out var need) is not { } plot)
        {
            // Nothing ripe, nothing bare: a look at how it all grows, or seeds and roots from the woods.
            Idle = !Fields.Any(t);
            if (Idle && Random.value < 0.5f) { yield return Nothing(); yield break; }
            yield return Walk(Ring(t.Pos, 5, t.Range), Pace.Walk, 1, 45);
            yield return Hold("InvestigateBush", 6 * Pace1(Trade.Farmer));
            if (Fields.Found(t)) { Earn(0.4f, Trade.Farmer, 0.6f); yield break; }
            if (Random.value < 0.3f + 0.1f * Grade(Trade.Farmer)) { Hold_(Wild[Random.Range(0, Wild.Length)]); yield return Bring(t); Earn(0.4f, Trade.Farmer, 0.6f); }
            yield break;
        }
        Idle = false;
        // Water has to come from somewhere.
        if (need == Fields.Need.Water)
        {
            var from = Wells.Near(t.Pos, t.Range + 10);
            var side = from is { } w ? Wells.Side(this, w, out _) : null;
            if (from == null) { yield return FindShore(); if (_shore is { } s && Fx.Flat(s - t.Pos).magnitude < t.Range + 25) from = s; }
            if (from is not { } water) { Fields.Skip(plot, 600); yield break; }
            if (side is { } way) yield return ToWell(water, way, 1.35f);
            else
            {
                Hops(false);
                yield return Walk(water + Fx.Flat(Pos - water).normalized * 2, Pace.Walk, 0.6f, 80);
            }
            yield return Hold("InvestigateBush", 2.5f, water);
            Fx.Sound(Fx.Splash, water);
            Hops(true);
            Carry(517);
            if (side is { } back) yield return FromWell(water, back);
        }
        Claim(plot.Pointer);
        for (var n = 0; n < 3 + Grade(Trade.Farmer) && plot; n++)
        {
            var at = plot.transform.position;
            yield return Walk(at, Pace.Walk, 1.3f, 45);
            if (!_there && Fx.Flat(at - Pos).magnitude > 2.4f) { Fields.Skip(plot, 300); break; }
            yield return Station(Pos, at);
            var full = CarryId;
            yield return Hold("InvestigateBush", (need == Fields.Need.Water ? 1.4f : 2.6f) * Pace1(Trade.Farmer), at);
            if (!plot) break;
            var did = true;
            switch (need)
            {
                case Fields.Need.Pick:
                    var got = Fields.Pick(plot);
                    foreach (var (item, k) in got) { Hold_(item, k + (Grade(Trade.Farmer) >= 3 && Random.value < 0.5f ? 1 : 0)); R.Crops += k; }
                    did = got.Count > 0;
                    if (did) Fx.Sound(Fx.Cloth, at);
                    break;
                case Fields.Need.Sow: did = Fields.Sow(plot, t); if (did) Fx.Sound(Fx.Drop, at); break;
                case Fields.Need.Water: Earth.Water(at); Fx.Sound(Fx.Splash, at); Fx.Splashes(at + Vector3.up * 0.2f); break;
                case Fields.Need.Feed: did = Goods.Take(t, Bone_); if (did) { Earth.Feed(at); Fx.Sound(Fx.Drop, at); } break;
            }
            Fields.Done(plot);
            if (!did) { Fields.Skip(plot, 120); break; }
            Earn(0.8f, Trade.Farmer, 1.2f);
            Unclaim();
            // The next one like it.
            var last = need;
            var next = Fields.Next(this, t, out need);
            if (!next || need != last) break;
            plot = next;
            Claim(plot.Pointer);
            if (full != 0 && CarryId == 0) Carry(full);
        }
        Unclaim();
        if (_load.Count > 0) yield return Bring(t);
        else Carry(0);
    }

    const int Bone_ = Design.Bone;

    // ---- the hunter ----

    // Meat, hides and feathers, by what it was.
    static readonly Dictionary<VailActorTypeId, (int Item, int N)[]> Game = new()
    {
        [VailActorTypeId.Deer] = new[] { (433, 3), (472, 1), (405, 1) }, [VailActorTypeId.Rabbit] = new[] { (433, 1) }, [VailActorTypeId.Squirrel] = new[] { (433, 1) }, [VailActorTypeId.Raccoon] = new[] { (433, 2) },
        [VailActorTypeId.LandTurtle] = new[] { (433, 1), (506, 1) }, [VailActorTypeId.Turtle] = new[] { (433, 2), (506, 1) }, [VailActorTypeId.Duck] = new[] { (433, 1), (479, 3) }, [VailActorTypeId.Moose] = new[] { (433, 5), (472, 2), (405, 2) },
    };

    static VailActor Prey(Captive c, Town t, float r)
    {
        VailActor best = null;
        var d = float.MaxValue;
        foreach (var a in VailActorManager.GetActiveActors())
        {
            if (!a || a.ClassId != VailActorClassId.Animal || !Game.ContainsKey(a.TypeId) || a.IsDead() || a.IsDying() || Jobs.Taken.Contains(a.Pointer)) continue;
            var p = a.transform.position;
            if (Fx.Flat(p - t.Pos).magnitude > r) continue;
            var x = (p - c.Pos).sqrMagnitude * (a.TypeId == VailActorTypeId.Deer ? 0.3f : 1);
            if (x >= d || !c.Reaches(p, 4)) continue;
            d = x;
            best = a;
        }
        return best;
    }

    // What it brought down and hasn't fetched yet: whatever comes between, it goes back for it.
    VailActor _kill;

    IEnumerator Hunt(Town t)
    {
        Idle = false;
        if (_kill && _kill.gameObject.activeInHierarchy && _kill.IsDead() && !_kill.IsSkinned() && Fx.Flat(_kill.transform.position - t.Pos).magnitude < t.Range + 90)
        {
            yield return Dress(t, _kill);
            yield break;
        }
        _kill = null;
        if (Prey(this, t, t.Range + 60) is { } a)
        {
            Claim(a.Pointer);
            var fast = false;
            // Low and slow while it doesn't know, then as fast as it can.
            for (var end = Time.time + 60; Time.time < end && a && !a.IsDead();)
            {
                var to = a.transform.position;
                var off = Fx.Flat(to - Pos).magnitude;
                if (off < 15 + 3 * Grade(Trade.Hunter) && !Physics.Linecast(Chest, to + Vector3.up * 0.5f, 1 << 26 | 1 << 21, QueryTriggerInteraction.Ignore)) break;
                if (off > 90) { a = null; break; }
                fast |= off > 30;
                if (Move(to, fast && off > 22 ? Pace.Trot : Pace.Walk, 4)) break;
                yield return null;
            }
            Halt();
            if (a && !a.IsDead() && Fx.Flat(a.transform.position - Pos).magnitude < 30)
            {
                Face(a.transform.position);
                SetInt("AttackType", 1);
                Set("Attack", true);
                yield return Pause(0.45f);
                Set("Attack", false);
                // One throw: it hits more often the better it knows its trade.
                var hits = Random.value < 0.55f + 0.15f * Grade(Trade.Hunter);
                var mark = a ? a.transform.position + Vector3.up * 0.4f + (hits ? Vector3.zero : Random.insideUnitSphere * 1.5f) : Pos;
                Net.SendThrow(Chest + Vector3.up * 0.3f, mark);
                yield return Pause(Mathf.Clamp((mark - Chest).magnitude / 24, 0.15f, 0.9f));
                if (hits && a && !a.IsDead()) { a.DamageActor(500, false); _kill = a; Fx.Sound(Fx.Hit, mark); }
            }
            // (It takes the animal a moment to fall.)
            for (var end = Time.time + 4; _kill && !_kill.IsDead() && Time.time < end;) yield return null;
            if (_kill && _kill.IsDead()) yield return Dress(t, _kill);
            else yield return Hold(Pick("CatchBreath", "LookAround"), 3);
            Unclaim();
            yield break;
        }
        // Nothing in sight: it follows tracks along the edge of the woods, and comes back with something small.
        for (var i = 0; i < 3; i++)
        {
            yield return Walk(Ring(t.Pos, t.Range * 0.8f, t.Range + 22), Pace.Walk, 1.4f, 60);
            yield return Hold(i == 2 ? "InvestigateBush" : Pick("LookAround", "Crouch", "IdleLook"), Random.Range(3f, 7f));
            if (Prey(this, t, t.Range + 60)) yield break;
        }
        if (Random.value > 0.35f + 0.15f * Grade(Trade.Hunter)) { Practise(Trade.Hunter, 0.5f); yield break; }
        Hold_(433);
        if (Random.value < 0.35f) Hold_(479, 2);
        if (Random.value < 0.15f) Hold_(Hide_);
        R.Prey++;
        Earn(1.5f, Trade.Hunter, 2);
        yield return Bring(t);
    }

    // Walks to what it killed, takes it apart and brings it home.
    IEnumerator Dress(Town t, VailActor a)
    {
        Claim(a.Pointer);
        yield return Pause(0.6f);
        yield return Walk(a ? a.transform.position : Pos, Pace.Trot, 1.3f, 40);
        if (!_there && a && Fx.Flat(a.transform.position - Pos).magnitude > 3) { _kill = null; Unclaim(); yield break; }
        if (a && a.gameObject.activeInHierarchy)
        {
            yield return Hold("InvestigateBush", 5 * Pace1(Trade.Hunter), a.transform.position);
            if (a && a.gameObject.activeInHierarchy && !a.IsSkinned())
            {
                Fx.Sound(Fx.Slap, a.transform.position);
                foreach (var (item, n) in Game[a.TypeId]) Hold_(item, item == 433 && t.Knows(Lore.Game) ? n + Mathf.Max(1, n / 2) : n);
                a.SetSkinned(true, true);
                yield return Pause(0.4f);
                if (a) a.Deactivate(true);
                R.Prey++;
                Earn(3, Trade.Hunter, 4);
            }
        }
        _kill = null;
        Unclaim();
        if (_load.Count > 0) yield return Bring(t);
    }

    const int Hide_ = Design.Hide;

    // ---- the digger ----

    IEnumerator Dig(Town t)
    {
        Idle = false;
        yield return Walk(Ring(t.Pos, t.Range * 0.55f, t.Range + 8), Pace.Walk, 1.2f, 60);
        for (var i = 0; i < 3; i++)
        {
            var at = Pos + A.transform.forward * 0.8f;
            Face(at);
            var secs = 2.2f * Pace1(Trade.Digger);
            Pose("InvestigateBush", secs);
            yield return Pause(secs);
            Fx.Sound(Fx.Chop, at);
            Fx.Chips(Fx.Ground(at) + Vector3.up * 0.1f, Chest);
        }
        yield return Rise();
        var g = Grade(Trade.Digger);
        var roll = Random.value;
        // Mostly stones, often bones, and now and then what others go down to the caves for.
        if (t.Level >= 3 && roll < 0.03f + 0.03f * g) Hold_(664, 1);
        else if (roll < 0.3f) Hold_(Design.Bone, Random.Range(1, 3 + g / 2));
        else if (roll < 0.36f) Hold_(Design.Skull);
        else if (roll < 0.55f) Hold_(640);
        else Hold_(Rock, Random.Range(1, 3 + g));
        yield return Bring(t);
        Earn(0.8f, Trade.Digger, 1.4f);
    }

    // ---- the crafter ----

    // Everyone at the bench has a place of their own: two at the table, one at the block.
    static readonly Vector3[] Bench = { new(-0.45f, 0.95f, -0.47f), new(1.05f, 0.55f, 0.2f), new(-0.95f, 0.95f, -0.47f) };
    int _seat = -1;

    int Seat()
    {
        for (var n = 0; n < Bench.Length; n++)
        {
            var free = true;
            foreach (var c in Camp.All) if (c != this && c._seat == n && c._plan?.Name is "craft" or "mend" && c.R.Town == R.Town) { free = false; break; }
            if (free) return _seat = n;
        }
        return _seat = 0;
    }

    IEnumerator Craft(Town t)
    {
        var shop = t.First(Site.Workshop);
        var barn = t.Barn;
        if (shop == null || barn == null || Goods.Wanted(t) is not { } g)
        {
            // Everything that was asked for is there: it tidies its bench.
            Idle = shop == null || barn == null || t.Keep.Count == 0 || Goods.Made.Any(x => t.Keep.GetValueOrDefault(x.Item) > Goods.Count(t, x.Item));
            if (shop == null) { yield return Nothing(); yield break; }
            yield return At(shop, Seat(), shop.At(Bench[_seat]));
            yield return Hold(Pick("IdleLook", "LookAround", "InvestigateBush", "CatchBreath"), Random.Range(9f, 18f), shop.At(Bench[_seat]));
            yield break;
        }
        Idle = false;
        yield return Walk(Fx.Ground(barn.Door), Pace.Walk, 1.2f, 60);
        if (!barn.Root || !_there) yield break;
        yield return Hold("InvestigateBush", 1.4f, barn.Pos);
        if (!Goods.Use(t, g)) yield break;
        var stuff = g.From[0].Item;
        // (From here on it is in its hands: if something comes between, what it was making goes back as it was.)
        foreach (var (item, n) in g.From) if (item > 0) _load[item] = n;
        Carry(stuff > 0 ? stuff : 455);
        yield return At(shop, Seat(), shop.At(Bench[_seat]));
        if (!shop.Root || !_there && Fx.Flat(shop.Pos - Pos).magnitude > 3) { yield return Bring(t); yield break; }
        Carry(0);
        var bench = shop.At(Bench[_seat]);
        for (var i = 0; i < Mathf.Max(2, g.Bench) && shop.Root; i++)
        {
            Face(bench);
            var secs = 1.5f * Pace1(Trade.Crafter);
            Pose("InvestigateBush", secs);
            yield return Pause(secs);
            Fx.Sound(g.Item is 403 or 414 or 455 ? Fx.Cloth : Fx.Hammer, bench);
        }
        yield return Rise();
        _load.Clear();
        // A master wastes nothing.
        var made = g.Makes + (Grade(Trade.Crafter) >= 3 && Random.value < 0.34f ? 1 : 0);
        Hold_(g.Item, made);
        R.Goods += made;
        Earn(1.5f, Trade.Crafter, 2.2f);
        yield return Bring(t);
    }

    // Whoever fights for the colony helps itself to what the workshop made, as far as it is trusted with it.
    static readonly int[] Blades = { 367, 356, 379, 431, 359, 474, 380, 477 };
    float _armAt;

    int Better(Town t)
    {
        if (R.Stage != Stage.Thrall || !Soldier || t.Barn == null) return 0;
        if (R.Weapon == 0) foreach (var w in Blades) if (Weapons.ContainsKey(w) && Goods.Count(t, w) > 0 && R.Rank >= Ranks.For(w, false)) return w;
        if (CanArmor) for (var i = Camp.Armours.Length - 1; i >= 0; i--) if (Goods.Count(t, Camp.Armours[i]) > 0 && Improves(Camp.Armours[i])) return Camp.Armours[i];
        return 0;
    }

    bool Soldier => R.Job is Order.Guard or Order.Patrol or Order.Train or Order.Hunt || Trades.Best(R) is Trade.Guard or Trade.Warrior;

    IEnumerator Outfit(Town t, int item)
    {
        if (t.Barn is not { } barn) yield break;
        yield return Walk(Fx.Ground(barn.Door), Pace.Walk, 1.2f, 60);
        if (!_there || !barn.Root) yield break;
        yield return Hold("InvestigateBush", 1.6f, barn.Pos);
        if (Better(t) != item || !Goods.Take(t, item)) yield break;
        if (Weapons.ContainsKey(item)) { R.Weapon = item; R.WeaponPlated = false; Arm(); }
        else AddArmor(item);
        Fx.Sound(Fx.RopeBind, Chest);
        Net.Dirty(this);
        yield return Hold("IdleFidget", 2);
    }

    // ---- the priest ----

    IEnumerator Preach(Town t)
    {
        Idle = false;
        // The dead come first.
        if (Graves.For(t, 0) is { Count: > 0 } dead && Graves.Free(t) is { } grave)
        {
            var d = dead[0];
            if (t.Has(d.Pos, 30)) { yield return Walk(Fx.Land(d.Pos), Pace.Walk, 1.6f, 60); yield return Hold("MournBody", 5, d.Pos); }
            Carry(Design.Skull);
            yield return At(grave, 0, null, 90);
            Carry(0);
            if (!grave.Root || !_there) yield break;
            yield return Hold("Pray", 4, grave.Pos);
            Graves.Bury(t, d.Id, grave.Pos);
            Earn(4, Trade.Priest, 5);
            yield return Hold("Pray", 7, grave.Pos);
            yield break;
        }
        // Then those at the stakes and by the altar: kind words wear them down as well as hunger does.
        Captive stray = null;
        foreach (var c in Camp.All) if (c.R.Town == t.Id && c.Detained && c.A && (stray == null || c.R.Will < stray.R.Will)) stray = c;
        if (stray != null && Random.value < 0.6f)
        {
            yield return Walk(stray.Pos, Pace.Walk, 1.8f, 60);
            if (!stray.A || !stray.Detained || (stray.Pos - Pos).sqrMagnitude > 12) yield break;
            Voice("idle_praying", 5);
            yield return Hold("Pray", 8, stray.Pos);
            if (stray.A && stray.Detained) stray.Lower(3 + 2 * Grade(Trade.Priest), 1);
            Earn(1.5f, Trade.Priest, 2);
            yield break;
        }
        // Someone who took it hard.
        Captive sad = null;
        foreach (var c in Camp.All) if (c != this && c.A && c.R.Town == t.Id && c.R.Stage == Stage.Thrall && c.Heart is Feeling.Grieving or Feeling.Shaken or Feeling.Miserable && c.R.Down <= 0 && !c.Asleep && (c.Pos - t.Pos).sqrMagnitude < t.Range * t.Range) { sad = c; break; }
        if (sad != null && Random.value < 0.5f)
        {
            yield return Walk(sad.Pos, Pace.Walk, 1.6f, 45);
            if (!sad.A || (sad.Pos - Pos).sqrMagnitude > 10) yield break;
            sad.Listen(0, false);
            yield return Hold("Pray", 5, sad.Pos);
            sad._grief = 0;
            sad.Feels(Feeling.Grateful, 300);
            Camp.Closer(this, sad, 6);
            Earn(1.5f, Trade.Priest, 2);
            yield break;
        }
        if (Shrine(t) is not { } shrine) { yield return Nothing(); yield break; }
        yield return At(shrine, 3);
        if (!shrine.Root) yield break;
        if (Random.value < 0.4f) Voice("idle_praying", 5);
        yield return Hold("Pray", Random.Range(12f, 20f), shrine.Pos);
        Towns.Pleased(t, (0.8f + 0.5f * Grade(Trade.Priest)) * (t.Knows(Lore.Sermons) ? 1.5f : 1));
        Earn(1, Trade.Priest, 1.5f);
    }

    // ---- the tinker ----

    IEnumerator Tinker(Town t)
    {
        const int spirits = 414;
        // Whatever has a motor and stands about dry.
        if (Motors.Dry(t.Pos, t.Range + 25) is { } car && Goods.Count(t, spirits) > 0 && t.Barn is { } barn)
        {
            Idle = false;
            yield return Walk(Fx.Ground(barn.Door), Pace.Walk, 1.2f, 60);
            if (!_there || !Goods.Take(t, spirits)) yield break;
            Hold_(spirits);
            for (var i = 0; i < 2; i++) yield return Walk(car.Pos + Fx.Flat(Pos - car.Pos).normalized * 1.8f, Pace.Walk, 1.2f, 60);
            if (Fx.Flat(car.Pos - Pos).magnitude > 6) { yield return Bring(t); yield break; }
            yield return Hold("InvestigateBush", 6 * Pace1(Trade.Tinker), car.Pos);
            _load.Clear();
            Carry(0);
            Motors.Fill(car.Of);
            Fx.Sound(Fx.Splash, car.Pos + Vector3.up);
            R.Goods++;
            Earn(2, Trade.Tinker, 4);
            yield return Hold(Pick("IdleLook", "TauntFullbody"), 3, car.Pos);
            yield break;
        }
        // Then the colony's own walls and roofs.
        Building worst = null;
        foreach (var b in t.Built) if (b.Hurt && (worst == null || (b.Pos - Pos).sqrMagnitude < (worst.Pos - Pos).sqrMagnitude)) worst = b;
        if (worst != null)
        {
            Idle = false;
            var door = Fx.Ground(worst.Door);
            yield return Walk(door, Pace.Walk, 0.7f, 60);
            if (worst.Root) yield return Station(door, worst.Pos);
            for (var i = 0; i < 4 && worst.Root; i++)
            {
                Face(worst.Pos);
                var secs = 1.2f * Pace1(Trade.Tinker);
                Pose("InvestigateBush", secs);
                yield return Pause(secs);
                Fx.Sound(Fx.Hammer, worst.Door + Vector3.up);
                worst.Repair(0.1f + 0.05f * Grade(Trade.Tinker));
            }
            Earn(1.5f, Trade.Tinker, 2.5f);
            yield return Rise();
            yield break;
        }
        yield return Craft(t);
    }
}
