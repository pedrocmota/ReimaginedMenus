using Verse;

namespace ReimaginedMenus;

public sealed class CustomTab : IExposable {
    public string id;
    public string label;

    public CustomTab() { }

    public CustomTab(string id, string label) {
        this.id = id;
        this.label = label;
    }

    public string DisplayLabel => label.NullOrEmpty() ? "RM_CustomTabs_Unnamed".Translate().ToString() : label;

    public void ExposeData() {
        Scribe_Values.Look(ref id, "id");
        Scribe_Values.Look(ref label, "label");
    }
}
