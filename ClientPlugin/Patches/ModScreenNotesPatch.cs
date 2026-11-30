using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using PolarsModProfiles.Folders;
using PolarsModProfiles.Gui;
using PolarsModProfiles.ModScreen;
using PolarsModProfiles.Notes;
using PolarsModProfiles.Profiles;
using PolarsModProfiles.Steam;
using Sandbox.Game.Screens;
using Sandbox.Graphics.GUI;
using VRage.Input;
using VRage.Utils;
using VRageMath;
using ModItem = VRage.Game.MyObjectBuilder_Checkpoint.ModItem;

namespace PolarsModProfiles.Patches;

// Mod notes on the Workshop mod screen (MyGuiScreenMods):
// - Hovering a mod with a note shows the note in place of the vanilla tooltip (the tooltip of
//   the title cell, set by vanilla AddMod). Mods without a note keep the vanilla tooltip.
// - Right-clicking a mod opens a context menu: Add/Edit note, Delete note, Open in Workshop.
//   Same pattern as vanilla MyGuiScreenJoinGame: table ItemSelected with the right mouse
//   button, then MyGuiControlContextMenu.
internal static class ModScreenNotes
{
    private const int MaxNoteLength = 500;
    private const int TooltipLineLength = 60;

    private static bool disabled;

    public static void Disable(Exception e)
    {
        disabled = true;
        Log.Error("Mod notes failed and are disabled until the game restarts", e);
    }

    public static bool Disabled => disabled;

    // Replaces the title cell tooltip of every mod row that has a note: the rows the tables show,
    // and the rows of collapsed folders, which are not in the tables.
    public static void ApplyNotes(MyGuiScreenMods screen, params MyGuiControlTable[] tables)
    {
        var rows = new HashSet<MyGuiControlTable.Row>();
        foreach (var table in tables)
            if (table != null)
                for (var i = 0; i < table.RowsCount; i++)
                    rows.Add(table.GetRow(i));

        var folders = ScreenFolders.Of(screen);
        if (folders != null)
        {
            rows.UnionWith(folders.Available.AllRows());
            rows.UnionWith(folders.Active.AllRows());
        }

        foreach (var row in rows)
        {
            if (!(row?.UserData is ModItem mod) || row.CellCount < 2)
                continue;

            var note = NoteStorage.Get(mod);
            var toolTip = row.GetCell(1)?.ToolTip;
            if (note == null || toolTip == null)
                continue;

            toolTip.ToolTips.Clear();
            foreach (var line in WrapLines(note))
                toolTip.AddToolTip(line);
        }
    }

    private static IEnumerable<string> WrapLines(string text)
    {
        foreach (var paragraph in text.Replace("\r", "").Split('\n'))
        {
            var rest = paragraph.Trim();
            while (rest.Length > TooltipLineLength)
            {
                var cut = rest.LastIndexOf(' ', TooltipLineLength);
                if (cut <= 0)
                    cut = TooltipLineLength;
                yield return rest.Substring(0, cut).TrimEnd();
                rest = rest.Substring(cut).TrimStart();
            }

            yield return rest;
        }
    }

    // Adds the context menu to the screen and hooks right-clicks on both lists.
    public static void Attach(MyGuiScreenMods screen, MyGuiControlTable active, MyGuiControlTable available)
    {
        var menu = new MyGuiControlContextMenu
        {
            OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_BOTTOM,
        };
        menu.Deactivate();
        menu.ItemClicked += (_, args) =>
        {
            try
            {
                (args.UserData as Action)?.Invoke();
            }
            catch (Exception e)
            {
                Log.Error("Mod context menu action failed", e);
            }
        };
        screen.Controls.Add(menu);

        void OnItemSelected(MyGuiControlTable table, MyGuiControlTable.EventArgs args)
        {
            if (disabled)
                return;

            try
            {
                var userData = table.SelectedRow?.UserData;
                if (args.MouseButton == MyMouseButtonsEnum.Right && userData is ModItem mod)
                {
                    OpenMenu(screen, menu, mod, ModNameOf(table.SelectedRow), table == active);
                    return;
                }

                if (args.MouseButton == MyMouseButtonsEnum.Right && userData is FolderHeader header && !ModScreenFolders.Disabled)
                {
                    menu.CreateNewContextMenu();
                    if (FolderMenu.AddHeaderItems(menu, screen, header, table == active))
                    {
                        ShowMenu(menu);
                        return;
                    }
                }

                menu.Deactivate();
            }
            catch (Exception e)
            {
                Disable(e);
            }
        }

        active.ItemSelected += OnItemSelected;
        available.ItemSelected += OnItemSelected;
    }

    private static string ModNameOf(MyGuiControlTable.Row row) =>
        row.CellCount > 1 ? row.GetCell(1)?.Text?.ToString() : null;

    private static void OpenMenu(MyGuiScreenMods screen, MyGuiControlContextMenu menu, ModItem mod, string name, bool isActive)
    {
        var note = NoteStorage.Get(mod);

        menu.CreateNewContextMenu();
        menu.AddItem(new StringBuilder(note == null ? "Add note" : "Edit note"), "", "",
            (Action)(() => EditNote(screen, mod, name, note)));
        if (note != null)
            menu.AddItem(new StringBuilder("Delete note"), "", "",
                (Action)(() => SetNote(screen, mod, null)));
        if (mod.PublishedFileId != 0 && string.Equals(mod.PublishedServiceName, "Steam", StringComparison.OrdinalIgnoreCase))
            menu.AddItem(new StringBuilder("Open in Workshop"), "", "",
                (Action)(() => MyGuiSandbox.OpenUrlWithFallback(SteamCollections.LinkPrefix + mod.PublishedFileId, "Steam Workshop")));

        if (!ModScreenFolders.Disabled)
            FolderMenu.AddModItems(menu, screen, mod, isActive);

        ShowMenu(menu);
    }

    private static void ShowMenu(MyGuiControlContextMenu menu)
    {
        // Activate places the menu at the mouse relative to the menu's own position, which must
        // be the screen centre. The button column patch may have moved every control sideways.
        menu.Position = Vector2.Zero;
        menu.ItemList_UseSimpleItemListMouseOverCheck = true;
        menu.Activate();
    }

    private static void EditNote(MyGuiScreenMods screen, ModItem mod, string name, string note)
    {
        MyGuiSandbox.AddScreen(new TextInputDialog(
            string.IsNullOrEmpty(name) ? "Mod Note" : $"Note: {name}",
            note,
            onComplete: text => SetNote(screen, mod, text),
            maxLength: MaxNoteLength
        ));
    }

    private static void SetNote(MyGuiScreenMods screen, ModItem mod, string text)
    {
        try
        {
            NoteStorage.Set(mod, text);
            Log.Info(string.IsNullOrWhiteSpace(text)
                ? $"Deleted the note of {ModListOps.DisplayName(mod)}"
                : $"Saved a note for {ModListOps.DisplayName(mod)}");
        }
        catch (Exception e)
        {
            Log.Error("Failed to save the mod notes", e);
            MyGuiSandbox.AddScreen(MyGuiSandbox.CreateMessageBox(
                messageText: new StringBuilder("The note could not be saved. See the game log."),
                messageCaption: new StringBuilder("Note Not Saved")
            ));
            return;
        }

        // Rebuild the lists so the tooltip shows the new note, or the vanilla tooltip again.
        if (ModScreenAccess.Available)
            ModScreenAccess.Rebuild(screen);
    }
}

[HarmonyPatch(typeof(MyGuiScreenMods), nameof(MyGuiScreenMods.RecreateControls))]
// ReSharper disable once UnusedType.Global
internal static class ModScreenNotesRecreatePatch
{
    // ReSharper disable once UnusedMember.Local
    private static void Postfix(MyGuiScreenMods __instance, MyGuiControlTable ___m_modsTableEnabled, MyGuiControlTable ___m_modsTableDisabled)
    {
        if (ModScreenNotes.Disabled || ___m_modsTableEnabled == null || ___m_modsTableDisabled == null)
            return;

        try
        {
            ModScreenNotes.Attach(__instance, ___m_modsTableEnabled, ___m_modsTableDisabled);
        }
        catch (Exception e)
        {
            ModScreenNotes.Disable(e);
        }
    }
}

// Vanilla rebuilds both lists (and their tooltips) here: on load, search, category filter,
// Refresh, and after a profile is applied.
[HarmonyPatch(typeof(MyGuiScreenMods), "RefreshModList")]
// ReSharper disable once UnusedType.Global
internal static class ModScreenNotesRefreshPatch
{
    // ReSharper disable once UnusedMember.Local
    private static void Postfix(MyGuiScreenMods __instance, MyGuiControlTable ___m_modsTableEnabled, MyGuiControlTable ___m_modsTableDisabled)
    {
        if (ModScreenNotes.Disabled)
            return;

        try
        {
            ModScreenNotes.ApplyNotes(__instance, ___m_modsTableEnabled, ___m_modsTableDisabled);
        }
        catch (Exception e)
        {
            ModScreenNotes.Disable(e);
        }
    }
}

// When a mod is moved to Active mods, vanilla looks up its dependencies in the background and
// then replaces that row's tooltip with them. Put the note back afterwards.
[HarmonyPatch(typeof(MyGuiScreenMods), "OnGetModDependencyHiearchyCompleted")]
// ReSharper disable once UnusedType.Global
internal static class ModScreenNotesDependencyPatch
{
    // ReSharper disable once UnusedMember.Local
    private static void Postfix(MyGuiScreenMods __instance, MyGuiControlTable ___m_modsTableEnabled)
    {
        if (ModScreenNotes.Disabled)
            return;

        try
        {
            ModScreenNotes.ApplyNotes(__instance, ___m_modsTableEnabled);
        }
        catch (Exception e)
        {
            ModScreenNotes.Disable(e);
        }
    }
}
