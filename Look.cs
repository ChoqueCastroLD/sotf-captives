using Sons.Ai.Vail;
using Sons.Characters;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Captives;

// The game's own wardrobe: every cannibal body carries all of its outfits, switched off. A thrall wears the ones you pick.
public static class Wardrobe
{
    // One choice: what it is called, the pieces it switches on and, for a garment with several prints, which one.
    public readonly record struct Outfit(string Name, string[] Pieces, string Print = null);

    static Outfit O(string name, params string[] pieces) => new(name, pieces);
    static Outfit P(string name, string piece, string print) => new(name, new[] { piece }, print);

    static readonly Outfit Bare = O("nothing");

    const string Polo = "C1:CannibalOutfitPoloMesh", Pullover = "C1:CannibalOutfitPulloverAMesh", Shirt = "C1:CannibalOutfitPulloverShirtMesh", Pants = "C1:CannibalOutfitPantsMesh",
        Short = "C1:CannibalOutfitShortDressMesh", Sequins = "C1:CannibalOutfitSequinsDressAMesh", Fur = "C1:Fursuit";

    static readonly Outfit[] MenTop =
    {
        Bare, O("hide straps", "C1:_1_LP3"), O("hide vest", "C1:_2_LP3"), O("bone vest", "C1:_3_LP3"), O("hide wraps", "C1:_4_LP3"), O("tribal hides", "C1:_5_LP3"),
        O("leather jacket", "C1:CannibalOutfitLeatherJacketA"),
        P("polo, navy", Polo, "CannibalOutfitPoloAB"), P("polo, striped", Polo, "CannibalOutfitPoloBA"), P("polo, checked", Polo, "CannibalOutfitPoloBB"), P("polo, mustard", Polo, "CannibalOutfitPoloCA"),
        P("polo, green and white", Polo, "CannibalOutfitPoloCB"), P("polo, pink", Polo, "CannibalOutfitPoloDA"), P("polo, green", Polo, "CannibalOutfitPoloEA"),
        P("jumper, navy", Pullover, "CannibalOutfitPulloverAA"), P("jumper, brown", Pullover, "CannibalOutfitPulloverAB"), P("jumper, black", Pullover, "CannibalOutfitPulloverAC"), P("jumper, wool", Pullover, "CannibalOutfitPulloverB"),
        P("ragged shirt, blue", Shirt, "CannibalOutfitPulloverShirtA"), P("ragged shirt, purple", Shirt, "CannibalOutfitPulloverShirtB"), P("ragged shirt, green", Shirt, "CannibalOutfitPulloverShirtC"),
    };

    static readonly Outfit[] MenLegs =
    {
        O("loincloth", "C1:CannibalOutfitLoincloth"),
        P("trousers, black", Pants, "CannibalOutfitPantsAA"), P("trousers, green", Pants, "CannibalOutfitPantsAB"), P("trousers, olive", Pants, "CannibalOutfitPantsAC"),
        P("trousers, maroon", Pants, "CannibalOutfitPantsBA"), P("jeans", Pants, "CannibalOutfitPantsBB"),
    };

    static readonly Outfit[] WomenTop =
    {
        O("hide dress", "C1:_7_LP1"), O("hide wraps", "C1:_9_LP1"),
        P("short dress, blue", Short, "CannibalOutfitShortDressAlbedoA"), P("short dress, red", Short, "CannibalOutfitShortDressAlbedoB"), P("short dress, green", Short, "CannibalOutfitShortDressAlbedoC"), P("short dress, dark", Short, "CannibalOutfitShortDressAlbedoD"),
        O("white dress", "C1:CannibalOutfitWhiteDressMeshLOD0"),
        P("sequin dress, green", Sequins, "CannibalOutfitSequinsDressAA"), P("sequin dress, red", Sequins, "CannibalOutfitSequinsDressAB"), P("sequin dress, blue", Sequins, "CannibalOutfitSequinsDressAC"),
        P("sequin dress, gold", Sequins, "CannibalOutfitSequinsDressBA"), P("sequin dress, silver", Sequins, "CannibalOutfitSequinsDressBB"), P("sequin dress, black", Sequins, "CannibalOutfitSequinsDressBC"),
    };

    // What some of them come wearing: taken off with the rest when a top is picked, never on offer.
    public static readonly string[] Scraps = { "C1:_6_LP1", "C1:_8_LP1", "C1:_10_LP" };

    static readonly Outfit[] FurSets =
    {
        Bare,
        O("skin collar", Fur + "ScarfMesh"),
        O("skin vest", Fur + "TorsoMesh"),
        O("skin coat", Fur + "TorsoMesh", Fur + "ArmLMesh", Fur + "ArmRMesh"),
        O("skin vest and hood", Fur + "TorsoMesh", Fur + "TorsoDecoAMesh", Fur + "TorsoDecoBMesh", Fur + "ScarfMesh"),
        O("skin leggings", Fur + "LowerLegLMesh", Fur + "LowerLegRMesh", Fur + "ShoeLMesh", Fur + "ShoeRMesh"),
        O("full skin suit", Fur + "TorsoMesh", Fur + "ArmLMesh", Fur + "ArmRMesh", Fur + "LowerLegLMesh", Fur + "LowerLegRMesh", Fur + "ShoeLMesh", Fur + "ShoeRMesh", Fur + "ShortsMesh", Fur + "ScarfMesh"),
    };

    static readonly Outfit[] WomenTrinkets =
    {
        Bare, O("mask", "C1:cb_mask_accessories"), O("tooth necklace", "C1:cb_tooth_necklace_accessories"), O("jaw necklace", "C1:cb_mandible_necklace_accessories"),
        O("bracelet and anklet", "C1:cb_braclet_accessories", "C1:cb_anklet_accessories"),
        O("all of it", "C1:cb_mask_accessories", "C1:cb_tooth_necklace_accessories", "C1:cb_braclet_accessories", "C1:cb_anklet_accessories"),
    };

    static readonly Outfit[] GiantTop = { O("hides", "clothes_3") };

    // Body paint and cloth: a colour laid over the body's own.
    public static readonly (string Name, Color Tint)[] Paints =
    {
        ("none", Color.white), ("white ash", new Color(1.9f, 1.85f, 1.75f)), ("charcoal", new Color(0.28f, 0.28f, 0.3f)), ("war red", new Color(0.72f, 0.33f, 0.27f)), ("river blue", new Color(0.42f, 0.6f, 0.9f)),
        ("moss green", new Color(0.48f, 0.7f, 0.4f)), ("ochre", new Color(1f, 0.76f, 0.4f)), ("violet", new Color(0.66f, 0.46f, 0.8f)),
    };

    public static readonly (string Name, Color Tint)[] Bands =
    {
        ("none", Color.clear), ("red", new Color(0.4f, 0.05f, 0.04f)), ("blue", new Color(0.05f, 0.18f, 0.6f)), ("green", new Color(0.08f, 0.38f, 0.1f)), ("yellow", new Color(0.8f, 0.58f, 0.06f)),
        ("white", new Color(0.8f, 0.8f, 0.78f)), ("black", new Color(0.03f, 0.03f, 0.03f)), ("orange", new Color(0.8f, 0.27f, 0.03f)), ("purple", new Color(0.32f, 0.08f, 0.5f)),
    };

    static readonly Outfit[] None = Array.Empty<Outfit>();

    // The choices a body has for a slot (none: that body has nothing for it).
    public static Outfit[] Of(int type, Slot slot)
    {
        var t = (VailActorTypeId)type;
        var fat = t == VailActorTypeId.FatFemale;
        var woman = fat || t is VailActorTypeId.Angel or VailActorTypeId.Brandy or VailActorTypeId.Crystal or VailActorTypeId.Destiny or VailActorTypeId.MuddyFemale or VailActorTypeId.Elise or VailActorTypeId.PaintedFemale;
        var giant = t is VailActorTypeId.HeavyMale or VailActorTypeId.FacelessMale;
        if (t == VailActorTypeId.FatMale) return None;
        return slot switch
        {
            Slot.Top => woman ? fat ? WomenTop[..2] : WomenTop : giant ? GiantTop : MenTop,
            Slot.Legs => woman || giant ? None : MenLegs,
            Slot.Furs => fat ? None : FurSets,
            Slot.Trinket => woman ? WomenTrinkets : None,
            _ => None,
        };
    }

    public static int Count(int type, Slot slot) => slot switch { Slot.Paint => Paints.Length, Slot.Band => Bands.Length, _ => Of(type, slot).Length };

    public static string Name(int type, Slot slot, int i) => i < 0 ? "as it came" : slot switch { Slot.Paint => Paints[i].Name, Slot.Band => Bands[i].Name, _ => Of(type, slot)[i].Name };
}

public partial class Captive
{
    sealed class Piece
    {
        public GameObject Go;
        public Renderer Rend;
        public Material Was;
        public bool On;
        public readonly Dictionary<string, Material> Prints = new();
    }

    Dictionary<string, Piece> _closet;
    readonly List<(Renderer R, int Slot)> _skin = new();
    MaterialPropertyBlock _tint;
    bool _painted;

    // Every outfit piece this body carries, and how it was when we found it.
    void Open()
    {
        _closet = new Dictionary<string, Piece>();
        foreach (var iv in A.GetComponentsInChildren<InstanceVariation>(true))
        {
            if (iv._variations?._objectTargets is not { } targets) continue;
            foreach (var t in targets)
            {
                var go = t._target;
                if (!go || _closet.ContainsKey(go.name)) continue;
                var p = new Piece { Go = go, On = go.activeSelf, Rend = go.GetComponent<Renderer>() };
                if (t._materialTargets != null)
                    foreach (var mt in t._materialTargets)
                    {
                        if (mt._targetRenderer) p.Rend = mt._targetRenderer;
                        if (mt._materials == null) continue;
                        foreach (var m in mt._materials) if (m) p.Prints[m.name] = m;
                    }
                if (p.Rend) p.Was = p.Rend.sharedMaterial;
                _closet[go.name] = p;
            }
        }
        // Bare skin is told apart by its shader (clothes, hair and eyes use others).
        _skin.Clear();
        foreach (var r in A.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var all = r.sharedMaterials;
            for (var i = 0; i < all.Length; i++) if (all[i] && all[i].shader.name.StartsWith("Sons/Characters/Skin")) _skin.Add((r, i));
        }
    }

    static readonly Slot[] Clothes = { Slot.Top, Slot.Legs, Slot.Furs, Slot.Trinket };

    // Puts on what the record says (host and clients).
    public void Look()
    {
        if (!A || Camp.Ds) return;
        if (_closet == null && _trySlot < 0 && R.Look.All(x => x < 0) && R.Rank == Rank.Broken && !R.Radio) return;
        if (_closet == null) Open();
        foreach (var slot in Clothes)
        {
            var all = Wardrobe.Of(R.Type, slot);
            var i = Wears(slot);
            var pick = i >= 0 && i < all.Length ? all[i] : default;
            foreach (var name in all.SelectMany(o => o.Pieces).Concat(slot == Slot.Top ? Wardrobe.Scraps : Array.Empty<string>()).Distinct())
            {
                if (!_closet.TryGetValue(name, out var p) || !p.Go) continue;
                var on = pick.Pieces == null ? p.On : pick.Pieces.Contains(name);
                if (p.Go.activeSelf != on) p.Go.SetActive(on);
                if (!p.Rend) continue;
                var m = on && pick.Print != null && p.Prints.TryGetValue(pick.Print, out var print) ? print : p.Was;
                if (m && p.Rend.sharedMaterial != m) p.Rend.sharedMaterial = m;
            }
        }
        Paint(Wears(Slot.Paint));
        Token();
    }

    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    void Paint(int i)
    {
        var on = i > 0 && i < Wardrobe.Paints.Length;
        if (!on && !_painted) return;
        _painted = on;
        _tint ??= new MaterialPropertyBlock();
        _tint.Clear();
        if (on) _tint.SetColor(BaseColor, Wardrobe.Paints[i].Tint);
        foreach (var (r, slot) in _skin) if (r) r.SetPropertyBlock(on ? _tint : null, slot);
    }

    // The body goes back to the pool wearing what it came with.
    void Unlook()
    {
        Untoken();
        if (_closet == null) return;
        foreach (var p in _closet.Values)
        {
            if (p.Go && p.Go.activeSelf != p.On) p.Go.SetActive(p.On);
            if (p.Rend && p.Was && p.Rend.sharedMaterial != p.Was) p.Rend.sharedMaterial = p.Was;
        }
        Paint(0);
        _closet = null;
        _skin.Clear();
    }

    // ---- the token of its rank ----

    readonly List<GameObject> _tokens = new();
    int _shownRank = -1, _shownBand = -1;
    bool _shownRadio;

    void Untoken()
    {
        foreach (var g in _tokens) if (g) Object.Destroy(g);
        _tokens.Clear();
        _shownRank = -1;
    }

    // It was given a radio, or lost it.
    public void Wire()
    {
        if (A) Token();
    }

    // A strip of cloth on the arm from its first promotion (in the colour you choose), a feather, a bone and finally a
    // skull at the belt: you can tell what a thrall is worth by looking at it.
    void Token()
    {
        if (!A || Camp.Ds || _bones.Count == 0) return;
        var own = Wears(Slot.Band);
        var band = own < 0 ? 1 : own;
        if (_shownRank == (int)R.Rank && _shownBand == band && _shownRadio == R.Radio) return;
        Untoken();
        _shownRank = (int)R.Rank;
        _shownBand = band;
        _shownRadio = R.Radio;
        if (R.Radio && _hip)
        {
            // On the belt, behind its right hand.
            var round = Quaternion.Euler(0, 145, 0);
            var m = Fx.Model(486, 1, _hip);
            m.localPosition = round * new Vector3(0, 0.05f, Kind.Waist);
            m.localRotation = round;
            _tokens.Add(m.gameObject);
            _clean = Time.time + 1;
        }
        if (R.Rank == Rank.Broken && own <= 0) return;
        if (band > 0 && _upL && _lowL) _tokens.Add(Fx.Strip(_upL, _lowL, BandAt, BandSize * (Kind.Big ? 1.7f : 1), Wardrobe.Bands[band].Tint));
        foreach (var t in Tokens)
        {
            if (R.Rank < t.Rank || !_bones.TryGetValue(t.Bone, out var b) || !b) continue;
            var m = Fx.Model(t.Item, t.Size, b);
            m.localPosition = t.At;
            m.localRotation = Quaternion.Euler(t.Turn);
            _tokens.Add(m.gameObject);
        }
        _clean = Time.time + 1;
        if (_hidden) Shown();
    }

    public static float BandAt = 0.45f, BandSize = 0.055f;

    // What each rank hangs on it: item, bone, where, how it is turned and how big.
    public static (Rank Rank, int Item, string Bone, Vector3 At, Vector3 Turn, float Size)[] Tokens =
    {
        (Rank.Loyal, 479, "C1:C_head0_SC", new Vector3(-0.045f, -0.03f, -0.075f), new Vector3(-25, 0, 20), 1f),
        (Rank.Trusted, 405, "C1:c_hip_SC", new Vector3(0.14f, 0, 0.05f), new Vector3(0, 0, 0), 0.6f),
        (Rank.Sworn, 430, "C1:c_hip_SC", new Vector3(-0.14f, 0, 0.05f), new Vector3(0, 0, 0), 0.6f),
    };
}
