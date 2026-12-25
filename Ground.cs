using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace Captives;

// Where people walk every day the grass gives way: bare earth around the altar, before every door and on the ways between
// them, more of it the bigger the colony has grown. From the third level on there are torches along the ways.
static partial class Scenery
{
    // How far a piece of a way reaches.
    const float Stride = 4.2f;
    static Material _way, _spot;
    static Task<(Color32[] Way, Color32[] Spot)> _earth;

    // While the world loads: the game's own way of drawing on the ground (its tyre tracks), with soil of ours in it.
    public static void Prepare()
    {
        if (Camp.Ds || _way) return;
        _earth ??= Task.Run(() => (Earth(256, 512, 3), Earth(256, 256, 5)));
        foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
        {
            if (m.name != "KnightVTireDecalB" || m.hideFlags != HideFlags.None) continue;
            _way = new Material(m) { name = "CaptivesWay", hideFlags = HideFlags.HideAndDontSave };
            break;
        }
    }

    static bool Soil()
    {
        if (_spot) return true;
        if (!_way || !_earth.IsCompletedSuccessfully) return false;
        Texture2D Make(int w, int h, bool linear, Color32[] px)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, h > 4, linear) { name = "CaptivesSoil", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 };
            t.SetPixels32(px);
            t.Apply(h > 4, true);
            return t;
        }
        Color32[] Even(byte r, byte g, byte b, byte a) => Enumerable.Repeat(new Color32(r, g, b, a), 16).ToArray();
        // (Dry and rough, and as even as the ground under it.)
        _way.SetTexture("_MaskMap", Make(4, 4, true, Even(0, 255, 255, 60)));
        _way.SetTexture("_NormalMap", Make(4, 4, true, Even(128, 128, 255, 128)));
        _way.SetFloat("_NormalScale", 0.3f);
        _way.SetFloat("_Smoothness", 0.12f);
        var spot = new Material(_way) { name = "CaptivesSpot", hideFlags = HideFlags.HideAndDontSave };
        _way.SetTexture("_BaseColorMap", Make(256, 512, false, _earth.Result.Way));
        spot.SetTexture("_BaseColorMap", Make(256, 256, false, _earth.Result.Spot));
        _spot = spot;
        return true;
    }

    // Trodden soil, ragged at the edges: a strip of a way (twice as long as it is wide) or a round spot.
    // (On a worker thread: numbers only.)
    static Color32[] Earth(int w, int h, int seed)
    {
        var dice = new System.Random(seed);
        var spot = w == h;
        var k = h / w;
        float[] Spots(int n)
        {
            var s = new float[n * n * k];
            for (var i = 0; i < s.Length; i++) s[i] = (float)dice.NextDouble();
            return s;
        }
        float At(float[] s, int n, float u, float v)
        {
            float x = u * n, y = v * n * k;
            int x0 = (int)x, y0 = (int)y, x1 = (x0 + 1) % n, y1 = (y0 + 1) % (n * k);
            float a = x - x0, b = y - y0;
            a = a * a * (3 - 2 * a);
            b = b * b * (3 - 2 * b);
            var low = s[y0 * n + x0] * (1 - a) + s[y0 * n + x1] * a;
            var high = s[y1 * n + x0] * (1 - a) + s[y1 * n + x1] * a;
            return low * (1 - b) + high * b;
        }
        float[] big = Spots(5), mid = Spots(13), small = Spots(41), grit = Spots(120);
        var px = new Color32[w * h];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                float u = x / (float)w, v = y / (float)h;
                var fine = At(grit, 120, u, v);
                var n = 0.45f * At(big, 5, u, v) + 0.3f * At(mid, 13, u, v) + 0.17f * At(small, 41, u, v) + 0.08f * fine;
                var edge = spot ? 1 - 2 * MathF.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f)) : MathF.Min(1 - 2 * MathF.Abs(u - 0.5f), 5 * MathF.Min(v, 1 - v));
                var a = Math.Clamp((edge * 1.5f + (n - 0.5f) * 1.7f) * 2.2f, 0, 1);
                // (Nothing of it reaches the edge of its box, where it would end in a straight line.)
                a = a * a * (3 - 2 * a) * Math.Clamp(edge * 6, 0, 1);
                var l = 0.74f + 0.7f * (n - 0.5f) + 0.22f * (fine - 0.5f) + (fine > 0.86f ? 0.12f : 0);
                px[y * w + x] = new Color32 { r = (byte)Math.Clamp(127 * l, 0, 255), g = (byte)Math.Clamp(104 * l, 0, 255), b = (byte)Math.Clamp(79 * l, 0, 255), a = (byte)(255 * a) };
            }
        return px;
    }

    static bool Snow => Sons.Atmosphere.SeasonsManager.ActiveSeason == Sons.Atmosphere.SeasonsManager.Season.Winter;

    // Every building is joined to the nearest way there is already, around whatever stands between.
    static void Ways(Town t, Place p, Building altar)
    {
        if (p.Ways) Object.Destroy(p.Ways.gameObject);
        p.Ways = null;
        p.Street.Clear();
        if (altar == null || Mathf.Abs(Fx.Land(t.Pos).y - t.Pos.y) > 6) return;
        var root = p.Ways = Root("CaptivesWays", t.Pos);
        var home = altar.Pos;
        // (Trodden snow lets less of it through.)
        var worn = (0.55f + 0.09f * t.Level) * (Snow ? 0.55f : 1);
        var wide = 1.6f + 0.1f * t.Level;
        void Lay(bool spot, Vector3 at, float yaw, float w, float l)
        {
            if (!Jobs.Wet(at)) Todo.Enqueue((root, () => Tread(root, spot, at, yaw, w, l, worn)));
        }
        var walls = new List<(Building B, Vector3 Mid, float R)>();
        foreach (var b in t.Built) if (b.Root && b != altar) walls.Add((b, Fx.Flat(b.At(new Vector3(b.D.Mid.x, 0, b.D.Mid.z))), Mathf.Max(b.D.Size.x, b.D.Size.z) * 0.42f + 0.3f));
        var net = new List<Vector3> { home };
        var flip = 0;
        Lay(true, home, 0, 6 + 0.6f * t.Level, 6 + 0.6f * t.Level);
        foreach (var b in walls.Select(w => w.B).OrderBy(b => (b.Pos - home).sqrMagnitude))
        {
            var door = b.Kind is Site.Kitchen or Site.Stake ? b.Pos : b.Door;
            var from = net[0];
            var short_ = float.MaxValue;
            foreach (var x in net) if (Fx.Flat(x - door).magnitude + 0.25f * Fx.Flat(x - home).magnitude is var d && d < short_) (short_, from) = (d, x);
            var way = Fx.Flat(door - from);
            var len = way.magnitude;
            var side = len > 0.1f ? new Vector3(way.z, 0, -way.x) / len : Vector3.right;
            var turn = Mathf.Sin(b.Pos.x * 3.1f + b.Pos.z) > 0 ? 1 : -1;
            float bow = 0, best = float.MaxValue;
            foreach (var x in new[] { 0.07f, -0.07f, 0.18f, -0.18f, 0.32f, -0.32f, 0.5f, -0.5f })
            {
                var cost = Mathf.Abs(x) * 4;
                for (var s = 1; s < len; s++)
                {
                    var u = s / len;
                    var at = Fx.Flat(from + way * u + side * (4 * u * (1 - u) * x * turn * len));
                    foreach (var (o, mid, r) in walls) if ((at - mid).sqrMagnitude < r * r && (o != b || len - s > 1.2f)) cost += 3;
                }
                if (cost < best) (best, bow) = (cost, x * turn);
            }
            Vector3 On(float u) => Fx.Land(Vector3.Lerp(from, door, u) + side * (4 * u * (1 - u) * bow * len));
            var steps = Mathf.Max(1, Mathf.RoundToInt(len / Stride));
            for (var i = 0; i < steps; i++)
            {
                Vector3 a = On(i / (float)steps), c = On((i + 1) / (float)steps), d = Fx.Flat(c - a);
                if (d.magnitude < 0.3f) continue;
                Lay(false, (a + c) / 2, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg + flip++ % 2 * 180, wide, d.magnitude * 1.3f + 0.4f);
                net.Add(c);
            }
            Lay(true, Fx.Land(door), b.Pos.x * 40, b.Kind == Site.Kitchen ? 5 : 3.4f, b.Kind == Site.Kitchen ? 5 : 3.4f);
        }
        if (t.Level >= 3) Todo.Enqueue((root, () => Street(t, p, root, net, home)));
    }

    // One piece of it: the soil, and no grass on it.
    static void Tread(Transform root, bool spot, Vector3 at, float yaw, float w, float l, float worn)
    {
        var x = Root(spot ? "Spot" : "Way", at);
        x.SetParent(root, true);
        x.rotation = Quaternion.Euler(0, yaw, 0);
        var go = new GameObject("Soil");
        go.transform.SetParent(x, false);
        go.transform.localRotation = Quaternion.Euler(90, 0, 0);
        var d = go.AddComponent<DecalProjector>();
        d.material = spot ? _spot : _way;
        d.size = new Vector3(w, l, 3);
        d.pivot = Vector3.zero;
        d.drawDistance = 80;
        d.fadeScale = 0.8f;
        d.fadeFactor = worn;
        d.startAngleFade = d.endAngleFade = 180;
        if (!Buildings.Grass) return;
        var bare = Object.Instantiate(Buildings.Grass, x).transform;
        bare.localPosition = Vector3.zero;
        bare.localScale = new Vector3(w * 0.5f, 1.4f, l * (spot ? 0.5f : 0.92f));
    }

    // Torches beside the ways, well apart from each other, where nothing else stands.
    static void Street(Town t, Place p, Transform root, List<Vector3> net, Vector3 home)
    {
        var lit = new List<Vector3>();
        var most = t.Level * 2 - 2;
        foreach (var x in net.OrderByDescending(x => (x - home).sqrMagnitude))
        {
            if (lit.Count >= most) break;
            var to = Fx.Flat(x - home);
            if (to.magnitude < 9) continue;
            var at = Fx.Land(x + new Vector3(to.z, 0, -to.x).normalized * 1.5f);
            if (lit.Exists(o => (o - at).sqrMagnitude < 11 * 11) || Jobs.Wet(at) || !Clear(at)) continue;
            lit.Add(at);
            var pole = Root("Torch", at);
            pole.SetParent(root, true);
            pole.rotation = Quaternion.Euler(Mathf.Sin(at.x) * 3, at.z * 50, Mathf.Cos(at.x) * 3);
            Torch(pole, p.Street, true);
            Spare(pole.gameObject, 0.014f);
        }
    }
}
