using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using PolarsModProfiles.Profiles;
using Sandbox.Game.Screens;
using Sandbox.Graphics.GUI;
using VRageMath;
using ModItem = VRage.Game.MyObjectBuilder_Checkpoint.ModItem;

namespace PolarsModProfiles.Folders;

// A folder header row. Vanilla expects every row's UserData to be a ModItem; the patches in
// ModScreenFoldersPatches keep header rows away from that code.
internal sealed class FolderHeader
{
    public FolderStorage.Folder Folder; // null = Unsorted
}

// Groups one list of a mod screen into that list's folders.
//
// "master" holds the list's mod rows. The table is rebuilt from it as: folder header, the
// folder's mods (unless collapsed), and so on, with mods in no folder under "Unsorted".
//
// Available mods: a mod in several folders shows under each (the same row object). Folders in
// their own order, Unsorted last, mods alphabetical.
// Active mods: each mod shows once, under the folder that sits highest in the load order;
// folders (and Unsorted) are ordered by load order too. master keeps the true load order (top
// row loads last), and vanilla's GetActiveMods is answered from it, so collapsed folders and
// grouping never change what the world saves. The order buttons change master: a mod moves
// within its folder, a folder moves as a block past the next folder.
//
// A folder shows when it has mods in the list, or has no mods at all (new, ready to fill). A
// folder whose mods are all in the other list is hidden until they come back.
// With no folders, or Active mods in Load order view, the list is exactly as vanilla built it.
internal sealed class FolderView
{
    private static readonly AccessTools.FieldRef<MyGuiScreenMods, List<string>> SearchWords =
        AccessTools.FieldRefAccess<MyGuiScreenMods, List<string>>("m_tmpSearch");

    private static readonly Color HeaderColor = new Color(0.62f, 0.8f, 0.9f);

    public sealed class Group
    {
        public FolderStorage.Folder Folder; // null = Unsorted
        public readonly List<MyGuiControlTable.Row> Rows = new List<MyGuiControlTable.Row>(); // master order
    }

    private readonly MyGuiScreenMods screen;
    public readonly MyGuiControlTable Table;
    public readonly bool IsActive;

    // The list's mod rows: Available in vanilla's order, Active in load order (top first).
    private readonly List<MyGuiControlTable.Row> master = new List<MyGuiControlTable.Row>();

    // The groups as last rendered, in display order (shown ones only).
    private List<Group> shown = new List<Group>();

    public FolderView(MyGuiScreenMods screen, MyGuiControlTable table, bool isActive)
    {
        this.screen = screen;
        Table = table;
        IsActive = isActive;
    }

    public FolderStorage.FolderList Folders => FolderStorage.ListOf(IsActive);

    public bool Grouped => Folders.Folders.Count > 0 && (!IsActive || FolderStorage.ActiveGrouped);

    private bool Searching
    {
        get
        {
            var words = SearchWords(screen);
            return words != null && words.Count > 0;
        }
    }

    // The Active mods in load order, first to load first (vanilla GetActiveMods order).
    public void GetLoadOrder(List<ModItem> output)
    {
        for (var i = master.Count - 1; i >= 0; i--)
            output.Add((ModItem)master[i].UserData);
    }

    // Takes the mod rows the table shows now as the list. Used after vanilla filled the
    // table, and when switching Active mods from Load order view (where rows can be reordered).
    public void Capture()
    {
        captured = true;
        master.Clear();
        for (var i = 0; i < Table.RowsCount; i++)
        {
            var row = Table.GetRow(i);
            if (row?.UserData is ModItem)
                master.Add(row);
        }
    }

    // Mod rows vanilla added to the table since the last render. Vanilla adds a moved row at
    // the bottom; in Active mods that means it loads first.
    public void Added(IEnumerable<MyGuiControlTable.Row> rows)
    {
        var known = new HashSet<MyGuiControlTable.Row>(master);
        foreach (var row in rows)
            if (row?.UserData is ModItem && known.Add(row))
                master.Add(row);
    }

    public void Removed(MyGuiControlTable.Row row) => master.Remove(row);

    public List<MyGuiControlTable.Row> AllRows() => new List<MyGuiControlTable.Row>(master);

    // Rows of one folder (or Unsorted), as shown in this list.
    public List<MyGuiControlTable.Row> RowsOf(FolderHeader header)
    {
        foreach (var group in BuildGroups())
            if (group.Folder == header.Folder)
                return new List<MyGuiControlTable.Row>(group.Rows);
        return new List<MyGuiControlTable.Row>();
    }

    // True while the table shows folders. While it is flat, the table itself is the truth
    // (vanilla's arrow buttons and list sort may reorder it), so it is read back first.
    public bool ShowingGrouped { get; private set; }

    // After vanilla rebuilt the table (RefreshModList): it is flat and holds every mod.
    public void ResetFromTable()
    {
        ShowingGrouped = false;
        Capture();
    }

    // master was read from the flat table since the last render (and may have been changed
    // since, by >> or <<), so it must not be read again.
    private bool captured;

    public void Render()
    {
        if (!ShowingGrouped && !captured)
            Capture();
        captured = false;

        Table.Clear();
        shown = new List<Group>();
        renderCount++;
        ShowingGrouped = Grouped;

        if (!Grouped)
        {
            foreach (var row in master)
                Table.Add(row);
            // Vanilla's own sort on the list header (MyGuiScreenMods.RecreateControls).
            Table.SetColumnComparison(1, CompareText);
            return;
        }

        // Header rows must not be sorted in among the mods.
        Table.SetColumnComparison(1, null);

        var searching = Searching;
        foreach (var group in BuildGroups())
        {
            // Hidden: folders without matches while searching, an empty Unsorted, and folders
            // whose mods are all in the other list.
            if (group.Rows.Count == 0 && (searching || group.Folder == null || group.Folder.Mods.Count > 0))
                continue;

            shown.Add(group);
            var collapsed = (group.Folder?.Collapsed ?? Folders.UnsortedCollapsed) && !searching;
            AddGroup(group, collapsed);
        }
    }

    // Groups in display order, each mod row in the folders it shows under.
    private List<Group> BuildGroups()
    {
        var list = Folders;
        var byFolder = new Dictionary<FolderStorage.Folder, Group>();
        var groups = new List<Group>();
        foreach (var folder in list.Folders)
        {
            var group = new Group { Folder = folder };
            byFolder[folder] = group;
            groups.Add(group);
        }

        var unsorted = new Group();
        groups.Add(unsorted);

        var rank = IsActive ? FolderRanks(list) : null;
        foreach (var row in master)
        {
            var key = ModListOps.KeyOf((ModItem)row.UserData);
            FolderStorage.Folder best = null;
            var any = false;

            foreach (var folder in list.Folders)
            {
                if (!folder.Mods.ContainsKey(key))
                    continue;

                any = true;
                if (!IsActive)
                    byFolder[folder].Rows.Add(row);
                else if (best == null || rank[folder] < rank[best])
                    best = folder;
            }

            if (best != null)
                byFolder[best].Rows.Add(row);
            else if (!any)
                unsorted.Rows.Add(row);
        }

        if (!IsActive)
        {
            // Alphabetical within a folder; folders in their own order, Unsorted last.
            foreach (var group in groups)
                group.Rows.Sort((a, b) => CompareText(a.GetCell(1), b.GetCell(1)));
            return groups;
        }

        // Active: groups by their highest mod in the load order; empty ones after, in folder order.
        var top = new Dictionary<Group, int>();
        for (var i = 0; i < groups.Count; i++)
            top[groups[i]] = groups[i].Rows.Count > 0 ? master.IndexOf(groups[i].Rows[0]) : int.MaxValue;
        var order = new Dictionary<Group, int>();
        for (var i = 0; i < groups.Count; i++)
            order[groups[i]] = i;
        groups.Sort((a, b) => top[a] != top[b] ? top[a].CompareTo(top[b]) : order[a].CompareTo(order[b]));
        return groups;
    }

    // Active mods: position of each folder's highest mod in the load order (0 = top).
    private Dictionary<FolderStorage.Folder, int> FolderRanks(FolderStorage.FolderList list)
    {
        var rank = new Dictionary<FolderStorage.Folder, int>();
        foreach (var folder in list.Folders)
            rank[folder] = int.MaxValue;

        for (var i = 0; i < master.Count; i++)
        {
            var key = ModListOps.KeyOf((ModItem)master[i].UserData);
            foreach (var folder in list.Folders)
                if (rank[folder] == int.MaxValue && folder.Mods.ContainsKey(key))
                    rank[folder] = i;
        }

        return rank;
    }

    private void AddGroup(Group group, bool collapsed)
    {
        var name = group.Folder?.Name ?? "Unsorted";
        var toolTip = "Double-click to " + (collapsed ? "expand" : "collapse") + "."
                      + (IsActive
                          ? " Select it and use the order buttons to move the folder in the load order, or << to move the folder to Available mods."
                          : " Select it and use the order buttons to move the folder, or >> to move the folder to Active mods.")
                      + " Right-click for folder options";
        var headerRow = new MyGuiControlTable.Row(new FolderHeader { Folder = group.Folder });
        headerRow.AddCell(new MyGuiControlTable.Cell(collapsed ? "+" : "-", toolTip: toolTip, textColor: HeaderColor));
        headerRow.AddCell(new MyGuiControlTable.Cell($"{name} ({group.Rows.Count})", toolTip: toolTip, textColor: HeaderColor));
        Table.Add(headerRow);

        if (collapsed)
            return;

        foreach (var row in group.Rows)
            Table.Add(row);
    }

    #region Order buttons

    // direction: -2 top, -1 up, +1 down, +2 bottom.

    private int renderCount;
    private MyGuiControlTable.Row stateRow;
    private int stateRender = -1;
    private bool stateUp, stateDown;

    // Whether the up and down order buttons can act on the selected row. Asked every frame by
    // the mod screen's Update; worked out again only when the selection or the list changed.
    public void OrderButtonState(out bool up, out bool down)
    {
        var row = Table.SelectedRow;
        if (row != stateRow || renderCount != stateRender)
        {
            stateRow = row;
            stateRender = renderCount;
            stateUp = CanMove(row, -1);
            stateDown = CanMove(row, 1);
        }

        up = stateUp;
        down = stateDown;
    }

    private bool CanMove(MyGuiControlTable.Row row, int direction)
    {
        if (row?.UserData is FolderHeader header)
            return CanMoveFolder(header.Folder, direction);
        return row?.UserData is ModItem && CanMoveMod(row, direction);
    }

    private int ShownIndex(FolderStorage.Folder folder)
    {
        for (var i = 0; i < shown.Count; i++)
            if (shown[i].Folder == folder)
                return i;
        return -1;
    }

    // Groups that can take part in a move. Active: only groups with mods (they are load order
    // blocks). Available: only folders (Unsorted stays last).
    private List<Group> Movable()
    {
        var movable = new List<Group>();
        foreach (var group in shown)
            if (IsActive ? group.Rows.Count > 0 : group.Folder != null)
                movable.Add(group);
        return movable;
    }

    public bool CanMoveFolder(FolderStorage.Folder folder, int direction)
    {
        var movable = Movable();
        var index = movable.FindIndex(group => group.Folder == folder);
        if (index < 0)
            return false;
        return direction < 0 ? index > 0 : index < movable.Count - 1;
    }

    public void MoveFolder(FolderStorage.Folder folder, int direction)
    {
        if (!CanMoveFolder(folder, direction))
            return;

        var movable = Movable();
        var index = movable.FindIndex(group => group.Folder == folder);
        var group = movable[index];

        if (!IsActive)
        {
            var list = Folders;
            var neighbour = direction switch
            {
                -2 => movable[0].Folder,
                -1 => movable[index - 1].Folder,
                1 => movable[index + 1].Folder,
                _ => movable[movable.Count - 1].Folder,
            };
            var target = list.Folders.IndexOf(neighbour);
            if (direction > 0 && target > list.Folders.IndexOf(folder))
                target--; // the folder's own removal shifts the neighbour up
            FolderStorage.MoveTo(list, folder, direction > 0 ? target + 1 : target);
        }
        else
        {
            switch (direction)
            {
                case -2:
                    MoveRowsAbove(group.Rows, movable[0].Rows);
                    break;
                case -1:
                    MoveRowsAbove(group.Rows, movable[index - 1].Rows);
                    break;
                case 1:
                    MoveRowsAbove(movable[index + 1].Rows, group.Rows);
                    break;
                default:
                    foreach (var row in group.Rows)
                        master.Remove(row);
                    master.AddRange(group.Rows);
                    break;
            }
        }

        Render();
        SelectFolder(folder);
    }

    // Active: puts the rows (in their order) directly above the first row of "below".
    private void MoveRowsAbove(List<MyGuiControlTable.Row> rows, List<MyGuiControlTable.Row> below)
    {
        foreach (var row in rows)
            master.Remove(row);
        var at = master.IndexOf(below[0]);
        master.InsertRange(at < 0 ? 0 : at, rows);
    }

    // Active: a mod moves within the folder it shows under.
    private Group GroupOfRow(MyGuiControlTable.Row row)
    {
        foreach (var group in shown)
            if (group.Rows.Contains(row))
                return group;
        return null;
    }

    public bool CanMoveMod(MyGuiControlTable.Row row, int direction)
    {
        if (!IsActive)
            return false;
        var group = GroupOfRow(row);
        if (group == null)
            return false;
        var index = group.Rows.IndexOf(row);
        return direction < 0 ? index > 0 : index < group.Rows.Count - 1;
    }

    public void MoveMod(MyGuiControlTable.Row row, int direction)
    {
        if (!CanMoveMod(row, direction))
            return;

        var group = GroupOfRow(row);
        var rows = group.Rows;
        var positions = new List<int>(rows.Count);
        foreach (var r in rows)
            positions.Add(master.IndexOf(r));

        var index = rows.IndexOf(row);
        var reordered = new List<MyGuiControlTable.Row>(rows);
        reordered.RemoveAt(index);
        var newIndex = direction switch
        {
            -2 => 0,
            -1 => index - 1,
            1 => index + 1,
            _ => reordered.Count,
        };
        reordered.Insert(newIndex, row);

        // The folder keeps the same places in the load order; only its own mods change places.
        for (var i = 0; i < positions.Count; i++)
            master[positions[i]] = reordered[i];

        Render();
        SelectRow(row);
    }

    private void SelectFolder(FolderStorage.Folder folder)
    {
        for (var i = 0; i < Table.RowsCount; i++)
        {
            if (Table.GetRow(i).UserData is FolderHeader header && header.Folder == folder)
            {
                Table.SelectedRowIndex = i;
                Table.ScrollToSelection();
                return;
            }
        }
    }

    private void SelectRow(MyGuiControlTable.Row row)
    {
        for (var i = 0; i < Table.RowsCount; i++)
        {
            if (Table.GetRow(i) == row)
            {
                Table.SelectedRowIndex = i;
                Table.ScrollToSelection();
                ModScreenFolders.SetSelectedRow(screen, row);
                return;
            }
        }
    }

    #endregion

    private static int CompareText(MyGuiControlTable.Cell a, MyGuiControlTable.Cell b) =>
        string.Compare(a?.Text?.ToString(), b?.Text?.ToString(), StringComparison.OrdinalIgnoreCase);
}

// The two folder views of one mod screen.
internal sealed class ScreenFolders
{
    private static readonly ConditionalWeakTable<MyGuiScreenMods, ScreenFolders> Screens =
        new ConditionalWeakTable<MyGuiScreenMods, ScreenFolders>();

    // The most recent screen, so a failure can put its lists back to plain mod rows.
    private static WeakReference<ScreenFolders> last;

    public readonly FolderView Available;
    public readonly FolderView Active;

    private ScreenFolders(MyGuiScreenMods screen, MyGuiControlTable available, MyGuiControlTable active)
    {
        Available = new FolderView(screen, available, false);
        Active = new FolderView(screen, active, true);
    }

    public static ScreenFolders Attach(MyGuiScreenMods screen, MyGuiControlTable available, MyGuiControlTable active)
    {
        Screens.Remove(screen);
        var folders = new ScreenFolders(screen, available, active);
        Screens.Add(screen, folders);
        last = new WeakReference<ScreenFolders>(folders);
        return folders;
    }

    public static ScreenFolders Of(MyGuiScreenMods screen) =>
        screen != null && Screens.TryGetValue(screen, out var folders) ? folders : null;

    public FolderView ViewOf(MyGuiControlTable table) =>
        table == Available.Table ? Available : table == Active.Table ? Active : null;

    public void RenderBoth()
    {
        Available.Render();
        Active.Render();
    }

    // Removes every header row, leaving each mod once, as vanilla would show them.
    public static void FlattenLast()
    {
        if (last == null || !last.TryGetTarget(out var folders))
            return;

        foreach (var view in new[] { folders.Available, folders.Active })
        {
            var rows = view.AllRows();
            view.Table.Clear();
            foreach (var row in rows)
                view.Table.Add(row);
        }
    }
}
