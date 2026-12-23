using Microsoft.Data.Sqlite;
using OneZzz;

static class HierarchyChecks
{
    public static int Run(string directory)
    {
        var count = 0;
        void Check(bool value, string label) { if (!value) throw new Exception(label); count++; }
        void Reject(Action action, string label) { try { action(); } catch { count++; return; } throw new Exception(label); }
        var path = Path.Combine(directory, "hierarchy.db");
        using var store = new SqliteStore(path);
        var parent = store.SaveBranch(new(0, "Misc", "取证"));
        var child = store.SaveBranch(new(0, "Misc", "内存取证", parent.Id));
        var leaf = store.SaveBranch(new(0, "Misc", "进程分析", child.Id));
        var other = store.SaveBranch(new(0, "Web", "注入"));
        Check(store.GetBranches("Misc").Single(b => b.Id == leaf.Id).ParentId == child.Id, "三级层级保存读取");
        Reject(() => store.SaveBranch(new(0, "Misc", "无效父", 999)), "新增父引用不存在");
        Reject(() => store.SaveBranch(child with { ParentId = other.Id }), "父引用必须同方向");
        Reject(() => store.SaveBranch(child with { ParentId = child.Id }), "拒绝自身父引用");
        Reject(() => store.SaveBranch(parent with { ParentId = leaf.Id }), "拒绝多级循环");
        var parentChallenge = store.SaveChallenge(new() { Title = "父题型题目", Direction = "Misc", BranchId = parent.Id });
        var childChallenge = store.SaveChallenge(new() { Title = "子题型题目", Direction = "Misc", BranchId = leaf.Id });
        child = store.SaveBranch(child with { Name = "内存分析" });
        Check(store.GetBranches().Single(b => b.Id == leaf.Id).ParentId == child.Id && store.GetChallenges().Single(c => c.Id == childChallenge.Id).BranchId == leaf.Id,
            "父题型改名保留ID及子题型与题目关联");
        var csv = Path.Combine(directory, "hierarchy.csv");
        store.ExportCsv(csv);
        Check(File.ReadAllText(csv).Contains("取证 / 内存分析 / 进程分析"), "CSV完整层级路径");
        Check(store.GetChallenges(new(BranchId: parent.Id)).Count == 2
            && store.GetChallenges(new(BranchId: child.Id)).Single().Id == childChallenge.Id
            && store.GetChallenges(new(BranchId: leaf.Id)).Single().Id == childChallenge.Id, "父子题型筛选包含全部后代且不包含祖先");
        store.ExportCsv(csv, new(BranchId: parent.Id));
        Check(File.ReadAllText(csv).Contains("父题型题目") && File.ReadAllText(csv).Contains("子题型题目"), "父题型筛选CSV包含子题目");
        var json = Path.Combine(directory, "hierarchy.json");
        store.ExportJson(json);
        var backup = store.ReadBackup(json);
        Check(backup.Version == 5 && backup.Branches.Single(b => b.Id == leaf.Id).ParentId == child.Id, "新版JSON保存层级");
        var shuffled = backup with { Branches = backup.Branches.OrderByDescending(b => b.Id).ToList() };
        store.RestoreBackup(shuffled);
        Check(store.GetBranches().Single(b => b.Id == leaf.Id).ParentId == child.Id, "恢复无序分支时父先子后插入");
        Reject(() => store.RestoreBackup(backup with { Branches = backup.Branches.Select(b => b.Id == child.Id ? b with { ParentId = 999 } : b).ToList() }), "备份父引用不存在");
        Reject(() => store.RestoreBackup(backup with { Branches = backup.Branches.Select(b => b.Id == child.Id ? b with { ParentId = other.Id } : b).ToList() }), "备份跨方向父引用");
        Reject(() => store.RestoreBackup(backup with { Branches = backup.Branches.Select(b => b.Id == child.Id ? b with { ParentId = child.Id } : b).ToList() }), "备份自引用");
        Reject(() => store.RestoreBackup(backup with { Branches = backup.Branches.Select(b => b.Id == parent.Id ? b with { ParentId = leaf.Id } : b).ToList() }), "备份循环引用");
        Check(store.GetChallenges().Count == 2 && store.GetBranches().Count == 4, "无效层级备份不改数据库");
        using (var raw = new SqliteConnection($"Data Source={path}"))
        {
            raw.Open();
            using var command = raw.CreateCommand();
            command.CommandText = "CREATE TRIGGER fail_hierarchy BEFORE INSERT ON branches WHEN NEW.name='中途失败' BEGIN SELECT RAISE(ABORT,'模拟失败'); END;";
            command.ExecuteNonQuery();
        }
        Reject(() => store.RestoreBackup(backup with { Branches = backup.Branches.Select(b => b.Id == leaf.Id ? b with { Name = "中途失败" } : b).ToList() }), "层级恢复中途失败");
        Check(store.GetBranches().Single(b => b.Id == leaf.Id).Name == leaf.Name && store.GetChallenges().Count == 2, "层级恢复失败事务回滚");
        store.DeleteBranch(parent.Id);
        Check(store.GetBranches().Single(b => b.Id == child.Id).ParentId is null && store.GetBranches().Single(b => b.Id == leaf.Id).ParentId == child.Id,
            "删除父题型仅将直接子题型提升根");
        Check(store.GetChallenges().Single(c => c.Id == parentChallenge.Id).BranchId is null && store.GetChallenges().Single(c => c.Id == childChallenge.Id).BranchId == leaf.Id,
            "删除父题型保留子题记录并清空父题关联");
        store.SaveBranch(child with { ParentId = null });
        Check(store.GetBranches().Single(b => b.Id == child.Id).ParentId is null, "允许显式移动到根");

        var legacy = Path.Combine(directory, "hierarchy-v3.db");
        using (var raw = new SqliteConnection($"Data Source={legacy}"))
        {
            raw.Open();
            using var command = raw.CreateCommand();
            command.CommandText = """
                CREATE TABLE branches(id INTEGER PRIMARY KEY,direction TEXT NOT NULL,name TEXT NOT NULL COLLATE NOCASE,UNIQUE(direction,name));
                CREATE TABLE challenges(id TEXT PRIMARY KEY,title TEXT NOT NULL,direction TEXT NOT NULL,
                    branch_id INTEGER REFERENCES branches(id) ON DELETE SET NULL,difficulty INTEGER NOT NULL,
                    solved INTEGER NOT NULL,completed_on TEXT,source TEXT NOT NULL,link TEXT NOT NULL,
                    notes TEXT NOT NULL,created_at TEXT NOT NULL,group_name TEXT NOT NULL DEFAULT '');
                INSERT INTO branches VALUES(1,'Misc','旧分支');
                INSERT INTO challenges VALUES('12345678901234567890123456789012','旧题','Misc',1,3,0,NULL,'','','','2026-10-24T12:00:00','旧题组');
                PRAGMA user_version=3;
                """;
            command.ExecuteNonQuery();
        }
        var migrationBackupCount = Directory.GetFiles(Path.Combine(directory, "backups"), "before-schema-migration-*.db").Length;
        using (var upgraded = new SqliteStore(legacy))
        {
            Check(upgraded.GetBranches().Single().ParentId is null && upgraded.GetChallenges().Single().Difficulty == 3 && upgraded.GetChallenges().Single().Group == "旧题组",
                "schema3升级保留分支题组和三档难度");
            upgraded.SaveBranch(new(0, "Misc", "新子分支", 1));
            Check(upgraded.GetBranches().Single(b => b.Id != 1).ParentId == 1, "升级后支持父引用");
            upgraded.DeleteBranch(1);
            Check(upgraded.GetBranches().Single().ParentId is null && upgraded.GetChallenges().Single().BranchId is null, "升级后父引用外键删除语义");
        }
        var migrationBackups = Directory.GetFiles(Path.Combine(directory, "backups"), "before-schema-migration-*.db");
        Check(migrationBackups.Length == migrationBackupCount + 1, "schema3升级前备份");
        var preservedV3 = false;
        foreach (var file in migrationBackups)
        {
            using var raw = new SqliteConnection($"Data Source={file}");
            raw.Open();
            using var command = raw.CreateCommand();
            command.CommandText = "PRAGMA user_version";
            if (Convert.ToInt32(command.ExecuteScalar()) != 3) continue;
            command.CommandText = "SELECT name FROM branches WHERE id=1";
            preservedV3 = (string?)command.ExecuteScalar() == "旧分支";
        }
        Check(preservedV3, "升级备份保留原schema3版本和原分支");
        var legacyJson = Path.Combine(directory, "hierarchy-v3.json");
        File.WriteAllText(legacyJson, """
            {"Version":3,"ExportedAt":"2026-10-24T12:00:00","Branches":[{"Id":1,"Direction":"Misc","Name":"取证"}],
            "Challenges":[],"Tools":[],"ToolUses":[]}
            """);
        var old = store.ReadBackup(legacyJson);
        Check(old.Version == 5 && old.Branches.Single().ParentId is null, "JSON Version3缺省ParentId兼容");
        store.RestoreBackup(old);
        Check(store.GetBranches().Single().Name == "取证" && store.GetBranches().Single().ParentId is null, "旧Version3恢复成功");
        return count;
    }
}
