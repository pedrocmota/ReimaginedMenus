using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace ReimaginedMenus;

public static class ArchitectMenu {
    private static bool scheduled;
    private static bool rebuilding;
    private static readonly Dictionary<Designator, DesignationCategoryDef> buttonTabs = new Dictionary<Designator, DesignationCategoryDef>();
    private static readonly Dictionary<Designator, float> orderOverrides = new Dictionary<Designator, float>();

    public static DesignationCategoryDef TabOf(Designator designator) {
        return designator != null && buttonTabs.TryGetValue(designator, out DesignationCategoryDef tab) ? tab : null;
    }

    public static void SetOrder(Designator designator, float order) => orderOverrides[designator] = order;

    public static bool TryGetOrder(Designator designator, out float order) => orderOverrides.TryGetValue(designator, out order);

    public static void ScheduleRebuild() {
        if (rebuilding || scheduled) {
            return;
        }
        scheduled = true;
        LongEventHandler.ExecuteWhenFinished(() => {
            scheduled = false;
            Rebuild();
        });
    }

    public static void Rebuild() {
        if (rebuilding) {
            return;
        }
        rebuilding = true;
        try {
            TabRegistry.Sync();
            List<DesignationCategoryDef> categories = DefDatabase<DesignationCategoryDef>.AllDefsListForReading;
            foreach (DesignationCategoryDef category in categories) {
                GroupingEngine.Flatten(category.AllResolvedDesignators);
            }
            TabRegistry.ApplyMoves(categories);
            buttonTabs.Clear();
            orderOverrides.Clear();
            foreach (DesignationCategoryDef category in categories) {
                if (TabRegistry.IsDeleted(category)) {
                    continue;
                }
                GroupingEngine.GroupTab(category);
                foreach (Designator designator in category.AllResolvedDesignators) {
                    buttonTabs[designator] = category;
                }
            }
            BuildCopyCommandUtility.ClearCache();
            if (Current.ProgramState == ProgramState.Playing) {
                Find.DesignatorManager.Deselect();
            }
            TabRegistry.RefreshArchitectWindow();
        } catch (Exception e) {
            Log.Error("[ReimaginedMenus] Could not rebuild the Architect menu: " + e);
        } finally {
            rebuilding = false;
        }
    }
}
