using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace ReimaginedMenus;

public sealed class GroupPlan {
    public sealed class Button {
        public GroupingEngine.Group Group;
        public List<ThingDef> Members;

        public bool IsGroup => Group != null;

        public ThingDef First => Members[0];
    }

    public readonly List<ThingDef> Items;
    public readonly List<Button> Buttons = new List<Button>();
    public readonly List<GroupingEngine.Group> Groups = new List<GroupingEngine.Group>();
    public readonly List<ThingDef> Loose = new List<ThingDef>();
    public readonly bool HasCustomOrder;

    private readonly Dictionary<ThingDef, GroupingEngine.Group> groupOf = new Dictionary<ThingDef, GroupingEngine.Group>();
    private readonly Dictionary<ThingDef, GroupingEngine.Group> autoGroupOf = new Dictionary<ThingDef, GroupingEngine.Group>();
    private readonly Dictionary<ThingDef, int> buttonOf = new Dictionary<ThingDef, int>();
    private readonly HashSet<ThingDef> edited = new HashSet<ThingDef>();

    public GroupPlan(List<ThingDef> items, List<GroupingEngine.Group> auto, ReimaginedMenusSettings settings, string tabKey) {
        Items = items;
        Dictionary<string, int> indexByName = new Dictionary<string, int>();
        for (int i = 0; i < items.Count; i++) {
            indexByName[items[i].defName] = i;
        }

        List<string> saved = tabKey != null ? settings.ButtonOrderOf(tabKey) : null;
        HasCustomOrder = saved != null;
        Dictionary<ThingDef, int> rank = Sequence(items, saved, indexByName);

        List<int> anchors = new List<int>();
        for (int i = 0; i < items.Count; i++) {
            string name = items[i].defName;
            int anchor = settings.groupWith.TryGetValue(name, out string anchorName) && indexByName.TryGetValue(anchorName, out int found) && found != i ? found : -1;
            anchors.Add(anchor);
            if (anchor >= 0 || settings.ungrouped.Contains(name)) {
                edited.Add(items[i]);
            }
        }

        int[] parent = new int[items.Count];
        for (int i = 0; i < parent.Length; i++) {
            parent[i] = i;
        }
        int Find(int i) {
            while (parent[i] != i) {
                parent[i] = parent[parent[i]];
                i = parent[i];
            }
            return i;
        }
        void Union(int a, int b) {
            int ra = Find(a);
            int rb = Find(b);
            if (ra != rb) {
                parent[Math.Max(ra, rb)] = Math.Min(ra, rb);
            }
        }

        foreach (GroupingEngine.Group group in auto) {
            int first = -1;
            foreach (ThingDef def in group.Defs) {
                if (!indexByName.TryGetValue(def.defName, out int index)) {
                    continue;
                }
                autoGroupOf[def] = group;
                if (edited.Contains(def)) {
                    continue;
                }
                if (first < 0) {
                    first = index;
                } else {
                    Union(first, index);
                }
            }
        }
        for (int i = 0; i < items.Count; i++) {
            if (anchors[i] >= 0) {
                Union(i, anchors[i]);
            }
        }

        Dictionary<int, List<ThingDef>> clusters = new Dictionary<int, List<ThingDef>>();
        for (int i = 0; i < items.Count; i++) {
            int root = Find(i);
            if (!clusters.TryGetValue(root, out List<ThingDef> members)) {
                members = new List<ThingDef>();
                clusters[root] = members;
            }
            members.Add(items[i]);
        }

        foreach (List<ThingDef> cluster in clusters.Values) {
            List<ThingDef> members = cluster.OrderBy(d => rank[d]).ToList();
            if (members.Count < GroupingEngine.MinGroupSize) {
                Buttons.Add(new Button { Members = members });
                continue;
            }
            string ruleId = members.Where(d => !edited.Contains(d) && autoGroupOf.ContainsKey(d)).Select(d => autoGroupOf[d].RuleId).FirstOrDefault()
                ?? GroupingEngine.ManualRuleId;
            GroupingEngine.Group group = new GroupingEngine.Group(ruleId, members);
            Buttons.Add(new Button { Group = group, Members = members });
            foreach (ThingDef def in members) {
                groupOf[def] = group;
            }
        }
        Buttons.Sort((a, b) => rank[a.First].CompareTo(rank[b.First]));
        for (int i = 0; i < Buttons.Count; i++) {
            Button button = Buttons[i];
            if (button.IsGroup) {
                Groups.Add(button.Group);
            } else {
                Loose.Add(button.First);
            }
            foreach (ThingDef def in button.Members) {
                buttonOf[def] = i;
            }
        }
    }

    private static Dictionary<ThingDef, int> Sequence(List<ThingDef> items, List<string> saved, Dictionary<string, int> indexByName) {
        List<ThingDef> natural = items.OrderBy(d => d.uiOrder).ThenBy(d => d.index).ToList();
        List<ThingDef> sequence = natural;
        if (saved != null) {
            HashSet<ThingDef> placed = new HashSet<ThingDef>();
            sequence = new List<ThingDef>();
            foreach (string name in saved) {
                if (indexByName.TryGetValue(name, out int index) && placed.Add(items[index])) {
                    sequence.Add(items[index]);
                }
            }
            ThingDef previous = null;
            foreach (ThingDef def in natural) {
                if (placed.Add(def)) {
                    sequence.Insert(previous == null ? 0 : sequence.IndexOf(previous) + 1, def);
                }
                previous = def;
            }
        }
        Dictionary<ThingDef, int> rank = new Dictionary<ThingDef, int>();
        for (int i = 0; i < sequence.Count; i++) {
            rank[sequence[i]] = i;
        }
        return rank;
    }

    public GroupingEngine.Group GroupOf(ThingDef def) => groupOf.TryGetValue(def, out GroupingEngine.Group group) ? group : null;

    public GroupingEngine.Group AutoGroupOf(ThingDef def) => autoGroupOf.TryGetValue(def, out GroupingEngine.Group group) ? group : null;

    public int ButtonIndexOf(ThingDef def) => buttonOf.TryGetValue(def, out int index) ? index : -1;

    public int ButtonIndexOf(GroupingEngine.Group group) => Buttons.FindIndex(b => b.Group == group);

    public bool IsEdited(ThingDef def) => edited.Contains(def);

    public bool AnyEdited => edited.Count > 0;
}
