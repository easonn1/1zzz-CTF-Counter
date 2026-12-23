namespace OneZzz;

// UI 预览数据仅存于内存，避免写入用户正式数据库。
public sealed class DemoStore : IChallengeStore
{
    readonly List<Branch> branches = [];
    readonly List<Challenge> challenges = [];
    readonly List<ToolEntry> tools = [];
    readonly List<ToolUse> uses = [];

    public DemoStore()
    {
        string[][] names = [["栈溢出", "堆利用", "格式化字符串"], ["静态分析", "动态调试", "脱壳"],
            ["RSA", "对称密码", "格密码"], ["隐写", "流量分析", "取证"], ["SQL 注入", "文件上传", "反序列化"]];
        for (int t = 0; t < Tracks.All.Length; t++)
            foreach (var name in names[t]) branches.Add(new(branches.Count + 1, Tracks.All[t], name));
        (string title, string track, int branch, int stars, int age, string source)[] samples = [
            ("ret2win", "Pwn", 1, 1, 0, "picoCTF · 栈入门"),
            ("babyheap", "Pwn", 2, 3, 1, "BUUCTF · 堆练习"),
            ("format_me", "Pwn", 3, 2, 3, "练习集 · 格式化字符串"),
            ("迷宫 maze", "Reverse", 4, 2, 0, "BUUCTF · 逆向入门"),
            ("easy_unpack", "Reverse", 6, 3, 4, "练习集 · 壳分析"),
            ("baby_rsa", "Crypto", 7, 2, 0, "CryptoHack · RSA"),
            ("CBC bit flip", "Crypto", 8, 3, 6, "练习集 · 分组密码"),
            ("lattice garden", "Crypto", 9, 5, 8, "练习集 · 格密码"),
            ("hidden_pixels", "Misc", 10, 2, 2, "picoCTF · 图像隐写"),
            ("traffic_echo", "Misc", 11, 3, 12, "练习集 · 流量分析"),
            ("ez_sql", "Web", 13, 2, 3, "攻防世界 · SQL"),
            ("upload_lab", "Web", 14, 3, 20, "练习集 · 文件上传"),
            ("vm_crack", "Reverse", 5, 4, -1, "练习集 · 正在分析"),
            ("heap_paradise", "Pwn", 2, 4, -1, "练习集 · 正在调试")];
        foreach (var s in samples) challenges.Add(new() { Title = s.title, Direction = s.track, BranchId = s.branch,
            Difficulty = s.stars <= 2 ? 1 : s.stars == 3 ? 2 : 3, Solved = s.age >= 0, CompletedOn = s.age < 0 ? null : DateOnly.FromDateTime(DateTime.Today).AddDays(-s.age), Source = s.source });
    }

    public IReadOnlyList<Branch> GetBranches(string? direction = null) => branches.Where(b => direction is null || b.Direction == direction).ToList();
    public Branch SaveBranch(Branch branch)
    {
        if (string.IsNullOrWhiteSpace(branch.Name)) throw new ArgumentException("请输入分支名称。");
        if (branches.Any(b => b.Id != branch.Id && b.Direction == branch.Direction && b.Name == branch.Name.Trim())) throw new ArgumentException("这个分支已存在。");
        var saved = branch with { Id = branch.Id == 0 ? branches.Select(b => b.Id).DefaultIfEmpty().Max() + 1 : branch.Id, Name = branch.Name.Trim() };
        branches.RemoveAll(b => b.Id == saved.Id); branches.Add(saved); return saved;
    }
    public void DeleteBranch(long id) { branches.RemoveAll(b => b.Id == id); for (int i = 0; i < branches.Count; i++) if (branches[i].ParentId == id) branches[i] = branches[i] with { ParentId = null }; for (int i = 0; i < challenges.Count; i++) if (challenges[i].BranchId == id) challenges[i] = challenges[i] with { BranchId = null }; }
    public IReadOnlyList<Challenge> GetChallenges(ChallengeFilter? filter = null)
    {
        var f = filter ?? new();
        var branchIds = f.BranchId is long root ? BranchTree.Ids(branches, root) : null;
        return challenges.Where(c => (f.Direction is null || c.Direction == f.Direction) && (branchIds is null || c.BranchId is long id && branchIds.Contains(id))
            && (f.Difficulty is null || c.Difficulty == f.Difficulty) && (f.Solved is null || c.Solved == f.Solved)
            && (string.IsNullOrWhiteSpace(f.Search) || $"{c.Title} {c.Source} {c.Notes} {c.Group}".Contains(f.Search, StringComparison.OrdinalIgnoreCase))
            && (f.From is null || c.CompletedOn >= f.From) && (f.To is null || c.CompletedOn <= f.To))
            .OrderByDescending(c => c.CompletedOn).ThenByDescending(c => c.CreatedAt).ToList();
    }
    public bool HasDuplicate(Challenge c) => challenges.Any(x => x.Id != c.Id && x.Direction == c.Direction && x.Title.Equals(c.Title, StringComparison.OrdinalIgnoreCase) && x.Source.Equals(c.Source, StringComparison.OrdinalIgnoreCase) && x.Group.Equals(c.Group, StringComparison.OrdinalIgnoreCase));
    public Challenge SaveChallenge(Challenge c)
    {
        if (c.Difficulty is < 1 or > 3) throw new ArgumentException("难度必须为 1 至 3 星。");
        challenges.RemoveAll(x => x.Id == c.Id); challenges.Add(c);
        uses.RemoveAll(u => u.ChallengeId == c.Id);
        foreach (var id in c.ToolIds.Distinct()) uses.Add(new() { ToolId = id, ChallengeId = c.Id, UsedOn = c.CompletedOn ?? DateOnly.FromDateTime(c.CreatedAt) });
        return c;
    }
    public IReadOnlyList<Challenge> SaveChallenges(IReadOnlyList<Challenge> items)
    {
        if (items.Count is < 1 or > 500 || items.Any(c => string.IsNullOrWhiteSpace(c.Title) || c.Difficulty is < 1 or > 3)) throw new ArgumentException("请录入1—500道有效题目。");
        return items.Select(SaveChallenge).ToList();
    }
    public void DeleteChallenge(string id) => challenges.RemoveAll(c => c.Id == id);
    public Stats GetStats(DateOnly? today = null)
    {
        var day = today ?? DateOnly.FromDateTime(DateTime.Today);
        var done = challenges.Where(c => c.Solved).ToList();
        var monday = day.AddDays(-((int)day.DayOfWeek + 6) % 7);
        return new(done.Count, done.Count(c => c.CompletedOn == day), done.Count(c => c.CompletedOn >= monday && c.CompletedOn <= day),
            done.Count(c => c.CompletedOn >= new DateOnly(day.Year, day.Month, 1) && c.CompletedOn <= day), challenges.Count - done.Count,
            Tracks.All.ToDictionary(t => t, t => done.Count(c => c.Direction == t)), branches.ToDictionary(b => b.Id, b => done.Count(c => c.BranchId == b.Id)),
            Enumerable.Range(1, 3).ToDictionary(d => d, d => done.Count(c => c.Difficulty == d)));
    }
    public void ExportCsv(string path, ChallengeFilter? filter = null) => throw new NotSupportedException("界面预览不导出演示数据。");
    public void ExportJson(string path) => throw new NotSupportedException("界面预览不备份演示数据。");
    public BackupData ReadBackup(string path) => throw new NotSupportedException("界面预览不恢复数据。");
    public string RestoreBackup(BackupData backup) => throw new NotSupportedException("界面预览不恢复数据。");
    public IReadOnlyList<ToolEntry> GetTools(string? search = null) => tools.Where(t => string.IsNullOrWhiteSpace(search) || $"{t.Name} {t.Category} {t.Purpose}".Contains(search, StringComparison.OrdinalIgnoreCase)).OrderBy(t => t.Name).ToList();
    public ToolEntry SaveTool(ToolEntry tool) { if (string.IsNullOrWhiteSpace(tool.Name) || tool.Progress is < 0 or > 100) throw new ArgumentException("工具名称和进度无效。"); tools.RemoveAll(t => t.Id == tool.Id); tools.Add(tool); return tool; }
    public void DeleteTool(string id) { tools.RemoveAll(t => t.Id == id); uses.RemoveAll(u => u.ToolId == id); }
    public IReadOnlyList<ToolUse> GetToolUses(string? toolId = null) => uses.Where(u => toolId is null || u.ToolId == toolId).ToList();
    public ToolUse SaveToolUse(ToolUse use) { uses.RemoveAll(u => u.Id == use.Id); uses.Add(use); return use; }
    public void DeleteToolUse(string id) => uses.RemoveAll(u => u.Id == id);
    public void ExportToolsCsv(string path) => throw new NotSupportedException("预览不导出演示工具。");
    public void Dispose() { }
}
