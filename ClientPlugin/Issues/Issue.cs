using ModItem = VRage.Game.MyObjectBuilder_Checkpoint.ModItem;

namespace PolarsModProfiles.Issues;

// Listed in this order, most severe first. Each kind is one group in the issue list.
internal enum IssueKind
{
    Unavailable,       // includes local mod folders that are missing: the mod cannot load
    MissingDependency,
    NotDownloaded,
    Conflict,
    NotScanned,        // left out of the conflict scan (old single-file format, or no folder)
}

// One problem found by the issue check.
internal sealed class Issue
{
    public IssueKind Kind;
    public ModItem Mod;       // the mod the issue is about (a missing dependency is the dependency itself)
    public string ModName;
    public string Text;
    public string Details;    // longer text for the tooltip, or null
    public bool Installed;    // MissingDependency: already downloaded
    public string IgnoreKey;  // stable key, so an ignored issue stays ignored across restarts
}
