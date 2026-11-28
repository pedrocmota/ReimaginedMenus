using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace ReimaginedMenus;

public sealed class TabEntry {
    public string Key;
    public string Label;
    public CustomTab Custom;
    public DesignationCategoryDef Def;
}

internal static class TabRegistry {
    private const string DefNamePrefix = "RM_CustomTab_";

    private static readonly Dictionary<string, DesignationCategoryDef> defsById = new Dictionary<string, DesignationCategoryDef>();
    private static readonly HashSet<DesignationCategoryDef> activeDefs = new HashSet<DesignationCategoryDef>();
    private static readonly Dictionary<DesignationCategoryDef, int> originalOrders = new Dictionary<DesignationCategoryDef, int>();
    private static List<BuildableDef> buildables;

    private static readonly List<(Designator designator, DesignationCategoryDef home, int index, DesignationCategoryDef tab)> moves =
        new List<(Designator, DesignationCategoryDef, int, DesignationCategoryDef)>();

    private static readonly AccessTools.FieldRef<Def, TaggedString> cachedLabelCapRef =
        AccessTools.FieldRefAccess<Def, TaggedString>("cachedLabelCap");

    private static readonly Action<DesignationCategoryDef> resolveDesignators =
        AccessTools.MethodDelegate<Action<DesignationCategoryDef>>(AccessTools.Method(typeof(DesignationCategoryDef), "ResolveDesignators"));

    private static readonly AccessTools.FieldRef<MainButtonDef, MainTabWindow> tabWindowRef =
        AccessTools.FieldRefAccess<MainButtonDef, MainTabWindow>("tabWindowInt");

    private static readonly AccessTools.FieldRef<MainTabWindow_Architect, List<ArchitectCategoryTab>> desPanelsRef =
        AccessTools.FieldRefAccess<MainTabWindow_Architect, List<ArchitectCategoryTab>>("desPanelsCached");

    private static readonly Action<MainTabWindow_Architect> cacheDesPanels =
        AccessTools.MethodDelegate<Action<MainTabWindow_Architect>>(AccessTools.Method(typeof(MainTabWindow_Architect), "CacheDesPanels"));

    private static ReimaginedMenusSettings Settings => ReimaginedMenusMod.Settings;

    public static string KeyOf(CustomTab tab) => DefNamePrefix + tab.id;

    public static string NewId() => Guid.NewGuid().ToString("N").Substring(0, 10);

    public static bool IsCustom(DesignationCategoryDef def) => def.defName.StartsWith(DefNamePrefix);

    public static bool IsDeleted(DesignationCategoryDef def) => IsCustom(def) && !activeDefs.Contains(def);

    public static bool Exists(string key) {
        if (key.StartsWith(DefNamePrefix)) {
            return Settings.customTabs.Exists(t => KeyOf(t) == key);
        }
        return DefDatabase<DesignationCategoryDef>.GetNamedSilentFail(key) != null;
    }

    public static string LabelOf(string key) {
        if (key.StartsWith(DefNamePrefix)) {
            return Settings.customTabs.Find(t => KeyOf(t) == key)?.DisplayLabel ?? key;
        }
        return DefDatabase<DesignationCategoryDef>.GetNamedSilentFail(key)?.LabelCap ?? key;
    }

    public static BuildableDef FindBuildable(string defName) {
        return (BuildableDef)DefDatabase<ThingDef>.GetNamedSilentFail(defName) ?? DefDatabase<TerrainDef>.GetNamedSilentFail(defName);
    }

    public static List<BuildableDef> Buildables {
        get {
            if (buildables != null) {
                return buildables;
            }
            buildables = new List<BuildableDef>();
            Dictionary<(DesignationCategoryDef, DesignatorDropdownGroupDef), BuildableDef> firstOfDropdown = new Dictionary<(DesignationCategoryDef, DesignatorDropdownGroupDef), BuildableDef>();
            foreach (BuildableDef def in DefDatabase<ThingDef>.AllDefs.Cast<BuildableDef>().Concat(DefDatabase<TerrainDef>.AllDefs)) {
                if (def.designationCategory == null || !def.canGenerateDefaultDesignator || IsCustom(def.designationCategory)) {
                    continue;
                }
                if (def.designatorDropdown == null) {
                    buildables.Add(def);
                    continue;
                }
                var dropdown = (def.designationCategory, def.designatorDropdown);
                if (!firstOfDropdown.TryGetValue(dropdown, out BuildableDef first)) {
                    first = def;
                    firstOfDropdown[dropdown] = def;
                    buildables.Add(def);
                }
                dropdownSizes.TryGetValue(first, out int size);
                dropdownSizes[first] = size + 1;
            }
            return buildables;
        }
    }

    private static readonly Dictionary<BuildableDef, int> dropdownSizes = new Dictionary<BuildableDef, int>();

    public static int DropdownSize(BuildableDef def) {
        _ = Buildables;
        return dropdownSizes.TryGetValue(def, out int size) ? size : 0;
    }

    public static List<TabEntry> OrderedTabs() {
        List<TabEntry> defaultOrder = DefDatabase<DesignationCategoryDef>.AllDefsListForReading
            .Where(d => !IsCustom(d))
            .OrderByDescending(OriginalOrder)
            .Select(d => new TabEntry { Key = d.defName, Label = d.LabelCap, Def = d })
            .ToList();
        foreach (CustomTab tab in Settings.customTabs) {
            defsById.TryGetValue(tab.id, out DesignationCategoryDef def);
            defaultOrder.Add(new TabEntry { Key = KeyOf(tab), Label = tab.DisplayLabel, Custom = tab, Def = def });
        }
        if (Settings.tabOrder.Count == 0) {
            return defaultOrder;
        }
        Dictionary<string, TabEntry> byKey = defaultOrder.ToDictionary(e => e.Key);
        List<TabEntry> ordered = Settings.tabOrder.Distinct().Where(byKey.ContainsKey).Select(k => byKey[k]).ToList();
        ordered.AddRange(defaultOrder.Where(e => !ordered.Contains(e)));
        return ordered;
    }

    public static void Sync() {
        activeDefs.Clear();
        foreach (CustomTab tab in Settings.customTabs) {
            if (!defsById.TryGetValue(tab.id, out DesignationCategoryDef def)) {
                def = CreateDef(KeyOf(tab));
                defsById[tab.id] = def;
            }
            def.label = tab.DisplayLabel;
            cachedLabelCapRef(def) = null;
            string key = KeyOf(tab);
            def.showPowerGrid = Settings.itemTabs.Any(p => p.Value == key && DefDatabase<ThingDef>.GetNamedSilentFail(p.Key)?.GetCompProperties<CompProperties_Power>() != null);
            activeDefs.Add(def);
        }

        List<TabEntry> ordered = OrderedTabs();
        bool playerOrder = Settings.tabOrder.Count > 0;
        int lowest = ordered.Where(e => e.Custom == null).Select(e => OriginalOrder(e.Def)).DefaultIfEmpty(0).Min();
        int customIndex = 0;
        for (int i = 0; i < ordered.Count; i++) {
            TabEntry entry = ordered[i];
            if (entry.Def == null) {
                continue;
            }
            entry.Def.order = playerOrder ? (ordered.Count - i) * 10
                : entry.Custom != null ? lowest - 1 - customIndex++
                : OriginalOrder(entry.Def);
        }
    }

    private static int OriginalOrder(DesignationCategoryDef def) {
        if (!originalOrders.TryGetValue(def, out int order)) {
            order = def.order;
            originalOrders[def] = order;
        }
        return order;
    }

    private static DesignationCategoryDef CreateDef(string defName) {
        DesignationCategoryDef def = new DesignationCategoryDef {
            defName = defName,
            specialDesignatorClasses = new List<Type> { typeof(Designator_Cancel), typeof(Designator_Deconstruct) },
            bindingCatDef = DesignationCategoryDefOf.Production.bindingCatDef,
        };
        def.cachedHighlightClosedTag = "DesignationCategoryButton-" + def.defName + "-Closed";
        DefDatabase<DesignationCategoryDef>.Add(def);
        resolveDesignators(def);
        return def;
    }

    public static void ApplyMoves(List<DesignationCategoryDef> categories) {
        for (int i = moves.Count - 1; i >= 0; i--) {
            (Designator designator, DesignationCategoryDef home, int index, DesignationCategoryDef tab) = moves[i];
            tab.AllResolvedDesignators.Remove(designator);
            List<Designator> homeList = home.AllResolvedDesignators;
            if (!homeList.Contains(designator)) {
                homeList.Insert(Mathf.Clamp(index, 0, homeList.Count), designator);
            }
        }
        moves.Clear();

        Dictionary<BuildableDef, (DesignationCategoryDef category, Designator designator)> buttons = new Dictionary<BuildableDef, (DesignationCategoryDef, Designator)>();
        foreach (DesignationCategoryDef category in categories) {
            foreach (Designator designator in category.AllResolvedDesignators) {
                if (designator is Designator_Build build && build.PlacingDef != null) {
                    if (!buttons.ContainsKey(build.PlacingDef)) {
                        buttons.Add(build.PlacingDef, (category, designator));
                    }
                } else if (designator is Designator_Dropdown dropdown) {
                    foreach (Designator_Build element in dropdown.Elements.OfType<Designator_Build>()) {
                        if (element.PlacingDef != null && !buttons.ContainsKey(element.PlacingDef)) {
                            buttons.Add(element.PlacingDef, (category, dropdown));
                        }
                    }
                }
            }
        }

        foreach (KeyValuePair<string, string> pair in Settings.itemTabs) {
            DesignationCategoryDef target = DefDatabase<DesignationCategoryDef>.GetNamedSilentFail(pair.Value);
            BuildableDef buildable = FindBuildable(pair.Key);
            if (target == null || IsDeleted(target) || buildable == null || !buttons.TryGetValue(buildable, out var location) || location.category == target) {
                continue;
            }
            List<Designator> source = location.category.AllResolvedDesignators;
            int index = source.IndexOf(location.designator);
            if (index < 0) {
                continue;
            }
            source.RemoveAt(index);
            target.AllResolvedDesignators.Add(location.designator);
            moves.Add((location.designator, location.category, index, target));
        }
    }

    public static void RefreshArchitectWindow() {
        if (tabWindowRef(MainButtonDefOf.Architect) is not MainTabWindow_Architect window) {
            return;
        }
        DesignationCategoryDef selected = window.selectedDesPanel?.def;
        cacheDesPanels(window);
        window.selectedDesPanel = desPanelsRef(window).FirstOrDefault(p => p.def == selected);
    }

    [HarmonyPatch(typeof(MainTabWindow_Architect), "CacheDesPanels")]
    private static class Patch_MainTabWindow_Architect_CacheDesPanels {
        private static void Postfix(List<ArchitectCategoryTab> ___desPanelsCached) {
            ___desPanelsCached.RemoveAll(p => IsDeleted(p.def));
        }
    }
}
