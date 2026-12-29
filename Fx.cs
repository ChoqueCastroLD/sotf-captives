using System.Collections;
using FMOD.Studio;
using RedLoader;
using Sons.Gameplay;
using Sons.Gui.Input;
using Sons.Items.Core;
using Sons.Weapon;
using SonsSdk;
using TheForest.Utils;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Captives;

public static class Fx
{
    public const string RopeBind = "event:/player/foley/new_pickups/pickup_rope";
    // rope_slide is a looping event: played as a one-shot it never stops. build_rope is a short one-shot.
    public const string RopeSlide = "event:/SotF Events/player sounds/Build Sounds/build_rope";
    public const string Hammer = "event:/player/build/hammer";
    public const string Drop = "event:/player/build/place_item_on_rack";
    public const string Snap = "event:/player/actions/impacts/axe_rope";
    public const string Eating = "event:/mutants/mutant_eating";
    public const string Hit = "event:/combat/weapons/club/club_crafted_hits_flesh";
    public const string Slap = "event:/combat/weapons/club/arm_hits_flesh";
    public const string Cloth = "event:/player/foley/new_pickups/pickup_cloth";
    public const string Chop = "event:/combat/weapons/axe/axe_crafted_hits_tree";
    public const string LogUp = "event:/SotF Events/player sounds/Foley/Log Pickup";
    public const string LogDown = "event:/SotF Events/player sounds/Build Sounds/log_drop_on_ground";
    public const string Splash = "event:/player/foley/water/player_splash";
    public const string BodyFall = "event:/mutants/foley/Body_fall";
    // (Our own: see Tones.)
    public const string Drum = "tone:drum", Horn = "tone:horn", Static = "tone:radio";

    // Host sounds are also played for the other players.
    public static EventInstance Sound(string path, Vector3 position)
    {
        Net.SendSound(path, position);
        return PlayLocal(path, position);
    }

    public static EventInstance PlayLocal(string path, Vector3 position)
    {
        if (!path.StartsWith("tone:")) return !Camp.Ds && FMOD_StudioSystem.TryGetInstance(out var fmod, false) ? fmod.PlayOneShot(path, position, null) : default;
        Tones.Play(path.Substring(5), position);
        return default;
    }

    public static void Stop(EventInstance e)
    {
        if (e.isValid()) e.stop(STOP_MODE.ALLOWFADEOUT);
    }

    // The game's own chips and splashes; it shows them to the other players by itself.
    public static void Chips(Vector3 at, Vector3 from)
    {
        try { ImpactEffectManager.SpawnTreeImpact(at, Quaternion.LookRotation(Flat(from - at) + Vector3.up * 0.2f), true); }
        catch (Exception e) { Captives.Once(e); }
    }

    public static void Splashes(Vector3 at)
    {
        try { ImpactEffectManager.SpawnSurfaceImpactObject(ImpactEffectManager.ParticleType.WaterImpact, at, Quaternion.LookRotation(Vector3.up), Vector3.zero, true); }
        catch (Exception e) { Captives.Once(e); }
    }

    // ---- prompts ----

    static Texture _hand;
    static bool _handSearched;

    // One scan for the hand icon (FindObjectsOfTypeAll is ~150 ms), even if it isn't found.
    public static Texture Icon(int item)
    {
        if (item > 0) return ItemDatabaseManager.ItemById(item)?._uiData?._icon;
        if (!_hand && !_handSearched)
        {
            _handSearched = true;
            _hand = Resources.FindObjectsOfTypeAll<Texture2D>().FirstOrDefault(t => t.name == "PushHandIcon");
        }
        return _hand;
    }

    public static void Prompt(ref Transform ui, Vector3 at, int item, string text, string id = "screen.interact", float dist = 4.5f)
    {
        text = Lang.Tr(text);
        var show = text != null;
        if (!ui)
        {
            if (!show) return;
            ui = SonsUiTools.CreateLinkUi(null, id, dist, true);
        }
        if (show)
        {
            var l = ui.GetComponent<LinkUiElement>();
            if (l._text != text || l._texture != Icon(item))
            {
                ui.gameObject.SetActive(false);
                l.SetApplyTexture(true);
                l.SetTexture(Icon(item));
                l._applyText = true;
                l.SetText(text);
            }
            ui.position = at;
        }
        if (ui.gameObject.activeSelf != show) ui.gameObject.SetActive(show);
    }

    // What the key does, in a few words right under it, in the prompt's own letters.
    static TextMeshProUGUI _words;
    static string _wordsText;
    static float _wordsAt;

    public static void Words(Transform ui, string text)
    {
        text = Lang.Tr(text);
        var go = text != null && Config.Words && ui && ui.gameObject.activeSelf && ui.GetComponent<LinkUiElement>() is { } l && l ? l.GetUiGameObject() : null;
        if (!go || !go.activeInHierarchy)
        {
            if (_words && _words.gameObject.activeSelf) _words.gameObject.SetActive(false);
            _wordsText = null;
            return;
        }
        if (!_words)
        {
            var canvas = new GameObject("CaptivesWords") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(canvas);
            var c = canvas.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = -1;
            var x = new GameObject("Words");
            x.transform.SetParent(canvas.transform, false);
            _words = x.AddComponent<TextMeshProUGUI>();
            if (go.GetComponentInChildren<TMP_Text>(true) is { } own && own) _words.font = own.font;
            _words.fontSize = 21;
            _words.alignment = TextAlignmentOptions.Top;
            _words.enableWordWrapping = false;
            _words.raycastTarget = false;
            _words.rectTransform.sizeDelta = new Vector2(900, 60);
            _words.rectTransform.pivot = new Vector2(0.5f, 1);
            // (A soft dark edge: it has to be read over snow and sand.)
            var m = new Material(_words.fontSharedMaterial) { hideFlags = HideFlags.HideAndDontSave };
            m.EnableKeyword("UNDERLAY_ON");
            m.SetColor("_UnderlayColor", new Color(0, 0, 0, 0.8f));
            m.SetFloat("_UnderlayOffsetX", 0.3f);
            m.SetFloat("_UnderlayOffsetY", -0.3f);
            m.SetFloat("_UnderlayDilate", 0.4f);
            m.SetFloat("_UnderlaySoftness", 0.5f);
            _words.fontSharedMaterial = m;
        }
        if (_wordsText != text)
        {
            // Not for what is only glanced at.
            if (_wordsText == null) _wordsAt = Time.unscaledTime + 0.12f;
            _words.text = _wordsText = text;
        }
        var a = Mathf.Clamp01((Time.unscaledTime - _wordsAt) / 0.15f);
        if (_words.alpha != a) _words.alpha = a;
        var t = _words.rectTransform;
        t.localScale = go.transform.lossyScale;
        t.position = go.transform.position + Vector3.up * (52 * go.transform.lossyScale.y);
        if (!_words.gameObject.activeSelf) _words.gameObject.SetActive(true);
    }

    // ---- models ----

    public static Transform Model(int id, float scale, Transform parent)
    {
        var root = new GameObject("Captives" + id).transform;
        if (parent) root.SetParent(parent, false);
        root.localScale = Vector3.one * scale;
        if (Camp.Ds) return root;
        var pickup = ItemTools.GetPickupPrefab(id == Radio.Id ? Radio.Handset : id)?.GetComponent<PickUp>();
        if (pickup && pickup._itemRenderable)
        {
            // (Without the glint that says "pick me up". It has to be told before it wakes.)
            root.gameObject.SetActive(false);
            var go = Object.Instantiate(pickup._itemRenderable.gameObject, root);
            foreach (var r in go.GetComponentsInChildren<ItemRenderable>(true)) r._useSheenMaterial = false;
            go.SetActive(true);
            root.gameObject.SetActive(true);
        }
        else if (ItemTools.GetPickupPrefab(id)?.Find("Renderer") is { } own && own && own.GetComponent<MeshFilter>() is { } mesh && mesh)
        {
            // (Logs have no model of their own to show: the mesh of the one on the ground.)
            var go = new GameObject("Renderer");
            go.transform.SetParent(root, false);
            go.transform.localScale = own.localScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = own.GetComponent<MeshRenderer>().sharedMaterials;
        }
        foreach (var c in root.GetComponentsInChildren<Collider>()) Object.Destroy(c);
        return root;
    }

    // A spear through the air, on this screen: it lands a little past its mark and is gone a moment later.
    public static void Throw(Vector3 from, Vector3 to)
    {
        if (!Camp.Ds) Fly(from, to).RunCoro();
    }

    static IEnumerator Fly(Vector3 from, Vector3 to)
    {
        var m = Model(474, 1, null);
        var secs = Mathf.Clamp((to - from).magnitude / 24, 0.12f, 1.2f);
        for (var t = 0f; t < 1 && m; t += Time.deltaTime / secs)
        {
            var p = Vector3.Lerp(from, to, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * secs * 1.4f);
            var next = Vector3.Lerp(from, to, t + 0.05f) + Vector3.up * (Mathf.Sin((t + 0.05f) * Mathf.PI) * secs * 1.4f);
            m.position = p;
            m.rotation = Quaternion.LookRotation(next - p) * Quaternion.Euler(90, 0, 0);
            yield return null;
        }
        yield return new WaitForSeconds(3);
        if (m) Object.Destroy(m.gameObject);
    }

    static readonly Dictionary<Color, Material> Cloths = new();
    static Mesh _band;

    static Texture2D _weave;

    // Rough cloth: threads both ways, dye that didn't take everywhere and the dirt of the woods. One metre of it, and it repeats.
    static Texture2D Weave
    {
        get
        {
            if (_weave) return _weave;
            const int n = 256;
            var px = new Color32[n * n];
            var dice = new System.Random(7);
            float[] Spots(int cells) => Enumerable.Range(0, cells * cells).Select(_ => (float)dice.NextDouble()).ToArray();
            float[] big = Spots(4), mid = Spots(11), slub = Spots(64);
            float At(float[] s, int cells, int x, int y)
            {
                float fx = x * cells / (float)n, fy = y * cells / (float)n;
                int x0 = (int)fx, y0 = (int)fy, x1 = (x0 + 1) % cells, y1 = (y0 + 1) % cells;
                float u = fx - x0, v = fy - y0;
                u = u * u * (3 - 2 * u);
                v = v * v * (3 - 2 * v);
                return Mathf.Lerp(Mathf.Lerp(s[y0 * cells + x0], s[y0 * cells + x1], u), Mathf.Lerp(s[y1 * cells + x0], s[y1 * cells + x1], u), v);
            }
            for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                {
                    var thread = ((x / 2 + y / 2) % 2 == 0 ? 0.05f : -0.05f) + 0.05f * (slub[y / 4 * 64 + x / 16] - 0.5f) + 0.05f * (slub[x / 4 * 64 + y / 16] - 0.5f);
                    var stain = 0.62f + 0.36f * At(big, 4, x, y) + 0.24f * (At(mid, 11, x, y) - 0.5f);
                    var l = Mathf.Clamp01(stain + thread);
                    // (Dirt is brown whatever the colour is.)
                    px[y * n + x] = new Color(l, l * 0.985f, l * 0.96f, 1);
                }
            _weave = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "CaptivesWeave", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            _weave.SetPixels32(px);
            _weave.Apply(true, true);
            return _weave;
        }
    }

    // What a colour looks like on a big old cloth: berries, soot and rust, not paint.
    public static Color Plain(Color c) => Color.Lerp(c, new Color(0.23f, 0.17f, 0.12f), 0.35f);

    public static Material Dyed(Color c)
    {
        if (Cloths.TryGetValue(c, out var m) && m) return m;
        m = new Material(Shader.Find("HDRP/Lit")) { name = "CaptivesCloth", hideFlags = HideFlags.HideAndDontSave };
        m.SetColor("_BaseColor", c);
        m.SetTexture("_BaseColorMap", Weave);
        m.SetFloat("_Smoothness", 0.08f);
        m.SetFloat("_DoubleSidedEnable", 1);
        m.EnableKeyword("_DOUBLESIDED_ON");
        m.SetFloat("_CullMode", 0);
        m.SetFloat("_CullModeForward", 0);
        m.doubleSidedGI = true;
        return Cloths[c] = m;
    }

    // A strip of cloth tied around an arm: the wrap, a knot and two loose ends. One metre across; scaled to the arm.
    static Mesh Band()
    {
        if (_band) return _band;
        var v = new List<Vector3>();
        var t = new List<int>();
        const int n = 20;
        void Quad(int a, int b, int c, int d) { t.AddRange(new[] { a, b, c, c, b, d }); }
        for (var i = 0; i <= n; i++)
        {
            var a = i * Mathf.PI * 2 / n;
            var wave = Mathf.Sin(a * 3) * 0.03f;
            foreach (var (y, r) in new[] { (-0.42f, 0.98f), (-0.1f, 1.08f), (0.2f, 1.07f), (0.42f, 0.97f) }) v.Add(new Vector3(Mathf.Cos(a) * r, y + wave, Mathf.Sin(a) * r));
        }
        for (var i = 0; i < n; i++) for (var k = 0; k < 3; k++) Quad(i * 4 + k, i * 4 + k + 1, i * 4 + 4 + k, i * 4 + 5 + k);
        // The knot.
        var o = v.Count;
        foreach (var p in new[] { new Vector3(1.0f, -0.2f, -0.2f), new Vector3(1.0f, 0.2f, -0.2f), new Vector3(1.0f, -0.2f, 0.2f), new Vector3(1.0f, 0.2f, 0.2f), new Vector3(1.4f, 0, 0) }) v.Add(p);
        foreach (var x in new[] { 0, 1, 4, 1, 3, 4, 3, 2, 4, 2, 0, 4 }) t.Add(o + x);
        // The loose ends, hanging down.
        foreach (var s in new[] { -1f, 1f })
        {
            o = v.Count;
            foreach (var p in new[] { new Vector3(1.2f, 0.1f, 0), new Vector3(1.2f, -0.1f, s * 0.25f), new Vector3(1.35f, -0.9f, s * 0.2f), new Vector3(1.3f, -0.85f, s * 0.55f), new Vector3(1.25f, -1.7f, s * 0.35f), new Vector3(1.2f, -1.5f, s * 0.7f) }) v.Add(p);
            Quad(o, o + 1, o + 2, o + 3);
            Quad(o + 2, o + 3, o + 4, o + 5);
        }
        _band = new Mesh { name = "CaptivesBand", hideFlags = HideFlags.HideAndDontSave };
        _band.vertices = v.ToArray();
        _band.triangles = t.ToArray();
        _band.RecalculateNormals();
        _band.RecalculateBounds();
        return _band;
    }

    // Around a limb between two bones, a part of the way down it.
    public static GameObject Strip(Transform from, Transform to, float along, float radius, Color c)
    {
        var go = new GameObject("CaptivesStrip");
        go.transform.SetParent(from, false);
        var d = from.InverseTransformPoint(to.position);
        go.transform.localPosition = d * along;
        go.transform.localRotation = Quaternion.FromToRotation(Vector3.down, d.normalized);
        go.transform.localScale = new Vector3(radius, radius * 0.75f, radius);
        go.AddComponent<MeshFilter>().sharedMesh = Band();
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = Dyed(c);
        return go;
    }

    // ---- places ----

    // The ground below a point. from: the height to look down from (default 4 m above p).
    // (Not anybody standing there: held things, ragdolls, players, creatures and what pushes the bushes aside for them.)
    const int Bodies = 1 << 15 | 1 << 16 | 1 << 17 | 1 << 18 | 1 << 19 | 1 << 20;

    public static Vector3 Ground(Vector3 p, float? from = null)
    {
        var start = from is { } y ? new Vector3(p.x, y, p.z) : p + Vector3.up * 4;
        var me = LocalPlayer.Transform;
        var best = float.MaxValue;
        var at = p;
        foreach (var h in Physics.RaycastAll(start, Vector3.down, 30, ~Bodies, QueryTriggerInteraction.Ignore))
        {
            if (h.distance >= best) continue;
            var t = h.collider.transform;
            if (me && t.IsChildOf(me) || h.collider.GetComponentInParent<Sons.Ai.Vail.VailActor>()) continue;
            best = h.distance;
            at = h.point;
        }
        return at;
    }

    // The lie of the land there, whatever stands on it.
    public static Vector3 Land(Vector3 p)
    {
        if (Terrain.activeTerrain is { } t && t) p.y = t.SampleHeight(p) + t.transform.position.y;
        return p;
    }

    // The game goes by the last cave mouth somebody came through, and a death or a teleport skips those: what stands
    // on the terrain is outside, whatever it says.
    public static int Area(Vector3 at, int area) => area != 0 && Terrain.activeTerrain is { } t && t && at.y > Land(at).y - 1.5f ? 0 : area;

    public static Vector3 Flat(Vector3 v) => new(v.x, 0, v.z);
}
