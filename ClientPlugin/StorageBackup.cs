using System;
using System.IO;

namespace PolarsModProfiles;

// A storage file that could not be read is copied aside before the plugin starts over with
// defaults, so the next save does not destroy what the player had.
internal static class StorageBackup
{
    public static void KeepUnreadable(string path)
    {
        try
        {
            if (!File.Exists(path))
                return;

            var copy = path + ".unreadable-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            File.Copy(path, copy, overwrite: true);
            Log.Info($"Kept a copy of the unreadable file as \"{copy}\"");
        }
        catch (Exception e)
        {
            Log.Error($"Failed to keep a copy of the unreadable file \"{path}\"", e);
        }
    }
}
