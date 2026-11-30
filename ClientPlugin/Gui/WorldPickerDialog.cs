using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml.Linq;
using PolarsModProfiles.Profiles;
using Sandbox.Engine.Networking;
using Sandbox.Graphics.GUI;
using VRage.Utils;
using VRageMath;
using ModItem = VRage.Game.MyObjectBuilder_Checkpoint.ModItem;

namespace PolarsModProfiles.Gui;

// Lists the player's local saved worlds (the game's own MyLocalCache.GetAvailableWorldInfos)
// with their mod counts, and reads the chosen world's mod list from its Sandbox_config.sbc.
// Laid out like Pulsar's screens.
public class WorldPickerDialog : PulsarStyleScreen
{
    private const string ConfigFile = "Sandbox_config.sbc";

    private sealed class World
    {
        public string Name;
        public DateTime LastSaved;
        public List<ModItem> Mods;
    }

    private readonly Action<string, List<ModItem>> onPicked;
    private MyGuiControlTable worldsTable;
    private MyGuiControlButton btnImport;

    public WorldPickerDialog(Action<string, List<ModItem>> onPicked)
        : base(size: new Vector2(0.85f, 0.7f))
    {
        this.onPicked = onPicked;
    }

    public override string GetFriendlyName() => "PolarsModProfilesWorldPickerDialog";

    public override void RecreateControls(bool constructor)
    {
        base.RecreateControls(constructor);

        var caption = AddCaption("Import from World", captionScale: 1);
        AddBarBelow(caption);

        var bottomMid = new Vector2(0, m_size.Value.Y / 2);
        btnImport = new MyGuiControlButton(
            position: new Vector2(bottomMid.X - (GuiSpacing / 2), bottomMid.Y - GuiSpacing),
            text: new StringBuilder("Import"),
            toolTip: "Import the selected world's mods",
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_BOTTOM,
            onButtonClick: _ => ImportSelected()
        );
        var btnCancel = new MyGuiControlButton(text: new StringBuilder("Cancel"), onButtonClick: _ => CloseScreen());
        PositionToRight(btnImport, btnCancel);
        Controls.Add(btnImport);
        Controls.Add(btnCancel);
        AddBarAbove(btnImport);

        var area = GetAreaBetween(caption, btnImport, GuiSpacing * 2);
        worldsTable = new MyGuiControlTable
        {
            Size = area.Size,
            Position = area.Position,
            OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP,
            ColumnsCount = 3,
        };
        worldsTable.SetCustomColumnWidths(new[] { 0.55f, 0.3f, 0.15f });
        worldsTable.SetColumnName(0, new StringBuilder("World"));
        worldsTable.SetColumnName(1, new StringBuilder("Last saved"));
        worldsTable.SetColumnName(2, new StringBuilder("Mods"));
        worldsTable.ItemSelected += (_, _) => UpdateButtons();
        worldsTable.ItemDoubleClicked += (_, _) => ImportSelected();
        SetTableHeight(worldsTable, area.Size.Y);
        Controls.Add(worldsTable);

        foreach (var world in LoadWorlds())
        {
            var row = new MyGuiControlTable.Row(world);
            row.AddCell(new MyGuiControlTable.Cell(text: world.Name, toolTip: world.Name));
            row.AddCell(new MyGuiControlTable.Cell(world.LastSaved == default ? "" : world.LastSaved.ToString("yyyy-MM-dd HH:mm")));
            row.AddCell(new MyGuiControlTable.Cell(world.Mods.Count.ToString()));
            worldsTable.Add(row);
        }

        UpdateButtons();
    }

    private void UpdateButtons()
    {
        btnImport.Enabled = worldsTable.SelectedRow?.UserData is World;
    }

    private static List<World> LoadWorlds()
    {
        var worlds = new List<World>();
        try
        {
            foreach (var entry in MyLocalCache.GetAvailableWorldInfos(configOnly: true))
            {
                var configPath = Path.Combine(entry.Item1, ConfigFile);
                if (!File.Exists(configPath))
                    continue;

                List<ModItem> mods;
                try
                {
                    var root = XDocument.Load(configPath).Root;
                    mods = root == null ? new List<ModItem>() : ModListFormats.FromXml(root, configPath);
                }
                catch (Exception e)
                {
                    Log.Error($"Failed to read the mods of \"{configPath}\"", e);
                    continue;
                }

                worlds.Add(new World
                {
                    Name = entry.Item2?.SessionName ?? Path.GetFileName(entry.Item1),
                    LastSaved = entry.Item2?.LastSaveTime ?? default,
                    Mods = mods,
                });
            }
        }
        catch (Exception e)
        {
            Log.Error("Failed to list saved worlds", e);
        }

        worlds.Sort((a, b) => b.LastSaved.CompareTo(a.LastSaved));
        return worlds;
    }

    private void ImportSelected()
    {
        if (!(worldsTable.SelectedRow?.UserData is World world))
            return;

        if (world.Mods.Count == 0)
        {
            MyGuiSandbox.AddScreen(MyGuiSandbox.CreateMessageBox(
                messageText: new StringBuilder($"\"{world.Name}\" has no mods."),
                messageCaption: new StringBuilder("Nothing to Import")
            ));
            return;
        }

        onPicked(world.Name, ModListOps.Distinct(world.Mods));
    }
}
