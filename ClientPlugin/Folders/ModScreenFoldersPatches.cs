using System;
using System.Collections.Generic;
using HarmonyLib;
using Sandbox.Game.Screens;
using Sandbox.Graphics.GUI;
using ModItem = VRage.Game.MyObjectBuilder_Checkpoint.ModItem;

namespace PolarsModProfiles.Folders;

// Folder header rows in the mod lists, and the vanilla code paths that would treat them as
// mods or would change the load order (all verified in MyGuiScreenMods, game 1.211.019):
// - OnTableItemSelected stores the selected row in m_selectedRow; Update casts its UserData to
//   ModItem every frame. Selecting a header clears m_selectedRow.
// - OnTableItemConfirmedOrDoubleClick (double-click, Enter, Ctrl+click) casts the row. On a
//   header it toggles the folder instead.
// - MoveSelectedItem moves the selected row to the other list. Never for a header; afterwards
//   both folder views are brought up to date.
// - OnMoveRightAllClick (>>) and OnMoveLeftAllClick (<<) move every row. With folders: every
//   mod, or only the selected folder's mods (the folder moves to the other list), never header rows.
// - GetActiveMods reads the Active list bottom-up as the load order (used by OK and by
//   RefreshModList). With Active mods in folders it is answered from the true load order.
// - OnMoveUpClick, OnMoveDownClick, OnMoveTopClick and OnMoveBottomClick call the table's own
//   row moves. On a list shown in folders the folder view moves mods and folders instead, and
//   Update's enabling of those buttons follows the folder view.
internal static class ModScreenFolders
{
    private static readonly AccessTools.FieldRef<MyGuiScreenMods, MyGuiControlTable.Row> SelectedRow =
        AccessTools.FieldRefAccess<MyGuiScreenMods, MyGuiControlTable.Row>("m_selectedRow");

    private static bool disabled;

    public static bool Disabled => disabled;

    public static void Disable(Exception e)
    {
        disabled = true;
        Log.Error("Mod folders failed and are disabled until the game restarts", e);

        try
        {
            ScreenFolders.FlattenLast();
        }
        catch (Exception flattenError)
        {
            Log.Error("Failed to remove the folder rows after the error", flattenError);
        }
    }

    public static void SetSelectedRow(MyGuiScreenMods screen, MyGuiControlTable.Row row) => SelectedRow(screen) = row;

    public static void ClearSelection(MyGuiScreenMods screen)
    {
        SelectedRow(screen) = null;
        var folders = ScreenFolders.Of(screen);
        if (folders == null)
            return;
        folders.Available.Table.SelectedRowIndex = null;
        folders.Active.Table.SelectedRowIndex = null;
    }

    public static void RenderBoth(MyGuiScreenMods screen)
    {
        var folders = ScreenFolders.Of(screen);
        if (folders == null)
            return;
        folders.RenderBoth();
        ClearSelection(screen);
    }

    public static void Attach(MyGuiScreenMods screen, MyGuiControlTable available, MyGuiControlTable active)
    {
        ScreenFolders.Attach(screen, available, active);

        // Runs after vanilla's own OnTableItemSelected, which was subscribed first.
        void OnItemSelected(MyGuiControlTable table, MyGuiControlTable.EventArgs args)
        {
            try
            {
                if (!disabled && table.SelectedRow?.UserData is FolderHeader)
                    SelectedRow(screen) = null; // keep the selected header row, but not as a mod
            }
            catch (Exception e)
            {
                Disable(e);
            }
        }

        available.ItemSelected += OnItemSelected;
        active.ItemSelected += OnItemSelected;
    }
}

[HarmonyPatch(typeof(MyGuiScreenMods), nameof(MyGuiScreenMods.RecreateControls))]
// ReSharper disable once UnusedType.Global
internal static class ModScreenFoldersRecreatePatch
{
    // ReSharper disable once UnusedMember.Local
    private static void Postfix(MyGuiScreenMods __instance, MyGuiControlTable ___m_modsTableDisabled, MyGuiControlTable ___m_modsTableEnabled)
    {
        if (ModScreenFolders.Disabled || ___m_modsTableDisabled == null || ___m_modsTableEnabled == null)
            return;

        try
        {
            ModScreenFolders.Attach(__instance, ___m_modsTableDisabled, ___m_modsTableEnabled);
        }
        catch (Exception e)
        {
            ModScreenFolders.Disable(e);
        }
    }
}

[HarmonyPatch(typeof(MyGuiScreenMods), "RefreshModList")]
// ReSharper disable once UnusedType.Global
internal static class ModScreenFoldersRefreshPatch
{
    // ReSharper disable once UnusedMember.Local
    private static void Postfix(MyGuiScreenMods __instance)
    {
        if (ModScreenFolders.Disabled)
            return;

        try
        {
            var folders = ScreenFolders.Of(__instance);
            if (folders == null)
                return;

            folders.Available.ResetFromTable();
            folders.Active.ResetFromTable();
            folders.RenderBoth();
        }
        catch (Exception e)
        {
            ModScreenFolders.Disable(e);
        }
    }
}

[HarmonyPatch(typeof(MyGuiScreenMods), "GetActiveMods")]
// ReSharper disable once UnusedType.Global
internal static class ModScreenFoldersLoadOrderPatch
{
    // ReSharper disable once UnusedMember.Local
    private static bool Prefix(MyGuiScreenMods __instance, List<ModItem> outputList)
    {
        // Header rows are never in the list vanilla reads, even if folders failed.
        // After a failure the lists are flat again and vanilla's table is the truth.
        var view = ScreenFolders.Of(__instance)?.Active;
        if (ModScreenFolders.Disabled || view == null || !view.ShowingGrouped)
            return true;

        var count = outputList.Count;
        try
        {
            view.GetLoadOrder(outputList);
            return false;
        }
        catch (Exception e)
        {
            // Disable flattens the lists back to plain mod rows, which vanilla then reads.
            outputList.RemoveRange(count, outputList.Count - count);
            ModScreenFolders.Disable(e);
            return true;
        }
    }
}

[HarmonyPatch(typeof(MyGuiScreenMods), "OnTableItemConfirmedOrDoubleClick")]
// ReSharper disable once UnusedType.Global
internal static class ModScreenFoldersConfirmPatch
{
    // ReSharper disable once UnusedMember.Local
    private static bool Prefix(MyGuiScreenMods __instance, MyGuiControlTable sender)
    {
        if (!(sender?.SelectedRow?.UserData is FolderHeader header))
            return true;

        // A header row must never reach vanilla's ModItem cast, even if folders failed.
        if (ModScreenFolders.Disabled)
            return false;

        try
        {
            var view = ScreenFolders.Of(__instance)?.ViewOf(sender);
            if (view != null)
            {
                FolderStorage.ToggleCollapsed(view.Folders, header.Folder);
                view.Render();
            }

            ModScreenFolders.ClearSelection(__instance);
        }
        catch (Exception e)
        {
            ModScreenFolders.Disable(e);
        }

        return false;
    }
}

[HarmonyPatch(typeof(MyGuiScreenMods), "MoveSelectedItem")]
// ReSharper disable once UnusedType.Global
internal static class ModScreenFoldersMovePatch
{
    // ReSharper disable once UnusedMember.Local
    private static bool Prefix(MyGuiControlTable from, out bool __state)
    {
        // __state: the move was skipped. A header row is never moved.
        __state = from?.SelectedRow == null || from.SelectedRow.UserData is FolderHeader;
        return !__state;
    }

    // ReSharper disable once UnusedMember.Local
    private static void Postfix(MyGuiScreenMods __instance, MyGuiControlTable from, MyGuiControlTable to, bool __state)
    {
        if (__state || ModScreenFolders.Disabled)
            return;

        try
        {
            var folders = ScreenFolders.Of(__instance);
            var source = folders?.ViewOf(from);
            var target = folders?.ViewOf(to);
            if (source == null || target == null || to.RowsCount == 0)
                return;

            if (!source.ShowingGrouped && !target.ShowingGrouped)
                return; // both lists flat: vanilla's move is all there is

            var moved = to.GetRow(to.RowsCount - 1); // vanilla adds the moved row last
            source.Removed(moved);
            target.Added(new[] { moved });
            ModScreenFolders.RenderBoth(__instance);
        }
        catch (Exception e)
        {
            ModScreenFolders.Disable(e);
        }
    }
}


// >> and <<: with folders in either list, move the mods (all, or the selected folder's).
// A selected folder moves as a whole: it leaves this list and its mods go into the other
// list's folder with the same name (made if there is none).
internal static class ModScreenFoldersMoveAll
{
    public static bool Move(MyGuiScreenMods screen, bool toActive)
    {
        if (ModScreenFolders.Disabled)
            return true;

        try
        {
            var folders = ScreenFolders.Of(screen);
            if (folders == null || (!folders.Available.ShowingGrouped && !folders.Active.ShowingGrouped))
                return true; // no folders shown: vanilla's own move-all

            var source = toActive ? folders.Available : folders.Active;
            var target = toActive ? folders.Active : folders.Available;
            if (!source.ShowingGrouped)
                source.Capture();
            if (!target.ShowingGrouped)
                target.Capture();

            // With a folder header selected, only that folder's mods; otherwise all of them.
            var header = source.ShowingGrouped ? source.Table.SelectedRow?.UserData as FolderHeader : null;
            var rows = header != null ? source.RowsOf(header) : source.AllRows();

            foreach (var row in rows)
                source.Removed(row);
            target.Added(rows);

            if (header?.Folder != null)
                FolderStorage.MoveToOtherList(source.Folders, header.Folder);

            ModScreenFolders.RenderBoth(screen);
            return false;
        }
        catch (Exception e)
        {
            ModScreenFolders.Disable(e);
            return true;
        }
    }
}

[HarmonyPatch(typeof(MyGuiScreenMods), "OnMoveRightAllClick")]
// ReSharper disable once UnusedType.Global
internal static class ModScreenFoldersMoveRightAllPatch
{
    // ReSharper disable once UnusedMember.Local
    private static bool Prefix(MyGuiScreenMods __instance) => ModScreenFoldersMoveAll.Move(__instance, toActive: true);
}

[HarmonyPatch(typeof(MyGuiScreenMods), "OnMoveLeftAllClick")]
// ReSharper disable once UnusedType.Global
internal static class ModScreenFoldersMoveLeftAllPatch
{
    // ReSharper disable once UnusedMember.Local
    private static bool Prefix(MyGuiScreenMods __instance) => ModScreenFoldersMoveAll.Move(__instance, toActive: false);
}

// The up/down/top/bottom order buttons on a list shown in folders. Vanilla's own versions
// (MoveSelectedRowUp and so on) would move rows past header rows.
// - A folder header selected: Available mods reorders the folders; Active mods moves the
//   folder's mods as one block past the next folder in the load order.
// - A mod selected: Active mods moves it within its folder; Available mods has no order.
internal static class ModScreenFoldersOrder
{
    public static bool Move(MyGuiScreenMods screen, MyGuiControlTable table, int direction)
    {
        if (ModScreenFolders.Disabled || table == null)
            return true;

        try
        {
            var view = ScreenFolders.Of(screen)?.ViewOf(table);
            if (view == null || !view.ShowingGrouped)
                return true;

            var selected = table.SelectedRow;
            if (selected?.UserData is FolderHeader header)
                view.MoveFolder(header.Folder, direction);
            else if (selected?.UserData is ModItem)
                view.MoveMod(selected, direction);
            return false;
        }
        catch (Exception e)
        {
            ModScreenFolders.Disable(e);
            return false; // the table may hold header rows: no vanilla row move
        }
    }
}

[HarmonyPatch(typeof(MyGuiScreenMods), "OnMoveUpClick")]
// ReSharper disable once UnusedType.Global
internal static class ModScreenFoldersMoveUpPatch
{
    // ReSharper disable once UnusedMember.Local
    private static bool Prefix(MyGuiScreenMods __instance, MyGuiControlTable ___m_selectedTable) =>
        ModScreenFoldersOrder.Move(__instance, ___m_selectedTable, -1);
}

[HarmonyPatch(typeof(MyGuiScreenMods), "OnMoveDownClick")]
// ReSharper disable once UnusedType.Global
internal static class ModScreenFoldersMoveDownPatch
{
    // ReSharper disable once UnusedMember.Local
    private static bool Prefix(MyGuiScreenMods __instance, MyGuiControlTable ___m_selectedTable) =>
        ModScreenFoldersOrder.Move(__instance, ___m_selectedTable, 1);
}

[HarmonyPatch(typeof(MyGuiScreenMods), "OnMoveTopClick")]
// ReSharper disable once UnusedType.Global
internal static class ModScreenFoldersMoveTopPatch
{
    // ReSharper disable once UnusedMember.Local
    private static bool Prefix(MyGuiScreenMods __instance, MyGuiControlTable ___m_selectedTable) =>
        ModScreenFoldersOrder.Move(__instance, ___m_selectedTable, -2);
}

[HarmonyPatch(typeof(MyGuiScreenMods), "OnMoveBottomClick")]
// ReSharper disable once UnusedType.Global
internal static class ModScreenFoldersMoveBottomPatch
{
    // ReSharper disable once UnusedMember.Local
    private static bool Prefix(MyGuiScreenMods __instance, MyGuiControlTable ___m_selectedTable) =>
        ModScreenFoldersOrder.Move(__instance, ___m_selectedTable, 2);
}

// Vanilla's Update enables the order buttons from the selected row's index in the table, which
// means nothing with header rows. On a list shown in folders they follow ModScreenFoldersOrder.
// Worked out again only when the selection or the list changes, not every frame.
[HarmonyPatch(typeof(MyGuiScreenMods), nameof(MyGuiScreenMods.Update))]
// ReSharper disable once UnusedType.Global
internal static class ModScreenFoldersUpdatePatch
{
    // ReSharper disable once UnusedMember.Local
    private static void Postfix(
        MyGuiScreenMods __instance,
        MyGuiControlTable ___m_selectedTable,
        MyGuiControlButton ___m_moveUpButton,
        MyGuiControlButton ___m_moveDownButton,
        MyGuiControlButton ___m_moveTopButton,
        MyGuiControlButton ___m_moveBottomButton)
    {
        if (ModScreenFolders.Disabled || ___m_selectedTable == null)
            return;

        try
        {
            var view = ScreenFolders.Of(__instance)?.ViewOf(___m_selectedTable);
            if (view == null || !view.ShowingGrouped)
                return;

            view.OrderButtonState(out var up, out var down);
            ___m_moveUpButton.Enabled = up;
            ___m_moveTopButton.Enabled = up;
            ___m_moveDownButton.Enabled = down;
            ___m_moveBottomButton.Enabled = down;
        }
        catch (Exception e)
        {
            ModScreenFolders.Disable(e);
        }
    }
}
