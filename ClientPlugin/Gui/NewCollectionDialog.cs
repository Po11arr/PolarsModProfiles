using System;
using System.Text;
using Sandbox.Graphics.GUI;
using Steamworks;
using VRage.Utils;
using VRageMath;

namespace PolarsModProfiles.Gui;

// Asks for a new Steam collection's title and visibility. Laid out like Pulsar's
// TextInputDialog, with a visibility list under the text box.
public class NewCollectionDialog : PulsarStyleScreen
{
    private const int MaxTitleLength = 128;

    private readonly Action<string, ERemoteStoragePublishedFileVisibility> onComplete;
    private MyGuiControlTextbox titleBox;
    private MyGuiControlCombobox visibilityBox;
    private readonly string defaultTitle;

    public NewCollectionDialog(string defaultTitle, Action<string, ERemoteStoragePublishedFileVisibility> onComplete)
        : base(size: new Vector2(0.45f, 0.36f))
    {
        this.onComplete = onComplete;
        this.defaultTitle = defaultTitle;
        m_onEnterCallback = Submit;
    }

    public override string GetFriendlyName() => "PolarsModProfilesNewCollectionDialog";

    public override void RecreateControls(bool constructor)
    {
        base.RecreateControls(constructor);

        AddCaption("New Steam Collection");

        var bottomMid = new Vector2(0, m_size.Value.Y / 2);
        var btnCreate = new MyGuiControlButton(
            position: bottomMid - GuiSpacing,
            text: new StringBuilder("Create"),
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_BOTTOM,
            onButtonClick: _ => Submit()
        );
        var btnCancel = new MyGuiControlButton(
            text: new StringBuilder("Cancel"),
            onButtonClick: _ => CloseScreen()
        );
        PositionToRight(btnCreate, btnCancel, GuiSpacing * 2);
        Controls.Add(btnCreate);
        Controls.Add(btnCancel);

        titleBox = new MyGuiControlTextbox(position: new Vector2(0, -0.04f), maxLength: MaxTitleLength);
        titleBox.SetToolTip("Title of the new collection");
        if (!string.IsNullOrEmpty(defaultTitle))
            titleBox.SetText(new StringBuilder(defaultTitle.Length > MaxTitleLength ? defaultTitle.Substring(0, MaxTitleLength) : defaultTitle));
        Controls.Add(titleBox);
        FocusedControl = titleBox;

        visibilityBox = new MyGuiControlCombobox(
            position: new Vector2(0, 0.03f),
            size: new Vector2(titleBox.Size.X, 0.04f),
            toolTip: "Who can see the collection. Unlisted: anyone with the link"
        );
        visibilityBox.AddItem((long)ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityPublic, "Public", sort: false);
        visibilityBox.AddItem((long)ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityUnlisted, "Unlisted", sort: false);
        visibilityBox.AddItem((long)ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityFriendsOnly, "Friends only", sort: false);
        visibilityBox.AddItem((long)ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityPrivate, "Private", sort: false);
        visibilityBox.SelectItemByKey((long)ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityUnlisted);
        Controls.Add(visibilityBox);
    }

    private void Submit()
    {
        var title = titleBox.Text?.Trim() ?? "";
        if (title.Length == 0)
        {
            MyGuiSandbox.AddScreen(MyGuiSandbox.CreateMessageBox(
                messageText: new StringBuilder("Enter a title for the collection."),
                messageCaption: new StringBuilder("No Title")
            ));
            return;
        }

        var visibility = (ERemoteStoragePublishedFileVisibility)visibilityBox.GetSelectedKey();
        CloseScreen();
        onComplete(title, visibility);
    }
}
