using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using LudeonTK;
using RimWorld;
using Verse;

namespace ReimaginedMenus;

public static class GroupingEngine {
    public const int MinGroupSize = 2;
    public const int MinCategorySize = 3;
    public const float MaxCategoryCoverage = 0.75f;

    public static readonly IReadOnlyList<GroupingRule> Rules = new GroupingRule[] {
        new BedRule(),
        new WorkTableRule(),
        new PowerPlantRule(),
        new ConduitRule(),
        new ClimateRule(),
        new TrapRule(),
        new ClassFamilyRule(),
        new SeatRule(),
        new EatingTableRule(),
        new FacilityRule(),
        new LightRule(),
        new RecreationRule(),
        new SharedCompsRule(),
        new SpotRule(),
        new NameStemRule(),
    };

    public sealed class Group {
        public readonly string RuleId;
        public readonly List<ThingDef> Defs;

        public Group(string ruleId, List<ThingDef> defs) {
            RuleId = ruleId;
            Defs = defs;
        }
    }

    public const string ManualRuleId = "Manual";

    public static void GroupTab(DesignationCategoryDef category) {
        try {
            List<Designator> designators = category.AllResolvedDesignators;
            List<(ThingDef def, Designator_Build designator)> buttons = ButtonsOf(category);
            if (buttons.Count == 0) {
                return;
            }
            Dictionary<ThingDef, Designator_Build> byDef = buttons.ToDictionary(b => b.def, b => b.designator);
            GroupPlan plan = Plan(buttons.Select(b => b.def).ToList(), category.defName);

            List<Designator> ordered = new List<Designator>();
            List<float> slots = new List<float>();
            foreach (GroupPlan.Button button in plan.Buttons) {
                float natural = button.Members.Min(d => d.uiOrder);
                slots.Add(natural);
                if (button.IsGroup) {
                    ordered.Add(new Designator_BuildGroup(button.Group.RuleId, button.Members.Select(d => byDef[d]).ToList()) { Order = natural });
                } else {
                    ordered.Add(byDef[button.First]);
                }
            }
            if (plan.HasCustomOrder) {
                slots.Sort();
                for (int i = 0; i < ordered.Count; i++) {
                    if (ordered[i] is Designator_BuildGroup group) {
                        group.Order = slots[i];
                    } else {
                        ArchitectMenu.SetOrder(ordered[i], slots[i]);
                    }
                }
            }

            HashSet<Designator> replaced = new HashSet<Designator>(buttons.Select(b => (Designator)b.designator));
            List<Designator> rebuilt = new List<Designator>(designators.Count);
            int next = 0;
            foreach (Designator designator in designators) {
                if (!replaced.Contains(designator)) {
                    rebuilt.Add(designator);
                } else if (next < ordered.Count) {
                    rebuilt.Add(ordered[next++]);
                }
            }
            designators.Clear();
            designators.AddRange(rebuilt);
        } catch (Exception e) {
            Log.Error($"[ReimaginedMenus] Could not group the {category.defName} tab: {e}");
        }
    }

    public static List<(ThingDef def, Designator_Build designator)> ButtonsOf(DesignationCategoryDef category) {
        List<(ThingDef, Designator_Build)> buttons = new List<(ThingDef, Designator_Build)>();
        HashSet<ThingDef> seen = new HashSet<ThingDef>();
        foreach (Designator designator in category.AllResolvedDesignators) {
            if (designator is Designator_BuildGroup group) {
                foreach (Designator_Build member in group.Elements.OfType<Designator_Build>()) {
                    Add(member);
                }
            } else if (designator is Designator_Build build && IsCandidate(build)) {
                Add(build);
            }
        }
        return buttons;

        void Add(Designator_Build build) {
            if (build.PlacingDef is ThingDef def && seen.Add(def)) {
                buttons.Add((def, build));
            }
        }
    }

    public static List<Group> AutoGroups(List<ThingDef> items) {
        return ReimaginedMenusMod.Settings.groupingEnabled ? Compute(items) : new List<Group>();
    }

    public static GroupPlan Plan(List<ThingDef> items, string tabKey) => new GroupPlan(items, AutoGroups(items), ReimaginedMenusMod.Settings, tabKey);

    public static List<Group> Compute(List<ThingDef> category) {
        List<Group> groups = new List<Group>();
        if (category.Count < MinCategorySize) {
            return groups;
        }
        int maxGroupSize = Math.Max(MinGroupSize, (int)Math.Floor(category.Count * MaxCategoryCoverage));
        List<ThingDef> pending = new List<ThingDef>(category);

        foreach (GroupingRule rule in Rules) {
            List<ThingDef> eligible = pending.Where(d => rule.AppliesToWorkTables || !d.IsWorkTable).ToList();
            if (eligible.Count < MinGroupSize) {
                continue;
            }
            rule.Prepare(category, eligible);

            Dictionary<ThingDef, List<string>> keys = new Dictionary<ThingDef, List<string>>();
            Dictionary<string, List<ThingDef>> buckets = new Dictionary<string, List<ThingDef>>();
            List<string> bucketOrder = new List<string>();
            foreach (ThingDef def in eligible) {
                List<string> keyPath = new List<string>();
                if (!rule.TryGetKey(def, keyPath) || keyPath.Count == 0) {
                    continue;
                }
                keys[def] = keyPath;
                if (!buckets.TryGetValue(keyPath[0], out List<ThingDef> bucket)) {
                    bucket = new List<ThingDef>();
                    buckets[keyPath[0]] = bucket;
                    bucketOrder.Add(keyPath[0]);
                }
                bucket.Add(def);
            }

            foreach (string key in bucketOrder) {
                List<ThingDef> bucket = buckets[key];
                if (bucket.Count < MinGroupSize) {
                    continue;
                }
                foreach (List<ThingDef> part in Split(bucket, keys, 1)) {
                    if (part.Count >= MinGroupSize && part.Count <= maxGroupSize) {
                        groups.Add(new Group(rule.Id, part));
                        pending.RemoveAll(part.Contains);
                    }
                }
            }
        }
        return groups;
    }

    private static List<List<ThingDef>> Split(List<ThingDef> bucket, Dictionary<ThingDef, List<string>> keys, int level) {
        Dictionary<string, List<ThingDef>> parts = new Dictionary<string, List<ThingDef>>();
        List<string> order = new List<string>();
        foreach (ThingDef def in bucket) {
            List<string> keyPath = keys[def];
            if (keyPath.Count <= level) {
                return new List<List<ThingDef>> { bucket };
            }
            if (!parts.TryGetValue(keyPath[level], out List<ThingDef> part)) {
                part = new List<ThingDef>();
                parts[keyPath[level]] = part;
                order.Add(keyPath[level]);
            }
            part.Add(def);
        }
        if (parts.Count == 1) {
            return Split(bucket, keys, level + 1);
        }
        if (parts.Values.Any(p => p.Count < MinGroupSize)) {
            return new List<List<ThingDef>> { bucket };
        }
        List<List<ThingDef>> result = new List<List<ThingDef>>();
        foreach (string key in order) {
            result.AddRange(Split(parts[key], keys, level + 1));
        }
        return result;
    }

    [DebugAction("Reimagined Menus", "Log Architect groups", allowedGameStates = AllowedGameStates.Entry | AllowedGameStates.Playing)]
    public static void LogGroups() {
        StringBuilder text = new StringBuilder("[ReimaginedMenus] Architect groups:");
        foreach (DesignationCategoryDef category in DefDatabase<DesignationCategoryDef>.AllDefsListForReading) {
            if (TabRegistry.IsDeleted(category)) {
                continue;
            }
            List<Designator> designators = category.AllResolvedDesignators;
            List<Designator_BuildGroup> groups = designators.OfType<Designator_BuildGroup>().ToList();
            List<string> loose = designators.OfType<Designator_Build>().Select(d => d.PlacingDef.defName).ToList();
            text.AppendLine().AppendLine($"== {category.defName}: {groups.Count} groups, {loose.Count} ungrouped");
            foreach (Designator_BuildGroup group in groups) {
                text.AppendLine($"  [{group.RuleId}] " + string.Join(", ", group.Elements.OfType<Designator_Build>().Select(d => d.PlacingDef.defName)));
            }
            if (loose.Count > 0) {
                text.AppendLine("  (ungrouped) " + string.Join(", ", loose));
            }
        }
        Log.Message(text.ToString());
    }

    public static bool IsCandidate(Designator_Build build) {
        return build.GetType() == typeof(Designator_Build)
            && build.sourcePrecept == null
            && build.PlacingDef is ThingDef { designatorDropdown: null };
    }

    public static void Flatten(List<Designator> designators) {
        for (int i = designators.Count - 1; i >= 0; i--) {
            if (designators[i] is Designator_BuildGroup group) {
                designators.RemoveAt(i);
                designators.InsertRange(i, group.Elements);
            }
        }
    }
}
