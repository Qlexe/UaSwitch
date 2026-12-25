using System;

namespace UaSwitch;

internal static class UpdaterTests
{
    public static int Main()
    {
        var ownRelease = Updater.Parse("{\"tag_name\":\"0.14.0.2\",\"html_url\":\"https://github.com/Qlexe/UaSwitch/releases/tag/0.14.0.2\",\"body\":\"Fixes\"}");
        if (ownRelease == null || ownRelease.Version != new Version(0, 14, 0, 2) || !ownRelease.Url.StartsWith(ForkInfo.ReleasePrefix))
            throw new Exception("Own release parsed incorrectly");
        var foreign = Updater.Parse("{\"tag_name\":\"v0.15.0\",\"html_url\":\"https://github.com/uaswitch/UaSwitch/releases/tag/v0.15.0\"}");
        if (foreign == null || foreign.Url != ForkInfo.ReleasesUrl)
            throw new Exception("Updater opened a foreign release");
        if (Updater.Parse("{\"tag_name\":\"broken\"}") != null)
            throw new Exception("Malformed release tag accepted");
        Console.WriteLine("UaSwitch+ updater tests passed");
        return 0;
    }
}
