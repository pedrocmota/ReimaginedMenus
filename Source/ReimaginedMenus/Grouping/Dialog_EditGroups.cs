using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace ReimaginedMenus;

public class Dialog_EditGroups : Window {
    private const float CellWidth = 76f;
    private const float CellHeight = 88f;
    private const float CellIconSize = 50f;
    private const float HeaderHeight = 26f;
    private const float CardPad = 4f;
    private const float CardGap = 12f;
    private const float RowGap = 10f;
    private const float EdgeZone = 18f;
    private const float FooterHeight = 32f;
    private const float EdgeScrollZone = 36f;
    private const float EdgeScrollSpeed = 700f;
    private const float FocusDuration = 2.5f;

    private static readonly Color DropFill = new Color(0.35f, 0.6f, 1f, 0.12f);
    private static readonly Color DropBorder = new Color(0.45f, 0.7f, 1f, 0.95f);
    private static readonly Color FocusColor = new Color(1f, 0.85f, 0.3f, 1f);
    private static readonly Color NoticeColor = new Color(1f, 0.85f, 0.5f);

    private enum DropKind {
        Gap,
        Slot,
        NewGroup,
    }

    private sealed class DropTarget {
        public DropKind Kind;
        public int Button;
        public int Index;
        public Rect Marker;
    }

    private sealed class Card {
        public GroupPlan.Button Button;
        public Rect Rect;
        public Rect Frame;
        public Rect Header;
        public readonly List<Rect> Cells = new List<Rect>();
        public int Rows;
        public float RowHeight;
        public bool FirstInRow;
        public bool LastInRow;
    }

    private readonly Stack<GroupEdits.Snapshot> undo = new Stack<GroupEdits.Snapshot>();
    private readonly Dictionary<ThingDef, ThingDef> stuffOf = new Dictionary<ThingDef, ThingDef>();
    private readonly Dictionary<ThingDef, string> cellLabels = new Dictionary<ThingDef, string>();
    private readonly List<Card> cards = new List<Card>();
    private DesignationCategoryDef tab;
    private List<ThingDef> items;
    private List<GroupingEngine.Group> auto;
    private HashSet<ThingDef> available;
    private GroupPlan plan;
    private HashSet<ThingDef> focus;
    private float focusStart;
    private bool scrollToFocus;
    private bool changed;
    private Vector2 scrollPosition;
    private int dragGroup = -1;
    private ThingDef draggedItem;
    private GroupingEngine.Group draggedGroup;
    private bool wasDragging;
    private DropTarget hovered;

    public override Vector2 InitialSize => new Vector2(Mathf.Min(900f, UI.screenWidth - 40f), Mathf.Min(740f, UI.screenHeight - 40f));

    private static ReimaginedMenusSettings Settings => ReimaginedMenusMod.Settings;

    private bool Dragging => draggedItem != null || draggedGroup != null;

    public Dialog_EditGroups(DesignationCategoryDef tab, IEnumerable<ThingDef> focus = null) {
        doCloseX = true;
        absorbInputAroundWindow = true;
        closeOnClickedOutside = false;
        forcePause = true;
        SetTab(tab);
        if (focus != null) {
            this.focus = new HashSet<ThingDef>(focus);
            focusStart = Time.realtimeSinceStartup;
            scrollToFocus = true;
        }
    }

    public static FloatMenuOption ArchitectOption(Designator designator) {
        DesignationCategoryDef tab = ArchitectMenu.TabOf(designator);
        if (tab == null) {
            return null;
        }
        List<ThingDef> focus;
        if (designator is Designator_BuildGroup group) {
            focus = group.Elements.OfType<Designator_Build>().Select(b => b.PlacingDef).OfType<ThingDef>().ToList();
        } else if (designator is Designator_Build build && GroupingEngine.IsCandidate(build)) {
            focus = new List<ThingDef> { (ThingDef)build.PlacingDef };
        } else {
            return null;
        }
        return new FloatMenuOption("RM_Groups_EditFromArchitect".Translate(), () => Find.WindowStack.Add(new Dialog_EditGroups(tab, focus)));
    }

    public override void PostClose() {
        base.PostClose();
        if (changed) {
            Settings.Write();
            ArchitectMenu.Rebuild();
        }
    }

    private void SetTab(DesignationCategoryDef newTab) {
        tab = newTab;
        List<(ThingDef def, Designator_Build designator)> buttons = GroupingEngine.ButtonsOf(tab);
        items = buttons.Select(b => b.def).ToList();
        available = new HashSet<ThingDef>(buttons.Where(b => IsVisible(b.designator)).Select(b => b.def));
        auto = GroupingEngine.AutoGroups(items);
        undo.Clear();
        focus = null;
        scrollPosition = Vector2.zero;
        Replan();
    }

    private void Replan() {
        plan = new GroupPlan(items, auto, Settings, tab.defName);
    }

    private void Apply(Func<bool> edit, SoundDef sound = null) {
        GroupEdits.Snapshot before = GroupEdits.Capture();
        if (!edit()) {
            GroupEdits.Restore(before);
            return;
        }
        Replan();
        if (GroupEdits.Tidy(plan)) {
            Replan();
        }
        undo.Push(before);
        changed = true;
        (sound ?? SoundDefOf.Tick_High).PlayOneShotOnCamera();
    }

    private void Undo() {
        if (undo.Count == 0) {
            return;
        }
        GroupEdits.Restore(undo.Pop());
        Replan();
        changed = true;
        SoundDefOf.Tick_Low.PlayOneShotOnCamera();
    }

    public override void DoWindowContents(Rect inRect) {
        if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Z && (Event.current.control || Event.current.command)) {
            Undo();
            Event.current.Use();
        }

        DrawHeader(new Rect(inRect.x, inRect.y, inRect.width, 36f));
        float y = inRect.y + 42f;
        y = DrawNotice(inRect, y, "RM_Groups_Hint".Translate(), Color.gray);
        if (!Settings.groupingEnabled) {
            y = DrawNotice(inRect, y, "RM_Groups_AutoOff".Translate(), NoticeColor);
        }
        y += 4f;

        Rect footer = new Rect(inRect.x, inRect.yMax - FooterHeight, inRect.width, FooterHeight);
        DrawContent(new Rect(inRect.x, y, inRect.width, footer.y - y - 8f));
        DrawFooter(footer);
        DrawDragged();
    }

    private static float DrawNotice(Rect inRect, float y, string text, Color color) {
        float height = Text.CalcHeight(text, inRect.width);
        GUI.color = color;
        Widgets.Label(new Rect(inRect.x, y, inRect.width, height), text);
        GUI.color = Color.white;
        return y + height + 4f;
    }

    private void DrawHeader(Rect rect) {
        Text.Font = GameFont.Medium;
        string title = "RM_Groups_Title".Translate();
        float titleWidth = Text.CalcSize(title).x;
        Widgets.Label(new Rect(rect.x, rect.y, titleWidth + 4f, rect.height), title);
        Text.Font = GameFont.Small;

        Rect selector = new Rect(rect.x + titleWidth + 16f, rect.y + 3f, Mathf.Min(260f, rect.width - titleWidth - 70f), 30f);
        bool clicked = Widgets.ButtonText(selector, string.Empty);
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(new Rect(selector.x + 10f, selector.y, selector.width - 36f, selector.height), UiUtil.FitLines(TabRegistry.LabelOf(tab.defName), selector.width - 36f, selector.height));
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.DrawTexture(new Rect(selector.xMax - 24f, selector.y + 7f, 16f, 16f), TexButton.ReorderDown);
        TooltipHandler.TipRegion(selector, "RM_Groups_SwitchTab".Translate());
        if (clicked) {
            OpenTabMenu();
        }
    }

    private void OpenTabMenu() {
        List<FloatMenuOption> options = new List<FloatMenuOption>();
        foreach (TabEntry entry in TabRegistry.OrderedTabs()) {
            DesignationCategoryDef def = entry.Def;
            if (def == null || def == tab || TabRegistry.IsDeleted(def)) {
                continue;
            }
            options.Add(new FloatMenuOption(entry.Label, () => SetTab(def)));
        }
        if (options.Count > 0) {
            Find.WindowStack.Add(new FloatMenu(options));
        }
    }

    private float Layout(float width) {
        cards.Clear();
        int maxColumns = Mathf.Max(1, Mathf.FloorToInt((width - 2f * CardPad) / CellWidth));
        List<Card> row = new List<Card>();
        float x = 0f;
        float y = 0f;
        float rowHeight = 0f;
        foreach (GroupPlan.Button button in plan.Buttons) {
            int count = button.Members.Count;
            int columns = button.IsGroup ? Mathf.Min(count, maxColumns) : 1;
            int rows = Mathf.CeilToInt(count / (float)columns);
            float cardWidth = columns * CellWidth + 2f * CardPad;
            float cardHeight = HeaderHeight + rows * CellHeight + CardPad;
            if (x > 0f && x + cardWidth > width) {
                FinishRow(row, rowHeight);
                x = 0f;
                y += rowHeight + RowGap;
                rowHeight = 0f;
            }
            Card card = new Card {
                Button = button,
                Rows = rows,
                Rect = new Rect(x, y, cardWidth, cardHeight),
                Header = new Rect(x, y, cardWidth, HeaderHeight),
                Frame = button.IsGroup ? new Rect(x, y, cardWidth, cardHeight) : new Rect(x, y + HeaderHeight - CardPad, cardWidth, CellHeight + 2f * CardPad),
            };
            for (int i = 0; i < count; i++) {
                card.Cells.Add(new Rect(x + CardPad + (i % columns) * CellWidth, y + HeaderHeight + (i / columns) * CellHeight, CellWidth, CellHeight));
            }
            cards.Add(card);
            row.Add(card);
            x += cardWidth + CardGap;
            rowHeight = Mathf.Max(rowHeight, cardHeight);
        }
        FinishRow(row, rowHeight);
        return y + rowHeight;
    }

    private static void FinishRow(List<Card> row, float rowHeight) {
        if (row.Count == 0) {
            return;
        }
        foreach (Card card in row) {
            card.RowHeight = rowHeight;
        }
        row[0].FirstInRow = true;
        row[row.Count - 1].LastInRow = true;
        row.Clear();
    }

    private void DrawContent(Rect outRect) {
        int group = DragAndDropWidget.NewGroup();
        if (group != -1) {
            dragGroup = group;
        }
        bool repaint = Event.current.type == EventType.Repaint;
        if (repaint) {
            draggedItem = null;
            draggedGroup = null;
            hovered = null;
        }

        if (items.Count < GroupingEngine.MinGroupSize) {
            GUI.color = Color.gray;
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(outRect, "RM_Groups_Nothing".Translate());
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;
            return;
        }

        float width = outRect.width - 16f;
        Rect viewRect = new Rect(0f, 0f, width, Layout(width));
        if (repaint && wasDragging) {
            EdgeScroll(outRect, viewRect);
        }

        Widgets.BeginScrollView(outRect, ref scrollPosition, viewRect);
        Rect visible = new Rect(0f, scrollPosition.y, width, outRect.height);
        bool mouseInView = Mouse.IsOver(visible);
        foreach (Card card in cards) {
            DrawCard(card, mouseInView);
        }
        if (repaint) {
            RegisterDropAreas(visible, width);
            if (Dragging) {
                hovered = DragAndDropWidget.HoveringDropArea(dragGroup) as DropTarget;
                if (hovered != null && IsNoOp(hovered)) {
                    hovered = null;
                }
                if (hovered != null) {
                    DrawDropMarker(hovered);
                }
            }
        }
        Widgets.EndScrollView();
        if (repaint) {
            wasDragging = Dragging;
        }
    }

    private void EdgeScroll(Rect outRect, Rect viewRect) {
        Vector2 mouse = Event.current.mousePosition;
        if (mouse.x < outRect.x || mouse.x > outRect.xMax) {
            return;
        }
        float direction = 0f;
        if (mouse.y < outRect.y + EdgeScrollZone && mouse.y > outRect.y - 2f * EdgeScrollZone) {
            direction = -1f;
        } else if (mouse.y > outRect.yMax - EdgeScrollZone && mouse.y < outRect.yMax + 2f * EdgeScrollZone) {
            direction = 1f;
        }
        if (direction != 0f) {
            float max = Mathf.Max(0f, viewRect.height - outRect.height);
            scrollPosition.y = Mathf.Clamp(scrollPosition.y + direction * EdgeScrollSpeed * RealTime.realDeltaTime, 0f, max);
        }
    }

    private void DrawCard(Card card, bool mouseInView) {
        GroupPlan.Button button = card.Button;
        Widgets.DrawMenuSection(card.Frame);
        if (button.IsGroup) {
            DrawGroupHeader(card, mouseInView);
        }
        for (int i = 0; i < button.Members.Count; i++) {
            DrawCell(card.Cells[i].ContractedBy(2f), button.Members[i], mouseInView);
        }
        if (button.IsGroup && draggedGroup == button.Group) {
            Widgets.DrawBoxSolid(card.Rect, new Color(0f, 0f, 0f, 0.55f));
        }
    }

    private void DrawGroupHeader(Card card, bool mouseInView) {
        GroupingEngine.Group group = card.Button.Group;
        Rect header = card.Header;
        Rect close = new Rect(header.xMax - CardPad - 18f, header.y + 5f, 16f, 16f);
        Rect handle = new Rect(header.x, header.y, close.x - header.x - 2f, header.height);

        bool isDragged = false;
        if (Event.current.type == EventType.Repaint || mouseInView) {
            isDragged = DragAndDropWidget.Draggable(dragGroup, handle, group);
        }
        if (isDragged) {
            draggedGroup = group;
        }
        if (!DragAndDropWidget.Dragging && mouseInView && Mouse.IsOver(handle)) {
            Widgets.DrawHighlight(handle);
        }

        string countText = "x" + group.Defs.Count;
        Rect titleRect = new Rect(header.x + CardPad + 2f, header.y, handle.width - CardPad - 4f, header.height);
        float countWidth = Text.CalcSize(countText).x;
        string label = UiUtil.FitLines(GroupLabel(group), Mathf.Max(30f, titleRect.width - countWidth - 8f), Text.LineHeight);
        float labelWidth = Text.CalcSize(label).x;
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(new Rect(titleRect.x, titleRect.y, labelWidth + 2f, titleRect.height), label);
        if (labelWidth + countWidth + 8f <= titleRect.width) {
            GUI.color = Color.gray;
            Widgets.Label(new Rect(titleRect.x + labelWidth + 6f, titleRect.y, countWidth + 2f, titleRect.height), countText);
            GUI.color = Color.white;
        }
        Text.Anchor = TextAnchor.UpperLeft;
        if (!DragAndDropWidget.Dragging) {
            TooltipHandler.TipRegion(handle, () => GroupLabel(group) + "\n\n" + "RM_Groups_HeaderTip".Translate(), group.GetHashCode() ^ 0x6b21);
        }

        if (DragAndDropWidget.Dragging) {
            GUI.color = Color.gray;
            GUI.DrawTexture(close, TexButton.CloseXSmall);
            GUI.color = Color.white;
        } else if (Widgets.ButtonImage(close, TexButton.CloseXSmall, Color.gray, Color.white)) {
            Apply(() => DissolveGroup(group));
        }
        TooltipHandler.TipRegion(close, "RM_Groups_Dissolve".Translate());
    }

    private void DrawCell(Rect rect, ThingDef def, bool mouseInView) {
        bool over = mouseInView && Mouse.IsOver(rect);
        if (over && Event.current.type == EventType.MouseDown && Event.current.button == 1) {
            OpenItemMenu(def);
            Event.current.Use();
        }
        bool isDragged = false;
        if (Event.current.type == EventType.Repaint || mouseInView) {
            isDragged = DragAndDropWidget.Draggable(dragGroup, rect, def, () => OpenItemMenu(def));
        }
        if (isDragged) {
            draggedItem = def;
        }
        if (scrollToFocus && focus != null && focus.Contains(def)) {
            scrollToFocus = false;
            scrollPosition.y = Mathf.Max(0f, rect.y - 40f);
        }

        float focusAge = Time.realtimeSinceStartup - focusStart;
        if (focus != null && focus.Contains(def) && focusAge < FocusDuration) {
            float pulse = 0.6f + 0.4f * Mathf.Sin(focusAge * 6f);
            Widgets.DrawBoxSolid(rect, new Color(FocusColor.r, FocusColor.g, FocusColor.b, 0.3f * pulse * (1f - focusAge / FocusDuration)));
        }
        if (!isDragged && over && !DragAndDropWidget.Dragging) {
            Widgets.DrawHighlight(rect);
        }

        bool canBuild = available.Contains(def);
        Rect icon = new Rect(rect.x + (rect.width - CellIconSize) / 2f, rect.y + 4f, CellIconSize, CellIconSize);
        Widgets.DefIcon(icon, def, StuffOf(def));
        if (!canBuild || isDragged) {
            Widgets.DrawBoxSolid(icon, new Color(0f, 0f, 0f, isDragged ? 0.6f : 0.45f));
        }

        Text.Font = GameFont.Tiny;
        Rect labelRect = new Rect(rect.x + 2f, icon.yMax + 2f, rect.width - 4f, rect.yMax - icon.yMax - 2f);
        if (!cellLabels.TryGetValue(def, out string label)) {
            label = UiUtil.FitLines(def.LabelCap, labelRect.width, labelRect.height);
            cellLabels[def] = label;
        }
        float alpha = isDragged ? 0.35f : 1f;
        GUI.color = canBuild ? new Color(1f, 1f, 1f, alpha) : new Color(0.6f, 0.6f, 0.6f, alpha);
        Text.Anchor = TextAnchor.UpperCenter;
        Widgets.Label(labelRect, label);
        Text.Anchor = TextAnchor.UpperLeft;
        Text.Font = GameFont.Small;
        GUI.color = Color.white;

        if (plan.IsEdited(def)) {
            GUI.DrawTexture(new Rect(rect.x + 3f, rect.y + 3f, 14f, 14f), TexButton.Rename);
        }
        if (!DragAndDropWidget.Dragging) {
            TooltipHandler.TipRegion(rect, () => Tooltip(def, canBuild), def.shortHash ^ 0x5a17);
        }
    }

    private string Tooltip(ThingDef def, bool canBuild) {
        string text = def.LabelCap + "\n\n" + "RM_Groups_ItemTip".Translate();
        if (plan.IsEdited(def)) {
            text += "\n" + "RM_Groups_EditedTip".Translate();
        }
        if (!canBuild) {
            text += "\n" + "RM_Groups_UnavailableTip".Translate();
        }
        return text;
    }

    private void RegisterDropAreas(Rect visible, float width) {
        for (int i = 0; i < cards.Count; i++) {
            Card card = cards[i];
            float top = card.Rect.y;
            float bottom = card.Rect.y + card.RowHeight;
            float firstRowBottom = card.Rows == 1 ? bottom : top + HeaderHeight + CellHeight;
            float lastRowTop = card.Rows == 1 ? top : top + HeaderHeight + (card.Rows - 1) * CellHeight;
            float before = card.Rect.x - CardGap / 2f;
            float after = card.Rect.xMax + CardGap / 2f;
            Rect left = Rect.MinMaxRect(card.FirstInRow ? 0f : before, top, card.Rect.x + EdgeZone, firstRowBottom);
            Rect right = Rect.MinMaxRect(card.Rect.xMax - EdgeZone, lastRowTop, card.LastInRow ? width : after, bottom);
            AddDropArea(DropKind.Gap, i, i, left, Bar(before, Rect.MinMaxRect(0f, top, 0f, Mathf.Min(firstRowBottom, card.Rect.yMax))), visible);
            AddDropArea(DropKind.Gap, i, i + 1, right, Bar(after, Rect.MinMaxRect(0f, lastRowTop, 0f, card.Rect.yMax)), visible);
        }
        for (int i = 0; i < cards.Count; i++) {
            Card card = cards[i];
            if (!card.Button.IsGroup) {
                continue;
            }
            for (int j = 0; j < card.Cells.Count; j++) {
                Rect cell = card.Cells[j];
                AddDropArea(DropKind.Slot, i, j, new Rect(cell.x, cell.y, cell.width / 2f, cell.height), Bar(cell.x, cell), visible);
                AddDropArea(DropKind.Slot, i, j + 1, new Rect(cell.center.x, cell.y, cell.width / 2f, cell.height), Bar(cell.xMax, cell), visible);
            }
            Rect last = card.Cells[card.Cells.Count - 1];
            AddDropArea(DropKind.Slot, i, card.Cells.Count, card.Rect, Bar(last.xMax, last), visible);
        }
        for (int i = 0; i < cards.Count; i++) {
            Card card = cards[i];
            if (!card.Button.IsGroup) {
                AddDropArea(DropKind.NewGroup, i, 0, card.Frame, card.Frame, visible);
            }
        }
    }

    private static Rect Bar(float x, Rect span) => new Rect(Mathf.Max(0f, x - 1.5f), span.y, 3f, span.height);

    private void AddDropArea(DropKind kind, int button, int index, Rect area, Rect marker, Rect visible) {
        Rect clipped = Rect.MinMaxRect(
            Mathf.Max(area.xMin, visible.xMin),
            Mathf.Max(area.yMin, visible.yMin),
            Mathf.Min(area.xMax, visible.xMax),
            Mathf.Min(area.yMax, visible.yMax));
        if (clipped.width <= 0f || clipped.height <= 0f) {
            return;
        }
        DropTarget target = new DropTarget { Kind = kind, Button = button, Index = index, Marker = marker };
        DragAndDropWidget.DropArea(dragGroup, clipped, dropped => OnDrop(dropped, target), target);
    }

    private void DrawDropMarker(DropTarget target) {
        Card card = cards[target.Button];
        switch (target.Kind) {
            case DropKind.Gap:
                Widgets.DrawBoxSolid(target.Marker, DropBorder);
                break;
            case DropKind.Slot:
                Widgets.DrawBoxSolid(card.Frame, DropFill);
                Widgets.DrawBoxSolid(target.Marker, DropBorder);
                break;
            default:
                Widgets.DrawBoxSolid(card.Frame, DropFill);
                GUI.color = DropBorder;
                Widgets.DrawBox(card.Frame, 2);
                GUI.color = Color.white;
                break;
        }
    }

    private bool IsNoOp(DropTarget target) {
        if (draggedGroup != null) {
            int source = plan.ButtonIndexOf(draggedGroup);
            switch (target.Kind) {
                case DropKind.Gap:
                    return target.Index == source || target.Index == source + 1;
                case DropKind.Slot:
                    return target.Button == source;
                default:
                    return true;
            }
        }
        if (draggedItem == null) {
            return true;
        }
        int from = plan.ButtonIndexOf(draggedItem);
        GroupPlan.Button button = plan.Buttons[from];
        switch (target.Kind) {
            case DropKind.Gap:
                return !button.IsGroup && (target.Index == from || target.Index == from + 1);
            case DropKind.Slot:
                int position = button.Members.IndexOf(draggedItem);
                return target.Button == from && (target.Index == position || target.Index == position + 1);
            default:
                return target.Button == from;
        }
    }

    private void OnDrop(object dropped, DropTarget target) {
        if (dropped is GroupingEngine.Group group) {
            if (target.Kind == DropKind.Gap) {
                Apply(() => MoveGroupToGap(group, target.Index), SoundDefOf.DropElement);
            } else if (target.Kind == DropKind.Slot) {
                Apply(() => MergeGroup(group, target.Button, target.Index), SoundDefOf.DropElement);
            }
        } else if (dropped is ThingDef item) {
            switch (target.Kind) {
                case DropKind.Gap:
                    Apply(() => MoveItemToGap(item, target.Index), SoundDefOf.DropElement);
                    break;
                case DropKind.Slot:
                    Apply(() => PlaceInGroup(item, target.Button, target.Index), SoundDefOf.DropElement);
                    break;
                default:
                    Apply(() => NewGroupWith(item, target.Button), SoundDefOf.DropElement);
                    break;
            }
        }
    }

    private string HintFor(DropTarget target) {
        if (target == null) {
            return null;
        }
        GroupPlan.Button targetButton = plan.Buttons[target.Button];
        if (draggedGroup != null) {
            return target.Kind == DropKind.Gap
                ? "RM_Groups_DropMoveGroup".Translate().ToString()
                : "RM_Groups_DropJoin".Translate(GroupLabel(targetButton.Group)).ToString();
        }
        switch (target.Kind) {
            case DropKind.Gap:
                return (plan.GroupOf(draggedItem) != null ? "RM_Groups_DropOut" : "RM_Groups_DropMove").Translate();
            case DropKind.Slot:
                return plan.ButtonIndexOf(draggedItem) == target.Button
                    ? "RM_Groups_DropReorder".Translate().ToString()
                    : "RM_Groups_DropJoin".Translate(GroupLabel(targetButton.Group)).ToString();
            default:
                return "RM_Groups_DropNew".Translate(targetButton.First.LabelCap);
        }
    }

    private void DrawDragged() {
        if (Event.current.type != EventType.Repaint || !Dragging) {
            return;
        }
        Vector2 mouse = Event.current.mousePosition;
        if (draggedGroup != null) {
            Rect box = new Rect(mouse.x - 32f, mouse.y - 32f, 64f, 64f);
            Widgets.DrawMenuSection(box);
            Widgets.DefIcon(box.ContractedBy(7f), draggedGroup.Defs[0], StuffOf(draggedGroup.Defs[0]));
            Text.Font = GameFont.Tiny;
            string count = "x" + draggedGroup.Defs.Count;
            Vector2 countSize = Text.CalcSize(count);
            Rect badge = new Rect(box.xMax - countSize.x - 6f, box.yMax - countSize.y - 2f, countSize.x + 4f, countSize.y);
            Widgets.DrawBoxSolid(badge, new Color(0f, 0f, 0f, 0.7f));
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(badge, count);
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
        } else {
            Widgets.DefIcon(new Rect(mouse.x - CellIconSize / 2f, mouse.y - CellIconSize / 2f, CellIconSize, CellIconSize), draggedItem, StuffOf(draggedItem));
        }

        string hint = HintFor(hovered);
        if (hint == null) {
            return;
        }
        Vector2 size = Text.CalcSize(hint);
        Rect hintBox = new Rect(mouse.x + 30f, mouse.y + 8f, size.x + 14f, size.y + 6f);
        if (hintBox.xMax > windowRect.width - Margin) {
            hintBox.x = mouse.x - 30f - hintBox.width;
        }
        Widgets.DrawBoxSolid(hintBox, new Color(0.08f, 0.08f, 0.08f, 0.92f));
        Text.Anchor = TextAnchor.MiddleCenter;
        Widgets.Label(hintBox, hint);
        Text.Anchor = TextAnchor.UpperLeft;
    }

    private void DrawFooter(Rect rect) {
        string reset = "RM_Groups_ResetTab".Translate();
        float resetWidth = UiUtil.SubtleLinkWidth(reset);
        if (UiUtil.SubtleLink(new Rect(rect.x, rect.y + 5f, resetWidth, 22f), reset, plan.AnyEdited || plan.HasCustomOrder)) {
            Apply(ResetTab);
        }
        Rect close = new Rect(rect.xMax - 120f, rect.y, 120f, rect.height);
        if (Widgets.ButtonText(close, "CloseButton".Translate())) {
            Close();
        }
        Rect undoRect = new Rect(close.x - 130f, rect.y, 120f, rect.height);
        if (Widgets.ButtonText(undoRect, "RM_Groups_Undo".Translate(), active: undo.Count > 0)) {
            Undo();
        }
        TooltipHandler.TipRegion(undoRect, "RM_Groups_UndoTip".Translate());
    }

    private void OpenItemMenu(ThingDef def) {
        List<FloatMenuOption> options = new List<FloatMenuOption>();
        GroupingEngine.Group current = plan.GroupOf(def);
        if (current != null) {
            options.Add(new FloatMenuOption("RM_Groups_Remove".Translate(), () => Apply(() => MenuUngroup(def))));
            if (current.Defs[0] != def) {
                options.Add(new FloatMenuOption("RM_Groups_MakeFirst".Translate(), () => Apply(() => PlaceInGroup(def, plan.ButtonIndexOf(def), 0))));
            }
        }
        List<FloatMenuOption> groups = plan.Groups
            .Where(g => g != current)
            .Select(g => new FloatMenuOption(GroupLabel(g), () => Apply(() => PlaceInGroup(def, plan.ButtonIndexOf(g), g.Defs.Count)), g.Defs[0]))
            .ToList();
        if (groups.Count > 0) {
            options.Add(SubMenus.Create("RM_Groups_MoveTo".Translate(), groups));
        }
        List<FloatMenuOption> loose = plan.Loose
            .Where(d => d != def)
            .Select(d => new FloatMenuOption(d.LabelCap, () => Apply(() => NewGroupWith(def, plan.ButtonIndexOf(d))), d))
            .ToList();
        if (loose.Count > 0) {
            options.Add(SubMenus.Create("RM_Groups_NewWith".Translate(), loose));
        }
        if (plan.IsEdited(def)) {
            options.Add(new FloatMenuOption("RM_Groups_Reset".Translate(), () => Apply(() => ResetItem(def))));
        }
        if (options.Count > 0) {
            Find.WindowStack.Add(new FloatMenu(options, def.LabelCap));
        }
    }

    private List<List<ThingDef>> Model() => plan.Buttons.Select(b => b.Members.ToList()).ToList();

    private void SaveOrder(List<List<ThingDef>> model) => GroupEdits.SaveOrder(tab.defName, model.SelectMany(m => m));

    private bool MoveItemToGap(ThingDef item, int gap) {
        int source = plan.ButtonIndexOf(item);
        if (source < 0) {
            return false;
        }
        bool inGroup = plan.Buttons[source].IsGroup;
        if (!inGroup && (gap == source || gap == source + 1)) {
            return false;
        }
        List<List<ThingDef>> model = Model();
        if (inGroup) {
            GroupEdits.Ungroup(plan, item);
        }
        model[source].Remove(item);
        if (model[source].Count == 0) {
            model.RemoveAt(source);
            if (source < gap) {
                gap--;
            }
        }
        model.Insert(Mathf.Clamp(gap, 0, model.Count), new List<ThingDef> { item });
        SaveOrder(model);
        return true;
    }

    private bool MoveGroupToGap(GroupingEngine.Group group, int gap) {
        int source = plan.ButtonIndexOf(group);
        if (source < 0 || gap == source || gap == source + 1) {
            return false;
        }
        List<List<ThingDef>> model = Model();
        List<ThingDef> moving = model[source];
        model.RemoveAt(source);
        if (source < gap) {
            gap--;
        }
        model.Insert(Mathf.Clamp(gap, 0, model.Count), moving);
        SaveOrder(model);
        return true;
    }

    private bool PlaceInGroup(ThingDef item, int target, int slot) {
        int source = plan.ButtonIndexOf(item);
        if (source < 0 || target < 0 || target >= plan.Buttons.Count || !plan.Buttons[target].IsGroup) {
            return false;
        }
        List<List<ThingDef>> model = Model();
        List<ThingDef> members = model[target];
        if (source == target) {
            int old = members.IndexOf(item);
            if (slot == old || slot == old + 1) {
                return false;
            }
            members.RemoveAt(old);
            if (old < slot) {
                slot--;
            }
            members.Insert(Mathf.Clamp(slot, 0, members.Count), item);
        } else {
            GroupEdits.JoinGroup(plan, item, plan.Buttons[target].Group);
            model[source].Remove(item);
            if (model[source].Count == 0) {
                model.RemoveAt(source);
            }
            members.Insert(Mathf.Clamp(slot, 0, members.Count), item);
        }
        SaveOrder(model);
        return true;
    }

    private bool MergeGroup(GroupingEngine.Group group, int target, int slot) {
        int source = plan.ButtonIndexOf(group);
        if (source < 0 || source == target || target < 0 || target >= plan.Buttons.Count || !plan.Buttons[target].IsGroup) {
            return false;
        }
        GroupEdits.MergeInto(plan, group, plan.Buttons[target].Group);
        List<List<ThingDef>> model = Model();
        List<ThingDef> moving = model[source];
        List<ThingDef> members = model[target];
        model.RemoveAt(source);
        members.InsertRange(Mathf.Clamp(slot, 0, members.Count), moving);
        SaveOrder(model);
        return true;
    }

    private bool NewGroupWith(ThingDef item, int target) {
        int source = plan.ButtonIndexOf(item);
        if (source < 0 || target < 0 || target >= plan.Buttons.Count || plan.Buttons[target].IsGroup || source == target) {
            return false;
        }
        GroupEdits.JoinItem(plan, item, plan.Buttons[target].First);
        List<List<ThingDef>> model = Model();
        List<ThingDef> members = model[target];
        model[source].Remove(item);
        if (model[source].Count == 0) {
            model.RemoveAt(source);
        }
        members.Add(item);
        SaveOrder(model);
        return true;
    }

    private bool MenuUngroup(ThingDef item) {
        int source = plan.ButtonIndexOf(item);
        if (source < 0 || !plan.Buttons[source].IsGroup) {
            return false;
        }
        GroupEdits.Ungroup(plan, item);
        List<List<ThingDef>> model = Model();
        model[source].Remove(item);
        model.Insert(source + 1, new List<ThingDef> { item });
        SaveOrder(model);
        return true;
    }

    private bool DissolveGroup(GroupingEngine.Group group) {
        int source = plan.ButtonIndexOf(group);
        if (source < 0) {
            return false;
        }
        GroupEdits.Dissolve(group);
        List<List<ThingDef>> model = Model();
        List<ThingDef> members = model[source];
        model.RemoveAt(source);
        model.InsertRange(source, members.Select(m => new List<ThingDef> { m }));
        SaveOrder(model);
        return true;
    }

    private bool ResetItem(ThingDef item) {
        bool grouping = GroupEdits.ResetItem(plan, item);
        bool order = GroupEdits.ForgetOrder(tab.defName, item);
        return grouping || order;
    }

    private bool ResetTab() {
        bool grouping = GroupEdits.ResetTab(plan);
        bool order = GroupEdits.ClearOrder(tab.defName);
        return grouping || order;
    }

    private static string GroupLabel(GroupingEngine.Group group) => group.Defs[0].LabelCap + "...";

    private ThingDef StuffOf(ThingDef def) {
        if (!stuffOf.TryGetValue(def, out ThingDef stuff)) {
            stuff = def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null;
            stuffOf[def] = stuff;
        }
        return stuff;
    }

    private static bool IsVisible(Designator designator) {
        if (Current.ProgramState != ProgramState.Playing) {
            return true;
        }
        try {
            return designator.Visible;
        } catch (Exception) {
            return true;
        }
    }
}
