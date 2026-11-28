using System;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace ReimaginedMenus;

[StaticConstructorOnStartup]
internal static class Favorites {
    private const float StarSize = 24f;
    private const float StarWidth = 26f;

    public static readonly Texture2D Icon = ContentFinder<Texture2D>.Get("ReimaginedMenus/Favorite", reportFailure: false);

    private static readonly Func<object, object> memberwiseClone =
        AccessTools.MethodDelegate<Func<object, object>>(AccessTools.Method(typeof(object), "MemberwiseClone"));

    public static FloatMenuOption Copy(FloatMenuOption option) => (FloatMenuOption)memberwiseClone(option);

    public static bool Enabled => Icon != null;

    public static bool IsFavorite(RecipeDef recipe) => Enabled && recipe != null && ReimaginedMenusMod.Settings.IsFavorite(recipe.defName);

    public static void AddStar(FloatMenuOption option, RecipeDef recipe) {
        if (!Enabled || recipe == null) {
            return;
        }
        Func<Rect, bool> original = option.extraPartOnGUI;
        option.extraPartWidth += StarWidth;
        option.extraPartRightJustified = true;
        option.extraPartOnGUI = rect => {
            Rect star = new Rect(rect.x + 2f, rect.y + (rect.height - StarSize) / 2f, StarSize, StarSize);
            bool favorite = IsFavorite(recipe);
            TooltipHandler.TipRegion(star, (favorite ? "RM_Favorite_Remove" : "RM_Favorite_Add").Translate());
            if (Widgets.ButtonImage(star, Icon, favorite ? Color.white : Color.gray, favorite ? GenUI.MouseoverColor : GenUI.SubtleMouseoverColor)) {
                ReimaginedMenusMod.Settings.ToggleFavorite(recipe.defName);
                ReimaginedMenusMod.Settings.Write();
            }
            rect.xMin += StarWidth;
            return original != null && original(rect);
        };
    }
}
