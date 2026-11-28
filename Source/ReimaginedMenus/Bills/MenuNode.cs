using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace ReimaginedMenus;

internal sealed class MenuNode {
    private readonly List<MenuNode> children = new List<MenuNode>();
    private readonly List<(FloatMenuOption option, float key)> items = new List<(FloatMenuOption, float)>();
    private readonly Dictionary<object, MenuNode> childrenByKey = new Dictionary<object, MenuNode>();

    public string Label { get; private set; }
    public Texture2D Icon { get; }

    public bool Fixed { get; set; }
    public float FixedOrder { get; set; }

    public bool ChildrenFirst { get; set; } = true;

    public MenuNode(string label, Texture2D icon = null) {
        Label = label;
        Icon = icon;
    }

    public int Count => items.Count + children.Sum(c => c.Count);

    public bool IsEmpty => Count == 0;

    private float SortKey => Math.Min(items.Count > 0 ? items.Min(i => i.key) : float.MaxValue, children.Count > 0 ? children.Min(c => c.SortKey) : float.MaxValue);

    public void Add(FloatMenuOption option, float key) => items.Add((option, key));

    public void AddChild(MenuNode child) => children.Add(child);

    public MenuNode GetOrAddChild(object key, Func<MenuNode> create) {
        if (!childrenByKey.TryGetValue(key, out MenuNode child)) {
            child = create();
            childrenByKey[key] = child;
            children.Add(child);
        }
        return child;
    }

    public void Simplify(int minSize) {
        for (int i = children.Count - 1; i >= 0; i--) {
            MenuNode child = children[i];
            child.Simplify(minSize);
            if (child.Fixed) {
                continue;
            }
            while (child.items.Count == 0 && child.children.Count == 1 && !child.children[0].Fixed) {
                MenuNode only = child.children[0];
                only.Label = MergeLabels(child.Label, only.Label);
                child = only;
            }
            children[i] = child;
            if (child.Count < minSize) {
                children.RemoveAt(i);
                items.AddRange(child.items);
                children.AddRange(child.children);
            }
        }
    }

    public MenuNode SkipSingleChildLevels() {
        MenuNode node = this;
        while (node.items.Count == 0 && node.children.Count == 1 && !node.children[0].Fixed) {
            node = node.children[0];
        }
        return node;
    }

    public List<FloatMenuOption> Build() {
        List<(int tier, float key, MenuNode node, FloatMenuOption option)> entries = new List<(int, float, MenuNode, FloatMenuOption)>();
        foreach (MenuNode child in children) {
            if (child.IsEmpty) {
                continue;
            }
            int tier = child.Fixed ? 0 : ChildrenFirst ? 1 : 2;
            entries.Add((tier, child.Fixed ? child.FixedOrder : child.SortKey, child, null));
        }
        foreach ((FloatMenuOption option, float key) in items) {
            entries.Add((2, key, null, option));
        }
        entries = entries.OrderBy(e => e.tier).ThenBy(e => e.key).ToList();

        List<FloatMenuOption> result = new List<FloatMenuOption>(entries.Count + 1);
        foreach ((int _, float _, MenuNode node, FloatMenuOption option) in entries) {
            if (node == null) {
                result.Add(option);
                continue;
            }
            result.Add(SubMenus.Create(node.Label, node.Build(), node.Icon));
        }

        for (int i = 0; i < result.Count; i++) {
            result[i].orderInPriority = result.Count - i;
        }
        return result;
    }

    private static string MergeLabels(string parent, string child) {
        if (child.IndexOf(parent, StringComparison.OrdinalIgnoreCase) >= 0) {
            return child;
        }
        return parent + " (" + child.UncapitalizeFirst() + ")";
    }
}
