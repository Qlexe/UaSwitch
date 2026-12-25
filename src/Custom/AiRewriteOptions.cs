using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace UaSwitch;

public sealed class AiPreset
{
    public string Name { get; set; } = "";
    public string Prompt { get; set; } = "";
    public AiPreset Copy() => new() { Name = Name, Prompt = Prompt };
}

public sealed class AiRewriteOptions
{
    public const string DefaultModel = "gemini-3.5-flash-lite";
    public const int MaxPresets = 30;
    public const int MaxSourceLength = 16000;
    public bool Enabled { get; set; }
    public bool ShowOnSelection { get; set; } = true;
    public bool Direct { get; set; }
    public bool Preview { get; set; } = true;
    public string Model { get; set; } = DefaultModel;
    public int DefaultPresetIndex { get; set; }
    public List<AiPreset> Presets { get; set; } = Defaults();

    internal static List<AiPreset> Defaults() => new()
    {
        new() { Name = "Виправити помилки", Prompt = "Виправ граматику, орфографію та пунктуацію. Збережи зміст, тон і мову." },
        new() { Name = "Скоротити", Prompt = "Скороти текст, залишивши основний зміст. Збережи мову оригіналу." },
        new() { Name = "Діловий стиль", Prompt = "Перепиши в професійному, зрозумілому та ввічливому стилі. Збережи факти й мову." },
        new() { Name = "Дружній стиль", Prompt = "Перепиши природно, просто й доброзичливо. Збережи зміст і мову." }
    };

    internal static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "UaSwitch");
    private static string FilePath => Path.Combine(Folder, "ai-settings.json");
    internal static string KeyPath => Path.Combine(Folder, "gemini-key.dpapi");

    internal static bool ValidModel(string? name) =>
        !string.IsNullOrEmpty(name) && Regex.IsMatch(name, @"\A[a-zA-Z0-9][a-zA-Z0-9._-]{0,80}\z");

    internal bool Valid() => ValidModel(Model) && Presets != null &&
        Presets.Count <= MaxPresets && (!Enabled || Presets.Count > 0) &&
        Presets.All(p => p != null && !string.IsNullOrWhiteSpace(p.Name) && p.Name.Length <= 70 &&
            !string.IsNullOrWhiteSpace(p.Prompt) && p.Prompt.Length <= 4000) &&
        (Presets.Count == 0 ? DefaultPresetIndex == 0 : DefaultPresetIndex >= 0 && DefaultPresetIndex < Presets.Count);

    internal AiRewriteOptions Copy() => new()
    {
        Enabled = Enabled, ShowOnSelection = ShowOnSelection, Direct = Direct, Preview = Preview,
        Model = Model, DefaultPresetIndex = DefaultPresetIndex, Presets = Presets.Select(p => p.Copy()).ToList()
    };

    internal static AiRewriteOptions Load()
    {
        try
        {
            var value = new JavaScriptSerializer().Deserialize<AiRewriteOptions>(File.ReadAllText(FilePath));
            if (value != null && value.Valid()) return value;
        }
        catch { /* відсутній чи пошкоджений файл; ШІ вимкнений */ }
        return new AiRewriteOptions();
    }

    internal void Save()
    {
        if (!Valid()) throw new InvalidOperationException("Некоректні налаштування ШІ.");
        WriteAtomic(FilePath, Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(this)));
    }

    internal void Assign(AiRewriteOptions other)
    {
        Enabled = other.Enabled; ShowOnSelection = other.ShowOnSelection;
        Direct = other.Direct; Preview = other.Preview; Model = other.Model;
        DefaultPresetIndex = other.DefaultPresetIndex; Presets = other.Presets.Select(p => p.Copy()).ToList();
    }

    internal static void WriteAtomic(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Folder);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, bytes);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

internal static class AiKeyStore
{
    internal static string Read()
    {
        if (!File.Exists(AiRewriteOptions.KeyPath)) return "";
        return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(AiRewriteOptions.KeyPath), null, DataProtectionScope.CurrentUser));
    }

    internal static void Save(string key)
    {
        if (string.IsNullOrEmpty(key)) { if (File.Exists(AiRewriteOptions.KeyPath)) File.Delete(AiRewriteOptions.KeyPath); return; }
        AiRewriteOptions.WriteAtomic(AiRewriteOptions.KeyPath,
            ProtectedData.Protect(Encoding.UTF8.GetBytes(key), null, DataProtectionScope.CurrentUser));
    }
}
