using UnityEngine;

namespace Captives;

// What each of the island's people is made for. Anyone can carry sticks, but only a muddy digs, a painted one is a born
// hunter and it takes a gold mask to lead the prayers: who you catch decides what your colony can do.
public static class Callings
{
    // How far a body gets in each trade: 0 never, 1 it manages, 2 good at it, 3 a master one day. In the order of Trade:
    //                                      -  gat woo fis bui gua war hea coo far hun dig cra pri tin
    static readonly int[] Common = /*    */ { 0, 3, 3, 3, 3, 2, 2, 3, 3, 3, 0, 0, 0, 0, 0 };
    static readonly int[] Muddy = /*     */ { 0, 3, 1, 3, 1, 2, 2, 0, 1, 0, 0, 3, 0, 0, 0 };
    static readonly int[] Painted = /*   */ { 0, 2, 2, 2, 2, 3, 3, 1, 2, 1, 3, 0, 1, 2, 0 };
    static readonly int[] GoldMask = /*  */ { 0, 2, 1, 2, 2, 2, 2, 3, 2, 2, 1, 0, 1, 3, 0 };
    static readonly int[] Veteran = /*   */ { 0, 2, 2, 2, 3, 3, 3, 2, 2, 2, 2, 0, 3, 1, 3 };
    static readonly int[] Brute = /*     */ { 0, 2, 3, 2, 2, 3, 3, 0, 1, 0, 2, 0, 0, 0, 0 };
    static readonly int[] Giant = /*     */ { 0, 2, 3, 0, 2, 3, 3, 0, 1, 0, 0, 0, 0, 0, 0 };

    static int[] Of(string kind) => kind switch
    {
        "muddy" => Muddy, "painted cannibal" => Painted, "gold mask" => GoldMask, "veteran" => Veteran, "brute" => Brute, "giant" or "faceless giant" => Giant, _ => Common,
    };

    // What its nature adds, and whether that opens a trade its kind doesn't know.
    static bool Suits(Trait n, Trade t, out bool opens)
    {
        opens = t is Trade.Hunter or Trade.Crafter or Trade.Tinker;
        return n switch
        {
            Trait.Handy => t is Trade.Builder or Trade.Crafter or Trade.Tinker,
            Trait.KeenEyed => t is Trade.Hunter or Trade.Guard,
            Trait.Swift => t is Trade.Hunter or Trade.Gatherer,
            Trait.Strong => t is Trade.Woodcutter or Trade.Warrior,
            Trait.Fierce => t == Trade.Warrior,
            Trait.Tough or Trait.NightOwl => t == Trade.Guard,
            Trait.Glutton => t == Trade.Cook,
            Trait.Timid => t is Trade.Healer or Trade.Farmer,
            Trait.Cheerful => t is Trade.Healer or Trade.Cook,
            _ => false,
        };
    }

    // How good it can get (0: it never learns this).
    public static int Cap(Rec r, Trade t)
    {
        var kind = Kind.Of(r.Type).Name;
        var c = Of(kind)[(int)t];
        if (!Suits(r.Trait, t, out var opens)) return c;
        if (c > 0) return Mathf.Min(3, c + 1);
        return opens && kind is not ("giant" or "faceless giant") && (t == Trade.Hunter || kind is "cannibal" or "gold mask" or "painted cannibal") ? 2 : 0;
    }

    // Born for it: it learns faster than anyone.
    public static bool Gifted(Rec r, Trade t) => Kind.Of(r.Type).Name switch
    {
        "muddy" => t == Trade.Digger, "painted cannibal" => t is Trade.Hunter or Trade.Warrior, "gold mask" => t is Trade.Priest or Trade.Healer,
        "veteran" => t is Trade.Crafter or Trade.Tinker, "brute" => t == Trade.Warrior, "giant" or "faceless giant" => t is Trade.Woodcutter or Trade.Guard, _ => false,
    } || Cap(r, t) > 0 && Suits(r.Trait, t, out _);

    // In a few words, for whoever is about to put a rope on it.
    public static string Born(Rec r)
    {
        var l = new List<string>();
        for (var t = Trade.Gatherer; t <= Trade.Tinker; t++) if (Gifted(r, t) && Cap(r, t) >= 2) l.Add(Trades.Names[(int)t]);
        return l.Count == 0 ? "turns its hand to anything" : "a born " + string.Join(" and ", l.Take(2));
    }

    // What is plain to see before anyone has tied it up: its kind, and what those are known for.
    static readonly Dictionary<int, string> Seen = new();
    public static string Kin(int type)
    {
        if (Seen.TryGetValue(type, out var s)) return s;
        var born = Born(new Rec { Type = type });
        return Seen[type] = Kind.Of(type).Name + (born.StartsWith("a born") ? ", " + born : "");
    }

    public static Trade Of(Order o) => o switch
    {
        Order.Gather => Trade.Gatherer, Order.Chop or Order.Haul => Trade.Woodcutter, Order.Fish => Trade.Fisher, Order.Build => Trade.Builder, Order.Guard or Order.Patrol => Trade.Guard,
        Order.Heal => Trade.Healer, Order.Tend => Trade.Cook, Order.Train => Trade.Warrior, Order.Farm => Trade.Farmer, Order.Hunt => Trade.Hunter, Order.Dig => Trade.Digger,
        Order.Craft => Trade.Crafter, Order.Preach => Trade.Priest, Order.Mend => Trade.Tinker, _ => Trade.None,
    };

    // Who could do it instead.
    static string Who(Trade t) => t switch
    {
        Trade.Digger => "only muddies dig", Trade.Priest => "gold masks can", Trade.Hunter => "painted ones can", Trade.Crafter or Trade.Tinker => "veterans can", _ => "not with those hands",
    };

    // How big a colony has to be before there is such work in it.
    public static int Level(Order o) => o switch { Order.Hunt or Order.Dig or Order.Preach or Order.Craft => 2, Order.Mend => 3, _ => 1 };

    // Why it can't be told to do something (null: it can).
    public static string Refuses(Rec r, Order o, Town t)
    {
        var trade = Of(o);
        if (trade != Trade.None && Cap(r, trade) == 0) return Who(trade);
        if (t != null && t.Level < Level(o)) return "in a " + Towns.Kinds[Level(o)];
        if (o == Order.Craft && t != null && t.Count(Site.Workshop) == 0) return "needs a workshop";
        return r.Rank < Ranks.For(o) ? "once " + Ranks.Names[(int)Ranks.For(o)] : null;
    }
}
