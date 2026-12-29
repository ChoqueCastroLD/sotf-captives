using Sons.Crafting;
using Sons.Inventory;
using Sons.Items.Core;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.Events;
using Object = UnityEngine.Object;

namespace Captives;

// Handheld radios: one for you and one for each thrall that should hear you from anywhere. They look like the one
// players talk with in multiplayer, and that one does for your end of it, too.
public static class Radio
{
    public const int Id = 7470;
    public const int Handset = 486;
    const int Club = 477, Board = 416, Battery = 527, Cable = 418, Coins = 502;
    const string Title = "Handheld Radio", Plural = "Handheld Radios", Text = "Give one to a thrall (it is in your notes on it) and keep one for yourself: from then on it hears you wherever it is.";

    // Beside the one the game keeps there.
    public static Vector3 MatOffset = new(0.078f, 0, 0.012f);
    static readonly List<UnityEventBase> Pinned = new();
    static float _at;
    static bool _mine;

    // This player can talk over one (looked up twice a second).
    public static bool Mine
    {
        get
        {
            if (Camp.Ds || !LocalPlayer.Inventory) return false;
            if (Time.time < _at && Time.time > _at - 1) return _mine;
            _at = Time.time + 0.5f;
            var inv = LocalPlayer.Inventory;
            return _mine = inv.AmountOf(Id, true, false) > 0 || inv.AmountOf(Handset, true, false) > 0;
        }
    }

    public static void Register()
    {
        if (!ItemDatabaseManager._instance || ItemTools.IsItemRegistered(Id)) return;
        var item = ItemTools.CreateAndRegisterItem(Id, Title, 10, null, Text);
        // (Nothing in the world to pick up, so it can't be thrown away either.)
        item._type &= ~(Sons.Items.Core.Types.CraftingMaterial | Sons.Items.Core.Types.Droppable);
        if (!Camp.Ds) Name();
    }

    // Its name, in the language of the game.
    public static void Label() { if (!Camp.Ds) Name(); }

    static void Name()
    {
        if (ItemDatabaseManager.ItemById(Id)?._uiData is not { } ui) return;
        if (ItemDatabaseManager.ItemById(Handset)?._uiData is { } its) { ui._icon = its._icon; ui._outlineIcon = its._outlineIcon ? its._outlineIcon : its._icon; }
        ui._title = Lang.Tr(Title);
        ui._titlePlural = Lang.Tr(Plural);
        ui._description = Lang.Tr(Text);
        foreach (var (key, value) in new[] { ("", Title), ("_PLURAL", Plural), ("_DESC", Text) }) LocalizationTools.ItemsTable.AddEntry($"I_{Id}{key}", Lang.Tr(value));
    }

    // The world is up: its place on the backpack mat and how it is made.
    public static void Init()
    {
        Register();
        Name();
        _at = 0;
        Spot();
        if (!GameState.CraftingSystem._recipeDatabase._recipes.ToArray().Any(r => r._resultingItems.Count > 0 && r._resultingItems[0].Id == Id))
            // (Board, battery and wire alone are part of ten of the game's own recipes, and the mat then offers the radio
            // instead of a GPS locator or explosive arrows. Nothing else takes coins together with a battery.)
            new ItemTools.RecipeBuilder().AddIngredient(Board, 1).AddIngredient(Battery, 1).AddIngredient(Cable, 1).AddIngredient(Coins, 3).AddResult(Id).Animation(ItemTools.CraftAnimations.CraftedClub).BuildAndAdd();
        Result();
    }

    static void Spot()
    {
        if (ItemTools.GetInventoryLayoutItemGroup(Id) || ItemTools.GetInventoryLayoutItemGroup(Handset) is not { } its || !its) return;
        Clone(its.gameObject, "CaptivesRadioLayoutGroup", c =>
        {
            c.transform.localPosition += MatOffset;
            var layout = c.GetComponent<InventoryLayoutItemGroup>();
            layout._itemId = Id;
            layout._itemData = ItemDatabaseManager.ItemById(Id);
            layout._startDisabled = false;
        });
    }

    // The crafting mat shows it where a finished club would lie.
    static void Result()
    {
        if (ItemTools.GetCraftingResultLayoutItemGroup(Id) || ItemTools.GetCraftingResultLayoutItemGroup(Club) is not { } club || !club) return;
        var model = ItemTools.GetInventoryLayoutItemGroup(Handset)?.GetComponentsInChildren<ItemRenderable>(true).FirstOrDefault()?._baseRenderable;
        if (model == null) return;
        Clone(club.gameObject, "CaptivesRadioResultLayoutGroup", c =>
        {
            c.GetComponent<CraftingResultLayoutItemGroup>()._itemId = Id;
            foreach (var tag in c.GetComponentsInChildren<ItemLocatorTag>(true)) { tag._itemId = Id; tag._name = Title; }
            foreach (var r in c.GetComponentsInChildren<ItemRenderable>(true))
            {
                r._hasVariations = r._useVariations = r._useAnimated = false;
                r._baseRenderable = model;
            }
        });
    }

    static void Clone(GameObject source, string name, Action<GameObject> setup)
    {
        var active = source.activeSelf;
        source.SetActive(false);
        var copy = Object.Instantiate(source, source.transform.parent);
        source.SetActive(active);
        copy.name = name;
        foreach (var r in copy.GetComponentsInChildren<ItemRenderable>(true))
        {
            r._itemId = Id;
            Pinned.Add(r.__onRenderableLoaded_k__BackingField ??= new UnityEvent<Transform>());
            Pinned.Add(r.__onRenderableUnloaded_k__BackingField ??= new UnityEvent());
        }
        setup(copy);
        copy.SetActive(true);
    }
}
