using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace ReimaginedMenus;

internal static class SettingsWindow {
    private const float RowHeight = 30f;
    private const float RowGap = 4f;
    private const float IconSize = 24f;
    private static Vector2 scrollPosition;

    public static void Draw(Rect inRect, ReimaginedMenusSettings settings) {
        List<TabEntry> tabs = TabRegistry.OrderedTabs();
        Rect viewRect = new Rect(0f, 0f, inRect.width - 16f, 300f + tabs.Count * (RowHeight + RowGap));
        Widgets.BeginScrollView(inRect, ref scrollPosition, viewRect);
        Listing_Standard listing = new Listing_Standard();
        listing.Begin(viewRect);

        listing.CheckboxLabeled("RM_Setting_Grouping".Translate(), ref settings.groupingEnabled, "RM_Setting_Grouping_Desc".Translate());
        listing.CheckboxLabeled("RM_Setting_WorkbenchMenus".Translate(), ref settings.workbenchMenus, "RM_Setting_WorkbenchMenus_Desc".Translate());
        listing.CheckboxLabeled("RM_Setting_OperationsMenu".Translate(), ref settings.operationsMenu, "RM_Setting_OperationsMenu_Desc".Translate());
        if (BillMenus.CategorizedBillMenusActive) {
            listing.Gap();
            GUI.color = ColorLibrary.RedReadable;
            listing.Label("RM_Setting_CBMActive".Translate());
            GUI.color = Color.white;
        }

        listing.GapLine();
        listing.Label("RM_CustomTabs".Translate());
        GUI.color = Color.gray;
        listing.Label("RM_CustomTabs_Desc".Translate());
        GUI.color = Color.white;

        Dictionary<string, int> counts = TabRegistry.Buildables.GroupBy(settings.TabOf).ToDictionary(g => g.Key, g => g.Count());
        Action pending = null;
        for (int i = 0; i < tabs.Count; i++) {
            counts.TryGetValue(tabs[i].Key, out int count);
            Action action = DrawTabRow(listing.GetRect(RowHeight), settings, tabs, i, count);
            pending ??= action;
            listing.Gap(RowGap);
        }
        pending?.Invoke();

        if (listing.ButtonText("RM_CustomTabs_Add".Translate())) {
            settings.customTabs.Add(new CustomTab(TabRegistry.NewId(), "RM_CustomTabs_DefaultName".Translate(settings.customTabs.Count + 1)));
        }
        listing.Gap(6f);
        DrawResetLinks(listing.GetRect(22f), settings);

        listing.End();
        Widgets.EndScrollView();
    }

    private static void DrawResetLinks(Rect line, ReimaginedMenusSettings settings) {
        (string label, bool active, Action action)[] links = {
            ("RM_Tabs_ResetOrder".Translate(), settings.tabOrder.Count > 0, () => settings.tabOrder.Clear()),
            ("RM_Tabs_ResetItems".Translate(), settings.itemTabs.Count > 0, () => Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                "RM_Tabs_ResetItemsConfirm".Translate(), () => settings.itemTabs.Clear(), destructive: true))),
            ("RM_Groups_ResetAll".Translate(), GroupEdits.AnyEdits, () => Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                "RM_Groups_ResetAllConfirm".Translate(), GroupEdits.ResetAll, destructive: true))),
        };
        float x = line.xMax;
        for (int i = links.Length - 1; i >= 0; i--) {
            float width = UiUtil.SubtleLinkWidth(links[i].label);
            x -= width;
            if (UiUtil.SubtleLink(new Rect(x, line.y, width, line.height), links[i].label, links[i].active)) {
                links[i].action();
            }
            x -= 16f;
        }
    }

    private static void OpenGroupEditor(TabEntry tab) {
        ArchitectMenu.Rebuild();
        DesignationCategoryDef def = DefDatabase<DesignationCategoryDef>.GetNamedSilentFail(tab.Key);
        if (def != null && !TabRegistry.IsDeleted(def)) {
            Find.WindowStack.Add(new Dialog_EditGroups(def));
        }
    }

    private static Action DrawTabRow(Rect row, ReimaginedMenusSettings settings, List<TabEntry> tabs, int index, int count) {
        TabEntry tab = tabs[index];
        Action pending = null;

        Rect delete = new Rect(row.xMax - IconSize, row.y + (row.height - IconSize) / 2f, IconSize, IconSize);
        Rect down = new Rect(delete.x - IconSize - 4f, delete.y, IconSize, IconSize);
        Rect up = new Rect(down.x - IconSize - 4f, delete.y, IconSize, IconSize);
        string groupsLabel = "RM_Groups_Button".Translate();
        string chooseLabel = "RM_CustomTabs_Choose".Translate();
        string countLabel = count == 1 ? "RM_CustomTabs_CountOne".Translate() : "RM_CustomTabs_Count".Translate(count);
        float groupsWidth = Mathf.Max(110f, Text.CalcSize(groupsLabel).x + 24f);
        float chooseWidth = Mathf.Max(150f, Text.CalcSize(chooseLabel).x + 24f);
        float countWidth = Mathf.Max(90f, Text.CalcSize(countLabel).x + 6f);
        Rect groups = new Rect(up.x - groupsWidth - 8f, row.y, groupsWidth, row.height);
        Rect choose = new Rect(groups.x - chooseWidth - 6f, row.y, chooseWidth, row.height);
        Rect countRect = new Rect(choose.x - countWidth - 4f, row.y, countWidth, row.height);
        Rect name = new Rect(row.x, row.y, countRect.x - row.x - 8f, row.height);

        if (Mouse.IsOver(row)) {
            Widgets.DrawHighlight(row);
        }
        if (tab.Custom != null) {
            tab.Custom.label = Widgets.TextField(name, tab.Custom.label);
        } else {
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(new Rect(name.x + 6f, name.y, name.width - 6f, name.height), tab.Label);
            Text.Anchor = TextAnchor.UpperLeft;
        }
        Text.Anchor = TextAnchor.MiddleRight;
        GUI.color = Color.gray;
        Widgets.Label(countRect, countLabel);
        GUI.color = Color.white;
        Text.Anchor = TextAnchor.UpperLeft;

        if (Widgets.ButtonText(choose, chooseLabel)) {
            Find.WindowStack.Add(new Dialog_TabItems(tab.Key));
        }
        if (Widgets.ButtonText(groups, groupsLabel)) {
            pending = () => OpenGroupEditor(tab);
        }
        TooltipHandler.TipRegion(groups, "RM_Groups_ButtonTip".Translate());
        if (index > 0 && Widgets.ButtonImage(up, TexButton.ReorderUp)) {
            pending = () => MoveTab(settings, tabs, index, index - 1);
        }
        if (index < tabs.Count - 1 && Widgets.ButtonImage(down, TexButton.ReorderDown)) {
            pending = () => MoveTab(settings, tabs, index, index + 1);
        }
        TooltipHandler.TipRegion(up, "RM_CustomTabs_MoveUp".Translate());
        TooltipHandler.TipRegion(down, "RM_CustomTabs_MoveDown".Translate());
        if (tab.Custom != null) {
            if (Widgets.ButtonImage(delete, TexButton.Delete)) {
                CustomTab custom = tab.Custom;
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                    "RM_CustomTabs_DeleteConfirm".Translate(custom.DisplayLabel), () => settings.DeleteCustomTab(custom), destructive: true));
            }
            TooltipHandler.TipRegion(delete, "RM_CustomTabs_Delete".Translate());
        }
        return pending;
    }

    private static void MoveTab(ReimaginedMenusSettings settings, List<TabEntry> tabs, int from, int to) {
        List<string> order = tabs.Select(t => t.Key).ToList();
        (order[from], order[to]) = (order[to], order[from]);
        settings.tabOrder = order;
    }
}
