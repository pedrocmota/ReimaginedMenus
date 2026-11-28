using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace ReimaginedMenus;

internal static class SubMenus {
    public static FloatMenuOption Create(string label, List<FloatMenuOption> options, Texture2D icon = null, Color? iconColor = null) {
        return new FloatMenuOption_SubMenu(label, options, icon, iconColor ?? Color.white);
    }
}

internal sealed class FloatMenuOption_SubMenu : FloatMenuOption {
    private const float ArrowWidth = 16f;
    private const float SwitchDelay = 0.15f;
    private const float CloseDelay = 0.3f;

    private readonly List<FloatMenuOption> subOptions;
    private float hoverStart = -1f;
    private float lastHovered;
    private bool clicked;

    public FloatMenuOption_SubMenu(string label, List<FloatMenuOption> subOptions, Texture2D icon, Color iconColor)
        : base(label, null, icon, iconColor, extraPartWidth: ArrowWidth, extraPartOnGUI: DrawArrow, extraPartRightJustified: true) {
        this.subOptions = subOptions;
        action = () => clicked = true;
    }

    public override bool DoGUI(Rect rect, bool colonistOrdering, FloatMenu floatMenu) {
        if (floatMenu == null) {
            return base.DoGUI(rect, colonistOrdering, floatMenu);
        }
        float now = Time.realtimeSinceStartup;
        bool open = SubMenuCascade.IsOpen(this);
        Rect hoverRect = new Rect(rect.x, rect.y, rect.width, rect.height - 1f);
        if (Mouse.IsOver(hoverRect)) {
            if (hoverStart < 0f) {
                hoverStart = now;
            }
            lastHovered = now;
            if (!open && (!SubMenuCascade.HasOpenChild(floatMenu) || now - hoverStart >= SwitchDelay)) {
                SubMenuCascade.Open(floatMenu, this, rect, subOptions);
                open = true;
            }
        } else {
            hoverStart = -1f;
            if (open && Mouse.IsOver(floatMenu.windowRect.AtZero()) && now - lastHovered >= CloseDelay) {
                SubMenuCascade.CloseChildrenOf(floatMenu);
                open = false;
            }
        }

        clicked = false;
        base.DoGUI(rect, colonistOrdering, floatMenu);
        if (clicked && !open) {
            SubMenuCascade.Open(floatMenu, this, rect, subOptions);
            open = true;
        }
        if (open) {
            Widgets.DrawHighlight(rect);
        }
        return false;
    }

    private static bool DrawArrow(Rect rect) {
        TextAnchor anchor = Text.Anchor;
        Color color = GUI.color;
        Text.Anchor = TextAnchor.MiddleRight;
        GUI.color = new Color(color.r, color.g, color.b, color.a * 0.6f);
        Widgets.Label(new Rect(rect.x, rect.y, rect.width - 4f, rect.height), ">");
        Text.Anchor = anchor;
        GUI.color = color;
        return false;
    }
}

internal sealed class FloatMenu_SubMenu : FloatMenu {
    public readonly FloatMenu ParentMenu;
    public readonly FloatMenuOption_SubMenu Owner;
    private readonly Rect anchor;

    public FloatMenu_SubMenu(List<FloatMenuOption> options, FloatMenu parentMenu, FloatMenuOption_SubMenu owner, Rect anchor) : base(options) {
        ParentMenu = parentMenu;
        Owner = owner;
        this.anchor = anchor;
        onlyOneOfTypeAllowed = false;
        vanishIfMouseDistant = false;
    }

    protected override void SetInitialSizeAndPosition() {
        Vector2 size = InitialSize;
        float x = anchor.xMax - 1f;
        if (x + size.x > UI.screenWidth) {
            x = Mathf.Max(0f, anchor.xMin - size.x + 1f);
        }
        float y = Mathf.Clamp(anchor.yMin, 0f, Mathf.Max(0f, UI.screenHeight - size.y));
        windowRect = new Rect(x, y, size.x, size.y);
    }

    public override void DoWindowContents(Rect rect) {
        if (!SubMenuCascade.KeepOpen(this)) {
            return;
        }
        base.DoWindowContents(rect);
    }

    public override void PreOptionChosen(FloatMenuOption opt) {
        base.PreOptionChosen(opt);
        if (opt is not FloatMenuOption_SubMenu) {
            SubMenuCascade.CloseAll(closeRoot: true);
        }
    }

    public override void PostClose() {
        base.PostClose();
        SubMenuCascade.Notify_Closed(this);
    }
}

internal static class SubMenuCascade {
    private const float CloseDistance = 95f;

    private static readonly AccessTools.FieldRef<FloatMenu, Vector2> scrollPositionRef = AccessTools.FieldRefAccess<FloatMenu, Vector2>("scrollPosition");

    private static readonly List<FloatMenu_SubMenu> open = new List<FloatMenu_SubMenu>();
    private static FloatMenu root;
    private static bool rootVanishSetting;

    public static bool IsOpen(FloatMenuOption_SubMenu owner) => open.Exists(m => m.Owner == owner);

    public static bool HasOpenChild(FloatMenu menu) => open.Exists(m => m.ParentMenu == menu);

    public static void Open(FloatMenu parent, FloatMenuOption_SubMenu owner, Rect optionRect, List<FloatMenuOption> options) {
        if (options.NullOrEmpty()) {
            return;
        }
        FloatMenu parentRoot = parent is FloatMenu_SubMenu ? root : parent;
        if (parentRoot != root) {
            CloseAll(closeRoot: false);
            root = parent;
            rootVanishSetting = parent.vanishIfMouseDistant;
            parent.vanishIfMouseDistant = false;
        }
        CloseChildrenOf(parent);

        Vector2 scroll = scrollPositionRef(parent);
        Rect anchor = new Rect(parent.windowRect.x + optionRect.x - scroll.x, parent.windowRect.y + optionRect.y - scroll.y, optionRect.width, optionRect.height);
        SoundDef openSound = SoundDefOf.FloatMenu_Open;
        SoundDefOf.FloatMenu_Open = null;
        FloatMenu_SubMenu menu;
        try {
            menu = new FloatMenu_SubMenu(options, parent, owner, anchor);
        } finally {
            SoundDefOf.FloatMenu_Open = openSound;
        }
        open.Add(menu);
        Find.WindowStack.Add(menu);
    }

    public static void CloseChildrenOf(FloatMenu parent) {
        int index = open.FindIndex(m => m.ParentMenu == parent);
        if (index >= 0) {
            CloseFrom(index);
        }
    }

    public static void CloseAll(bool closeRoot) {
        FloatMenu oldRoot = root;
        CloseFrom(0);
        if (closeRoot && oldRoot != null) {
            Find.WindowStack.TryRemove(oldRoot, doCloseSound: false);
        }
    }

    public static bool KeepOpen(FloatMenu_SubMenu menu) {
        if (!open.Contains(menu) || !Find.WindowStack.IsOpen(menu.ParentMenu)) {
            Find.WindowStack.TryRemove(menu, doCloseSound: false);
            return false;
        }
        if (menu == open[open.Count - 1] && MouseFarFromCascade()) {
            CloseAll(closeRoot: true);
            SoundDefOf.FloatMenu_Cancel.PlayOneShotOnCamera();
            return false;
        }
        return true;
    }

    public static void Notify_Closed(FloatMenu_SubMenu menu) {
        int index = open.IndexOf(menu);
        if (index >= 0) {
            CloseFrom(index);
        }
    }

    private static void CloseFrom(int index) {
        for (int i = open.Count - 1; i >= index; i--) {
            FloatMenu_SubMenu menu = open[i];
            open.RemoveAt(i);
            Find.WindowStack.TryRemove(menu, doCloseSound: false);
        }
        if (open.Count == 0 && root != null) {
            root.vanishIfMouseDistant = rootVanishSetting;
            root = null;
        }
    }

    private static bool MouseFarFromCascade() {
        Vector2 mouse = UI.MousePositionOnUIInverted;
        if (root != null && GenUI.DistFromRect(root.windowRect, mouse) <= CloseDistance) {
            return false;
        }
        foreach (FloatMenu_SubMenu menu in open) {
            if (GenUI.DistFromRect(menu.windowRect, mouse) <= CloseDistance) {
                return false;
            }
        }
        return true;
    }
}
