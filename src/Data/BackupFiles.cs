using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace OneZzz;

public sealed partial class SqliteStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public void ExportCsv(string path, ChallengeFilter? filter = null)
    {
        var branches = GetBranches().ToDictionary(b => b.Id);
        string BranchPath(long id)
        {
            var names = new Stack<string>();
            var visited = new HashSet<long>();
            while (branches.TryGetValue(id, out var branch))
            {
                if (!visited.Add(id)) throw new ArgumentException("题型层级存在循环。");
                names.Push(branch.Name);
                if (branch.ParentId is not long parent) break;
                id = parent;
            }
            return string.Join(" / ", names);
        }
        var tools = GetTools().ToDictionary(t => t.Id, t => t.Name);
        using var writer = OpenCsv(path);
        writer.WriteLine("题目ID,题名,方向,题型,难度,状态,完成日期,来源,链接,备注,创建时间,题组,工具");
        foreach (var c in GetChallenges(filter))
            writer.WriteLine(string.Join(",", new[] { c.Id, c.Title, c.Direction,
                c.BranchId is long id ? BranchPath(id) : "", c.Difficulty.ToString(),
                c.Solved ? "已完成" : "进行中", c.CompletedOn?.ToString("yyyy-MM-dd") ?? "",
                c.Source, c.Link, c.Notes, c.CreatedAt.ToString("O"), c.Group,
                string.Join("; ", c.ToolIds.Select(id => tools[id])) }.Select(CsvCell)));
    }

    private StreamWriter OpenCsv(string path)
    {
        var target = Path.GetFullPath(path);
        if (!Path.GetExtension(target).Equals(".csv", StringComparison.OrdinalIgnoreCase)
            || target.Equals(databasePath, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("请选择独立的 .csv 文件。", nameof(path));
        return new StreamWriter(target, false, new UTF8Encoding(true));
    }

    private static string CsvCell(string value)
    {
        var first = value.TrimStart();
        if (first.Length > 0 && "=+-@".Contains(first[0]) || value.StartsWith('\t') || value.StartsWith('\r') || value.StartsWith('\n'))
            value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    public void ExportJson(string path)
    {
        var target = Path.GetFullPath(path);
        var dataDirectory = Path.GetDirectoryName(databasePath)!;
        var relative = Path.GetRelativePath(dataDirectory, target).Replace('\\', '/');
        var protectedFiles = new[] { "interface.json", "study-timer.json", "preview-position.json", "orb-position.json",
            "data-home.json", "tmp/last-startup.json" };
        if (string.Equals(target, databasePath, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(Path.GetExtension(target), ".json", StringComparison.OrdinalIgnoreCase)
            || protectedFiles.Contains(relative, StringComparer.OrdinalIgnoreCase)
            || relative.StartsWith("branding/", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("请选择独立的 .json 备份文件，不能覆盖数据库、日志或应用设置。", nameof(path));
        var content = JsonSerializer.Serialize(new BackupData(5, DateTime.Now, GetBranches().ToList(), GetChallenges().ToList())
            { Tools = GetTools().ToList(), ToolUses = GetToolUses().ToList(), Courses = GetCourses().ToList(), StudyRecords = GetStudyRecords().ToList() }, JsonOptions);
        var temporaryDirectory = Path.Combine(Path.GetDirectoryName(target)!, "tmp");
        Directory.CreateDirectory(temporaryDirectory);
        var staging = Path.Combine(temporaryDirectory, $"backup-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(staging, content, new UTF8Encoding(false));
            File.Move(staging, target, true);
        }
        finally { try { File.Delete(staging); } catch { } }
    }

    public BackupData ReadBackup(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
        var backup = document.RootElement.Deserialize<BackupData>(JsonOptions) ?? throw new ArgumentException("备份文件为空。");
        if (backup.Version == 5 && (!document.RootElement.TryGetProperty("Courses", out _)
            || !document.RootElement.TryGetProperty("StudyRecords", out _)))
            throw new ArgumentException("新版备份缺少课程或学习记录字段。");
        return ValidateBackup(backup);
    }

    private static BackupData ValidateBackup(BackupData backup)
    {
        if (backup.Version is not (1 or 2 or 3 or 4 or 5) || backup.Branches is null || backup.Challenges is null || backup.ExportedAt == default
            || backup.Tools is null || backup.ToolUses is null || backup.Courses is null || backup.StudyRecords is null)
            throw new ArgumentException("备份版本或内容无效。");
        var branches = backup.Branches.ToList();
        var challenges = backup.Challenges.ToList();
        foreach (var b in branches)
        {
            if (b is null || b.Id <= 0 || string.IsNullOrWhiteSpace(b.Name)) throw new ArgumentException("备份包含无效分支。");
            CheckDirection(b.Direction);
        }
        if (branches.Select(b => b.Id).Distinct().Count() != branches.Count
            || branches.Select(b => b.Direction + "\0" + b.Name.Trim().ToUpperInvariant()).Distinct().Count() != branches.Count)
            throw new ArgumentException("备份包含重复分支。");
        branches = OrderBranches(branches);
        if (challenges.Any(c => c is null || c.Id is null) || challenges.Select(c => c.Id.ToUpperInvariant()).Distinct().Count() != challenges.Count)
            throw new ArgumentException("备份包含无效或重复题目。");
        if (backup.Version == 1)
        {
            if (challenges.Any(c => c.Difficulty is < 1 or > 5)) throw new ArgumentException("旧版备份难度必须为 1 至 5。");
            challenges = challenges.Select(c => c with { Difficulty = c.Difficulty <= 2 ? 1 : c.Difficulty == 3 ? 2 : 3 }).ToList();
        }
        challenges = challenges.Select(c => ValidateChallenge(c, branches, false)).ToList();
        var tools = backup.Tools.Select(ValidateTool).ToList();
        var uses = backup.ToolUses.Select(ValidateToolUse).ToList();
        if (tools.Select(t => t.Id).Distinct().Count() != tools.Count
            || tools.Select(t => t.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != tools.Count
            || uses.Select(u => u.Id).Distinct().Count() != uses.Count)
            throw new ArgumentException("备份中工具或使用记录重复。");
        var toolIds = tools.Select(t => t.Id).ToHashSet();
        var challengeMap = challenges.ToDictionary(c => c.Id);
        if (challenges.Any(c => c.ToolIds.Any(id => !toolIds.Contains(id)))
            || uses.Any(u => !toolIds.Contains(u.ToolId) || u.ChallengeId is not null && !challengeMap.ContainsKey(u.ChallengeId)))
            throw new ArgumentException("备份引用了不存在的工具或题目。");
        var linked = uses.Where(u => u.ChallengeId is not null).ToList();
        if (linked.Select(u => (u.ToolId, u.ChallengeId)).Distinct().Count() != linked.Count
            || linked.Any(u => !challengeMap[u.ChallengeId!].ToolIds.Contains(u.ToolId)
                || u.UsedOn != ChallengeUseDate(challengeMap[u.ChallengeId!]))
            || challenges.Sum(c => c.ToolIds.Count) != linked.Count)
            throw new ArgumentException("备份中题目与工具使用关联不一致。");
        var courses = backup.Courses.Select(ValidateCourse).ToList();
        if (courses.Select(c => c.Id).Distinct().Count() != courses.Count
            || courses.Select(c => (c.Subject.ToUpperInvariant(), c.Name.ToUpperInvariant())).Distinct().Count() != courses.Count)
            throw new ArgumentException("备份中课程编号或同分类课程名重复。");
        var courseIds = courses.Select(c => c.Id).ToHashSet();
        var records = backup.StudyRecords.Select(r => ValidateStudyRecord(r, courseIds)).ToList();
        if (records.Select(r => r.Id).Distinct().Count() != records.Count) throw new ArgumentException("备份中学习记录编号重复。");
        return backup with { Version = 5, Branches = branches.Select(b => b with { Name = b.Name.Trim() }).ToList(),
            Challenges = challenges, Tools = tools, ToolUses = uses, Courses = courses, StudyRecords = records };
    }

    public string RestoreBackup(BackupData backup)
    {
        var valid = ValidateBackup(backup);
        var oldPath = SaveDatabaseBackup("before-restore");
        using var transaction = db.BeginTransaction();
        Execute("DELETE FROM study_records; DELETE FROM courses; DELETE FROM tool_uses; DELETE FROM challenges; DELETE FROM branches; DELETE FROM tools;", transaction);
        foreach (var b in valid.Branches)
            Execute("INSERT INTO branches(id,direction,name,parent_id) VALUES(@p0,@p1,@p2,@p3)", transaction, b.Id, b.Direction, b.Name, b.ParentId);
        foreach (var c in valid.Challenges) WriteChallenge(c, transaction);
        foreach (var t in valid.Tools) WriteTool(t, transaction);
        foreach (var u in valid.ToolUses) WriteToolUse(u, transaction);
        foreach (var c in valid.Courses) WriteCourse(c, transaction);
        foreach (var record in valid.StudyRecords) WriteStudyRecord(record, transaction);
        AddHistory(transaction, "恢复完整备份", $"恢复题目 {valid.Challenges.Count} 道、工具 {valid.Tools.Count} 个、课程 {valid.Courses.Count} 门、学习记录 {valid.StudyRecords.Count} 段。\n此次恢复不可撤销，原数据库已备份至：" + oldPath, barrier: true);
        transaction.Commit();
        return oldPath;
    }

    private string SaveDatabaseBackup(string prefix)
    {
        var directory = Path.Combine(Path.GetDirectoryName(databasePath)!, "backups");
        Directory.CreateDirectory(directory);
        var oldPath = Path.Combine(directory, $"{prefix}-{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.db");
        using (var destination = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = oldPath }.ToString()))
        {
            destination.Open();
            db.BackupDatabase(destination);
        }
        return oldPath;
    }
}
