using System.Collections.Generic;
using System.Linq;
using Verse;

namespace ReimaginedMenus;

internal static class GroupEdits {
    public sealed class Snapshot {
        public readonly HashSet<string> Ungrouped;
        public readonly Dictionary<string, string> GroupWith;
        public readonly List<ButtonOrder> Orders;

        public Snapshot(ReimaginedMenusSettings settings) {
            Ungrouped = new HashSet<string>(settings.ungrouped);
            GroupWith = new Dictionary<string, string>(settings.groupWith);
            Orders = Copy(settings.buttonOrders);
        }

        public static List<ButtonOrder> Copy(List<ButtonOrder> orders) {
            return orders.Select(o => new ButtonOrder(o.tab, new List<string>(o.items))).ToList();
        }
    }

    private static ReimaginedMenusSettings Settings => ReimaginedMenusMod.Settings;

    public static bool AnyEdits => Settings.ungrouped.Count > 0 || Settings.groupWith.Count > 0 || Settings.buttonOrders.Count > 0;

    public static Snapshot Capture() => new Snapshot(Settings);

    public static void Restore(Snapshot snapshot) {
        Settings.ungrouped = new HashSet<string>(snapshot.Ungrouped);
        Settings.groupWith = new Dictionary<string, string>(snapshot.GroupWith);
        Settings.buttonOrders = Snapshot.Copy(snapshot.Orders);
    }

    public static void SaveOrder(string tabKey, IEnumerable<ThingDef> sequence) {
        Settings.SetButtonOrder(tabKey, sequence.Select(d => d.defName).ToList());
    }

    public static bool ForgetOrder(string tabKey, ThingDef def) {
        List<string> order = Settings.ButtonOrderOf(tabKey);
        return order != null && order.Remove(def.defName);
    }

    public static bool ClearOrder(string tabKey) => Settings.ClearButtonOrder(tabKey);

    public static bool MergeInto(GroupPlan plan, GroupingEngine.Group source, GroupingEngine.Group target) {
        if (source == target) {
            return false;
        }
        ThingDef anchor = target.Defs.FirstOrDefault(d => !plan.IsEdited(d)) ?? target.Defs[0];
        foreach (ThingDef def in source.Defs) {
            Settings.ungrouped.Remove(def.defName);
            Settings.groupWith[def.defName] = anchor.defName;
        }
        return true;
    }

    public static bool JoinItem(GroupPlan plan, ThingDef item, ThingDef target) {
        if (item == target) {
            return false;
        }
        GroupingEngine.Group targetGroup = plan.GroupOf(target);
        if (targetGroup != null) {
            return JoinGroup(plan, item, targetGroup);
        }
        Detach(plan, item);
        Settings.ungrouped.Remove(item.defName);
        Settings.groupWith[item.defName] = target.defName;
        return true;
    }

    public static bool JoinGroup(GroupPlan plan, ThingDef item, GroupingEngine.Group group) {
        if (group.Defs.Contains(item)) {
            return false;
        }
        ThingDef anchor = group.Defs.FirstOrDefault(d => !plan.IsEdited(d)) ?? group.Defs[0];
        Detach(plan, item);
        Settings.ungrouped.Remove(item.defName);
        Settings.groupWith[item.defName] = anchor.defName;
        return true;
    }

    public static bool Ungroup(GroupPlan plan, ThingDef item) {
        if (plan.GroupOf(item) == null) {
            return false;
        }
        Detach(plan, item);
        Settings.groupWith.Remove(item.defName);
        Settings.ungrouped.Add(item.defName);
        return true;
    }

    public static bool Dissolve(GroupingEngine.Group group) {
        foreach (ThingDef def in group.Defs) {
            Settings.groupWith.Remove(def.defName);
            Settings.ungrouped.Add(def.defName);
        }
        return group.Defs.Count > 0;
    }

    public static bool ResetItem(GroupPlan plan, ThingDef item) {
        if (!plan.IsEdited(item)) {
            return false;
        }
        Detach(plan, item);
        Settings.groupWith.Remove(item.defName);
        Settings.ungrouped.Remove(item.defName);
        return true;
    }

    public static bool ResetTab(GroupPlan plan) {
        bool changed = false;
        foreach (ThingDef def in plan.Items) {
            changed |= Settings.groupWith.Remove(def.defName);
            changed |= Settings.ungrouped.Remove(def.defName);
        }
        return changed;
    }

    public static void ResetAll() {
        Settings.ungrouped.Clear();
        Settings.groupWith.Clear();
        Settings.buttonOrders.Clear();
    }

    public static bool Tidy(GroupPlan plan) {
        if (!Settings.groupingEnabled) {
            return false;
        }
        bool changed = false;
        foreach (ThingDef def in plan.Items) {
            GroupingEngine.Group auto = plan.AutoGroupOf(def);
            if (Settings.ungrouped.Contains(def.defName) && auto == null) {
                changed |= Settings.ungrouped.Remove(def.defName);
            }
            if (auto != null && Settings.groupWith.TryGetValue(def.defName, out string anchorName)) {
                ThingDef anchor = plan.Items.Find(d => d.defName == anchorName);
                if (anchor != null && !plan.IsEdited(anchor) && plan.AutoGroupOf(anchor) == auto) {
                    changed |= Settings.groupWith.Remove(def.defName);
                }
            }
        }
        return changed;
    }

    private static void Detach(GroupPlan plan, ThingDef item) {
        GroupingEngine.Group current = plan.GroupOf(item);
        List<string> dependents = Settings.groupWith
            .Where(p => p.Value == item.defName && plan.Items.Exists(d => d.defName == p.Key))
            .Select(p => p.Key)
            .ToList();
        foreach (string dependent in dependents) {
            List<ThingDef> others = current?.Defs.Where(d => d != item && d.defName != dependent).ToList() ?? new List<ThingDef>();
            ThingDef replacement = others.FirstOrDefault(d => !plan.IsEdited(d)) ?? others.FirstOrDefault();
            if (replacement != null) {
                Settings.groupWith[dependent] = replacement.defName;
            } else {
                Settings.groupWith.Remove(dependent);
                Settings.ungrouped.Add(dependent);
            }
        }
    }
}
