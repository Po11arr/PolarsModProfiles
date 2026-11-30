using System;
using System.Collections.Generic;
using System.IO;
using ParallelTasks;
using PolarsModProfiles.Profiles;
using Sandbox.Engine.Networking;
using VRage.FileSystem;
using VRage.Game;
using VRage.GameServices;
using ModItem = VRage.Game.MyObjectBuilder_Checkpoint.ModItem;

namespace PolarsModProfiles.Issues;

// Checks a mod list (load order, first loads first) for:
// - missing dependencies, following the whole chain (A needs B needs C)
// - mods not downloaded
// - mods unavailable on the Workshop (removed, private or hidden), and local mod folders missing
// - conflicts (ConflictScanner)
//
// Only ever flags. Nothing is downloaded or added here, and a world is never stopped from loading.
//
// Uses the game's own Workshop calls the way vanilla's mod screen does: MyWorkshop.GetModsInfo
// and MyWorkshopItem.UpdateDependencyBlocking run on a background thread (as in
// MyWorkshop.GetModsDependencyHiearchy); MyWorkshopItem.UpdateState (install state and folder)
// runs on the main thread. Parallel.Start's completion callback is delivered on the main thread
// by the mod screen's Update (Parallel.RunCallbacks while no world is loaded).
internal static class IssueChecker
{
    public sealed class Result
    {
        public readonly List<Issue> Issues = new List<Issue>();
        public int Ignored;
        public string Error;
    }

    public static bool Busy { get; private set; }

    public static void Run(List<ModItem> activeMods, Action<Result> done)
    {
        if (Busy)
            throw new InvalidOperationException("A mod check is already running.");

        Busy = true;
        var result = new Result();
        var mods = new List<ModItem>(activeMods);
        var found = new Dictionary<string, MyWorkshopItem>(StringComparer.Ordinal);

        void Finish()
        {
            var shown = new List<Issue>();
            foreach (var issue in result.Issues)
            {
                if (IgnoredIssues.IsIgnored(issue))
                    result.Ignored++;
                else
                    shown.Add(issue);
            }

            result.Issues.Clear();
            result.Issues.AddRange(shown);
            Busy = false;
            Log.Info($"Mod check: {result.Issues.Count} issues, {result.Ignored} ignored");
            done(result);
        }

        void Failed(Exception e)
        {
            Log.Error("Mod check failed", e);
            result.Error = "The check stopped with an error. See the game log.";
            Finish();
        }

        // Step 1, background: Workshop details, unavailable mods, dependency chains.
        Parallel.Start(() =>
        {
            try
            {
                CheckWorkshop(mods, found, result);
            }
            catch (Exception e)
            {
                Log.Error("Mod check: Workshop step failed", e);
                result.Error = "The Workshop could not be checked. See the game log.";
            }
        }, () =>
        {
            // Step 2, main thread: install state and folders.
            List<ConflictScanner.ModEntry> entries;
            try
            {
                entries = CheckInstalled(mods, found, result);
            }
            catch (Exception e)
            {
                Failed(e);
                return;
            }

            // Step 3, background: conflict scan of the installed mods.
            Parallel.Start(() =>
            {
                try
                {
                    result.Issues.AddRange(ConflictScanner.Scan(entries));
                }
                catch (Exception e)
                {
                    Log.Error("Mod check: conflict scan failed", e);
                    result.Error = "The conflict scan stopped with an error. See the game log.";
                }
            }, () =>
            {
                try
                {
                    Finish();
                }
                catch (Exception e)
                {
                    Busy = false;
                    Log.Error("Mod check failed", e);
                }
            });
        });
    }

    private static void CheckWorkshop(List<ModItem> mods, Dictionary<string, MyWorkshopItem> found, Result result)
    {
        var active = new HashSet<string>(StringComparer.Ordinal);
        var ids = new List<WorkshopId>();
        foreach (var mod in mods)
        {
            active.Add(ModListOps.KeyOf(mod));
            if (mod.PublishedFileId != 0)
                ids.Add(new WorkshopId(mod.PublishedFileId, mod.PublishedServiceName));
        }

        if (ids.Count == 0)
            return;

        var items = MyWorkshop.GetModsInfo(ids);
        if (items == null)
        {
            result.Error = "The Workshop could not be reached, so dependencies, downloads and availability were not checked.";
            return;
        }

        foreach (var item in items)
            found[Key(item.Id, item.ServiceName)] = item;

        foreach (var mod in mods)
        {
            if (mod.PublishedFileId == 0 || found.ContainsKey(ModListOps.KeyOf(mod)))
                continue;

            result.Issues.Add(new Issue
            {
                Kind = IssueKind.Unavailable,
                Mod = mod,
                ModName = ModListOps.DisplayName(mod),
                Text = "Not available on the Workshop: removed, private or hidden.",
                IgnoreKey = "unavailable:" + ModListOps.KeyOf(mod),
            });
        }

        // Dependency chains. "requiredBy" names the mod that needs each missing one.
        var queue = new List<(WorkshopId Id, string RequiredBy)>();
        var seen = new HashSet<string>(active, StringComparer.Ordinal);
        foreach (var item in items)
            QueueDependencies(item, seen, queue);

        while (queue.Count > 0)
        {
            var batch = new List<WorkshopId>();
            var requiredBy = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (id, by) in queue)
            {
                batch.Add(id);
                requiredBy[Key(id.Id, id.ServiceName)] = by;
            }

            queue.Clear();

            var depItems = MyWorkshop.GetModsInfo(batch) ?? new List<MyWorkshopItem>();
            var depFound = new HashSet<string>(StringComparer.Ordinal);
            foreach (var dep in depItems)
            {
                var key = Key(dep.Id, dep.ServiceName);
                depFound.Add(key);
                found[key] = dep; // for its install state in CheckInstalled
                result.Issues.Add(new Issue
                {
                    Kind = IssueKind.MissingDependency,
                    Mod = new ModItem(null, dep.Id, dep.ServiceName, dep.Title),
                    ModName = string.IsNullOrEmpty(dep.Title) ? dep.Id.ToString() : dep.Title,
                    Text = $"Required by {requiredBy[key]}.",
                    IgnoreKey = "dependency:" + key,
                });
                QueueDependencies(dep, seen, queue);
            }

            foreach (var id in batch)
            {
                var key = Key(id.Id, id.ServiceName);
                if (depFound.Contains(key))
                    continue;

                result.Issues.Add(new Issue
                {
                    Kind = IssueKind.Unavailable,
                    Mod = new ModItem(null, id.Id, id.ServiceName),
                    ModName = id.Id.ToString(),
                    Text = $"Required by {requiredBy[key]}, but not available on the Workshop.",
                    IgnoreKey = "dependency:" + key,
                });
            }
        }
    }

    private static void QueueDependencies(MyWorkshopItem item, HashSet<string> seen, List<(WorkshopId Id, string RequiredBy)> queue)
    {
        item.UpdateDependencyBlocking();
        var name = string.IsNullOrEmpty(item.Title) ? item.Id.ToString() : item.Title;
        foreach (var depId in item.Dependencies)
        {
            if (seen.Add(Key(depId, item.ServiceName)))
                queue.Add((new WorkshopId(depId, item.ServiceName), name));
        }
    }

    private static List<ConflictScanner.ModEntry> CheckInstalled(List<ModItem> mods, Dictionary<string, MyWorkshopItem> found, Result result)
    {
        var entries = new List<ConflictScanner.ModEntry>();
        foreach (var mod in mods)
        {
            var name = ModListOps.DisplayName(mod);

            if (mod.PublishedFileId == 0)
            {
                var folder = Path.Combine(MyFileSystem.ModsPath, mod.Name ?? "");
                if (!Directory.Exists(folder))
                {
                    result.Issues.Add(new Issue
                    {
                        Kind = IssueKind.Unavailable,
                        Mod = mod,
                        ModName = name,
                        Text = $"Local mod folder not found: {folder}",
                        IgnoreKey = "local:" + ModListOps.KeyOf(mod),
                    });
                    continue;
                }

                entries.Add(new ConflictScanner.ModEntry { Mod = mod, Name = name, Folder = folder, Updated = Directory.GetLastWriteTimeUtc(folder) });
                continue;
            }

            if (!found.TryGetValue(ModListOps.KeyOf(mod), out var item))
                continue; // unavailable, or the Workshop was not reached

            if (!string.IsNullOrEmpty(item.Title))
                name = item.Title;

            item.UpdateState();

            // Old single-file Workshop items are installed as one file, not a folder. They are
            // downloaded, but cannot be scanned for conflicts.
            if (item.State.HasFlag(MyWorkshopItemState.Installed) && !string.IsNullOrEmpty(item.Folder) && File.Exists(item.Folder))
            {
                result.Issues.Add(ConflictScanner.NotScanned(mod, name, "It is packed in the old single-file Workshop format, so its files cannot be read."));
                continue;
            }

            if (!item.State.HasFlag(MyWorkshopItemState.Installed) || string.IsNullOrEmpty(item.Folder) || !Directory.Exists(item.Folder))
            {
                result.Issues.Add(new Issue
                {
                    Kind = IssueKind.NotDownloaded,
                    Mod = mod,
                    ModName = name,
                    Text = "Not downloaded.",
                    IgnoreKey = "download:" + ModListOps.KeyOf(mod),
                });
                continue;
            }

            entries.Add(new ConflictScanner.ModEntry { Mod = mod, Name = name, Folder = item.Folder, Updated = item.TimeUpdated });
        }

        // Missing dependencies: already downloaded, or to be downloaded when added.
        foreach (var issue in result.Issues)
        {
            if (issue.Kind != IssueKind.MissingDependency || !found.TryGetValue(ModListOps.KeyOf(issue.Mod), out var dep))
                continue;

            dep.UpdateState();
            issue.Installed = dep.State.HasFlag(MyWorkshopItemState.Installed) && !string.IsNullOrEmpty(dep.Folder)
                              && (Directory.Exists(dep.Folder) || File.Exists(dep.Folder));
            if (!issue.Installed)
                issue.Text += " Not downloaded.";
        }

        return entries;
    }

    private static string Key(ulong id, string service) => ModListOps.KeyOf(new ModItem(null, id, service));
}
