// Layout and behaviour ported from Pulsar's ProfilesMenu (github.com/SpaceGT/Pulsar,
// Legacy/Screens/ProfilesMenu.cs, MIT licence, copyright SpaceGT), so it feels like Pulsar's
// own Profiles screen. Profiles here are world mod lists stored by ProfileStorage, and Load
// opens ProfileModsDialog to show the mods and add or replace them.

using System;
using System.Collections.Generic;
using System.Text;
using PolarsModProfiles.ModScreen;
using PolarsModProfiles.Profiles;
using Sandbox.Game.Screens;
using Sandbox.Graphics.GUI;
using VRage.Utils;
using VRageMath;
using ModItem = VRage.Game.MyObjectBuilder_Checkpoint.ModItem;

namespace PolarsModProfiles.Gui;

public class ProfilesDialog : PulsarStyleScreen
{
    // The mod screen this dialog was opened from. Profiles are saved from and applied to its
    // Active mods list; the world's mod list changes only when the player presses OK there.
    private readonly MyGuiScreenMods modsScreen;

    private MyGuiControlTable profilesTable;
    private MyGuiControlButton btnUpdate, btnLoad, btnRename, btnDelete, btnImport, btnExport;

    public ProfilesDialog(MyGuiScreenMods modsScreen)
        : base(size: new Vector2(0.85f, 0.6f))
    {
        this.modsScreen = modsScreen;
    }

    public override string GetFriendlyName() => "PolarsModProfilesDialog";

    private string SelectedName => profilesTable.SelectedRow?.UserData as string;

    public override void RecreateControls(bool constructor)
    {
        base.RecreateControls(constructor);

        // Top
        var caption = AddCaption("Profiles", captionScale: 1);
        AddBarBelow(caption);

        // Bottom: New/Update, Load, Rename, Delete
        var bottomMid = new Vector2(0, m_size.Value.Y / 2);
        btnLoad = new MyGuiControlButton(
            position: new Vector2(bottomMid.X - (GuiSpacing / 2), bottomMid.Y - GuiSpacing),
            text: new StringBuilder("Load"),
            toolTip: "Show the profile's mods, then add them to or replace the Active mods",
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_BOTTOM,
            onButtonClick: _ => LoadSelected()
        );

        btnUpdate = new MyGuiControlButton(text: new StringBuilder("New"), onButtonClick: OnUpdateClick);
        PositionToLeft(btnLoad, btnUpdate);

        btnRename = new MyGuiControlButton(
            text: new StringBuilder("Rename"),
            toolTip: "Rename the selected profile",
            onButtonClick: OnRenameClick
        );
        PositionToRight(btnLoad, btnRename);

        btnDelete = new MyGuiControlButton(
            text: new StringBuilder("Delete"),
            toolTip: "Delete the selected profile",
            onButtonClick: OnDeleteClick
        );
        PositionToRight(btnRename, btnDelete);

        // Above them: Import, Export
        btnImport = new MyGuiControlButton(
            position: new Vector2(-(GuiSpacing / 2), GetCoordTopLeftFromAligned(btnLoad).Y - GuiSpacing),
            text: new StringBuilder("Import"),
            toolTip: "Import a mod list from the clipboard, a file, a Steam collection or a saved world, then add it, replace the Active mods or save it as a profile",
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_BOTTOM,
            onButtonClick: _ => OnImportClick()
        );
        btnExport = new MyGuiControlButton(
            text: new StringBuilder("Export"),
            toolTip: "Export the selected profile as a <Mods> XML list or Steam Workshop links, to the clipboard or a file, or to a Steam collection",
            onButtonClick: _ => OnExportClick()
        );
        PositionToRight(btnImport, btnExport);

        Controls.Add(btnUpdate);
        Controls.Add(btnLoad);
        Controls.Add(btnRename);
        Controls.Add(btnDelete);
        Controls.Add(btnImport);
        Controls.Add(btnExport);
        AddBarAbove(btnImport);

        // Table
        var area = GetAreaBetween(caption, btnImport, GuiSpacing * 2);

        profilesTable = new MyGuiControlTable
        {
            Size = area.Size,
            Position = area.Position,
            OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP,
            ColumnsCount = 2,
        };
        profilesTable.SetCustomColumnWidths(new[] { 0.4f, 0.6f });
        profilesTable.SetColumnName(0, new StringBuilder("Name"));
        profilesTable.SetColumnName(1, new StringBuilder("Mods"));
        profilesTable.ItemDoubleClicked += (_, _) => LoadSelected();
        profilesTable.ItemSelected += (_, _) => UpdateButtons();
        SetTableHeight(profilesTable, area.Size.Y);
        Controls.Add(profilesTable);

        foreach (var name in ProfileStorage.ListProfileNames())
            profilesTable.Add(CreateProfileRow(name));

        UpdateButtons();
    }

    private static MyGuiControlTable.Row CreateProfileRow(string name)
    {
        string desc;
        try
        {
            var count = ProfileStorage.Load(name).Count;
            desc = count == 1 ? "1 mod" : $"{count} mods";
        }
        catch (Exception e)
        {
            Log.Error($"Failed to read profile \"{name}\"", e);
            desc = "Unreadable file, see the game log";
        }

        var row = new MyGuiControlTable.Row(name);
        row.AddCell(new MyGuiControlTable.Cell(text: name, toolTip: name));
        row.AddCell(new MyGuiControlTable.Cell(text: desc, toolTip: desc));
        return row;
    }

    private void UpdateButtons()
    {
        var selected = SelectedName != null;
        var canUseModScreen = ModScreenAccess.Available && modsScreen != null;

        btnUpdate.Text = selected ? "Update" : "New";
        btnUpdate.SetToolTip(selected
            ? "Overwrite the selected profile with the current Active mods"
            : "Save the current Active mods as a new profile");
        btnUpdate.Enabled = canUseModScreen;
        btnLoad.Enabled = selected && canUseModScreen;
        btnRename.Enabled = selected;
        btnDelete.Enabled = selected;
        btnImport.Enabled = canUseModScreen;
        btnExport.Enabled = selected;
    }

    private void OnImportClick()
    {
        // A list saved as a profile shows up here; Add or Replace closes this dialog too.
        MyGuiSandbox.AddScreen(new ImportDialog(modsScreen,
            onApplied: () => CloseScreen(),
            onProfileSaved: () => RecreateControls(false)));
    }

    // Exports the selected profile's mods, in the profile's load order.
    private void OnExportClick()
    {
        var name = SelectedName;
        if (name == null)
            return;

        try
        {
            var mods = ProfileStorage.Load(name);
            if (mods.Count == 0)
            {
                ShowMessage("Nothing to Export", $"The profile \"{name}\" has no mods.");
                return;
            }

            MyGuiSandbox.AddScreen(new ExportDialog(name, mods));
        }
        catch (Exception e)
        {
            Log.Error($"Failed to read profile \"{name}\" for export", e);
            ShowMessage("Unreadable Profile", $"The profile \"{name}\" could not be read. See the game log.");
        }
    }

    private void LoadSelected()
    {
        var name = SelectedName;
        if (name == null || !btnLoad.Enabled)
            return;

        List<ModItem> mods;
        try
        {
            mods = ProfileStorage.Load(name);
        }
        catch (Exception e)
        {
            Log.Error($"Failed to read profile \"{name}\"", e);
            ShowMessage("Unreadable Profile", $"The profile \"{name}\" could not be read. See the game log.");
            return;
        }

        MyGuiSandbox.AddScreen(new ProfileModsDialog(name, mods, modsScreen,
            onApplied: () => CloseScreen(),
            onProfileChanged: () => RecreateControls(false)));
    }

    private void OnUpdateClick(MyGuiControlButton btn)
    {
        var name = SelectedName;

        if (name == null) // New profile
        {
            MyGuiSandbox.AddScreen(new TextInputDialog(
                "Profile Name",
                onComplete: CreateProfile,
                validate: ProfileStorage.ValidateName,
                maxLength: ProfileStorage.MaxNameLength
            ));
            return;
        }

        // Update profile
        if (!TrySave(name))
            return;

        var index = profilesTable.SelectedRowIndex ?? 0;
        var newRow = CreateProfileRow(name);
        profilesTable.Remove(profilesTable.SelectedRow);
        profilesTable.Insert(index, newRow);
        profilesTable.SelectedRow = newRow;
        UpdateButtons();
    }

    private void CreateProfile(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return;

        if (ProfileStorage.Exists(name))
        {
            ShowDuplicateWarning(name);
            return;
        }

        if (!TrySave(name))
            return;

        var row = CreateProfileRow(name);
        profilesTable.Add(row);
        profilesTable.SelectedRow = row;
        UpdateButtons();
    }

    private bool TrySave(string name)
    {
        try
        {
            var mods = ModScreenAccess.GetActiveMods(modsScreen);
            if (mods.Count == 0)
            {
                ShowMessage("Nothing to Save", "There are no Active mods to save.");
                return false;
            }

            ProfileStorage.Save(name, mods);
            Log.Info($"Saved profile \"{name}\" ({mods.Count} mods)");
            return true;
        }
        catch (Exception e)
        {
            Log.Error($"Failed to save profile \"{name}\"", e);
            ShowMessage("Save Failed", $"The profile \"{name}\" could not be saved. See the game log.");
            return false;
        }
    }

    private void OnRenameClick(MyGuiControlButton btn)
    {
        var row = profilesTable.SelectedRow;
        if (row?.UserData is not string oldName)
            return;

        MyGuiSandbox.AddScreen(new TextInputDialog(
            "Profile Name",
            oldName,
            onComplete: newName => Rename(oldName, newName),
            validate: ProfileStorage.ValidateName,
            maxLength: ProfileStorage.MaxNameLength
        ));
    }

    private void Rename(string oldName, string newName)
    {
        if (newName == oldName)
            return;

        var caseOnly = string.Equals(oldName, newName, StringComparison.OrdinalIgnoreCase);
        if (!caseOnly && ProfileStorage.Exists(newName))
        {
            ShowDuplicateWarning(newName);
            return;
        }

        try
        {
            ProfileStorage.Rename(oldName, newName);
            Log.Info($"Renamed profile \"{oldName}\" to \"{newName}\"");
        }
        catch (Exception e)
        {
            Log.Error($"Failed to rename profile \"{oldName}\" to \"{newName}\"", e);
            ShowMessage("Rename Failed", $"The profile \"{oldName}\" could not be renamed. See the game log.");
            return;
        }

        var index = profilesTable.SelectedRowIndex ?? 0;
        var newRow = CreateProfileRow(newName);
        profilesTable.Remove(profilesTable.SelectedRow);
        profilesTable.Insert(index, newRow);
        profilesTable.SelectedRow = newRow;
        UpdateButtons();
    }

    private void OnDeleteClick(MyGuiControlButton btn)
    {
        var row = profilesTable.SelectedRow;
        if (row?.UserData is not string name)
            return;

        MyGuiSandbox.AddScreen(MyGuiSandbox.CreateMessageBox(
            styleEnum: MyMessageBoxStyleEnum.Info,
            buttonType: MyMessageBoxButtonsType.YES_NO,
            messageCaption: new StringBuilder("Delete Profile"),
            messageText: new StringBuilder($"Are you sure you want to delete \"{name}\"?"),
            callback: result =>
            {
                if (result != MyGuiScreenMessageBox.ResultEnum.YES)
                    return;

                try
                {
                    ProfileStorage.Delete(name);
                    Log.Info($"Deleted profile \"{name}\"");
                }
                catch (Exception e)
                {
                    Log.Error($"Failed to delete profile \"{name}\"", e);
                    ShowMessage("Delete Failed", $"The profile \"{name}\" could not be deleted. See the game log.");
                    return;
                }

                profilesTable.Remove(row);
                profilesTable.SelectedRowIndex = null;
                UpdateButtons();
            }
        ));
    }

    private static void ShowDuplicateWarning(string name)
    {
        ShowMessage("Duplicate Profile", $"A profile called {name} already exists!\nPlease enter a different name.");
    }

    private static void ShowMessage(string caption, string message)
    {
        MyGuiSandbox.AddScreen(MyGuiSandbox.CreateMessageBox(
            messageText: new StringBuilder(message),
            messageCaption: new StringBuilder(caption)
        ));
    }
}
