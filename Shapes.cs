using System.Collections;
using RedLoader;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using N = System.Numerics;

namespace Captives;

// What the buildings are made of: the huts, totems and towers of the island's own villages. Each one is taken apart into
// its loose sticks, boards and hides once, so that every stick you add to a blueprint is a stick of the finished hut.
public enum Bit { Any, Beam, Stick, Cord, Cover, Stone, Bone, Skull }

// One mesh of a finished building and where it sits. Bit.Any: its loose parts are told apart by their shape; Whole: it goes in as one piece.
public sealed record Piece(string Mesh, Vector3 At, Vector3 Turn, Bit Bit = Bit.Any, bool Whole = false, float Scale = 1)
{
    // How much longer, higher or thinner it is than the one it is a copy of.
    public Vector3 Stretch = Vector3.one;
    public Vector3 Size => Stretch * Scale;
}

static class Shapes
{
    public static readonly Dictionary<string, (Mesh Mesh, Material[] Mats)> Found = new();
    // (They go with the world they were found in: the next one that is loaded has its own.)
    public static bool Has(string mesh, out (Mesh Mesh, Material[] Mats) f) => Found.TryGetValue(mesh, out f) && f.Mesh && (f.Mats.Length == 0 || f.Mats[0] || Camp.Ds);
    static bool Has(string mesh) => Has(mesh, out _);

    // Where the meshes come from: the villages (always in the world, whatever has happened to them).
    public static bool Gather(HashSet<string> names)
    {
        names = names.Where(n => !Has(n)).ToHashSet();
        if (names.Count == 0) return true;
        void Look(Transform t)
        {
            foreach (var f in t.GetComponentsInChildren<MeshFilter>(true))
            {
                var m = f.sharedMesh;
                if (!m || !names.Contains(m.name) || f.GetComponent<MeshRenderer>() is not { } r || !r || r.sharedMaterials.Length == 0 || !r.sharedMaterial) continue;
                Found[m.name] = (m, r.sharedMaterials);
                names.Remove(m.name);
            }
        }
        for (var i = 0; i < SceneManager.sceneCount && names.Count > 0; i++)
        {
            var sc = SceneManager.GetSceneAt(i);
            if (!sc.isLoaded || sc.name != "SonsMainCharacterSpawns") continue;
            foreach (var root in sc.GetRootGameObjects())
            {
                if (root.name != "Villages") continue;
                // (The big one has every kind of hut.)
                var l = new List<Transform>();
                for (var k = 0; k < root.transform.childCount; k++) l.Add(root.transform.GetChild(k));
                foreach (var v in l.OrderBy(x => x.name == "CannibalVillage-28" ? 0 : 1)) if (names.Count > 0) Look(v);
            }
        }
        return names.Count == 0;
    }

    // Nice to have, and where one of each lies. (Without it, whatever it is for is left out.)
    static readonly Dictionary<string, (string Scene, string Root, string Path)> Spare = new()
    {
        ["CannibalTotemAMesh"] = ("SonsMainCharacterSpawns", "MuddyPray", "MuddyPrayObject1/Visuals/CannibalTotemA"),
        ["CannibalBeddingAMesh"] = ("SonsCaveF", "CaveF_Internal_Local", "SetDressing/CannibalBeddingA"),
        ["CannibalBeddingBMesh"] = ("SonsCaveD", "CaveDInternal-Local", "CaveD_SetDressing/CannibalBeddingB (1)"),
        ["CannibalBeddingDMesh"] = ("SonsCaveD", "CaveDInternal-Local", "CaveD_SetDressing/CannibalBeddingD (1)"),
        ["CannibalBeddingEMesh"] = ("SonsCaveD", "CaveDInternal-Local", "CaveD_CannibalCampB/CannibalBeddingE (1)"),
        ["CrateMesh"] = (Spots, "CannibalVillage2", "SonsStorySpots.WoodenCrateItems.ASB/Crate"),
        ["BigPotMesh"] = (Spots, "CannibalVillage2", "BigPotSoupABreakable (10)"),
        ["BigPotLidMesh"] = (Spots, "CannibalVillage7", "BigPotBloodBreakable (3)"),
        ["BloodMesh"] = (Spots, "CannibalVillage7", "BigPotBloodBreakable (3)"),
        ["ChoppingBlockMesh"] = (Spots, "CannibalVillage7", "ChoppingBlock (15)"),
        ["BenchMesh"] = (Spots, "CannibalVillage7", "Bench (24)"),
        ["CoffinAMesh"] = (Spots, "Coffin (29)", ""),
        ["CoffinBMesh"] = (Spots, "Coffin (29)", "CoffinCap"),
        ["CannibalCampFireCMesh"] = (Spots, "CannibalCampFireCMesh (15)", ""),
        ["ShortPotMesh"] = (Spots, "CannibalVillage2", "ShortPotGoreBBreakable (18)"),
        ["bucket_low.002"] = (Spots, "CannibalVillage4", "Bucket (26)"),
        ["StoolAMesh"] = (Spots, "StoolA (7)", ""),
        ["StoolBMesh"] = (Spots, "CannibalVillage2", "StoolB (48)"),
    };

    const string Spots = "SonsStorySpots";

    // The ones that come from there, or are made here: the villages don't have them.
    public static bool Elsewhere(string mesh) => mesh is "trough" or "awning" || Spare.ContainsKey(mesh);

    // All of these at once, with one look through each scene (that one has twelve thousand things lying around).
    public static bool Fetch(IEnumerable<string> meshes)
    {
        var want = meshes.Where(m => Spare.ContainsKey(m) && !Has(m)).ToList();
        foreach (var g in want.GroupBy(m => Spare[m].Scene).ToList())
        {
            var sc = SceneManager.GetSceneByName(g.Key);
            if (!sc.IsValid() || !sc.isLoaded) continue;
            var roots = g.Select(m => Spare[m].Root).ToHashSet();
            foreach (var root in sc.GetRootGameObjects())
            {
                if (!roots.Contains(root.name)) continue;
                foreach (var mesh in g)
                    if (Spare[mesh].Root == root.name && !Has(mesh) && Pull(root.transform, Spare[mesh].Path, mesh) is { } f) Found[mesh] = f;
            }
        }
        return want.All(Has);
    }

    static (Mesh, Material[])? Pull(Transform root, string path, string mesh)
    {
        var t = path.Length == 0 ? root : root.Find(path);
        if (!t) return null;
        foreach (var m in t.GetComponentsInChildren<MeshFilter>(true))
            if (m.sharedMesh && m.sharedMesh.name == mesh && m.GetComponent<MeshRenderer>() is { } r && r) return (m.sharedMesh, r.sharedMaterials);
        return null;
    }

    public static bool Fetch(string mesh, out (Mesh Mesh, Material[] Mats) f)
    {
        if (Has(mesh, out f)) return true;
        return Spare.ContainsKey(mesh) && Fetch(new[] { mesh }) && Has(mesh, out f);
    }

    // From one of the game's own blueprints.
    public static bool Borrow(string name, GameObject from)
    {
        if (Has(name)) return true;
        if (!from) return false;
        foreach (var f in from.GetComponentsInChildren<MeshFilter>(true))
            if (f.sharedMesh && f.sharedMesh.name == name && f.GetComponent<MeshRenderer>() is { } r && r)
            {
                Found[name] = (f.sharedMesh, r.sharedMaterials);
                return true;
            }
        return false;
    }

    // ---- taking them apart ----

    // A mesh as the graphics card keeps it (the game's own copy can't be read any other way).
    sealed class Raw
    {
        public byte[] V;
        public ushort[] I;
        public int Stride, Count, Normal, Tangent, Color, Uv;
        // (The game packs these into half numbers; a mesh made here keeps whole ones.)
        public bool Whole32;
        public (int From, int Count, int Base, int Mat)[] Subs;
        public N.Matrix4x4 To;
        public N.Quaternion Turn;
        public Bit Bit;
        public bool Whole;
    }

    static Raw Read(Piece p, Design d)
    {
        if (!Has(p.Mesh, out var src)) return null;
        var m = src.Mesh;
        if (m.indexFormat != IndexFormat.UInt16 || m.vertexBufferCount != 1) return null;
        var r = new Raw { Count = m.vertexCount, Bit = p.Bit, Whole = p.Whole, Whole32 = m.GetVertexAttributeFormat(VertexAttribute.Normal) == VertexAttributeFormat.Float32 };
        var kept = r.Whole32 ? VertexAttributeFormat.Float32 : VertexAttributeFormat.Float16;
        r.Normal = m.GetVertexAttributeOffset(VertexAttribute.Normal);
        r.Tangent = m.GetVertexAttributeFormat(VertexAttribute.Tangent) == kept ? m.GetVertexAttributeOffset(VertexAttribute.Tangent) : -1;
        r.Color = m.HasVertexAttribute(VertexAttribute.Color) && m.GetVertexAttributeFormat(VertexAttribute.Color) == VertexAttributeFormat.UNorm8 ? m.GetVertexAttributeOffset(VertexAttribute.Color) : -1;
        r.Uv = m.GetVertexAttributeFormat(VertexAttribute.TexCoord0) == kept ? m.GetVertexAttributeOffset(VertexAttribute.TexCoord0) : -1;
        if (m.GetVertexAttributeFormat(VertexAttribute.Normal) != kept) r.Normal = -1;
        r.Subs = Enumerable.Range(0, m.subMeshCount).Select(s => ((int)m.GetIndexStart(s), (int)m.GetIndexCount(s), (int)m.GetBaseVertex(s), Math.Max(0, d.Mats.FindIndex(x => x && src.Mats.Length > s && x == src.Mats[s])))).ToArray();
        byte[] Bytes(GraphicsBuffer b)
        {
            var a = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte>(b.count * b.stride);
            b.InternalGetData(a.Cast<Il2CppSystem.Array>(), 0, 0, b.count, b.stride);
            b.Release();
            return a;
        }
        r.V = Bytes(m.GetVertexBuffer(0));
        r.Stride = r.V.Length / r.Count;
        var idx = Bytes(m.GetIndexBuffer());
        r.I = new ushort[idx.Length / 2];
        Buffer.BlockCopy(idx, 0, r.I, 0, r.I.Length * 2);
        var q = Quaternion.Euler(p.Turn);
        r.Turn = new N.Quaternion(q.x, q.y, q.z, q.w);
        r.To = N.Matrix4x4.CreateScale(p.Size.x, p.Size.y, p.Size.z) * N.Matrix4x4.CreateFromQuaternion(r.Turn) * N.Matrix4x4.CreateTranslation(p.At.x, p.At.y, p.At.z);
        return r;
    }

    // A piece that hangs together: a stick, a board, a hide.
    sealed class Loose
    {
        public Raw From;
        public readonly List<(int A, int Mat)> Tris = new();
        public N.Vector3 Min = new(1e9f), Max = new(-1e9f);
        public Bit Bit;
        public float High => Min.Y * 2 + Max.Y;
    }

    static N.Vector3 At(Raw r, int v) => new(BitConverter.ToSingle(r.V, v * r.Stride), BitConverter.ToSingle(r.V, v * r.Stride + 4), BitConverter.ToSingle(r.V, v * r.Stride + 8));

    // (On a worker thread: nothing of the game's is touched here, not even to make a vector.)
    static IEnumerable<Loose> Apart(Raw r)
    {
        var up = new int[r.Count];
        for (var i = 0; i < up.Length; i++) up[i] = i;
        int Root(int x) { while (up[x] != x) x = up[x] = up[up[x]]; return x; }
        var p = new N.Vector3[r.Count];
        var same = new Dictionary<(int, int, int), int>(r.Count);
        for (var i = 0; i < r.Count; i++)
        {
            p[i] = At(r, i);
            var k = ((int)MathF.Round(p[i].X * 2000), (int)MathF.Round(p[i].Y * 2000), (int)MathF.Round(p[i].Z * 2000));
            if (same.TryGetValue(k, out var o)) up[Root(i)] = Root(o); else same[k] = i;
        }
        foreach (var s in r.Subs)
            for (var i = s.From; i + 2 < s.From + s.Count; i += 3)
            {
                var a = Root(r.I[i] + s.Base);
                up[a] = Root(r.I[i + 1] + s.Base);
                up[Root(r.I[i + 1] + s.Base)] = Root(r.I[i + 2] + s.Base);
            }
        var parts = new Dictionary<int, Loose>();
        foreach (var s in r.Subs)
            for (var i = s.From; i + 2 < s.From + s.Count; i += 3)
            {
                var k = r.Whole ? 0 : Root(r.I[i] + s.Base);
                if (!parts.TryGetValue(k, out var l)) parts[k] = l = new Loose { From = r, Bit = r.Bit };
                l.Tris.Add((i, s.Base << 8 | s.Mat));
                for (var c = 0; c < 3; c++)
                {
                    var v = N.Vector3.Transform(p[r.I[i + c] + s.Base], r.To);
                    l.Min = N.Vector3.Min(l.Min, v);
                    l.Max = N.Vector3.Max(l.Max, v);
                }
            }
        foreach (var l in parts.Values)
        {
            if (l.Bit == Bit.Any) l.Bit = Shape(l, p);
            yield return l;
        }
    }

    // A pole is long and thin whichever way it leans; a hide is wide; the rest is rope, bones and pebbles.
    static Bit Shape(Loose l, N.Vector3[] p)
    {
        var pts = l.Tris.Select(t => p[l.From.I[t.A] + (t.Mat >> 8)]).ToArray();
        var mid = pts.Aggregate(N.Vector3.Zero, (a, b) => a + b) / pts.Length;
        N.Vector3 Far(N.Vector3 o) => pts.OrderByDescending(x => (x - o).LengthSquared()).First();
        var a = Far(mid);
        var b = Far(a);
        var len = (b - a).Length();
        if (len < 0.6f) return Bit.Cord;
        var dir = (b - a) / len;
        var thick = pts.Max(x => N.Vector3.Cross(x - a, dir).Length());
        return thick > 0.32f && thick > len * 0.16f ? Bit.Cover : len > 1.9f ? Bit.Beam : Bit.Stick;
    }

    sealed class Made
    {
        public Vector3[] V, N;
        public Vector4[] T;
        public Color32[] C;
        public Vector2[] U;
        public int[][] Tris;
    }

    // The k-th number of one that starts there.
    static float Num(Raw r, int at, int k) => r.Whole32 ? BitConverter.ToSingle(r.V, at + k * 4) : (float)BitConverter.ToHalf(r.V, at + k * 2);

    static Made Join(List<Loose> parts, int mats)
    {
        List<Vector3> v = new(), n = new();
        List<Vector4> t = new();
        List<Color32> c = new();
        List<Vector2> u = new();
        var tris = Enumerable.Range(0, mats).Select(_ => new List<int>()).ToArray();
        foreach (var g in parts.GroupBy(x => x.From))
        {
            var r = g.Key;
            var map = new Dictionary<int, int>();
            int Copy(int i)
            {
                if (map.TryGetValue(i, out var k)) return k;
                map[i] = k = v.Count;
                var o = i * r.Stride;
                var p = N.Vector3.Transform(At(r, i), r.To);
                v.Add(new Vector3 { x = p.X, y = p.Y, z = p.Z });
                var d = r.Normal < 0 ? N.Vector3.UnitY : N.Vector3.Transform(new N.Vector3(Num(r, o + r.Normal, 0), Num(r, o + r.Normal, 1), Num(r, o + r.Normal, 2)), r.Turn);
                n.Add(new Vector3 { x = d.X, y = d.Y, z = d.Z });
                var w = r.Tangent < 0 ? 1 : Num(r, o + r.Tangent, 3);
                d = r.Tangent < 0 ? N.Vector3.UnitX : N.Vector3.Transform(new N.Vector3(Num(r, o + r.Tangent, 0), Num(r, o + r.Tangent, 1), Num(r, o + r.Tangent, 2)), r.Turn);
                t.Add(new Vector4 { x = d.X, y = d.Y, z = d.Z, w = w });
                c.Add(r.Color < 0 ? new Color32 { r = 255, g = 255, b = 255, a = 255 } : new Color32 { r = r.V[o + r.Color], g = r.V[o + r.Color + 1], b = r.V[o + r.Color + 2], a = r.V[o + r.Color + 3] });
                u.Add(r.Uv < 0 ? default : new Vector2 { x = Num(r, o + r.Uv, 0), y = Num(r, o + r.Uv, 1) });
                return k;
            }
            foreach (var l in g)
                foreach (var (i, how) in l.Tris)
                {
                    var into = tris[Math.Min(how & 255, mats - 1)];
                    for (var k = 0; k < 3; k++) into.Add(Copy(r.I[i + k] + (how >> 8)));
                }
        }
        return new Made { V = v.ToArray(), N = n.ToArray(), T = t.ToArray(), C = c.ToArray(), U = u.ToArray(), Tris = tris.Select(x => x.ToArray()).ToArray() };
    }

    // Which loose parts each thing you add stands for: from the ground up, evenly.
    static Made[] Deal(Design d, List<Raw> raws)
    {
        var all = raws.AsParallel().SelectMany(r => Apart(r).ToList()).ToList();
        var asked = d.Needs.Select(x => x.Bit).ToHashSet();
        Bit Fits(Bit b)
        {
            foreach (var x in b switch
                     {
                         Bit.Beam => new[] { Bit.Beam, Bit.Stick, Bit.Cover }, Bit.Stick => new[] { Bit.Stick, Bit.Beam, Bit.Cord }, Bit.Cover => new[] { Bit.Cover, Bit.Cord, Bit.Stick },
                         _ => new[] { b, Bit.Cord, Bit.Cover, Bit.Stick },
                     }) if (asked.Contains(x)) return x;
            return asked.First();
        }
        var by = all.GroupBy(x => Fits(x.Bit)).ToDictionary(g => g.Key, g => g.OrderBy(x => x.High).ToList());
        Counts[d.Kind] = string.Join(" ", by.Select(x => $"{x.Key}={x.Value.Count}"));
        var made = new Made[d.Units];
        var unit = 0;
        var done = new Dictionary<Bit, int>();
        foreach (var need in d.Needs)
            for (var i = 0; i < need.Count; i++, unit++)
            {
                var n = done[need.Bit] = done.GetValueOrDefault(need.Bit) + 1;
                var of = d.Needs.Where(x => x.Bit == need.Bit).Sum(x => x.Count);
                var l = by.GetValueOrDefault(need.Bit) ?? new List<Loose>();
                made[unit] = Join(l.Skip(l.Count * (n - 1) / of).Take(l.Count * n / of - l.Count * (n - 1) / of).ToList(), Math.Max(1, d.Mats.Count));
            }
        return made;
    }

    public static readonly Dictionary<Site, string> Counts = new();
    public static bool Started { get; private set; }
    public static bool Ready { get; private set; }

    // Once a session, as soon as the world is up (or, if the huts weren't there yet, when someone opens the blueprint book
    // or a blueprint of ours is in the world), so they are there when the first one is placed. Spread over frames and
    // worker threads.
    public static void Prepare()
    {
        if (Started || Camp.Ds) return;
        Started = true;
        Cut().RunCoro();
    }

    static IEnumerator Cut()
    {
        var left = new List<Design>(Design.All);
        for (var round = 0; left.Count > 0 && round < 40; round++)
        {
            // (Something of it wasn't loaded yet: once more later.)
            if (round > 0) yield return new WaitForSeconds(15);
            var now = left.Where(d => round == 0 || Complete(d)).ToList();
            left = left.Where(d => !Complete(d)).ToList();
            yield return Cut(now);
            Ready = true;
        }
    }

    static bool Complete(Design d) => d.Pieces.All(p => Fetch(p.Mesh, out _));

    static IEnumerator Cut(List<Design> designs)
    {
        foreach (var d in designs)
        {
            var raws = new List<Raw>();
            foreach (var p in d.Pieces)
            {
                try { if (Read(p, d) is { } r) raws.Add(r); }
                catch (Exception e) { Captives.Once(e); }
                yield return null;
            }
            var job = Task.Run(() => Deal(d, raws));
            while (!job.IsCompleted) yield return null;
            if (job.IsFaulted) { Captives.Once(job.Exception); continue; }
            for (var i = 0; i < job.Result.Length; i++)
            {
                try { Fill(d.Parts[i], job.Result[i]); }
                catch (Exception e) { Captives.Once(e); }
                if (i % 3 == 2) yield return null;
            }
        }
    }

    static void Fill(Mesh m, Made x)
    {
        m.Clear();
        if (x.V.Length > 65000) m.indexFormat = IndexFormat.UInt32;
        m.vertices = x.V;
        m.normals = x.N;
        m.tangents = x.T;
        m.colors32 = x.C;
        m.uv = x.U;
        m.subMeshCount = x.Tris.Length;
        for (var s = 0; s < x.Tris.Length; s++) m.SetTriangles(x.Tris[s], s);
        m.RecalculateBounds();
        m.UploadMeshData(false);
    }
}
