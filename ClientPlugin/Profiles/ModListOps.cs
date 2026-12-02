using System;
using System.Collections.Generic;
using Sandbox.Engine.Networking;
using ModItem = VRage.Game.MyObjectBuilder_Checkpoint.ModItem;

namespace PolarsModProfiles.Profiles;

// Mod list operations. Lists are in load order: index 0 loads first, the last one wins.
internal static class ModListOps
{
    // Workshop mods are identified by ID and service, local mods (ID 0) by folder name.
    // A Workshop mod with no service counts as the default service, as vanilla treats it, so
    // entries saved without one (old profiles, folders, notes) match the same mod on screen.
    public static string KeyOf(ModItem mod) =>
        mod.PublishedFileId != 0
            ? mod.PublishedFileId + "@" + ServiceKey(mod.PublishedServiceName)
            : "local:" + (mod.Name ?? "").ToLowerInvariant();

    private static string defaultServiceKey;

    private static string ServiceKey(string serviceName)
    {
        if (!string.IsNullOrEmpty(serviceName))
            return serviceName.ToLowerInvariant();

        // Cached once known; the game's default service does not change while it runs.
        if (defaultServiceKey == null)
            defaultServiceKey = DefaultServiceName?.ToLowerInvariant();
        return defaultServiceKey ?? "";
    }

    // Current mods, then the profile's mods that are not already present, in profile order.
    public static List<ModItem> Union(List<ModItem> current, List<ModItem> profile)
    {
        var result = new List<ModItem>(current.Count + profile.Count);
        var keys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var mod in current)
            if (keys.Add(KeyOf(mod)))
                result.Add(mod);

        foreach (var mod in profile)
            if (keys.Add(KeyOf(mod)))
                result.Add(mod);

        return result;
    }

    // The profile's mods with duplicates dropped, in profile order.
    public static List<ModItem> Distinct(List<ModItem> profile) => Union(new List<ModItem>(), profile);

    // Current mods minus every mod that is in the profile.
    public static List<ModItem> Subtract(List<ModItem> current, List<ModItem> profile)
    {
        var remove = KeySet(profile);
        var result = new List<ModItem>(current.Count);
        foreach (var mod in current)
            if (!remove.Contains(KeyOf(mod)))
                result.Add(mod);
        return result;
    }

    public static HashSet<string> KeySet(List<ModItem> mods)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var mod in mods)
            keys.Add(KeyOf(mod));
        return keys;
    }

    public static string DisplayName(ModItem mod)
    {
        if (!string.IsNullOrEmpty(mod.FriendlyName))
            return mod.FriendlyName;
        if (mod.PublishedFileId != 0)
            return mod.PublishedFileId.ToString();
        return mod.Name ?? "?";
    }

    // The game's default Workshop service (Steam on Steam), or null if the game has none yet.
    public static string DefaultServiceName
    {
        get
        {
            try
            {
                return MyGameService.GetDefaultUGC()?.ServiceName;
            }
            catch (Exception)
            {
                return null; // Workshop services not set up yet; entries keep no service
            }
        }
    }

    // Fills in the default Workshop service for entries without one, as vanilla does for
    // the list it edits (MyGuiScreenMods constructor).
    public static void FillMissingServiceNames(List<ModItem> mods, string defaultServiceName)
    {
        if (string.IsNullOrEmpty(defaultServiceName))
            return;
        for (var i = 0; i < mods.Count; i++)
        {
            var mod = mods[i];
            if (mod.PublishedServiceName != null)
                continue;
            mod.PublishedServiceName = defaultServiceName;
            mods[i] = mod;
        }
    }
}
