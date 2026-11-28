using HarmonyLib;
using UnityEngine;
using Verse;

namespace ReimaginedMenus;

public sealed class ReimaginedMenusMod : Mod {
    public const string PackageId = "Pedrocmota.ReimaginedMenus";

    private static ReimaginedMenusSettings settings;

    public static ReimaginedMenusSettings Settings => settings ??= new ReimaginedMenusSettings();

    public ReimaginedMenusMod(ModContentPack content) : base(content) {
        settings = GetSettings<ReimaginedMenusSettings>();
        new Harmony(PackageId).PatchAll(typeof(ReimaginedMenusMod).Assembly);
    }

    public override string SettingsCategory() => Content.Name;

    public override void DoSettingsWindowContents(Rect inRect) => SettingsWindow.Draw(inRect, Settings);

    public override void WriteSettings() {
        base.WriteSettings();
        ArchitectMenu.Rebuild();
    }
}
