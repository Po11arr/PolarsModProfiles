using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PolarsModProfiles.Profiles;
using PolarsModProfiles.Steam;
using Sandbox.Game.Screens;
using Sandbox.Graphics.GUI;
using VRage;
using VRage.Utils;
using VRageMath;
using ModItem = VRage.Game.MyObjectBuilder_Checkpoint.ModItem;

namespace PolarsModProfiles.Gui;

// Imports a mod list from the clipboard or from a file in the plugin's Exports folder,
// then shows it in ProfileModsDialog (Add, Replace, Save as profile). Laid out like
// Pulsar's screens.
public class ImportDialog : PulsarStyleScreen
{
    private readonly MyGuiScreenMods modsScreen;
    private readonly Action onApplied;      // the list was added to or replaced the Active mods
    private readonly Action onProfileSaved; // the list was saved as a profile
    private MyGuiControlTable filesTable;
    private MyGuiControlButton btnLoadFile;

    public ImportDialog(MyGuiScreenMods modsScreen, Action onApplied = null, Action onProfileSaved = null)
        : base(size: new Vector2(0.85f, 0.6f))
    {
        this.modsScreen = modsScreen;
        this.onApplied = onApplied;
        this.onProfileSaved = onProfileSaved;
    }

    public override string GetFriendlyName() => "PolarsModProfilesImportDialog";

    public override void RecreateControls(bool constructor)
    {
        base.RecreateControls(constructor);

        // Top
        var caption = AddCaption("Import", captionScale: 1);
        AddBarBelow(caption);

        // Bottom: Clipboard, Collection, World, Cancel; Load File centred above them
        var bottomMid = new Vector2(0, m_size.Value.Y / 2);
        var btnCollection = new MyGuiControlButton(
            position: new Vector2(bottomMid.X - (GuiSpacing / 2), bottomMid.Y - GuiSpacing),
            text: new StringBuilder("Collection"),
            toolTip: "Import the mods of a Steam collection (yours or anyone's public or unlisted one). Read only",
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_BOTTOM,
            onButtonClick: _ => ImportCollection()
        );

        var btnClipboard = new MyGuiControlButton(
            text: new StringBuilder("Clipboard"),
            toolTip: "Import from the clipboard: a <Mods> list (or a whole Sandbox_config.sbc), Steam Workshop links or mod IDs",
            onButtonClick: _ => ImportClipboard()
        );
        PositionToLeft(btnCollection, btnClipboard);

        var btnWorld = new MyGuiControlButton(
            text: new StringBuilder("World"),
            toolTip: "Import the mods of one of your saved worlds",
            onButtonClick: _ => MyGuiSandbox.AddScreen(new WorldPickerDialog(
                (name, mods) => ShowList($"Imported: {name}", mods, $"world \"{name}\"")))
        );
        PositionToRight(btnCollection, btnWorld);

        var btnCancel = new MyGuiControlButton(text: new StringBuilder("Cancel"), onButtonClick: _ => CloseScreen());
        PositionToRight(btnWorld, btnCancel);

        btnLoadFile = new MyGuiControlButton(
            position: new Vector2(0, GetCoordTopLeftFromAligned(btnCollection).Y - GuiSpacing),
            text: new StringBuilder("Load File"),
            toolTip: "Import the selected file. Files are read from:\n" + ProfileStorage.ExportsFolder,
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM,
            onButtonClick: _ => ImportSelectedFile()
        );

        Controls.Add(btnClipboard);
        Controls.Add(btnCollection);
        Controls.Add(btnWorld);
        Controls.Add(btnCancel);
        Controls.Add(btnLoadFile);
        AddBarAbove(btnLoadFile);

        // Table of export files
        var area = GetAreaBetween(caption, btnLoadFile, GuiSpacing * 2);

        filesTable = new MyGuiControlTable
        {
            Size = area.Size,
            Position = area.Position,
            OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP,
            ColumnsCount = 2,
        };
        filesTable.SetCustomColumnWidths(new[] { 0.65f, 0.35f });
        filesTable.SetColumnName(0, new StringBuilder("File"));
        filesTable.SetColumnName(1, new StringBuilder("Modified"));
        filesTable.ItemSelected += (_, _) => UpdateButtons();
        filesTable.ItemDoubleClicked += (_, _) => ImportSelectedFile();
        SetTableHeight(filesTable, area.Size.Y);
        Controls.Add(filesTable);

        foreach (var file in ProfileStorage.ListExportFiles())
        {
            var row = new MyGuiControlTable.Row(file.FullName);
            row.AddCell(new MyGuiControlTable.Cell(text: file.Name, toolTip: file.FullName));
            row.AddCell(new MyGuiControlTable.Cell(file.LastWriteTime.ToString("yyyy-MM-dd HH:mm")));
            filesTable.Add(row);
        }

        UpdateButtons();
    }

    private void UpdateButtons()
    {
        btnLoadFile.Enabled = filesTable.SelectedRow?.UserData is string;
    }

    private void ImportClipboard()
    {
        string text;
        try
        {
            text = MyVRage.Platform.System.Clipboard;
        }
        catch (Exception e)
        {
            Log.Error("Failed to read the clipboard", e);
            ShowMessage("Import Failed", "The clipboard could not be read. See the game log.");
            return;
        }

        ShowImported(text, "Clipboard");
    }

    private void ImportSelectedFile()
    {
        if (!(filesTable.SelectedRow?.UserData is string path))
            return;

        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception e)
        {
            Log.Error($"Failed to read \"{path}\"", e);
            ShowMessage("Import Failed", $"\"{Path.GetFileName(path)}\" could not be read. See the game log.");
            return;
        }

        ShowImported(text, Path.GetFileName(path));
    }

    private void ShowImported(string text, string source)
    {
        List<ModItem> mods;
        try
        {
            mods = ModListFormats.Parse(text, source, out var error);
            if (mods == null)
            {
                ShowMessage("Nothing to Import", error);
                return;
            }
        }
        catch (Exception e)
        {
            Log.Error($"Failed to import from {source}", e);
            ShowMessage("Import Failed", "The mod list could not be read. See the game log.");
            return;
        }

        ShowList($"Imported: {source}", mods, source);
    }

    private void ShowList(string title, List<ModItem> mods, string source)
    {
        Log.Info($"Imported {mods.Count} mods from {source}");
        MyGuiSandbox.AddScreen(new ProfileModsDialog(
            title,
            mods,
            modsScreen,
            onApplied: () =>
            {
                CloseScreen();
                onApplied?.Invoke();
            },
            imported: true,
            onProfileChanged: onProfileSaved
        ));
    }

    private void ImportCollection()
    {
        var steamError = SteamCollections.CheckSteam();
        if (steamError != null)
        {
            ShowMessage("Steam Not Available", steamError);
            return;
        }

        MyGuiSandbox.AddScreen(new TextInputDialog(
            "Collection Link",
            onComplete: link =>
            {
                if (!SteamCollections.TryParseId(link, out var collectionId) || SteamCollections.Busy)
                    return;

                SteamCollections.ReadCollection(collectionId, (result, error) =>
                {
                    if (error != null)
                    {
                        ShowMessage("Import Failed", error);
                        return;
                    }

                    var leftOut = result.NotMods + result.Unavailable;
                    if (result.Mods.Count == 0)
                    {
                        ShowMessage("Nothing to Import", "The collection has no mods." + (leftOut > 0 ? $" {leftOut} other items were left out." : ""));
                        return;
                    }

                    var mods = new List<ModItem>(result.Mods.Count);
                    foreach (var (id, title) in result.Mods)
                        mods.Add(new ModItem(null, id, "Steam", title));

                    ShowList($"Imported: collection {collectionId}", ModListOps.Distinct(mods), $"Steam collection {collectionId}");
                    if (leftOut > 0)
                        ShowMessage("Some Items Left Out",
                            $"{result.NotMods} items are not mods (blueprints, worlds, scripts or collections) and {result.Unavailable} are unavailable. They were left out.");
                });
            },
            validate: link => SteamCollections.TryParseId(link, out _) ? null : "Paste a Steam collection link, or its ID.",
            maxLength: 200,
            errorCaption: "Invalid Link"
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
