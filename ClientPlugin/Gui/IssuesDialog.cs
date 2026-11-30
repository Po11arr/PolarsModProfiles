using System;
using System.Collections.Generic;
using System.Text;
using PolarsModProfiles.Issues;
using PolarsModProfiles.ModScreen;
using PolarsModProfiles.Profiles;
using Sandbox.Engine.Networking;
using Sandbox.Game.Screens;
using Sandbox.Graphics.GUI;
using VRage.GameServices;
using VRage.Utils;
using VRageMath;
using ModItem = VRage.Game.MyObjectBuilder_Checkpoint.ModItem;

namespace PolarsModProfiles.Gui;

// The issue check's results, laid out like Pulsar's screens. Issues are grouped by kind, most
// severe first, each group with its own colour and a collapsible header. Nothing is downloaded
// or added unless a button is pressed. The dialog stays open after adding or downloading and
// checks again.
internal class IssuesDialog : PulsarStyleScreen
{
    private sealed class GroupInfo
    {
        public IssueKind Kind;
        public string Title;
        public string ToolTip;
        public Color Color;
    }

    private sealed class GroupHeader
    {
        public GroupInfo Group;
    }

    private static readonly GroupInfo[] Groups =
    {
        new GroupInfo
        {
            Kind = IssueKind.Unavailable,
            Title = "Unavailable",
            ToolTip = "Removed, private or hidden on the Workshop, or a local mod folder that is missing. These mods cannot load.",
            Color = new Color(1f, 0.3f, 0.3f),
        },
        new GroupInfo
        {
            Kind = IssueKind.MissingDependency,
            Title = "Missing dependencies",
            ToolTip = "Mods that your Active mods need but are not in the list. Add Dependency adds one (Add All Dependencies adds every one), downloading it first if needed.",
            Color = new Color(1f, 0.6f, 0.2f),
        },
        new GroupInfo
        {
            Kind = IssueKind.NotDownloaded,
            Title = "Not downloaded",
            ToolTip = "Active mods that are not downloaded yet. The game downloads them when the world loads; Download gets the selected one now.",
            Color = new Color(1f, 0.6f, 0.2f),
        },
        new GroupInfo
        {
            Kind = IssueKind.Conflict,
            Title = "Conflicts",
            ToolTip = "Mods that change the same definitions or files. Often on purpose (patches, compatibility mods); the mod that loads last wins. Hover a conflict to see what is shared.",
            Color = new Color(0.95f, 0.85f, 0.35f),
        },
        new GroupInfo
        {
            Kind = IssueKind.NotScanned,
            Title = "Not scanned for conflicts",
            ToolTip = "Mods whose files could not be read, so the Conflicts list does not include them. They still load as normal.",
            Color = new Color(0.7f, 0.7f, 0.7f),
        },
    };

    // Collapsed groups, kept for the game session. Conflicts start collapsed.
    private static readonly HashSet<IssueKind> Collapsed = new HashSet<IssueKind> { IssueKind.Conflict };

    private readonly MyGuiScreenMods modsScreen;
    private IssueChecker.Result result;
    private string notice; // what the last button did, shown above the list

    private MyGuiControlTable table;
    private MyGuiControlMultilineText status;
    private MyGuiControlButton btnAddDependency, btnAddAll, btnDownload, btnIgnore;

    // Opens the dialog and runs the check, or shows a result that is already there.
    public IssuesDialog(MyGuiScreenMods modsScreen, IssueChecker.Result result = null)
        : base(size: new Vector2(0.95f, 0.85f))
    {
        this.modsScreen = modsScreen;
        this.result = result;
    }

    public override string GetFriendlyName() => "PolarsModProfilesIssuesDialog";

    // Runs the check on the Active mods and opens the dialog only if there is a problem to show
    // (mods that were only not scanned for conflicts do not open it).
    public static void CheckAfterProfileLoad(MyGuiScreenMods modsScreen, List<ModItem> activeMods)
    {
        if (IssueChecker.Busy || activeMods.Count == 0)
            return;

        IssueChecker.Run(activeMods, result =>
        {
            // The answer is delivered by a mod screen's Update. If the player closed the screen
            // first, it arrives with the next mod screen, and must not act on the old one.
            if (modsScreen.State == MyGuiScreenState.CLOSED || modsScreen.State == MyGuiScreenState.CLOSING)
                return;

            if (result.Error != null || result.Issues.Exists(issue => issue.Kind != IssueKind.NotScanned))
                MyGuiSandbox.AddScreen(new IssuesDialog(modsScreen, result));
        });
    }

    public override void RecreateControls(bool constructor)
    {
        base.RecreateControls(constructor);

        var caption = AddCaption("Mod Issues", captionScale: 1);
        AddBarBelow(caption);

        // Bottom row: Ignore, Unignore All, Close. Above it: Add Dependency, Add All Dependencies, Download.
        var bottomMid = new Vector2(0, m_size.Value.Y / 2);
        var btnUnignore = new MyGuiControlButton(
            position: new Vector2(bottomMid.X, bottomMid.Y - GuiSpacing),
            text: new StringBuilder("Unignore All"),
            toolTip: "Show every ignored issue again",
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM,
            onButtonClick: _ => OnUnignoreAll()
        );
        btnIgnore = new MyGuiControlButton(
            text: new StringBuilder("Ignore"),
            toolTip: "Hide the selected issue from now on",
            onButtonClick: _ => OnIgnore()
        );
        PositionToLeft(btnUnignore, btnIgnore);
        var btnClose = new MyGuiControlButton(text: new StringBuilder("Close"), onButtonClick: _ => CloseScreen());
        PositionToRight(btnUnignore, btnClose);

        btnAddAll = new MyGuiControlButton(
            position: new Vector2(bottomMid.X, GetCoordTopLeftFromAligned(btnUnignore).Y - GuiSpacing),
            text: new StringBuilder("Add All Dependencies"),
            toolTip: "Add every missing dependency to the Active mods, loading before the mods that need them. Any not downloaded are downloaded first",
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM,
            onButtonClick: _ => OnAddDependencies(all: true)
        );
        btnAddDependency = new MyGuiControlButton(
            text: new StringBuilder("Add Dependency"),
            toolTip: "Add the selected missing dependency to the Active mods, loading before the mods that need it. Downloads it first if needed",
            onButtonClick: _ => OnAddDependencies(all: false)
        );
        PositionToLeft(btnAddAll, btnAddDependency);
        btnDownload = new MyGuiControlButton(
            text: new StringBuilder("Download"),
            toolTip: "Download the selected Active mod from the Workshop",
            onButtonClick: _ => OnDownload()
        );
        PositionToRight(btnAddAll, btnDownload);

        Controls.Add(btnIgnore);
        Controls.Add(btnUnignore);
        Controls.Add(btnClose);
        Controls.Add(btnAddDependency);
        Controls.Add(btnAddAll);
        Controls.Add(btnDownload);
        AddBarAbove(btnAddAll);

        var area = GetAreaBetween(caption, btnAddAll, GuiSpacing * 2);
        status = new MyGuiControlMultilineText(
            position: area.Position,
            size: new Vector2(area.Size.X, 0.06f),
            textAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP,
            textBoxAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP,
            drawScrollbarV: false,
            drawScrollbarH: false
        )
        {
            OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP,
        };
        Controls.Add(status);

        var tableTop = area.Position.Y + status.Size.Y + GuiSpacing;
        var tableHeight = area.Position.Y + area.Size.Y - tableTop;
        table = new MyGuiControlTable
        {
            Position = new Vector2(area.Position.X, tableTop),
            Size = new Vector2(area.Size.X, tableHeight),
            OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP,
            ColumnsCount = 3,
        };
        table.SetCustomColumnWidths(new[] { 0.04f, 0.3f, 0.66f });
        table.SetColumnName(0, new StringBuilder(""));
        table.SetColumnName(1, new StringBuilder("Mod"));
        table.SetColumnName(2, new StringBuilder("Issue"));
        table.ItemSelected += (_, _) => UpdateButtons();
        table.ItemDoubleClicked += (_, _) => ToggleSelectedGroup();
        table.ItemConfirmed += (_, _) => ToggleSelectedGroup();
        SetTableHeight(table, tableHeight);
        Controls.Add(table);

        if (result == null)
            StartCheck();
        else
            ShowResult();
    }

    private void StartCheck()
    {
        if (IssueChecker.Busy)
        {
            status.Text = new StringBuilder("A check is already running. Try again in a moment.");
            UpdateButtons();
            return;
        }

        result = null;
        table.Clear();
        status.Text = new StringBuilder((notice != null ? notice + " " : "") + "Checking the Active mods...");
        UpdateButtons();

        List<ModItem> mods;
        try
        {
            mods = ModScreenAccess.GetActiveMods(modsScreen);
        }
        catch (Exception e)
        {
            Log.Error("Failed to read the Active mods", e);
            status.Text = new StringBuilder("The Active mods could not be read. See the game log.");
            return;
        }

        IssueChecker.Run(mods, checkResult =>
        {
            // The dialog may have been closed while the check ran.
            if (State == MyGuiScreenState.CLOSED || State == MyGuiScreenState.CLOSING)
                return;

            result = checkResult;
            ShowResult();
        });
    }

    private void ShowResult()
    {
        table.Clear();
        var counts = new Dictionary<IssueKind, int>();
        foreach (var group in Groups)
        {
            var issues = result.Issues.FindAll(issue => issue.Kind == group.Kind);
            counts[group.Kind] = issues.Count;
            if (issues.Count == 0)
                continue;

            var collapsed = Collapsed.Contains(group.Kind);
            var toolTip = group.ToolTip + " Double-click to " + (collapsed ? "expand." : "collapse.");
            var header = new MyGuiControlTable.Row(new GroupHeader { Group = group });
            header.AddCell(new MyGuiControlTable.Cell(collapsed ? "+" : "-", toolTip: toolTip, textColor: group.Color));
            header.AddCell(new MyGuiControlTable.Cell($"{group.Title} ({issues.Count})", toolTip: toolTip, textColor: group.Color));
            header.AddCell(new MyGuiControlTable.Cell("", toolTip: toolTip));
            table.Add(header);

            if (collapsed)
                continue;

            foreach (var issue in issues)
            {
                var row = new MyGuiControlTable.Row(issue);
                row.AddCell(new MyGuiControlTable.Cell("!", toolTip: group.Title, textColor: group.Color));
                row.AddCell(new MyGuiControlTable.Cell(text: issue.ModName, toolTip: issue.ModName));
                row.AddCell(new MyGuiControlTable.Cell(text: issue.Text, toolTip: issue.Details ?? issue.Text));
                table.Add(row);
            }
        }

        var text = new StringBuilder();
        if (notice != null)
            text.Append(notice).Append(' ');
        var problems = result.Issues.Count - counts[IssueKind.NotScanned];
        if (problems == 0)
        {
            text.Append("No issues found.");
        }
        else
        {
            text.Append($"{problems} issues: ");
            text.Append($"{counts[IssueKind.Unavailable]} unavailable, ");
            text.Append($"{counts[IssueKind.MissingDependency]} missing dependencies, ");
            text.Append($"{counts[IssueKind.NotDownloaded]} not downloaded, ");
            text.Append($"{counts[IssueKind.Conflict]} conflicts.");
        }

        if (result.Ignored > 0)
            text.Append($" {result.Ignored} ignored.");
        if (counts[IssueKind.NotScanned] > 0)
            text.Append(counts[IssueKind.NotScanned] == 1
                ? " 1 mod was not scanned for conflicts (listed at the end)."
                : $" {counts[IssueKind.NotScanned]} mods were not scanned for conflicts (listed at the end).");
        if (result.Error != null)
            text.Append("\n").Append(result.Error);
        status.Text = text;

        UpdateButtons();
    }

    private void ToggleSelectedGroup()
    {
        if (!(table.SelectedRow?.UserData is GroupHeader header) || result == null)
            return;

        var kind = header.Group.Kind;
        if (!Collapsed.Remove(kind))
            Collapsed.Add(kind);
        ShowResult();

        // Keep the header selected and in view.
        for (var i = 0; i < table.RowsCount; i++)
        {
            if (table.GetRow(i).UserData is GroupHeader h && h.Group.Kind == kind)
            {
                table.SelectedRowIndex = i;
                table.ScrollToSelection();
                break;
            }
        }

        UpdateButtons();
    }

    private Issue SelectedIssue => table.SelectedRow?.UserData as Issue;

    private List<Issue> MissingDependencies() =>
        result == null ? new List<Issue>() : result.Issues.FindAll(issue => issue.Kind == IssueKind.MissingDependency);

    private void UpdateButtons()
    {
        var issue = SelectedIssue;
        var canAdd = ModScreenAccess.Available && result != null;
        btnIgnore.Enabled = issue != null;
        btnAddDependency.Enabled = canAdd && issue?.Kind == IssueKind.MissingDependency && issue.Mod.PublishedFileId != 0;
        btnAddAll.Enabled = canAdd && MissingDependencies().Count > 0;
        btnDownload.Enabled = result != null && issue?.Kind == IssueKind.NotDownloaded && issue.Mod.PublishedFileId != 0;
    }

    private void OnIgnore()
    {
        var issue = SelectedIssue;
        if (issue == null)
            return;

        IgnoredIssues.Ignore(issue);
        result.Issues.Remove(issue);
        result.Ignored++;
        ShowResult();
    }

    private void OnUnignoreAll()
    {
        if (IgnoredIssues.Count == 0)
            return;

        IgnoredIssues.Clear();
        notice = null;
        StartCheck();
    }

    private void OnAddDependencies(bool all)
    {
        List<Issue> dependencies;
        if (all)
        {
            dependencies = MissingDependencies();
        }
        else
        {
            var issue = SelectedIssue;
            if (issue?.Kind != IssueKind.MissingDependency)
                return;
            dependencies = new List<Issue> { issue };
        }

        if (dependencies.Count == 0)
            return;

        var toDownload = new List<ModItem>();
        foreach (var dependency in dependencies)
            if (!dependency.Installed)
                toDownload.Add(dependency.Mod);

        var what = dependencies.Count == 1 ? $"\"{dependencies[0].ModName}\"" : $"{dependencies.Count} dependencies";
        var message = $"This will add {what} to the Active mods, loading before the mods that need {(dependencies.Count == 1 ? "it" : "them")}.";
        if (toDownload.Count > 0)
            message += dependencies.Count == 1
                ? " It is not downloaded, so it is downloaded first."
                : $" {toDownload.Count} of them are not downloaded, so they are downloaded first.";

        Confirm(dependencies.Count == 1 ? "Add Dependency" : "Add All Dependencies", message, () =>
        {
            if (toDownload.Count == 0)
            {
                AddToActive(dependencies, null);
                return;
            }

            Download(toDownload,
                callResult => AddToActive(dependencies, callResult == MyGameServiceCallResult.OK
                    ? null
                    : $"Some could not be downloaded ({callResult}); the game tries again when the world loads."),
                () =>
                {
                    notice = "Download cancelled. Nothing was added.";
                    ShowResult();
                });
        });
    }

    // Dependencies load first. The list is in the order the check found them (a mod's own
    // dependencies after it), so it is put at the start of the load order back to front: a
    // dependency's dependency loads before it.
    private void AddToActive(List<Issue> dependencies, string downloadNote)
    {
        try
        {
            var mods = ModScreenAccess.GetActiveMods(modsScreen);
            for (var i = 0; i < dependencies.Count; i++)
                mods.Insert(i, dependencies[dependencies.Count - 1 - i].Mod);
            ModScreenAccess.SetActiveMods(modsScreen, ModListOps.Distinct(mods));

            var names = new List<string>();
            foreach (var dependency in dependencies)
                names.Add(dependency.ModName);
            Log.Info($"Added {dependencies.Count} dependencies to the Active mods: {string.Join(", ", names)}");

            notice = (dependencies.Count == 1 ? $"Added \"{dependencies[0].ModName}\"." : $"Added {dependencies.Count} dependencies.")
                     + (downloadNote != null ? " " + downloadNote : "");
            StartCheck();
        }
        catch (Exception e)
        {
            Log.Error("Failed to add the dependencies", e);
            ShowMessage("Add Failed", "The dependencies could not be added. See the game log.");
        }
    }

    private void OnDownload()
    {
        var issue = SelectedIssue;
        if (issue?.Kind != IssueKind.NotDownloaded || issue.Mod.PublishedFileId == 0)
            return;

        Confirm("Download", $"This will download \"{issue.ModName}\" from the Workshop.", () =>
            Download(new List<ModItem> { issue.Mod },
                callResult =>
                {
                    notice = callResult == MyGameServiceCallResult.OK
                        ? $"Downloaded \"{issue.ModName}\"."
                        : $"\"{issue.ModName}\" could not be downloaded ({callResult}).";
                    StartCheck();
                },
                () =>
                {
                    notice = "Download cancelled.";
                    ShowResult();
                }));
    }

    // The game's own mod download, with its download screen.
    private static void Download(List<ModItem> mods, Action<MyGameServiceCallResult> onFinished, Action onCancelled)
    {
        try
        {
            Log.Info($"Downloading {mods.Count} mods");
            MyWorkshop.DownloadModsAsync(mods, callResult =>
            {
                Log.Info($"Download of {mods.Count} mods: {callResult}");
                onFinished(callResult);
            }, () =>
            {
                Log.Info("Download cancelled");
                onCancelled();
            });
        }
        catch (Exception e)
        {
            Log.Error("Failed to start the download", e);
            ShowMessage("Download Failed", "The download could not start. See the game log.");
        }
    }

    private static void Confirm(string caption, string message, Action onYes)
    {
        MyGuiSandbox.AddScreen(MyGuiSandbox.CreateMessageBox(
            styleEnum: MyMessageBoxStyleEnum.Info,
            buttonType: MyMessageBoxButtonsType.YES_NO,
            messageCaption: new StringBuilder(caption),
            messageText: new StringBuilder(message),
            callback: answer =>
            {
                if (answer == MyGuiScreenMessageBox.ResultEnum.YES)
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
