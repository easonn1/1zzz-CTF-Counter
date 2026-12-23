using Microsoft.Data.Sqlite;
using OneZzz;
using System.Text.Json.Nodes;

var workspace = new DirectoryInfo(AppContext.BaseDirectory);
while (workspace is not null && !Directory.Exists(Path.Combine(workspace.FullName, "src"))) workspace = workspace.Parent;
var directory = Path.Combine(workspace!.FullName, "tmp", "history-checks", Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
var path = Path.Combine(directory, "history.db");
int count = 0;
void Check(bool value, string label) { if (!value) throw new Exception(label); count++; }
void Reject(Action action, string label) { try { action(); } catch { count++; return; } throw new Exception(label); }
void Sql(string sql)
{
    using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
    db.Open(); using var command = db.CreateCommand(); command.CommandText = sql; command.ExecuteNonQuery();
}
using var store = new SqliteStore(path);
Check(store.GetHistory().Count == 0, "新库无历史");
ToolEntry tool; Branch parent; Branch child;
using (store.SuspendHistory())
{
    tool = store.SaveTool(new() { Name = "GDB" });
    parent = store.SaveBranch(new(0, "Pwn", "内存利用"));
    using (store.SuspendHistory()) child = store.SaveBranch(new(0, "Pwn", "栈溢出", parent.Id));
}
Check(store.GetHistory().Count == 0 && store.GetBranches().Count == 2, "嵌套暂停历史保留实际种子写入");
var batch = store.SaveChallenges([new() { Title = "第1题", Group = "美亚杯", BranchId = child.Id, ToolIds = [tool.Id] }, new() { Title = "第2题", Group = "美亚杯", ToolIds = [tool.Id] }]);
var first = store.GetHistory().Single();
Check(first.CanUndo && first.Details.Contains("第1题") && first.Details.Contains("第2题") && first.Details.Contains("GDB"), "批量一次中文明细包含题名与关联工具");
Check(first.Summary.Contains("录入题目") && first.Summary.Contains("美亚杯") && first.Summary.Contains("2道"), "批量历史标题包含新增类别题组和数量");
Check(store.GetToolUses().Count == 2, "批量题目关联工具使用");
store.SaveChallenges(batch);
Check(store.GetHistory().Count == 1, "重复同内容批量不记历史");
store.Undo(first.Id);
Check(store.GetChallenges().Count == 0 && store.GetToolUses().Count == 0 && store.GetHistory().Single().UndoneAt is not null, "撤销批量及关联使用且标记已撤销");
Reject(() => store.Undo(first.Id), "拒绝重复撤销");
var original = store.SaveChallenge(batch[0]);
var creation = store.GetHistory().First();
var edited = store.SaveChallenge(original with { Title = "修改后的题名", Difficulty = 3, Solved = true, CompletedOn = new(2026, 11, 10), Notes = "笔记" });
var edit = store.GetHistory().First();
Check(edit.CanUndo && !store.GetHistory().Single(h => h.Id == creation.Id).CanUndo, "仅最新未撤销可以撤销");
Check(edit.Summary.Contains("修改题目") && edit.Summary.Contains("修改后的题名") && edit.Details.Contains("第1题")
    && edit.Details.Contains("难度 1 → 3") && edit.Details.Contains("进行中 → 已完成") && edit.Details.Contains("完成日期 无 → 2026-11-10"), "修改历史可核对题名前后难度状态日期");
Reject(() => store.Undo(creation.Id), "非最新撤销拒绝");
store.Undo(edit.Id);
Check(store.GetChallenges().Single().Title == original.Title && store.GetChallenges().Single().Difficulty == 1, "恢复修改前字段");
store.DeleteBranch(parent.Id);
var branchDelete = store.GetHistory().First();
Check(store.GetBranches().Single().ParentId is null, "删除父题型提升子题型");
store.Undo(branchDelete.Id);
Check(store.GetBranches().Single(b => b.Id == child.Id).ParentId == parent.Id && store.GetChallenges().Single().BranchId == child.Id, "撤销父题型删除恢复父子和题目关联");
store.DeleteTool(tool.Id);
var toolDelete = store.GetHistory().First();
Check(store.GetToolUses().Count == 0, "删除工具级联日志");
store.Undo(toolDelete.Id);
Check(store.GetToolUses().Count == 1 && store.GetChallenges().Single().ToolIds.Contains(tool.Id), "撤销工具删除恢复关联");
var course = store.SaveCourse(new() { Name = "计算机系统" });
var records = store.SaveStudyRecords([new() { CourseId = course.Id, Seconds = 61 }, new() { CourseId = course.Id, Seconds = 120 }]);
var recordSave = store.GetHistory().First();
Check(recordSave.Details.Contains("计算机系统") && recordSave.Details.Contains("61") && recordSave.Details.Contains("120"), "学习历史含课程与秒数");
Check(recordSave.Summary.Contains("录入学习") && recordSave.Summary.Contains("计算机系统") && recordSave.Summary.Contains("3分1秒"), "学习标题包含课程和分钟时长");
store.SaveStudyRecords(records);
Check(store.GetHistory().First().Id == recordSave.Id, "稳定计时记录ID同内容重放无重复历史");
store.DeleteCourse(course.Id, true);
var courseDelete = store.GetHistory().First();
Check(store.GetStudyRecords().Count == 0 && courseDelete.Details.Contains("计算机系统"), "删除课程记录在同条历史");
store.Undo(courseDelete.Id);
Check(store.GetCourses().Single().Id == course.Id && store.GetStudyStats().TotalSeconds == 181, "撤销课程删除精确恢复所有关联时长");
store.SaveStudyRecords([records[0] with { Seconds = 200 }]);
var recordEdit = store.GetHistory().First();
store.Undo(recordEdit.Id);
Check(store.GetStudyStats().TotalSeconds == 181, "撤销计时同ID更新恢复旧秒数");
using (var reopened = new SqliteStore(path))
    Check(reopened.GetHistory().First().Id == recordEdit.Id && reopened.GetHistory().First().UndoneAt is not null, "重开保留操作及撤销状态");
var beforeFailure = store.GetHistory().Count;
Sql("CREATE TRIGGER fail_history BEFORE INSERT ON operation_history WHEN NEW.summary LIKE '删除题目%' BEGIN SELECT RAISE(ABORT,'历史失败'); END;");
Reject(() => store.DeleteChallenge(original.Id), "历史持久化失败");
Check(store.GetChallenges().Count == 1 && store.GetHistory().Count == beforeFailure, "历史写失败业务与日志整体回滚");
Sql("DROP TRIGGER fail_history;");
store.DeleteStudyRecord("missing");
Check(store.GetHistory().Count == beforeFailure, "删除不存在对象不记历史");
store.SaveChallenge(original with { Notes = "最新用户修改" });
var conflict = store.GetHistory().First();
Sql($"UPDATE challenges SET notes='外部新修改' WHERE id='{original.Id}'");
Reject(() => store.Undo(conflict.Id), "受影响行被外部修改时拒绝撤销");
Check(store.GetChallenges().Single().Notes == "外部新修改" && store.GetHistory().First().UndoneAt is null, "冲突不覆盖后来数据及撤销状态");
Sql($"UPDATE challenges SET notes='最新用户修改' WHERE id='{original.Id}'");
Sql("INSERT INTO courses(id,name,subject,chapter,notes) VALUES('unrelated','无关新课程','计算机','','');");
store.Undo(conflict.Id);
Check(store.GetCourses().Any(c => c.Id == "unrelated"), "撤销不覆盖无关后来的数据");
Branch inserted;
using (store.SuspendHistory()) inserted = store.SaveBranch(new(0, "Web", "旧根"));
var added = store.SaveBranch(new(0, "Web", "新根"));
var rootAddition = store.GetHistory().First();
using (store.SuspendHistory()) store.SaveBranch(inserted with { ParentId = added.Id });
Reject(() => store.Undo(rootAddition.Id), "撤销新增父节点不得隐式修改后来子节点");
Check(store.GetBranches().Single(b => b.Id == inserted.Id).ParentId == added.Id, "级联冲突完整回滚");
var json = Path.Combine(directory, "backup.json");
store.ExportJson(json);
var backup = store.ReadBackup(json);
Check(backup.Version == 5 && !File.ReadAllText(json).Contains("operation_history"), "JSON仍5不导出历史");
var beforeRestore = store.GetHistory().Count;
store.RestoreBackup(backup);
var boundary = store.GetHistory().First();
Check(!boundary.CanUndo && boundary.Summary.Contains("恢复") && store.GetHistory().Count == beforeRestore + 1, "恢复是可见不可撤销边界并保留旧历史");
Reject(() => store.Undo(boundary.Id), "恢复条目本身不可撤销");
Reject(() => store.Undo(rootAddition.Id), "不可跨恢复边界撤销");
store.SaveCourse(course with { Chapter = "第二章" });
store.Undo(store.GetHistory().First().Id);
Check(store.GetHistory().All(h => !h.CanUndo), "边界后的操作撤完仍不可穿越边界");
Check(store.GetHistory(int.MaxValue).Count == store.GetHistory().Count, "支持任意正整数历史显示数量");
Reject(() => store.GetHistory(0), "历史数量必须正整数");

// 日志仅含实际变化行，不把未修改的六表数据持久化为整库快照。
using (var raw = new SqliteConnection($"Data Source={path}"))
{
    raw.Open(); using var command = raw.CreateCommand();
    command.CommandText = "SELECT changes FROM operation_history WHERE id=@id";
    command.Parameters.AddWithValue("@id", first.Id);
    Check(JsonNode.Parse((string)command.ExecuteScalar()!)!.AsArray().Count == 4, "批量日志只存两题和两条工具使用差分");
}
var beforeInvalidRestore = store.GetHistory().Count;
Reject(() => store.RestoreBackup(backup with { Courses = null! }), "无效恢复拒绝");
Check(store.GetHistory().Count == beforeInvalidRestore, "失败恢复不写边界历史");
Sql("CREATE TRIGGER fail_restore_history BEFORE INSERT ON operation_history WHEN NEW.barrier=1 BEGIN SELECT RAISE(ABORT,'边界日志失败'); END;");
var beforeRollback = store.GetStudyStats().TotalSeconds;
Reject(() => store.RestoreBackup(backup with { StudyRecords = [] }), "恢复边界写失败");
Check(store.GetStudyStats().TotalSeconds == beforeRollback && store.GetHistory().Count == beforeInvalidRestore, "恢复边界失败业务和历史一起回滚");
Sql("DROP TRIGGER fail_restore_history;");

var collisionTool = store.SaveTool(new() { Name = "唯一名称冲突测试" });
store.DeleteTool(collisionTool.Id);
var collisionUndo = store.GetHistory().First();
var foreignId = Guid.NewGuid().ToString("N");
Sql($"INSERT INTO tools(id,name,category,purpose,reference,progress,notes) VALUES('{foreignId}','唯一名称冲突测试','基础','','',0,'');");
Reject(() => store.Undo(collisionUndo.Id), "撤销遇到后来唯一名称占用拒绝");
Check(store.GetTools().Any(t => t.Id == foreignId) && store.GetTools().All(t => t.Id != collisionTool.Id)
    && store.GetHistory().First().UndoneAt is null, "唯一冲突保留后来数据且不标记撤销");

var migrationPath = Path.Combine(directory, "migration.db");
var beforeJson = Path.Combine(directory, "before-migration.json");
using (var seed = new SqliteStore(migrationPath))
{
    using (seed.SuspendHistory())
    {
        var branch = seed.SaveBranch(new(0, "Crypto", "RSA"));
        var migrationTool = seed.SaveTool(new() { Name = "Sage", Progress = 25 });
        var migrationCourse = seed.SaveCourse(new() { Name = "密码学" });
        seed.SaveChallenge(new() { Title = "旧题保留", Direction = "Crypto", BranchId = branch.Id, ToolIds = [migrationTool.Id], Difficulty = 2 });
        seed.SaveStudyRecords([new() { CourseId = migrationCourse.Id, Seconds = 77 }]);
    }
    seed.ExportJson(beforeJson);
}
using (var old = new SqliteConnection($"Data Source={migrationPath}"))
{
    old.Open(); using var command = old.CreateCommand(); command.CommandText = "DROP TABLE operation_history; PRAGMA user_version=5;"; command.ExecuteNonQuery();
}
using (var migrated = new SqliteStore(migrationPath))
{
    var afterJson = Path.Combine(directory, "after-migration.json"); migrated.ExportJson(afterJson);
    var a = JsonNode.Parse(File.ReadAllText(beforeJson))!.AsObject();
    var b = JsonNode.Parse(File.ReadAllText(afterJson))!.AsObject();
    a.Remove("ExportedAt"); b.Remove("ExportedAt");
    Check(JsonNode.DeepEquals(a, b), "schema5升级6后六表数据逐值不变");
    Check(migrated.GetHistory().Count == 0, "迁移不虚构旧操作历史");
    migrated.SaveCourse(new() { Name = "并发撤销课程" });
    var latest = migrated.GetHistory().First().Id;
    using (var otherStore = new SqliteStore(migrationPath)) otherStore.Undo(latest);
    Reject(() => migrated.Undo(latest), "另一个连接撤销后不能重复撤销同一操作");
    Check(migrated.GetCourses().All(c => c.Name != "并发撤销课程"), "多连接撤销状态立即一致");
}
var migrationBackup = Directory.GetFiles(Path.Combine(directory, "backups"), "before-schema-migration-*.db").Single();
using (var old = new SqliteConnection($"Data Source={migrationBackup}"))
{
    old.Open(); using var command = old.CreateCommand(); command.CommandText = "PRAGMA user_version";
    Check(Convert.ToInt32(command.ExecuteScalar()) == 5, "schema6升级前保留schema5备份");
    command.CommandText = "SELECT COUNT(*) FROM challenges";
    Check(Convert.ToInt32(command.ExecuteScalar()) == 1, "迁移前备份包含旧题目");
}
Console.WriteLine($"历史撤销检查：{count} 项通过。目录：{directory}");
