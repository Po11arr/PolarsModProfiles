using System;
using System.Collections.Generic;
using System.Text;
using PolarsModProfiles.Profiles;
using PolarsModProfiles.Steam;
using Sandbox.Graphics.GUI;
using Steamworks;
using VRage.Utils;
using VRageMath;
using ModItem = VRage.Game.MyObjectBuilder_Checkpoint.ModItem;

namespace PolarsModProfiles.Gui;

// Adds the Steam Workshop mods of a mod list to a Steam collection: a new one the plugin
// creates, or an existing one the player owns. Laid out like Pulsar's screens. Everything
// here publishes under the player's Steam account, so every action is confirmed first.
public class SteamCollectionDialog : PulsarStyleScreen
{
    private const string SteamService = "Steam";

    private readonly List<(ulong Id, string Name)> steamMods = new List<(ulong Id, string Name)>();
    private readonly int leftOut;

    // The last collection link used, offered again next time.
    private static string lastLink;

    private MyGuiControlMultilineText status;
    private MyGuiControlButton btnNew, btnFill;
    private readonly string defaultTitle; // suggested title for a new collection (the profile name)

    public SteamCollectionDialog(List<ModItem> mods, string defaultTitle = null)
        : base(size: new Vector2(0.85f, 0.8f))
    {
        this.defaultTitle = defaultTitle;
        foreach (var mod in mods)
        {
            if (mod.PublishedFileId != 0 && string.Equals(mod.PublishedServiceName, SteamService, StringComparison.OrdinalIgnoreCase))
                steamMods.Add((mod.PublishedFileId, ModListOps.DisplayName(mod)));
            else
                leftOut++;
        }
    }

    public override string GetFriendlyName() => "PolarsModProfilesSteamCollectionDialog";

    public override void RecreateControls(bool constructor)
    {
        base.RecreateControls(constructor);

        // Top
        var caption = AddCaption("Steam Collection", captionScale: 1);
        AddBarBelow(caption);

        // Bottom: New Collection, Fill Collection, Cancel
        var bottomMid = new Vector2(0, m_size.Value.Y / 2);
        btnFill = new MyGuiControlButton(
            position: new Vector2(bottomMid.X, bottomMid.Y - GuiSpacing),
            text: new StringBuilder("Fill Collection"),
            toolTip: "Add these mods to an existing Steam collection of yours. You paste its link next",
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM,
            onButtonClick: _ => OnFill()
        );

        btnNew = new MyGuiControlButton(
            text: new StringBuilder("New Collection"),
            toolTip: "Create a new Steam collection on your account and add these mods to it",
            onButtonClick: _ => OnNew()
        );
        PositionToLeft(btnFill, btnNew);

        var btnCancel = new MyGuiControlButton(text: new StringBuilder("Cancel"), onButtonClick: _ => CloseScreen());
        PositionToRight(btnFill, btnCancel);

        Controls.Add(btnNew);
        Controls.Add(btnFill);
        Controls.Add(btnCancel);
        AddBarAbove(btnFill);

        var area = GetAreaBetween(caption, btnFill, GuiSpacing * 2);
        var left = area.Position.X;
        var y = area.Position.Y;

        // Status line
        status = new MyGuiControlMultilineText(
            position: new Vector2(left, y),
            size: new Vector2(area.Size.X, 0.05f),
            textAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP,
            textBoxAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP,
            drawScrollbarV: false,
            drawScrollbarH: false,
            contents: new StringBuilder(IdleStatus())
        )
        {
            OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP,
        };
        Controls.Add(status);
        y += status.Size.Y + GuiSpacing;

        // Steam mods to add. Sized from the space left, as Pulsar does: the table sets its own
        // height from VisibleRowsCount, so its Size cannot be read back for this.
        var tableHeight = area.Position.Y + area.Size.Y - y;
        var table = new MyGuiControlTable
        {
            Position = new Vector2(left, y),
            Size = new Vector2(area.Size.X, tableHeight),
            OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP,
            ColumnsCount = 2,
        };
        table.SetCustomColumnWidths(new[] { 0.1f, 0.9f });
        table.SetColumnName(0, new StringBuilder("#"));
        table.SetColumnName(1, new StringBuilder("Steam Workshop mods to add"));
        SetTableHeight(table, tableHeight);
        for (var i = 0; i < steamMods.Count; i++)
        {
            var row = new MyGuiControlTable.Row();
            row.AddCell(new MyGuiControlTable.Cell((i + 1).ToString()));
            row.AddCell(new MyGuiControlTable.Cell(text: steamMods[i].Name, toolTip: steamMods[i].Name));
            table.Add(row);
        }
        Controls.Add(table);

        UpdateButtons();
    }

    // Closing the window stops a running operation. Work already done on Steam stays.
    protected override void OnClosed()
    {
        if (SteamCollections.Cancel())
            Log.Info("Steam collection operation cancelled by closing the window");
        base.OnClosed();
    }

    private string IdleStatus()
    {
        var text = $"{Count(steamMods.Count)} will be added.";
        if (leftOut > 0)
            text += $" {Count(leftOut)} left out: local and mod.io mods cannot go in a Steam collection.";
        return text;
    }

    private static string Count(int n) => n == 1 ? "1 mod" : $"{n} mods";

    private void SetStatus(string text) => status.Text = new StringBuilder(text);

    private void UpdateButtons()
    {
        var canRun = !SteamCollections.Busy && steamMods.Count > 0;
        btnNew.Enabled = canRun;
        btnFill.Enabled = canRun;
    }

    #region New collection

    private void OnNew()
    {
        var steamError = SteamCollections.CheckSteam();
        if (steamError != null)
        {
            ShowMessage("Steam Not Available", steamError);
            return;
        }

        MyGuiSandbox.AddScreen(new NewCollectionDialog(defaultTitle, (title, visibility) => Confirm(
            "New Collection",
            $"This will create a new {VisibilityName(visibility)} Steam Workshop collection \"{title}\" on your Steam account, then add {Count(steamMods.Count)} to it." +
            (leftOut > 0 ? $"\n{Count(leftOut)} without a Steam Workshop page are left out." : ""),
            () => CreateAndFill(title, visibility)
        )));
    }

    private void CreateAndFill(string title, ERemoteStoragePublishedFileVisibility visibility)
    {
        Log.Info($"Creating Steam collection \"{title}\" ({VisibilityName(visibility)})");
        SetStatus("Creating the collection...");

        SteamCollections.CreateCollection(title, "", visibility, (collectionId, error) =>
        {
            if (error != null)
            {
                Log.Info("Steam collection create failed: " + error.Replace('\n', ' '));
                SetStatus(IdleStatus());
                UpdateButtons();
                ShowMessage("New Collection", error);
                return;
            }

            lastLink = SteamCollections.LinkPrefix + collectionId;
            StartFill(collectionId);
        });
        UpdateButtons();
    }

    private static string VisibilityName(ERemoteStoragePublishedFileVisibility visibility)
    {
        switch (visibility)
        {
            case ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityPublic: return "public";
            case ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityUnlisted: return "unlisted";
            case ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityFriendsOnly: return "friends-only";
            default: return "private";
        }
    }

    #endregion

    #region Fill

    private void OnFill()
    {
        var steamError = SteamCollections.CheckSteam();
        if (steamError != null)
        {
            ShowMessage("Steam Not Available", steamError);
            return;
        }

        MyGuiSandbox.AddScreen(new TextInputDialog(
            "Collection Link",
            lastLink,
            onComplete: link =>
            {
                if (SteamCollections.TryParseId(link, out var collectionId))
                    ConfirmFill(link, collectionId);
            },
            validate: link => SteamCollections.TryParseId(link, out _)
                ? null
                : "Paste the link of one of your Steam collections, or its ID.",
            maxLength: 200,
            errorCaption: "Invalid Link"
        ));
    }

    private void ConfirmFill(string link, ulong collectionId)
    {
        lastLink = link;
        Confirm(
            "Fill Collection",
            $"This will add {Count(steamMods.Count)} to Steam Workshop collection {collectionId}, under your Steam account." +
            (leftOut > 0 ? $"\n{Count(leftOut)} without a Steam Workshop page are left out." : ""),
            () => StartFill(collectionId)
        );
    }

    private void StartFill(ulong collectionId)
    {
        Log.Info($"Filling Steam collection {collectionId} with {steamMods.Count} mods");
        SetStatus($"Adding 0 of {steamMods.Count}...");

        SteamCollections.Fill(
            collectionId,
            steamMods,
            (done, total) => SetStatus($"Adding {done} of {total}..."),
            result =>
            {
                Log.Info($"Steam collection {collectionId}: {result.Added} added, {result.Failures.Count} failed");
                foreach (var failure in result.Failures)
                    Log.Info($"Steam collection {collectionId}: failed to add {failure}");

                SetStatus(IdleStatus());
                UpdateButtons();

                var text = new StringBuilder($"Added {Count(result.Added)} to collection {collectionId}.");
                if (result.Failures.Count > 0)
                {
                    text.AppendLine();
                    text.AppendLine();
                    text.AppendLine($"{result.Failures.Count} failed:");
                    var shown = Math.Min(result.Failures.Count, 15);
                    for (var i = 0; i < shown; i++)
                        text.AppendLine(result.Failures[i]);
                    if (result.Failures.Count > shown)
                        text.AppendLine($"... and {result.Failures.Count - shown} more (see the game log)");
                }

                text.AppendLine();
                text.AppendLine();
                text.Append("Open the collection in Steam?");

                var url = SteamCollections.LinkPrefix + collectionId;
                Confirm("Collection Updated", text.ToString(), () => MyGuiSandbox.OpenUrlWithFallback(url, "Steam Workshop"));
            }
        );
        UpdateButtons();
    }

    #endregion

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
            styleEnum: MyMessageBoxStyleEnum.Info,
            messageText: new StringBuilder(message),
            messageCaption: new StringBuilder(caption)
        ));
    }
}
