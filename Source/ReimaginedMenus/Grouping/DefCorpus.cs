using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace ReimaginedMenus;

internal static class DefCorpus {
    private const float GenericCompFraction = 0.03f;
    private const int GenericCompMinimum = 8;

    private const float LightAssociationFraction = 0.75f;

    private static bool built;
    private static int genericThreshold;
    private static readonly Dictionary<Type, int> compFrequency = new Dictionary<Type, int>();
    private static readonly Dictionary<Type, int> compFrequencyAmongGlowers = new Dictionary<Type, int>();
    private static readonly Dictionary<ThingDef, HashSet<ThingDef>> facilityLinks = new Dictionary<ThingDef, HashSet<ThingDef>>();
    private static readonly Dictionary<ThingDef, List<Type>> compKeysCache = new Dictionary<ThingDef, List<Type>>();
    private static readonly Dictionary<ThingDef, HashSet<RecipeDef>> recipes = new Dictionary<ThingDef, HashSet<RecipeDef>>();
    private static readonly HashSet<ThingDef> emptyLinks = new HashSet<ThingDef>();
    private static readonly HashSet<RecipeDef> emptyRecipes = new HashSet<RecipeDef>();

    public static HashSet<RecipeDef> RecipesOf(ThingDef workTable) {
        EnsureBuilt();
        return recipes.TryGetValue(workTable, out HashSet<RecipeDef> set) ? set : emptyRecipes;
    }

    public static bool IsGenericComp(Type compKey) {
        EnsureBuilt();
        return compFrequency.TryGetValue(compKey, out int count) && count >= genericThreshold;
    }

    public static bool IsLightAssociatedComp(Type compKey) {
        EnsureBuilt();
        if (!compFrequency.TryGetValue(compKey, out int count) || count == 0) {
            return false;
        }
        compFrequencyAmongGlowers.TryGetValue(compKey, out int glowing);
        return glowing >= count * LightAssociationFraction;
    }

    public static HashSet<ThingDef> FacilityLinks(ThingDef facility) {
        EnsureBuilt();
        return facilityLinks.TryGetValue(facility, out HashSet<ThingDef> links) ? links : emptyLinks;
    }

    public static List<Type> CompKeys(ThingDef def) {
        if (compKeysCache.TryGetValue(def, out List<Type> keys)) {
            return keys;
        }
        keys = new List<Type>();
        if (def.comps != null) {
            foreach (CompProperties props in def.comps) {
                Type key = props.compClass == null || props.compClass == typeof(ThingComp) ? props.GetType() : props.compClass;
                if (!keys.Contains(key)) {
                    keys.Add(key);
                }
            }
        }
        compKeysCache[def] = keys;
        return keys;
    }

    public static bool HasCompOfType(ThingDef def, Type compType) {
        foreach (Type key in CompKeys(def)) {
            if (compType.IsAssignableFrom(key)) {
                return true;
            }
        }
        return false;
    }

    public static bool Glows(ThingDef def) => HasCompOfType(def, typeof(CompGlower));

    public static bool IsSpot(ThingDef def) {
        if (def.MadeFromStuff || def.CostStuffCount > 0 || !def.CostList.NullOrEmpty()) {
            return false;
        }
        float workToBuild = def.statBases == null
            ? StatDefOf.WorkToBuild.defaultBaseValue
            : def.statBases.GetStatValueFromList(StatDefOf.WorkToBuild, StatDefOf.WorkToBuild.defaultBaseValue);
        return workToBuild <= 0f;
    }

    private static void EnsureBuilt() {
        if (built) {
            return;
        }
        built = true;

        foreach (RecipeDef recipe in DefDatabase<RecipeDef>.AllDefsListForReading) {
            if (recipe.recipeUsers == null) {
                continue;
            }
            foreach (ThingDef user in recipe.recipeUsers) {
                RecipeSetOf(user).Add(recipe);
            }
        }

        int buildables = 0;
        foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading) {
            CollectFacilityLinks(def);
            if (def.recipes != null && def.IsWorkTable) {
                RecipeSetOf(def).UnionWith(def.recipes);
            }
            if (def.designationCategory == null) {
                continue;
            }
            buildables++;
            bool glows = Glows(def);
            foreach (Type key in CompKeys(def)) {
                compFrequency.Increment(key);
                if (glows) {
                    compFrequencyAmongGlowers.Increment(key);
                }
            }
        }
        genericThreshold = Math.Max(GenericCompMinimum, (int)Math.Ceiling(buildables * GenericCompFraction));
    }

    private static void CollectFacilityLinks(ThingDef def) {
        CompProperties_AffectedByFacilities affected = def.GetCompProperties<CompProperties_AffectedByFacilities>();
        if (affected?.linkableFacilities != null) {
            foreach (ThingDef facility in affected.linkableFacilities) {
                LinksOf(facility).Add(def);
            }
        }
        CompProperties_Facility facilityProps = def.GetCompProperties<CompProperties_Facility>();
        if (facilityProps?.linkableBuildings != null) {
            LinksOf(def).UnionWith(facilityProps.linkableBuildings);
        }
    }

    private static HashSet<ThingDef> LinksOf(ThingDef facility) {
        if (!facilityLinks.TryGetValue(facility, out HashSet<ThingDef> links)) {
            links = new HashSet<ThingDef>();
            facilityLinks[facility] = links;
        }
        return links;
    }

    private static HashSet<RecipeDef> RecipeSetOf(ThingDef workTable) {
        if (!recipes.TryGetValue(workTable, out HashSet<RecipeDef> set)) {
            set = new HashSet<RecipeDef>();
            recipes[workTable] = set;
        }
        return set;
    }

    private static void Increment(this Dictionary<Type, int> counter, Type key) {
        counter.TryGetValue(key, out int value);
        counter[key] = value + 1;
    }
}
