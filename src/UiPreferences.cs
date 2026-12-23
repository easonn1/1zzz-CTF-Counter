using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OneZzz;

public sealed class UiPreferences
{
    public const string DefaultMotto = "每一次突破，都算数。";
    public const string DefaultStudyMotto = "把时间，留给成长。";
    private static string DefaultPath => Path.Combine(DataHome.Root, "interface.json");
    private readonly string filePath;
    public string Motto { get; private set; }
    public string StudyMotto { get; private set; }
    public IReadOnlyList<string> CourseOrder { get; private set; }

    public UiPreferences(string? path = null)
    {
        filePath = path ?? DefaultPath;
        var settings = ReadSettings(filePath, true);
        Motto = ReadMotto(settings, "Motto", DefaultMotto);
        StudyMotto = ReadMotto(settings, "StudyMotto", DefaultStudyMotto);
        CourseOrder = ReadCourseOrder(settings);
    }

    private static JsonObject ReadSettings(string path, bool fallbackOnReadFailure = false)
    {
        try { return JsonNode.Parse(File.ReadAllText(path, Encoding.UTF8)) as JsonObject ?? new(); }
        catch (Exception ex) when (fallbackOnReadFailure || ex is JsonException or FileNotFoundException or DirectoryNotFoundException) { return new(); }
    }

    private static string ReadMotto(JsonObject settings, string key, string fallback)
    {
        var text = settings[key] is JsonValue value && value.TryGetValue<string>(out var raw) ? raw?.Trim() : null;
        return string.IsNullOrEmpty(text) || text.Length > 40 ? fallback : text;
    }

    public void SaveMotto(string text) => Save("Motto", text);
    public void SaveStudyMotto(string text) => Save("StudyMotto", text);

    private static IReadOnlyList<string> ReadCourseOrder(JsonObject settings)
    {
        if (settings["CourseOrder"] is not JsonArray array) return Array.Empty<string>();
        var ids = new List<string>();
        foreach (var item in array)
        {
            if (item is not JsonValue value || !value.TryGetValue<string>(out var id) || string.IsNullOrWhiteSpace(id))
                return Array.Empty<string>();
            ids.Add(id);
        }
        return Array.AsReadOnly(ids.Distinct(StringComparer.Ordinal).ToArray());
    }

    public void SaveCourseOrder(IEnumerable<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var order = ids.ToArray();
        if (order.Any(string.IsNullOrWhiteSpace)) throw new ArgumentException("课程顺序不能包含空白编号。", nameof(ids));
        SaveValue("CourseOrder", JsonSerializer.SerializeToNode(order.Distinct(StringComparer.Ordinal).ToArray())!);
    }

    private void Save(string key, string text)
    {
        var value = text?.Trim();
        if (string.IsNullOrEmpty(value) || value.Length > 40) throw new ArgumentException("座右铭请输入 1 至 40 个字符。", nameof(text));
        SaveValue(key, JsonValue.Create(value)!);
    }

    private void SaveValue(string key, JsonNode value)
    {
        var target = Path.GetFullPath(filePath);
        var settings = ReadSettings(target);
        settings["Motto"] ??= Motto;
        settings["StudyMotto"] ??= StudyMotto;
        settings["CourseOrder"] ??= JsonSerializer.SerializeToNode(CourseOrder);
        settings[key] = value;
        var temporaryDirectory = Path.Combine(Path.GetDirectoryName(target)!, "tmp");
        Directory.CreateDirectory(temporaryDirectory);
        var temporaryPath = Path.Combine(temporaryDirectory, $"interface-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(settings), new UTF8Encoding(false));
            File.Move(temporaryPath, target, true);
            Motto = ReadMotto(settings, "Motto", DefaultMotto);
            StudyMotto = ReadMotto(settings, "StudyMotto", DefaultStudyMotto);
            CourseOrder = ReadCourseOrder(settings);
        }
        finally
        {
            try { File.Delete(temporaryPath); } catch { }
        }
    }
}
