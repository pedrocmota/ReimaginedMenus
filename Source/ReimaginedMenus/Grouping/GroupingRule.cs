using System;
using System.Collections.Generic;
using Verse;

namespace ReimaginedMenus;

public abstract class GroupingRule {
    public abstract string Id { get; }

    public virtual bool AppliesToWorkTables => false;

    public virtual void Prepare(IReadOnlyList<ThingDef> category, IReadOnlyList<ThingDef> pending) { }

    public abstract bool TryGetKey(ThingDef def, List<string> keyPath);

    protected static Dictionary<ThingDef, string> Cluster(IReadOnlyList<ThingDef> defs, Func<ThingDef, ThingDef, bool> similar) {
        int[] parent = new int[defs.Count];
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
        for (int i = 0; i < defs.Count; i++) {
            for (int j = i + 1; j < defs.Count; j++) {
                if (Find(i) != Find(j) && similar(defs[i], defs[j])) {
                    parent[Find(j)] = Find(i);
                }
            }
        }
        Dictionary<ThingDef, string> clusters = new Dictionary<ThingDef, string>();
        for (int i = 0; i < defs.Count; i++) {
            clusters[defs[i]] = defs[Find(i)].defName;
        }
        return clusters;
    }

    protected static float Jaccard<T>(ICollection<T> a, ICollection<T> b) {
        if (a.Count == 0 && b.Count == 0) {
            return 0f;
        }
        int intersection = 0;
        foreach (T item in a) {
            if (b.Contains(item)) {
                intersection++;
            }
        }
        return intersection / (float)(a.Count + b.Count - intersection);
    }
}
