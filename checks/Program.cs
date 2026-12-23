using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using OneZzz;

var workspace = new DirectoryInfo(AppContext.BaseDirectory);
while (workspace is not null && !Directory.Exists(Path.Combine(workspace.FullName, "src"))) workspace = workspace.Parent;
var directory = Path.Combine(workspace!.FullName, "tmp", "storage-checks", "data", Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
var path = Path.Combine(directory, "checks.db");
var count = 0;
void Check(bool condition, string label)
{
    if (!condition) throw new Exception(label);
    count++;
}
void Reject(Action action, string label)
{
    try { action(); } catch { count++; return; }
    throw new Exception(label);
}
using var store = new SqliteStore(path);
var sentinel = Path.Combine(directory, "interface.json");
File.WriteAllText(sentinel, "保留设置");
foreach (Action export in new Action[] { () => store.ExportCsv(sentinel), () => store.ExportStudyCsv(sentinel), () => store.ExportToolsCsv(sentinel) })
{
    Reject(export, "CSV 导出应拒绝非 CSV 路径");
    Check(File.ReadAllText(sentinel) == "保留设置", "CSV 导出不得覆盖设置文件");
}
File.Delete(sentinel);
var pwn = store.SaveBranch(new(0, "Pwn", " 栈溢出 "));
var web = store.SaveBranch(new(0, "Web", "注入"));
Check(pwn.Id > 0 && pwn.Name == "栈溢出" && store.GetBranches("Pwn").Count == 1, "创建分类");
Reject(() => store.SaveBranch(new(0, "Pwn", "栈溢出")), "重复分类");
Reject(() => store.SaveBranch(pwn with { Direction = "Web" }), "更改分类方向");
store.SaveBranch(pwn with { Name = "Stack" });
Check(store.GetBranches("Pwn").Single().Name == "Stack", "改名分类");
var today = new DateOnly(2026, 10, 19);
Challenge Done(string title, DateOnly date) => new() { Title = title, Solved = true, CompletedOn = date, BranchId = pwn.Id };
var a = store.SaveChallenge(Done(" 今天 ", today));
store.SaveChallenge(Done("昨天", today.AddDays(-1)));
store.SaveChallenge(Done("月初", new(2026, 10, 1)));
store.SaveChallenge(Done("上月", new(2026, 9, 30)));
var future = store.SaveChallenge(Done("未来", today.AddDays(1)));
var pending = store.SaveChallenge(new() { Title = "进行中", CompletedOn = today, Difficulty = 3, Direction = "Web", BranchId = web.Id });
Check(pending.CompletedOn is null, "进行中清除日期");
var stats = store.GetStats(today);
Check(stats.Total == 5 && stats.Today == 1 && stats.Week == 1 && stats.Month == 3 && stats.InProgress == 1, "周一/月/未来边界");
Check(stats.Directions["Pwn"] == 5 && stats.Difficulties[1] == 5 && stats.Branches[pwn.Id] == 5, "分布");
var sunday = store.GetStats(today.AddDays(-1));
Check(sunday.Today == 1 && sunday.Week == 1 && sunday.Month == 2, "周日边界");
Check(store.GetStats(new(2026, 10, 1)).Month == 1, "每月第一天边界");
store.SaveChallenge(a with { Difficulty = 3 });
Check(store.GetStats(today).Total == 5 && store.GetStats(today).Difficulties[3] == 1, "编辑不重复计数");
store.SaveChallenge(a with { Solved = false });
Check(store.GetStats(today).Total == 4, "完成状态重算");
store.SaveChallenge(a);
store.DeleteChallenge(future.Id);
Check(store.GetStats(today).Total == 4, "删除重算");
Check(store.GetChallenges(new(From: today, To: today)).Single().Id == a.Id, "日期闭区间及排除进行中");
Check(store.GetChallenges(new(Direction: "Web", Solved: false, Difficulty: 3)).Single().Id == pending.Id, "组合筛选");
Check(store.GetChallenges(new(Search: "今天")).Single().Title == "今天", "题目修剪与搜索");
Check(store.HasDuplicate(Done("今天", today)), "重复检测");
Check(!store.HasDuplicate(a), "重复检测排除自身");
store.SaveChallenge(a with { Id = a.Id.ToUpperInvariant() });
Check(store.GetStats(today).Total == 4, "GUID 大小写规范化");
Reject(() => store.SaveChallenge(a with { BranchId = web.Id }), "跨方向分支");
Reject(() => store.SaveChallenge(a with { BranchId = 9999 }), "不存在分支");
Reject(() => store.SaveChallenge(a with { Difficulty = 0 }), "无效难度");
Reject(() => store.SaveChallenge(a with { Difficulty = 4 }), "新保存拒绝旧四星");
Reject(() => store.SaveChallenge(a with { Difficulty = 5 }), "新保存拒绝旧五星");
Check(store.GetStats(today).Difficulties.Keys.SequenceEqual(new[] { 1, 2, 3 }), "统计只有三个难度");
Reject(() => store.SaveChallenge(a with { Title = "  " }), "空题名");
Reject(() => store.SaveChallenge(a with { Direction = "pwn" }), "方向大小写");
Reject(() => store.SaveChallenge(a with { Id = "bad" }), "题目 ID");
var autoDate = store.SaveChallenge(new() { Title = "自动日期", Solved = true });
Check(autoDate.CompletedOn == DateOnly.FromDateTime(DateTime.Now), "默认完成日期");
store.DeleteChallenge(autoDate.Id);
store.DeleteBranch(pwn.Id);
Check(store.GetChallenges().Count == 5 && store.GetChallenges().Where(c => c.Direction == "Pwn").All(c => c.BranchId is null), "删除分类保留题目");

var hostile = store.SaveChallenge(new() { Title = "=SUM(1,2)", Source = " +123", Notes = "a,\"b\"\r\nc", Link = "@x" });
var csv = Path.Combine(directory, "all.csv");
store.ExportCsv(csv);
var bytes = File.ReadAllBytes(csv);
var text = Encoding.UTF8.GetString(bytes);
Check(bytes.Take(3).SequenceEqual(new byte[] { 239, 187, 191 }), "CSV BOM");
Check(text.Contains("\"'=SUM(1,2)\"") && text.Contains("\"'+123\"") && text.Contains("\"'@x\""), "CSV 公式前缀");
Check(text.Contains("\"a,\"\"b\"\"\r\nc\""), "CSV 引号换行");
var filtered = Path.Combine(directory, "filtered.csv");
store.ExportCsv(filtered, new(Search: "自动日期"));
Check(File.ReadAllLines(filtered).Length == 1, "CSV 导出筛选");
var json = Path.Combine(directory, "backup.json");
store.ExportJson(json);
var backup = store.ReadBackup(json);
Check(backup.Version == 5 && backup.Challenges.Count == 6 && backup.Branches.Count == 1, "JSON 往返");
var atomicDirectory = Path.Combine(directory, "atomic-export");
Directory.CreateDirectory(atomicDirectory);
var atomicJson = Path.Combine(atomicDirectory, "backup.json");
File.Copy(json, atomicJson);
var atomicBefore = File.ReadAllBytes(atomicJson);
File.WriteAllText(Path.Combine(atomicDirectory, "tmp"), "阻止创建暂存目录");
Reject(() => store.ExportJson(atomicJson), "无法创建暂存目录时拒绝覆盖旧备份");
Check(File.ReadAllBytes(atomicJson).SequenceEqual(atomicBefore), "暂存失败旧备份逐字节保留");
File.Delete(Path.Combine(atomicDirectory, "tmp"));
store.ExportJson(atomicJson);
Check(store.ReadBackup(atomicJson).Challenges.Count == 6, "正常原子覆盖JSON可恢复");
var replaceBefore = File.ReadAllBytes(atomicJson);
using (var lockedBackup = new FileStream(atomicJson, FileMode.Open, FileAccess.Read, FileShare.Read))
    Reject(() => store.ExportJson(atomicJson), "目标读者禁止替换时导出失败");
Check(File.ReadAllBytes(atomicJson).SequenceEqual(replaceBefore) && !Directory.EnumerateFiles(Path.Combine(atomicDirectory, "tmp")).Any(), "失败替换保留旧文件并清理临时文件");
foreach (var reserved in new[] { "interface.json", "study-timer.json", "preview-position.json", "orb-position.json", "data-home.json", "tmp/last-startup.json", "branding/current.json" })
{
    var reservedPath = Path.Combine(directory, reserved);
    Directory.CreateDirectory(Path.GetDirectoryName(reservedPath)!);
    File.WriteAllText(reservedPath, "{\"preserve\":true}", Encoding.UTF8);
    Reject(() => store.ExportJson(reservedPath), "拒绝覆盖程序设置或图标日志");
    Check(File.ReadAllText(reservedPath) == "{\"preserve\":true}", "受保护设置原内容保留");
}
Reject(() => store.ExportJson(path), "拒绝将备份覆盖当前数据库");
var logPath = Path.Combine(directory, "ui-errors.log"); File.WriteAllText(logPath, "保留日志");
Reject(() => store.ExportJson(logPath), "拒绝导出至日志扩展");
Check(File.ReadAllText(logPath) == "保留日志", "拒绝导出不改日志");
var outsideSettingsName = Path.Combine(atomicDirectory, "interface.json");
store.ExportJson(outsideSettingsName);
Check(store.ReadBackup(outsideSettingsName).Challenges.Count == 6, "程序目录之外正常同名JSON备份仍可使用");
var unusualDatabase = Path.Combine(atomicDirectory, "json-database", "records.json");
using (var jsonNamedStore = new SqliteStore(unusualDatabase))
{
    byte[] ReadOpenDatabase()
    {
        using var input = new FileStream(unusualDatabase, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var bytes = new MemoryStream(); input.CopyTo(bytes); return bytes.ToArray();
    }
    var databaseBefore = ReadOpenDatabase();
    Reject(() => jsonNamedStore.ExportJson(unusualDatabase), "数据库即使采用JSON扩展也不能覆盖自身");
    Check(ReadOpenDatabase().SequenceEqual(databaseBefore), "非常规文件名数据库保持完整");
}
var before = store.GetChallenges().Count;
File.WriteAllText(Path.Combine(directory, "bad.json"), "{坏JSON", Encoding.UTF8);
Reject(() => store.ReadBackup(Path.Combine(directory, "bad.json")), "损坏 JSON");
File.WriteAllText(Path.Combine(directory, "missing.json"), "{}", Encoding.UTF8);
Reject(() => store.ReadBackup(Path.Combine(directory, "missing.json")), "缺字段 JSON");
Reject(() => store.RestoreBackup(backup with { Version = 6 }), "版本校验");
Reject(() => store.RestoreBackup(backup with { Challenges = [hostile with { BranchId = 777 }] }), "恢复分支校验");
Reject(() => store.RestoreBackup(backup with { Challenges = [hostile with { Solved = true }] }), "恢复完成日期校验");
Reject(() => store.RestoreBackup(backup with { Challenges = [hostile, hostile] }), "恢复重复 ID 校验");
Check(store.GetChallenges().Count == before, "无效恢复不改数据库");
var mutated = store.ReadBackup(json);
mutated.Challenges.Add(hostile with { Id = "被修改" });
Reject(() => store.RestoreBackup(mutated), "恢复时重新校验可变列表");
store.DeleteChallenge(hostile.Id);
var old = store.RestoreBackup(backup);
Check(File.Exists(old) && store.GetChallenges().Count == before, "恢复与原数据库备份");
using (var previous = new SqliteStore(old)) Check(previous.GetChallenges().Count == before - 1, "备份保存恢复前数据");
using (var raw = new SqliteConnection($"Data Source={path}"))
{
    raw.Open();
    using var command = raw.CreateCommand();
    command.CommandText = "CREATE TRIGGER reject_restore BEFORE INSERT ON challenges WHEN NEW.title='强制失败' BEGIN SELECT RAISE(ABORT,'模拟恢复失败'); END;";
    command.ExecuteNonQuery();
}
Reject(() => store.RestoreBackup(backup with { Challenges = [hostile with { Title = "强制失败" }] }), "恢复事务异常");
Check(store.GetChallenges().Count == before && store.GetChallenges().Any(c => c.Id == hostile.Id), "恢复失败事务回滚");
using (var reopened = new SqliteStore(path)) Check(reopened.GetChallenges().Count == before, "数据库持久化");

var migrationPath = Path.Combine(directory, "legacy.db");
using (var legacy = new SqliteConnection($"Data Source={migrationPath}"))
{
    legacy.Open();
    using var command = legacy.CreateCommand();
    command.CommandText = """
        CREATE TABLE branches (id INTEGER PRIMARY KEY, direction TEXT NOT NULL, name TEXT NOT NULL COLLATE NOCASE, UNIQUE(direction,name));
        CREATE TABLE challenges (
            id TEXT PRIMARY KEY, title TEXT NOT NULL, direction TEXT NOT NULL,
            branch_id INTEGER REFERENCES branches(id) ON DELETE SET NULL,
            difficulty INTEGER NOT NULL CHECK(difficulty BETWEEN 1 AND 5),
            solved INTEGER NOT NULL, completed_on TEXT,
            source TEXT NOT NULL, link TEXT NOT NULL, notes TEXT NOT NULL, created_at TEXT NOT NULL);
        """;
    command.ExecuteNonQuery();
    for (var difficulty = 1; difficulty <= 5; difficulty++)
    {
        command.CommandText = "INSERT INTO challenges VALUES(@id,@title,'Pwn',NULL,@difficulty,1,'2026-10-19','','','','2026-10-19T12:00:00')";
        command.Parameters.Clear();
        command.Parameters.AddWithValue("@id", Guid.NewGuid().ToString("N"));
        command.Parameters.AddWithValue("@title", difficulty.ToString());
        command.Parameters.AddWithValue("@difficulty", difficulty);
        command.ExecuteNonQuery();
    }
}
int[] MigratedValues(SqliteStore target) => target.GetChallenges().OrderBy(c => c.Title).Select(c => c.Difficulty).ToArray();
using (var migrated = new SqliteStore(migrationPath))
{
    Check(MigratedValues(migrated).SequenceEqual(new[] { 1, 1, 2, 3, 3 }), "旧五档数据库迁移映射");
    Check(migrated.GetStats(today).Difficulties[1] == 2 && migrated.GetStats(today).Difficulties[2] == 1 && migrated.GetStats(today).Difficulties[3] == 2, "迁移后难度统计");
}
using (var migrated = new SqliteStore(migrationPath))
    Check(MigratedValues(migrated).SequenceEqual(new[] { 1, 1, 2, 3, 3 }), "再次打开不重复映射");
using (var raw = new SqliteConnection($"Data Source={migrationPath}"))
{
    raw.Open();
    using var command = raw.CreateCommand();
    command.CommandText = "PRAGMA user_version";
    Check(Convert.ToInt32(command.ExecuteScalar()) == 6, "数据库迁移版本标识");
}
var migrationBackup = Directory.GetFiles(Path.Combine(directory, "backups"), "before-difficulty-migration-*.db").Single();
using (var raw = new SqliteConnection($"Data Source={migrationBackup}"))
{
    raw.Open();
    using var command = raw.CreateCommand();
    command.CommandText = "SELECT MAX(difficulty) FROM challenges";
    Check(Convert.ToInt32(command.ExecuteScalar()) == 5, "难度迁移前备份保留原五档");
}

var backupPath = Path.Combine(directory, "legacy-backup.json");
var oldBackup = new BackupData(1, DateTime.Now, [], Enumerable.Range(1, 5)
    .Select(d => new Challenge { Title = d.ToString(), Difficulty = d }).ToList());
File.WriteAllText(backupPath, JsonSerializer.Serialize(oldBackup), Encoding.UTF8);
using var compatibility = new SqliteStore(Path.Combine(directory, "compatibility.db"));
var normalized = compatibility.ReadBackup(backupPath);
Check(normalized.Version == 5 && normalized.Challenges.Select(c => c.Difficulty).SequenceEqual(new[] { 1, 1, 2, 3, 3 }), "旧 JSON 升为 Version5 并转换三档");
compatibility.RestoreBackup(normalized);
Check(MigratedValues(compatibility).SequenceEqual(new[] { 1, 1, 2, 3, 3 }), "读取旧备份后恢复不二次转换");
compatibility.RestoreBackup(oldBackup);
Check(MigratedValues(compatibility).SequenceEqual(new[] { 1, 1, 2, 3, 3 }), "直接恢复 Version1 转换三档");
compatibility.ExportJson(backupPath);
var newBackup = compatibility.ReadBackup(backupPath);
compatibility.RestoreBackup(newBackup);
Check(newBackup.Version == 5 && MigratedValues(compatibility).SequenceEqual(new[] { 1, 1, 2, 3, 3 }), "新三档备份导出恢复不重复转换");
Reject(() => compatibility.RestoreBackup(newBackup with { Challenges = [newBackup.Challenges[0] with { Difficulty = 4 }] }), "Version2 拒绝四星");
Reject(() => compatibility.RestoreBackup(oldBackup with { Challenges = [oldBackup.Challenges[0] with { Difficulty = 6 }] }), "Version1 拒绝超出旧五档范围");
Check(MigratedValues(compatibility).SequenceEqual(new[] { 1, 1, 2, 3, 3 }), "难度无效恢复保留数据库");
count += ToolsChecks.Run(directory, migrationBackup);
count += HierarchyChecks.Run(directory);
Console.WriteLine($"存储检查通过：{count} 项。数据目录：{directory}");
