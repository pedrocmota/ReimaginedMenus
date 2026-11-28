using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace ReimaginedMenus;

public class Designator_BuildGroup : Designator_Dropdown {
    private static readonly AccessTools.FieldRef<Designator_Dropdown, Designator> activeDesignatorRef =
        AccessTools.FieldRefAccess<Designator_Dropdown, Designator>("activeDesignator");

    private static readonly AccessTools.FieldRef<Designator_Dropdown, bool> activeDesignatorSetRef =
        AccessTools.FieldRefAccess<Designator_Dropdown, bool>("activeDesignatorSet");

    private static readonly AccessTools.FieldRef<Designator_Build, bool> writeStuffRef =
        AccessTools.FieldRefAccess<Designator_Build, bool>("writeStuff");

    public string RuleId { get; }

    private Designator ActiveDesignator => activeDesignatorRef(this);

    private bool ActiveDesignatorChosen => activeDesignatorSetRef(this);

    public Designator_BuildGroup(string ruleId, List<Designator_Build> members) {
        RuleId = ruleId;
        foreach (Designator_Build member in members) {
            Add(member);
        }
        Order = members.Min(m => m.Order);
        hotKey = members.Select(m => m.hotKey).FirstOrDefault(k => k != null);
    }

    public override bool Visible => Elements.Any(IsAvailable);

    public override string Label {
        get {
            Designator active = ActiveDesignator;
            if (active == null) {
                return string.Empty;
            }
            if (ActiveDesignatorChosen) {
                return active.Label;
            }
            string label = active is Designator_Build build ? build.PlacingDef.label : active.Label;
            return label + "...";
        }
    }

    public override GizmoResult GizmoOnGUI(Vector2 topLeft, float maxWidth, GizmoRenderParms parms) {
        EnsureActiveIsAvailable();
        return base.GizmoOnGUI(topLeft, maxWidth, parms);
    }

    public override void ProcessInput(Event ev) {
        if (!CheckCanInteract()) {
            return;
        }
        EnsureActiveIsAvailable();
        List<Designator_Build> available = Elements.OfType<Designator_Build>().Where(IsAvailable).ToList();
        if (available.Count == 0) {
            return;
        }
        if (available.Count == 1) {
            Choose(available[0], ev);
            return;
        }
        Find.WindowStack.Add(new FloatMenu(GroupMenuBuilder.Build(this, available, ev)));
        if (ActiveDesignator != null) {
            Find.DesignatorManager.Select(ActiveDesignator);
        }
    }

    internal void Choose(Designator_Build element, Event ev) {
        element.ProcessInput(ev);
        SetActiveDesignator(element);
    }

    internal void ChooseWithStuff(Designator_Build element, ThingDef stuff) {
        element.CurActivateSound?.PlayOneShotOnCamera();
        Find.DesignatorManager.Select(element);
        element.SetStuffDef(stuff);
        writeStuffRef(element) = true;
        SetActiveDesignator(element);
    }

    private static bool IsAvailable(Designator designator) {
        return designator.Visible && (Current.Game?.Rules?.DesignatorAllowed(designator) ?? true);
    }

    private void EnsureActiveIsAvailable() {
        Designator active = ActiveDesignator;
        if (active != null && IsAvailable(active)) {
            return;
        }
        Designator first = Elements.FirstOrDefault(IsAvailable);
        if (first != null) {
            SetActiveDesignator(first, explicitySet: false);
        }
    }
}
