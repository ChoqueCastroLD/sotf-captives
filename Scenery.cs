using UnityEngine;
using Object = UnityEngine.Object;

namespace Captives;

// What shows that people live here: poles with the colony's pennants along its border, an altar that grows with it, what
// was offered lying at its foot and the food in the troughs. Every machine makes its own, a little on each frame, and
// only for colonies close enough to be seen.
static partial class Scenery
{
    const float See = 90, Step = 13.5f;
    const int Shown = 12;

    sealed class Place
    {
        public int Border, Altar, Gifts, Worn;
        public Transform Poles, Around, Offered, Ways;
        public Vector3 At;
        public float Range;
        public bool Near;
        public readonly List<(Transform T, Vector3 At, float Turn, float Beat)> Flags = new();
        public readonly List<(Transform T, float Beat)> Hung = new();
        public readonly List<GameObject> Fires = new(), Street = new();
    }

    static readonly Dictionary<int, Place> Places = new();
    static readonly Queue<(Transform Root, Action Do)> Todo = new();
    static readonly List<(GameObject Go, float At, int Times)> Bare = new();
    static bool _dirty;
    static float _next;
    static Mesh _pennant, _banner;

    public static void Dirty() => _dirty = true;

    public static void Reset()
    {
        foreach (var p in Places.Values) Clear(p);
        Places.Clear();
        Todo.Clear();
        Bare.Clear();
        Stale.Clear();
        _dirty = true;
        _next = 0;
    }

    static void Clear(Place p)
    {
        foreach (var t in new[] { p.Poles, p.Around, p.Offered, p.Ways }) if (t) Object.Destroy(t.gameObject);
        p.Flags.Clear();
        p.Hung.Clear();
        p.Fires.Clear();
        p.Street.Clear();
    }

    public static void Tick()
    {
        for (var i = 0; i < 2 && Todo.Count > 0; i++)
        {
            var (root, make) = Todo.Dequeue();
            if (!root) { i--; continue; }
            try { make(); }
            catch (Exception e) { Captives.Once(e); }
        }
        Wind();
        if (Time.time < _next && !_dirty) return;
        _next = Time.time + 1;
        if (_dirty) { _dirty = false; Atlas.Draw(); }
        for (var i = Bare.Count - 1; i >= 0; i--)
        {
            // (An item's model comes in a moment after it is asked for, with colliders of its own.)
            var (go, at, times) = Bare[i];
            if (go && Time.time < at) continue;
            Bare.RemoveAt(i);
            if (!go) continue;
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
            if (times > 1) Bare.Add((go, Time.time + 3, times - 1));
            else Spare(go, 0.012f);
        }
        foreach (var id in Places.Keys.Where(k => Towns.ById(k) == null).ToList()) { Clear(Places[id]); Places.Remove(id); }
        if (TheForest.Utils.LocalPlayer.MainCamTr is not { } cam || !cam) return;
        Rest(cam.position);
        foreach (var t in Towns.All)
        {
            var near = Fx.Flat(cam.position - t.Pos).sqrMagnitude < (t.Range + See) * (t.Range + See);
            if (!Places.TryGetValue(t.Id, out var p))
            {
                if (!near) continue;
                Places[t.Id] = p = new Place();
            }
            (p.Near, p.At, p.Range) = (near, t.Pos, t.Range);
            foreach (var x in new[] { p.Poles, p.Around, p.Offered, p.Ways }) if (x && x.gameObject.activeSelf != near) x.gameObject.SetActive(near);
            if (!near) continue;
            var border = Config.Borders ? HashCode.Combine(t.Level, t.Colour, t.Pos) | 1 : 0;
            if (border != p.Border) { p.Border = border; Borders(t, p); }
            var altar = t.Altar is { Up: true } a ? a : null;
            var stands = altar != null ? HashCode.Combine(t.Level, t.Colour, altar.Root.GetInstanceID()) | 1 : 0;
            if (stands != p.Altar) { p.Altar = stands; Raise(t, p, altar); }
            var gifts = altar != null ? t.Given.Aggregate(stands, (h, x) => HashCode.Combine(h, x.Key, Heap(x.Key, x.Value))) | 1 : 0;
            if (gifts != p.Gifts) { p.Gifts = gifts; Offer(t, p, altar); }
            Decorate(t, cam.position);
            if (!Soil()) continue;
            var worn = altar != null ? t.Built.Aggregate(HashCode.Combine(t.Level, t.Pos, Snow), (h, b) => b.Root ? HashCode.Combine(h, b.Pos) : h) | 1 : 0;
            if (worn != p.Worn) { p.Worn = worn; Ways(t, p, altar); }
        }
    }

    // ---- the border ----

    static Transform Root(string name, Vector3 at)
    {
        var r = new GameObject(name).transform;
        r.position = at;
        return r;
    }

    // Nothing is drawn that would be a speck on the screen, and the small things throw no shadow of their own.
    // (share: how much of the screen's height it still has to fill.)
    static void Spare(GameObject go, float share)
    {
        var all = go.GetComponentsInChildren<MeshRenderer>(true);
        if (all.Length == 0) return;
        foreach (var r in all) if (r.bounds.size.sqrMagnitude < 0.45f * 0.45f) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        if (go.GetComponentInChildren<LODGroup>(true)) return;
        var g = go.AddComponent<LODGroup>();
        g.SetLODs(new[] { new LOD(share, all.Select(r => (Renderer)r).ToArray()) });
        g.RecalculateBounds();
    }

    static GameObject Add(Transform parent, Mesh mesh, Material[] mats, Vector3 at, Quaternion turn, Vector3 scale)
    {
        var go = new GameObject(mesh.name);
        var t = go.transform;
        t.SetParent(parent, false);
        t.localPosition = at;
        t.localRotation = turn;
        t.localScale = scale;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = mats;
        return go;
    }

    // A straight branch standing upright, thicker than it was; from: how deep it sits in the ground.
    static void Pole(Transform parent, float high, float thick, float from = 0.25f)
    {
        if (!Shapes.Has("BranchABMesh", out var f)) return;
        var b = f.Mesh.bounds;
        var k = (high + from) / b.size.z;
        Add(parent, f.Mesh, f.Mats, new Vector3(-b.center.x * thick, -from - b.min.z * k, -b.center.y * thick), Quaternion.Euler(-90, 0, 0), new Vector3(thick, thick, k));
    }

    // Nothing stands or grows there.
    static bool Clear(Vector3 p) => !Physics.CheckCapsule(p + Vector3.up * 0.7f, p + Vector3.up * 2.2f, 0.25f, ~(1 << 2 | 1 << 18 | 1 << 19 | 1 << 26), QueryTriggerInteraction.Ignore);

    static void Borders(Town t, Place p)
    {
        if (p.Poles) Object.Destroy(p.Poles.gameObject);
        p.Poles = null;
        p.Flags.Clear();
        // (Under a mountain there is no telling where the ground is.)
        if (p.Border == 0 || Mathf.Abs(Fx.Land(t.Pos).y - t.Pos.y) > 6) return;
        var root = p.Poles = Root("CaptivesBorder", t.Pos);
        var cloth = new[] { Fx.Dyed(Fx.Plain(t.Dye)) };
        var n = Mathf.RoundToInt(2 * Mathf.PI * t.Range / Step);
        for (var i = 0; i < n; i++)
        {
            var k = i;
            Todo.Enqueue((root, () =>
            {
                var at = Vector3.zero;
                var free = false;
                foreach (var off in new[] { 0f, 2.5f, -2.5f, 4.5f, -4.5f })
                {
                    at = Fx.Land(t.Pos + Quaternion.Euler(0, k * 360f / n + off * Mathf.Rad2Deg / t.Range, 0) * Vector3.forward * t.Range);
                    if (Mathf.Abs(at.y - t.Pos.y) > 30 || Jobs.Wet(at) || !Clear(at)) continue;
                    free = true;
                    break;
                }
                if (!free) return;
                var pole = Root("Pole", at);
                pole.SetParent(root, true);
                pole.rotation = Quaternion.Euler(Mathf.Sin(k * 5.1f) * 3, k * 77, Mathf.Cos(k * 3.7f) * 3);
                var high = 2.3f + 0.25f * Mathf.Sin(k * 2.3f);
                Pole(pole, high, 1.25f);
                var flag = Add(pole, Pennant, cloth, new Vector3(0, high - 0.08f, 0), Quaternion.identity, Vector3.one).transform;
                p.Flags.Add((flag, at, 50 + 14 * Mathf.Sin(k * 1.9f), k * 1.7f));
                Spare(pole.gameObject, 0.022f);
            }));
        }
    }

    static float _windAt;

    // They all point the way the wind blows, and move a little with it, while somebody is close enough to notice.
    // (Some forty times a second: more can't be seen.)
    static void Wind()
    {
        if (Places.Count == 0 || Time.time < _windAt) return;
        _windAt = Time.time + 0.024f;
        if (TheForest.Utils.LocalPlayer.MainCamTr is not { } cam || !cam) return;
        var eye = cam.position;
        var now = Time.time;
        foreach (var p in Places.Values)
        {
            if (!p.Near || Fx.Flat(p.At - eye).magnitude is var far && far > p.Range + 60) continue;
            if (far < 70)
                foreach (var (t, beat) in p.Hung) if (t) t.localRotation = Quaternion.Euler(3 + 3 * Mathf.Sin(now * 1.3f + beat) + 1.5f * Mathf.Sin(now * 3.1f + beat * 2), 0, 0);
            foreach (var (t, at, turn, beat) in p.Flags)
                if ((at - eye).sqrMagnitude < 60 * 60 && t) t.rotation = Quaternion.Euler(0, turn + 11 * Mathf.Sin(now * 1.9f + beat) + 5 * Mathf.Sin(now * 4.3f + beat * 2), 4 * Mathf.Sin(now * 2.7f + beat) - 6);
        }
    }

    // A torn triangle of cloth, tied to the pole along its short side; along: how it runs, down: how much of it hangs there.
    static Mesh Cloth(string name, int n, Func<float, Vector3> along, Func<float, float> down)
    {
        var v = new List<Vector3>();
        var uv = new List<Vector2>();
        var tris = new List<int>();
        for (var i = 0; i <= n; i++)
        {
            var u = i / (float)n;
            var p = along(u);
            v.Add(p);
            v.Add(p + Vector3.down * down(u));
            uv.Add(new Vector2(p.x, p.y));
            uv.Add(new Vector2(p.x, p.y - down(u)));
        }
        for (var i = 0; i < n; i++) tris.AddRange(new[] { i * 2, i * 2 + 1, i * 2 + 2, i * 2 + 2, i * 2 + 1, i * 2 + 3 });
        var m = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
        m.vertices = v.ToArray();
        m.uv = uv.ToArray();
        m.triangles = tris.ToArray();
        m.RecalculateNormals();
        m.RecalculateTangents();
        m.RecalculateBounds();
        return m;
    }

    static Mesh Pennant => _pennant ? _pennant : _pennant = Cloth("CaptivesPennant", 7, u => new Vector3(u * 0.62f, -0.17f * u - 0.05f * u * u, 0.045f * Mathf.Sin(u * 7)), u => Mathf.Lerp(0.36f, 0.05f, u) + 0.015f * Mathf.Sin(u * 19));

    // (Hangs down from a crossbar, ragged at the bottom.)
    static Mesh Banner => _banner ? _banner : _banner = Cloth("CaptivesBanner", 9, u => new Vector3(u - 0.5f, 0, 0.03f * Mathf.Sin(u * 9)), u => 2.5f + 0.35f * Mathf.Abs(u - 0.5f) + 0.12f * Mathf.Sin(u * 23));

    // ---- the altar ----

    static readonly string[] Skull = { "SkullALOD00", "SkullJawA" };

    static Vector3 Foot(Building altar, float angle, float r)
    {
        var p = altar.Pos + altar.Root.rotation * Quaternion.Euler(0, angle, 0) * Vector3.forward * r;
        var land = Fx.Land(p);
        return Mathf.Abs(land.y - altar.Pos.y) < 1.5f ? land : new Vector3(p.x, altar.Pos.y, p.z);
    }

    // With every level something is added around it, always clear of the places where they pray.
    static void Raise(Town t, Place p, Building altar)
    {
        if (p.Around) Object.Destroy(p.Around.gameObject);
        p.Around = null;
        p.Hung.Clear();
        p.Fires.Clear();
        if (altar == null || t.Level < 2) return;
        var root = p.Around = Root("CaptivesAltar", altar.Pos);

        void At(float angle, float r, Action<Transform> make) => Todo.Enqueue((root, () =>
        {
            var x = Root("Piece", Foot(altar, angle, r));
            x.SetParent(root, true);
            x.rotation = Quaternion.LookRotation(Fx.Flat(altar.Pos - x.position));
            make(x);
            Spare(x.gameObject, 0.014f);
        }));

        void Totem(Transform x, float size)
        {
            if (Shapes.Fetch("CannibalTotemAMesh", out var f)) Add(x, f.Mesh, f.Mats, Vector3.down * f.Mesh.bounds.min.y * size + Vector3.down * 0.1f, Quaternion.identity, Vector3.one * size);
        }

        void Spike(Transform x)
        {
            Pole(x, 1.75f, 1.1f);
            foreach (var name in Skull)
                if (Shapes.Has(name, out var f)) Add(x, f.Mesh, f.Mats, new Vector3(0, name == Skull[0] ? 1.83f : 1.71f, name == Skull[0] ? 0.02f : 0.08f), Quaternion.identity, Vector3.one);
        }

        void Flag(Transform x)
        {
            Pole(x, 4.6f, 1.6f, 0.4f);
            var bar = new GameObject("Bar").transform;
            bar.SetParent(x, false);
            bar.localPosition = new Vector3(-0.65f, 4.25f, 0.08f);
            bar.localRotation = Quaternion.Euler(0, 0, -90);
            Pole(bar, 1.3f, 0.9f, 0);
            p.Hung.Add((Add(x, Banner, new[] { Fx.Dyed(Fx.Plain(t.Dye)) }, new Vector3(0, 4.22f, 0.12f), Quaternion.identity, Vector3.one).transform, x.position.x));
        }

        foreach (var a in new[] { 157.5f, 202.5f }) At(a, 2.9f, x => Totem(x, 1.25f));
        if (t.Level >= 3) foreach (var a in new[] { 67.5f, 112.5f, 247.5f, 292.5f }) At(a, 3, Spike);
        if (t.Level >= 3) foreach (var a in new[] { 45f, 315f }) At(a, 3.3f, x => Torch(x, p.Fires, true));
        if (t.Level >= 4) foreach (var a in new[] { 90f, 270f }) At(a, 3.5f, x => Torch(x, p.Fires, false));
        if (t.Level >= 4) foreach (var a in new[] { 22.5f, 337.5f }) At(a, 3.2f, x => Totem(x, 1.6f));
        if (t.Level >= 5) foreach (var a in new[] { 135f, 225f }) At(a, 3.9f, Flag);
    }

    // How many of an item lie there: a few stand for all of them.
    static int Heap(int item, int n) => n <= 0 ? 0 : Mathf.Clamp(Mathf.CeilToInt(n / item switch { 0 => 1f, Design.Stick => 5, Design.Rock => 3, Design.Cloth => 8, Design.Rope => 2, Design.Bone => 4, Design.Hide => 2, 664 => 3, 479 => 5, _ => 3 }), 1, item == 0 ? 7 : 4);

    static void Offer(Town t, Place p, Building altar)
    {
        if (p.Offered) Object.Destroy(p.Offered.gameObject);
        p.Offered = null;
        if (altar == null || t.Given.Count == 0) return;
        var root = p.Offered = Root("CaptivesOfferings", altar.Pos);
        var slot = 0;
        foreach (var (item, n) in t.Given.OrderBy(x => x.Key))
        {
            var angle = 22.5f + 45 * slot++;
            for (var i = 0; i < Heap(item, n); i++)
            {
                var k = i;
                Todo.Enqueue((root, () =>
                {
                    var m = Fx.Model(item == 0 ? Design.Skull : item, 1, root);
                    m.position = Foot(altar, angle + (k % 3 - 1) * 9, 1.45f + 0.12f * (k % 2)) + Vector3.up * (0.05f + 0.06f * (k / 2));
                    m.rotation = Quaternion.Euler(0, angle + k * 71 + item, 0);
                    Bare.Add((m.gameObject, Time.time + 1, 2));
                }));
            }
        }
    }

    // ---- the troughs ----

    // What was eaten goes, what was brought is laid down where there is room.
    public static void Serve(Building b)
    {
        if (Camp.Ds || !b.Root) return;
        var want = b.Food.Take(Shown).ToList();
        for (var i = b.Served.Count - 1; i >= 0; i--)
        {
            var (item, _, go) = b.Served[i];
            if (want.Remove(item)) continue;
            if (go) Object.Destroy(go);
            b.Served.RemoveAt(i);
        }
        foreach (var item in want)
        {
            var spot = 0;
            while (b.Served.Exists(s => s.Spot == spot)) spot++;
            var m = Fx.Model(item, 1, b.Root);
            m.localPosition = new Vector3(-0.66f + 0.22f * (spot % 7) + (spot >= 7 ? 0.11f : 0), 0.3f + (spot >= 7 ? 0.07f : 0), spot % 2 == 0 ? 0.06f : -0.06f);
            m.localRotation = Quaternion.Euler(0, spot * 67 + item, 0);
            Bare.Add((m.gameObject, Time.time + 1, 2));
            b.Served.Add((item, spot, m.gameObject));
        }
    }
}
