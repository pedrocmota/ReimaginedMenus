using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace ReimaginedMenus;

public class Dialog_TabItems : Window {
    private const float RowHeight = 28f;
    private const float HeaderHeight = 30f;

    private readonly string tabKey;
    private readonly List<(DesignationCategoryDef home, List<BuildableDef> buildables)> catalog;
    private readonly QuickSearchWidget search = new QuickSearchWidget();
    private readonly List<object> rows = new List<object>();
    private bool onlyThisTab;
    private bool rowsDirty = true;
    private Vector2 scrollPosition;

    public override Vector2 InitialSize => new Vector2(640f, 720f);

    private static ReimaginedMenusSettings Settings => ReimaginedMenusMod.Settings;

    public Dialog_TabItems(string tabKey) {
        this.tabKey = tabKey;
        doCloseX = true;
        doCloseButton = true;
        absorbInputAroundWindow = true;
        closeOnClickedOutside = true;
        catalog = TabRegistry.Buildables
            .GroupBy(b => b.designationCategory)
            .OrderByDescending(g => g.Key.order)
            .Select(g => (g.Key, g.OrderBy(b => b.uiOrder).ThenBy(b => b.label).ToList()))
            .ToList();
    }

    public override void DoWindowContents(Rect inRect) {
        Text.Font = GameFont.Medium;
        Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width, 35f), "RM_CustomTabs_DialogTitle".Translate(TabRegistry.LabelOf(tabKey)));
        Text.Font = GameFont.Small;

        float y = inRect.y + 40f;
        search.OnGUI(new Rect(inRect.x, y, inRect.width * 0.55f, 24f), () => rowsDirty = true);
        bool before = onlyThisTab;
        Widgets.CheckboxLabeled(new Rect(inRect.x + inRect.width * 0.55f + 12f, y, inRect.width * 0.45f - 12f, 24f), "RM_CustomTabs_OnlyThisTab".Translate(), ref onlyThisTab);
        rowsDirty |= before != onlyThisTab;
        y += 32f;

        if (rowsDirty) {
            RebuildRows();
        }
        Rect outRect = new Rect(inRect.x, y, inRect.width, inRect.yMax - y - CloseButSize.y - 10f);
        Rect viewRect = new Rect(0f, 0f, outRect.width - 16f, rows.Sum(r => r is DesignationCategoryDef ? HeaderHeight : RowHeight));
        Widgets.BeginScrollView(outRect, ref scrollPosition, viewRect);
        float rowY = 0f;
        foreach (object row in rows) {
            float height = row is DesignationCategoryDef ? HeaderHeight : RowHeight;
            if (rowY + height >= scrollPosition.y && rowY <= scrollPosition.y + outRect.height) {
                Rect rect = new Rect(0f, rowY, viewRect.width, height);
                if (row is DesignationCategoryDef home) {
                    DrawHeader(rect, home);
                } else {
                    DrawBuildable(rect, (BuildableDef)row);
                }
            }
            rowY += height;
        }
        Widgets.EndScrollView();
    }

    private static void DrawHeader(Rect rect, DesignationCategoryDef home) {
        Text.Anchor = TextAnchor.LowerLeft;
        Widgets.Label(rect, home.LabelCap);
        Text.Anchor = TextAnchor.UpperLeft;
        Widgets.DrawLineHorizontal(rect.x, rect.yMax - 1f, rect.width);
    }

    private void DrawBuildable(Rect rect, BuildableDef def) {
        string current = Settings.TabOf(def);
        bool inThisTab = current == tabKey;
        bool ownTab = def.designationCategory.defName == tabKey;
        if (Mouse.IsOver(rect)) {
            Widgets.DrawHighlight(rect);
        }
        Widgets.DefIcon(new Rect(rect.x + 4f, rect.y + 2f, 24f, 24f), def);
        Rect label = new Rect(rect.x + 36f, rect.y, rect.width - 36f - 40f, rect.height);
        Text.Anchor = TextAnchor.MiddleLeft;
        int variants = TabRegistry.DropdownSize(def);
        Widgets.Label(label, variants > 1 ? "RM_Tabs_Variants".Translate(def.LabelCap, variants).ToString() : def.LabelCap.ToString());
        if (!inThisTab && current != def.designationCategory.defName) {
            GUI.color = Color.gray;
            Text.Anchor = TextAnchor.MiddleRight;
            Widgets.Label(label, "RM_CustomTabs_InOtherTab".Translate(TabRegistry.LabelOf(current)));
            GUI.color = Color.white;
        }
        Text.Anchor = TextAnchor.UpperLeft;
        bool locked = inThisTab && ownTab;
        Widgets.CheckboxDraw(rect.xMax - 32f, rect.y + (rect.height - 24f) / 2f, inThisTab, locked);
        string tip = locked ? "RM_Tabs_OwnTabTip".Translate().ToString() : def.description;
        if (!tip.NullOrEmpty()) {
            TooltipHandler.TipRegion(rect, tip);
        }

        if (!locked && Widgets.ButtonInvisible(rect)) {
            Settings.MoveItem(def, inThisTab ? def.designationCategory.defName : tabKey);
            if (onlyThisTab) {
                rowsDirty = true;
            }
        }
    }

    private void RebuildRows() {
        rowsDirty = false;
        rows.Clear();
        foreach ((DesignationCategoryDef home, List<BuildableDef> buildables) in catalog) {
            List<BuildableDef> shown = buildables
                .Where(b => !onlyThisTab || Settings.TabOf(b) == tabKey)
                .Where(b => !search.filter.Active || search.filter.Matches(b.LabelCap.ToString()))
                .ToList();
            if (shown.Count > 0) {
                rows.Add(home);
                rows.AddRange(shown);
            }
        }
        search.noResultsMatched = rows.Count == 0;
    }
}
