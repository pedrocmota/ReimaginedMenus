using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RimWorld;
using UnityEngine;
using Verse;

namespace ReimaginedMenus;

internal static class OperationsBillMenu {
    private enum Kind { Administer, Install, Removal, Other }

    private const int BodyPartSplitThreshold = 8;
    private const int OtherInlineLimit = 6;

    private static readonly ConditionalWeakTable<FloatMenuOption, SurgeryInfo> surgeries = new ConditionalWeakTable<FloatMenuOption, SurgeryInfo>();

    private sealed class SurgeryInfo {
        public RecipeDef Recipe;
        public BodyPartRecord Part;
    }

    public static void Register(FloatMenuOption option, RecipeDef recipe, BodyPartRecord part) {
        if (option != null) {
            surgeries.Remove(option);
            surgeries.Add(option, new SurgeryInfo { Recipe = recipe, Part = part });
        }
    }

    public static List<FloatMenuOption> Organize(Pawn pawn, List<FloatMenuOption> options) {
        MenuNode root = new MenuNode(null);
        MenuNode administer = new MenuNode("RM_Ops_Administer".Translate(), IconOf("Drugs")) { Fixed = true, FixedOrder = 0 };
        MenuNode favorites = new MenuNode("RM_Favorites".Translate(), Favorites.Icon) { Fixed = true, FixedOrder = 1 };
        MenuNode install = new MenuNode("RM_Ops_Install".Translate(), IconOf("BodyPartsBionic")) { Fixed = true, FixedOrder = 2 };
        MenuNode removal = new MenuNode("RM_Ops_Removal".Translate(), IconOf("BodyPartsNatural")) { Fixed = true, FixedOrder = 3 };
        List<(FloatMenuOption option, BodyPartRecord part, float key)> installs = new List<(FloatMenuOption, BodyPartRecord, float)>();
        List<(FloatMenuOption option, BodyPartRecord part, float key)> removals = new List<(FloatMenuOption, BodyPartRecord, float)>();
        List<(FloatMenuOption option, float key)> others = new List<(FloatMenuOption, float)>();

        for (int i = 0; i < options.Count; i++) {
            FloatMenuOption option = options[i];
            surgeries.TryGetValue(option, out SurgeryInfo info);
            Favorites.AddStar(option, info?.Recipe);
            if (Favorites.IsFavorite(info?.Recipe)) {
                favorites.Add(Favorites.Copy(option), i);
            }
            switch (Classify(info?.Recipe)) {
                case Kind.Administer:
                    administer.Add(option, i);
                    break;
                case Kind.Install:
                    installs.Add((option, info.Part, i));
                    break;
                case Kind.Removal:
                    removals.Add((option, info.Part, i));
                    break;
                default:
                    others.Add((option, i));
                    break;
            }
        }

        FillByBodyPart(install, installs, pawn);
        FillByBodyPart(removal, removals, pawn);
        root.AddChild(administer);
        root.AddChild(favorites);
        root.AddChild(install);
        root.AddChild(removal);
        MenuNode otherParent = root;
        if (others.Count > OtherInlineLimit) {
            otherParent = new MenuNode("RM_Ops_Other".Translate()) { Fixed = true, FixedOrder = 4 };
            root.AddChild(otherParent);
        }
        foreach ((FloatMenuOption option, float key) in others) {
            otherParent.Add(option, key);
        }
        return root.Build();
    }

    private static Kind Classify(RecipeDef recipe) {
        if (recipe == null) {
            return Kind.Other;
        }
        Type worker = recipe.workerClass;
        if (Is<Recipe_AdministerIngestible>(worker) || Is<Recipe_AdministerUsableItem>(worker)) {
            return Kind.Administer;
        }
        if (Is<Recipe_RemoveBodyPart>(worker) || Is<Recipe_RemoveImplant>(worker)) {
            return Kind.Removal;
        }
        if (Is<Recipe_InstallArtificialBodyPart>(worker) || Is<Recipe_InstallNaturalBodyPart>(worker)
            || Is<Recipe_InstallImplant>(worker) || Is<Recipe_ChangeImplantLevel>(worker)) {
            return Kind.Install;
        }
        if (IsBodyPartHediff(recipe.addsHediff)) {
            return Kind.Install;
        }
        if (IsBodyPartHediff(recipe.removesHediff)) {
            return Kind.Removal;
        }
        return Kind.Other;
    }

    private static bool Is<T>(Type worker) => worker != null && typeof(T).IsAssignableFrom(worker);

    private static bool IsBodyPartHediff(HediffDef hediff) {
        return hediff != null && (hediff.addedPartProps != null || typeof(Hediff_Implant).IsAssignableFrom(hediff.hediffClass));
    }

    private static void FillByBodyPart(MenuNode node, List<(FloatMenuOption option, BodyPartRecord part, float key)> entries, Pawn pawn) {
        if (entries.Count <= BodyPartSplitThreshold) {
            foreach ((FloatMenuOption option, BodyPartRecord _, float key) in entries) {
                node.Add(option, key);
            }
            return;
        }
        node.ChildrenFirst = false;
        List<BodyPartRecord> anatomy = pawn.RaceProps.body.AllParts;
        object wholeBodyKey = new object();
        Dictionary<object, List<(FloatMenuOption option, BodyPartRecord part, float key)>> byPart = new Dictionary<object, List<(FloatMenuOption, BodyPartRecord, float)>>();
        foreach ((FloatMenuOption option, BodyPartRecord part, float key) entry in entries) {
            object partKey = (object)entry.part?.def ?? wholeBodyKey;
            if (!byPart.TryGetValue(partKey, out var list)) {
                list = new List<(FloatMenuOption, BodyPartRecord, float)>();
                byPart[partKey] = list;
            }
            list.Add(entry);
        }

        foreach (KeyValuePair<object, List<(FloatMenuOption option, BodyPartRecord part, float key)>> pair in byPart) {
            List<(FloatMenuOption option, BodyPartRecord part, float key)> list = pair.Value;
            MenuNode target = node;
            if (list.Count > 1) {
                string label = pair.Key is BodyPartDef partDef ? partDef.LabelCap.ToString() : "WholeBody".Translate().CapitalizeFirst().ToString();
                target = new MenuNode(label);
                node.AddChild(target);
            }
            foreach ((FloatMenuOption option, BodyPartRecord part, float key) in list) {
                target.Add(option, AnatomyKey(anatomy, part, key));
            }
        }
    }

    private static float AnatomyKey(List<BodyPartRecord> anatomy, BodyPartRecord part, float vanillaKey) {
        int index = part == null ? -1 : anatomy.IndexOf(part);
        return (index < 0 ? anatomy.Count : index) * 1000f + vanillaKey;
    }

    private static Texture2D IconOf(string thingCategory) {
        Texture2D icon = DefDatabase<ThingCategoryDef>.GetNamedSilentFail(thingCategory)?.icon;
        return icon != null && icon != BaseContent.BadTex ? icon : null;
    }
}
