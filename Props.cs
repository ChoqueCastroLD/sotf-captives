using Sons.Ai.Vail.StimuliTypes;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Captives;

// The rest of what shows: who lies in a grave, and the fires.
static partial class Scenery
{
    // ---- graves ----

    // Empty: the lid leans beside it. Once somebody lies there: earth over it, a skull, the colony's colours on the cross
    // and what they fought with.
    public static void Bury(Building b)
    {
        if (Camp.Ds || !b.Root) return;
        var dead = Graves.In(b);
        var state = dead?.Id ?? -1;
        if (b.Grave && b.Shown == state) return;
        b.Shown = state;
        if (b.Grave) Object.Destroy(b.Grave);
        var g = b.Grave = new GameObject("CaptivesGrave");
        var root = g.transform;
        root.SetParent(b.Root, false);
        if (dead == null)
        {
            if (Shapes.Fetch("CoffinBMesh", out var lid)) Add(root, lid.Mesh, lid.Mats, new Vector3(0.86f, 0.24f, 0.05f), Quaternion.Euler(0, 4, 118), Vector3.one);
            return;
        }
        if (Shapes.Has("DirtPileAMeshLOD2", out var earth))
        {
            Add(root, earth.Mesh, earth.Mats, new Vector3(-0.05f, 0.02f, 0.02f), Quaternion.identity, new Vector3(0.82f, 1.25f, 1.62f));
            Add(root, earth.Mesh, earth.Mats, new Vector3(0.05f, 0, -0.15f), Quaternion.Euler(0, 180, 0), new Vector3(0.74f, 1.3f, 1.35f));
        }
        for (var i = 0; i < Skull.Length; i++)
            if (Shapes.Has(Skull[i], out var f)) Add(root, f.Mesh, f.Mats, new Vector3(0, i == 0 ? 0.55f : 0.43f, i == 0 ? -0.74f : -0.68f), Quaternion.Euler(8, 0, 0), Vector3.one);
        var cloth = new[] { Fx.Dyed(Fx.Plain(b.Town?.Dye ?? Color.gray)) };
        Add(root, Pennant, cloth, new Vector3(0.12f, 0.93f, -1.17f), Quaternion.Euler(0, 0, -62), new Vector3(0.8f, 0.8f, 0.8f));
        if (dead.Weapon > 0)
        {
            var w = Fx.Model(dead.Weapon, 1, root);
            w.localPosition = new Vector3(0.12f, 0.5f, 0.2f);
            w.localRotation = Quaternion.Euler(0, 172, 0);
            Bare.Add((w.gameObject, Time.time + 1, 2));
        }
        else Spare(g, 0.012f);
    }

    // ---- fires ----

    static GameObject _flame;

    // (The game's own wall torch lends its flame.)
    public static void Borrow(GameObject torch)
    {
        if (!_flame && torch && torch.transform.Find("FireLight") is { } f && f) _flame = f.gameObject;
    }

    // Along the way "up" points, size 1 is a torch.
    static GameObject Flame(Transform parent, Vector3 at, float size, bool light, bool wrap)
    {
        if (!_flame) return null;
        var go = Object.Instantiate(_flame, parent);
        go.name = "CaptivesFire";
        var t = go.transform;
        t.localPosition = at;
        t.localRotation = Quaternion.Euler(-90, 0, 0);
        t.localScale = Vector3.one * size;
        foreach (var s in go.GetComponentsInChildren<LightStimuli>(true)) Object.Destroy(s);
        foreach (var l in go.GetComponentsInChildren<Light>(true))
            if (light) l.shadows = LightShadows.None;
            else Object.Destroy(l.gameObject);
        if (!wrap) foreach (var n in new[] { "TorchFireWrapLOD0", "TorchFireWrapLOD1" }) if (t.Find(n) is { } w && w) Object.Destroy(w.gameObject);
        go.SetActive(false);
        return go;
    }

    static void Torch(Transform x, List<GameObject> fires, bool light)
    {
        Pole(x, 1.55f, 1.5f);
        if (Flame(x, new Vector3(0, 1.38f, 0), 1.15f, light, true) is { } f) fires.Add(f);
    }

    // They burn from dusk till dawn; the one under the pot whenever somebody cooks.
    static void Fires(Vector3 eye)
    {
        var dark = Camp.Hour is >= 18.5f or < 6.5f;
        foreach (var p in Places.Values)
        {
            foreach (var f in p.Fires) if (f && f.activeSelf != dark) f.SetActive(dark);
            foreach (var f in p.Street) if (f && f.activeSelf != dark) f.SetActive(dark);
        }
        Lamps(eye, dark);
        foreach (var b in Buildings.All)
        {
            if (b.Kind != Site.Kitchen || !b.Root) continue;
            var near = (b.Pos - eye).sqrMagnitude < 70 * 70;
            if (near && !b.Fire && _flame)
            {
                b.Fire = new GameObject("CaptivesHearth");
                b.Fire.transform.SetParent(b.Root, false);
                for (var i = 0; i < 3; i++) Flame(b.Fire.transform, Quaternion.Euler(0, 30 + i * 120, 0) * new Vector3(0, 0.02f, 0.3f), 1.5f, i == 0, false)?.SetActive(true);
                if (Shapes.Fetch("BloodMesh", out var soup)) Add(b.Root, soup.Mesh, soup.Mats, new Vector3(0, 0.62f, 0), Quaternion.identity, new Vector3(1, 0.95f, 1));
            }
            if (!b.Fire) continue;
            var lit = near && b.Town != null && Camp.Hour is >= 17.5f and < 22.5f;
            if (near && !lit) foreach (var c in Camp.All) if (c.A && c.Busy == Order.Tend && (c.Pos - b.Pos).sqrMagnitude < 2.6f * 2.6f) lit = true;
            if (b.Fire.activeSelf != lit) b.Fire.SetActive(lit);
        }
    }

    static void Rest(Vector3 eye)
    {
        Fires(eye);
        if (Stale.Count == 0) return;
        // (Those too far away wait until somebody comes.)
        var wait = new HashSet<int>();
        foreach (var b in Buildings.All)
            if (b.Kind == Site.Storehouse && b.Root && b.Town is { } t && Stale.Contains(t.Id) && ((b.Pos - eye).sqrMagnitude >= See * See || !Stack(b))) wait.Add(t.Id);
        Stale.Clear();
        Stale.UnionWith(wait);
    }
}
