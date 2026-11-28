using UnityEngine;
using Verse;

namespace ReimaginedMenus;

internal static class UiUtil {
    public static string FitLines(string label, float width, float height) {
        if (Text.CalcHeight(label, width) <= height) {
            return label;
        }
        string cut = label;
        while (cut.Length > 1 && Text.CalcHeight(cut + "...", width) > height) {
            cut = cut.Substring(0, cut.Length - 1);
        }
        return cut.TrimEnd() + "...";
    }

    public static float SubtleLinkWidth(string label) {
        GameFont font = Text.Font;
        Text.Font = GameFont.Tiny;
        float width = Text.CalcSize(label).x + 12f;
        Text.Font = font;
        return width;
    }

    public static bool SubtleLink(Rect rect, string label, bool active) {
        GameFont font = Text.Font;
        Text.Font = GameFont.Tiny;
        bool hovered = active && Mouse.IsOver(rect);
        GUI.color = !active ? new Color(1f, 1f, 1f, 0.25f) : hovered ? Color.white : Color.gray;
        Text.Anchor = TextAnchor.MiddleCenter;
        Widgets.Label(rect, label);
        Text.Anchor = TextAnchor.UpperLeft;
        if (hovered) {
            Widgets.DrawLineHorizontal(rect.x + 6f, rect.yMax - 3f, rect.width - 12f);
        }
        GUI.color = Color.white;
        Text.Font = font;
        return active && Widgets.ButtonInvisible(rect);
    }
}
