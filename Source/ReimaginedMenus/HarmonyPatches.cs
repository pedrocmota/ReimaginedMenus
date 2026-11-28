using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace ReimaginedMenus;

[HarmonyPatch(typeof(DesignationCategoryDef), "ResolveDesignators")]
internal static class Patch_DesignationCategoryDef_ResolveDesignators {
    private static void Postfix() {
        ArchitectMenu.ScheduleRebuild();
    }
}

[HarmonyPatch(typeof(ArchitectCategoryTab), "Matches")]
internal static class Patch_ArchitectCategoryTab_Matches {
    private static void Postfix(Command c, QuickSearchFilter ___quickSearchFilter, ref bool __result) {
        if (__result || c is not Designator_Dropdown dropdown) {
            return;
        }
        foreach (Designator element in dropdown.Elements) {
            if (element.Visible && ___quickSearchFilter.Matches(element.Label)) {
                __result = true;
                return;
            }
        }
    }
}

[HarmonyPatch(typeof(Designator_Build), nameof(Designator_Build.Order), MethodType.Getter)]
internal static class Patch_Designator_Build_Order {
    private static void Postfix(Designator_Build __instance, ref float __result) {
        if (ArchitectMenu.TryGetOrder(__instance, out float order)) {
            __result = order;
        }
    }
}

[HarmonyPatch(typeof(Designator), nameof(Designator.RightClickFloatMenuOptions), MethodType.Getter)]
internal static class Patch_Designator_RightClickFloatMenuOptions {
    private static void Postfix(Designator __instance, ref IEnumerable<FloatMenuOption> __result) {
        FloatMenuOption option = Dialog_EditGroups.ArchitectOption(__instance);
        if (option != null) {
            __result = (__result ?? Enumerable.Empty<FloatMenuOption>()).Concat(new[] { option });
        }
    }
}
