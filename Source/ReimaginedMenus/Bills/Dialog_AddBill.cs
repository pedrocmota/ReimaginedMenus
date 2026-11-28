using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace ReimaginedMenus;

public class Dialog_AddBill : Window {
    private const float MinSidebarWidth = 180f;
    private const float MaxSidebarWidth = 280f;
    private const float MinDetailsWidth = 330f;
    private const float MaxDetailsWidth = 460f;
    private const float MinGridWidth = 3f * CellWidth + 28f;
    private const float Gap = 10f;
    private const float CellWidth = 88f;
    private const float CellHeight = 100f;
    private const float CellIconSize = 54f;
    private const float SectionHeaderHeight = 28f;
    private const float SidebarRowHeight = 32f;
    private const float SidebarIconSpace = 32f;
    private const float SidebarCountWidth = 34f;
    private const float DetailsPadding = 10f;
    private const float TitleHeight = 64f;
    private const float DoubleClickTime = 0.35f;
    private const int MaxBills = 15;

    private sealed class Entry {
        public FloatMenuOption Option;
        public RecipeDef Recipe;
        public ThingDef Product;
        public int Count;
        public string Label;
        public string ShortLabel;
        public string CellLabel;
        public ThingCategoryDef Category;
        public ThingCategoryDef Section;
    }

    private sealed class Tab {
        public string Label;
        public float RowHeight = SidebarRowHeight;
        public Texture2D Icon;
        public Func<Entry, bool> Contains;
        public bool IsCategory;
        public bool SectionsByCategory;
    }

    private static readonly RecipeTooltipLayout tooltipLayout =
        (RecipeTooltipLayout)AccessTools.Field(typeof(BillUtility), "recipeTooltipLayout").GetValue(null);

    private static readonly Action<RecipeDef, BodyPartRecord, Pawn, bool> layoutTooltip =
        AccessTools.MethodDelegate<Action<RecipeDef, BodyPartRecord, Pawn, bool>>(AccessTools.Method(typeof(BillUtility), "LayoutTooltip"));

    private readonly Thing table;
    private readonly List<Entry> entries;
    private readonly List<Tab> tabs = new List<Tab>();
    private readonly QuickSearchWidget search = new QuickSearchWidget();
    private Tab currentTab;
    private Entry selected;
    private Entry lastClicked;
    private float lastClickTime;
    private Vector2 sidebarScroll;
    private Vector2 gridScroll;
    private Vector2 descriptionScroll;
    private float sidebarWidth;
    private float detailsWidth;

    public override Vector2 InitialSize => new Vector2(Mathf.Min(1080f, UI.screenWidth - 40f), Mathf.Min(700f, UI.screenHeight - 40f));

    private IBillGiver BillGiver => (IBillGiver)table;

    public Dialog_AddBill(Thing table, List<FloatMenuOption> options) {
        this.table = table;
        doCloseX = true;
        closeOnAccept = false;
        closeOnClickedOutside = true;
        absorbInputAroundWindow = true;
        draggable = true;

        Dictionary<FloatMenuOption, RecipeDef> recipes = RecipeMatcher.Match(table, options);
        entries = options.Select(o => MakeEntry(o, recipes.TryGetValue(o, out RecipeDef r) ? r : null)).ToList();
        AssignCategories();
        BuildTabs();
        currentTab = tabs[0];
        selected = entries.FirstOrDefault();
    }

    public override void DoWindowContents(Rect inRect) {
        if (table.Destroyed || Find.Selector.SingleSelectedThing != table) {
            Close();
            return;
        }
        if (sidebarWidth <= 0f) {
            MeasureColumns(inRect.width);
        }
        Text.Font = GameFont.Medium;
        Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width - 40f, 35f), "RM_AddBill_Title".Translate(table.LabelCap));
        Text.Font = GameFont.Small;

        Rect searchRect = new Rect(inRect.x, inRect.y + 40f, sidebarWidth + Gap + 300f, 24f);
        search.OnGUI(searchRect, OnSearchChanged);

        float top = searchRect.yMax + Gap;
        Rect body = new Rect(inRect.x, top, inRect.width, inRect.yMax - top);
        Rect sidebar = new Rect(body.x, body.y, sidebarWidth, body.height);
        Rect details = new Rect(body.xMax - detailsWidth, body.y, detailsWidth, body.height);
        Rect grid = new Rect(sidebar.xMax + Gap, body.y, details.x - sidebar.xMax - 2f * Gap, body.height);

        DrawSidebar(sidebar);
        DrawGrid(grid);
        DrawDetails(details);
    }

    private void MeasureColumns(float totalWidth) {
        Text.Font = GameFont.Small;
        float longestLabel = tabs.Max(t => Text.CalcSize(t.Label).x);
        sidebarWidth = Mathf.Clamp(longestLabel + SidebarIconSpace + SidebarCountWidth + 8f + 16f + 8f, MinSidebarWidth, MaxSidebarWidth);

        float widestLayout = 0f;
        foreach (Entry entry in entries) {
            if (entry.Recipe != null) {
                layoutTooltip(entry.Recipe, null, null, false);
                widestLayout = Mathf.Max(widestLayout, tooltipLayout.Size.x);
            }
        }
        detailsWidth = Mathf.Clamp(widestLayout + 2f * DetailsPadding + 4f, MinDetailsWidth, MaxDetailsWidth);
        float spare = totalWidth - sidebarWidth - detailsWidth - 2f * Gap - MinGridWidth;
        if (spare < 0f) {
            detailsWidth = Mathf.Max(MinDetailsWidth, detailsWidth + spare);
        }

        float labelWidth = sidebarWidth - 8f - 16f - SidebarIconSpace - SidebarCountWidth;
        foreach (Tab tab in tabs) {
            tab.RowHeight = Mathf.Max(SidebarRowHeight, Text.CalcHeight(tab.Label, labelWidth) + 10f);
        }
    }

    public override void OnAcceptKeyPressed() {
        if (selected != null) {
            AddBill(selected);
            Event.current.Use();
        }
    }

    private static Entry MakeEntry(FloatMenuOption option, RecipeDef recipe) {
        ThingDef product = recipe?.ProducedThingDef ?? (recipe != null && !recipe.products.NullOrEmpty() ? recipe.products[0].thingDef : null);
        bool plainRecipe = recipe != null && option.Label == recipe.LabelCap.ToString().TrimEnd();
        return new Entry {
            Option = option,
            Recipe = recipe,
            Product = product,
            Count = recipe != null && recipe.products.Count == 1 ? recipe.products[0].count : 1,
            Label = option.Label,
            ShortLabel = plainRecipe && product != null ? product.LabelCap.ToString() : option.Label,
        };
    }

    private void AssignCategories() {
        Dictionary<ThingCategoryDef, HashSet<ThingCategoryDef>> children = new Dictionary<ThingCategoryDef, HashSet<ThingCategoryDef>>();
        HashSet<ThingCategoryDef> holdsRecipes = new HashSet<ThingCategoryDef>();
        Dictionary<Entry, List<ThingCategoryDef>> paths = new Dictionary<Entry, List<ThingCategoryDef>>();
        foreach (Entry entry in entries) {
            List<ThingCategoryDef> path = new List<ThingCategoryDef>();
            for (ThingCategoryDef category = entry.Product?.FirstThingCategory; category != null && category.parent != null; category = category.parent) {
                path.Insert(0, category);
            }
            paths[entry] = path;
            if (path.Count == 0) {
                continue;
            }
            holdsRecipes.Add(path[path.Count - 1]);
            for (int i = 0; i < path.Count - 1; i++) {
                if (!children.TryGetValue(path[i], out HashSet<ThingCategoryDef> set)) {
                    set = new HashSet<ThingCategoryDef>();
                    children[path[i]] = set;
                }
                set.Add(path[i + 1]);
            }
        }
        foreach (Entry entry in entries) {
            List<ThingCategoryDef> path = paths[entry];
            if (path.Count == 0) {
                continue;
            }
            int depth = 0;
            while (depth < path.Count - 1 && !holdsRecipes.Contains(path[depth]) && children.TryGetValue(path[depth], out var next) && next.Count == 1) {
                depth++;
            }
            entry.Category = path[depth];
            entry.Section = depth + 1 < path.Count ? path[depth + 1] : null;
        }
    }

    private void BuildTabs() {
        tabs.Add(new Tab { Label = "RM_AddBill_All".Translate(), Contains = _ => true, SectionsByCategory = true });
        if (Favorites.Enabled && entries.Any(e => Favorites.IsFavorite(e.Recipe))) {
            tabs.Add(new Tab { Label = "RM_Favorites".Translate(), Icon = Favorites.Icon, Contains = e => Favorites.IsFavorite(e.Recipe) });
        }
        foreach (ThingCategoryDef category in entries.Where(e => e.Category != null).Select(e => e.Category).Distinct()) {
            tabs.Add(new Tab { Label = category.LabelCap, Icon = IconOf(category), Contains = e => e.Category == category, IsCategory = true });
        }
        if (entries.Any(e => e.Category == null) && tabs.Any(t => t.IsCategory)) {
            tabs.Add(new Tab { Label = "RM_AddBill_Other".Translate(), Contains = e => e.Category == null, IsCategory = true });
        }
    }

    private bool Matches(Entry entry) => !search.filter.Active || search.filter.Matches(entry.Label) || search.filter.Matches(entry.ShortLabel);

    private void OnSearchChanged() {
        if (!entries.Any(e => currentTab.Contains(e) && Matches(e))) {
            currentTab = tabs[0];
        }
        if (selected == null || !Matches(selected) || !currentTab.Contains(selected)) {
            selected = entries.FirstOrDefault(e => currentTab.Contains(e) && Matches(e)) ?? selected;
        }
        gridScroll = Vector2.zero;
    }

    private void DrawSidebar(Rect rect) {
        Widgets.DrawMenuSection(rect);
        Rect outRect = rect.ContractedBy(4f);
        Rect viewRect = new Rect(0f, 0f, outRect.width - 16f, tabs.Sum(t => t.RowHeight));
        Widgets.BeginScrollView(outRect, ref sidebarScroll, viewRect);
        float y = 0f;
        foreach (Tab tab in tabs) {
            Rect row = new Rect(0f, y, viewRect.width, tab.RowHeight);
            y += tab.RowHeight;
            int count = entries.Count(e => tab.Contains(e) && Matches(e));
            if (tab == currentTab) {
                Widgets.DrawHighlightSelected(row);
            } else {
                Widgets.DrawHighlightIfMouseover(row);
            }
            if (tab.Icon != null) {
                GUI.DrawTexture(new Rect(row.x + 4f, row.y + (row.height - 22f) / 2f, 22f, 22f), tab.Icon);
            }
            float x = row.x + SidebarIconSpace;
            GUI.color = count == 0 ? Color.gray : Color.white;
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(new Rect(x, row.y, row.xMax - x - SidebarCountWidth, row.height), tab.Label);
            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = Color.gray;
            Widgets.Label(new Rect(row.xMax - SidebarCountWidth, row.y, SidebarCountWidth - 4f, row.height), count.ToString());
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            if (Widgets.ButtonInvisible(row)) {
                currentTab = tab;
                gridScroll = Vector2.zero;
                if (selected == null || !tab.Contains(selected)) {
                    selected = entries.FirstOrDefault(e => tab.Contains(e) && Matches(e)) ?? selected;
                }
            }
        }
        Widgets.EndScrollView();
    }

    private List<(string header, List<Entry> items)> Sections() {
        List<Entry> shown = entries.Where(e => currentTab.Contains(e) && Matches(e)).ToList();
        List<(string, List<Entry>)> sections = new List<(string, List<Entry>)>();
        if (currentTab.SectionsByCategory) {
            foreach (Tab tab in tabs.Where(t => t.IsCategory)) {
                List<Entry> items = shown.Where(tab.Contains).ToList();
                if (items.Count > 0) {
                    sections.Add((tab.Label, items));
                }
            }
            if (sections.Count == 0 && shown.Count > 0) {
                sections.Add((null, shown));
            }
            return sections;
        }
        foreach (IGrouping<ThingCategoryDef, Entry> group in shown.GroupBy(e => e.Section)) {
            sections.Add((group.Key?.LabelCap.ToString(), group.ToList()));
        }
        if (sections.Count == 1) {
            sections[0] = (null, sections[0].Item2);
        } else {
            for (int i = 0; i < sections.Count; i++) {
                sections[i] = (sections[i].Item1 ?? "RM_AddBill_General".Translate().ToString(), sections[i].Item2);
            }
        }
        return sections;
    }

    private void DrawGrid(Rect rect) {
        Widgets.DrawMenuSection(rect);
        Rect outRect = rect.ContractedBy(6f);
        List<(string header, List<Entry> items)> sections = Sections();
        int columns = Mathf.Max(1, Mathf.FloorToInt((outRect.width - 16f) / CellWidth));
        float viewHeight = sections.Sum(s => (s.header != null ? SectionHeaderHeight : 0f) + Mathf.CeilToInt(s.items.Count / (float)columns) * CellHeight + 6f);
        Rect viewRect = new Rect(0f, 0f, outRect.width - 16f, viewHeight);
        if (sections.Count == 0) {
            GUI.color = Color.gray;
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(outRect, "RM_AddBill_NoResults".Translate());
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;
            return;
        }

        Widgets.BeginScrollView(outRect, ref gridScroll, viewRect);
        float y = 0f;
        foreach ((string header, List<Entry> items) in sections) {
            if (header != null) {
                Rect headerRect = new Rect(0f, y, viewRect.width, SectionHeaderHeight);
                Text.Anchor = TextAnchor.LowerLeft;
                Widgets.Label(headerRect, header);
                Text.Anchor = TextAnchor.UpperLeft;
                Widgets.DrawLineHorizontal(0f, headerRect.yMax - 2f, viewRect.width);
                y += SectionHeaderHeight;
            }
            for (int i = 0; i < items.Count; i++) {
                Rect cell = new Rect((i % columns) * CellWidth, y + (i / columns) * CellHeight, CellWidth, CellHeight);
                if (cell.yMax >= gridScroll.y && cell.y <= gridScroll.y + outRect.height) {
                    DrawCell(cell.ContractedBy(2f), items[i]);
                }
            }
            y += Mathf.CeilToInt(items.Count / (float)columns) * CellHeight + 6f;
        }
        Widgets.EndScrollView();
    }

    private void DrawCell(Rect rect, Entry entry) {
        Widgets.DrawBoxSolid(rect, new Color(1f, 1f, 1f, 0.04f));
        if (entry == selected) {
            Widgets.DrawHighlightSelected(rect);
        } else {
            Widgets.DrawHighlightIfMouseover(rect);
        }
        Rect icon = new Rect(rect.x + (rect.width - CellIconSize) / 2f, rect.y + 4f, CellIconSize, CellIconSize);
        DrawIcon(icon, entry);
        if (Favorites.IsFavorite(entry.Recipe)) {
            GUI.DrawTexture(new Rect(rect.xMax - 18f, rect.y + 2f, 16f, 16f), Favorites.Icon);
        }

        Text.Font = GameFont.Tiny;
        if (entry.Count > 1) {
            DrawCountBadge(icon, entry.Count);
        }
        Rect labelRect = new Rect(rect.x + 2f, icon.yMax + 2f, rect.width - 4f, rect.yMax - icon.yMax - 2f);
        entry.CellLabel ??= UiUtil.FitLines(entry.ShortLabel, labelRect.width, labelRect.height);
        Text.Anchor = TextAnchor.UpperCenter;
        Widgets.Label(labelRect, entry.CellLabel);
        Text.Anchor = TextAnchor.UpperLeft;
        Text.Font = GameFont.Small;

        TooltipHandler.TipRegion(rect, entry.Label);
        if (Widgets.ButtonInvisible(rect)) {
            float now = Time.realtimeSinceStartup;
            if (lastClicked == entry && now - lastClickTime < DoubleClickTime) {
                AddBill(entry);
                lastClicked = null;
            } else {
                selected = entry;
                lastClicked = entry;
                lastClickTime = now;
                descriptionScroll = Vector2.zero;
            }
        }
    }

    private void DrawDetails(Rect rect) {
        Widgets.DrawMenuSection(rect);
        Rect inner = rect.ContractedBy(10f);
        if (selected == null) {
            return;
        }
        Entry entry = selected;

        Rect icon = new Rect(inner.x, inner.y, 64f, 64f);
        DrawIcon(icon, entry);
        Rect buttons = new Rect(inner.xMax - 52f, inner.y, 52f, 24f);
        Def infoDef = (Def)entry.Product ?? entry.Recipe;
        if (infoDef != null) {
            Widgets.InfoCardButton(buttons.xMax - 24f, buttons.y, infoDef);
        }
        if (Favorites.Enabled && entry.Recipe != null) {
            Rect star = new Rect(buttons.x, buttons.y, 24f, 24f);
            bool favorite = Favorites.IsFavorite(entry.Recipe);
            TooltipHandler.TipRegion(star, (favorite ? "RM_Favorite_Remove" : "RM_Favorite_Add").Translate());
            if (Widgets.ButtonImage(star, Favorites.Icon, favorite ? Color.white : Color.gray, favorite ? GenUI.MouseoverColor : GenUI.SubtleMouseoverColor)) {
                ReimaginedMenusMod.Settings.ToggleFavorite(entry.Recipe.defName);
                ReimaginedMenusMod.Settings.Write();
                RebuildFavoritesTab();
            }
        }
        DrawTitle(new Rect(icon.xMax + 10f, inner.y, buttons.x - icon.xMax - 14f, TitleHeight), entry.Label);

        const float buttonHeight = 38f;
        Rect addButton = new Rect(inner.x, inner.yMax - buttonHeight, inner.width, buttonHeight);
        float y = icon.yMax + 10f;

        float layoutHeight = 0f;
        if (entry.Recipe != null) {
            layoutTooltip(entry.Recipe, null, null, false);
            layoutHeight = tooltipLayout.Empty ? 0f : tooltipLayout.Size.y;
        }
        string work = WorkText(entry);
        float workHeight = work != null ? 26f : 0f;
        float descriptionHeight = Mathf.Max(60f, addButton.y - y - layoutHeight - workHeight - 16f);

        string description = entry.Product?.description ?? entry.Recipe?.description ?? string.Empty;
        Widgets.LabelScrollable(new Rect(inner.x, y, inner.width, descriptionHeight), description, ref descriptionScroll);
        y += descriptionHeight + 8f;

        if (layoutHeight > 0f) {
            Widgets.BeginGroup(new Rect(inner.x, y, inner.width, layoutHeight));
            layoutTooltip(entry.Recipe, null, null, true);
            Widgets.EndGroup();
            y += layoutHeight;
        }
        if (work != null) {
            GUI.color = Color.gray;
            Widgets.Label(new Rect(inner.x + 6f, y + 4f, inner.width, 22f), work);
            GUI.color = Color.white;
        }

        bool full = BillGiver.BillStack.Count >= MaxBills;
        if (Widgets.ButtonText(addButton, "AddBill".Translate(), active: !full)) {
            AddBill(entry);
        }
        TooltipHandler.TipRegion(addButton, full ? "PasteBillTip_LimitReached".Translate() : "RM_AddBill_AddTip".Translate());
    }

    private static void DrawTitle(Rect rect, string label) {
        Text.Font = GameFont.Medium;
        if (Text.CalcHeight(label, rect.width) > rect.height) {
            Text.Font = GameFont.Small;
        }
        string shown = UiUtil.FitLines(label, rect.width, rect.height);
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(rect, shown);
        Text.Anchor = TextAnchor.UpperLeft;
        Text.Font = GameFont.Small;
        if (shown != label) {
            TooltipHandler.TipRegion(rect, label);
        }
    }

    private static void DrawCountBadge(Rect icon, int count) {
        string text = "x" + count;
        Vector2 size = Text.CalcSize(text);
        Rect badge = new Rect(icon.xMax - size.x - 4f, icon.yMax - size.y, size.x + 4f, size.y);
        Widgets.DrawBoxSolid(badge, new Color(0f, 0f, 0f, 0.6f));
        Text.Anchor = TextAnchor.MiddleCenter;
        Widgets.Label(badge, text);
        Text.Anchor = TextAnchor.UpperLeft;
    }

    private static string WorkText(Entry entry) {
        if (entry.Recipe == null) {
            return null;
        }
        float work = entry.Recipe.workAmount;
        if (work < 0f && entry.Product != null) {
            work = entry.Product.GetStatValueAbstract(StatDefOf.WorkToMake, entry.Product.MadeFromStuff ? GenStuff.DefaultStuffFor(entry.Product) : null);
        }
        return work > 0f ? "RM_AddBill_Work".Translate(work.ToStringWorkAmount()).ToString() : null;
    }

    private void AddBill(Entry entry) {
        if (BillGiver.BillStack.Count >= MaxBills) {
            Messages.Message("PasteBillTip_LimitReached".Translate(), MessageTypeDefOf.RejectInput, historical: false);
            return;
        }
        entry.Option.Chosen(colonistOrdering: false, floatMenu: null);
        SoundDefOf.Tick_High.PlayOneShotOnCamera();
    }

    private void RebuildFavoritesTab() {
        Tab old = currentTab;
        string oldLabel = old.Label;
        tabs.Clear();
        BuildTabs();
        currentTab = tabs.FirstOrDefault(t => t.Label == oldLabel) ?? tabs[0];
        sidebarWidth = 0f;
    }

    private static void DrawIcon(Rect rect, Entry entry) {
        ThingDef iconThing = entry.Recipe?.UIIconThing;
        if (iconThing != null) {
            Widgets.DefIcon(rect, iconThing);
        } else if (entry.Recipe?.UIIcon is Texture2D texture && texture != BaseContent.BadTex) {
            Widgets.DrawTextureFitted(rect, texture, 1f);
        }
    }

    private static Texture2D IconOf(ThingCategoryDef category) {
        return category.icon != null && category.icon != BaseContent.BadTex ? category.icon : null;
    }
}
