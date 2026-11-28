using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace ReimaginedMenus;

internal static class BillMenus {
    public const string CategorizedBillMenusId = "kathanon.CategorizedBillMenus";

    private static bool? categorizedBillMenusActive;

    public static bool CategorizedBillMenusActive => categorizedBillMenusActive ??= ModsConfig.IsActive(CategorizedBillMenusId);

    private static bool ShouldOrganize(IBillGiver giver) {
        if (CategorizedBillMenusActive) {
            return false;
        }
        ReimaginedMenusSettings settings = ReimaginedMenusMod.Settings;
        return giver is Pawn ? settings.operationsMenu : giver is Thing && settings.workbenchMenus;
    }

    public static List<FloatMenuOption> Organize(IBillGiver giver, List<FloatMenuOption> options) {
        if (options.NullOrEmpty()) {
            return options;
        }
        int[] originalOrder = new int[options.Count];
        for (int i = 0; i < options.Count; i++) {
            originalOrder[i] = options[i].orderInPriority;
        }
        try {
            List<FloatMenuOption> organized = giver is Pawn pawn
                ? OperationsBillMenu.Organize(pawn, options)
                : WorkbenchBillMenu.Organize((Thing)giver, options);
            if (organized != null) {
                return organized;
            }
        } catch (Exception e) {
            Log.ErrorOnce("[ReimaginedMenus] Could not organize the bill menu, showing the vanilla one: " + e, 0x52e3a1);
        }
        for (int i = 0; i < options.Count; i++) {
            options[i].orderInPriority = originalOrder[i];
        }
        return options;
    }

    private static Window pendingWindow;
    private static int pendingFrame = -1;

    private static List<FloatMenuOption> MakeOptions(IBillGiver giver, Func<List<FloatMenuOption>> vanilla) {
        List<FloatMenuOption> options = vanilla();
        if (giver is Thing table && giver is not Pawn && !options.NullOrEmpty() && !(Event.current?.shift ?? false)) {
            try {
                pendingWindow = new Dialog_AddBill(table, options);
                pendingFrame = Time.frameCount;
                return options;
            } catch (Exception e) {
                pendingWindow = null;
                Log.ErrorOnce("[ReimaginedMenus] Could not open the Add bill window, showing a menu instead: " + e, 0x52e3a2);
            }
        }
        return Organize(giver, options);
    }

    [HarmonyPatch(typeof(BillStack), nameof(BillStack.DoListing))]
    private static class Patch_BillStack_DoListing {
        private static void Prefix(BillStack __instance, ref Func<List<FloatMenuOption>> recipeOptionsMaker) {
            IBillGiver giver = __instance.billGiver;
            if (recipeOptionsMaker == null || !ShouldOrganize(giver)) {
                return;
            }
            Func<List<FloatMenuOption>> vanilla = recipeOptionsMaker;
            recipeOptionsMaker = () => MakeOptions(giver, vanilla);
        }
    }

    [HarmonyPatch(typeof(WindowStack), nameof(WindowStack.Add))]
    private static class Patch_WindowStack_Add {
        private static bool Prefix(Window window) {
            if (pendingWindow == null || window is not FloatMenu) {
                return true;
            }
            Window replacement = pendingWindow;
            pendingWindow = null;
            if (pendingFrame != Time.frameCount) {
                return true;
            }
            Find.WindowStack.Add(replacement);
            return false;
        }
    }

    [HarmonyPatch(typeof(HealthCardUtility), "GenerateSurgeryOption")]
    private static class Patch_HealthCardUtility_GenerateSurgeryOption {
        private static void Postfix(FloatMenuOption __result, RecipeDef recipe, BodyPartRecord part) {
            OperationsBillMenu.Register(__result, recipe, part);
        }
    }
}
