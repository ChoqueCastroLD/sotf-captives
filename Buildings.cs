using System.Collections;
using System.IO.Compression;
using System.Text;
using Bolt;
using Endnight.Rendering;
using HarmonyLib;
using RedLoader;
using Sons.Crafting.Structures;
using Sons.Input;
using Sons.Weapon;
using SonsSdk;
using SonsSdk.Building;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Captives;

// A finished building of ours in the world.
public sealed class Building
{
    public Design D;
    public Transform Root;
    public Vector3 Pos;
    // The colony it stands in, if any.
    public Town Town;
    // A trough: what was put in it, by item.
    public readonly List<int> Food = new();
    public GameObject Whole;
    // Its beds are still to be made (the hides for them come from the caves, which may load later).
    public int Unmade;
    public int TellLeft = 3;
    public float TellAt, TellAgain;
    // What of it is lying there to be seen, and where in the trough.
    public readonly List<(int Item, int Spot, GameObject Go)> Served = new();
    // A storehouse: the heaps of what is kept in it, where each of them is and how many pieces it has.
    public readonly Dictionary<int, (Transform Heap, Vector3 At, int N)> Stock = new();
    // A grave's earth (and whose), a kitchen's fire.
    public GameObject Grave, Fire;
    public int Shown = -2;
    // What makes it somebody's, and what of that burns: the lamps at night, the skulls of the temple with its faith.
    public GameObject Decor;
    public int Decked;
    public readonly List<GameObject> Lamps = new(), Eyes = new();

    public Site Kind => D.Kind;
    public bool Up => Root;
    // (Host.) How much of it is still standing.
    ScrewStructureDestruction _walls;
    ScrewStructureDestruction Walls => _walls ? _walls : Root ? _walls = Root.GetComponent<ScrewStructureDestruction>() : null;
    public bool Hurt => Walls is { } w && w && w._currentHp < w._structureHp - 1;
    public void Repair(float part) { if (Walls is { } w && w) w._currentHp = Mathf.Min(w._structureHp, w._currentHp + (int)(w._structureHp * part)); }
    // (Somebody may still be on the way to it when it is torn down.)
    Quaternion _turn = Quaternion.identity;
    public Vector3 At(Vector3 p)
    {
        if (!Root) return Pos + _turn * p;
        _turn = Root.rotation;
        return Root.TransformPoint(p);
    }
    public Vector3 Top => Pos + Vector3.up * (D.Mid.y + D.Size.y / 2);
    // A place at it for the n-th one to stand.
    public Vector3 Round(int n) => D.Round.Length == 0 ? At(new Vector3(0, 0, D.Mid.z + D.Size.z / 2 + 0.6f)) : At(D.Round[((n % D.Round.Length) + D.Round.Length) % D.Round.Length]);
    public Vector3 Door => At(new Vector3(0, 0, D.Mid.z + D.Size.z / 2 + 0.7f));
}

// The colony's buildings as the game knows them: blueprints in the book, built stick by stick by players or thralls,
// kept with the save, seen by everyone.
public static class Buildings
{
    public static readonly List<Building> All = new();
    static ScrewStructureRegistration[] _regs;
    static GameObject _holder, _grass;
    static readonly List<Il2CppSystem.Object> Kept = new();
    static readonly List<(Material Mine, string Mesh, int Sub)> Later = new();

    static StructureRecipe Recipe(Design d) => CustomBlueprintManager.GetProcessedRecipes().FirstOrDefault(r => r._id == d.Recipe);
    static StructureRecipe Vanilla(StructureCraftingSystem sys, int id) => sys._recipeDatabase.TryGetRecipeById(id, out var r) && r && r._builtPrefab ? r : null;
    public static bool Ours(int recipe) => Design.Of(recipe) != null;
    // One of the game's own, as it stands when it is finished.
    public static GameObject Vanilla(int id) => StructureCraftingSystem.TryGetInstance(out var sys) ? Vanilla(sys, id)?._builtPrefab : null;
    // Where this is, no grass is drawn.
    public static GameObject Grass => _grass;

    // ---- registering ----

    public static void Register()
    {
        try
        {
            if (!StructureCraftingSystem.TryGetInstance(out var sys)) return;
            AccessTools.Method(typeof(CustomBlueprintManager), "InitializePrefabs")?.Invoke(null, null);
            foreach (var n in new[] { "RockVariation0", "RockVariation2", "RockVariation5" }) Shapes.Borrow(n, Vanilla(sys, 21)?._builtPrefab);
            Shapes.Borrow("BranchABMesh", Vanilla(sys, 40)?._builtPrefab);
            Shapes.Borrow("DirtPileAMeshLOD2", Vanilla(sys, 40)?._builtPrefab);
            Shapes.Borrow("LogAMeshLOD0", Vanilla(sys, 47)?._builtPrefab);
            Shapes.Borrow("BowlMesh", Vanilla(sys, 106)?._builtPrefab);
            foreach (var n in new[] { "LogHalfAMeshLOD0", "LogPlankHalfAMesh_LOD0" }) Shapes.Borrow(n, Vanilla(sys, 48)?._builtPrefab);
            Scenery.Borrow(Vanilla(sys, 53)?._builtPrefab);
            if (!_grass) _grass = Vanilla(sys, 56)?._builtPrefab.transform.Find("GrassRemover")?.gameObject;
            if (_regs == null)
            {
                Awning();
                Trough(sys);
                Gather();
                _regs = Design.All.Select(d => new ScrewStructureRegistration(Model(d), d.Recipe, d.Prefab + "Recipe")).ToArray();
                CustomBlueprintManager.OnCraftingNodeCreated.Subscribe(OnNode);
            }
            for (var i = 0; i < _regs.Length; i++)
            {
                var d = Design.All[i];
                CustomBlueprintManager.SetupObjectAsCraftingNode(_regs[i]);
                if (Recipe(d) is not { } r) continue;
                Finish(r, d);
                Hide(_regs[i].prefab, r._structureNodePrefab, r._builtPrefab);
            }
            if (!Camp.Ds) Book();
        }
        catch (Exception e) { Captives.Once(e); }
    }

    static bool Gather() => Shapes.Gather(Design.All.SelectMany(d => d.Pieces.Concat(d.Far).Concat(d.Farther)).Select(p => p.Mesh).Where(m => !Shapes.Elsewhere(m)).ToHashSet());

    static IEnumerable<string> Extras => Design.All.SelectMany(d => d.Pieces).Select(p => p.Mesh).Concat(Scenery.Meshes).Distinct();

    // The workshop's cloth: tied to its four posts, a little of it hanging over at the front.
    static void Awning()
    {
        if (Shapes.Found.ContainsKey("awning")) return;
        const int nx = 14, nz = 12;
        var v = new List<Vector3>();
        var uv = new List<Vector2>();
        var t = new List<int>();
        for (var z = 0; z <= nz; z++)
            for (var x = 0; x <= nx; x++)
            {
                float a = x / (float)nx, b = z / (float)nz;
                var sag = 0.2f * Mathf.Sin(a * Mathf.PI) * Mathf.Sin(Mathf.Min(1, b / 0.86f) * Mathf.PI);
                var over = Mathf.Max(0, b - 0.86f);
                v.Add(new Vector3(Mathf.Lerp(-1.86f, 1.86f, a) * (1 - 0.03f * Mathf.Sin(b * Mathf.PI)), Mathf.Lerp(1.83f, 2.2f, Mathf.Min(1, b / 0.86f)) - sag - over * 2.1f - 0.03f * Mathf.Abs(Mathf.Sin(a * 17)) * (b > 0.95f ? 2.5f : 0.4f), Mathf.Lerp(-1.32f, 1.34f, b)));
                uv.Add(new Vector2(a * 3.7f, b * 3));
            }
        for (var z = 0; z < nz; z++)
            for (var x = 0; x < nx; x++)
            {
                var i = z * (nx + 1) + x;
                t.AddRange(new[] { i, i + nx + 1, i + 1, i + 1, i + nx + 1, i + nx + 2 });
            }
        var m = new Mesh { name = "awning", hideFlags = HideFlags.HideAndDontSave };
        m.vertices = v.ToArray();
        m.uv = uv.ToArray();
        m.triangles = t.ToArray();
        m.RecalculateNormals();
        m.RecalculateTangents();
        m.RecalculateBounds();
        Shapes.Found["awning"] = (m, new[] { Camp.Ds ? null : Fx.Dyed(new Color(0.62f, 0.55f, 0.44f)) });
    }

    // The world is up: whatever wasn't loaded yet when the blueprints were made is filled in now.
    public static void Settle()
    {
        if (_regs == null) Register();
        if (_regs == null) return;
        var huts = Gather();
        if (!huts) RLog.Warning("[Captives] some of the island's huts were not found: a building may look incomplete");
        if (!Camp.Ds) Shapes.Fetch(Extras);
        Scenery.Prepare();
        foreach (var (mine, mesh, sub) in Later)
            if (mine && Shapes.Has(mesh, out var f) && f.Mats.Length > sub && f.Mats[sub]) { mine.shader = f.Mats[sub].shader; mine.CopyPropertiesFromMaterial(f.Mats[sub]); }
            else if (!Shapes.Has(mesh, out _)) RLog.Msg($"[Captives] {mesh} isn't loaded: a building will look incomplete");
        Later.Clear();
        if (huts) Shapes.Prepare();
    }

    static Material[] Materials(Design d)
    {
        if (d.Mats.Count > 0) return d.Mats.ToArray();
        foreach (var p in d.Pieces)
        {
            if (Shapes.Has(p.Mesh, out var f)) { foreach (var m in f.Mats) if (m && !d.Mats.Contains(m)) d.Mats.Add(m); }
            else if (!Camp.Ds)
            {
                var m = new Material(Shader.Find("HDRP/Lit")) { name = "Captives" + p.Mesh, hideFlags = HideFlags.HideAndDontSave };
                Later.Add((m, p.Mesh, 0));
                d.Mats.Add(m);
            }
        }
        return d.Mats.ToArray();
    }

    // One part for each thing you add. Their shapes come later (Shapes.Prepare): everybody shares the same meshes, so
    // blueprints already standing get theirs too.
    static GameObject Model(Design d)
    {
        var root = new GameObject(d.Prefab);
        var body = new GameObject("Body").transform;
        body.SetParent(root.transform, false);
        var mats = Materials(d);
        d.Parts = new Mesh[d.Units];
        var i = 0;
        foreach (var need in d.Needs)
            for (var k = 0; k < need.Count; k++, i++)
            {
                var m = d.Parts[i] = new Mesh { name = d.Prefab + "P" + i, hideFlags = HideFlags.HideAndDontSave };
                m.bounds = new Bounds(d.Mid, d.Size);
                var go = new GameObject("P" + i) { layer = Prop };
                go.transform.SetParent(body, false);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                go.AddComponent<MeshRenderer>().sharedMaterials = mats;
                var ing = go.AddComponent<StructureCraftingNodeIngredient>();
                ing.OnValidate();
                ing._itemId = need.Item;
                ing._requiresAllPreviousIngredients = true;
            }
        root.DontDestroyOnLoad().HideAndDontSave();
        return root;
    }

    const int Prop = 21, Blocker = 25;

    // What the game keeps of the finished building: its box (what a hit on it lands on) and how much it takes.
    static void Finish(StructureRecipe r, Design d)
    {
        r._alignToSurface = d.Leans;
        r._maxDistanceMultiplier = d.Reach;
        // (In English: the SDK makes the key for its translations out of it. Label puts the player's word there.)
        r._displayName = d.Title;
        var built = r._builtPrefab;
        Pin(built);
        if (built.GetComponent<BoxCollider>() is { } box && box)
        {
            var low = d.Kind is Site.Altar or Site.Stake ? d.Solid[0].Size.y : 0.12f;
            box.center = new Vector3(d.Mid.x, low / 2, d.Mid.z);
            box.size = d.Kind is Site.Altar or Site.Stake ? new Vector3(0.3f, low, 0.3f) : d.Kind == Site.Tower ? new Vector3(0.3f, 0.12f, 0.3f) : new Vector3(d.Size.x * 0.9f, low, d.Size.z * 0.9f);
        }
        if (built.GetComponent<ScrewStructureDestruction>() is { } x && x)
        {
            x._structureHp = x._currentHp = (int)d.Hp;
            x._impactParticleType = Sons.VFX.ParticleTypes.HitWood;
        }
    }

    static void Pin(GameObject go)
    {
        if (go.GetComponent<UnityUtils.PrefabComponentEnabler>() is { } e && e.ComponentsToEnable.Get() is { } list && !Kept.Exists(k => k.Pointer == list.Pointer)) Kept.Add(list);
    }

    // The SDK leaves its templates standing at the world's origin, where the ending is staged: ours wait switched off.
    static void Hide(params GameObject[] objects)
    {
        if (!_holder)
        {
            _holder = new GameObject("CaptivesTemplates") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(_holder);
            _holder.SetActive(false);
        }
        foreach (var go in objects)
        {
            if (!go) continue;
            // (A copy inherits the flag that keeps them through a change of scene: what was built from them would outlive its
            // world and stand in the next one that is loaded, too.)
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = HideFlags.None;
            if (!go.transform.parent && go.transform.position.sqrMagnitude < 1) go.transform.SetParent(_holder.transform, false);
        }
    }

    static void OnNode(StructureCraftingNode node)
    {
        if (!node._recipe || Design.Of(node._recipe._id) is not { } d) return;
        Pin(node.gameObject);
        foreach (var r in node.GetComponentsInChildren<MeshRenderer>(true)) r.gameObject.AddComponent<StructureGhostSwapper>().Enable(false);
        if (node.GetComponent<BoxCollider>() is not { } box || !box) return;
        box.center = d.Mid;
        box.size = d.Size;
        if (node.transform.Find("StructureInteractionObjects/UiLocator") is { } at && at) at.localPosition = new Vector3(d.Mid.x, Mathf.Min(1.3f, d.Mid.y), d.Mid.z);
    }

    // The trough is a model of our own, drawn with the game's log and plank textures.
    static void Trough(StructureCraftingSystem sys)
    {
        if (Shapes.Found.ContainsKey("trough")) return;
        var mats = new Dictionary<string, Material>();
        foreach (var id in new[] { 47, 52, 113, 104 })
            if (Vanilla(sys, id) is { } r)
                foreach (var mr in r._builtPrefab.GetComponentsInChildren<MeshRenderer>(true)) foreach (var m in mr.sharedMaterials) if (m) mats.TryAdd(m.name, m);
        using var s = typeof(Buildings).Assembly.GetManifestResourceStream("Captives.trough.bin");
        using var gz = new GZipStream(s, CompressionMode.Decompress);
        using var ms = new MemoryStream();
        gz.CopyTo(ms);
        ms.Position = 0;
        using var b = new BinaryReader(ms);
        if (Encoding.ASCII.GetString(b.ReadBytes(4)) != "CPM1") return;
        Vector3 V() => new(b.ReadSingle(), b.ReadSingle(), b.ReadSingle());
        V();
        var parts = b.ReadInt32();
        List<Vector3> v = new(), n = new();
        List<Vector2> u = new();
        List<int[]> tris = new();
        List<Material> own = new();
        for (var p = 0; p < parts; p++)
        {
            var name = Encoding.UTF8.GetString(b.ReadBytes(b.ReadInt32()));
            own.Add(mats.GetValueOrDefault(name));
            var c = b.ReadInt32();
            var at = v.Count;
            for (var i = 0; i < c; i++) v.Add(V());
            for (var i = 0; i < c; i++) n.Add(V());
            for (var i = 0; i < c; i++) u.Add(new Vector2(b.ReadSingle(), b.ReadSingle()));
            tris.Add(Enumerable.Range(0, b.ReadInt32()).Select(_ => b.ReadInt32() + at).ToArray());
        }
        var mesh = new Mesh { name = "trough", hideFlags = HideFlags.HideAndDontSave };
        mesh.vertices = v.ToArray();
        mesh.normals = n.ToArray();
        mesh.uv = u.ToArray();
        mesh.subMeshCount = tris.Count;
        for (var i = 0; i < tris.Count; i++) mesh.SetTriangles(tris[i], i);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        Shapes.Found["trough"] = (mesh, own.ToArray());
    }

    // ---- the book ----

    const string PageTitle = "BLUEPRINT_PAGE_CAPTIVES_COLONY";
    static readonly Texture2D[] Pages = new Texture2D[6];
    // Two to a page, in the order you will want them.
    static readonly (Site, Site)[] Spread = { (Site.Altar, Site.Tent), (Site.Trough, Site.Stake), (Site.Hut, Site.Infirmary), (Site.Storehouse, Site.Kitchen), (Site.Workshop, Site.Grave), (Site.Temple, Site.Tower) };

    static void Book()
    {
        var pages = ItemTools.GetHeldPrefab(ItemTools.Identifiers.BlueprintBook).GetComponent<BlueprintBookController>()._pages._pages;
        for (var k = 0; k < Spread.Length; k++)
        {
            StructureRecipe a = Recipe(Design.All[(int)Spread[k].Item1]), b = Recipe(Design.All[(int)Spread[k].Item2]);
            if (!a || !b) continue;
            var found = false;
            for (var i = 0; i < pages.Count && !found; i++) found = pages[i]._topRecipe == a;
            if (!found)
            {
                if (!Pages[k])
                {
                    Pages[k] = AssetLoaders.LoadTextureFromAssembly(typeof(Buildings).Assembly, $"Assets.{Spread[k].Item1}.png");
                    Pages[k].hideFlags = HideFlags.HideAndDontSave;
                    // (Readable with low texture quality, too.)
                    Pages[k].ignoreMipmapLimit = true;
                }
                CustomBlueprintManager.CreateBookPage(a, b, Pages[k]);
                pages[pages.Count - 1]._pageTitleLocalizationId = PageTitle;
            }
        }
        Label();
    }

    public static bool Page(Sons.Crafting.BlueprintBookPageData p) => p != null && p._topRecipe && Ours(p._topRecipe._id);

    // What the book calls them, in the language of the game.
    public static void Label()
    {
        if (Camp.Ds) return;
        LocalizationTools.ItemsTable.AddEntry(PageTitle, Lang.Tr("Colony"));
        foreach (var d in Design.All)
        {
            if (Recipe(d) is not { } r || !r) continue;
            r._displayName = Lang.Tr(d.Title);
            if (!string.IsNullOrEmpty(r._localizationId)) LocalizationTools.ItemsTable.AddEntry(r._localizationId, r._displayName);
        }
    }

    // ---- where they come into the world ----

    [HarmonyPatch(typeof(ScrewStructureManager), "Sons_Save_ISaveGameSerializer_Sons_Crafting_Structures_ScrewStructureManager_ScrewStructuresData__OnDeserialize")]
    static class OnLoadStructures
    {
        static void Prefix() => Register();
    }

    [HarmonyPatch(typeof(PrefabDatabase), nameof(PrefabDatabase.Find))]
    static class OnFind
    {
        static void Prefix(PrefabId id)
        {
            if (_regs == null && id.Value >= Design.All[0].Recipe - 1 && id.Value <= Design.All[^1].Recipe) Register();
        }
    }

    [HarmonyPatch(typeof(ScrewStructureDestruction), nameof(ScrewStructureDestruction.Awake))]
    static class OnBuilt
    {
        static void Postfix(ScrewStructureDestruction __instance)
        {
            var name = __instance.gameObject.name;
            if (!name.StartsWith("CaptivesSite") || name.Contains("CraftingNode")) return;
            var n = 0;
            for (var i = "CaptivesSite".Length; i < name.Length && char.IsDigit(name[i]); i++) n = n * 10 + name[i] - '0';
            if (n < Design.All.Length) Track(__instance.transform, Design.All[n]).RunCoro();
        }
    }

    static IEnumerator Track(Transform root, Design d)
    {
        yield return null;
        if (!root || root.gameObject.scene.name == "DontDestroyOnLoad" && !(root.GetComponent<BoltEntity>() is { } e && e.isAttached) || All.Exists(b => b.Root == root)) yield break;
        // (While a save loads, the villages may not be there yet.)
        for (var i = 0; i < 600 && root && !Camp.Ds && !Gather(); i++) yield return null;
        for (var i = 0; i < 20 && root && !Camp.Ds && !Shapes.Fetch(d.Pieces.Select(p => p.Mesh)); i++) yield return new WaitForSeconds(1);
        if (!root) yield break;
        var x = new Building { D = d, Root = root, Pos = root.position };
        All.Add(x);
        Restock(x);
        if (d.Kind == Site.Storehouse) Camp.Opened(x);
        try
        {
            if (!Camp.Ds) Dress(x);
            Fence(x);
            if (d.Kind == Site.Tower && !Camp.Ds) Climb(x);
            Towns.Raised(x);
            if (x.Food.Count > 0) Scenery.Serve(x);
            if (d.Kind == Site.Grave) Scenery.Bury(x);
            if (d.Kind == Site.Storehouse && x.Town is { } t) Scenery.Heaps(t);
        }
        catch (Exception y) { Captives.Once(y); }
    }

    static GameObject _climb;

    // The game's own climbing rope, over the edge of the watchtower's floor. (It finds the ground by itself.)
    static void Climb(Building b)
    {
        if (!_climb)
            foreach (var a in Resources.FindObjectsOfTypeAll<activateClimb>())
                if (a.transform.parent is { } up && up && up.parent && up.parent.name == "ClimbRopeElement") { _climb = up.gameObject; break; }
        if (!_climb) return;
        var rope = Object.Instantiate(_climb, b.Root);
        rope.name = "ClimbRope";
        rope.transform.localPosition = new Vector3(-0.38f, 4.4f, 0.05f);
        rope.transform.localRotation = Quaternion.Euler(0, 13.5f, 0);
    }

    // What lay in it when the game was saved.
    static void Restock(Building b)
    {
        var k = b.Kind != Site.Trough ? -1 : Stock.FindIndex(s => (new Vector3(s[0], s[1], s[2]) - b.Pos).sqrMagnitude < 0.64f);
        if (k < 0) return;
        b.Food.Clear();
        b.Food.AddRange(Stock[k].Skip(3).Select(f => (int)f));
        Stock.RemoveAt(k);
        b.TellLeft = 3;
        Scenery.Serve(b);
    }

    // The finished look: the island's own hut in one piece, with its simpler versions for further away.
    static void Dress(Building b)
    {
        var d = b.D;
        foreach (var r in b.Root.GetComponentsInChildren<MeshRenderer>(true)) if (r.name.StartsWith("P")) r.enabled = false;
        var whole = b.Whole = new GameObject("Whole");
        whole.transform.SetParent(b.Root, false);
        Renderer[] Add(Piece[] pieces) => pieces.Select(p =>
        {
            if (!Shapes.Has(p.Mesh, out var f)) return null;
            var go = new GameObject(p.Mesh) { layer = Prop };
            var t = go.transform;
            t.SetParent(whole.transform, false);
            t.localPosition = p.At;
            t.localRotation = Quaternion.Euler(p.Turn);
            t.localScale = p.Size;
            go.AddComponent<MeshFilter>().sharedMesh = f.Mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = f.Mats;
            return (Renderer)r;
        }).Where(r => r).ToArray();
        var lods = new List<LOD>();
        if (d.Far.Length > 0)
        {
            lods.Add(new LOD(0.22f, Add(d.Pieces)));
            lods.Add(new LOD(0.08f, Add(d.Far)));
            lods.Add(new LOD(0.012f, Add(d.Farther)));
        }
        else lods.Add(new LOD(0.015f, Add(d.Pieces)));
        var g = whole.AddComponent<LODGroup>();
        g.SetLODs(lods.ToArray());
        g.RecalculateBounds();
        b.Unmade = d.Beds.Length > 0 ? 40 : 0;
        Make(b);
        if (_grass)
        {
            var c = Object.Instantiate(_grass, b.Root);
            c.transform.localPosition = new Vector3(d.Mid.x, 0, d.Mid.z);
            c.transform.localScale = new Vector3(d.Size.x + 0.4f, 1, d.Size.z + 0.4f);
        }
    }

    static readonly string[] Hides = { "CannibalBeddingAMesh", "CannibalBeddingEMesh", "CannibalBeddingDMesh", "CannibalBeddingBMesh" };

    // A hide to sleep on in every bed. (Too small to be seen from where the simpler huts are shown.)
    static void Make(Building b)
    {
        if (b.Unmade <= 0 || !b.Whole) return;
        b.Unmade--;
        foreach (var h in Hides) if (!Shapes.Fetch(h, out _)) return;
        b.Unmade = 0;
        var beds = b.D.Beds;
        var wide = beds.Length < 2 ? 1.3f : 1.12f * Enumerable.Range(1, beds.Length - 1).Min(i => (beds[i].At - beds[i - 1].At).magnitude);
        var made = new List<Renderer>();
        for (var i = 0; i < beds.Length; i++)
        {
            Shapes.Fetch(Hides[(i + (int)Mathf.Abs(b.Pos.x)) % Hides.Length], out var f);
            var size = f.Mesh.bounds.size;
            var go = new GameObject("Bedding") { layer = Prop };
            var t = go.transform;
            t.SetParent(b.Whole.transform, false);
            var way = Quaternion.Euler(0, beds[i].Yaw + (i * 37 % 13 - 6), 0);
            t.localRotation = way;
            t.localScale = new Vector3(Mathf.Min(1.1f, wide / size.x), 0.9f, Mathf.Min(1, 2.05f / size.z));
            // (On the floor boards, not between them.)
            t.localPosition = beds[i].At + Quaternion.Euler(0, beds[i].Yaw, 0) * Vector3.back * 0.88f + Vector3.up * (b.Kind == Site.Tent ? 0.03f : 0.06f);
            go.AddComponent<MeshFilter>().sharedMesh = f.Mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = f.Mats;
            made.Add(r);
        }
        if (b.Whole.GetComponent<LODGroup>() is not { } g || !g) return;
        var l = g.GetLODs();
        l[0].renderers = l[0].renderers.Concat(made).ToArray();
        g.SetLODs(l);
    }

    // What is solid about it, and the ground its people walk around.
    static void Fence(Building b)
    {
        foreach (var (bodies, at, turn, size) in b.D.Solid)
        {
            var go = new GameObject("Solid") { layer = bodies ? Blocker : Prop };
            go.transform.SetParent(b.Root, false);
            go.transform.localPosition = at;
            go.transform.localRotation = Quaternion.Euler(turn);
            go.AddComponent<BoxCollider>().size = size;
        }
        // Taking it apart (C) and blows only find the building's own box, on the ground between the posts of a watchtower:
        // out of reach, or under water. Its posts count, too.
        if (b.Kind == Site.Tower)
            foreach (var (_, at, _, size) in b.D.Solid)
            {
                if (size.y < 4.2f || at.y > 3) continue;
                var post = b.Root.gameObject.AddComponent<BoxCollider>();
                post.center = new Vector3(at.x, 1.3f, at.z);
                post.size = new Vector3(0.36f, 2.7f, 0.36f);
            }
        if (!Camp.Host) return;
        foreach (var (at, x, z, high) in b.D.Cuts)
        {
            var go = new GameObject("Cut");
            go.transform.SetParent(b.Root, false);
            go.transform.localPosition = at;
            var cut = go.AddComponent<Pathfinding.NavmeshCut>();
            // (The game keeps its actors two metres away from everything built. In a village that would close every street;
            // much closer, and they cut the corners and climb over it.)
            cut.radiusExpansionMode = Pathfinding.NavmeshCut.RadiusExpansionMode.DontExpand;
            cut.type = Pathfinding.NavmeshCut.MeshType.Rectangle;
            cut.rectangleSize = new Vector2(x + 2.6f, z + 2.6f);
            cut.height = high * 2;
            cut.useRotationAndScale = true;
        }
    }

    // It comes apart the way it was put together: every stick for itself.
    [HarmonyPatch(typeof(ScrewStructureDestruction), nameof(ScrewStructureDestruction.BreakRenderersFX))]
    static class OnBreak
    {
        static void Prefix(ScrewStructureDestruction __instance)
        {
            try
            {
                if (!Shapes.Ready || All.Find(x => x.Root == __instance.transform) is not { } b || !b.Whole) return;
                Object.DestroyImmediate(b.Whole);
                if (b.Decor) Object.Destroy(b.Decor);
                foreach (var r in b.Root.GetComponentsInChildren<MeshRenderer>(true)) if (r.name.StartsWith("P")) r.enabled = true;
            }
            catch (Exception e) { Captives.Once(e); }
        }
    }

    // ---- the heart of a colony ----

    // The altar of a colony can't be harmed, carried off or taken apart: not by blows, creatures or explosions, and not by
    // any player. It goes when its founder ends the colony there, or when the owner of the server does.
    public static bool Sacred(Component c)
    {
        if (Towns.All.Count == 0 || !c || c.GetComponentInParent<ScrewStructureDestruction>() is not { } d || !d) return false;
        var root = d.transform;
        if (!root.name.StartsWith(Design.All[(int)Site.Altar].Prefab)) return false;
        var at = root.position;
        foreach (var t in Towns.All) if ((t.Pos - at).sqrMagnitude < 2.25f) return true;
        return false;
    }

    static bool Spared(Component c)
    {
        try { return Sacred(c); }
        catch (Exception e) { Captives.Once(e); return false; }
    }

    [HarmonyPatch(typeof(ScrewStructureDestruction), nameof(ScrewStructureDestruction.ProcessImpact))]
    static class OnImpact
    {
        static bool Prefix(ScrewStructureDestruction __instance) => !Spared(__instance);
    }

    // Any blow takes one off a building, whoever deals it. A player who means to be rid of one of ours gets there in as
    // many swings as with a few pieces of the game's own furniture.
    const int Swings = 15;

    static void Heavier(ScrewStructureDestruction d, bool player, out int was)
    {
        was = -1;
        try
        {
            if (!player || !d || !d.gameObject.name.StartsWith("CaptivesSite")) return;
            was = d._basicHitDamage;
            d._basicHitDamage = Mathf.Max(was, Mathf.CeilToInt(d._structureHp / (float)Swings));
        }
        catch (Exception e) { Captives.Once(e); }
    }

    [HarmonyPatch(typeof(ScrewStructureDestruction), nameof(ScrewStructureDestruction.IImpactReceiver_OnImpact))]
    static class OnBlow
    {
        static void Prefix(ScrewStructureDestruction __instance, IImpactSender sender, out int __state) =>
            Heavier(__instance, !Camp.Ds && sender?.TryCast<Component>() is { } c && c && TheForest.Utils.LocalPlayer.Transform is { } me && me && c.transform.IsChildOf(me.root), out __state);
        static void Postfix(ScrewStructureDestruction __instance, int __state) { if (__state >= 0 && __instance) __instance._basicHitDamage = __state; }
    }

    // (Another player's, as their game tells the host.)
    [HarmonyPatch(typeof(ScrewStructureDestruction), nameof(ScrewStructureDestruction.ReceivedImpactFromClient))]
    static class OnTheirBlow
    {
        static void Prefix(ScrewStructureDestruction __instance, out int __state) => Heavier(__instance, true, out __state);
        static void Postfix(ScrewStructureDestruction __instance, int __state) { if (__state >= 0 && __instance) __instance._basicHitDamage = __state; }
    }

    // (What it stands on is gone, what it leans on fell: whatever else could bring it down.)
    [HarmonyPatch(typeof(ScrewStructureDestruction), nameof(ScrewStructureDestruction.DestroyStructure))]
    static class OnRuin
    {
        static bool Prefix(ScrewStructureDestruction __instance) => !Spared(__instance);
    }

    [HarmonyPatch(typeof(Construction.PlayerRelocateScrewStructureAction), nameof(Construction.PlayerRelocateScrewStructureAction.CanBeDismantled))]
    static class OnTakeApart
    {
        static void Postfix(IScrewStructure structure, ref bool __result)
        {
            if (__result && structure != null && Spared(structure.TryCast<Component>())) __result = false;
        }
    }

    // (And what another player's game asks for.)
    [HarmonyPatch(typeof(Construction.Multiplayer.FreeFormSystemNetworkProxyServer), nameof(Construction.Multiplayer.FreeFormSystemNetworkProxyServer.OnEvent), typeof(DismantleScrewStructure))]
    static class OnTakenApart
    {
        static bool Prefix(DismantleScrewStructure dismantleEvent) => dismantleEvent == null || !Spared(dismantleEvent.TargetStructure);
    }

    // On purpose, once its colony is no more: it comes apart like anything else.
    public static void Raze(Building b)
    {
        if (b is { Up: true } && b.Root.GetComponent<ScrewStructureDestruction>() is { } d && d) d.DestroyStructure();
    }

    // ---- unfinished ones ----

    // The game brings back what was finished, not a blueprint of ours that was still being built: those are kept here.
    sealed class Started
    {
        public Design D;
        public Vector3 Pos;
        public Quaternion Turn;
        public int Added;
        public float At = -1;
        public StructureCraftingNode Node;
    }

    static readonly List<Started> Begun = new();
    static readonly List<(StructureCraftingNode Node, float At)> Fresh = new();

    [HarmonyPatch(typeof(StructureCraftingNode), nameof(StructureCraftingNode.Start))]
    static class OnPlaced
    {
        static void Postfix(StructureCraftingNode __instance)
        {
            if (__instance._recipe && Ours(__instance._recipe._id) && __instance.gameObject.scene.IsValid() && __instance.transform.position != Vector3.zero) Fresh.Add((__instance, Time.time));
        }
    }

    // (A node is announced before it is moved into place: matched a frame later.)
    static void Link()
    {
        for (var i = Fresh.Count - 1; i >= 0; i--)
        {
            var (node, at) = Fresh[i];
            if (!node) { Fresh.RemoveAt(i); continue; }
            if (Time.time - at < 0.1f) continue;
            Fresh.RemoveAt(i);
            Shapes.Prepare();
            var d = Design.Of(node._recipe._id);
            var p = node.transform.position;
            var s = Begun.Find(x => x.D == d && (x.Pos - p).sqrMagnitude < 0.25f);
            if (s == null) Begun.Add(s = new Started { D = d, Pos = p, Turn = node.transform.rotation });
            s.Node = node;
            s.At = -1;
            if (Camp.Host) for (var n = node.CountAddedIngredients(); n < s.Added; n++) if (!node.TryAddIngredient(node.GetNextRequiredIngredientId(), 1, false)) break;
        }
    }

    public static List<float[]> Unfinished()
    {
        var l = new List<float[]>();
        foreach (var s in Begun)
        {
            if (!s.Node && s.At < 0) continue;
            var n = s.Node ? s.Node.CountAddedIngredients() : s.Added;
            l.Add(new[] { (float)s.D.Kind, s.Pos.x, s.Pos.y, s.Pos.z, s.Turn.x, s.Turn.y, s.Turn.z, s.Turn.w, n });
        }
        return l;
    }

    static void Resume(List<float[]> saved)
    {
        if (saved == null) return;
        foreach (var f in saved)
            if (f is { Length: >= 9 } && f[0] >= 0 && f[0] < Design.All.Length)
                Begun.Add(new Started { D = Design.All[(int)f[0]], Pos = new Vector3(f[1], f[2], f[3]), Turn = new Quaternion(f[4], f[5], f[6], f[7]), Added = (int)f[8], At = Time.time + 5 });
    }

    static void Place(Started s)
    {
        if (Recipe(s.D) is not { } r || !StructureCraftingSystem.TryGetInstance(out var sys)) return;
        // (A dedicated server has no input to keep.)
        var building = !Camp.Ds && InputSystem.GetState(InputState.StructureCrafting);
        sys.PlaceStructureNode(r, s.Pos, s.Turn, true, default, false, false, null);
        if (!Camp.Ds) InputSystem.SetState(InputState.StructureCrafting, building);
    }

    // ---- the round ----

    static float _next, _bookAt;
    // What lies in the troughs of a save that aren't standing yet.
    static readonly List<float[]> Stock = new();

    // (The world may be up before the mod's own save is read: what stands already stays.)
    public static void Reset(Data data)
    {
        All.RemoveAll(b => !b.Root);
        Begun.Clear();
        Fresh.Clear();
        Stock.Clear();
        _next = 0;
        Resume(data?.Begun);
        if (data?.Stock == null) return;
        Stock.AddRange(data.Stock.Where(s => s is { Length: >= 3 }));
        foreach (var b in All) Restock(b);
    }

    // (Place, then the items.)
    public static List<float[]> Stocks()
    {
        var l = new List<float[]>(Stock);
        foreach (var b in All) if (b.Root && b.Food.Count > 0) l.Add(new[] { b.Pos.x, b.Pos.y, b.Pos.z }.Concat(b.Food.Select(f => (float)f)).ToArray());
        return l;
    }

    // Client: what the host says is in a trough.
    public static void Stocked(Vector3 at, int[] food)
    {
        if (Near(at, 0.8f, x => x.Kind == Site.Trough) is not { } b)
        {
            Stock.RemoveAll(s => (new Vector3(s[0], s[1], s[2]) - at).sqrMagnitude < 0.64f);
            Stock.Add(new[] { at.x, at.y, at.z }.Concat(food.Select(f => (float)f)).ToArray());
            return;
        }
        if (b.Food.SequenceEqual(food)) return;
        b.Food.Clear();
        b.Food.AddRange(food);
        Scenery.Serve(b);
    }

    public const int Portions = 30;

    public static void Put(Building b, int item, int n = 1)
    {
        while (n-- > 0) b.Food.Add(item);
        Changed(b);
    }

    // The oldest first.
    public static int Take(Building b)
    {
        if (b.Food.Count == 0) return 0;
        var item = b.Food[0];
        b.Food.RemoveAt(0);
        Changed(b);
        return item;
    }

    static void Changed(Building b)
    {
        b.TellLeft = 3;
        b.TellAt = 0;
        Scenery.Serve(b);
    }

    public static void Tick()
    {
        if (Fresh.Count > 0) Link();
        // The shapes of the pieces are only worked out once somebody reads the book.
        if (!Camp.Ds && !Shapes.Started && Time.time > _bookAt)
        {
            _bookAt = Time.time + 0.5f;
            if ((TheForest.Utils.LocalPlayer.Inventory?.RightHandItem?._itemID ?? 0) == 552) Shapes.Prepare();
        }
        if (Time.time < _next) return;
        _next = Time.time + 1;
        for (var i = All.Count - 1; i >= 0; i--)
            if (!All[i].Root)
            {
                var b = All[i];
                All.RemoveAt(i);
                Towns.Fell(b);
            }
        foreach (var b in All) if (b.Unmade > 0) { Make(b); break; }
        for (var i = Begun.Count - 1; i >= 0; i--)
        {
            var s = Begun[i];
            if (s.Node) { s.Added = s.Node.CountAddedIngredients(); continue; }
            if (s.At < 0) { Begun.RemoveAt(i); continue; }
            if (!Camp.Host || Time.time < s.At) continue;
            s.At = Time.time + 30;
            Place(s);
        }
    }

    // ---- finding them ----

    // The stake a collider belongs to.
    public static Building Stake(Collider c)
    {
        foreach (var b in All) if (b.Kind == Site.Stake && b.Root && c.transform.IsChildOf(b.Root)) return b;
        return null;
    }

    public static Building Near(Vector3 p, float r, Func<Building, bool> fits)
    {
        Building best = null;
        var d = r * r;
        foreach (var b in All)
        {
            if (!b.Root || (b.Pos - p).sqrMagnitude is var x && x >= d || !fits(b)) continue;
            d = (b.Pos - p).sqrMagnitude;
            best = b;
        }
        return best;
    }
}
