using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PolarsModProfiles.Profiles;
using VRage.FileSystem;
using ModItem = VRage.Game.MyObjectBuilder_Checkpoint.ModItem;

namespace PolarsModProfiles.Issues;

// Finds mods that conflict with each other. Runs off the main thread, from the mod screen only
// (never during gameplay). Each mod's scan is cached by its update time for the game session.
//
// - Definitions: every <Id> (TypeId + SubtypeId, as child elements or Type/Subtype attributes)
//   in the mod's Data\*.sbc files. Two or more mods with the same Id conflict; the one that
//   loads last wins. If vanilla has the same Id, the mods also override a vanilla definition.
// - Models and textures: files under Models\ or Textures\ at a path that also exists in the
//   game's Content folder replace that vanilla file. Two or more mods replacing the same file
//   conflict. (A file at a path vanilla does not have belongs to the mod alone.)
// Script (C#) conflicts cannot be detected this way. Mods that cannot be read are listed as
// "not scanned" issues, so the player can see which ones were left out.
internal static class ConflictScanner
{
    public sealed class ModEntry
    {
        public ModItem Mod;
        public string Name;
        public string Folder;
        public DateTime Updated;
    }

    private sealed class ModScan
    {
        public DateTime Updated;
        public HashSet<string> Definitions;
        public HashSet<string> Assets;
    }

    private static readonly Dictionary<string, ModScan> Cache = new Dictionary<string, ModScan>(StringComparer.Ordinal);
    private static readonly object CacheLock = new object();
    private static HashSet<string> vanillaDefinitions;

    // mods: in load order, first loads first. Returns the conflicts found, and a NotScanned
    // issue for each mod whose folder could not be read.
    public static List<Issue> Scan(List<ModEntry> mods)
    {
        var vanilla = VanillaDefinitions();

        var notScanned = new List<Issue>();
        var definitionOwners = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        var assetOwners = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < mods.Count; i++)
        {
            var scan = ScanMod(mods[i]);
            if (scan == null)
            {
                notScanned.Add(NotScanned(mods[i].Mod, mods[i].Name, "Its folder could not be found."));
                continue;
            }

            foreach (var id in scan.Definitions)
                Owners(definitionOwners, id).Add(i);
            foreach (var asset in scan.Assets)
                Owners(assetOwners, asset).Add(i);
        }

        // One issue per set of mods that share definitions or files, so two big mods that
        // overlap are one line, not hundreds.
        var groups = new Dictionary<string, ConflictGroup>(StringComparer.Ordinal);
        foreach (var pair in definitionOwners)
        {
            if (pair.Value.Count < 2)
                continue;

            var group = GroupOf(groups, pair.Value);
            group.Definitions.Add(pair.Key);
            if (vanilla.Contains(pair.Key))
                group.VanillaOverrides++;
        }

        foreach (var pair in assetOwners)
            if (pair.Value.Count >= 2)
                GroupOf(groups, pair.Value).Files.Add(pair.Key);

        // Most shared items first.
        var sorted = new List<ConflictGroup>(groups.Values);
        sorted.Sort((a, b) => b.Count.CompareTo(a.Count));

        var issues = new List<Issue>(sorted.Count);
        foreach (var group in sorted)
            issues.Add(Conflict(mods, group));
        issues.AddRange(notScanned);
        return issues;
    }

    // A mod left out of the conflict scan, and why.
    public static Issue NotScanned(ModItem mod, string name, string reason) => new Issue
    {
        Kind = IssueKind.NotScanned,
        Mod = mod,
        ModName = name,
        Text = "Not scanned for conflicts. " + reason,
        IgnoreKey = "notscanned:" + ModListOps.KeyOf(mod),
    };

    private sealed class ConflictGroup
    {
        public List<int> Owners;
        public readonly List<string> Definitions = new List<string>();
        public readonly List<string> Files = new List<string>();
        public int VanillaOverrides;
        public int Count => Definitions.Count + Files.Count;
    }

    private static ConflictGroup GroupOf(Dictionary<string, ConflictGroup> groups, List<int> owners)
    {
        var key = string.Join(",", owners);
        if (!groups.TryGetValue(key, out var group))
            groups[key] = group = new ConflictGroup { Owners = owners };
        return group;
    }

    private const int MaxDetailLines = 25;

    private static Issue Conflict(List<ModEntry> mods, ConflictGroup group)
    {
        var winner = mods[group.Owners[group.Owners.Count - 1]];
        var others = new List<int>(group.Owners);
        others.RemoveAt(others.Count - 1);

        var what = new List<string>();
        if (group.Definitions.Count > 0)
            what.Add(group.Definitions.Count == 1 ? "1 definition" : $"{group.Definitions.Count} definitions");
        if (group.Files.Count > 0)
            what.Add(group.Files.Count == 1 ? "1 model or texture file" : $"{group.Files.Count} model or texture files");

        var text = $"Shares {string.Join(" and ", what)} with {Names(mods, others)}. {winner.Name} loads last and wins.";

        // Tooltip: the shared items, up to MaxDetailLines of them.
        var details = new StringBuilder(text);
        if (group.VanillaOverrides > 0)
            details.Append($" {group.VanillaOverrides} of the definitions also override vanilla ones.");
        group.Definitions.Sort(StringComparer.Ordinal);
        group.Files.Sort(StringComparer.OrdinalIgnoreCase);
        var lines = 0;
        foreach (var item in group.Definitions)
            if (lines++ < MaxDetailLines)
                details.Append('\n').Append(item);
        foreach (var item in group.Files)
            if (lines++ < MaxDetailLines)
                details.Append('\n').Append(item);
        if (lines > MaxDetailLines)
            details.Append($"\n...and {lines - MaxDetailLines} more");

        // Keyed by the set of mods, so they stay ignored whatever they come to share.
        var keys = new List<string>();
        foreach (var owner in group.Owners)
            keys.Add(ModListOps.KeyOf(mods[owner].Mod));
        keys.Sort(StringComparer.Ordinal);

        return new Issue
        {
            Kind = IssueKind.Conflict,
            Mod = winner.Mod,
            ModName = winner.Name,
            Text = text,
            Details = details.ToString(),
            IgnoreKey = "conflict:" + string.Join("|", keys),
        };
    }

    private static string Names(List<ModEntry> mods, List<int> owners)
    {
        var text = new StringBuilder();
        for (var i = 0; i < owners.Count; i++)
        {
            if (i > 0)
                text.Append(i == owners.Count - 1 ? " and " : ", ");
            text.Append(mods[owners[i]].Name);
        }

        return text.ToString();
    }

    private static List<int> Owners(Dictionary<string, List<int>> owners, string key)
    {
        if (!owners.TryGetValue(key, out var list))
            owners[key] = list = new List<int>();
        return list;
    }

    private static ModScan ScanMod(ModEntry entry)
    {
        if (string.IsNullOrEmpty(entry.Folder) || !Directory.Exists(entry.Folder))
            return null;

        var key = ModListOps.KeyOf(entry.Mod);
        lock (CacheLock)
        {
            if (Cache.TryGetValue(key, out var cached) && cached.Updated == entry.Updated)
                return cached;
        }

        var scan = new ModScan
        {
            Updated = entry.Updated,
            Definitions = new HashSet<string>(StringComparer.Ordinal),
            Assets = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
        };

        var data = Path.Combine(entry.Folder, "Data");
        if (Directory.Exists(data))
            foreach (var file in Directory.GetFiles(data, "*.sbc", SearchOption.AllDirectories))
                ReadDefinitions(file, scan.Definitions);

        foreach (var top in new[] { "Models", "Textures" })
        {
            var folder = Path.Combine(entry.Folder, top);
            if (!Directory.Exists(folder))
                continue;

            foreach (var file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
            {
                var relative = file.Substring(entry.Folder.Length).TrimStart('\\', '/');
                if (File.Exists(Path.Combine(MyFileSystem.ContentPath, relative)))
                    scan.Assets.Add(relative.Replace('/', '\\'));
            }
        }

        lock (CacheLock)
            Cache[key] = scan;
        return scan;
    }

    private static HashSet<string> VanillaDefinitions()
    {
        lock (CacheLock)
        {
            if (vanillaDefinitions != null)
                return vanillaDefinitions;
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var data = Path.Combine(MyFileSystem.ContentPath, "Data");
        if (Directory.Exists(data))
            foreach (var file in Directory.GetFiles(data, "*.sbc", SearchOption.AllDirectories))
                ReadDefinitions(file, ids);

        lock (CacheLock)
            vanillaDefinitions = ids;
        return ids;
    }

    // Some .sbc files (for example vanilla Data\Prefabs\LegacyContent) are gzip compressed;
    // they start with the gzip signature 0x1F 0x8B.
    private static XDocument LoadXml(string file)
    {
        using (var stream = File.OpenRead(file))
        {
            var first = stream.ReadByte();
            var second = stream.ReadByte();
            stream.Position = 0;
            if (first == 0x1F && second == 0x8B)
            {
                using (var gzip = new GZipStream(stream, CompressionMode.Decompress))
                    return XDocument.Load(gzip);
            }

            return XDocument.Load(stream);
        }
    }

    private static void ReadDefinitions(string file, HashSet<string> ids)
    {
        try
        {
            var root = LoadXml(file).Root;
            if (root == null)
                return;

            foreach (var element in root.Descendants())
            {
                if (element.Name.LocalName != "Id")
                    continue;

                var type = (string)element.Element("TypeId") ?? (string)element.Attribute("Type");
                var subtype = (string)element.Element("SubtypeId") ?? (string)element.Attribute("Subtype");
                if (string.IsNullOrWhiteSpace(type))
                    continue;

                type = type.Trim();
                if (type.StartsWith("MyObjectBuilder_", StringComparison.Ordinal))
                    type = type.Substring("MyObjectBuilder_".Length);

                ids.Add(type + "/" + (subtype ?? "").Trim());
            }
        }
        catch (Exception e)
        {
            Log.Info($"Conflict scan: skipped unreadable file \"{file}\" ({e.GetType().Name}: {e.Message})");
        }
    }
}
