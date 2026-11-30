using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using VRage.FileSystem;

namespace PolarsModProfiles.Issues;

// Issues the player marked "ignore", by Issue.IgnoreKey. One XML file:
// <Ignored><Issue Key="..."/></Ignored>. A missing or unreadable file means nothing ignored.
internal static class IgnoredIssues
{
    private static HashSet<string> keys;

    private static string FilePath => Path.Combine(MyFileSystem.UserDataPath, "Storage", Plugin.Name, "IgnoredIssues.xml");

    private static HashSet<string> Keys => keys ??= Load();

    public static int Count => Keys.Count;

    public static bool IsIgnored(Issue issue) => Keys.Contains(issue.IgnoreKey);

    public static void Ignore(Issue issue)
    {
        if (Keys.Add(issue.IgnoreKey))
            Save();
    }

    public static void Clear()
    {
        Keys.Clear();
        Save();
    }

    private static HashSet<string> Load()
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        var path = FilePath;
        if (!File.Exists(path))
            return result;

        try
        {
            var root = XDocument.Load(path).Root;
            if (root != null)
                foreach (var element in root.Elements("Issue"))
                {
                    var key = (string)element.Attribute("Key");
                    if (!string.IsNullOrEmpty(key))
                        result.Add(key);
                }
        }
        catch (Exception e)
        {
            Log.Error($"Failed to read the ignored issues \"{path}\", nothing is ignored", e);
            StorageBackup.KeepUnreadable(path);
        }

        return result;
    }

    private static void Save()
    {
        try
        {
            var root = new XElement("Ignored");
            foreach (var key in Keys)
                root.Add(new XElement("Issue", new XAttribute("Key", key)));

            var path = FilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp = path + ".tmp";
            new XDocument(new XDeclaration("1.0", "utf-8", null), root).Save(tmp);
            if (File.Exists(path))
                File.Delete(path);
            File.Move(tmp, path);
        }
        catch (Exception e)
        {
            Log.Error("Failed to save the ignored issues", e);
        }
    }
}
