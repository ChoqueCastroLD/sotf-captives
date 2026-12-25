using Sons.Ai.Vail;
using Sons.Wearable.Armour;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Captives;

// What a captive carries and wears.
public partial class Captive
{
    Transform _grip, _weapon, _carry;
    Renderer[] _native = Array.Empty<Renderer>();
    int _shownWeapon = -1, _shownArmor = -1;
    float _recount, _clean;

    // ---- weapons ----

    // Supported weapons: how the model turns so its long axis runs out of the fist, where the hand holds it
    // along that axis, and the damage multiplier.
    static readonly Vector3 Y = Vector3.zero, Z = new(-90, 0, 0), X = new(0, 0, -90);
    public static readonly Dictionary<int, (Vector3 turn, float grip, float hit)> Weapons = new()
    {
        [392] = (Z, -0.45f, 1.2f), // stick
        [480] = (X, -0.1f, 1.2f), // severed arm
        [481] = (X, -0.15f, 1.3f), // severed leg
        [380] = (Y, -0.02f, 1.3f), // combat knife
        [405] = (Z, -0.14f, 1.4f), // bone
        [477] = (Y, -0.27f, 1.4f), // crafted club
        [503] = (Z, -0.25f, 1.4f), // torch
        [525] = (new(180, 0, 0), -0.45f, 1.4f), // golf putter: its model points the other way
        [485] = (Z, -0.35f, 1.5f), // shovel
        [359] = (Z, 0f, 1.6f), // machete
        [474] = (Z, -0.3f, 1.6f), // crafted spear
        [356] = (Y, -0.11f, 1.7f), // modern axe
        [379] = (Z, -0.05f, 1.7f), // tactical axe
        [431] = (Y, -0.11f, 1.9f), // fire axe
        [367] = (Y, -0.1f, 2.0f), // katana
    };

    public static readonly int[] Axes = { 356, 379, 431 };
    public bool HasAxe => Axes.Contains(R.Weapon);

    // The cannibal weapon bone's pose in the left hand (female bodies have no weapon bone).
    public static Vector3 GripPos = new(-0.095f, -0.035f, 0.009f), GripRot = new(72.8f, 307f, 348.6f);

    public float Hit => (Weapons.TryGetValue(R.Weapon, out var w) ? w.hit : 1) * (R.WeaponPlated ? 1.25f : 1);

    // What the body came with: its own weapon and the parts of its outfit.
    void Worn(Dictionary<string, Transform> bones)
    {
        var native = bones.GetValueOrDefault("C1:l_handWeapon0_SC");
        _native = native ? native.GetComponentsInChildren<Renderer>(true).ToArray() : Array.Empty<Renderer>();
        _shownWeapon = _shownArmor = -1;
        _bones = bones;
    }

    Dictionary<string, Transform> _bones = new();

    // Tied hands hold nothing: what it came with is out of sight until it is a thrall (or gets away).
    void Bare(bool leaves = false)
    {
        var hide = !leaves && (R.Weapon > 0 && Weapons.ContainsKey(R.Weapon) || R.Stage <= Stage.Tied);
        foreach (var r in _native) if (r && r.forceRenderingOff != hide) r.forceRenderingOff = hide;
    }

    public void Arm()
    {
        Bare();
        if (!A || !_handL || _shownWeapon == R.Weapon && (R.Weapon == 0 || _weapon)) return;
        Unarm();
        _shownWeapon = R.Weapon;
        if (!Weapons.TryGetValue(R.Weapon, out var w)) return;
        _grip = new GameObject("CaptivesGrip").transform;
        _grip.SetParent(_handL, false);
        _grip.localPosition = GripPos;
        _grip.localRotation = Quaternion.Euler(GripRot);
        _weapon = Fx.Model(R.Weapon, 1, _grip);
        _weapon.localRotation = Quaternion.Euler(w.turn);
        _weapon.localPosition = new Vector3(0, -w.grip, 0);
        _clean = Time.time + 1;
        if (_hidden) Shown();
        if (Camp.Host && _changed is { Hit: >= 0 }) Strength();
    }

    void Unarm()
    {
        if (_grip) Object.Destroy(_grip.gameObject);
        _grip = _weapon = null;
        _shownWeapon = -1;
    }

    // Item models stream in after Fx.Model returns, bringing their colliders: strip them once they are there.
    void Clean()
    {
        _clean = 0;
        var loading = false;
        foreach (var m in _tokens.Select(g => g ? g.transform : null).Append(_weapon).Append(_carry))
        {
            if (!m) continue;
            foreach (var c in m.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
            loading |= m.GetComponentsInChildren<Renderer>(true).Length == 0;
        }
        if (loading) _clean = Time.time + 1;
    }

    // What it holds in its right hand (a log goes on its shoulder).
    void Carry(int id)
    {
        if (CarryId == id && (id == 0) == !_carry) return;
        CarryId = id;
        if (_carry) Object.Destroy(_carry.gameObject);
        _carry = null;
        if (id == 0 || !_hand) return;
        if (id == Log && _upR)
        {
            _carry = Fx.Model(id, 1, A.transform);
            Shoulder();
        }
        else
        {
            _carry = Fx.Model(id, 1, _hand);
            _carry.localPosition = Vector3.zero;
        }
        _clean = Time.time + 1;
        if (_hidden) Shown();
    }

    // Where a log lies: from the right shoulder, sideways, up and forward; and where the hand holds it, along and around it.
    // On those who walk on all fours: how far above the chest.
    public static Vector3 LogAt = new(0.2f, 0.2f, 0.12f), LogTurn = new(3, 2, 0), LogHand = new(0.2f, 0.06f, 0.32f);
    public static float LogBack = 0.26f;

    // The log goes along the way it walks, with an arm over it. On all fours it lies along the back.
    void Shoulder()
    {
        if (!_carry || !_upR) return;
        var r = A.transform.rotation;
        var at = _upR.position + r * LogAt;
        var turn = r * Quaternion.Euler(LogTurn);
        var bent = 0f;
        if (_hip && _chest)
        {
            var back = _chest.position - _hip.position;
            bent = Mathf.InverseLerp(0.8f, 0.45f, back.normalized.y);
            if (bent > 0)
            {
                at = Vector3.Lerp(at, _chest.position - back * 0.35f + Vector3.up * LogBack, bent);
                turn = Quaternion.Slerp(turn, Quaternion.LookRotation(back), bent);
            }
        }
        _carry.SetPositionAndRotation(at, turn);
        if (bent < 1 && _lowR && _hand) Ik(_upR, _lowR, _hand, Vector3.Lerp(_carry.TransformPoint(LogHand), _hand.position, bent));
    }

    // ---- far away ----

    VailActorLods.LodGroup _lod;
    float _lodAt;
    bool _hidden;

    // Past some distance the game stops drawing a body: what we hung on it goes with it.
    void Drawn()
    {
        _lodAt = Time.time + 0.4f;
        var hidden = A && _lod != null && !_lod._visible;
        if (hidden == _hidden) return;
        _hidden = hidden;
        Shown();
    }

    void Shown()
    {
        if (_grip) _grip.gameObject.SetActive(!_hidden);
        if (_carry) _carry.gameObject.SetActive(!_hidden);
        foreach (var g in _tokens) if (g) g.SetActive(!_hidden);
    }

    // ---- armour ----

    // Chest and head first, then forearms, shins, thighs and upper arms.
    static readonly int[] ArmorOrder = { 1, 0, 4, 5, 8, 9, 6, 7, 2, 3 };
    public const int ArmorMax = 10, ArmorPerItem = 2;

    NpcArmourSystem Suit => A ? A._armorSystem?.TryCast<NpcArmourSystem>() : null;

    public bool CanArmor => Suit is { } s && s._armourSlots != null && s._armourSlots.Length >= ArmorMax;

    static bool On(NpcArmourSystem.ArmourSlotInfo i) => i != null && i._piece && i._slot && i._slot.activeInHierarchy;

    public int Pieces()
    {
        var n = 0;
        if (Suit is { } s && s._armourSlots != null) foreach (var i in s._armourSlots) if (On(i)) n++;
        return n;
    }

    // A piece that soaks a whole hit breaks with no health lost, so Hurt() never sees it: recount after any break.
    [HarmonyLib.HarmonyPatch(typeof(NpcArmourSystem), nameof(NpcArmourSystem.Sons_Ai_Vail_IArmorSystem_BreakArmorSlot))]
    static class PieceBroke
    {
        static void Postfix(NpcArmourSystem __instance)
        {
            foreach (var c in Camp.All) if (c.R.Armor > 0 && c.Suit is { } s && s.Pointer == __instance.Pointer) c._recount = Time.time + 1;
        }
    }

    public void AddArmor()
    {
        R.Armor = Mathf.Min(ArmorMax, (R.Armor < 0 ? Pieces() : R.Armor) + ArmorPerItem);
        Dress();
        if (A && Pieces() < R.Armor) _shownArmor = R.Armor = Pieces();
    }

    // Shows exactly R.Armor pieces (the game's own creepy armour, so hits still break them).
    public void Dress()
    {
        if (R.Armor < 0 || _shownArmor == R.Armor || !CanArmor) return;
        _shownArmor = R.Armor;
        var ar = Suit;
        try
        {
            // Only add the missing pieces and switch off the extras. SetArmorLevel would destroy the pieces already
            // worn at the end of the frame, after this loop had counted them as on.
            for (var k = 0; k < ArmorMax; k++)
            {
                var inf = ar._armourSlots[ArmorOrder[k]];
                if (inf == null || !inf._slot) continue;
                var on = On(inf);
                if (k < R.Armor && !on)
                {
                    var slot = inf._slot.GetComponent<NpcArmourSlot>();
                    // The lightest tier that has a model: regular cannibals keep an empty first tier.
                    var tiers = slot ? slot._armorTierPieces : null;
                    var ti = -1;
                    for (var t = 0; tiers != null && t < tiers.Count && ti < 0; t++) if (tiers[t] != null && tiers[t].ArmourPiece) ti = t;
                    if (ti < 0) continue;
                    var tp = tiers[ti];
                    inf._slot.SetActive(true);
                    tp.Enabled = true; // a tier the body didn't roll stays switched off and spawns nothing
                    slot.SpawnArmourPiece(tp);
                    if (!tp.PieceInstance) continue;
                    inf.SetupArmourPiece(tp.PieceInstance, ArmorOrder[k], ar._animationRoot);
                    inf.SetActive(true);
                    inf.ShowRenderer(true);
                }
                else if (k >= R.Armor && on)
                {
                    inf.SetActive(false);
                    inf.ShowRenderer(false);
                }
            }
        }
        catch (Exception e) { RedLoader.RLog.Warning("[Captives] armour: " + e.Message); }
    }
}
