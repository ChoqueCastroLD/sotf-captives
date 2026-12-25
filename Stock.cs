using UnityEngine;
using Object = UnityEngine.Object;

namespace Captives;

// What a colony has can be seen: its storehouse fills up as the stock grows. Logs under the rack, ropes and hides on it,
// spears against the wall, meat and fish on the pole in front, and what is small on the shelf at the back.
static partial class Scenery
{
    static readonly HashSet<int> Stale = new();
    public static void Heaps(Town t) { if (!Camp.Ds) Stale.Add(t.Id); }

    // ---- what an item looks like ----

    // Its meshes and its box. The sample stays, unseen: with it the game would let go of the meshes, too.
    sealed class Look
    {
        public GameObject Sample;
        public float At;
        public int Tries;
        public bool Known;
        public Bounds Box;
        public readonly List<(Mesh Mesh, Material[] Mats, Vector3 At, Quaternion Turn, Vector3 Size)> Parts = new();
    }

    static readonly Dictionary<int, Look> Looks = new();
    static Transform _samples;

    // Null: it is still being fetched. No parts: the game has nothing to show for it.
    static Look Seen(int item)
    {
        if (!Looks.TryGetValue(item, out var l) || !l.Sample)
        {
            if (!_samples)
            {
                _samples = new GameObject("CaptivesSamples") { hideFlags = HideFlags.HideAndDontSave }.transform;
                Object.DontDestroyOnLoad(_samples.gameObject);
                _samples.position = Vector3.down * 900;
            }
            Looks[item] = new Look { Sample = Fx.Model(item, 1, _samples).gameObject, At = Time.time + 1.2f };
            return null;
        }
        if (l.Known) return l;
        if (Time.time < l.At) return null;
        Read(l);
        if (l.Parts.Count == 0 && ++l.Tries < 4) { l.At = Time.time + 1.2f; return null; }
        l.Known = true;
        return l;
    }

    static void Read(Look l)
    {
        var top = l.Sample.transform;
        // (Of its simpler versions only the best one.)
        var simpler = new HashSet<int>();
        foreach (var g in top.GetComponentsInChildren<LODGroup>(true))
        {
            var lods = g.GetLODs();
            for (var i = 1; i < lods.Length; i++) foreach (var r in lods[i].renderers) if (r) simpler.Add(r.GetInstanceID());
            foreach (var r in lods[0].renderers) if (r) simpler.Remove(r.GetInstanceID());
        }
        var first = true;
        foreach (var f in top.GetComponentsInChildren<MeshFilter>())
        {
            if (!f.sharedMesh || f.GetComponent<MeshRenderer>() is not { } r || !r || !r.enabled || simpler.Contains(r.GetInstanceID())) continue;
            var (at, turn, size) = (top.InverseTransformPoint(f.transform.position), Quaternion.Inverse(top.rotation) * f.transform.rotation, f.transform.lossyScale);
            l.Parts.Add((f.sharedMesh, r.sharedMaterials, at, turn, size));
            var box = f.sharedMesh.bounds;
            for (var i = 0; i < 8; i++)
            {
                var corner = at + turn * Vector3.Scale(box.center + Vector3.Scale(box.extents, new Vector3(i % 2 * 2 - 1, i / 2 % 2 * 2 - 1, i / 4 * 2 - 1)), size);
                if (first) l.Box = new Bounds(corner, Vector3.zero);
                else l.Box.Encapsulate(corner);
                first = false;
            }
        }
        foreach (var r in top.GetComponentsInChildren<Renderer>(true)) if (l.Parts.Count > 0) r.enabled = false;
        foreach (var c in top.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
    }

    // ---- where it lies ----

    enum Grows { Rows, Ring, Lean, Stand, Hang }

    // How a heap grows and from where, its pieces when the storehouse is full, how many of them lie side by side at the
    // bottom (X along it, Z across), how far apart they are, and their size.
    readonly record struct Nook(Grows How, Vector3 At, int Most, int X, int Z, Vector3 Step, Vector3 Size, float Yaw = 0, bool Rolls = false);

    static Nook In(Grows how, float x, float y, float z, int most, int wide, int deep, Vector3 step, float size = 1, float yaw = 0, bool rolls = false) => new(how, new Vector3(x, y, z), most, wide, deep, step, Vector3.one * size, yaw, rolls);

    static readonly Dictionary<int, Nook> Nooks = new()
    {
        [78] = new(Grows.Rows, new Vector3(0.47f, 0.21f, -0.62f), 5, 1, 3, new Vector3(0, 0.215f, 0.24f), new Vector3(0.5f, 0.5f, 0.77f), 0, true),
        [392] = In(Grows.Rows, 0.13f, 0.2f, -0.02f, 10, 1, 4, new Vector3(0, 0.075f, 0.1f), rolls: true),
        [640] = In(Grows.Ring, -0.52f, 0.2f, 0.62f, 4, 3, 1, default, 0.75f),
        [393] = In(Grows.Ring, 0.42f, 0.2f, 0.6f, 9, 5, 1, default, 0.8f),
        [403] = In(Grows.Rows, -0.1f, 0.96f, -0.73f, 6, 1, 2, new Vector3(0, 0.085f, 0.15f)),
        [472] = In(Grows.Rows, 0.98f, 0.96f, -0.73f, 5, 1, 3, new Vector3(0, 0.11f, 0.13f)),
        [415] = In(Grows.Rows, -1.24f, 1, -0.66f, 6, 1, 1, new Vector3(0, 0.05f, 0)),
        [405] = In(Grows.Rows, -1.3f, 0.6f, 0.44f, 8, 1, 3, new Vector3(0, 0.07f, 0.11f), yaw: 90, rolls: true),
        [430] = In(Grows.Ring, -1.32f, 0.6f, -0.02f, 4, 3, 1, default),
        [474] = In(Grows.Lean, 1.36f, 0.2f, -0.44f, 6, 1, 1, new Vector3(0, 0, 0.11f)),
        [507] = In(Grows.Stand, 1.13f, 0.24f, 0.87f, 7, 1, 1, default),
        [433] = In(Grows.Hang, -1.28f, 1.6f, 0.95f, 5, 1, 1, new Vector3(0.17f, 0, 0)),
        [436] = In(Grows.Hang, 1.28f, 1.6f, 0.95f, 5, 1, 1, new Vector3(-0.17f, 0, 0)),
        [451] = In(Grows.Hang, -0.36f, 1.6f, 0.95f, 2, 1, 1, new Vector3(0.07f, 0, 0), yaw: 180),
        [450] = In(Grows.Hang, -0.18f, 1.6f, 0.95f, 2, 1, 1, new Vector3(0.07f, 0, 0), yaw: 180),
        [452] = In(Grows.Hang, 0, 1.6f, 0.95f, 2, 1, 1, new Vector3(0.07f, 0, 0), yaw: 180),
        [453] = In(Grows.Hang, 0.18f, 1.6f, 0.95f, 2, 1, 1, new Vector3(0.07f, 0, 0), yaw: 180),
        [465] = In(Grows.Hang, 0.36f, 1.6f, 0.95f, 2, 1, 1, new Vector3(0.07f, 0, 0), yaw: 180),
        [7401] = In(Grows.Hang, -0.9f, 1.72f, 0.3f, 1, 1, 1, default),
        [7402] = In(Grows.Hang, -0.3f, 1.72f, 0.3f, 1, 1, 1, default),
        [7403] = In(Grows.Hang, 0.3f, 1.72f, 0.3f, 1, 1, 1, default),
        [7404] = In(Grows.Hang, 0.9f, 1.72f, 0.3f, 1, 1, 1, default),
    };

    // The shelf: whatever has no place of its own stands there side by side, the small things first.
    const float ShelfY = 1.31f, ShelfZ = -0.84f, ShelfX = 1.46f;

    // Lying down with its longest side from left to right. Bottles stay on their feet.
    static Quaternion Down(Vector3 s, out Vector3 lies)
    {
        if (s.y > s.x && s.y > s.z && (s.y > 0.4f || s.x > 0.13f || s.z > 0.13f || Mathf.Abs(s.x - s.z) > 0.03f))
        {
            lies = new Vector3(s.y, Mathf.Min(s.x, s.z), Mathf.Max(s.x, s.z));
            return s.x <= s.z ? Quaternion.Euler(0, 0, 90) : Quaternion.Euler(0, 90, 0) * Quaternion.Euler(90, 0, 0);
        }
        if (s.y > s.x && s.y > s.z || s.z <= s.x) { lies = s; return Quaternion.identity; }
        lies = new Vector3(s.z, s.y, s.x);
        return Quaternion.Euler(0, 90, 0);
    }

    // Its longest side upwards.
    static Quaternion Upright(Vector3 s, out float tall)
    {
        tall = Mathf.Max(s.x, s.y, s.z);
        return tall == s.z ? Quaternion.Euler(-90, 0, 0) : tall == s.x ? Quaternion.Euler(0, 0, 90) : Quaternion.identity;
    }

    // The middle of its n-th piece, and how that lies.
    static (Vector3 At, Quaternion Turn) Lay(Nook k, Vector3 size, int item, int n)
    {
        var no = n;
        // (The same on every machine: from -1 to 1.)
        float Odd(int i) => (no * 73 + item * 31 + i * 57) % 101 / 50f - 1;
        size = Vector3.Scale(size, k.Size);
        var layer = 0;
        switch (k.How)
        {
            case Grows.Ring:
            {
                var flat = Down(size, out var lies);
                var all = k.X;
                while (n >= all && all > 1) { n -= all; layer++; all = Mathf.Max(1, all - 2); }
                var way = Quaternion.Euler(0, (n + layer * 0.5f) * 360 / all + item % 60, 0);
                var at = all == 1 ? Vector3.zero : way * Vector3.forward * (lies.x * 0.47f / Mathf.Sin(Mathf.PI / all));
                return (k.At + at + Vector3.up * (lies.y * (0.5f + 0.78f * layer)), way * Quaternion.Euler(Odd(1) * 6, Odd(2) * 24, Odd(3) * 6) * flat);
            }
            case Grows.Lean:
            {
                // (Against the wall on the right.)
                var up = Upright(size, out var tall);
                var lean = Quaternion.Euler(Odd(1) * 3, 0, -9 + Odd(2) * 1.5f);
                return (k.At + k.Step * n + lean * Vector3.up * (tall / 2), lean * Quaternion.Euler(0, 40 * no, 0) * up);
            }
            case Grows.Stand:
            {
                // (Arrows with their feathers up.)
                var up = Quaternion.Euler(180, 0, 0) * Upright(size, out var tall);
                var way = Quaternion.Euler(0, n * 137.5f, 0);
                var lean = way * Quaternion.Euler(7 + Odd(1) * 3, 0, 0);
                return (k.At + way * Vector3.forward * (n == 0 ? 0 : 0.045f) + lean * Vector3.up * (tall / 2), lean * up);
            }
            case Grows.Hang:
            {
                var tall = size.y;
                var turn = k.Yaw > 0 ? Quaternion.Euler(180, 0, 0) : Quaternion.Euler(180, 0, 0) * Upright(size, out tall);
                return (k.At + k.Step * n + Vector3.down * (tall / 2 + 0.01f + 0.02f * Mathf.Abs(Odd(1))), Quaternion.Euler(0, Odd(2) * 40, Odd(3) * 4) * turn);
            }
            default:
            {
                var flat = Down(size, out var lies);
                var rows = k.Z;
                while (n >= k.X * rows) { n -= k.X * rows; layer++; rows = Mathf.Max(1, rows - 1); }
                var turn = Quaternion.Euler(0, k.Yaw, 0);
                var at = new Vector3((n % k.X - (k.X - 1) / 2f) * k.Step.x + Odd(1) * 0.012f, k.Step.y * (layer + 0.5f), (n / k.X - (rows - 1) / 2f) * k.Step.z + Odd(2) * 0.008f);
                var way = Quaternion.Euler(0, Odd(3) * (lies.x > 0.5f ? 3 : 9) + (k.Rolls && no % 2 == 1 ? 180 : 0), 0);
                return (k.At + turn * at, turn * way * (k.Rolls ? Quaternion.Euler(Odd(4) * 180, 0, 0) : Quaternion.identity) * flat);
            }
        }
    }

    // ---- laying it down ----

    // A few of something can be told apart, after that the heap grows ever slower until the storehouse is full of it.
    static int Pieces(Town t, int item, int n, int most) => Mathf.Clamp(Mathf.CeilToInt(most * Mathf.Sqrt(n / (float)Mathf.Max(1, Goods.Cap(t, item)))), 1, Mathf.Min(most, n));

    // False: the look of something is still on its way.
    static bool Stack(Building b)
    {
        var ready = true;
        var want = new Dictionary<int, (Nook Nook, Look Look, int N)>();
        var rest = new List<(int Item, Look Look, Vector3 Lies, int N)>();
        if (b.Town is { } t)
            foreach (var (item, n) in t.Store)
            {
                if (n <= 0) continue;
                if (Seen(item) is not { } look) { ready = false; continue; }
                if (look.Parts.Count == 0) continue;
                if (Nooks.TryGetValue(item, out var own)) { want[item] = (own, look, Pieces(t, item, n, own.Most)); continue; }
                Down(look.Box.size, out var lies);
                rest.Add((item, look, lies, n));
            }
        var x = -ShelfX;
        foreach (var (item, look, lies, n) in rest.OrderBy(r => r.Lies.x).ThenBy(r => r.Item))
        {
            var (wide, deep) = (Mathf.Clamp((int)(0.24f / lies.x), 1, 2), Mathf.Clamp((int)(0.27f / lies.z), 1, 3));
            var room = wide * lies.x * 1.05f + 0.06f;
            if (x + room > ShelfX) break;
            var most = look.Parts.Count > 3 ? 3 : lies.x < 0.2f ? 6 : 4;
            want[item] = (new Nook(Grows.Rows, new Vector3(x + room / 2, ShelfY, ShelfZ), most, wide, deep, new Vector3(lies.x * 1.05f, lies.y * 0.95f, lies.z * 1.05f), Vector3.one), look, Pieces(b.Town, item, n, most));
            x += room;
        }
        foreach (var item in b.Stock.Keys.ToList())
        {
            var (heap, at, _) = b.Stock[item];
            if (heap && want.TryGetValue(item, out var w) && w.Nook.At == at) continue;
            if (heap) Object.Destroy(heap.gameObject);
            b.Stock.Remove(item);
        }
        foreach (var (item, (nook, look, n)) in want)
        {
            var heap = b.Stock.TryGetValue(item, out var has) ? has.Heap : null;
            if (!heap)
            {
                heap = new GameObject("CaptivesHeap" + item).transform;
                heap.SetParent(b.Root, false);
            }
            else if (has.N == n) continue;
            b.Stock[item] = (heap, nook.At, n);
            Todo.Enqueue((heap, () => Fill(heap, nook, look, item, n)));
        }
        return ready;
    }

    static void Fill(Transform heap, Nook k, Look l, int item, int n)
    {
        if (!l.Sample) return;
        for (var i = heap.childCount - 1; i >= n; i--) Object.Destroy(heap.GetChild(i).gameObject);
        for (var i = heap.childCount; i < n; i++)
        {
            var (at, turn) = Lay(k, l.Box.size, item, i);
            var piece = new GameObject("Piece").transform;
            piece.SetParent(heap, false);
            piece.localScale = k.Size;
            piece.localRotation = turn;
            piece.localPosition = at - turn * Vector3.Scale(l.Box.center, k.Size);
            foreach (var p in l.Parts)
                // (It lies under a roof: only what is big throws a shadow.)
                if (item != 78) Add(piece, p.Mesh, p.Mats, p.At, p.Turn, p.Size).GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                else Add(piece, p.Mesh, p.Mats, p.At, p.Turn, p.Size);
        }
        var seen = new List<Renderer>();
        for (var i = 0; i < n; i++) foreach (var r in heap.GetChild(i).GetComponentsInChildren<MeshRenderer>()) seen.Add(r);
        var g = heap.GetComponent<LODGroup>();
        if (!g) g = heap.gameObject.AddComponent<LODGroup>();
        g.SetLODs(new[] { new LOD(0.014f, seen.ToArray()) });
        g.RecalculateBounds();
    }
}
