using Sons.Ai.Vail;
using UnityEngine;

namespace Captives;

// One of yours who died: who they were, and where they lie.
public class Dead
{
    public int Id, Type, Day, Weapon, Town;
    public ulong Master;
    public string Name = "", Deeds = "";
    public bool Buried;
    public float X, Y, Z;

    internal Vector3 Pos => new(X, Y, Z);
}

// Graves: only on a colony's own ground. Until its people lie in one, the living carry them with them.
public static class Graves
{
    const int Most = 24, Remembered = 8;

    public static List<Dead> All = new();
    public static int TellLeft;
    public static float TellAt;
    static int _from;

    public static void Load(Data d)
    {
        All = d.Dead ??= new();
        All.RemoveAll(x => x == null);
        Dirty();
    }

    public static void Reset() => All = new();

    static void Dirty()
    {
        TellLeft = 3;
        TellAt = 0;
        foreach (var b in Buildings.All) if (b.Kind == Site.Grave) Scenery.Bury(b);
    }

    // Host: a thrall is dead.
    public static void Fell(Captive c)
    {
        if (c.R.Stage != Stage.Thrall || All.Exists(d => d.Id == c.R.Id)) return;
        var at = c.A ? c.Pos : c.World?.Position() ?? c.Anchor;
        var best = Trades.Best(c.R);
        var deeds = Trades.Proof(c.R);
        All.Add(new Dead
        {
            Id = c.R.Id, Type = c.R.Type, Day = Camp.Day, Weapon = c.R.Weapon, Town = c.R.Town, Master = c.R.Master, Name = c.R.Name,
            Deeds = (best == Trade.None ? Ranks.Names[(int)c.R.Rank] : Trades.Title(best, c.Grade(best))) + (deeds.Length > 0 ? ", " + deeds : ""), X = at.x, Y = at.y, Z = at.z,
        });
        while (All.Count > Most) All.RemoveAt(Mathf.Max(0, All.FindIndex(d => !d.Buried)));
        Dirty();
    }

    // Those of this colony who still have no grave.
    public static int Waiting(Town t)
    {
        var n = 0;
        foreach (var d in All) if (!d.Buried && d.Town == t.Id) n++;
        return n;
    }

    // Who can be laid to rest here: the colony's own, and whoever only followed one of its leaders. The latest first.
    public static List<Dead> For(Town t, ulong steam)
    {
        var l = new List<Dead>();
        for (var i = All.Count - 1; i >= 0; i--) if (!All[i].Buried && (All[i].Town == t.Id || All[i].Town == 0 && (steam == 0 || All[i].Master == steam || All[i].Master == 0))) l.Add(All[i]);
        return l;
    }

    public static Dead In(Building b)
    {
        foreach (var d in All) if (d.Buried && (d.Pos - b.Pos).sqrMagnitude < 0.64f) return d;
        return null;
    }

    public static Building Free(Town t)
    {
        foreach (var b in t.Built) if (b.Root && b.Kind == Site.Grave && In(b) == null) return b;
        return null;
    }

    // Host: laid in a grave. Its body is gone from wherever it was.
    public static void Bury(Town t, int id, Vector3 at)
    {
        if (All.Find(d => d.Id == id && !d.Buried) is not { } dead || Buildings.Near(at, 1.5f, b => b.Kind == Site.Grave && b.Town == t && In(b) == null) is not { } grave) return;
        Body(id);
        dead.Buried = true;
        dead.Town = t.Id;
        (dead.X, dead.Y, dead.Z) = (grave.Pos.x, grave.Pos.y, grave.Pos.z);
        Towns.Pleased(t, 8);
        Fx.Sound(Fx.LogDown, grave.Pos);
        Fx.Sound(Fx.Drum, grave.Pos + Vector3.up);
        var n = 0;
        foreach (var c in Camp.All)
        {
            if (c.R.Town != t.Id || c.R.Stage != Stage.Thrall) continue;
            c.Note(dead.Name + " was laid to rest");
            c.R.Pals.Remove(id);
            if (c.A && (c.Pos - grave.Pos).sqrMagnitude < 40 * 40 && n < 6) c.Join(c.Farewell(grave, n++), "mourn");
        }
        Dirty();
    }

    static void Body(int id)
    {
        try
        {
            if (Camp.ById(id) is { } a && a) { a.Deactivate(true); return; }
            var sim = VailWorldSimulation.Instance();
            if (sim && sim.FindWorldActor(id) is { } ws) sim.RemoveActor(ws);
        }
        catch (Exception e) { Captives.Once(e); }
    }

    // A grave that was torn down leaves nothing behind; after a week nobody finds the others any more.
    public static void Tick()
    {
        if (All.RemoveAll(d => !d.Buried && Camp.Day > d.Day + Remembered) > 0) Dirty();
    }

    public static void Gone(Building b)
    {
        if (b.Kind == Site.Grave && In(b) is { } d) { All.Remove(d); Dirty(); }
    }

    // Host: a few of them in each message, so that it always fits.
    public const int Each = 7;

    public static List<Dead> Next()
    {
        if (_from >= All.Count) _from = 0;
        var l = All.Skip(_from).Take(Each).ToList();
        _from += Each;
        return l;
    }

    // Client: who there is, and what is new about some of them.
    public static void Told(HashSet<int> ids, List<Dead> some)
    {
        var changed = All.RemoveAll(d => !ids.Contains(d.Id)) > 0;
        foreach (var d in some)
        {
            var i = All.FindIndex(x => x.Id == d.Id);
            if (i >= 0 && (All[i].Buried, All[i].Pos, All[i].Town) == (d.Buried, d.Pos, d.Town)) continue;
            if (i >= 0) All[i] = d; else All.Add(d);
            changed = true;
        }
        if (changed) foreach (var b in Buildings.All) if (b.Kind == Site.Grave) Scenery.Bury(b);
    }

    public static string Stone(Dead d) => $"Here lies {d.Name}, {d.Deeds}. Fell on day {d.Day}";
}

public partial class Captive
{
    // At the grave of one of theirs.
    public System.Collections.IEnumerator Farewell(Building b, int place)
    {
        yield return Walk(Fx.Ground(b.Round(place)), Pace.Walk, 0.6f, 40);
        if (!b.Root) yield break;
        if (place < 2) Voice("mourning_dying_friend", 8);
        yield return Hold(place % 3 == 0 ? "MournBody" : "Pray", UnityEngine.Random.Range(9f, 14f), b.Pos);
        // It is over, and they can let go.
        _grief = 0;
        Feels(Feeling.Content, 1);
        Earn(1);
    }
}
