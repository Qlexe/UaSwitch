namespace UaSwitch;

internal static class EarlyLayoutTests
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public static int Main()
    {
        var detector = new AutoDetector();
        detector.Load();
        Check(detector.ShouldSwitchEarly("gh", "пр", false, 2), "EN -> UA after 2 letters");
        Check(detector.ShouldSwitchEarly("yt", "не", false, 2), "Another frequent UA prefix");
        Check(detector.ShouldSwitchEarly("рш", "hi", true, 2), "UA -> EN after 2 letters");
        Check(!detector.ShouldSwitchEarly("gh", "пр", false, 4), "Configured minimum respected");
        Check(!detector.ShouldSwitchEarly("g", "п", false, 2), "One letter must never switch");
        Check(!detector.ShouldSwitchEarly("ok", "щл", false, 2), "Frequent valid word preserved");
        Check(!detector.ShouldSwitchEarly("ру", "he", true, 2), "Ambiguous prefix preserved");
        Check(!detector.ShouldSwitchEarly("GH", "ПР", false, 2), "Abbreviations preserved");
        Check(!detector.ShouldSwitchEarly("g1", "п1", false, 2), "Digits preserved");
        Check(EarlyLayoutPolicy.ClampMin(0) == 2 && EarlyLayoutPolicy.ClampMin(20) == 5, "Setting bounds");
        Console.WriteLine("Early layout tests passed");
        return 0;
    }
}
