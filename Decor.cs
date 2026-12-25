using UnityEngine;
using Object = UnityEngine.Object;

namespace Captives;

// What makes a building somebody's: rugs, stools and bowls at the huts, herbs drying over the wounded, what is being made
// on the workbench, and the skulls of the temple, whose eyes burn brighter the more the colony believes. Only for looks,
// only near the player, and every machine puts down its own.
static partial class Scenery
{
    // One of the game's own buildings (Recipe), an item, or a mesh of ours; where in the building, how it is turned (its
    // tilt, its yaw) and how big.
    readonly record struct Thing(int Recipe, int Item, string Mesh, Vector3 At, Vector3 Turn, float Size);

    static Thing Own(int recipe, float x, float y, float z, float yaw = 0, float size = 1, float tilt = 0) => new(recipe, 0, null, new Vector3(x, y, z), new Vector3(tilt, yaw, 0), size);
    static Thing Item(int item, float x, float y, float z, float yaw = 0, float tilt = 0, float size = 1) => new(0, item, null, new Vector3(x, y, z), new Vector3(tilt, yaw, 0), size);
    static Thing Of(string mesh, float x, float y, float z, float yaw = 0, float size = 1) => new(0, 0, mesh, new Vector3(x, y, z), new Vector3(0, yaw, 0), size);

    const int Lamp = 54, Chandelier = 24, Shrine = 89, Rug = 68;
    const string Bowl = "BowlMesh", Pot = "ShortPotMesh", Bucket = "bucket_low.002", Stool = "StoolAMesh", Seat = "StoolBMesh";
    public static readonly string[] Meshes = { Bowl, Pot, Bucket, Stool, Seat };

    // (More than one: no two huts next to each other are kept the same way.)
    static readonly Dictionary<Site, Thing[][]> Things = new()
    {
        [Site.Temple] = new[] { new[] { Own(Shrine, 0, 2.37f, -3, 0, 0.62f), Own(Chandelier, 0, 4.35f, -1.9f, 20), Own(Rug, 0, 2.37f, -1.2f), Own(Lamp, 1.5f, 4, 0.1f), Own(Lamp, -1.5f, 4, 0.1f) } },
        [Site.Workshop] = new[] { new[] { Own(Rug, 0.95f, 2, 0.15f, 12, 0.95f, -9), Own(Rug, -0.75f, 1.97f, 0.05f, 172, 0.95f, 9), Of(Seat, 1.95f, 0, -0.35f), Item(Design.Rope, 0.28f, 0.95f, -0.55f, 30), Own(Lamp, 1.2f, 2.06f, 1.2f) } },
        [Site.Infirmary] = new[]
        {
            new[]
            {
                Of(Bucket, 2, 0.05f, -0.45f, 40, 1.2f), Of(Pot, 0.76f, 0.05f, -0.55f, 0, 0.5f), Of(Bowl, -0.75f, 0.06f, -0.5f), Of(Bowl, -0.8f, 0.06f, 1.6f, 80), Item(Design.Cloth, 0.75f, 0.06f, 1.62f, 30), Item(Design.Cloth, 0.77f, 0.12f, 1.6f, 75),
                Item(452, -1.45f, 1.3f, -0.6f, 0, 180), Item(450, -1, 1.25f, -0.6f, 40, 180), Item(451, -0.55f, 1.22f, -0.6f, 0, 180), Item(465, 0.95f, 1.28f, -0.6f, 0, 180), Item(453, 1.3f, 1.32f, -0.6f, 70, 180), Own(Lamp, 0.75f, 1.78f, -0.1f),
            },
        },
        [Site.Kitchen] = new[]
        {
            new[] { Of(Bowl, 1.4f, 0.33f, 0.4f), Of(Bowl, 1.45f, 0.33f, -0.35f, 50), Of(Bowl, -1.42f, 0.33f, 0.1f), Of(Bowl, -1.2f, 0.01f, -0.75f, 20), Of(Stool, 0.9f, 0, -1.45f, 20), Of(Seat, -0.85f, 0, 1.5f), Of(Bucket, 0.8f, 0.01f, 0.8f, 0, 1.2f) },
        },
        [Site.Tower] = new[] { new[] { Own(Lamp, 0.35f, 4.1f, 0.35f, 0, 1.3f) } },
        [Site.Storehouse] = new[] { new[] { Own(Lamp, 1.15f, 2.02f, 1.2f), Of(Bucket, -2, 0, 0.75f, 30, 1.2f), Of(Bucket, 1.13f, 0.2f, 0.87f, 70, 1.05f) } },
        [Site.Tent] = new[]
        {
            new[] { Own(Rug, 0.1f, 0.03f, 1.85f, 14), Of(Bowl, 1.05f, 0.02f, 1.65f), Of(Stool, -1.35f, 0, 1.75f) },
            new[] { Of(Seat, 1.3f, 0, 1.75f, 30), Of(Bowl, 0.85f, 0.02f, 1.9f), Item(Design.Rope, -1.25f, 0.04f, 1.45f, 60), Of(Stool, -1.1f, 0, 2.15f, 70) },
            new[] { Own(Rug, -0.25f, 0.03f, 1.95f, 265), Of(Bucket, 1.45f, 0, 1.35f, 100, 1.2f), Item(Design.Bone, 1.05f, 0.03f, 1.85f, 30), Item(Design.Bone, 1.15f, 0.03f, 1.95f, 110) },
        },
        [Site.Hut] = new[]
        {
            new[] { Own(Rug, 0.3f, 0.04f, 2, 95), Of(Bowl, 1.2f, 0.02f, 1.95f), Of(Bowl, 1.45f, 0.02f, 2.1f, 40), Of(Seat, -1.6f, 0, 2.1f), Of(Stool, -0.9f, 0, 2.45f), Of(Bucket, 2.3f, 0, 1.7f, 0, 1.2f) },
            new[] { Own(Rug, -0.9f, 0.04f, 2.1f, 170), Own(Rug, 1.1f, 0.04f, 2, 20, 0.85f), Of(Stool, 2.2f, 0, 2.1f, 50), Item(Design.Rope, 2.35f, 0.04f, 1.6f, 15), Of(Bowl, 0.15f, 0.02f, 2.2f) },
        },
    };

    // ---- the game's own furniture ----

    static readonly Dictionary<int, GameObject> Copies = new();
    static readonly HashSet<string> Unseen = new() { "unitCube", "Cube", "Cylinder", "firePlanes", "Quad", "Sphere" };
    static Transform _shelf;
    static GameObject _eyes;
    // Where the skulls of the chandelier have their eyes.
    static readonly List<(Vector3 At, Quaternion Turn)> Sockets = new();

    // Something that burns, out of a skull's eyes.
    static bool Fiery(Transform t, Transform root)
    {
        for (; t && t != root; t = t.parent) if (t.name == "SkullFire") return true;
        return false;
    }

    // One of its buildings as something to look at: what is seen of it, simpler from further away, and nothing else.
    static GameObject Copy(int recipe, Transform parent)
    {
        if (!Copies.TryGetValue(recipe, out var from) || !from)
        {
            if (Buildings.Vanilla(recipe) is not { } built || !built) return null;
            if (!_shelf)
            {
                _shelf = new GameObject("CaptivesShelf") { hideFlags = HideFlags.HideAndDontSave }.transform;
                Object.DontDestroyOnLoad(_shelf.gameObject);
                _shelf.gameObject.SetActive(false);
            }
            Copies[recipe] = from = Strip(built.transform);
            from.transform.SetParent(_shelf, false);
            if (recipe == Lamp && !_eyes && built.transform.Find("Renderables/SkullFire") is { } fire && fire) _eyes = fire.gameObject;
            if (recipe == Chandelier && Sockets.Count == 0)
                foreach (var t in built.GetComponentsInChildren<Transform>(true))
                    if (t.name == "SkullFire") Sockets.Add((built.transform.InverseTransformPoint(t.position), Quaternion.Inverse(built.transform.rotation) * t.rotation));
        }
        return Object.Instantiate(from, parent);
    }

    static GameObject Strip(Transform built)
    {
        var top = new GameObject("CaptivesThing");
        var mine = new Dictionary<int, Renderer>();
        foreach (var f in built.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!f.sharedMesh || Unseen.Contains(f.sharedMesh.name) || f.GetComponent<MeshRenderer>() is not { } r || !r || !r.enabled || Fiery(f.transform, built)) continue;
            var go = Add(top.transform, f.sharedMesh, r.sharedMaterials, built.InverseTransformPoint(f.transform.position), Quaternion.Inverse(built.rotation) * f.transform.rotation, f.transform.lossyScale);
            var own = go.GetComponent<MeshRenderer>();
            if (own.bounds.size.sqrMagnitude < 0.45f * 0.45f) own.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mine[r.GetInstanceID()] = own;
        }
        var lods = new List<LOD>();
        if (built.GetComponent<LODGroup>() is { } g && g)
            foreach (var l in g.GetLODs())
            {
                var seen = l.renderers.Where(r => r && mine.ContainsKey(r.GetInstanceID())).Select(r => mine[r.GetInstanceID()]).ToArray();
                if (seen.Length > 0) lods.Add(new LOD(l.screenRelativeTransitionHeight, seen));
            }
        // (What belongs to none of its versions belongs to all of them.)
        var always = mine.Values.Where(r => !lods.Exists(l => l.renderers.Any(x => x && x.Pointer == r.Pointer))).ToArray();
        if (lods.Count == 0) lods.Add(new LOD(0.02f, always));
        else if (always.Length > 0) for (var i = 0; i < lods.Count; i++) lods[i] = new LOD(lods[i].screenRelativeTransitionHeight, lods[i].renderers.Concat(always).ToArray());
        var last = lods[^1];
        lods[^1] = new LOD(Mathf.Max(0.02f, Mathf.Min(last.screenRelativeTransitionHeight, lods.Count > 1 ? lods[^2].screenRelativeTransitionHeight * 0.9f : 1)), last.renderers);
        var group = top.AddComponent<LODGroup>();
        group.SetLODs(lods.ToArray());
        group.RecalculateBounds();
        return top;
    }

    // Fire in a skull's eyes; light: it lights the place up as well.
    static GameObject Glow(Transform parent, Vector3 at, Quaternion turn, bool light)
    {
        if (!_eyes) return null;
        var go = Object.Instantiate(_eyes, parent);
        go.name = "CaptivesEyes";
        go.transform.localPosition = at;
        go.transform.localRotation = turn;
        foreach (var s in go.GetComponentsInChildren<Sons.Ai.Vail.StimuliTypes.LightStimuli>(true)) Object.Destroy(s);
        foreach (var l in go.GetComponentsInChildren<Light>(true))
            if (light) l.shadows = LightShadows.None;
            else Object.Destroy(l.gameObject);
        go.SetActive(false);
        return go;
    }

    // ---- putting it there ----

    // Near enough to be seen, and not there yet (or it isn't up to date).
    static void Decorate(Town t, Vector3 eye)
    {
        foreach (var b in t.Built)
        {
            if (!b.Root || !b.Whole || b.Kind != Site.Workshop && !Things.ContainsKey(b.Kind) || (b.Pos - eye).sqrMagnitude > 75 * 75) continue;
            var key = HashCode.Combine(t.Id, t.Colour) | 1;
            if (b.Kind == Site.Workshop) foreach (var k in t.Keep) if (k.Value > 0) key = HashCode.Combine(key, k.Key) | 1;
            if (key == b.Decked) continue;
            b.Decked = key;
            Deck(t, b);
        }
    }

    static void Deck(Town t, Building b)
    {
        if (b.Decor) Object.Destroy(b.Decor);
        b.Lamps.Clear();
        b.Eyes.Clear();
        var root = new GameObject("CaptivesDecor").transform;
        b.Decor = root.gameObject;
        root.SetParent(b.Root, false);
        var sets = Things[b.Kind];
        // (By where it stands: the same on every machine and in every session.)
        foreach (var x in sets[(int)(Mathf.Abs(b.Pos.x) * 7 + Mathf.Abs(b.Pos.z) * 3) % sets.Length]) Todo.Enqueue((root, () => Put(b, root, x)));
        var dye = new[] { Fx.Dyed(Fx.Plain(t.Dye)) };
        if (b.Kind == Site.Workshop)
        {
            if (b.Whole.transform.Find("awning") is { } cloth && cloth && cloth.GetComponent<MeshRenderer>() is { } r && r) r.sharedMaterials = dye;
            // On the bench lies what is always kept ready here.
            var i = 0;
            foreach (var item in t.Keep.Where(k => k.Value > 0).Select(k => k.Key).OrderBy(k => k).Take(3).DefaultIfEmpty(474))
            {
                var at = new Vector3(-0.2f - 0.42f * i++, 0.95f, i % 2 == 0 ? -0.36f : -0.52f);
                Todo.Enqueue((root, () => Put(b, root, Item(item, at.x, at.y, at.z, item is 474 or 477 ? 96 : 20 + item % 50))));
            }
        }
        // (A shelf along the back wall, from post to post.)
        if (b.Kind == Site.Storehouse && Shapes.Has("LogHalfAMeshLOD0", out var half))
            Todo.Enqueue((root, () => Spare(Add(root, half.Mesh, half.Mats, new Vector3(0, ShelfY - 0.055f, ShelfZ - 0.01f), Quaternion.Euler(0, 90, 0), new Vector3(0.36f, 0.3f, 0.78f)), 0.012f)));
        if (b.Kind == Site.Tower)
            Todo.Enqueue((root, () => Spare(Add(root, Banner, dye, new Vector3(-0.45f, 4.15f, 0.28f), Quaternion.Euler(0, 13, 0), Vector3.one * 0.8f), 0.02f)));
    }

    static void Put(Building b, Transform root, Thing x)
    {
        var turn = Quaternion.Euler(x.Turn);
        if (x.Item > 0)
        {
            var m = Fx.Model(x.Item, x.Size, root);
            m.localPosition = x.At;
            m.localRotation = turn;
            Bare.Add((m.gameObject, Time.time + 1, 2));
            return;
        }
        GameObject go = null;
        if (x.Mesh != null)
        {
            if (Shapes.Has(x.Mesh, out var f)) Spare(go = Add(root, f.Mesh, f.Mats, x.At, turn, Vector3.one * x.Size), 0.012f);
            return;
        }
        if (!(go = Copy(x.Recipe, root))) return;
        var at = go.transform;
        at.localPosition = x.At;
        at.localRotation = turn;
        at.localScale = Vector3.one * x.Size;
        if (x.Recipe == Lamp && Glow(at, new Vector3(0, -0.38f, 0.09f), Quaternion.identity, true) is { } lamp) b.Lamps.Add(lamp);
        if (x.Recipe != Chandelier) return;
        if (!_eyes) Copy(Lamp, _shelf);
        foreach (var (socket, look) in Sockets) if (Glow(at, socket, look, b.Eyes.Count == 0) is { } eyes) b.Eyes.Add(eyes);
    }

    // The lamps burn from dusk till dawn. In the temple a skull more has fire in its eyes with every step of the colony's
    // faith, day and night.
    static void Lamps(Vector3 eye, bool dark)
    {
        foreach (var b in Buildings.All)
        {
            if (b.Lamps.Count == 0 && b.Eyes.Count == 0 || !b.Root) continue;
            var near = (b.Pos - eye).sqrMagnitude < 70 * 70;
            foreach (var l in b.Lamps) if (l && l.activeSelf != (near && dark)) l.SetActive(near && dark);
            if (b.Eyes.Count == 0) continue;
            var burn = near && b.Town is { } t ? Mathf.CeilToInt(b.Eyes.Count * Mathf.Clamp01(t.Faith / 90)) : 0;
            for (var i = 0; i < b.Eyes.Count; i++) if (b.Eyes[i] is { } e && e && e.activeSelf != i < burn) e.SetActive(i < burn);
        }
    }
}
