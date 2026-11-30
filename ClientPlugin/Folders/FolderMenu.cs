using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using PolarsModProfiles.Gui;
using PolarsModProfiles.Profiles;
using Sandbox.Game.Screens;
using Sandbox.Graphics.GUI;
using ModItem = VRage.Game.MyObjectBuilder_Checkpoint.ModItem;

namespace PolarsModProfiles.Folders;

// Folder entries of the mod screen's right-click menu, and the New Folder button. Each list
// (Available mods, Active mods) has its own folders.
internal static class FolderMenu
{
    private static readonly AccessTools.FieldRef<MyGuiScreenMods, MyGuiControlTable> SelectedTable =
        AccessTools.FieldRefAccess<MyGuiScreenMods, MyGuiControlTable>("m_selectedTable");

    private static readonly AccessTools.FieldRef<MyGuiScreenMods, MyGuiControlTable> ActiveTable =
        AccessTools.FieldRefAccess<MyGuiScreenMods, MyGuiControlTable>("m_modsTableEnabled");

    // Right-click on a mod.
    // Available mods: add to or remove from each folder (a mod can be in several).
    // Active mods: move to a folder (a mod is in one), or remove it from its folder.
    public static void AddModItems(MyGuiControlContextMenu menu, MyGuiScreenMods screen, ModItem mod, bool isActive)
    {
        var list = FolderStorage.ListOf(isActive);
        var key = ModListOps.KeyOf(mod);
        var inAny = false;
        foreach (var folder in list.Folders)
        {
            var target = folder;
            var holds = folder.Mods.ContainsKey(key);
            inAny |= holds;

            if (isActive)
            {
                if (!holds)
                    menu.AddItem(new StringBuilder($"Move to {folder.Name}"), "", "",
                        (Action)(() => Change(screen, () => FolderStorage.Add(list, target, mod))));
            }
            else if (holds)
            {
                menu.AddItem(new StringBuilder($"Remove from {folder.Name}"), "", "",
                    (Action)(() => Change(screen, () => FolderStorage.Remove(target, mod))));
            }
            else
            {
                menu.AddItem(new StringBuilder($"Add to {folder.Name}"), "", "",
                    (Action)(() => Change(screen, () => FolderStorage.Add(list, target, mod))));
            }
        }

        if (isActive && inAny)
            menu.AddItem(new StringBuilder("Remove from folder"), "", "",
                (Action)(() => Change(screen, () => FolderStorage.RemoveFromAll(list, mod))));

        menu.AddItem(new StringBuilder("New folder..."), "", "", (Action)(() => MyGuiSandbox.AddScreen(new TextInputDialog(
            "Folder Name",
            onComplete: name => Change(screen, () => FolderStorage.Add(list, FolderStorage.Create(list, name), mod)),
            validate: name => FolderStorage.ValidateName(list, name),
            maxLength: FolderStorage.MaxNameLength
        ))));
    }

    // Right-click on a folder header: rename, save as profile or delete it. Unsorted has no options.
    public static bool AddHeaderItems(MyGuiControlContextMenu menu, MyGuiScreenMods screen, FolderHeader header, bool isActive)
    {
        var folder = header.Folder;
        if (folder == null)
            return false;

        var list = FolderStorage.ListOf(isActive);

        menu.AddItem(new StringBuilder("Rename folder"), "", "", (Action)(() => MyGuiSandbox.AddScreen(new TextInputDialog(
            "Folder Name",
            folder.Name,
            onComplete: name => Change(screen, () => FolderStorage.Rename(folder, name)),
            validate: name => FolderStorage.ValidateName(list, name, folder.Name),
            maxLength: FolderStorage.MaxNameLength
        ))));

        menu.AddItem(new StringBuilder("Save as profile"), "", "", (Action)(() => SaveAsProfile(screen, folder, isActive)));

        menu.AddItem(new StringBuilder("Delete folder"), "", "", (Action)(() => MyGuiSandbox.AddScreen(MyGuiSandbox.CreateMessageBox(
            styleEnum: MyMessageBoxStyleEnum.Info,
            buttonType: MyMessageBoxButtonsType.YES_NO,
            messageCaption: new StringBuilder("Delete Folder"),
            messageText: new StringBuilder($"Are you sure you want to delete the folder \"{folder.Name}\" from {list.ListName}?\nIts mods are not removed; mods in no other folder go to Unsorted."),
            callback: result =>
            {
                if (result == MyGuiScreenMessageBox.ResultEnum.YES)
                    Change(screen, () => FolderStorage.Delete(list, folder));
            }
        ))));

        return true;
    }

    // Saves a folder's mods as a profile with the folder's name.
    // Active mods: the folder's mods that are active, in the current load order.
    // Available mods: those that are active first, in the load order, then the rest in the
    // order they were added to the folder.
    private static void SaveAsProfile(MyGuiScreenMods screen, FolderStorage.Folder folder, bool isActive)
    {
        var mods = new List<ModItem>();
        var added = new HashSet<string>(StringComparer.Ordinal);
        if (ModScreen.ModScreenAccess.Available)
        {
            foreach (var mod in ModScreen.ModScreenAccess.GetActiveMods(screen))
            {
                var key = ModListOps.KeyOf(mod);
                if (folder.Mods.ContainsKey(key) && added.Add(key))
                    mods.Add(mod);
            }
        }

        if (!isActive)
            foreach (var pair in folder.Mods)
                if (added.Add(pair.Key))
                    mods.Add(pair.Value);

        if (mods.Count == 0)
        {
            Message("Nothing to Save", isActive
                ? $"The folder \"{folder.Name}\" has no Active mods."
                : $"The folder \"{folder.Name}\" has no mods.");
            return;
        }

        var nameError = ProfileStorage.ValidateName(folder.Name);
        if (nameError != null)
        {
            Message("Invalid Name", $"\"{folder.Name}\" cannot be a profile name: {nameError}");
            return;
        }

        void Save()
        {
            try
            {
                ProfileStorage.Save(folder.Name, mods);
                Log.Info($"Saved folder \"{folder.Name}\" as a profile ({mods.Count} mods)");
                Message("Profile Saved", $"Saved {mods.Count} mods as the profile \"{folder.Name}\".");
            }
            catch (Exception e)
            {
                Log.Error($"Failed to save folder \"{folder.Name}\" as a profile", e);
                Message("Save Failed", $"The profile \"{folder.Name}\" could not be saved. See the game log.");
            }
        }

        if (!ProfileStorage.Exists(folder.Name))
        {
            Save();
            return;
        }

        MyGuiSandbox.AddScreen(MyGuiSandbox.CreateMessageBox(
            styleEnum: MyMessageBoxStyleEnum.Info,
            buttonType: MyMessageBoxButtonsType.YES_NO,
            messageCaption: new StringBuilder("Overwrite Profile"),
            messageText: new StringBuilder($"A profile called \"{folder.Name}\" already exists. Overwrite it with this folder's mods?"),
            callback: result =>
            {
                if (result == MyGuiScreenMessageBox.ResultEnum.YES)
                    Save();
            }
        ));
    }

    private static void Message(string caption, string text)
    {
        MyGuiSandbox.AddScreen(MyGuiSandbox.CreateMessageBox(
            messageText: new StringBuilder(text),
            messageCaption: new StringBuilder(caption)
        ));
    }

    // The New Folder button: a folder in the list that has the selection. With nothing
    // selected, asks which list.
    public static void NewFolder(MyGuiScreenMods screen)
    {
        var selected = SelectedTable(screen);
        if (selected != null)
        {
            NewFolder(screen, FolderStorage.ListOf(selected == ActiveTable(screen)));
            return;
        }

        MyGuiSandbox.AddScreen(MyGuiSandbox.CreateMessageBox(
            styleEnum: MyMessageBoxStyleEnum.Info,
            buttonType: MyMessageBoxButtonsType.YES_NO_CANCEL,
            messageCaption: new StringBuilder("New Folder"),
            messageText: new StringBuilder("Which list should the new folder be in?"),
            yesButtonText: MyCommonTexts.ScreenMods_AvailableMods,
            noButtonText: MyCommonTexts.ScreenMods_ActiveMods,
            callback: result =>
            {
                if (result == MyGuiScreenMessageBox.ResultEnum.YES)
                    NewFolder(screen, FolderStorage.Available);
                else if (result == MyGuiScreenMessageBox.ResultEnum.NO)
                    NewFolder(screen, FolderStorage.Active);
            }
        ));
    }

    private static void NewFolder(MyGuiScreenMods screen, FolderStorage.FolderList list)
    {
        MyGuiSandbox.AddScreen(new TextInputDialog(
            $"New Folder in {list.ListName}",
            onComplete: name => Change(screen, () => FolderStorage.Create(list, name)),
            validate: name => FolderStorage.ValidateName(list, name),
            maxLength: FolderStorage.MaxNameLength
        ));
    }

    public static void Change(MyGuiScreenMods screen, Action change)
    {
        try
        {
            change();
            ModScreenFolders.RenderBoth(screen);
        }
        catch (Exception e)
        {
            ModScreenFolders.Disable(e);
        }
    }
}
