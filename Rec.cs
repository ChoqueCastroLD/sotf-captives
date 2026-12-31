using UnityEngine;
using Sons.Ai.Vail;

namespace Captives;

// These enums are saved and sent as numbers: only add at the end.
public enum Stage { Bound, Tied, Thrall, Escaped }
public enum Order { Follow, Stay, Gather, Guard, Release, Patrol, Camp, Chop, Haul, Fish, Build, Heal, Tend, Train, Free, Farm, Hunt, Dig, Craft, Preach, Mend, Trip }
public enum Stance { Defend, Attack, HoldBack }
public enum Rank { Broken, Servant, Loyal, Trusted, Sworn }
public enum Trait { None, Strong, Swift, Tough, Glutton, NightOwl, KeenEyed, Handy, Fierce, Timid, Cheerful }
// What it is good at, learnt by doing it.
public enum Trade { None, Gatherer, Woodcutter, Fisher, Builder, Guard, Warrior, Healer, Cook, Farmer, Hunter, Digger, Crafter, Priest, Tinker }

// What a captive wears, by wardrobe slot: -1 is whatever its body came with, 0 is nothing, 1.. a piece.
public enum Slot { Top, Legs, Furs, Trinket, Paint, Band }

public class Rec
{
    public const int Now = 3, Trades = 15;

    public int Id;
    public string Name = "";
    public Stage Stage;
    public Order Order;
    public float Will = 100, Hunger, Escaped, X, Y, Z;
    public int Sticks, Rocks;
    public bool Gps;
    // 1.6.0: the weapon given to a thrall (0 = none) and how many armour pieces it wears (-1 = the body's own armour).
    public int Weapon;
    public int Armor = -1;
    // 2.1.8: what each of those pieces is made of (see Captive.Plates).
    public int Plates;
    // 1.7.0: the area it is in (0 = the surface, otherwise the game's cave or bunker AreaMask).
    public int Area;
    // 1.7.0: the given weapon was solafite-plated (it comes back plated).
    public bool WeaponPlated;

    // 2.0.0. V is 0 on a record from before.
    public int V;
    public int Type;
    public Trait Trait;
    public Rank Rank;
    // What it has done and lived through with you: this is what raises its rank.
    public float Deeds;
    // How much of its will was broken by fear, and how much by food and time.
    public float Fear, Care;
    public Stance Stance;
    // Seconds left before a downed thrall bleeds out (0 = on its feet).
    public float Down;
    public int[] Look = { -1, -1, -1, -1, -1, -1 };
    // What is on its pile besides sticks and rocks.
    public int Fish;
    // What it has learnt (by Trade), what it has to show for it, and the last thing worth writing down about it.
    public float[] Skill = new float[Trades];
    public int Kills, Trees, Logs, Catch, Pieces, Loads, Crops, Prey, Goods, Trips;
    public string Note = "";
    public int NoteDay;
    // Friendships with others of the camp, by record id (0..100).
    public Dictionary<int, float> Pals = new();

    // The colonies. Who it obeys: the player who bound it (a Steam id, 0 = whoever asks first), or the leaders of the
    // colony it lives in.
    public ulong Master;
    public string MasterName = "";
    public int Town;
    // What it goes back to when nobody needs it for anything else.
    public Order Job = Order.Free;
    // Where it sleeps: the tent's place (x, z) and which bed.
    public float[] Bed;
    // It carries a radio: it hears you anywhere.
    public bool Radio;
    // Hours it still has to lie in the infirmary.
    public float Rest;
    // What it has in its hands for the colony (item, how many): it gets home whatever comes between.
    public Dictionary<int, int> Load = new();

    public bool Cowed => Fear > Care;
}

// What kind of body it is: how much its will resists, how hard it hits, whether it is one of the giants, and what it does
// for the gestures its body doesn't know (some have the switch for them and nothing behind it).
public record class Kind(string Name, float Will, float Hit, Dictionary<string, string> Ways, bool Big = false)
{
    static readonly Dictionary<string, string> Man = new() { ["InjuredSit"] = "Sit" };

    static readonly Dictionary<string, string> Woman = new()
    {
        ["InjuredSit"] = "Sit", ["Crouch"] = null, ["IdleLook"] = "LookAround", ["CatchBreath"] = "IdleFidget", ["InvestigateBush"] = "DrinkWater",
    };

    // On all fours: it curls up, sniffs at the ground and howls.
    static readonly Dictionary<string, string> Muddy = new()
    {
        ["Sit"] = "Sleep", ["InjuredSit"] = "Sleep", ["Crouch"] = null, ["IdleFidget"] = null, ["IdleLook"] = null, ["LookAround"] = null, ["CatchBreath"] = null, ["BackAwayScared"] = null,
        ["InvestigateBush"] = "DrinkWater", ["MournBody"] = "Pray", ["Clapping"] = "Taunt", ["DanceToMusic"] = "Taunt", ["TauntFullbody"] = "Taunt", ["SlapFightA"] = "Taunt", ["SlapFightB"] = "Taunt",
    };

    static readonly Dictionary<string, string> Giant = new()
    {
        ["InjuredSit"] = "Sit", ["Pray"] = "Crouch", ["MournBody"] = "Crouch", ["InvestigateBush"] = "Crouch", ["IdleFidget"] = "IdleLook", ["LookAround"] = "IdleLook", ["CatchBreath"] = "Crouch",
        ["Clapping"] = "TauntFullbody", ["DanceToMusic"] = "TauntFullbody",
    };

    static readonly Kind Cannibal = new("cannibal", 1, 1, Man), Her = new("cannibal", 1, 1, Woman);

    // How its body lies when it sleeps: the turn that brings its head to the back of a bed, and where its feet have to
    // stand, from the middle of the bed, for the rest of it to be on it. (Giants sleep sitting up.)
    public (float Turn, Vector3 At) Lies => Ways == Muddy ? (166, new(-0.02f, 0, -0.13f)) : Ways == Woman ? (107, new(-0.17f, 0, 0.12f)) : Big ? (0, new(0, 0, -0.25f)) : (-85, new(0.2f, 0, 0.01f));

    // The state in which a man lies flat. (Left to itself it often picks one where he sits.)
    public int Flat => Ways == Man ? 1753246119 : 0;

    public bool Fours => Ways == Muddy;

    // From the middle of its hips to the skin.
    public float Waist => Big ? 0.18f : Ways == Man ? 0.135f : 0.16f;

    static readonly Dictionary<int, Kind> Known = new();

    public static Kind Of(int type) => Known.TryGetValue(type, out var k) ? k : Known[type] = Make(type);

    static Kind Make(int type) => (VailActorTypeId)type switch
    {
        VailActorTypeId.MuddyMale or VailActorTypeId.MuddyFemale => new("muddy", 0.75f, 0.8f, Muddy),
        VailActorTypeId.GoldMask => new("gold mask", 1.7f, 1.2f, Man),
        VailActorTypeId.PaintedMale => new("painted cannibal", 1.5f, 1.1f, Man),
        VailActorTypeId.PaintedFemale => new("painted cannibal", 1.5f, 1.1f, Woman),
        VailActorTypeId.Frank => new("brute", 1.6f, 1.1f, Man),
        VailActorTypeId.Henry or VailActorTypeId.Igor => new("veteran", 1.3f, 1.05f, Man),
        VailActorTypeId.Elise => new("veteran", 1.3f, 1.05f, Woman),
        VailActorTypeId.HeavyMale => new("giant", 2.2f, 0.9f, Giant, true),
        VailActorTypeId.FacelessMale => new("faceless giant", 2.4f, 0.9f, Giant, true),
        VailActorTypeId.FatMale or VailActorTypeId.FatFemale => new("giant", 2f, 0.9f, Giant, true),
        VailActorTypeId.Angel or VailActorTypeId.Brandy or VailActorTypeId.Crystal or VailActorTypeId.Destiny => Her,
        _ => Cannibal,
    };
}

public static class Ranks
{
    static readonly float[] Need = { 0, 20, 60, 140, 300 };
    public static readonly string[] Names = { "broken", "servant", "loyal", "trusted", "sworn" };

    public static Rank For(float deeds)
    {
        var r = 0;
        while (r + 1 < Need.Length && deeds >= Need[r + 1]) r++;
        return (Rank)r;
    }

    public static float Start(Rank r) => Need[(int)r];

    // How far towards the next rank, in tenths.
    public static int Steps(Rec r) => r.Rank >= Rank.Sworn ? 10 : Math.Clamp((int)((r.Deeds - Need[(int)r.Rank]) / (Need[(int)r.Rank + 1] - Need[(int)r.Rank]) * 10), 0, 10);

    // How much of its own strength it fights with for you.
    public static float Hit(Rank r) => r switch { Rank.Broken => 0.6f, Rank.Servant => 0.8f, Rank.Loyal => 1, Rank.Trusted => 1.15f, _ => 1.3f };
    // Armour pieces it is allowed to wear.
    public static int Armor(Rank r) => r switch { Rank.Broken => 0, Rank.Servant => 2, Rank.Loyal => 6, _ => Captive.ArmorMax };

    // The rank it takes to be trusted with a weapon: tools and clubs first, blades later, the best ones last.
    public static Rank For(int weapon, bool plated) => plated || weapon == 367 ? Rank.Trusted : weapon is 380 or 359 or 474 or 431 ? Rank.Loyal : Rank.Servant;

    // The rank an order needs.
    public static Rank For(Order o) => o switch
    {
        Order.Guard or Order.Chop or Order.Haul or Order.Fish or Order.Heal or Order.Tend or Order.Train or Order.Farm or Order.Hunt or Order.Dig or Order.Craft or Order.Preach or Order.Mend => Rank.Servant,
        Order.Patrol or Order.Build => Rank.Loyal,
        _ => Rank.Broken,
    };
}

public static class Traits
{
    public static readonly string[] Names = { "", "strong", "swift", "tough", "always hungry", "night owl", "keen-eyed", "handy", "fierce", "timid", "cheerful" };

    // Born with it: the same body always has the same nature.
    public static Trait Of(int id)
    {
        var h = (uint)id * 2654435761;
        h = (h ^ h >> 15) * 2246822519;
        return (Trait)(1 + (h ^ h >> 13) % (uint)(Names.Length - 1));
    }
}

public static class Names
{
    static readonly string[] Males =
    {
        "Grub", "Tusk", "Mudlark", "Ashface", "Knuckles", "Bram", "Crow", "Stump", "Gristle", "Rook", "Moss", "Scab", "Flint", "Burr", "Hollow",
        "Bracken", "Cinder", "Drum", "Fang", "Gnaw", "Hatchet", "Jackdaw", "Kettle", "Limp", "Marrow", "Notch", "Oakum", "Pike", "Rattle", "Slate", "Thorn", "Wattle",
    };

    static readonly string[] Females =
    {
        "Thistle", "Ember", "Wren", "Nettle", "Ash", "Sorrel", "Briar", "Tansy", "Rue", "Hazel", "Fern", "Sedge",
        "Bramble", "Clover", "Damson", "Finch", "Gorse", "Heather", "Ivy", "Juniper", "Lark", "Magpie", "Nightshade", "Plum", "Quill", "Rowan", "Sage", "Teasel", "Vetch", "Willow", "Yarrow", "Sloe",
    };

    public static string Pick(bool female, HashSet<string> taken, int n)
    {
        var free = (female ? Females : Males).Where(x => !taken.Contains(x)).ToArray();
        return free.Length > 0 ? free[UnityEngine.Random.Range(0, free.Length)] : (female ? "Sister " : "Brother ") + n;
    }

    public const int Max = 20;

    // A name typed by a player: one short line, no markup.
    public static string Clean(string s)
    {
        if (s == null) return "";
        var t = new string(s.Where(c => !char.IsControl(c) && c is not ('<' or '>')).ToArray()).Trim();
        return t.Length > Max ? t.Substring(0, Max).Trim() : t;
    }
}
