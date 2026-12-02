using System;
using System.Collections.Generic;
using System.Text;
using PolarsModProfiles.Folders;
using PolarsModProfiles.ModScreen;
using PolarsModProfiles.Profiles;
using Sandbox.Game.Screens;
using Sandbox.Graphics.GUI;
using VRage.Utils;
using VRageMath;
using ModItem = VRage.Game.MyObjectBuilder_Checkpoint.ModItem;

namespace PolarsModProfiles.Gui;

// Shows every mod in a profile or an imported list, in load order, laid out like Pulsar's
// Profiles screen. Add, Replace and Remove act on the mod screen's Active mods after a
// confirmation. For an imported list, Save (as a new profile) takes the place of Remove.
public class ProfileModsDialog : PulsarStyleScreen
{
    private const int MaxListedMods = 15;

    private readonly string profileName;
    private readonly List<ModItem> mods;
    private readonly MyGuiScreenMods modsScreen;
    private readonly Action onApplied;
    private readonly bool imported;
    private readonly Action onProfileChanged;
    private MyGuiControlTable table;

    public ProfileModsDialog(string profileName, List<ModItem> mods, MyGuiScreenMods modsScreen, Action onApplied,
        bool imported = false, Action onProfileChanged = null)
        : base(size: new Vector2(0.85f, 0.85f))
    {
        this.profileName = profileName;
        this.mods = mods;
        this.modsScreen = modsScreen;
        this.onApplied = onApplied;
        this.imported = imported;
        this.onProfileChanged = onProfileChanged;
    }

    public override string GetFriendlyName() => "PolarsModProfilesModsDialog";

    private string Subject => imported ? "the imported mods" : $"the profile \"{profileName}\"";

    public override void RecreateControls(bool constructor)
    {
        base.RecreateControls(constructor);

        // Top
        var caption = AddCaption(profileName, captionScale: 1);
        AddBarBelow(caption);

        // Bottom: Add, Replace, Remove (or Save for an imported list), Cancel
        var bottomMid = new Vector2(0, m_size.Value.Y / 2);
        var btnReplace = new MyGuiControlButton(
            position: new Vector2(bottomMid.X - (GuiSpacing / 2), bottomMid.Y - GuiSpacing),
            text: new StringBuilder("Replace"),
            toolTip: "Replace all current mods with these mods",
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_BOTTOM,
            onButtonClick: _ => OnReplace()
        );

        var btnAdd = new MyGuiControlButton(
            text: new StringBuilder("Add"),
            toolTip: "Add these mods to the current mods",
            onButtonClick: _ => OnAdd()
        );
        PositionToLeft(btnReplace, btnAdd);

        var btnRemove = imported
            ? new MyGuiControlButton(
                text: new StringBuilder("Save"),
                toolTip: "Save these mods as a new profile",
                onButtonClick: _ => OnSaveAsProfile())
            : new MyGuiControlButton(
                text: new StringBuilder("Remove"),
                toolTip: "Remove these mods from the current mods",
                onButtonClick: _ => OnRemove());
        PositionToRight(btnReplace, btnRemove);

        var btnCancel = new MyGuiControlButton(text: new StringBuilder("Cancel"), onButtonClick: _ => CloseScreen());
        PositionToRight(btnRemove, btnCancel);

        Controls.Add(btnAdd);
        Controls.Add(btnReplace);
        Controls.Add(btnRemove);
        Controls.Add(btnCancel);

        // Above them, for a saved profile: edit the profile itself.
        MyGuiControlBase topOfButtons = btnReplace;
        if (!imported)
        {
            // Move Up, Move Down, Remove Mod, Add Mods...
            var btnMoveDown = new MyGuiControlButton(
                position: new Vector2(-(GuiSpacing / 2), GetCoordTopLeftFromAligned(btnReplace).Y - GuiSpacing),
                text: new StringBuilder("Move Down"),
                toolTip: "Move the selected mod later in the profile's load order (it loads later and wins conflicts)",
                originAlign: MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_BOTTOM,
                onButtonClick: _ => OnMoveModInProfile(+1)
            );
            var btnMoveUp = new MyGuiControlButton(
                text: new StringBuilder("Move Up"),
                toolTip: "Move the selected mod earlier in the profile's load order (it loads earlier)",
                onButtonClick: _ => OnMoveModInProfile(-1)
            );
            PositionToLeft(btnMoveDown, btnMoveUp);
            var btnRemoveMod = new MyGuiControlButton(
                text: new StringBuilder("Remove Mod"),
                toolTip: "Remove the selected mod from this profile. The current mods are not changed",
                onButtonClick: _ => OnRemoveModFromProfile()
            );
            PositionToRight(btnMoveDown, btnRemoveMod);
            var btnAddMods = new MyGuiControlButton(
                text: new StringBuilder("Add Mods..."),
                toolTip: "Add mods from the current Active mods to this profile",
                onButtonClick: _ => OnAddModsToProfile()
            );
            PositionToRight(btnRemoveMod, btnAddMods);
            Controls.Add(btnMoveUp);
            Controls.Add(btnMoveDown);
            Controls.Add(btnRemoveMod);
            Controls.Add(btnAddMods);
            topOfButtons = btnMoveDown;
        }

        AddBarAbove(topOfButtons);

        // Table
        var area = GetAreaBetween(caption, topOfButtons, GuiSpacing * 2);

        table = new MyGuiControlTable
        {
            Size = area.Size,
            Position = area.Position,
            OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP,
            ColumnsCount = 2,
        };
        table.SetCustomColumnWidths(new[] { 0.1f, 0.9f });
        table.SetColumnName(0, new StringBuilder("#"));
        table.SetColumnName(1, new StringBuilder(mods.Count == 1 ? "1 mod" : $"{mods.Count} mods"));
        SetTableHeight(table, area.Size.Y);

        for (var i = 0; i < mods.Count; i++)
        {
            var name = ModListOps.DisplayName(mods[i]);
            var row = new MyGuiControlTable.Row(mods[i]);
            row.AddCell(new MyGuiControlTable.Cell((i + 1).ToString()));
            row.AddCell(new MyGuiControlTable.Cell(text: name, toolTip: name));
            table.Add(row);
        }

        Controls.Add(table);
    }

    private void OnAdd()
    {
        Confirm(
            "Add Mods",
            $"This will add {Subject} to the current mods.",
            () => Apply(() => ModListOps.Union(ModScreenAccess.GetActiveMods(modsScreen), mods), "added")
        );
    }

    private void OnReplace()
    {
        Confirm(
            "Replace Mods",
            $"This will replace all current mods with {Subject}.",
            () => Apply(() => ModListOps.Distinct(mods), "replaced")
        );
    }

    private void OnRemove()
    {
        List<ModItem> active;
        try
        {
            active = ModScreenAccess.GetActiveMods(modsScreen);
        }
        catch (Exception e)
        {
            Log.Error("Failed to read the Active mods", e);
            ShowMessage("Remove Failed", "The Active mods could not be read. See the game log.");
            return;
        }

        var profileKeys = ModListOps.KeySet(mods);
        var toRemove = new List<ModItem>();
        foreach (var mod in active)
            if (profileKeys.Contains(ModListOps.KeyOf(mod)))
                toRemove.Add(mod);

        if (toRemove.Count == 0)
        {
            ShowMessage("Nothing to Remove", $"None of the mods in \"{profileName}\" are in the current mods.");
            return;
        }

        var text = new StringBuilder();
        text.AppendLine($"This will remove the {toRemove.Count} mods of \"{profileName}\" from the current mods.");
        var shared = FindSharedWithOtherProfiles(toRemove);
        if (shared.Count > 0)
        {
            text.AppendLine();
            text.AppendLine($"{shared.Count} of them are also in other profiles and will be removed too:");
            AppendModList(text, shared);
        }

        Confirm("Remove Mods", text.ToString(), () => Apply(() => ModListOps.Subtract(active, mods), "removed"));
    }

    #region Edit the profile

    // direction -1: earlier in the load order (up the list), +1: later. Saves at once and keeps
    // the moved mod selected, so it can be moved again straight away.
    private void OnMoveModInProfile(int direction)
    {
        var index = table?.SelectedRowIndex ?? -1;
        var target = index + direction;
        if (index < 0 || index >= mods.Count || target < 0 || target >= mods.Count)
            return;

        var mod = mods[index];
        mods[index] = mods[target];
        mods[target] = mod;
        SaveProfile($"moved {ModListOps.DisplayName(mod)} {(direction < 0 ? "up" : "down")}");

        table.SelectedRowIndex = target;
        table.ScrollToSelection();
    }

    private void OnRemoveModFromProfile()
    {
        if (!(table?.SelectedRow?.UserData is ModItem mod))
        {
            ShowMessage("No Mod Selected", "Select a mod in the list first.");
            return;
        }

        Confirm(
            "Remove Mod",
            $"Remove \"{ModListOps.DisplayName(mod)}\" from the profile \"{profileName}\"? The current mods are not changed.",
            () =>
            {
                var key = ModListOps.KeyOf(mod);
                mods.RemoveAll(m => ModListOps.KeyOf(m) == key);
                SaveProfile("removed a mod");
            }
        );
    }

    private void OnAddModsToProfile()
    {
        List<ModItem> candidates;
        try
        {
            var inProfile = ModListOps.KeySet(mods);
            candidates = ModScreenAccess.GetActiveMods(modsScreen).FindAll(m => !inProfile.Contains(ModListOps.KeyOf(m)));
        }
        catch (Exception e)
        {
            Log.Error("Failed to read the Active mods", e);
            ShowMessage("Add Mods", "The Active mods could not be read. See the game log.");
            return;
        }

        if (candidates.Count == 0)
        {
            ShowMessage("Nothing to Add", "Every Active mod is already in this profile.");
            return;
        }

        MyGuiSandbox.AddScreen(new ModPickerDialog($"Add to {profileName}", candidates, picked =>
        {
            mods.AddRange(picked);
            SaveProfile($"added {picked.Count} mods");
        }));
    }

    private void SaveProfile(string change)
    {
        try
        {
            ProfileStorage.Save(profileName, mods);
            Log.Info($"Profile \"{profileName}\": {change} ({mods.Count} mods)");
        }
        catch (Exception e)
        {
            Log.Error($"Failed to save profile \"{profileName}\"", e);
            ShowMessage("Save Failed", $"The profile \"{profileName}\" could not be saved. See the game log.");
        }

        RecreateControls(false);
        onProfileChanged?.Invoke();
    }

    #endregion

    private void OnSaveAsProfile()
    {
        MyGuiSandbox.AddScreen(new TextInputDialog(
            "Profile Name",
            onComplete: SaveAsProfile,
            validate: ProfileStorage.ValidateName,
            maxLength: ProfileStorage.MaxNameLength
        ));
    }

    private void SaveAsProfile(string name)
    {
        if (ProfileStorage.Exists(name))
        {
            ShowMessage("Duplicate Profile", $"A profile called {name} already exists!\nPlease enter a different name.");
            return;
        }

        try
        {
            ProfileStorage.Save(name, mods);
            Log.Info($"Saved imported mods as profile \"{name}\" ({mods.Count} mods)");
            ShowMessage("Profile Saved", $"Saved {(mods.Count == 1 ? "1 mod" : $"{mods.Count} mods")} as the profile \"{name}\".");
            onProfileChanged?.Invoke();
        }
        catch (Exception e)
        {
            Log.Error($"Failed to save profile \"{name}\"", e);
            ShowMessage("Save Failed", $"The profile \"{name}\" could not be saved. See the game log.");
        }
    }

    private void Apply(Func<List<ModItem>> buildActiveMods, string action)
    {
        try
        {
            var newActiveMods = buildActiveMods();

            // Loading a profile (Add or Replace) puts its mods in a folder of the same name.
            if (!imported && action != "removed" && !ModScreenFolders.Disabled)
            {
                if (FolderStorage.EnsureFolder(profileName, mods) == null)
                    Log.Info($"Profile \"{profileName}\": no folder made, the name cannot be a folder name");
            }

            // Close the dialogs first: the vanilla Refresh that follows opens its own progress screen.
            CloseScreen();
            onApplied?.Invoke();
            ModScreenAccess.SetActiveMods(modsScreen, newActiveMods);
            Log.Info($"Profile \"{profileName}\" {action} ({newActiveMods.Count} active mods)");

            // Check the new mod list; the issue list opens only if something is found.
            // Check what the screen now holds (with services filled in), not the list passed in.
            if (action != "removed")
                IssuesDialog.CheckAfterProfileLoad(modsScreen, ModScreenAccess.GetActiveMods(modsScreen));
        }
        catch (Exception e)
        {
            Log.Error($"Failed to apply profile \"{profileName}\"", e);
            ShowMessage("Apply Failed", $"The profile \"{profileName}\" could not be applied. See the game log.");
        }
    }

    // Mods from the list that also appear in any other saved profile.
    private List<ModItem> FindSharedWithOtherProfiles(List<ModItem> list)
    {
        var otherKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var other in ProfileStorage.ListProfileNames())
        {
            if (string.Equals(other, profileName, StringComparison.OrdinalIgnoreCase))
                continue;

            try
            {
                foreach (var mod in ProfileStorage.Load(other))
                    otherKeys.Add(ModListOps.KeyOf(mod));
            }
            catch (Exception e)
            {
                Log.Error($"Failed to read profile \"{other}\"", e);
            }
        }

        var shared = new List<ModItem>();
        foreach (var mod in list)
            if (otherKeys.Contains(ModListOps.KeyOf(mod)))
                shared.Add(mod);
        return shared;
    }

    private static void AppendModList(StringBuilder text, List<ModItem> list)
    {
        var count = Math.Min(list.Count, MaxListedMods);
        for (var i = 0; i < count; i++)
            text.AppendLine(ModListOps.DisplayName(list[i]));
        if (list.Count > count)
            text.AppendLine($"... and {list.Count - count} more");
    }

    private static void Confirm(string caption, string message, Action onYes)
    {
        MyGuiSandbox.AddScreen(MyGuiSandbox.CreateMessageBox(
            styleEnum: MyMessageBoxStyleEnum.Info,
            buttonType: MyMessageBoxButtonsType.YES_NO,
            messageCaption: new StringBuilder(caption),
            messageText: new StringBuilder(message),
            callback: result =>
            {
                if (result == MyGuiScreenMessageBox.ResultEnum.YES)
                    onYes();
            }
        ));
    }

    private static void ShowMessage(string caption, string message)
    {
        MyGuiSandbox.AddScreen(MyGuiSandbox.CreateMessageBox(
            messageText: new StringBuilder(message),
            messageCaption: new StringBuilder(caption)
        ));
    }
}
