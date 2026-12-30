using Endnight.Utilities;
using Sons.Crafting;
using HarmonyLib;
using Sons.Weapon;
using SonsSdk;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Captives;

// The colony's own tab in the blueprint book. The side of the book is full, so it sticks out at the top.
public static class BookTab
{
    const string Name = "Tab_CaptivesColony";
    public static Vector3 At = new(0.045f, 0.118f, -0.0029f);
    public static Vector3 Turn = new(0, 0, -90);
    public static Color Red = new(0.659f, 0.29f, 0.22f);
    static Texture2D _icon;
    static Material _paper, _face;

    static int First(Il2CppSystem.Collections.Generic.List<BlueprintBookPageData> pages)
    {
        for (var i = 0; i < pages.Count; i++) if (Buildings.Page(pages[i])) return i;
        return -1;
    }

    // The game makes a new book each time it is taken out.
    [HarmonyPatch(typeof(BlueprintBookController), nameof(BlueprintBookController.Initialize))]
    static class OnOpen
    {
        static void Postfix(BlueprintBookController __instance)
        {
            try { Add(__instance); }
            catch (Exception e) { Captives.Once(e); }
        }
    }

    public static void Add(BlueprintBookController book)
    {
        var tabs = book._tabs;
        var pages = book._pages._pages;
        var first = First(pages);
        if (first < 0 || tabs.Count == 0) return;
        for (var i = 0; i < tabs.Count; i++) if (tabs[i] && tabs[i].name == Name) return;
        HeldBookInteraction model = null;
        for (var i = 0; i < tabs.Count && !model; i++) if (tabs[i] && tabs[i].name == "Tab_Rafts") model = tabs[i];
        if (!model) return;

        var tab = Clone(model, book, Name, first);
        tab.transform.localPosition = At;
        tab.transform.localEulerAngles = Turn;
        Paint(tab.transform.Find("AnimRoot/TactiPadTab").GetComponent<MeshRenderer>());
        tab.gameObject.SetActive(true);

        // The book looks up "the tab of the open page" by the number of the page, and stumbles over a page without one:
        // pages of other mods get one that is not to be seen.
        HeldBookInteraction none = null;
        var ends = first;
        while (ends < pages.Count && Buildings.Page(pages[ends])) ends++;
        for (var i = tabs.Count; i < pages.Count; i++)
        {
            if (i >= first && i < ends) { tabs.Add(tab); continue; }
            if (!none) none = Clone(model, book, "Tab_None", i);
            tabs.Add(none);
        }
        // Where the chapters start (for "page 2 of 6" at the top).
        var starts = book._categoryStartingPage;
        if (!starts.Contains(first)) starts.Add(first);
        if (ends < pages.Count && !starts.Contains(ends)) starts.Add(ends);
    }

    static HeldBookInteraction Clone(HeldBookInteraction model, BlueprintBookController book, string name, int page)
    {
        var tab = Object.Instantiate(model.gameObject, model.transform.parent.parent, false).GetComponent<HeldBookInteraction>();
        tab.gameObject.SetActive(false);
        tab.gameObject.name = name;
        // (The smaller ones that slide out from under it.)
        if (tab.transform.Find("AnimRoot/Tab1") is { } under && under) Object.DestroyImmediate(under.gameObject);
        tab._pageSlot = 0;
        tab._forceNewCategory = true;
        tab.OverrideTabPageIndex(page);
        tab.OnInteract.AddListener((Action<HeldBookInteraction>)(_ => book.JumpToCategory(page)));
        // A tab listens to the mouse only if it had to make its own proxy: the copied one is deaf.
        if (tab.GetComponent<MouseEventsProxy>() is { } deaf && deaf) Object.DestroyImmediate(deaf);
        tab._mouseEventsProxy = null;
        return tab;
    }

    static void Paint(MeshRenderer r)
    {
        if (!_paper || !_face)
        {
            _icon = AssetLoaders.LoadTextureFromAssembly(typeof(BookTab).Assembly, "Assets.Tab.png");
            _icon.hideFlags = HideFlags.HideAndDontSave;
            _icon.ignoreMipmapLimit = true;
            var old = r.sharedMaterials;
            _paper = new Material(old[0]) { hideFlags = HideFlags.HideAndDontSave };
            _paper.SetColor("_BaseColor", Red);
            _face = new Material(old[1]) { hideFlags = HideFlags.HideAndDontSave };
            _face.SetTexture("_BaseColorMap", _icon);
            _face.SetTexture("_MainTex", _icon);
        }
        r.sharedMaterials = new[] { _paper, _face };
    }
}
