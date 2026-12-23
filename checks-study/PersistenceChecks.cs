using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using OneZzz;

static class PersistenceChecks
{
    public static int Run(string output)
    {
        var count = 0;
        void Check(bool value, string label) { if (!value) throw new Exception(label); count++; }
        void Reject(Action action, string label) { try { action(); } catch { count++; return; } throw new Exception(label); }
        var directory = Path.Combine(output, $"persistent-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "ctf.db");
        string branchId, toolId, challengeId;
        using (var seed = new SqliteStore(path))
        {
            var parent = seed.SaveBranch(new(0, "Misc", "取证"));
            var child = seed.SaveBranch(new(0, "Misc", "内存取证", parent.Id));
            branchId = child.Id.ToString();
            toolId = seed.SaveTool(new() { Name = "Volatility", Progress = 40 }).Id;
            challengeId = seed.SaveChallenge(new() { Title = "原有题目", Direction = "Misc", BranchId = child.Id, Difficulty = 3,
                Group = "原有题组", ToolIds = [toolId], Solved = true, CompletedOn = new(2026, 10, 20) }).Id;
        }
        using (var raw = new SqliteConnection($"Data Source={path}"))
        {
            raw.Open();
            using var command = raw.CreateCommand();
            command.CommandText = "DROP TABLE study_records; DROP TABLE courses; PRAGMA user_version=4;";
            command.ExecuteNonQuery();
        }
        string courseId, recordId;
        using (var upgraded = new SqliteStore(path))
        {
            var original = upgraded.GetChallenges().Single();
            Check(original.Id == challengeId && original.Difficulty == 3 && original.Group == "原有题组" && original.BranchId.ToString() == branchId
                && original.ToolIds.SequenceEqual(new[] { toolId }), "v4升级保留题目难度题组和工具关联");
            Check(upgraded.GetBranches().Count == 2 && upgraded.GetBranches().Single(b => b.Id.ToString() == branchId).ParentId is not null
                && upgraded.GetTools().Single().Progress == 40 && upgraded.GetToolUses().Count == 1, "v4升级保留层级工具进度与使用日志");
            Check(upgraded.GetCourses().Count == 0 && upgraded.GetStudyRecords().Count == 0, "v4升级新增空课程记录表");
            var course = upgraded.SaveCourse(new() { Name = " =SUM(1,2) ", Subject = " @分类 ", Chapter = "旧章" });
            courseId = course.Id;
            var records = upgraded.SaveStudyRecords([
                new() { CourseId = course.Id, Date = new(2026, 10, 26), Seconds = 61, Chapter = "-章节", Notes = "\"内容\"\r\n下一行", Method = StudyMethod.Timer },
                new() { CourseId = course.Id, Date = new(2026, 10, 25), Seconds = 86400, Method = StudyMethod.Manual }]);
            recordId = records[0].Id;
        }
        var migrationBackup = Directory.GetFiles(Path.Combine(directory, "backups"), "before-schema-migration-*.db").Single();
        using (var raw = new SqliteConnection($"Data Source={migrationBackup}"))
        {
            raw.Open();
            using var command = raw.CreateCommand();
            command.CommandText = "PRAGMA user_version";
            Check(Convert.ToInt32(command.ExecuteScalar()) == 4, "升级前备份保留v4版本");
            command.CommandText = "SELECT COUNT(*) FROM challenges";
            Check(Convert.ToInt32(command.ExecuteScalar()) == 1, "升级前备份保留原题目");
            command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('courses','study_records')";
            Check(Convert.ToInt32(command.ExecuteScalar()) == 0, "备份发生在新增课程表之前");
        }
        using var store = new SqliteStore(path);
        Check(store.GetCourses().Single().Id == courseId && store.GetStudyRecords().Count == 2 && store.GetStudyRecords().Single(r => r.Id == recordId).Seconds == 61,
            "重启后课程及精确秒记录保留");
        Check(Directory.GetFiles(Path.Combine(directory, "backups"), "before-schema-migration-*.db").Length == 1, "再次打开v5不重复升级或备份");
        var stats = store.GetStudyStats(new(2026, 10, 26));
        Check(stats.TotalSeconds == 86461 && stats.TodaySeconds == 61 && stats.WeekSeconds == 61 && stats.MonthSeconds == 86461, "持久化秒统计周一边界");
        var csv = Path.Combine(directory, "study.csv");
        store.ExportStudyCsv(csv);
        var csvText = File.ReadAllText(csv);
        Check(File.ReadAllBytes(csv).Take(3).SequenceEqual(new byte[] { 239, 187, 191 }), "学习CSV BOM");
        Check(csvText.Contains("\"'=SUM(1,2)\"") && csvText.Contains("\"'@分类\"") && csvText.Contains("\"'-章节\""), "学习CSV课程分类章节公式保护");
        Check(csvText.Contains("\"\"\"内容\"\"\r\n下一行\"") && csvText.Contains("\"61\",\"计时\"") && csvText.Contains("\"86400\",\"手工\""), "学习CSV引号换行秒和记录方式");
        store.ExportStudyCsv(csv, new(courseId, new(2026, 10, 26), new(2026, 10, 26)));
        Check(File.ReadAllText(csv).Contains(recordId) && !File.ReadAllText(csv).Contains("2026-10-25"), "学习CSV日期课程筛选");
        var json = Path.Combine(directory, "all.json");
        store.ExportJson(json);
        var backup = store.ReadBackup(json);
        Check(backup.Version == 5 && backup.Courses.Count == 1 && backup.StudyRecords.Count == 2 && backup.Challenges.Count == 1 && backup.Tools.Count == 1,
            "JSON5全量往返包含两套记录");
        var incomplete = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(json))!.AsObject();
        incomplete.Remove("Courses");
        var incompletePath = Path.Combine(directory, "incomplete-v5.json");
        File.WriteAllText(incompletePath, incomplete.ToJsonString(), Encoding.UTF8);
        Reject(() => store.ReadBackup(incompletePath), "Version5缺失课程字段拒绝而非误清空");
        var courseSnapshot = store.GetCourses().Single();
        var recordSnapshot = store.GetStudyRecords().Single(r => r.Id == recordId);
        Reject(() => store.RestoreBackup(backup with { Courses = [courseSnapshot, courseSnapshot] }), "备份课程重复ID拒绝");
        Reject(() => store.RestoreBackup(backup with { Courses = [courseSnapshot, courseSnapshot with { Id = "different" }] }), "备份同分类同名课程拒绝");
        Reject(() => store.RestoreBackup(backup with { StudyRecords = [recordSnapshot, recordSnapshot] }), "备份学习记录重复ID拒绝");
        Reject(() => store.RestoreBackup(backup with { StudyRecords = [recordSnapshot with { CourseId = "missing" }] }), "备份学习记录课程引用拒绝");
        Reject(() => store.RestoreBackup(backup with { StudyRecords = [recordSnapshot with { Seconds = 86401 }] }), "备份学习秒数边界拒绝");
        Reject(() => store.RestoreBackup(backup with { StudyRecords = [recordSnapshot with { Method = (StudyMethod)2 }] }), "备份学习方式无效拒绝");
        Reject(() => store.RestoreBackup(backup with { Courses = null! }), "备份空课程列表拒绝");
        var mutable = store.ReadBackup(json);
        mutable.StudyRecords.Add(recordSnapshot);
        Reject(() => store.RestoreBackup(mutable), "恢复前重新验证可变学习列表");
        File.WriteAllText(Path.Combine(directory, "bad.json"), "{bad", Encoding.UTF8);
        Reject(() => store.ReadBackup(Path.Combine(directory, "bad.json")), "损坏JSON拒绝");
        Check(store.GetStudyStats().TotalSeconds == 86461 && store.GetChallenges().Single().Id == challengeId, "坏备份不修改课程或CTF旧库");
        using (var raw = new SqliteConnection($"Data Source={path}"))
        {
            raw.Open();
            using var command = raw.CreateCommand();
            command.CommandText = "CREATE TRIGGER fail_study BEFORE INSERT ON study_records WHEN NEW.notes='强制失败' BEGIN SELECT RAISE(ABORT,'模拟失败'); END;";
            command.ExecuteNonQuery();
        }
        Reject(() => store.SaveStudyRecords([recordSnapshot with { Seconds = 7 }, new() { CourseId = courseId, Seconds = 50, Notes = "强制失败" }]), "学习事务中途失败");
        Check(store.GetStudyStats().TotalSeconds == 86461 && store.GetStudyRecords().Count == 2, "学习批量失败不部分覆盖或插入");
        Reject(() => store.RestoreBackup(backup with { StudyRecords = backup.StudyRecords.Select(r => r.Id == recordId ? r with { Notes = "强制失败" } : r).ToList() }), "课程全量恢复中途失败");
        Check(store.GetStudyStats().TotalSeconds == 86461 && store.GetChallenges().Single().Id == challengeId && store.GetToolUses().Count == 1,
            "恢复失败同时回滚课程题目工具及日志");
        store.DeleteStudyRecord(recordId);
        var restoreBackup = store.RestoreBackup(backup);
        Check(File.Exists(restoreBackup) && store.GetStudyRecords().Count == 2 && store.GetStudyStats().TotalSeconds == 86461, "JSON5恢复及恢复前备份");
        using (var old = new SqliteStore(restoreBackup)) Check(old.GetStudyRecords().Count == 1 && old.GetStudyStats().TotalSeconds == 86400, "恢复前备份保存替换前学习数据");
        Reject(() => store.DeleteCourse(courseId), "有记录课程默认禁止删除");
        store.DeleteCourse(courseId, true);
        Check(store.GetCourses().Count == 0 && store.GetStudyRecords().Count == 0 && store.GetChallenges().Count == 1, "确认删课程级联记录且不影响CTF");
        store.RestoreBackup(backup);
        var legacyJson = Path.Combine(directory, "legacy-v4.json");
        File.WriteAllText(legacyJson, JsonSerializer.Serialize(backup with { Version = 4, Courses = [], StudyRecords = [] }), Encoding.UTF8);
        var legacy = store.ReadBackup(legacyJson);
        Check(legacy.Version == 5 && legacy.Courses.Count == 0 && legacy.StudyRecords.Count == 0, "旧v4备份兼容默认空课程");
        var preLegacy = store.RestoreBackup(legacy);
        Check(store.GetCourses().Count == 0 && store.GetStudyRecords().Count == 0 && store.GetChallenges().Single().Id == challengeId,
            "旧v4全量恢复清空课程但保留备份内CTF");
        using (var previous = new SqliteStore(preLegacy)) Check(previous.GetStudyRecords().Count == 2, "旧备份覆盖前可恢复学习数据库");
        return count;
    }
}
