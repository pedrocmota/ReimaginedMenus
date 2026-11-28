using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace ReimaginedMenus;

internal static class WorkbenchBillMenu {
    private const int FlatMenuLimit = 10;
    private const int MinSubMenuSize = 3;
    private const int MaxCategoryDepth = 3;

    public static List<FloatMenuOption> Organize(Thing table, List<FloatMenuOption> options) {
        Dictionary<FloatMenuOption, RecipeDef> recipes = RecipeMatcher.Match(table, options);
        foreach (KeyValuePair<FloatMenuOption, RecipeDef> pair in recipes) {
            Favorites.AddStar(pair.Key, pair.Value);
        }
        if (options.Count <= FlatMenuLimit) {
            return options;
        }

        MenuNode root = new MenuNode(null);
        MenuNode favorites = new MenuNode("RM_Favorites".Translate(), Favorites.Icon) { Fixed = true };
        for (int i = 0; i < options.Count; i++) {
            FloatMenuOption option = options[i];
            recipes.TryGetValue(option, out RecipeDef recipe);
            if (Favorites.IsFavorite(recipe)) {
                favorites.Add(Favorites.Copy(option), i);
            }
            MenuNode node = root;
            foreach (ThingCategoryDef category in CategoryPath(recipe)) {
                node = node.GetOrAddChild(category, () => new MenuNode(category.LabelCap, IconOf(category)));
            }
            node.Add(option, i);
        }

        root.Simplify(MinSubMenuSize);
        root = root.SkipSingleChildLevels();
        if (!favorites.IsEmpty) {
            root.AddChild(favorites);
        }
        return root.Build();
    }

    private static List<ThingCategoryDef> CategoryPath(RecipeDef recipe) {
        List<ThingCategoryDef> path = new List<ThingCategoryDef>();
        ThingDef product = recipe?.ProducedThingDef ?? (recipe?.products.NullOrEmpty() == false ? recipe.products[0].thingDef : null);
        for (ThingCategoryDef category = product?.FirstThingCategory; category != null && category.parent != null; category = category.parent) {
            path.Insert(0, category);
        }
        if (path.Count > MaxCategoryDepth) {
            path.RemoveRange(MaxCategoryDepth, path.Count - MaxCategoryDepth);
        }
        return path;
    }

    private static Texture2D IconOf(ThingCategoryDef category) {
        return category.icon != null && category.icon != BaseContent.BadTex ? category.icon : null;
    }
}
