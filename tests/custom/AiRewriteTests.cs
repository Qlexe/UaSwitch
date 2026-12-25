using System.Web.Script.Serialization;

namespace UaSwitch;

internal static class AiRewriteTests
{
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    private static void Reject(string json)
    {
        try { GeminiRewriteClient.ParseResponse(json); }
        catch (AiRewriteException) { return; }
        throw new Exception("Invalid or incomplete response accepted.");
    }

    public static int Main()
    {
        var options = new AiRewriteOptions();
        Check(!options.Enabled && options.Preview && options.Presets.Count == 4 && options.Valid(), "Safe defaults");
        var copy = options.Copy();
        copy.Presets[0].Name = "Моя команда";
        Check(copy.Presets[0].Name != options.Presets[0].Name, "Draft must not mutate live settings");
        copy.Presets.Add(new AiPreset { Name = "Перекласти", Prompt = "Переклади українською" });
        copy.DefaultPresetIndex = copy.Presets.Count - 1;
        copy.Direct = true; copy.Enabled = true;
        var json = new JavaScriptSerializer().Serialize(copy);
        var decoded = new JavaScriptSerializer().Deserialize<AiRewriteOptions>(json);
        Check(decoded.Valid() && decoded.Direct && decoded.Presets.Count == 5 && decoded.DefaultPresetIndex == 4, "Roundtrip");
        Check(!json.Contains("ApiKey") && !json.Contains("gemini-key"), "No secret in preferences");
        decoded.Presets.Clear();
        Check(!decoded.Valid(), "Enabled options cannot have zero presets");
        decoded.Enabled = false; decoded.DefaultPresetIndex = 0;
        Check(decoded.Valid(), "Disabled with no presets is valid");
        Check(!AiRewriteOptions.ValidModel("../secret") && !AiRewriteOptions.ValidModel("models/test?key=x") &&
            AiRewriteOptions.ValidModel(AiRewriteOptions.DefaultModel), "Model path validation");
        string request = GeminiRewriteClient.BuildRequest("Виправ", "Тест \"лапки\"\nновий рядок");
        var root = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(request);
        Check(root.ContainsKey("contents") && root.ContainsKey("systemInstruction") && !request.Contains("x-goog-api-key"), "Valid request; no key in body");
        Check(GeminiRewriteClient.ParseResponse("{\"candidates\":[{\"finishReason\":\"STOP\",\"content\":{\"parts\":[{\"thought\":true,\"text\":\"private\"},{\"text\":\"Привіт\"},{\"text\":\"!\"}]}}]}") == "Привіт!", "Response parts and thought exclusion");
        Reject("{\"candidates\":[{\"finishReason\":\"MAX_TOKENS\",\"content\":{\"parts\":[{\"text\":\"incomplete\"}]}}]}");
        Reject("{\"promptFeedback\":{\"blockReason\":\"SAFETY\"}}");
        Reject("not json");
        Reject("{\"candidates\":[{\"finishReason\":\"STOP\",\"content\":{\"parts\":[{\"text\":\"  \"}]}}]}");
        Console.WriteLine("AI rewrite tests passed");
        return 0;
    }
}
