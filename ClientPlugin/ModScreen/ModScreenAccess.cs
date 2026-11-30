using System;
using System.Collections.Generic;
using HarmonyLib;
using PolarsModProfiles.Profiles;
using Sandbox.Engine.Networking;
using Sandbox.Game.Screens;
using Sandbox.Graphics.GUI;
using ModItem = VRage.Game.MyObjectBuilder_Checkpoint.ModItem;

namespace PolarsModProfiles.ModScreen;

// Reads and replaces the Active mods list of an open MyGuiScreenMods through the screen's
// own private members (verified against game 1.211.019). Members are resolved once.
internal static class ModScreenAccess
{
    private static readonly AccessTools.FieldRef<MyGuiScreenMods, List<ModItem>> ModListToEdit;
    private static readonly AccessTools.FieldRef<MyGuiScreenMods, bool> KeepActiveMods;
    private static readonly Action<MyGuiScreenMods, List<ModItem>> GetActiveModsMethod;
    private static readonly Action<MyGuiScreenMods> RefreshModListMethod;
    private static readonly Action<MyGuiScreenMods, MyGuiControlButton> OnRefreshClickMethod;

    // False if any member was not found (game update). Profile actions are then disabled.
    public static readonly bool Available;

    static ModScreenAccess()
    {
        try
        {
            ModListToEdit = AccessTools.FieldRefAccess<MyGuiScreenMods, List<ModItem>>("m_modListToEdit");
            KeepActiveMods = AccessTools.FieldRefAccess<MyGuiScreenMods, bool>("m_keepActiveMods");
            GetActiveModsMethod = AccessTools.MethodDelegate<Action<MyGuiScreenMods, List<ModItem>>>(
                AccessTools.Method(typeof(MyGuiScreenMods), "GetActiveMods", new[] { typeof(List<ModItem>) }));
            RefreshModListMethod = AccessTools.MethodDelegate<Action<MyGuiScreenMods>>(
                AccessTools.Method(typeof(MyGuiScreenMods), "RefreshModList", Type.EmptyTypes));
            OnRefreshClickMethod = AccessTools.MethodDelegate<Action<MyGuiScreenMods, MyGuiControlButton>>(
                AccessTools.Method(typeof(MyGuiScreenMods), "OnRefreshClick", new[] { typeof(MyGuiControlButton) }));
            Available = true;
        }
        catch (Exception e)
        {
            Log.Error("Mod screen members not found (game update?), profile actions are disabled", e);
            Available = false;
        }
    }

    // Rebuilds both lists from what they show now (vanilla RefreshModList keeps the Active
    // mods as shown once the screen has loaded). Used after a note changes.
    public static void Rebuild(MyGuiScreenMods screen) => RefreshModListMethod(screen);

    // The Active mods as currently shown, in load order (first loads first).
    public static List<ModItem> GetActiveMods(MyGuiScreenMods screen)
    {
        var mods = new List<ModItem>();
        GetActiveModsMethod(screen, mods);
        return mods;
    }

    // Replaces the Active mods shown on the screen. The world's own mod list is not changed:
    // vanilla copies the Active mods into it only when the player presses OK.
    public static void SetActiveMods(MyGuiScreenMods screen, List<ModItem> mods)
    {
        var list = new List<ModItem>(mods);
        ModListOps.FillMissingServiceNames(list, MyGameService.GetDefaultUGC().ServiceName);

        // Vanilla rebuilds both lists from m_modListToEdit when m_keepActiveMods is false.
        // Point it at the new list for that one rebuild, then restore the world's list.
        var worldList = ModListToEdit(screen);
        try
        {
            ModListToEdit(screen) = list;
            KeepActiveMods(screen) = false;
            RefreshModListMethod(screen);
        }
        finally
        {
            ModListToEdit(screen) = worldList;
        }

        // Vanilla Refresh: fetches Workshop details (titles) for mods that are not subscribed,
        // then rebuilds from the Active list just set.
        OnRefreshClickMethod(screen, null);
    }
}
