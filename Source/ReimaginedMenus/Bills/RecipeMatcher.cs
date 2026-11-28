using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace ReimaginedMenus;

internal static class RecipeMatcher {
    public static Dictionary<FloatMenuOption, RecipeDef> Match(Thing table, List<FloatMenuOption> options) {
        List<(RecipeDef recipe, string label)> expected = ExpectedOptions(table);
        Dictionary<FloatMenuOption, RecipeDef> result = new Dictionary<FloatMenuOption, RecipeDef>();

        if (expected.Count == options.Count) {
            bool sameLabels = true;
            for (int i = 0; i < options.Count && sameLabels; i++) {
                sameLabels = options[i].Label == expected[i].label;
            }
            if (sameLabels) {
                for (int i = 0; i < options.Count; i++) {
                    result[options[i]] = expected[i].recipe;
                }
                return result;
            }
        }

        Dictionary<string, Queue<RecipeDef>> byLabel = new Dictionary<string, Queue<RecipeDef>>();
        foreach ((RecipeDef recipe, string label) in expected) {
            if (!byLabel.TryGetValue(label, out Queue<RecipeDef> queue)) {
                queue = new Queue<RecipeDef>();
                byLabel[label] = queue;
            }
            queue.Enqueue(recipe);
        }
        foreach (FloatMenuOption option in options) {
            if (option.Label != null && byLabel.TryGetValue(option.Label, out Queue<RecipeDef> queue) && queue.Count > 0) {
                result[option] = queue.Dequeue();
            }
        }
        return result;
    }

    private static List<(RecipeDef, string)> ExpectedOptions(Thing table) {
        List<(RecipeDef, string)> expected = new List<(RecipeDef, string)>();
        List<Ideo> ideos = Faction.OfPlayer?.ideos?.AllIdeos.ToList() ?? new List<Ideo>();
        foreach (RecipeDef recipe in table.def.AllRecipes) {
            if (!recipe.AvailableNow || !recipe.AvailableOnNow(table)) {
                continue;
            }
            expected.Add((recipe, Clean(recipe.LabelCap)));
            foreach (Ideo ideo in ideos) {
                foreach (Precept_Building building in ideo.cachedPossibleBuildings) {
                    if (building.ThingDef == recipe.ProducedThingDef) {
                        expected.Add((recipe, Clean("RecipeMake".Translate(building.LabelCap).CapitalizeFirst())));
                    }
                }
            }
        }
        return expected;
    }

    private static string Clean(string label) => label.NullOrEmpty() ? "(missing label)" : label.TrimEnd();
}
