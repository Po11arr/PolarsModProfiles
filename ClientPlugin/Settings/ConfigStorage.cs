using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Xml.Linq;
using VRage.FileSystem;

namespace PolarsModProfiles.Settings;

// Reads and writes the plugin config as simple XML: <Config><Name>value</Name>...</Config>.
// Written with System.Xml.Linq instead of the template's XmlSerializer: XmlSerializer cannot
// generate serializers for plugin types when Pulsar loads the plugin from memory, and then
// every setting silently falls back to its default. Each public read/write property of a
// simple type (bool, int, float, string, enum) is stored; missing or unreadable values keep
// their defaults, so an old, partial or corrupt file never stops the plugin.
public static class ConfigStorage
{
    private static readonly string ConfigFileName = string.Concat(Plugin.Name, ".cfg");

    private static string ConfigFilePath => Path.Combine(MyFileSystem.UserDataPath, "Storage", ConfigFileName);

    private static bool? isNewDeployment;

    // True if the config file did not exist yet when this was first read, which means a new
    // deployment. It keeps its value after the first save writes the file.
    public static bool IsNewDeployment => isNewDeployment ??= !File.Exists(ConfigFilePath);

    public static void Save(Config config)
    {
        var root = new XElement("Config");
        foreach (var property in StoredProperties())
        {
            var value = property.GetValue(config);
            if (value != null)
                root.Add(new XElement(property.Name, Convert.ToString(value, CultureInfo.InvariantCulture)));
        }

        var path = ConfigFilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var tmp = path + ".tmp";
        new XDocument(new XDeclaration("1.0", "utf-8", null), root).Save(tmp);
        if (File.Exists(path))
            File.Delete(path);
        File.Move(tmp, path);
    }

    public static Config Load()
    {
        _ = IsNewDeployment;

        var config = new Config();
        var path = ConfigFilePath;
        if (!File.Exists(path))
            return config;

        try
        {
            var root = XDocument.Load(path).Root;
            if (root == null)
                return config;

            foreach (var property in StoredProperties())
            {
                var element = root.Element(property.Name);
                if (element == null)
                    continue;

                try
                {
                    var type = property.PropertyType;
                    var value = type.IsEnum
                        ? Enum.Parse(type, element.Value.Trim(), true)
                        : Convert.ChangeType(element.Value.Trim(), type, CultureInfo.InvariantCulture);
                    property.SetValue(config, value);
                }
                catch (Exception e)
                {
                    Log.Error($"Config: ignored the unreadable value of {property.Name}", e);
                }
            }
        }
        catch (Exception e)
        {
            Log.Error($"Config: failed to read {path}, using defaults", e);
            StorageBackup.KeepUnreadable(path);
        }

        return config;
    }

    private static PropertyInfo[] StoredProperties()
    {
        var properties = typeof(Config).GetProperties(BindingFlags.Public | BindingFlags.Instance);
        return Array.FindAll(properties, p =>
            p.CanRead && p.CanWrite
            && (p.PropertyType == typeof(bool) || p.PropertyType == typeof(int) || p.PropertyType == typeof(float)
                || p.PropertyType == typeof(string) || p.PropertyType.IsEnum));
    }
}
