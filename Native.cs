using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Sons.Ai.Vail;
using Sons.Ai.Vail.StimuliTypes;
using Sons.Animation.Mae;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Captives;

// The game's own parts, borrowed: its action sequences (walking with path finding), its sides (who is whose enemy) and
// its fighting mind. Every asset is copied before it is changed, so wild cannibals keep theirs.
public static class Native
{
    static readonly List<Object> Kept = new();

    static T Keep<T>(T o, string name) where T : Object
    {
        o.name = name;
        o.hideFlags = HideFlags.HideAndDontSave;
        Kept.Add(o);
        return o;
    }

    // ---- sequences ----

    static MaeSequence _walk;
    static readonly Dictionary<(int, int), MaeSequence> Goes = new();

    // The game's "WalkTo": one move with path finding.
    static MaeSequence WalkTo(VailActor a)
    {
        if (_walk) return _walk;
        foreach (var ss in a._controller._stateSets)
        foreach (var gi in ss._groupsList)
        {
            if (!gi._group) continue;
            foreach (var t in gi._group._thoughts)
                if (t.GetSequence() is { } q && q && q.name == "WalkTo" && q._actions.Count == 1) return _walk = q;
        }
        return null;
    }

    static MaeSequence WalkToAny(VailActor a)
    {
        if (WalkTo(a) is { } own) return own;
        var pools = VailWorldSimulation.Instance()?._actorPools;
        foreach (var id in new[] { VailActorTypeId.Carl, VailActorTypeId.Angel, VailActorTypeId.Danny })
            if (pools?.GetPrefab(id) is { } p && p && WalkTo(p) is { } q) return q;
        return null;
    }

    // Speeds by distance to the goal, as the game writes them: (from this far, this fast).
    static readonly (float, float)[][] Paces =
    {
        new[] { (0f, 0.35f) }, // walk
        new[] { (0f, 0.35f), (3f, 0.55f) }, // trot
        new[] { (0f, 0.35f), (2f, 0.55f), (4f, 0.85f) }, // run
        new[] { (0f, 0.35f), (4f, 0.55f), (7.5f, 0.85f), (13f, 1f) }, // follow: walks beside you, runs to catch up
        new[] { (0f, 0.35f), (3f, 0.5f), (5f, 0.85f) }, // leash
        new[] { (0f, 0.55f), (3f, 0.85f), (6f, 1f) }, // charge
    };

    // A copy of WalkTo with this pace and stop distance.
    public static MaeSequence Go(VailActor a, Pace pace, float stop)
    {
        var key = ((int)pace, Mathf.Max(1, Mathf.RoundToInt(stop * 4)));
        if (Goes.TryGetValue(key, out var s) && s) return s;
        var src = WalkToAny(a);
        if (!src) return null;
        s = Keep(Object.Instantiate(src), $"CaptivesGo{pace}{key.Item2}");
        var m = s._actions[0].Cast<MoveTo>();
        var set = new SpeedRangeSet { _threshold = 0.75f, _lastEvalDistance = -1 };
        foreach (var (d, v) in Paces[(int)pace])
        {
            var r = SpeedRangeSet.Convert(v)._ranges[0];
            r._distance = d;
            set.Add(r);
        }
        m._speeds = set;
        m._minDistance = key.Item2 / 4f;
        m._maxDistance = m._minDistance + 0.5f;
        m._maxPathEndDistance = 4;
        m._stopIgnoreY = true;
        Goes[key] = s;
        return s;
    }

    // A point a sequence can walk to. Wild actors never look for one: it is taken off the game's lists at once.
    public static GuardPointStimuli Goal(string name)
    {
        var go = new GameObject(name);
        go.SetActive(false);
        var s = go.AddComponent<GuardPointStimuli>();
        s._isValid = true;
        s._positionType = MonoBehaviourStimuli.PositionType.Transform;
        go.SetActive(true);
        try { Stimuli.Unregister(s); } catch { }
        Object.DontDestroyOnLoad(go);
        return s;
    }

    // The nearest walkable point on this actor's own navigation graphs, or the same point if there is none close by.
    public static Vector3 Near(VailActor a, Vector3 p, float reach = 5)
    {
        var ap = AstarPath.active;
        if (!ap) return p;
        var nn = Pathfinding.NNConstraint.Default;
        if (a) nn.graphMask = a.GetNavGraphMask();
        var i = ap.GetNearest(p, nn);
        return i.node != null && (i.position - p).sqrMagnitude < reach * reach ? i.position : p;
    }

    public static bool Walkable(VailActor a, Vector3 p, float reach = 3) => Near(a, p, reach) is var n && (n != p || !AstarPath.active);

    // The part of the map that hangs together around a place (ledges and islands are parts of their own), 0 if unknown.
    public static int Part(VailActor a, Vector3 p)
    {
        var ap = AstarPath.active;
        if (!ap) return 0;
        var nn = Pathfinding.NNConstraint.Default;
        if (a) nn.graphMask = a.GetNavGraphMask();
        return ap.GetNearest(p, nn).node is { } n ? (int)n.Area : 0;
    }

    // The nearest point of one part of the map.
    public static bool On(VailActor a, int part, Vector3 p, out Vector3 at)
    {
        at = p;
        var ap = AstarPath.active;
        if (!ap || part == 0) return false;
        var nn = Pathfinding.NNConstraint.Default;
        if (a) nn.graphMask = a.GetNavGraphMask();
        nn.constrainArea = true;
        nn.area = part;
        var i = ap.GetNearest(p, nn);
        if (i.node == null) return false;
        at = i.position;
        return true;
    }

    // ---- sides ----

    static StimuliGroupList _ours;
    static bool _hated;
    // What goes into one of the game's arrays from here goes in behind its memory keeper's back: held on to, it can't be
    // thrown away while the array still points to it.
    static readonly List<Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase> Held = new();

    static StimuliGroupList.StimuliGroup Hold(StimuliGroupList.StimuliGroup g)
    {
        Held.Add(g);
        Held.Add(g.stimuliTypes);
        return g;
    }

    static StimuliGroupList.StimuliGroup Group(string id, params string[] types) => Hold(new() { groupType = id, stimuliTypes = new Il2CppStringArray(types) });

    // Who a thrall counts as enemies, friends and prey.
    static StimuliGroupList Ours()
    {
        if (_ours) return _ours;
        var l = Keep(ScriptableObject.CreateInstance<StimuliGroupList>(), "CaptivesSides");
        l._stimuliGroups = new Il2CppReferenceArray<StimuliGroupList.StimuliGroup>(new[]
        {
            Group("Groups/Food", "MeatFood"),
            Group("Groups/Enemy", "Cannibal", "Muddy", "Creepy"),
            Group("Groups/Friend", "Player", "Robby", "Virginia", "Timmy"),
            Group("Groups/Prey", "Rabbit", "Deer", "Raccoon"),
        });
        l._cacheDirty = true;
        l.CacheTypes();
        return _ours = l;
    }

    // The island learns that thralls are enemies ("Timmy" is a kind of actor the game never uses on the island).
    static void Hate(VailActorTypeId of)
    {
        var p = VailWorldSimulation.Instance()?._actorPools?.GetPrefab(of);
        var l = p ? p._stimuliGroups : null;
        if (!l) return;
        var a = l._stimuliGroups;
        for (var i = 0; i < a.Length; i++)
        {
            var g = a[i];
            if (g.groupType != "Groups/Enemy" || g.stimuliTypes.Contains("Timmy")) continue;
            g.stimuliTypes = new Il2CppStringArray(g.stimuliTypes.Append("Timmy").ToArray());
            a[i] = Hold(g);
        }
        l._cacheDirty = true;
        l.CacheTypes();
    }

    // What was changed on a body, to give it back as it was.
    public class Changed
    {
        public VailActor A;
        public StimuliGroupList Groups;
        public MonoBehaviourStimuli Was, Now;
        public VailController Mind;
        public MonoBehaviourStimuli Drag;
        public float Hit = -1;
        public bool Moods;
    }

    // Takes a body off the island's sides. A bound captive is nobody's enemy (no stimulus at all); a thrall is ours.
    public static Changed Side(VailActor a, Changed c, bool ours)
    {
        c ??= new Changed { A = a, Groups = a._stimuliGroups, Was = a._actorStimuli, Moods = a._useNearbyInfluences };
        if (c.Was && c.Was.enabled) c.Was.enabled = false;
        // (Cannibals drag a dying friend out of a fight. This one isn't theirs any more.)
        if (!c.Drag && a._dyingObject && a._dyingObject.GetComponent<RescueDragStimuli>() is { } drag && drag && drag.enabled) { drag.enabled = false; c.Drag = drag; }
        if (!ours)
        {
            if (c.Now) c.Now.gameObject.SetActive(false);
            return c;
        }
        if (!_hated)
        {
            _hated = true;
            Hate(VailActorTypeId.Carl);
            Hate(VailActorTypeId.Fingers);
        }
        if (!c.Now)
        {
            var go = new GameObject("CaptivesThrall");
            go.SetActive(false);
            go.layer = c.Was ? c.Was.gameObject.layer : 0;
            go.transform.SetParent(a.transform, false);
            go.transform.localPosition = c.Was ? a.transform.InverseTransformPoint(c.Was.transform.position) : Vector3.up;
            var s = go.AddComponent<TimmyStimuli>();
            s._parentActor = a;
            s._isValid = true;
            s._visibleRangeMultiplier = 1;
            if (c.Was)
            {
                s._positionType = c.Was._positionType;
                s._illumination = c.Was._illumination;
                s._illumination2 = c.Was._illumination2;
                s._lookAtTargetOverride = c.Was._lookAtTargetOverride;
            }
            c.Now = s;
        }
        if (!c.Now.gameObject.activeSelf) c.Now.gameObject.SetActive(true);
        a._actorStimuli = c.Now;
        a._stimuliGroups = Ours();
        return c;
    }

    // ---- the fighting mind ----

    // What a thrall never does in a fight: break your walls, climb trees, run off, eat the dead or call its old tribe.
    static readonly string[] Never =
    {
        "Structure", "Climb", "Window", "Tree", "OntoRock", "Flee", "Leave", "Home", "Effigy", "Eat", "Mourn", "AlertOthers", "Yell", "Door", "Noise",
        "Scary", "AimedAt", "Battle", "Search", "Rescue", "Command", "Surround", "Hide", "StealLog", "RunBehind", "DanceNear", "Slip", "Trip", "RunAway",
        "HitTheMuddy", "HeavyCombatStalkplayer", "Fire", "Party", "Steal",
    };

    static readonly Dictionary<IntPtr, VailController> Minds = new();

    public static void Mind(VailActor a, Changed c)
    {
        if (c.Mind || !a._controller) return;
        var src = a._controller;
        if (!Minds.TryGetValue(src.Pointer, out var m) || !m)
        {
            m = Keep(Object.Instantiate(src), src.name + "Captives");
            foreach (var ss in m._stateSets)
            {
                var l = ss._groupsList;
                for (var i = l.Count - 1; i >= 0; i--)
                    if (l[i]?._group is { } g && g && Never.Any(n => g.name.Contains(n))) l.RemoveAt(i);
                ss.CacheRuntimeGroupList(true);
            }
            Minds[src.Pointer] = m;
        }
        c.Mind = src;
        a._controller = m;
    }

    public static void Stats(VailActor a, float anger, float morale, float energy, float fear)
    {
        if (a._statsManager?._statsManager?._stats is not { } l) return;
        foreach (var s in l)
        {
            var v = s.GetIl2CppType().Name switch { "AngerStat" => anger, "MoraleStat" => morale, "EnergyStat" => energy, "FearStat" => fear, _ => -1f };
            if (v >= 0) s.SetCurrentValue(v);
        }
    }

    // Gives a body back to the island exactly as it was.
    public static void Undo(Changed c)
    {
        if (c == null) return;
        if (c.Now) Object.Destroy(c.Now.gameObject);
        var a = c.A;
        if (!a) return;
        if (c.Mind) a._controller = c.Mind;
        if (c.Hit >= 0) a._gameSettingsDamageMultiplier = c.Hit;
        a._useNearbyInfluences = c.Moods;
        if (c.Groups) a._stimuliGroups = c.Groups;
        if (c.Was) { a._actorStimuli = c.Was; c.Was.enabled = true; }
        if (c.Drag) c.Drag.enabled = true;
    }

    // ---- room for more ----

    static (int, int, int)? _limits;

    // Held captives count towards how many cannibals the game keeps active: the limits grow by as many, so the island
    // stays as wild as without them.
    public static void Room(int cannibals, int muddies)
    {
        var p = VailWorldSimulation.Instance()?._actorPools;
        if (p == null) return;
        _limits ??= (p._maxCannibals, p._maxMuddies, p._maxCreepies);
        var (c, m, _) = _limits.Value;
        if (p._maxCannibals != c + cannibals) p._maxCannibals = c + cannibals;
        if (p._maxMuddies != m + muddies) p._maxMuddies = m + muddies;
    }

    public static void Forget()
    {
        _limits = null;
        _hated = false;
    }
}

public enum Pace { Walk, Trot, Run, Follow, Leash, Charge }
