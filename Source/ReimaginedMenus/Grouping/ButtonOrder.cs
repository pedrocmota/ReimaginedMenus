using System.Collections.Generic;
using Verse;

namespace ReimaginedMenus;

public sealed class ButtonOrder : IExposable {
    public string tab;
    public List<string> items = new List<string>();

    public ButtonOrder() { }

    public ButtonOrder(string tab, List<string> items) {
        this.tab = tab;
        this.items = items;
    }

    public void ExposeData() {
        Scribe_Values.Look(ref tab, "tab");
        Scribe_Collections.Look(ref items, "items", LookMode.Value);
        items ??= new List<string>();
    }
}
