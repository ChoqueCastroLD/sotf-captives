using FMOD.Studio;
using Sons.Gui;
using Sons.Gui.Input;
using Sons.Gameplay;
using Sons.Items.Core;
using Sons.Weapon;
using SonsSdk;
using TheForest.Utils;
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

    // Host sounds are also played for the other players.
    public static EventInstance Sound(string path, Vector3 position)
    {
        Net.SendSound(path, position);
        return PlayLocal(path, position);
    }

    public static EventInstance PlayLocal(string path, Vector3 position) => FMOD_StudioSystem.TryGetInstance(out var fmod, false) ? fmod.PlayOneShot(path, position, null) : default;

    public static void Stop(EventInstance e)
    {
        if (e.isValid()) e.stop(STOP_MODE.ALLOWFADEOUT);
    }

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
        if (!ui) ui = SonsUiTools.CreateLinkUi(null, id, dist, true);
        var show = text != null;
        if (show)
        {
            var l = ui.GetComponent<LinkUiElement>();
            var icon = Icon(item);
            if (l._texture != icon || l._text != text)
            {
                ui.gameObject.SetActive(false);
                l.SetApplyTexture(true);
                l.SetTexture(icon);
                l._applyText = true;
                l.SetText(text);
            }
            ui.position = at;
        }
        if (ui.gameObject.activeSelf != show) ui.gameObject.SetActive(show);
    }

    public static void Say(string text) { if (HudGui._instance) HudGui._instance.DisplayGeneralMessage(text, 3, null); }

    public static string ItemName(int id) => ItemDatabaseManager.ItemById(id)?._uiData?._title ?? "food";

    public static Transform Model(int id, float scale, Transform parent)
    {
        var root = new GameObject("Captives" + id).transform;
        if (parent) root.SetParent(parent, false);
        var pickup = ItemTools.GetPickupPrefab(id)?.GetComponent<PickUp>();
        if (pickup && pickup._itemRenderable) Object.Instantiate(pickup._itemRenderable.gameObject, root).SetActive(true);
        root.localScale = Vector3.one * scale;
        foreach (var c in root.GetComponentsInChildren<Collider>()) Object.Destroy(c);
        return root;
    }

    public static LineRenderer Rope()
    {
        var line = Object.Instantiate(ItemDatabaseManager.ItemById(474)._heldPrefab.GetComponent<RangedWeapon>()._trajectoryPathPrefab).GetComponent<LineRenderer>();
        line.name = "CaptiveRope";
        line.useWorldSpace = true;
        line.widthCurve = new AnimationCurve(new Keyframe(0, 1), new Keyframe(1, 1));
        line.widthMultiplier = 0.025f;
        line.positionCount = 12;
        line.material.SetColor("_UnlitColor", new Color(0.42f, 0.33f, 0.2f, 1f));
        Object.DontDestroyOnLoad(line.gameObject);
        return line;
    }

    public static void Hang(LineRenderer line, Vector3 a, Vector3 b, float length)
    {
        var sag = Mathf.Min(0.35f, Mathf.Sqrt(Mathf.Max(0, length * length - (b - a).sqrMagnitude)) * 0.5f);
        for (var i = 0; i < line.positionCount; i++)
        {
            var t = i / (line.positionCount - 1f);
            line.SetPosition(i, Vector3.Lerp(a, b, t) + Vector3.down * (sag * 4 * t * (1 - t)));
        }
    }

    // from: the height to look down from (default 4 m above p).
    public static Vector3 Ground(Vector3 p, float? from = null)
    {
        var start = from is { } y ? new Vector3(p.x, y, p.z) : p + Vector3.up * 4;
        var me = LocalPlayer.Transform;
        foreach (var h in Physics.RaycastAll(start, Vector3.down, 30, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
            if ((!me || !h.collider.transform.IsChildOf(me)) && !h.collider.GetComponentInParent<Sons.Ai.Vail.VailActor>()) return h.point;
        return p;
    }

    public static Vector3 Hand(Transform t = null)
    {
        t ??= LocalPlayer.Transform;
        return t.position + t.up * 1.05f + t.right * 0.28f + t.forward * 0.25f;
    }

    public static Vector3 Flat(Vector3 v) => new(v.x, 0, v.z);
}
