using System;
using VRage.Utils;

namespace PolarsModProfiles;

internal static class Log
{
    private const string Prefix = "[PolarsModProfiles] ";

    public static void Info(string message) => MyLog.Default.WriteLine(Prefix + message);

    public static void Error(string message, Exception e) =>
        MyLog.Default.WriteLine(Prefix + "ERROR: " + message + Environment.NewLine + e);
}
