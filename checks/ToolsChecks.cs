using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using OneZzz;

static class ToolsChecks
{
    public static int Run(string directory, string legacyBackup)
    {
        var count = 0;
        void Check(bool value, string label) { if (!value) throw new Exception(label); count++; }
        void Reject(Action action, string label) { try { action(); } catch { count++; return; } throw new Exception(label); }
        var path = Path.Combine(directory, "tools.db");
        using var store = new SqliteStore(path);
        var debugger = store.SaveTool(new() { Name = " GDB ", Category = "Pwn", Purpose = "调试程序", Progress = 35 });
        var proxy = store.SaveTool(new() { Name = "Burp", Category = "Web", Purpose = "HTTP代理", Progress = 0 });
        Check(debugger.Name == "GDB" && store.GetTools().Count == 2, "工具创建修剪");
        Check(store.GetTools("gdb").Single().Id == debugger.Id && store.GetTools("pwn").Count == 1 && store.GetTools("HTTP").Count == 1, "工具名称分类用途搜索");
        Reject(() => store.SaveTool(new() { Name = "gDb" }), "工具名称忽略大小写唯一");
        Reject(() => store.SaveTool(proxy with { Name = "GDB" }), "工具重命名冲突");
        Reject(() => store.SaveTool(proxy with { Name = "  " }), "工具名不能为空");
        Reject(() => store.SaveTool(proxy with { Progress = 101 }), "学习进度上界");
        Reject(() => store.SaveTool(proxy with { Progress = -1 }), "学习进度下界");
        Reject(() => store.SaveTool(proxy with { Reference = null! }), "工具字段非空");
        proxy = store.SaveTool(proxy with { Progress = 100, Notes = "熟悉代理" });
        Check(store.GetTools("Burp").Single().Progress == 100, "学习进度编辑");
        var created = new DateTime(2026, 10, 1, 12, 0, 0);
        var challenge = store.SaveChallenge(new() { Title = "工具关联题", Group = " 秋季赛 ", ToolIds = [debugger.Id], CreatedAt = created });
        var use = store.GetToolUses(debugger.Id).Single();
        Check(use.ChallengeId == challenge.Id && use.UsedOn == new DateOnly(2026, 10, 1), "工具关联创建及创建日期");
        Check(store.GetChallenges(new(Search: "秋季赛")).Single().Group == "秋季赛" && store.GetChallenges().Single().ToolIds.SequenceEqual(new[] { debugger.Id }), "题组搜索与工具反填");
        Check(store.HasDuplicate(challenge with { Id = Guid.NewGuid().ToString("N"), Group = " 秋季赛 " })
            && !store.HasDuplicate(challenge with { Id = Guid.NewGuid().ToString("N"), Group = "春季赛" }), "同名题按题组区分重复并修剪空白");
        store.SaveChallenge(challenge);
        Check(store.GetToolUses().Count == 1 && store.GetToolUses().Single().Id == use.Id, "重复保存不重复计次且保留日志ID");
        challenge = store.SaveChallenge(challenge with { Solved = true, CompletedOn = new(2026, 10, 20), ToolIds = [debugger.Id, proxy.Id] });
        Check(store.GetToolUses().Count == 2 && store.GetToolUses().All(u => u.UsedOn == new DateOnly(2026, 10, 20)), "关联日期优先完成日期");
        var manual = store.SaveToolUse(new() { ToolId = debugger.Id, UsedOn = new(2026, 10, 21), Notes = "独立练习" });
        Check(store.GetToolUses(debugger.Id).Count == 2 && store.GetTools("gdb").Single().Progress == 35, "使用次数独立于学习进度");
        manual = store.SaveToolUse(manual with { Notes = "更正记录", UsedOn = new(2026, 10, 22) });
        Check(store.GetToolUses(debugger.Id).Single(u => u.Id == manual.Id).Notes == "更正记录", "手工日志编辑");
        Reject(() => store.SaveToolUse(manual with { ToolId = Guid.NewGuid().ToString("N") }), "日志工具外键验证");
        Reject(() => store.SaveToolUse(manual with { ChallengeId = Guid.NewGuid().ToString("N") }), "日志题目外键验证");
        Reject(() => store.SaveToolUse(manual with { UsedOn = default }), "日志日期验证");
        challenge = store.SaveChallenge(challenge with { ToolIds = [proxy.Id] });
        Check(store.GetToolUses(debugger.Id).Single().Id == manual.Id && store.GetToolUses(proxy.Id).Count == 1, "取消关联只删除该关联日志");
        store.DeleteChallenge(challenge.Id);
        Check(store.GetToolUses().Single().Id == manual.Id, "删除题目保留手工日志");
        store.DeleteToolUse(manual.Id);
        Check(store.GetToolUses().Count == 0, "手工日志删除");
        Reject(() => store.SaveChallenge(challenge with { ToolIds = [debugger.Id, debugger.Id] }), "重复工具ID拒绝");
        Reject(() => store.SaveChallenge(challenge with { ToolIds = [Guid.NewGuid().ToString("N")] }), "不存在工具拒绝");
        Reject(() => store.SaveChallenges([]), "批量数量下界");
        Reject(() => store.SaveChallenges(Enumerable.Range(0, 501).Select(i => new Challenge { Title = i.ToString() }).ToList()), "批量数量上界");
        Reject(() => store.SaveChallenges([challenge, challenge]), "批量重复ID拒绝");
        Reject(() => store.SaveChallenges([challenge, new() { Title = "" }]), "完整校验后再写入");
        Check(store.GetChallenges().Count == 0, "无效批量不部分写入");
        var batch = store.SaveChallenges(Enumerable.Range(0, 500).Select(i => new Challenge { Title = $"批量{i}", Group = "batch", ToolIds = [debugger.Id] }).ToList());
        Check(batch.Count == 500 && store.GetChallenges().Count == 500 && store.GetToolUses().Count == 500, "500题事务保存并关联工具");
        store.SaveChallenges(batch);
        Check(store.GetToolUses().Count == 500, "批量重复保存不重复计次");
        foreach (var item in batch) store.DeleteChallenge(item.Id);
        using (var raw = new SqliteConnection($"Data Source={path}"))
        {
            raw.Open();
            using var command = raw.CreateCommand();
            command.CommandText = "CREATE TRIGGER fail_batch BEFORE INSERT ON challenges WHEN NEW.title='失败' BEGIN SELECT RAISE(ABORT,'模拟失败'); END;";
            command.ExecuteNonQuery();
        }
        Reject(() => store.SaveChallenges([new() { Title = "正常", ToolIds = [debugger.Id] }, new() { Title = "失败" }]), "批量中途异常");
        Check(store.GetChallenges().Count == 0 && store.GetToolUses().Count == 0, "批量异常题目与日志全部回滚");
        challenge = store.SaveChallenge(challenge with { ToolIds = [debugger.Id, proxy.Id] });
        manual = store.SaveToolUse(new() { ToolId = debugger.Id, UsedOn = new(2026, 10, 23) });
        var csv = Path.Combine(directory, "tools.csv");
        store.ExportToolsCsv(csv);
        var csvText = File.ReadAllText(csv);
        Check(File.ReadAllBytes(csv).Take(3).SequenceEqual(new byte[] { 239, 187, 191 }) && csvText.Contains("学习进度,使用次数,最近使用"), "工具CSV表头及BOM");
        Check(csvText.Contains("\"35\",\"2\",\"2026-10-23\""), "工具CSV实际进度次数最近日期");
        var challengeCsv = Path.Combine(directory, "tool-challenges.csv");
        store.ExportCsv(challengeCsv);
        Check(File.ReadAllText(challengeCsv).Contains("题组,工具") && File.ReadAllText(challengeCsv).Contains("秋季赛") && File.ReadAllText(challengeCsv).Contains("GDB"), "题目CSV导出题组和工具");
        var json = Path.Combine(directory, "tools.json");
        store.ExportJson(json);
        var backup = store.ReadBackup(json);
        Check(backup.Version == 5 && backup.Tools.Count == 2 && backup.ToolUses.Count == 3 && backup.Challenges.Single().ToolIds.Count == 2, "完整JSON包含工具与日志");
        Reject(() => store.RestoreBackup(backup with { Tools = [debugger, debugger] }), "恢复工具重复ID");
        Reject(() => store.RestoreBackup(backup with { Tools = [debugger, proxy with { Name = "gDb" }] }), "恢复工具同名");
        Reject(() => store.RestoreBackup(backup with { ToolUses = [manual, manual] }), "恢复日志重复ID");
        var duplicateLinked = backup.ToolUses.First(u => u.ChallengeId is not null) with { Id = Guid.NewGuid().ToString("N") };
        Reject(() => store.RestoreBackup(backup with { ToolUses = [.. backup.ToolUses, duplicateLinked] }), "恢复重复题目工具关联");
        Reject(() => store.RestoreBackup(backup with { ToolUses = [manual with { ToolId = Guid.NewGuid().ToString("N") }] }), "恢复日志工具不存在");
        Reject(() => store.RestoreBackup(backup with { ToolUses = [manual with { ChallengeId = Guid.NewGuid().ToString("N") }] }), "恢复日志题目不存在");
        Reject(() => store.RestoreBackup(backup with { ToolUses = [] }), "恢复缺关联日志");
        Reject(() => store.RestoreBackup(backup with { Challenges = [challenge with { ToolIds = [] }] }), "恢复不一致关联");
        Reject(() => store.RestoreBackup(backup with { ToolUses = backup.ToolUses.Select(u => u.ChallengeId is null ? u : u with { UsedOn = new(2026, 10, 24) }).ToList() }), "恢复关联日期一致性");
        Check(store.GetChallenges().Count == 1 && store.GetToolUses().Count == 3, "错误JSON恢复不修改旧库");
        var beforeRestore = store.RestoreBackup(backup);
        Check(File.Exists(beforeRestore) && store.GetToolUses().Count == 3 && store.GetTools("gdb").Single().Progress == 35, "工具备份恢复保持进度与日志");
        store.RestoreBackup(backup with { Version = 3 });
        Check(store.GetToolUses().Count == 3 && store.GetChallenges().Single().ToolIds.Count == 2 && store.GetTools("gdb").Single().Progress == 35,
            "旧Version3恢复保留工具进度与题目使用关联");
        Reject(() => store.RestoreBackup(backup with { Challenges = [challenge with { Title = "失败" }] }), "包含工具的恢复中途失败");
        Check(store.GetChallenges().Single().Title == challenge.Title && store.GetTools().Count == 2 && store.GetToolUses().Count == 3,
            "恢复失败原题目工具和日志一起回滚");
        store.DeleteTool(debugger.Id);
        Check(store.GetToolUses().Count == 1 && store.GetChallenges().Single().ToolIds.SequenceEqual(new[] { proxy.Id }), "删除工具清理其日志及题目关联");
        var linked = store.GetToolUses(proxy.Id).Single();
        store.DeleteToolUse(linked.Id);
        Check(store.GetChallenges().Single().ToolIds.Count == 0, "删除关联日志同步题目选择");
        store.SaveToolUse(new() { ToolId = proxy.Id, ChallengeId = challenge.Id, UsedOn = new(2026, 1, 1) });
        Check(store.GetToolUses().Single().UsedOn == challenge.CompletedOn && store.GetChallenges().Single().ToolIds.Contains(proxy.Id), "直接日志关联日期归一且题目同步");

        var v2 = Path.Combine(directory, "schema-v2.db");
        File.Copy(legacyBackup, v2);
        using (var raw = new SqliteConnection($"Data Source={v2}"))
        {
            raw.Open();
            using var command = raw.CreateCommand();
            command.CommandText = "UPDATE challenges SET difficulty=CASE WHEN difficulty<=2 THEN 1 WHEN difficulty=3 THEN 2 ELSE 3 END; PRAGMA user_version=2;";
            command.ExecuteNonQuery();
        }
        using (var upgraded = new SqliteStore(v2))
        {
            Check(upgraded.GetChallenges().OrderBy(c => c.Title).Select(c => c.Difficulty).SequenceEqual(new[] { 1, 1, 2, 3, 3 }), "schema2升级不重复转换难度");
            Check(upgraded.GetTools().Count == 0 && upgraded.GetChallenges().All(c => c.Group == "" && c.ToolIds.Count == 0), "schema2升级默认新字段");
        }
        Check(Directory.GetFiles(Path.Combine(directory, "backups"), "before-schema-migration-*.db").Length == 1, "schema2升级前数据库备份");
        var oldV2 = new BackupData(2, DateTime.Now, [], [new() { Title = "三档旧备份", Difficulty = 3 }]);
        var oldJson = Path.Combine(directory, "old-v2.json");
        File.WriteAllText(oldJson, JsonSerializer.Serialize(oldV2), Encoding.UTF8);
        using var oldRestored = new SqliteStore(Path.Combine(directory, "v2-restored.db"));
        oldRestored.RestoreBackup(oldRestored.ReadBackup(oldJson));
        Check(oldRestored.GetChallenges().Single().Difficulty == 3 && oldRestored.GetTools().Count == 0, "JSON Version2兼容无重复转换");
        using (var raw = new SqliteConnection($"Data Source={v2}"))
        {
            raw.Open();
            using var command = raw.CreateCommand();
            command.CommandText = "PRAGMA user_version=7";
            command.ExecuteNonQuery();
        }
        Reject(() => new SqliteStore(v2).Dispose(), "拒绝高版本数据库");
        return count;
    }
}
