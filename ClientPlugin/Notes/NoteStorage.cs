using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml.Linq;
using PolarsModProfiles.Profiles;
using VRage.FileSystem;
using ModItem = VRage.Game.MyObjectBuilder_Checkpoint.ModItem;

namespace PolarsModProfiles.Notes;

// Free-text notes for mods, downloaded or not, keyed like ModListOps.KeyOf (Workshop ID and
// service, or a local mod's folder name). One XML file, written with System.Xml.Linq:
// <Notes><Note Id="123" Service="Steam" Name="...">text</Note></Notes>
// Loaded once on first use and cached; a missing or unreadable file means no notes.
internal static class NoteStorage
{
    private sealed class Entry
    {
        public ulong Id;
        public string Service;
        public string Name;
        public string Text;
    }

    private static Dictionary<string, Entry> entries;

    private static string FilePath => Path.Combine(MyFileSystem.UserDataPath, "Storage", Plugin.Name, "Notes.xml");

    private static Dictionary<string, Entry> Entries => entries ??= Load();

    public static string Get(ModItem mod) =>
        Entries.TryGetValue(ModListOps.KeyOf(mod), out var entry) ? entry.Text : null;

    // Sets or (with empty text) removes a mod's note and saves the file.
    public static void Set(ModItem mod, string text)
    {
        var key = ModListOps.KeyOf(mod);
        if (string.IsNullOrWhiteSpace(text))
            Entries.Remove(key);
        else
            Entries[key] = new Entry
            {
                Id = mod.PublishedFileId,
                Service = mod.PublishedServiceName,
                Name = mod.Name,
                Text = text.Trim(),
            };

        Save();
    }

    private static Dictionary<string, Entry> Load()
    {
        var result = new Dictionary<string, Entry>(StringComparer.Ordinal);
        var path = FilePath;
        if (!File.Exists(path))
            return result;

        try
        {
            var root = XDocument.Load(path).Root;
            if (root == null)
                return result;

            foreach (var note in root.Elements("Note"))
            {
                if (string.IsNullOrWhiteSpace(note.Value))
                    continue;

                ulong.TryParse((string)note.Attribute("Id") ?? "0", NumberStyles.Integer, CultureInfo.InvariantCulture, out var id);
                var entry = new Entry
                {
                    Id = id,
                    Service = (string)note.Attribute("Service"),
                    Name = (string)note.Attribute("Name"),
                    Text = note.Value,
                };
                result[ModListOps.KeyOf(new ModItem(entry.Name, entry.Id, entry.Service))] = entry;
            }
        }
        catch (Exception e)
        {
            Log.Error($"Failed to read the mod notes \"{path}\". Notes start empty", e);
            StorageBackup.KeepUnreadable(path);
        }

        return result;
    }

    private static void Save()
    {
        var root = new XElement("Notes");
        foreach (var entry in Entries.Values)
        {
            var element = new XElement("Note", entry.Text);
            element.SetAttributeValue("Id", entry.Id.ToString(CultureInfo.InvariantCulture));
            if (!string.IsNullOrEmpty(entry.Service))
                element.SetAttributeValue("Service", entry.Service);
            if (!string.IsNullOrEmpty(entry.Name))
                element.SetAttributeValue("Name", entry.Name);
            root.Add(element);
        }

        var path = FilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var tmp = path + ".tmp";
        new XDocument(new XDeclaration("1.0", "utf-8", null), root).Save(tmp);
        if (File.Exists(path))
            File.Delete(path);
        File.Move(tmp, path);
    }
}
