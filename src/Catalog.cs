using System.Text.Json;
using System.Windows;

namespace OneZzz;

public static class Catalog
{
    public static readonly string[] Forensics = ["计算机取证", "手机取证", "服务器取证", "内存取证", "磁盘取证", "网络取证", "日志取证", "数据库取证", "云取证"];
    public static IReadOnlyList<ToolEntry> Tools()
    {
        using var stream = Application.GetResourceStream(new Uri("pack://application:,,,/1zzzCTF;component/Assets/tools.json")).Stream;
        return JsonSerializer.Deserialize<List<ToolEntry>>(stream)!;
    }
    public static void Initialize(IChallengeStore store, bool seedTools)
    {
        using var initialization = (store as SqliteStore)?.SuspendHistory();
        string[][] names = [["栈溢出", "堆利用", "格式化字符串"], ["静态分析", "动态调试", "脱壳"], ["RSA", "对称密码", "格密码"], ["隐写", "流量分析", "密码爆破", "取证"], ["SQL 注入", "文件上传", "反序列化"]];
        Branch Ensure(string track, string name, long? parent = null)
        {
            var existing = store.GetBranches(track).FirstOrDefault(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (existing is null) return store.SaveBranch(new(0, track, name, parent));
            return parent is not null && existing.ParentId is null ? store.SaveBranch(existing with { ParentId = parent }) : existing;
        }
        for (int i = 0; i < Tracks.All.Length; i++)
            foreach (var name in names[i]) Ensure(Tracks.All[i], name);
        (string parent, string[] children)[] misc = [("隐写", ["图片隐写", "音频隐写", "文本隐写", "文件隐写"]), ("流量分析", ["HTTP流量", "USB流量", "DNS流量", "无线流量"]), ("密码爆破", ["压缩包密码", "哈希破解", "文档密码"]), ("取证", Forensics)];
        foreach (var (name, children) in misc)
        {
            var parent = Ensure("Misc", name);
            foreach (var child in children) Ensure("Misc", child, parent.Id);
        }
        if (!seedTools) return;
        var existing = store.GetTools().Select(t => t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var tool in Tools()) if (existing.Add(tool.Name)) store.SaveTool(tool);
    }
}
