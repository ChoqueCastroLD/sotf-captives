using UnityEngine;

namespace Captives;

// What a colony can learn at its altar, once and for good. (Saved as bits: only add at the end.)
public enum Lore { Tools, Drying, Stores, Herbs, Hides, Watch, Sermons, Drums, Elders, Paths, Game, Edges }

public sealed record Wisdom(Lore Of, string Title, string Does, int Level, Site? Needs, (int Item, int Count)[] Cost);

public static class Learning
{
    // (Nothing costs more of a thing than one bag can carry.)
    public static readonly Wisdom[] All =
    {
        new(Lore.Tools, "sharper tools", "everyone works faster", 1, null, new[] { (Design.Stick, 15), (Design.Rock, 8) }),
        new(Lore.Drying, "dried food", "a meal lasts longer", 1, Site.Trough, new[] { (Design.Stick, 10), (Design.Rope, 3) }),
        new(Lore.Stores, "deep stores", "the storehouse holds twice as much", 2, Site.Storehouse, new[] { (Design.Rope, 6), (Design.Stick, 15) }),
        new(Lore.Herbs, "herb lore", "wounds heal twice as fast", 2, Site.Infirmary, new[] { (451, 3), (452, 3) }),
        new(Lore.Hides, "hardened hides", "blows do less to everyone", 2, Site.Stake, new[] { (Design.Bone, 10), (Design.Hide, 3) }),
        new(Lore.Game, "nothing wasted", "hunters bring home more", 2, Site.Storehouse, new[] { (Design.Bone, 6), (Design.Hide, 2) }),
        new(Lore.Watch, "the long watch", "enemies are seen from further away", 3, Site.Tower, new[] { (Design.Cloth, 8), (Design.Skull, 2) }),
        new(Lore.Sermons, "sermons", "faith fades half as fast", 3, Site.Temple, new[] { (Design.Skull, 3), (479, 10) }),
        new(Lore.Drums, "war drums", "at the horn everyone hits harder", 3, null, new[] { (Design.Hide, 4), (Design.Rope, 4) }),
        new(Lore.Elders, "the elders' words", "everyone learns faster", 3, Site.Temple, new[] { (479, 15), (Design.Cloth, 8) }),
        new(Lore.Paths, "old paths", "journeys are quicker and safer", 3, null, new[] { (Design.Cloth, 6), (Design.Bone, 10) }),
        new(Lore.Edges, "solafite edges", "their weapons bite deeper", 4, Site.Workshop, new[] { (664, 15) }),
    };

    public static int Known(Town t) => System.Numerics.BitOperations.PopCount((uint)t.Learnt);

    // Why it can't be learnt yet (null: it can).
    public static string Lacks(Town t, Wisdom w) =>
        t.Level < w.Level ? "in a " + Towns.Kinds[w.Level] : w.Needs is { } b && t.Count(b) == 0 ? "needs " + Towns.A(b) : null;

    // What is still short for it with what lies in the storehouse and what you have on you.
    public static string Short(Town t, Wisdom w, Func<int, int> bag)
    {
        var l = new List<string>();
        foreach (var (item, count) in w.Cost)
            if (count - Goods.Count(t, item) - bag(item) is var n and > 0) l.Add(Towns.Named(item, n));
        return l.Count == 0 ? null : string.Join(", ", l) + " short";
    }

    // Host: what the bag of whoever asks has already given up for it, as "item count item count".
    public static void Learn(ulong player, Town t, int which, string paid)
    {
        var gave = new Dictionary<int, int>();
        var p = (paid ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i + 1 < p.Length; i += 2) if (int.TryParse(p[i], out var item) && int.TryParse(p[i + 1], out var n) && n is > 0 and < 100) gave[item] = gave.GetValueOrDefault(item) + n;
        var w = which >= 0 && which < All.Length ? All[which] : null;
        var ok = w != null && t != null && Towns.Leads(player, t) && !t.Knows(w.Of) && Lacks(t, w) == null;
        if (ok) foreach (var (item, count) in w.Cost) if (gave.GetValueOrDefault(item) + Goods.Count(t, item) < count) ok = false;
        if (!ok)
        {
            foreach (var (item, n) in gave) Net.GiveTo(player, item, n);
            return;
        }
        foreach (var (item, count) in w.Cost)
        {
            var mine = Mathf.Min(count, gave.GetValueOrDefault(item));
            if (gave.GetValueOrDefault(item) - mine is var back and > 0) Net.GiveTo(player, item, back);
            if (count > mine) Goods.Take(t, item, count - mine);
        }
        t.Learnt |= 1 << (int)w.Of;
        t.Faith = Mathf.Min(100, t.Faith + 5);
        Fx.Sound(Fx.Drum, t.Pos + Vector3.up);
        var near = 0;
        foreach (var c in Camp.All)
        {
            if (c.R.Town != t.Id || c.R.Stage != Stage.Thrall) continue;
            c.Note("learnt " + w.Title);
            if (c.A && t.Altar is { } altar && (c.Pos - altar.Pos).sqrMagnitude < 30 * 30 && near++ < 5) c.Join(c.Cheer(altar.Pos), "cheer");
        }
        Towns.Dirty(t);
    }
}
