// Ported from Pulsar's PluginScreen (github.com/SpaceGT/Pulsar, Legacy/Screens/PluginScreen.cs,
// MIT licence, copyright SpaceGT), so this plugin's screens look and behave like Pulsar's own.
// Only the helpers this plugin uses are kept.

using System;
using Sandbox;
using Sandbox.Graphics.GUI;
using VRage.Utils;
using VRageMath;

namespace PolarsModProfiles.Gui;

public abstract class PulsarStyleScreen : MyGuiScreenBase
{
    public const float GuiSpacing = 0.0175f;

    protected PulsarStyleScreen(Vector2? position = null, Vector2? size = null)
        : base(
            position ?? new Vector2(0.5f),
            MyGuiConstants.SCREEN_BACKGROUND_COLOR,
            size ?? new Vector2(0.5f),
            backgroundTransition: MySandboxGame.Config.UIBkOpacity,
            guiTransition: MySandboxGame.Config.UIOpacity
        )
    {
        EnabledBackgroundFade = true;
        m_closeOnEsc = true;
        m_drawEvenWithoutFocus = true;
        CanHideOthers = true;
        CanBeHidden = true;
        CloseButtonEnabled = true;
    }

    public override void LoadContent()
    {
        base.LoadContent();
        try
        {
            RecreateControls(true);
        }
        catch (Exception e)
        {
            Fail("build", e);
        }
    }

    // Every button, table and text box of this plugin's screens is handled from here (button
    // clicks, double-clicks, Enter), so an error in any of them is logged and closes this
    // screen instead of reaching the game.
    public override void HandleInput(bool receivedFocusInThisUpdate)
    {
        try
        {
            base.HandleInput(receivedFocusInThisUpdate);
        }
        catch (Exception e)
        {
            Fail("handle input in", e);
        }
    }

    private void Fail(string action, Exception e)
    {
        Log.Error($"Failed to {action} the screen {GetFriendlyName()}, it is closed", e);
        try
        {
            CloseScreen();
        }
        catch (Exception closeError)
        {
            Log.Error("Failed to close the screen after the error", closeError);
        }
    }

    protected RectangleF GetAreaBetween(
        MyGuiControlBase top,
        MyGuiControlBase bottom,
        float verticalSpacing = GuiSpacing,
        float horizontalSpacing = GuiSpacing
    )
    {
        var halfSize = m_size.Value / 2;

        var topPosY = GetCoordTopLeftFromAligned(top).Y;
        var topPos = new Vector2(horizontalSpacing - halfSize.X, topPosY + top.Size.Y + verticalSpacing);

        var bottomPosY = GetCoordTopLeftFromAligned(bottom).Y;
        var bottomPos = new Vector2(halfSize.X - horizontalSpacing, bottomPosY - verticalSpacing);

        var size = bottomPos - topPos;
        size.X = Math.Abs(size.X);
        size.Y = Math.Abs(size.Y);

        return new RectangleF(topPos, size);
    }

    protected void AddBarBelow(MyGuiControlBase control, float barWidth = 0.8f, float spacing = GuiSpacing)
    {
        var bar = new MyGuiControlSeparatorList();
        barWidth *= m_size.Value.X;
        var controlTop = GetCoordTopLeftFromAligned(control).Y;
        bar.AddHorizontal(new Vector2(barWidth * -0.5f, controlTop + spacing + control.Size.Y), barWidth);
        Controls.Add(bar);
    }

    protected void AddBarAbove(MyGuiControlBase control, float barWidth = 0.8f, float spacing = GuiSpacing)
    {
        var bar = new MyGuiControlSeparatorList();
        barWidth *= m_size.Value.X;
        var controlTop = GetCoordTopLeftFromAligned(control).Y;
        bar.AddHorizontal(new Vector2(barWidth * -0.5f, controlTop - spacing), barWidth);
        Controls.Add(bar);
    }

    protected static Vector2 GetCoordTopLeftFromAligned(MyGuiControlBase control)
    {
        return MyUtils.GetCoordTopLeftFromAligned(control.Position, control.Size, control.OriginAlign);
    }

    // Positions newControl to the right of currentControl, vertically centred on it.
    protected static void PositionToRight(MyGuiControlBase currentControl, MyGuiControlBase newControl, float spacing = GuiSpacing)
    {
        var currentTopLeft = GetCoordTopLeftFromAligned(currentControl);
        currentTopLeft.X += currentControl.Size.X + spacing;
        currentTopLeft.Y += currentControl.Size.Y / 2;
        newControl.OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER;
        newControl.Position = currentTopLeft;
    }

    // Positions newControl to the left of currentControl, vertically centred on it.
    protected static void PositionToLeft(MyGuiControlBase currentControl, MyGuiControlBase newControl, float spacing = GuiSpacing)
    {
        var currentTopLeft = GetCoordTopLeftFromAligned(currentControl);
        currentTopLeft.X -= spacing;
        currentTopLeft.Y += currentControl.Size.Y / 2;
        newControl.OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_CENTER;
        newControl.Position = currentTopLeft;
    }

    protected static void SetTableHeight(MyGuiControlTable table, float height)
    {
        var numRows = height / table.RowHeight;
        table.VisibleRowsCount = Math.Max((int)numRows - 1, 1);
    }
}
