using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using VRage.FileSystem;
using ModItem = VRage.Game.MyObjectBuilder_Checkpoint.ModItem;

namespace PolarsModProfiles.Profiles;

// Profiles: one XML file per profile, in the plugin's own folder under the game's Storage
// folder, in the same <Mods><ModItem> format as a world's Sandbox_config.sbc.
// Exports: XML or text files written and read by Export and Import, in their own folder.
internal static class ProfileStorage
{
    private const string Extension = ".xml";
    public const int MaxNameLength = 40;

    private static string PluginFolder => Path.Combine(MyFileSystem.UserDataPath, "Storage", Plugin.Name);

    public static string ProfilesFolder => Path.Combine(PluginFolder, "Profiles");

    public static string ExportsFolder => Path.Combine(PluginFolder, "Exports");

    private static string PathOf(string name) => Path.Combine(ProfilesFolder, name + Extension);

    // Profile names sorted case-insensitively. A missing folder means no profiles yet.
    public static List<string> ListProfileNames()
    {
        var names = new List<string>();
        var folder = ProfilesFolder;

        try
        {
            if (!Directory.Exists(folder))
                return names;

            foreach (var path in Directory.GetFiles(folder, "*" + Extension))
                names.Add(Path.GetFileNameWithoutExtension(path));
        }
        catch (Exception e)
        {
            Log.Error($"Failed to list profiles in \"{folder}\"", e);
        }

        names.Sort(StringComparer.OrdinalIgnoreCase);
        return names;
    }

    public static bool Exists(string name) => File.Exists(PathOf(name));

    // Null if the name is usable as a file name, otherwise the reason it is not.
    public static string ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "Enter a name.";

        if (name != name.Trim())
            return "The name cannot start or end with a space.";

        if (name.Length > MaxNameLength)
            return $"The name can be at most {MaxNameLength} characters.";

        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.EndsWith("."))
            return "The name contains characters that cannot be used in a file name.";

        return null;
    }

    public static void Save(string name, List<ModItem> mods)
    {
        Directory.CreateDirectory(ProfilesFolder);
        WriteAtomically(PathOf(name), path => ModListFormats.ToXmlDocument(mods).Save(path));
    }

    // Returns the profile's mods in load order. Malformed entries are skipped and logged.
    public static List<ModItem> Load(string name)
    {
        var root = XDocument.Load(PathOf(name)).Root;
        if (root == null || root.Name.LocalName != "Mods")
            throw new InvalidDataException("The file has no <Mods> root element.");

        return ModListFormats.FromXml(root, $"Profile \"{name}\"");
    }

    public static void Rename(string oldName, string newName)
    {
        var oldPath = PathOf(oldName);
        var newPath = PathOf(newName);

        // A case-only rename on Windows: the paths point to the same file.
        if (string.Equals(oldPath, newPath, StringComparison.OrdinalIgnoreCase))
        {
            var tmp = oldPath + ".rename";
            File.Move(oldPath, tmp);
            File.Move(tmp, newPath);
            return;
        }

        if (File.Exists(newPath))
            File.Delete(newPath);
        File.Move(oldPath, newPath);
    }

    public static void Delete(string name) => File.Delete(PathOf(name));

    #region Exports

    public static string ExportPath(string fileName) => Path.Combine(ExportsFolder, fileName);

    public static void WriteExport(string fileName, string text)
    {
        Directory.CreateDirectory(ExportsFolder);
        WriteAtomically(ExportPath(fileName), path => File.WriteAllText(path, text));
    }

    // Export files (.xml and .txt), newest first. A missing folder means none yet.
    public static List<FileInfo> ListExportFiles()
    {
        var files = new List<FileInfo>();
        try
        {
            var folder = new DirectoryInfo(ExportsFolder);
            if (!folder.Exists)
                return files;

            files.AddRange(folder.GetFiles("*.xml"));
            files.AddRange(folder.GetFiles("*.txt"));
        }
        catch (Exception e)
        {
            Log.Error($"Failed to list exports in \"{ExportsFolder}\"", e);
        }

        files.Sort((a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
        return files;
    }

    #endregion

    // Writes to a temporary file first, so a failed write never leaves a truncated file.
    private static void WriteAtomically(string path, Action<string> write)
    {
        var tmp = path + ".tmp";
        write(tmp);
        if (File.Exists(path))
            File.Delete(path);
        File.Move(tmp, path);
    }
}
