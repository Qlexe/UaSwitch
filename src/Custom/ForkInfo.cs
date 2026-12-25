namespace UaSwitch;

internal static class ForkInfo
{
    public const string ReleasePrefix = "https://github.com/Qlexe/UaSwitch/releases/";
    public const string ReleasesUrl = ReleasePrefix + "latest";
    public const string ApiUrl = "https://api.github.com/repos/Qlexe/UaSwitch/releases/latest";

    public static string BaseVersion
    {
        get
        {
            var version = Updater.Current;
            return $"{version.Major}.{version.Minor}.{version.Build}";
        }
    }
}
