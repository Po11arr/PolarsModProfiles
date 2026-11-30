using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PolarsModProfiles.Profiles;
using Sandbox.Graphics.GUI;
using VRage;
using VRage.Utils;
using VRageMath;
using ModItem = VRage.Game.MyObjectBuilder_Checkpoint.ModItem;

namespace PolarsModProfiles.Gui;

// Exports a mod list as a <Mods> XML list or as Steam Workshop links, to the clipboard or
// to a file in the plugin's Exports folder. Laid out like Pulsar's screens.
public class ExportDialog : PulsarStyleScreen
{
    private readonly List<ModItem> mods;
    private readonly string profileName;

    public ExportDialog(string profileName, List<ModItem> mods)
        : base(size: new Vector2(0.85f, 0.44f))
    {
        this.mods = mods;
        this.profileName = profileName;
    }

    public override string GetFriendlyName() => "PolarsModProfilesExportDialog";

    public override void RecreateControls(bool constructor)
    {
        base.RecreateControls(constructor);

        // Top
        var caption = AddCaption("Export Profile", captionScale: 1);
        AddBarBelow(caption);

        // Bottom: Copy XML, Save XML, Copy Links, Save Links
        var bottomMid = new Vector2(0, m_size.Value.Y / 2);
        var btnSaveXml = new MyGuiControlButton(
            position: new Vector2(bottomMid.X - (GuiSpacing / 2), bottomMid.Y - GuiSpacing),
            text: new StringBuilder("Save XML"),
            toolTip: "Save the <Mods> list to a file in the Exports folder",
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_BOTTOM,
            onButtonClick: _ => SaveToFile(".xml")
        );

        var btnCopyXml = new MyGuiControlButton(
            text: new StringBuilder("Copy XML"),
            toolTip: "Copy the <Mods> list to the clipboard. It can be pasted into a world's Sandbox_config.sbc",
            onButtonClick: _ => CopyToClipboard(xml: true)
        );
        PositionToLeft(btnSaveXml, btnCopyXml);

        var btnCopyLinks = new MyGuiControlButton(
            text: new StringBuilder("Copy Links"),
            toolTip: "Copy one Steam Workshop link per mod to the clipboard",
            onButtonClick: _ => CopyToClipboard(xml: false)
        );
        PositionToRight(btnSaveXml, btnCopyLinks);

        var btnSaveLinks = new MyGuiControlButton(
            text: new StringBuilder("Save Links"),
            toolTip: "Save one Steam Workshop link per mod to a text file in the Exports folder",
            onButtonClick: _ => SaveToFile(".txt")
        );
        PositionToRight(btnCopyLinks, btnSaveLinks);

        // Above them: Steam Collection
        var btnSteam = new MyGuiControlButton(
            position: new Vector2(0, GetCoordTopLeftFromAligned(btnSaveXml).Y - GuiSpacing),
            text: new StringBuilder("Steam Collection"),
            toolTip: "Add the Steam Workshop mods to one of your Steam collections",
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM,
            onButtonClick: _ => MyGuiSandbox.AddScreen(new SteamCollectionDialog(mods, profileName))
        );

        Controls.Add(btnCopyXml);
        Controls.Add(btnSaveXml);
        Controls.Add(btnCopyLinks);
        Controls.Add(btnSaveLinks);
        Controls.Add(btnSteam);
        AddBarAbove(btnSteam);

        // Middle
        var area = GetAreaBetween(caption, btnSteam, GuiSpacing * 2);
        var info = new MyGuiControlMultilineText(
            position: area.Position,
            size: area.Size,
            textAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER,
            textBoxAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER,
            drawScrollbarV: false,
            drawScrollbarH: false,
            contents: new StringBuilder(
                $"{CountText(mods.Count)} in the profile \"{profileName}\".\n" +
                "XML keeps every mod and the load order. Links cover Steam Workshop mods only."
            )
        )
        {
            OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP,
        };
        Controls.Add(info);
    }

    private static string CountText(int count) => count == 1 ? "1 mod" : $"{count} mods";

    private string Format(bool xml, out int skipped)
    {
        skipped = 0;
        return xml ? ModListFormats.ToXml(mods) : ModListFormats.ToLinks(mods, out skipped);
    }

    private void CopyToClipboard(bool xml)
    {
        try
        {
            MyVRage.Platform.System.Clipboard = Format(xml, out var skipped);
            Log.Info($"Copied {mods.Count} mods to the clipboard as {(xml ? "XML" : "links")}");
            ShowMessage("Copied", $"Copied {CountText(mods.Count)} to the clipboard.{SkippedNote(skipped)}");
        }
        catch (Exception e)
        {
            Log.Error("Failed to copy to the clipboard", e);
            ShowMessage("Copy Failed", "The mod list could not be copied to the clipboard. See the game log.");
        }
    }

    private void SaveToFile(string extension)
    {
        var defaultName = profileName;
        MyGuiSandbox.AddScreen(new TextInputDialog(
            "File Name",
            defaultName,
            onComplete: name => ConfirmAndWrite(name + extension, extension == ".xml"),
            validate: ProfileStorage.ValidateName,
            maxLength: ProfileStorage.MaxNameLength
        ));
    }

    private void ConfirmAndWrite(string fileName, bool xml)
    {
        if (!File.Exists(ProfileStorage.ExportPath(fileName)))
        {
            Write(fileName, xml);
            return;
        }

        MyGuiSandbox.AddScreen(MyGuiSandbox.CreateMessageBox(
            styleEnum: MyMessageBoxStyleEnum.Info,
            buttonType: MyMessageBoxButtonsType.YES_NO,
            messageCaption: new StringBuilder("Overwrite File"),
            messageText: new StringBuilder($"\"{fileName}\" already exists. Overwrite it?"),
            callback: result =>
            {
                if (result == MyGuiScreenMessageBox.ResultEnum.YES)
                    Write(fileName, xml);
            }
        ));
    }

    private void Write(string fileName, bool xml)
    {
        try
        {
            ProfileStorage.WriteExport(fileName, Format(xml, out var skipped));
            Log.Info($"Exported {mods.Count} mods to \"{fileName}\"");
            ShowMessage("Saved", $"Saved {CountText(mods.Count)} to:\n{ProfileStorage.ExportPath(fileName)}{SkippedNote(skipped)}");
        }
        catch (Exception e)
        {
            Log.Error($"Failed to export to \"{fileName}\"", e);
            ShowMessage("Save Failed", $"\"{fileName}\" could not be saved. See the game log.");
        }
    }

    private static string SkippedNote(int skipped) =>
        skipped == 0 ? "" : $"\n\n{CountText(skipped)} without a Steam Workshop link (local or mod.io) are listed as comments only.";

    private static void ShowMessage(string caption, string message)
    {
        MyGuiSandbox.AddScreen(MyGuiSandbox.CreateMessageBox(
            styleEnum: MyMessageBoxStyleEnum.Info,
            messageText: new StringBuilder(message),
            messageCaption: new StringBuilder(caption)
        ));
    }
}
