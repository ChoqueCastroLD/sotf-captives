using System.Collections;
using Il2CppInterop.Runtime;
using Sons.Ai.Vail;
using Sons.Ai.Vail.Inventory;
using Sons.Ai.Vail.StimuliTypes;
using Sons.Crafting.Structures;
using Sons.Gameplay.TreeCutting;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Captives;

// The work a thrall can do: it uses the world's own things (sticks on the ground, trees, logs, your blueprints and
// storages), so what it brings is what was really there.
public partial class Captive
{
    // What it is on its way to, so two thralls never go for the same thing.
    IntPtr _claim;

    void Claim(IntPtr p)
    {
        Unclaim();
        _claim = p;
        Jobs.Taken.Add(p);
    }

    void Unclaim()
    {
        if (_claim != IntPtr.Zero) Jobs.Taken.Remove(_claim);
        _claim = IntPtr.Zero;
    }

    // Cowed thralls and handy ones work faster, and so does one that knows the trade or is in good spirits.
    float Pace1(Trade t) => (Home_ is { } home && home.Knows(Lore.Tools) ? 0.8f : 1) * (Is(Trait.Handy) ? 0.65f : 1) * (R.Cowed ? 0.85f : 1) * (R.Rank >= Rank.Trusted ? 0.85f : 1) * (1 - 0.12f * Grade(t)) * (1 - 0.12f * Feelings.Spirit(Heart));

    // It looked, and there is nothing to do where it stands (the prompt says so).
    public bool Idle;

    IEnumerator Nothing()
    {
        Idle = true;
        yield return Hold("LookAround", 3);
        if (!Sent) yield return Home_ != null ? Live() : Wait();
    }

    // Where it puts what it brings: its own spot, or a few steps from the altar.
    Vector3 Own => Mine(Anchor, Home_ != null ? 4 : 0.6f);

    IEnumerator Gather()
    {
        var open = Camp.StorageFor(Anchor, Around(30), Stick);
        if (Stash >= StashCap && open == null) { yield return Nothing(); yield break; }
        Idle = false;
        // What piled up while there was nowhere to put it goes in first.
        if (R.Sticks > 5 && open != null)
        {
            yield return Walk(Own, Pace.Walk, 1.6f, 60);
            yield return Hold("InvestigateBush", 1.4f, Own);
            _sticks = Mathf.Min(R.Sticks, 12);
            _rocks = Mathf.Min(R.Rocks, 6);
            R.Sticks -= _sticks;
            R.Rocks -= _rocks;
            Carry(Stick);
            yield return Walk(open.Pos, Pace.Walk, 1.6f, 60);
            R.Sticks += Camp.Store(Anchor, Around(30), Stick, _sticks);
            R.Rocks += Camp.Store(Anchor, Around(30), Rock, _rocks);
            _sticks = _rocks = 0;
            yield return SetDown();
            yield break;
        }
        for (var n = 0; n < 3 + Grade(Trade.Gatherer); n++)
        {
            // What lies around first; then whatever the bushes hide.
            var p = Jobs.Pickup(this, Around(30), out var rock);
            if (p)
            {
                Claim(p.Pointer);
                yield return Walk(p.transform.position, Pace.Walk, 1.2f, 40);
                if (!_there || !Jobs.Free(p)) { Jobs.Skip(p.Pointer, 120); Unclaim(); continue; }
                yield return Hold("InvestigateBush", 1.4f, p.transform.position);
                Unclaim();
                if (!Jobs.Take(p)) continue;
                if (rock) _rocks++; else _sticks++;
                Carry(rock ? Rock : Stick);
            }
            else
            {
                yield return Walk(Ring(Anchor, 8, Around(25)), Pace.Walk, 1.2f, 40);
                yield return Hold("InvestigateBush", 5 * Pace1(Trade.Gatherer));
                _sticks += Random.Range(1, 3);
                if (Random.value < 0.3f) _rocks++;
                Carry(Stick);
                if (n > 0) break;
            }
        }
        if (_sticks + _rocks == 0) { yield return Wait(); yield break; }
        yield return Walk((Camp.StorageFor(Anchor, Around(30), _sticks > 0 ? Stick : Rock) is { } box ? box.Pos : Own), Pace.Walk, 2, 90);
        R.Sticks += Camp.Store(Anchor, Around(30), Stick, _sticks);
        R.Rocks += Camp.Store(Anchor, Around(30), Rock, _rocks);
        _sticks = _rocks = 0;
        yield return SetDown();
        R.Loads++;
        Earn(0.6f, Trade.Gatherer);
    }

    IEnumerator SetDown()
    {
        Carry(0);
        Fx.Sound(Fx.Drop, Pos);
        yield return Pause(0.6f);
    }

    // ---- trees ----

    IEnumerator Chop()
    {
        if (!HasAxe) { yield return Nothing(); yield break; }
        // What it felled before comes home first.
        if (Jobs.Log(this, Around(40), out _) >= 6) { yield return Haul(); yield break; }
        // (A colony keeps the trees that stand between its huts.)
        var t = Jobs.Tree(this, Home_ is { } home ? home.Range * 0.6f : 14, Around(45) + (Home_ != null ? 15 : 0));
        if (!t) { yield return Nothing(); yield break; }
        yield return CutDown(t);
    }

    IEnumerator CutDown(TreeSwapper t)
    {
        Idle = false;
        Claim(t.Pointer);
        var trunk = t.transform.position;
        yield return Walk(trunk + Fx.Flat(Pos - trunk).normalized * 0.9f, Pace.Walk, 1.1f, 45);
        if (!_there || !t) { if (t) Jobs.Skip(t.Pointer, 300); Unclaim(); yield return Pause(1); yield break; }
        var pace = Pace1(Trade.Woodcutter);
        var blows = Mathf.RoundToInt((R.Weapon == 431 ? 7 : 9) * pace);
        for (var i = 0; i < blows && t; i++)
        {
            Face(trunk);
            SetInt("AttackType", 1 + i % 3);
            Set("Attack", true);
            yield return Pause(0.5f);
            Set("Attack", false);
            if (!t) break;
            var at = Vector3.Lerp(trunk + Vector3.up * 1.1f, Chest, 0.35f);
            Fx.Sound(Fx.Chop, at);
            Fx.Chips(at, Chest);
            yield return Pause(0.9f * pace);
        }
        if (t)
        {
            // Away from the camp, and never towards itself.
            var away = Fx.Flat(trunk - (Sent && Leader is { } l && l ? l.position : Anchor)).normalized;
            if (Vector3.Dot(away, Fx.Flat(Pos - trunk).normalized) > 0.5f) away = Quaternion.Euler(0, 100, 0) * away;
            t.InstantCutForceFall(away);
            R.Trees++;
            Earn(2, Trade.Woodcutter, 4);
            Unclaim();
            yield return Walk(Pos - away * 5, Pace.Trot, 1, 4);
            yield return Hold("CatchBreath", 6, trunk);
        }
        Unclaim();
    }

    IEnumerator Haul()
    {
        if (Jobs.Log(this, Around(60), out var log) == 0) { yield return Nothing(); yield break; }
        Idle = false;
        var to = Camp.StorageFor(Anchor, Around(35), Log);
        if (to == null && Fx.Flat(log.transform.position - Pile).magnitude < 5) { Jobs.Skip(log.Pointer, 600); yield break; }
        Claim(log.Pointer);
        yield return Walk(log.transform.position, Pace.Walk, 1.4f, 60);
        if (!_there || !Jobs.Free(log)) { if (log) Jobs.Skip(log.Pointer, 180); Unclaim(); yield return Pause(1); yield break; }
        yield return Hold("InvestigateBush", 1.6f, log.transform.position);
        Unclaim();
        if (!Jobs.Take(log)) yield break;
        Carry(Log);
        Fx.Sound(Fx.LogUp, Chest);
        if (to is { Up: false }) to = null;
        yield return Walk(to?.Pos ?? Pile, Pace.Walk, to != null ? 2.2f : 1.5f, 90);
        if (CarryId != Log) yield break;
        Carry(0);
        if (to?.Put(Log) != true) Jobs.Drop(Log, (_there ? Pile : Pos) + Vector3.up * 0.8f, Home_?.Barn?.Pos ?? Anchor);
        Fx.Sound(Fx.LogDown, Pos);
        R.Logs++;
        Earn(0.8f, Trade.Woodcutter);
        yield return Pause(0.6f);
    }

    // Logs without a holder pile up beside the storehouse, or a few steps from its spot.
    Vector3 Pile => Home_?.Barn is { } barn ? Fx.Ground(barn.At(new Vector3(3.2f, 0, -0.2f)), barn.Pos.y + 3) : Fx.Ground(Anchor + Quaternion.Euler(0, R.Id % 360, 0) * Vector3.forward * 4, Anchor.y + 3);

    // ---- fishing ----

    IEnumerator Fish()
    {
        if (R.Fish >= 6) { yield return Nothing(); yield break; }
        yield return FindShore();
        if (_shore is not { } shore) { _dryUntil = Time.time + 300; yield return Nothing(); yield break; }
        Idle = false;
        yield return Walk(shore, Pace.Walk, 0.8f, 90);
        if (!_there) { _shoreAt = 0; yield return Wait(); yield break; }
        var sea = shore + _water * 1.4f;
        for (var casts = 0; casts < 6; casts++)
        {
            // Still as a heron, then one stab.
            yield return Hold("Crouch", Random.Range(9f, 20f) * Pace1(Trade.Fisher), sea);
            SetInt("AttackType", 2);
            Set("Attack", true);
            yield return Pause(0.5f);
            Set("Attack", false);
            Fx.Sound(Fx.Splash, sea);
            Fx.Splashes(Jobs.Surface(sea));
            yield return Pause(1);
            if (Random.value > 0.45f + 0.1f * Grade(Trade.Fisher)) continue;
            Carry(436);
            yield return Pause(1.5f);
            break;
        }
        if (CarryId == 0) yield break;
        // Straight to where the others eat.
        if (Home_ is { } home && home.Built.Find(b => b.Root && b.Kind == Site.Trough && b.Food.Count < Buildings.Portions) is { } trough)
        {
            yield return Walk(Fx.Ground(trough.Round(Camp.Index(this))), Pace.Walk, 0.7f, 120);
            if (CarryId == 0) yield break;
            if (trough.Root) Buildings.Put(trough, 436);
            else R.Fish++;
        }
        else
        {
            yield return Walk(Own, Pace.Walk, 1.6f, 90);
            R.Fish += Camp.Store(Anchor, Around(30), 436, 1);
        }
        yield return SetDown();
        R.Catch++;
        Earn(2, Trade.Fisher, 3);
        // Not everything that bites is dinner.
        if (Home_ is { } h && Waters.Hook(Grade(Trade.Fisher)) is var odd and > 0) { Hold_(odd); if (odd >= 7401) { Note("caught " + Towns.Named(odd, 1)); Feels(Feeling.Proud, 600); Cheers(); } yield return Bring(h); }
    }

    // Whoever is near and has nothing better to do claps.
    void Cheers()
    {
        var n = 0;
        foreach (var c in Camp.All) if (c != this && c.A && c.R.Town == R.Town && (c.Pos - Pos).sqrMagnitude < 18 * 18 && n++ < 3) c.Join(c.Cheer(Pos), "cheer");
    }

    // ---- building ----

    // What a log is split into, and how many of each it makes.
    static readonly Dictionary<int, int> Split = new() { [395] = 2, [408] = 2, [406] = 4, [577] = 4, [576] = 8 };
    // What the blueprint it stands at still needs and nobody can bring.
    public int Short;
    // (Instead of an item: it can't get to the blueprint.)
    public const int Away = 1;
    float _stuckUntil;

    // Finishes the blueprints you placed around its spot, a few pieces at a time, from your storages or the ground. The
    // nearest one it can get something for: one that lacks a thing nobody has doesn't keep it from the others.
    IEnumerator Build()
    {
        StructureCraftingNode node = null;
        Camp.Shelf s = null;
        VailPickup log = null;
        int id = 0, need = 0, from = 0, lacks = 0;
        foreach (var n in Jobs.Sites(Anchor, Around(35)))
        {
            if (!n.Sons_Ai_Vail_IVailCraftingNode_GetNextItem(out id, out need) || need <= 0) continue;
            if (!Jobs.Ok(n.Pointer) || BuildFrom(n) == null) { if (lacks == 0) lacks = Away; continue; }
            from = id;
            s = Camp.StorageWith(Anchor, Around(35), new[] { id });
            // Cut wood it makes itself.
            if (s == null && Split.ContainsKey(id)) { from = Log; s = Camp.StorageWith(Anchor, Around(35), new[] { Log }); }
            if (s != null || from is Stick or Rock || from == Log && Jobs.Log(this, Around(60), out log) > 0) { node = n; break; }
            if (lacks is 0 or Away) lacks = id;
        }
        if (!node)
        {
            Short = lacks;
            _stuckUntil = Time.time + 45;
            yield return Nothing();
            yield break;
        }
        Short = 0;
        var got = 0;
        var most = from == Log ? 1 : 4;
        if (s != null)
        {
            yield return Walk(s.Pos, Pace.Walk, 2f);
            // (A storage it can't get to is left alone for a while.)
            if (!Close(s.Pos, 3.5f)) s.Off = Time.time + 60;
            while (Close(s.Pos, 3.5f) && got < (from == id ? Mathf.Min(most, need) : 1) && s.Take(from)) got++;
        }
        else if (from == Log)
        {
            Claim(log.Pointer);
            yield return Walk(log.transform.position, Pace.Walk, 1.4f);
            if (_there && Jobs.Free(log) && Jobs.Take(log)) got = 1;
            else if (log) Jobs.Skip(log.Pointer, 180);
            Unclaim();
        }
        else if (id is Stick or Rock)
        {
            for (var n = 0; n < Mathf.Min(most, need); n++)
            {
                var p = Jobs.Pickup(this, Around(45), out _, id);
                if (!p)
                {
                    // Nothing on the ground any more: the bushes always hide something.
                    if (got > 0) break;
                    yield return Walk(Ring(Anchor, 8, Around(25)), Pace.Walk, 1.2f, 40);
                    yield return Hold("InvestigateBush", 5 * Pace1(Trade.Builder));
                    got = Mathf.Min(need, id == Stick ? Random.Range(1, 3) : Random.value < 0.6f ? 1 : 0);
                    break;
                }
                Claim(p.Pointer);
                yield return Walk(p.transform.position, Pace.Walk, 1.2f, 40);
                if (_there && Jobs.Free(p) && Jobs.Take(p)) got++;
                else if (p) Jobs.Skip(p.Pointer, 120);
                Unclaim();
            }
        }
        if (got == 0) { yield return Nothing(); yield break; }
        Idle = false;
        Carry(from);
        if (id == Stick) _sticks = got;
        else if (id == Rock) _rocks = got;
        if (!node) { Store(from, got); yield return SetDown(); yield break; }
        var at = node.transform.position;
        if (BuildFrom(node) is { } bench)
        {
            var direct = bench == at;
            yield return Walk(bench, Pace.Walk, direct ? Jobs.Reach(node) : 1.2f, 80);
            if (node && !Close(bench, direct ? Jobs.Reach(node) + 3 : 4)) { Jobs.Skip(node.Pointer, 120); Store(from, got); yield return SetDown(); yield break; }
        }
        if (from != id)
        {
            // Split where it is needed.
            for (var i = 0; i < 3; i++)
            {
                Pose("InvestigateBush", 1.2f * Pace1(Trade.Builder));
                yield return Pause(1.2f * Pace1(Trade.Builder));
                Fx.Sound(Fx.Hammer, Pos + Vector3.up * 0.5f);
            }
            got = Split[id];
            Carry(id);
        }
        while (got > 0 && node && !node.IsStructureComplete())
        {
            Face(at);
            var secs = 0.9f * Pace1(Trade.Builder);
            Pose("InvestigateBush", secs);
            yield return Pause(secs);
            var n = id == Log ? node.TryAddLogs(1) : node.Sons_Ai_Vail_IVailCraftingNode_TryAddItem(id, 1);
            if (!n) break;
            got--;
            if (_sticks > 0) _sticks--;
            else if (_rocks > 0) _rocks--;
            Fx.Sound(Fx.Hammer, at + Vector3.up);
            R.Pieces++;
            Earn(0.5f, Trade.Builder, 0.7f);
        }
        if (got > 0) Store(id, got);
        Carry(0);
        yield return Rise();
    }

    bool Close(Vector3 p, float r) => _there || Fx.Flat(p - Pos).magnitude < r && Mathf.Abs(p.y - Pos.y) < 4;

    // Where it works on a blueprint from: right at it, or from the nearest place it can walk to if it stands over water or
    // an edge. Nowhere if that is too far off.
    Vector3? BuildFrom(Sons.Crafting.Structures.StructureCraftingNode n)
    {
        var at = n.transform.position;
        var r = Jobs.Reach(n);
        if (Reaches(at, r)) return at;
        if (OnMap(at) is not { } p) return AstarPath.active ? null : at;
        return Fx.Flat(p - at).magnitude < r + 7 && Mathf.Abs(p.y - at.y) < 8 ? p : null;
    }

    // What is left in its hands goes back to a storage, or onto its own pile.
    void Store(int id, int n)
    {
        _sticks = _rocks = 0;
        n = Camp.Store(Anchor, Around(35), id, n);
        if (n <= 0) return;
        if (id == Stick) R.Sticks += n;
        else if (id == Rock) R.Rocks += n;
        else for (var i = 0; i < n; i++) Jobs.Drop(id, Pos + Vector3.up * 0.8f + Random.insideUnitSphere * 0.3f, Anchor);
    }
}

// Finding work, through the game's own lists of things (no scene searches).
public static class Jobs
{
    public static readonly HashSet<IntPtr> Taken = new();
    static readonly Dictionary<IntPtr, float> Skipped = new();

    public static void Skip(IntPtr p, float secs) => Skipped[p] = Time.time + secs;
    public static bool Ok(IntPtr p) => !Taken.Contains(p) && (!Skipped.TryGetValue(p, out var t) || Time.time > t);

    public static void Clear()
    {
        Taken.Clear();
        Skipped.Clear();
    }

    static readonly Dictionary<Type, Il2CppSystem.Collections.Generic.List<Il2CppSystem.Type>> Lists = new();

    static Il2CppSystem.Collections.Generic.List<Il2CppSystem.Type> Of<T>() where T : MonoBehaviourStimuli
    {
        if (Lists.TryGetValue(typeof(T), out var l)) return l;
        l = new Il2CppSystem.Collections.Generic.List<Il2CppSystem.Type>();
        l.Add(Il2CppType.Of<T>());
        return Lists[typeof(T)] = l;
    }

    static readonly List<(float, VailPickup)> Around = new();

    static VailPickup Nearest<T>(Captive c, float r, ref float best, out int count) where T : MonoBehaviourStimuli
    {
        Around.Clear();
        count = 0;
        var from = c.Pos;
        if (Stimuli.GetStimuliInRadius(c.Anchor, r, Of<T>()) is not { } l) return null;
        foreach (var s in l)
        {
            if (!s || !s.IsValid() || s.TryCast<PickupStimuli>()?.GetPickupTarget() is not { } p || !p || !Ok(p.Pointer) || p._claimedBy) continue;
            count++;
            var d = (p.transform.position - from).sqrMagnitude;
            if (d < best) Around.Add((d, p));
        }
        // The nearest one it can get to: what lies up on a ledge is left alone.
        Around.Sort((a, b) => a.Item1.CompareTo(b.Item1));
        for (var i = 0; i < Around.Count && i < 8; i++)
        {
            var (d, p) = Around[i];
            // (Nor what lies at the foot of a cliff: that is a walk of its own.)
            var off = p.transform.position - c.Anchor;
            if (Mathf.Abs(off.y) > Mathf.Max(10, Fx.Flat(off).magnitude * 0.7f) || !c.Reaches(p.transform.position)) { Skip(p.Pointer, 600); count--; continue; }
            best = d;
            return p;
        }
        // (More of them farther off, but none it could get to so far: none, for now.)
        count = 0;
        return null;
    }

    // A stick or stone on the ground near the thrall's spot (or only one of the two).
    public static VailPickup Pickup(Captive c, float r, out bool rock, int only = 0)
    {
        var best = float.MaxValue;
        var a = only == Captive.Rock ? null : Nearest<StickPickupStimuli>(c, r, ref best, out _);
        var b = only == Captive.Stick ? null : Nearest<RockPickupStimuli>(c, r, ref best, out _);
        rock = b;
        return b ? b : a;
    }

    // Logs lying around: how many, and the nearest one.
    public static int Log(Captive c, float r, out VailPickup log)
    {
        var best = float.MaxValue;
        log = Nearest<LogPickupStimuli>(c, r, ref best, out var n);
        return n;
    }

    public static bool Free(VailPickup p) => p && p.gameObject.activeInHierarchy && !p._claimedBy;

    // Off the ground, for every player.
    public static bool Take(VailPickup p)
    {
        if (!Free(p)) return false;
        InventoryManager.ClearWorldItem(p);
        return true;
    }

    // Puts a real item in the world, where anyone can pick it up.
    public static void Drop(int id, Vector3 at, Vector3 center)
    {
        var prefab = SonsSdk.ItemTools.GetPickupPrefab(id);
        if (!prefab) return;
        var rot = Quaternion.LookRotation(Vector3.Cross(Vector3.up, Fx.Flat(at - center) + Vector3.forward * 0.001f));
        if (BoltNetwork.isRunning && prefab.GetComponent<BoltEntity>()) BoltNetwork.Instantiate(prefab.gameObject, at, rot);
        else UnityEngine.Object.Instantiate(prefab.gameObject, at, rot);
    }

    // The nearest standing tree between two distances of its spot.
    public static TreeSwapper Tree(Captive c, float min, float max)
    {
        TreeSwapper pick = null;
        var best = float.MaxValue;
        var seen = new HashSet<IntPtr>();
        // (A standing tree is a trunk collider right under its swapper.)
        foreach (var h in Physics.OverlapSphere(c.Anchor, max, 1 << LayerMask.NameToLayer("BasicCollider"), QueryTriggerInteraction.Ignore))
        {
            var up = h.transform.parent;
            if (!up || up.GetComponent<TreeSwapper>() is not { } t || !t || t._isSwapped || !seen.Add(t.Pointer) || !Ok(t.Pointer)) continue;
            var p = t.transform.position;
            if (Fx.Flat(p - c.Anchor).magnitude < min) continue;
            // (One on a ledge above is a long way round.)
            var to = p - c.Pos;
            to.y *= 5;
            var d = to.sqrMagnitude;
            if (d >= best) continue;
            if (!c.Reaches(p, 3)) { Skip(t.Pointer, 600); continue; }
            best = d;
            pick = t;
        }
        return pick;
    }

    // The one that stands right there.
    public static TreeSwapper TreeAt(Vector3 p)
    {
        foreach (var h in Physics.OverlapSphere(p + Vector3.up * 0.8f, 1.2f, 1 << LayerMask.NameToLayer("BasicCollider"), QueryTriggerInteraction.Ignore))
            if (h.transform.parent is { } up && up && up.GetComponent<TreeSwapper>() is { } t && t && !t._isSwapped) return t;
        return null;
    }

    // How deep the water is over the ground at a point (the game's own measure: lakes, rivers and the sea).
    static float Depth(ref Vector3 p)
    {
        if (!Terrain.activeTerrain) return 0;
        p.y = Terrain.activeTerrain.SampleHeight(p) + Terrain.activeTerrain.transform.position.y + 0.05f;
        return Sons.Physics.WaterUtilities.WorldPositionDepthInWater(p, false);
    }

    public static bool Wet(Vector3 p) => Depth(ref p) > 0.15f;

    // If there is water at a point: the place on its edge towards "back" where someone can stand and reach it.
    public static Vector3? Shore(Captive c, Vector3 p, Vector3 back)
    {
        if (Depth(ref p) < 0.3f) return null;
        for (var i = 0; i < 12; i++)
        {
            p += back * 0.4f;
            if (Depth(ref p) > 0.3f) continue;
            if (Mathf.Abs(p.y - c.Anchor.y) > 30 || !c.Reaches(p, 2.5f)) return null;
            foreach (var o in Camp.All) if (o != c && o.Shoreline is { } s && (s - p).sqrMagnitude < 2.5f * 2.5f) return null;
            return p;
        }
        return null;
    }

    public static Vector3 Surface(Vector3 p)
    {
        var d = Depth(ref p);
        return p + Vector3.up * d;
    }

    // From how far its middle a blueprint is worked on: from outside of it.
    public static float Reach(StructureCraftingNode n)
    {
        var c = n.transform.position;
        var r = 0f;
        foreach (var x in n.GetComponentsInChildren<Collider>())
        {
            var b = x.bounds;
            r = Mathf.Max(r, Mathf.Max(Mathf.Abs(b.center.x - c.x) + b.extents.x, Mathf.Abs(b.center.z - c.z) + b.extents.z));
        }
        return Mathf.Clamp(r + 0.6f, 1.4f, 9);
    }

    static readonly List<(float, StructureCraftingNode)> Open = new();

    // The blueprints around there that aren't finished, the nearest first.
    public static List<StructureCraftingNode> Sites(Vector3 at, float r)
    {
        Open.Clear();
        if (StructureCraftingNode.StructureNodes is { } l)
            foreach (var n in l)
            {
                if (!n || n._pendingDestroy || !n.gameObject.activeInHierarchy || n.IsStructureComplete()) continue;
                var d = Vector3.Distance(n.transform.position, at);
                if (d < r) Open.Add((d, n));
            }
        Open.Sort((a, b) => a.Item1.CompareTo(b.Item1));
        return Open.ConvertAll(x => x.Item2);
    }

    public static StructureCraftingNode Site(Vector3 at, float r) => Sites(at, r) is { Count: > 0 } l ? l[0] : null;
}
