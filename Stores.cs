using Sons.Crafting.Structures;
using Sons.Inventory;
using UnityEngine;

namespace Captives;

// The storages you built: thralls fill them, build from them and eat from them.
public static partial class Camp
{
    // A storage and what it is for, asked the way the game asks when Kelvin brings something: one kind of item in a
    // fixed number, or meat and fish on the hooks of a drying rack.
    public sealed class Shelf
    {
        public StructureStorage Box;
        public InWorldLayoutItemGroup Group;
        public DryingRackScrewStructure Rack;
        // A colony's storehouse: it holds a bit of everything.
        public Building Barn;
        // Nobody gets to it: until when it is left alone.
        public float Off;
        public bool Gone => Barn != null ? !Barn.Root : !Box;
        // (Looked up now and then: they stay where they are, and there can be hundreds.)
        Vector3 _at;
        float _seen = -99;
        public bool Stale => Barn != null || Time.time - _seen > 5;
        public Vector3 Pos
        {
            get
            {
                if (Barn != null) return Barn.Door;
                if (Stale) (_seen, _at) = (Time.time, Box.transform.position);
                return _at;
            }
        }

        public bool Up => Barn != null ? Barn is { Up: true, Town: not null } : Box && Box.isActiveAndEnabled && Box._itemInstanceManager;
        public int Count(int id) => Barn != null ? Goods.Count(Barn.Town, id) : Box._itemInstanceManager.GetItemCount(id);

        // (A fish trap is no place to keep fish.)
        bool For(int id) => Group ? Group._itemId == id && !(id == 436 && Box.name == "FishLayoutGroup") : id is 433 or 436;

        public bool Room(int id) => Barn != null ? Goods.Room(Barn.Town, id) > 0 : For(id) && (Group ? Group.Sons_Ai_Vail_Inventory_IVailDropTarget_ItemNeededCount() : Rack.Sons_Ai_Vail_Inventory_IVailDropTarget_ItemNeededCount()) > 0;

        public bool Put(int id)
        {
            if (!Up || !Room(id)) return false;
            if (Barn != null) return Goods.Add(Barn.Town, id, 1) > 0;
            return Group ? Box._itemInstanceManager.TryAddItems(id, 1, false) : Rack.TryAddItem(new ItemInstance(id));
        }

        public bool Take(int id) => Up && Count(id) > 0 && (Barn != null ? Goods.Take(Barn.Town, id) : Box._itemInstanceManager.RemoveItems(id, 1, false) > 0);
    }

    // A storehouse went up.
    public static void Opened(Building b)
    {
        if (!Shelves.Exists(s => s.Barn == b)) Shelves.Add(new Shelf { Barn = b });
    }

    // Seen by the Awake hook: FindObjectsOfType costs ~130 ms with the game's ~2M objects.
    static readonly List<Shelf> Shelves = new();

    [HarmonyLib.HarmonyPatch(typeof(StructureStorage), nameof(StructureStorage.Awake))]
    static class StorageSeen
    {
        // Shelves, weapon racks, trophy mounts and what is cooking on a fire are the player's: thralls leave them alone.
        static void Postfix(StructureStorage __instance)
        {
            var s = new Shelf { Box = __instance, Group = __instance.GetComponent<InWorldLayoutItemGroup>() };
            if (!s.Group) s.Rack = __instance.GetComponent<DryingRackScrewStructure>();
            if (s.Group || s.Rack) Shelves.Add(s);
        }
    }

    // The nearest storage that will do.
    static Shelf Nearest(Vector3 at, float r, Func<Shelf, bool> fits)
    {
        Shelf best = null;
        var d = r * r;
        for (var i = Shelves.Count - 1; i >= 0; i--)
        {
            var s = Shelves[i];
            if (s.Stale && s.Gone) { Shelves.RemoveAt(i); continue; }
            var x = (s.Pos - at).sqrMagnitude;
            if (x >= d || Time.time < s.Off || !s.Up || !fits(s)) continue;
            d = x;
            best = s;
        }
        return best;
    }

    public static Shelf StorageWith(Vector3 at, float r, int[] items) => Nearest(at, r, s => { foreach (var id in items) if (s.Count(id) > 0) return true; return false; });

    // With room for one more of an item. Meat and fish hang on a drying rack, as long as there is a free hook.
    public static Shelf StorageFor(Vector3 at, float r, int id) => (id is 433 or 436 ? Nearest(at, r, s => s.Rack && s.Room(id)) : null) ?? Nearest(at, r, s => s.Room(id));

    public static bool TakeFrom(Shelf s, int[] items, out int item)
    {
        foreach (var id in items) if (s.Take(id)) { item = id; return true; }
        item = 0;
        return false;
    }

    // What a colony has put by of something: in its storehouse and in the storages you built inside its circle.
    public static int Kept(Town t, int item)
    {
        var n = Goods.Count(t, item);
        foreach (var s in Shelves) if (Of(s, t)) n += s.Count(item);
        return n;
    }

    static bool Of(Shelf s, Town t) => s.Barn == null && !(s.Stale && s.Gone) && s.Up && t.Has(s.Pos);

    // Takes up to so many of it out of there, the storehouse first; returns how many there were. (On the host.)
    public static int Spend(Town t, int item, int n)
    {
        var got = Mathf.Min(n, Goods.Count(t, item));
        if (got > 0) Goods.Take(t, item, got);
        foreach (var s in Shelves)
        {
            if (got >= n) break;
            if (Of(s, t)) while (got < n && s.Take(item)) got++;
        }
        return Mathf.Max(0, got);
    }

    // Spreads items over the storages around a place; returns what didn't fit.
    public static int Store(Vector3 at, float r, int id, int n)
    {
        while (n > 0 && StorageFor(at, r, id) is { } s && s.Put(id)) n--;
        return n;
    }
}
