using System.Collections.Generic;
using System.Linq;
using Verse;

namespace ReimaginedMenus;

public sealed class ReimaginedMenusSettings : ModSettings {
    public bool groupingEnabled = true;
    public bool workbenchMenus = true;
    public bool operationsMenu = true;

    public List<CustomTab> customTabs = new List<CustomTab>();

    public List<string> tabOrder = new List<string>();

    public Dictionary<string, string> itemTabs = new Dictionary<string, string>();

    public HashSet<string> ungrouped = new HashSet<string>();

    public Dictionary<string, string> groupWith = new Dictionary<string, string>();

    public List<ButtonOrder> buttonOrders = new List<ButtonOrder>();

    private HashSet<string> favoriteRecipes = new HashSet<string>();

    public List<string> ButtonOrderOf(string tabKey) => buttonOrders.Find(o => o.tab == tabKey)?.items;

    public void SetButtonOrder(string tabKey, List<string> items) {
        ButtonOrder order = buttonOrders.Find(o => o.tab == tabKey);
        if (order == null) {
            buttonOrders.Add(new ButtonOrder(tabKey, items));
        } else {
            order.items = items;
        }
    }

    public bool ClearButtonOrder(string tabKey) => buttonOrders.RemoveAll(o => o.tab == tabKey) > 0;

    public bool IsFavorite(string recipeDefName) => favoriteRecipes.Contains(recipeDefName);

    public void ToggleFavorite(string recipeDefName) {
        if (!favoriteRecipes.Remove(recipeDefName)) {
            favoriteRecipes.Add(recipeDefName);
        }
    }

    public string TabOf(BuildableDef buildable) {
        return itemTabs.TryGetValue(buildable.defName, out string key) && TabRegistry.Exists(key) ? key : buildable.designationCategory.defName;
    }

    public void MoveItem(BuildableDef buildable, string tabKey) {
        if (tabKey == buildable.designationCategory.defName) {
            itemTabs.Remove(buildable.defName);
        } else {
            itemTabs[buildable.defName] = tabKey;
        }
    }

    public void DeleteCustomTab(CustomTab tab) {
        string key = TabRegistry.KeyOf(tab);
        customTabs.Remove(tab);
        tabOrder.Remove(key);
        ClearButtonOrder(key);
        foreach (string defName in itemTabs.Where(p => p.Value == key).Select(p => p.Key).ToList()) {
            itemTabs.Remove(defName);
        }
    }

    public override void ExposeData() {
        base.ExposeData();
        Scribe_Values.Look(ref groupingEnabled, "groupingEnabled", true);
        Scribe_Values.Look(ref workbenchMenus, "workbenchMenus", true);
        Scribe_Values.Look(ref operationsMenu, "operationsMenu", true);
        Scribe_Collections.Look(ref favoriteRecipes, "favoriteRecipes", LookMode.Value);
        Scribe_Collections.Look(ref customTabs, "customTabs", LookMode.Deep);
        Scribe_Collections.Look(ref tabOrder, "tabOrder", LookMode.Value);
        Scribe_Collections.Look(ref itemTabs, "itemTabs", LookMode.Value, LookMode.Value);
        Scribe_Collections.Look(ref ungrouped, "ungrouped", LookMode.Value);
        Scribe_Collections.Look(ref groupWith, "groupWith", LookMode.Value, LookMode.Value);
        Scribe_Collections.Look(ref buttonOrders, "buttonOrders", LookMode.Deep);
        favoriteRecipes ??= new HashSet<string>();
        customTabs ??= new List<CustomTab>();
        tabOrder ??= new List<string>();
        itemTabs ??= new Dictionary<string, string>();
        ungrouped ??= new HashSet<string>();
        groupWith ??= new Dictionary<string, string>();
        buttonOrders ??= new List<ButtonOrder>();
        buttonOrders.RemoveAll(o => o == null || o.tab.NullOrEmpty());
        customTabs.RemoveAll(t => t == null || t.id.NullOrEmpty());
    }
}
