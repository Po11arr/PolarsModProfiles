using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml.Linq;
using PolarsModProfiles.Profiles;
using VRage.FileSystem;
using ModItem = VRage.Game.MyObjectBuilder_Checkpoint.ModItem;

namespace PolarsModProfiles.Folders;

// User folders for the mod screen. Available mods and Active mods each have their own folders;
// the same name may be used in both. Mods are keyed like ModListOps.KeyOf.
// - Available: a mod can be in any number of folders.
// - Active: adding a mod to a folder by hand moves it out of the others. A loaded profile's
//   folder (EnsureFolder) may share mods with another folder; the mod shows under the folder
//   highest in the load order.
// A folder remembers its mods while they are in the other list, so they come back to it.
//
// One XML file, written with System.Xml.Linq:
// <Folders ActiveView="Folders">
//   <Available UnsortedCollapsed="false"><Folder Name="QOL" Collapsed="false"><Mod Id="123" Service="Steam" Name="..."/></Folder></Available>
//   <Active UnsortedCollapsed="false">...</Active>
// </Folders>
// The first version had one shared set of <Folder> elements directly under <Folders>; those are
// read into Available, and the ones holding mods into Active too.
// Loaded once on first use and cached; a missing or unreadable file means no folders.
internal static class FolderStorage
{
    public const int MaxNameLength = 40;

    public sealed class Folder
    {
        public string Name;
        public bool Collapsed;
        public readonly Dictionary<string, ModItem> Mods = new Dictionary<string, ModItem>(StringComparer.Ordinal);
    }

    public sealed class FolderList
    {
        public readonly bool IsActive;
        public readonly List<Folder> Folders = new List<Folder>();
        public bool UnsortedCollapsed;

        public FolderList(bool isActive)
        {
            IsActive = isActive;
        }

        public string ListName => IsActive ? "Active mods" : "Available mods";

        public Folder Find(string name)
        {
            foreach (var folder in Folders)
                if (string.Equals(folder.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase))
                    return folder;
            return null;
        }
    }

    private static FolderList available;
    private static FolderList active;
    private static bool activeGrouped = true;

    public static FolderList Available
    {
        get
        {
            EnsureLoaded();
            return available;
        }
    }

    public static FolderList Active
    {
        get
        {
            EnsureLoaded();
            return active;
        }
    }

    public static FolderList ListOf(bool isActive) => isActive ? Active : Available;

    // Active mods view: true = Folders, false = Load order (vanilla).
    public static bool ActiveGrouped
    {
        get
        {
            EnsureLoaded();
            return activeGrouped;
        }
        set
        {
            EnsureLoaded();
            activeGrouped = value;
            Save();
        }
    }

    private static string FilePath => Path.Combine(MyFileSystem.UserDataPath, "Storage", Plugin.Name, "Folders.xml");

    // Null if the name can be used for a new folder in this list (or for renaming oldName), otherwise why not.
    public static string ValidateName(FolderList list, string name, string oldName = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "Enter a folder name.";
        if (name.Trim().Length > MaxNameLength)
            return $"The name can be at most {MaxNameLength} characters.";
        if (string.Equals(name.Trim(), "Unsorted", StringComparison.OrdinalIgnoreCase))
            return "\"Unsorted\" is reserved for mods in no folder.";

        var existing = list.Find(name);
        if (existing != null && !string.Equals(existing.Name, oldName, StringComparison.OrdinalIgnoreCase))
            return $"{list.ListName} already has a folder called {name.Trim()}.";
        return null;
    }

    public static Folder Create(FolderList list, string name)
    {
        var folder = new Folder { Name = name.Trim() };
        list.Folders.Add(folder);
        Save();
        return folder;
    }

    public static void Rename(Folder folder, string newName)
    {
        folder.Name = newName.Trim();
        Save();
    }

    public static void Delete(FolderList list, Folder folder)
    {
        list.Folders.Remove(folder);
        Save();
    }

    // Moves a folder to a new place in the list's folder order.
    public static void MoveTo(FolderList list, Folder folder, int index)
    {
        if (!list.Folders.Remove(folder))
            return;
        list.Folders.Insert(Math.Max(0, Math.Min(index, list.Folders.Count)), folder);
        Save();
    }

    // Active mods: the mod leaves every other folder. Available mods: it is added to this one too.
    public static void Add(FolderList list, Folder folder, ModItem mod)
    {
        var key = ModListOps.KeyOf(mod);
        if (list.IsActive)
            foreach (var other in list.Folders)
                if (other != folder)
                    other.Mods.Remove(key);

        folder.Mods[key] = Copy(mod);
        Save();
    }

    public static void Remove(Folder folder, ModItem mod)
    {
        if (folder.Mods.Remove(ModListOps.KeyOf(mod)))
            Save();
    }

    // Takes the mod out of every folder of the list (it shows under Unsorted).
    public static void RemoveFromAll(FolderList list, ModItem mod)
    {
        var key = ModListOps.KeyOf(mod);
        var changed = false;
        foreach (var folder in list.Folders)
            changed |= folder.Mods.Remove(key);
        if (changed)
            Save();
    }

    // folder == null toggles Unsorted.
    public static void ToggleCollapsed(FolderList list, Folder folder)
    {
        if (folder == null)
            list.UnsortedCollapsed = !list.UnsortedCollapsed;
        else
            folder.Collapsed = !folder.Collapsed;
        Save();
    }

    // Loading a profile: makes sure Active mods has a folder with this name holding all the
    // profile's mods. Returns null if the name cannot be a folder name.
    public static Folder EnsureFolder(string name, List<ModItem> mods)
    {
        var list = Active;
        var folder = list.Find(name);
        if (folder == null)
        {
            if (ValidateName(list, name) != null)
                return null;
            folder = new Folder { Name = name.Trim() };
            list.Folders.Add(folder);
        }

        foreach (var mod in mods)
            folder.Mods[ModListOps.KeyOf(mod)] = Copy(mod);

        Save();
        return folder;
    }

    // A whole folder moved to the other list (>> or << with its header selected). The folder
    // leaves this list; its mods go into the other list's folder with the same name, which is
    // made if there is none.
    public static Folder MoveToOtherList(FolderList from, Folder folder)
    {
        var to = from.IsActive ? Available : Active;
        from.Folders.Remove(folder);

        var target = to.Find(folder.Name);
        if (target == null)
        {
            target = new Folder { Name = folder.Name, Collapsed = folder.Collapsed };
            to.Folders.Add(target);
        }

        foreach (var pair in folder.Mods)
        {
            if (to.IsActive)
                foreach (var other in to.Folders)
                    if (other != target)
                        other.Mods.Remove(pair.Key);
            target.Mods[pair.Key] = pair.Value;
        }

        Save();
        return target;
    }

    private static ModItem Copy(ModItem mod) => new ModItem(mod.Name, mod.PublishedFileId, mod.PublishedServiceName, mod.FriendlyName);

    private static void EnsureLoaded()
    {
        if (available == null)
            Load();
    }

    private static void Load()
    {
        available = new FolderList(false);
        active = new FolderList(true);
        activeGrouped = true;

        var path = FilePath;
        if (!File.Exists(path))
            return;

        try
        {
            var root = XDocument.Load(path).Root;
            if (root == null)
                return;

            activeGrouped = (string)root.Attribute("ActiveView") != "LoadOrder";

            var availableElement = root.Element("Available");
            var activeElement = root.Element("Active");
            if (availableElement != null || activeElement != null)
            {
                ReadList(availableElement, available, "Collapsed");
                ReadList(activeElement, active, "Collapsed");
                return;
            }

            // First version: one shared set of folders.
            available.UnsortedCollapsed = (bool?)root.Attribute("UnsortedCollapsed") ?? false;
            active.UnsortedCollapsed = (bool?)root.Attribute("UnsortedCollapsedActive") ?? false;
            ReadFolders(root, available, "Collapsed");
            var shared = new FolderList(true);
            ReadFolders(root, shared, "CollapsedActive");
            foreach (var folder in shared.Folders)
                if (folder.Mods.Count > 0)
                    active.Folders.Add(folder);
            Log.Info($"Mod folders: moved to separate Available and Active folders ({available.Folders.Count} and {active.Folders.Count})");
        }
        catch (Exception e)
        {
            available = new FolderList(false);
            active = new FolderList(true);
            Log.Error($"Failed to read the mod folders \"{path}\". Folders start empty", e);
            StorageBackup.KeepUnreadable(path);
        }
    }

    private static void ReadList(XElement element, FolderList list, string collapsedAttribute)
    {
        if (element == null)
            return;
        list.UnsortedCollapsed = (bool?)element.Attribute("UnsortedCollapsed") ?? false;
        ReadFolders(element, list, collapsedAttribute);
    }

    private static void ReadFolders(XElement parent, FolderList list, string collapsedAttribute)
    {
        foreach (var element in parent.Elements("Folder"))
        {
            var name = ((string)element.Attribute("Name"))?.Trim();
            if (string.IsNullOrEmpty(name) || list.Find(name) != null)
                continue;

            var folder = new Folder
            {
                Name = name,
                Collapsed = (bool?)element.Attribute(collapsedAttribute) ?? false,
            };
            foreach (var modElement in element.Elements("Mod"))
            {
                ulong.TryParse((string)modElement.Attribute("Id") ?? "0", NumberStyles.Integer, CultureInfo.InvariantCulture, out var id);
                var modName = (string)modElement.Attribute("Name");
                if (id == 0 && string.IsNullOrEmpty(modName))
                    continue;
                var mod = new ModItem(modName, id, (string)modElement.Attribute("Service"), (string)modElement.Attribute("FriendlyName"));
                folder.Mods[ModListOps.KeyOf(mod)] = mod;
            }

            list.Folders.Add(folder);
        }
    }

    private static XElement WriteList(string name, FolderList list)
    {
        var listElement = new XElement(name);
        listElement.SetAttributeValue("UnsortedCollapsed", list.UnsortedCollapsed);
        foreach (var folder in list.Folders)
        {
            var element = new XElement("Folder");
            element.SetAttributeValue("Name", folder.Name);
            element.SetAttributeValue("Collapsed", folder.Collapsed);
            foreach (var mod in folder.Mods.Values)
            {
                var modElement = new XElement("Mod");
                modElement.SetAttributeValue("Id", mod.PublishedFileId.ToString(CultureInfo.InvariantCulture));
                if (!string.IsNullOrEmpty(mod.PublishedServiceName))
                    modElement.SetAttributeValue("Service", mod.PublishedServiceName);
                if (!string.IsNullOrEmpty(mod.Name))
                    modElement.SetAttributeValue("Name", mod.Name);
                if (!string.IsNullOrEmpty(mod.FriendlyName))
                    modElement.SetAttributeValue("FriendlyName", mod.FriendlyName);
                element.Add(modElement);
            }

            listElement.Add(element);
        }

        return listElement;
    }

    private static void Save()
    {
        try
        {
            EnsureLoaded();
            var root = new XElement("Folders");
            root.SetAttributeValue("ActiveView", activeGrouped ? "Folders" : "LoadOrder");
            root.Add(WriteList("Available", available));
            root.Add(WriteList("Active", active));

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
            Log.Error("Failed to save the mod folders", e);
        }
    }
}
