// Ported from Pulsar's TextInputDialog (github.com/SpaceGT/Pulsar, Legacy/Screens/TextInputDialog.cs,
// MIT licence, copyright SpaceGT). Added: an optional validator that explains why a name is
// rejected, so a profile name is always a usable file name.

using System;
using System.Text;
using Sandbox.Graphics.GUI;
using VRage.Utils;
using VRageMath;

namespace PolarsModProfiles.Gui;

public class TextInputDialog : PulsarStyleScreen
{
    private readonly string title;
    private readonly Action<string> onComplete;
    private readonly Func<string, string> validate;
    private readonly int maxLength;
    private readonly string errorCaption;
    private string text;
    private MyGuiControlTextbox textbox;

    public TextInputDialog(
        string title,
        string defaultText = null,
        Action<string> onComplete = null,
        Func<string, string> validate = null,
        int maxLength = 512,
        string errorCaption = "Invalid Name"
    )
        : base(size: new Vector2(0.45f, 0.25f))
    {
        this.title = title;
        text = defaultText;
        this.onComplete = onComplete;
        this.validate = validate;
        this.maxLength = maxLength;
        this.errorCaption = errorCaption;
        m_onEnterCallback = Submit;
    }

    public override string GetFriendlyName() => "PolarsModProfilesTextInputDialog";

    public override void RecreateControls(bool constructor)
    {
        base.RecreateControls(constructor);

        AddCaption(title);

        var bottomMid = new Vector2(0, m_size.Value.Y / 2);
        var btnApply = new MyGuiControlButton(
            position: bottomMid - GuiSpacing,
            text: new StringBuilder("Ok"),
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_BOTTOM,
            onButtonClick: _ => Submit()
        );
        var btnCancel = new MyGuiControlButton(
            text: new StringBuilder("Cancel"),
            onButtonClick: _ => CloseScreen()
        );
        PositionToRight(btnApply, btnCancel, GuiSpacing * 2);
        Controls.Add(btnApply);
        Controls.Add(btnCancel);

        textbox = new MyGuiControlTextbox(defaultText: text, maxLength: maxLength);
        textbox.TextChanged += box => text = box.Text;
        Controls.Add(textbox);
        textbox.SelectAll();
        FocusedControl = textbox;
    }

    private void Submit()
    {
        var value = text ?? "";
        var error = validate?.Invoke(value);
        if (error != null)
        {
            MyGuiSandbox.AddScreen(MyGuiSandbox.CreateMessageBox(
                messageText: new StringBuilder(error),
                messageCaption: new StringBuilder(errorCaption)
            ));
            return;
        }

        if (!string.IsNullOrWhiteSpace(value))
            onComplete?.Invoke(value);
        CloseScreen();
    }
}
