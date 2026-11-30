using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using HarmonyLib;
using PolarsModProfiles.Folders;
using PolarsModProfiles.Gui;
using PolarsModProfiles.ModScreen;
using Sandbox.Game.Screens;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using VRage.Game;
using VRage.Utils;
using VRageMath;

namespace PolarsModProfiles.Patches;

// Adds this plugin's buttons to the Workshop mod screen (MyGuiScreenMods), which New Game,
// Edit World and the scenario customise screen all open.
//
// Wide displays: a column of text buttons to the right of Active mods, like the side panel
// of Pulsar's own screen. Vanilla builds the screen at its normal size; the screen is then
// made wider and every vanilla control is moved left by the same distance. Nothing is resized
// or placed individually, so this does not depend on vanilla's own positions. The caption is
// in Elements, not Controls, so it stays centred.
//
// Narrow displays (no room for the wider screen): a strip of vanilla square icon buttons in
// the existing right margin, with no vanilla control moved.
[HarmonyPatch(typeof(MyGuiScreenMods), nameof(MyGuiScreenMods.RecreateControls))]
// ReSharper disable once UnusedType.Global
internal static class ModScreenButtonsPatch
{
    private const string IconFolder = "Textures\\GUI\\Icons\\buttons\\";
    private const float Spacing = PulsarStyleScreen.GuiSpacing;
    private const float ScreenEdgeMargin = 0.005f;

    private sealed class VanillaSize
    {
        public Vector2 Value;
    }

    // The size vanilla gave each open mod screen, so a later RecreateControls (resolution
    // change) lays vanilla out at its own size again before the column is re-added.
    private static readonly ConditionalWeakTable<MyGuiScreenMods, VanillaSize> VanillaSizes =
        new ConditionalWeakTable<MyGuiScreenMods, VanillaSize>();

    private static bool disabled;

    private sealed class ButtonSpec
    {
        public string Text;
        public string Icon;
        public bool IconHasFocusVariant;
        public string ToolTip;
        public Action<MyGuiScreenMods> OnClick;
        public Func<string> CurrentText; // for a button whose label shows a state
    }

    // Icons are vanilla textures in Content\Textures\GUI\Icons\buttons (checked on disk).
    private static readonly ButtonSpec[] Buttons =
    {
        new ButtonSpec
        {
            Text = "Profiles",
            Icon = "Modpack",
            IconHasFocusVariant = true,
            ToolTip = "Save the Active mods as a profile, load a saved profile, or import and export mod lists",
            OnClick = screen => MyGuiSandbox.AddScreen(new ProfilesDialog(screen)),
        },
        new ButtonSpec
        {
            Text = "Check Mods",
            Icon = "Other",
            IconHasFocusVariant = true,
            ToolTip = "Check the Active mods for missing dependencies, mods not downloaded or unavailable, and conflicts. Only flags; nothing is changed without a button press",
            OnClick = screen => MyGuiSandbox.AddScreen(new IssuesDialog(screen)),
        },
        new ButtonSpec
        {
            Text = "New Folder",
            Icon = "ModFolderIcon",
            ToolTip = "Make a new folder in the list that has the selection (Available mods and Active mods have their own folders). Right-click a mod to put it in a folder",
            OnClick = FolderMenu.NewFolder,
        },
        new ButtonSpec
        {
            Text = "Folder View",
            Icon = "ArrowDouble",
            IconHasFocusVariant = true,
            ToolTip = "Switch Active mods between Folder View and Load Order. In Folder View the order buttons move a mod within its folder, or a selected folder past the next one. OK always saves the real load order",
            OnClick = screen => FolderMenu.Change(screen, () => FolderStorage.ActiveGrouped = !FolderStorage.ActiveGrouped),
            CurrentText = () => FolderStorage.ActiveGrouped ? "Folder View" : "Load Order",
        },
    };

    // ReSharper disable once UnusedMember.Local
    private static void Prefix(MyGuiScreenMods __instance)
    {
        if (disabled)
            return;

        try
        {
            if (VanillaSizes.TryGetValue(__instance, out var size))
                __instance.Size = size.Value;
        }
        catch (Exception e)
        {
            Disable(e);
        }
    }

    // ReSharper disable once UnusedMember.Local
    private static void Postfix(MyGuiScreenMods __instance, MyGuiControlTable ___m_modsTableEnabled)
    {
        if (disabled)
            return;

        try
        {
            if (__instance?.Size == null || ___m_modsTableEnabled == null)
                return;

            if (!TryAddColumn(__instance, ___m_modsTableEnabled))
                AddIconStrip(__instance, ___m_modsTableEnabled);
        }
        catch (Exception e)
        {
            Disable(e);
        }
    }

    private static void Disable(Exception e)
    {
        disabled = true;
        Log.Error("Failed to add buttons to the mod screen, the buttons are disabled", e);
    }

    private static bool TryAddColumn(MyGuiScreenMods screen, MyGuiControlTable activeTable)
    {
        var buttons = new List<MyGuiControlButton>(Buttons.Length);
        foreach (var spec in Buttons)
            buttons.Add(MakeTextButton(screen, spec));

        var buttonSize = buttons[0].Size;
        var vanillaSize = screen.Size.Value;

        // The active table's origin is its top left corner (set by vanilla).
        var tableRight = activeTable.Position.X + activeTable.Size.X;
        var vanillaMargin = 0.5f * vanillaSize.X - tableRight;
        var extra = Math.Max(0f, Spacing + buttonSize.X + 2 * Spacing - vanillaMargin);
        var newSize = new Vector2(vanillaSize.X + extra, vanillaSize.Y);

        // Is there room on the display for the wider screen?
        var center = screen.GetPosition().X;
        var room = Math.Min(center - MyGuiManager.GetMinMouseCoord().X, MyGuiManager.GetMaxMouseCoord().X - center);
        if (0.5f * newSize.X > room - ScreenEdgeMargin)
            return false;

        VanillaSizes.Remove(screen);
        VanillaSizes.Add(screen, new VanillaSize { Value = vanillaSize });

        // Move every vanilla control left by the same distance, then widen the frame.
        var shift = new Vector2(-0.5f * extra, 0f);
        foreach (var control in screen.Controls)
            control.Position += shift;

        screen.Size = newSize;
        screen.CloseButtonEnabled = screen.CloseButtonEnabled; // recalculates the close button position

        // Buttons stacked from the top of the Active mods list, Pulsar's spacing between them.
        var x = tableRight + shift.X + Spacing + 0.5f * buttonSize.X;
        var y = activeTable.Position.Y + 0.5f * buttonSize.Y;
        foreach (var button in buttons)
        {
            button.Position = new Vector2(x, y);
            screen.Controls.Add(button);
            y += buttonSize.Y + Spacing;
        }

        return true;
    }

    private static void AddIconStrip(MyGuiScreenMods screen, MyGuiControlTable activeTable)
    {
        var tableRight = activeTable.Position.X + activeTable.Size.X;
        var frameRight = 0.5f * screen.Size.Value.X;
        var x = tableRight + 0.5f * (frameRight - tableRight);
        var y = activeTable.Position.Y;

        foreach (var spec in Buttons)
        {
            var button = MakeIconButton(screen, spec);
            y += 0.5f * button.Size.Y;
            button.Position = new Vector2(x, y);
            screen.Controls.Add(button);
            y += 0.5f * button.Size.Y + Spacing;
        }
    }

    private static MyGuiControlButton MakeTextButton(MyGuiScreenMods screen, ButtonSpec spec)
    {
        var button = new MyGuiControlButton(
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER,
            toolTip: spec.ToolTip,
            text: new StringBuilder(spec.CurrentText?.Invoke() ?? spec.Text),
            onButtonClick: clicked =>
            {
                Click(screen, spec);
                if (spec.CurrentText != null)
                    clicked.Text = spec.CurrentText();
            }
        );
        button.Name = "PolarsModProfiles" + spec.Text.Replace(" ", "") + "Button";
        return button;
    }

    // A button's action. An error is logged and shown, never passed to the game.
    private static void Click(MyGuiScreenMods screen, ButtonSpec spec)
    {
        try
        {
            spec.OnClick(screen);
        }
        catch (Exception e)
        {
            Log.Error($"The {spec.Text} button failed", e);
            MyGuiSandbox.AddScreen(MyGuiSandbox.CreateMessageBox(
                messageText: new StringBuilder($"{spec.Text} failed. See the game log."),
                messageCaption: new StringBuilder("Polar's Mod Profiles")
            ));
        }
    }

    // Same construction as vanilla's MyGuiScreenMods.MakeButtonTiny, with a vanilla icon.
    private static MyGuiControlButton MakeIconButton(MyGuiScreenMods screen, ButtonSpec spec)
    {
        var button = new MyGuiControlButton(
            visualStyle: MyGuiControlButtonStyleEnum.Square,
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER,
            toolTip: spec.Text + ": " + spec.ToolTip,
            onButtonClick: _ => Click(screen, spec)
        );
        button.Icon = new MyGuiHighlightTexture
        {
            Normal = IconFolder + spec.Icon + ".dds",
            Highlight = IconFolder + spec.Icon + ".dds",
            Focus = IconFolder + spec.Icon + (spec.IconHasFocusVariant ? "_focus.dds" : ".dds"),
            SizePx = new Vector2(64f, 64f),
        };
        button.IconOriginAlign = MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER;
        button.Name = "PolarsModProfiles" + spec.Text.Replace(" ", "") + "Button";
        return button;
    }
}
