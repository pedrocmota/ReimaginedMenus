using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace ReimaginedMenus;

internal static class GroupMenuBuilder {
    public static List<FloatMenuOption> Build(Designator_BuildGroup group, List<Designator_Build> elements, Event ev) {
        List<FloatMenuOption> options = new List<FloatMenuOption>(elements.Count);
        for (int i = 0; i < elements.Count; i++) {
            Designator_Build element = elements[i];
            FloatMenuOption option = element.PlacingDef is ThingDef { MadeFromStuff: true } thingDef
                ? StuffableOption(group, element, thingDef)
                : new FloatMenuOption(element.LabelCap, () => group.Choose(element, ev), element.icon as Texture2D, element.IconDrawColor);
            option.orderInPriority = -i;
            options.Add(option);
        }
        return options;
    }

    private static FloatMenuOption StuffableOption(Designator_BuildGroup group, Designator_Build element, ThingDef thingDef) {
        string label = thingDef.LabelCap;
        Texture2D icon = element.icon as Texture2D;
        Color color = element.IconDrawColor;
        List<FloatMenuOption> stuffOptions = StuffOptions(group, element, thingDef);
        if (stuffOptions.Count == 0) {
            FloatMenuOption disabled = new FloatMenuOption(label, null, icon, color);
            disabled.tooltip = "NoStuffsToBuildWith".Translate();
            return disabled;
        }
        return SubMenus.Create(label, stuffOptions, icon, color);
    }

    private static List<FloatMenuOption> StuffOptions(Designator_BuildGroup group, Designator_Build element, ThingDef thingDef) {
        List<FloatMenuOption> options = new List<FloatMenuOption>();
        Map map = Find.CurrentMap;
        if (map == null) {
            return options;
        }
        IEnumerable<ThingDef> stuffs = map.resourceCounter.AllCountedAmounts.Keys
            .OrderByDescending(d => d.stuffProps?.commonality ?? float.PositiveInfinity)
            .ThenBy(d => d.BaseMarketValue);
        foreach (ThingDef stuff in stuffs) {
            if (!stuff.IsStuff || !stuff.stuffProps.CanMake(thingDef)) {
                continue;
            }
            if (!DebugSettings.godMode && map.listerThings.ThingsOfDef(stuff).Count == 0) {
                continue;
            }
            string label = element.sourcePrecept == null
                ? GenLabel.ThingLabel(thingDef, stuff)
                : (string)"ThingMadeOfStuffLabel".Translate(stuff.LabelAsStuff, element.sourcePrecept.Label);
            ThingDef chosen = stuff;
            FloatMenuOption option = new FloatMenuOption(label.CapitalizeFirst(), () => group.ChooseWithStuff(element, chosen), stuff);
            option.tutorTag = "SelectStuff-" + thingDef.defName + "-" + stuff.defName;
            option.orderInPriority = -options.Count;
            options.Add(option);
        }
        return options;
    }
}
