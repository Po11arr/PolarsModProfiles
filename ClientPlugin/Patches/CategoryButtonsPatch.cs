using System;
using System.Collections.Generic;
using HarmonyLib;
using Sandbox.Game.Screens;
using Sandbox.Graphics.GUI;

namespace PolarsModProfiles.Patches;

// Optionally hides the row of category buttons above Available mods. Vanilla builds them in
// MyGuiScreenMods.RecreateControls into m_filterButtons (only when MyFakes.ENABLE_MOD_CATEGORIES,
// which is true). Hidden buttons are never clicked, so no category filter is applied.
[HarmonyPatch(typeof(MyGuiScreenMods), nameof(MyGuiScreenMods.RecreateControls))]
// ReSharper disable once UnusedType.Global
internal static class CategoryButtonsPatch
{
    private static bool disabled;

    // ReSharper disable once UnusedMember.Local
    private static void Postfix(List<MyGuiControlButton> ___m_filterButtons)
    {
        if (disabled || ___m_filterButtons == null)
            return;

        try
        {
            if (!Config.Current.HideCategoryButtons)
                return;

            foreach (var button in ___m_filterButtons)
            {
                button.Visible = false;
                button.Enabled = false;
            }
        }
        catch (Exception e)
        {
            disabled = true;
            Log.Error("Failed to hide the category buttons", e);
        }
    }
}
