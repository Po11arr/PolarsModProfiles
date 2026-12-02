using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using ModItem = VRage.Game.MyObjectBuilder_Checkpoint.ModItem;

namespace PolarsModProfiles.Profiles;

// Mod list text formats. Written and read with System.Xml.Linq and plain strings:
// XmlSerializer cannot generate serializers for plugin types when Pulsar loads the plugin
// from memory.
//
// XML: the <Mods><ModItem> list of a world's Sandbox_config.sbc. Lossless.
// Links: one Steam Workshop link per line. Local and mod.io mods have no Steam link and are
// written as comment lines, so a links export is for sharing, not a full backup.
internal static class ModListFormats
{
    private const string SteamService = "Steam";
    private const string SteamLink = "https://steamcommunity.com/sharedfiles/filedetails/?id=";

    private static readonly Regex LinkId = new Regex(@"[?&]id=(\d+)", RegexOptions.Compiled);
    private static readonly Regex BareId = new Regex(@"^\s*(\d{4,20})\s*$", RegexOptions.Compiled);

    #region XML

    public static XDocument ToXmlDocument(List<ModItem> mods)
    {
        var root = new XElement("Mods");
        foreach (var mod in mods)
        {
            var item = new XElement("ModItem");
            if (!string.IsNullOrEmpty(mod.FriendlyName))
                item.SetAttributeValue("FriendlyName", mod.FriendlyName);
            if (!string.IsNullOrEmpty(mod.Name))
                item.Add(new XElement("Name", mod.Name));
            item.Add(new XElement("PublishedFileId", mod.PublishedFileId.ToString(CultureInfo.InvariantCulture)));
            if (!string.IsNullOrEmpty(mod.PublishedServiceName))
                item.Add(new XElement("PublishedServiceName", mod.PublishedServiceName));
            root.Add(item);
        }

        return new XDocument(new XDeclaration("1.0", "utf-8", null), root);
    }

    public static string ToXml(List<ModItem> mods)
    {
        var doc = ToXmlDocument(mods);
        var text = new StringBuilder();
        using (var writer = new Utf8StringWriter(text))
            doc.Save(writer);
        return text.ToString();
    }

    // Reads every <ModItem> under the element, at any depth, so a whole Sandbox_config.sbc
    // works as well as a bare <Mods> list. Malformed entries are skipped and logged.
    public static List<ModItem> FromXml(XElement root, string source)
    {
        var mods = new List<ModItem>();
        foreach (var item in root.DescendantsAndSelf("ModItem"))
        {
            var idText = (string)item.Element("PublishedFileId") ?? "0";
            if (!ulong.TryParse(idText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
            {
                Log.Info($"{source}: skipped a mod with an invalid PublishedFileId \"{idText}\"");
                continue;
            }

            // Dependencies the game added to a world itself (MyWorkshop.AddModDependencies).
            // Vanilla hides these on the mod screen and adds them again when the world loads.
            if (string.Equals(((string)item.Element("IsDependency"))?.Trim(), "true", StringComparison.OrdinalIgnoreCase))
                continue;

            var modName = ((string)item.Element("Name"))?.Trim();
            if (id == 0 && string.IsNullOrEmpty(modName))
            {
                Log.Info($"{source}: skipped a local mod with no Name");
                continue;
            }

            var service = ((string)item.Element("PublishedServiceName"))?.Trim();
            if (string.IsNullOrEmpty(service))
                service = null; // filled in below
            var friendlyName = (string)item.Attribute("FriendlyName");

            mods.Add(new ModItem(modName, id, service, friendlyName));
        }

        // Older Sandbox_config.sbc files and hand-written lists leave out PublishedServiceName.
        // Vanilla's MyGuiScreenMods fills in the default service for those, so do the same:
        // otherwise the same mod would have a different key here than in the Active mods.
        ModListOps.FillMissingServiceNames(mods, ModListOps.DefaultServiceName);
        return mods;
    }

    #endregion

    #region Links

    public static string ToLinks(List<ModItem> mods, out int skipped)
    {
        skipped = 0;
        var text = new StringBuilder();
        foreach (var mod in mods)
        {
            var name = ModListOps.DisplayName(mod);
            if (mod.PublishedFileId != 0 && string.Equals(mod.PublishedServiceName, SteamService, StringComparison.OrdinalIgnoreCase))
            {
                text.Append(SteamLink).Append(mod.PublishedFileId.ToString(CultureInfo.InvariantCulture));
                text.Append("  # ").AppendLine(name);
            }
            else
            {
                skipped++;
                var kind = mod.PublishedFileId == 0 ? "local mod" : $"{mod.PublishedServiceName} mod {mod.PublishedFileId}";
                text.Append("# No Steam link (").Append(kind).Append("): ").AppendLine(name);
            }
        }

        return text.ToString();
    }

    #endregion

    #region Import

    // Reads a mod list from pasted or loaded text: XML (a <Mods> list, loose <ModItem>
    // elements or a whole Sandbox_config.sbc) or text with Steam Workshop links or bare IDs.
    // Returns null with a reason if nothing usable was found.
    public static List<ModItem> Parse(string text, string source, out string error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "There is nothing to import.";
            return null;
        }

        var mods = text.IndexOf("<ModItem", StringComparison.Ordinal) >= 0
            ? ParseXmlText(text, source, out error)
            : ParseLinks(text);

        if (mods == null)
            return null;

        mods = ModListOps.Distinct(mods);
        if (mods.Count == 0)
        {
            error = "No mods were found. Paste a <Mods> list from a world's Sandbox_config.sbc, or Steam Workshop links.";
            return null;
        }

        return mods;
    }

    private static List<ModItem> ParseXmlText(string text, string source, out string error)
    {
        error = null;
        XElement root;
        try
        {
            root = XDocument.Parse(text).Root;
        }
        catch (XmlException)
        {
            // Loose <ModItem> elements without a single root element.
            try
            {
                root = XElement.Parse("<Mods>" + StripDeclaration(text) + "</Mods>");
            }
            catch (XmlException e)
            {
                error = $"The XML could not be read: {e.Message}";
                return null;
            }
        }

        return root == null ? new List<ModItem>() : FromXml(root, source);
    }

    private static string StripDeclaration(string text)
    {
        var start = text.IndexOf("<?xml", StringComparison.Ordinal);
        if (start < 0)
            return text;
        var end = text.IndexOf("?>", start, StringComparison.Ordinal);
        return end < 0 ? text : text.Remove(start, end + 2 - start);
    }

    private static List<ModItem> ParseLinks(string text)
    {
        var mods = new List<ModItem>();
        using (var reader = new StringReader(text))
        {
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                var content = line;
                var comment = line.IndexOf('#');
                if (comment >= 0)
                    content = line.Substring(0, comment);

                var match = LinkId.Match(content);
                if (!match.Success)
                    match = BareId.Match(content);
                if (!match.Success)
                    continue;

                if (!ulong.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) || id == 0)
                    continue;

                var name = comment >= 0 ? line.Substring(comment + 1).Trim() : null;
                mods.Add(new ModItem(null, id, SteamService, string.IsNullOrEmpty(name) ? null : name));
            }
        }

        return mods;
    }

    #endregion

    private sealed class Utf8StringWriter : StringWriter
    {
        public Utf8StringWriter(StringBuilder sb) : base(sb, CultureInfo.InvariantCulture)
        {
        }

        public override Encoding Encoding => Encoding.UTF8;
    }
}
