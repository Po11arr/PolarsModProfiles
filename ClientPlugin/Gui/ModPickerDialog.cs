using System;
using System.Collections.Generic;
using System.Text;
using PolarsModProfiles.Profiles;
using Sandbox.Graphics.GUI;
using VRage.Utils;
using VRageMath;
using ModItem = VRage.Game.MyObjectBuilder_Checkpoint.ModItem;

namespace PolarsModProfiles.Gui;

// Picks mods from a list: Add Selected (or double-click), Add All, Cancel. Laid out like
// Pulsar's screens.
public class ModPickerDialog : PulsarStyleScreen
{
    private readonly string title;
    private readonly List<ModItem> candidates;
    private readonly Action<List<ModItem>> onPicked;
    private MyGuiControlTable table;

    public ModPickerDialog(string title, List<ModItem> candidates, Action<List<ModItem>> onPicked)
        : base(size: new Vector2(0.7f, 0.7f))
    {
        this.title = title;
        this.candidates = candidates;
        this.onPicked = onPicked;
    }

    public override string GetFriendlyName() => "PolarsModProfilesModPickerDialog";

    public override void RecreateControls(bool constructor)
    {
        base.RecreateControls(constructor);

        var caption = AddCaption(title, captionScale: 1);
        AddBarBelow(caption);

        var bottomMid = new Vector2(0, m_size.Value.Y / 2);
        var btnAllMods = new MyGuiControlButton(
            position: new Vector2(bottomMid.X, bottomMid.Y - GuiSpacing),
            text: new StringBuilder("Add All"),
            toolTip: "Add every mod in this list",
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM,
            onButtonClick: _ => Pick(new List<ModItem>(candidates))
        );
        var btnSelected = new MyGuiControlButton(
            text: new StringBuilder("Add Selected"),
            toolTip: "Add the selected mod. Double-click a mod does the same",
            onButtonClick: _ => PickSelected()
        );
        PositionToLeft(btnAllMods, btnSelected);
        var btnCancel = new MyGuiControlButton(text: new StringBuilder("Cancel"), onButtonClick: _ => CloseScreen());
        PositionToRight(btnAllMods, btnCancel);
        Controls.Add(btnSelected);
        Controls.Add(btnAllMods);
        Controls.Add(btnCancel);
        AddBarAbove(btnAllMods);

        var area = GetAreaBetween(caption, btnAllMods, GuiSpacing * 2);
        table = new MyGuiControlTable
        {
            Size = area.Size,
            Position = area.Position,
            OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP,
            ColumnsCount = 1,
        };
        table.SetCustomColumnWidths(new[] { 1f });
        table.SetColumnName(0, new StringBuilder("Active mods not in the profile"));
        table.ItemDoubleClicked += (_, _) => PickSelected();
        SetTableHeight(table, area.Size.Y);

        foreach (var mod in candidates)
        {
            var name = ModListOps.DisplayName(mod);
            var row = new MyGuiControlTable.Row(mod);
            row.AddCell(new MyGuiControlTable.Cell(text: name, toolTip: name));
            table.Add(row);
        }

        Controls.Add(table);
    }

    private void PickSelected()
    {
        if (table.SelectedRow?.UserData is ModItem mod)
            Pick(new List<ModItem> { mod });
    }

    private void Pick(List<ModItem> picked)
    {
        CloseScreen();
        onPicked(picked);
    }
}
