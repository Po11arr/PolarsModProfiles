using System;
using System.Reflection;
using HarmonyLib;
using VRage.Plugins;

// Define assembly version when compiled by Pulsar
#if !LOCAL_BUILD
[assembly: AssemblyVersion("0.16.1.0")]
[assembly: AssemblyFileVersion("0.16.1.0")]

#endif
namespace PolarsModProfiles;

// ReSharper disable once UnusedType.Global
public class Plugin : IPlugin
{
    public const string Name = "PolarsModProfiles";
    public static Plugin Instance { get; private set; }

    private Harmony harmony;
    private PolarsModProfiles.Settings.SettingsGenerator settingsGenerator;

    // Pulsar's config button for this plugin.
    // ReSharper disable once UnusedMember.Global
    public void OpenConfigDialog()
    {
        try
        {
            settingsGenerator ??= new PolarsModProfiles.Settings.SettingsGenerator();
            settingsGenerator.SetLayout<PolarsModProfiles.Settings.Layouts.Simple>();
            Sandbox.Graphics.GUI.MyGuiSandbox.AddScreen(settingsGenerator.Dialog);
        }
        catch (Exception e)
        {
            Log.Error("Failed to open the settings dialog", e);
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.NoInlining
    )]
    public void Init(object gameInstance)
    {
        Instance = this;

        try
        {
            harmony = new Harmony(Name);
            harmony.PatchAll(Assembly.GetExecutingAssembly());
            Log.Info("Loaded");
        }
        catch (Exception e)
        {
            Log.Error("Failed to apply patches, the plugin is disabled", e);
            harmony?.UnpatchAll(Name);
        }
    }

    public void Dispose()
    {
        // Removes only this plugin's own patches, never other plugins' patches.
        try
        {
            harmony?.UnpatchAll(Name);
        }
        catch (Exception e)
        {
            Log.Error("Failed to remove patches", e);
        }

        harmony = null;
        Instance = null;
    }

    public void Update()
    {
    }
}
