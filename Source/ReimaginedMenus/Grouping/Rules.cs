using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using RimWorld;
using Verse;

namespace ReimaginedMenus;

public sealed class BedRule : GroupingRule {
    private const float BabyBodySizeLimit = 0.5f;

    public override string Id => "Beds";

    public override bool TryGetKey(ThingDef def, List<string> keyPath) {
        if (!def.IsBed) {
            return false;
        }
        bool humanlike = def.building?.bed_humanlike ?? true;
        keyPath.Add("bed");
        keyPath.Add(humanlike ? "humanlike" : "animal");
        keyPath.Add(!humanlike ? "any" : def.building != null && def.building.bed_maxBodySize < BabyBodySizeLimit ? "baby" : "adult");
        keyPath.Add(DefCorpus.IsSpot(def) ? "spot" : "built");
        return true;
    }
}

public sealed class WorkTableRule : GroupingRule {
    private const float MinRecipeOverlap = 0.5f;
    private Dictionary<ThingDef, string> clusters;

    public override string Id => "Workbenches";

    public override bool AppliesToWorkTables => true;

    public override void Prepare(IReadOnlyList<ThingDef> category, IReadOnlyList<ThingDef> pending) {
        List<ThingDef> workTables = pending.Where(d => d.IsWorkTable && DefCorpus.RecipesOf(d).Count > 0).ToList();
        clusters = Cluster(workTables, (a, b) => Jaccard(DefCorpus.RecipesOf(a), DefCorpus.RecipesOf(b)) >= MinRecipeOverlap);
    }

    public override bool TryGetKey(ThingDef def, List<string> keyPath) {
        if (!clusters.TryGetValue(def, out string cluster)) {
            return false;
        }
        keyPath.Add("work:" + cluster);
        return true;
    }
}

public sealed class PowerPlantRule : GroupingRule {
    public override string Id => "Generators";

    public override bool TryGetKey(ThingDef def, List<string> keyPath) {
        if (!DefCorpus.HasCompOfType(def, typeof(CompPowerPlant))) {
            return false;
        }
        keyPath.Add("powerplant");
        return true;
    }
}

public sealed class ConduitRule : GroupingRule {
    public override string Id => "Conduits";

    public override bool TryGetKey(ThingDef def, List<string> keyPath) {
        if (def.building == null || !def.building.isPowerConduit) {
            return false;
        }
        keyPath.Add("conduit");
        return true;
    }
}

public sealed class ClimateRule : GroupingRule {
    public override string Id => "Climate";

    public override bool TryGetKey(ThingDef def, List<string> keyPath) {
        bool tempControlClass = def.thingClass != null && typeof(Building_TempControl).IsAssignableFrom(def.thingClass);
        if (!tempControlClass && !DefCorpus.HasCompOfType(def, typeof(CompTempControl))) {
            return false;
        }
        keyPath.Add("climate");
        return true;
    }
}

public sealed class TrapRule : GroupingRule {
    public override string Id => "Traps";

    public override bool TryGetKey(ThingDef def, List<string> keyPath) {
        if (def.building == null || !def.building.isTrap) {
            return false;
        }
        keyPath.Add("trap");
        keyPath.Add(def.thingClass?.FullName ?? "?");
        return true;
    }
}

public sealed class ClassFamilyRule : GroupingRule {
    private static readonly HashSet<Type> genericClasses = new HashSet<Type> {
        typeof(Thing), typeof(ThingWithComps), typeof(Building), typeof(Building_WorkTable), typeof(Building_WorkTable_HeatPush),
    };

    private readonly HashSet<Type> presentClasses = new HashSet<Type>();

    public override string Id => "SameClass";

    public override bool AppliesToWorkTables => true;

    public override void Prepare(IReadOnlyList<ThingDef> category, IReadOnlyList<ThingDef> pending) {
        presentClasses.Clear();
        foreach (ThingDef def in category) {
            if (def.thingClass != null && !genericClasses.Contains(def.thingClass)) {
                presentClasses.Add(def.thingClass);
            }
        }
    }

    public override bool TryGetKey(ThingDef def, List<string> keyPath) {
        Type root = null;
        for (Type type = def.thingClass; type != null && !genericClasses.Contains(type); type = type.BaseType) {
            if (presentClasses.Contains(type)) {
                root = type;
            }
        }
        if (root == null) {
            return false;
        }
        keyPath.Add("class:" + root.FullName);
        return true;
    }
}

public sealed class SeatRule : GroupingRule {
    public override string Id => "Seats";

    public override bool TryGetKey(ThingDef def, List<string> keyPath) {
        if (def.building == null || !def.building.isSittable) {
            return false;
        }
        keyPath.Add("seat");
        return true;
    }
}

public sealed class EatingTableRule : GroupingRule {
    public override string Id => "Tables";

    public override bool TryGetKey(ThingDef def, List<string> keyPath) {
        if (def.surfaceType != SurfaceType.Eat) {
            return false;
        }
        keyPath.Add("table");
        return true;
    }
}

public sealed class FacilityRule : GroupingRule {
    private const float MinLinkOverlap = 0.5f;
    private Dictionary<ThingDef, string> clusters;

    public override string Id => "Facilities";

    public override void Prepare(IReadOnlyList<ThingDef> category, IReadOnlyList<ThingDef> pending) {
        List<ThingDef> facilities = pending
            .Where(d => DefCorpus.HasCompOfType(d, typeof(CompFacility))
                && !DefCorpus.HasCompOfType(d, typeof(CompAffectedByFacilities))
                && DefCorpus.FacilityLinks(d).Count > 0)
            .ToList();
        clusters = Cluster(facilities, (a, b) => Jaccard(DefCorpus.FacilityLinks(a), DefCorpus.FacilityLinks(b)) >= MinLinkOverlap);
    }

    public override bool TryGetKey(ThingDef def, List<string> keyPath) {
        if (!clusters.TryGetValue(def, out string cluster)) {
            return false;
        }
        keyPath.Add("facility:" + cluster);
        return true;
    }
}

public sealed class LightRule : GroupingRule {
    public override string Id => "Lights";

    public override bool TryGetKey(ThingDef def, List<string> keyPath) {
        if (!DefCorpus.Glows(def)) {
            return false;
        }
        foreach (Type comp in DefCorpus.CompKeys(def)) {
            if (!DefCorpus.IsGenericComp(comp) && !DefCorpus.IsLightAssociatedComp(comp)) {
                return false;
            }
        }
        keyPath.Add("light");
        keyPath.Add(DefCorpus.HasCompOfType(def, typeof(CompRefuelable)) ? "fueled"
            : DefCorpus.HasCompOfType(def, typeof(CompPowerTrader)) ? "powered"
            : "other");
        return true;
    }
}

public sealed class RecreationRule : GroupingRule {
    public override string Id => "Recreation";

    public override bool TryGetKey(ThingDef def, List<string> keyPath) {
        if (def.building?.joyKind == null) {
            return false;
        }
        keyPath.Add("joy:" + def.building.joyKind.defName);
        return true;
    }
}

public sealed class SharedCompsRule : GroupingRule {
    private const float MinCompOverlap = 0.5f;
    private Dictionary<ThingDef, string> clusters;

    public override string Id => "SharedComps";

    public override void Prepare(IReadOnlyList<ThingDef> category, IReadOnlyList<ThingDef> pending) {
        Dictionary<ThingDef, HashSet<Type>> distinctive = new Dictionary<ThingDef, HashSet<Type>>();
        foreach (ThingDef def in pending) {
            HashSet<Type> comps = new HashSet<Type>(DefCorpus.CompKeys(def).Where(c => !DefCorpus.IsGenericComp(c)));
            if (comps.Count > 0) {
                distinctive[def] = comps;
            }
        }
        clusters = Cluster(distinctive.Keys.ToList(), (a, b) => Jaccard(distinctive[a], distinctive[b]) >= MinCompOverlap);
    }

    public override bool TryGetKey(ThingDef def, List<string> keyPath) {
        if (!clusters.TryGetValue(def, out string cluster)) {
            return false;
        }
        keyPath.Add("comps:" + cluster);
        return true;
    }
}

public sealed class SpotRule : GroupingRule {
    public override string Id => "Spots";

    public override bool TryGetKey(ThingDef def, List<string> keyPath) {
        if (!DefCorpus.IsSpot(def)) {
            return false;
        }
        keyPath.Add("spot");
        return true;
    }
}

public sealed class NameStemRule : GroupingRule {
    private static readonly Regex tokenizer = new Regex("[A-Z]?[a-z]+|[0-9]+(?:x[0-9]+)?|[A-Z]+(?![a-z])", RegexOptions.Compiled);

    private static readonly HashSet<string> sizeWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
        "small", "medium", "large", "big", "huge", "grand", "great", "tiny", "mini", "giant", "double", "single", "long", "short", "wide",
    };

    public override string Id => "NameStem";

    public override bool AppliesToWorkTables => true;

    public override bool TryGetKey(ThingDef def, List<string> keyPath) {
        string stem = string.Concat(tokenizer.Matches(def.defName).Cast<Match>().Select(m => m.Value).Where(t => !sizeWords.Contains(t)));
        if (stem.Length < 3) {
            return false;
        }
        keyPath.Add("stem:" + def.thingClass?.FullName + ":" + stem.ToLowerInvariant());
        return true;
    }
}
