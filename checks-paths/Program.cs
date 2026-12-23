using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using OneZzz;

var workspace = new DirectoryInfo(AppContext.BaseDirectory);
while (workspace is not null && !Directory.Exists(Path.Combine(workspace.FullName, "src"))) workspace = workspace.Parent;
var output = Path.Combine(workspace!.FullName, "tmp", "path-checks", Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(output);
int count = 0;
void Check(bool value, string label) { if (!value) throw new Exception(label); count++; }
void Reject(Action action, string label) { try { action(); } catch { count++; return; } throw new Exception(label); }
string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
void Seed(string folder, string title)
{
    Directory.CreateDirectory(folder);
    using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(folder, "ctf.db"), Pooling = false }.ToString());
    connection.Open(); using var command = connection.CreateCommand();
    command.CommandText = """
        CREATE TABLE branches(id INTEGER PRIMARY KEY,direction TEXT NOT NULL,name TEXT NOT NULL);
        CREATE TABLE challenges(id TEXT PRIMARY KEY,title TEXT NOT NULL,direction TEXT NOT NULL);
        INSERT INTO branches VALUES(1,'Pwn','栈溢出');
        INSERT INTO challenges VALUES('original',@title,'Pwn');
        PRAGMA user_version=5;
        """;
    command.Parameters.AddWithValue("@title", title); command.ExecuteNonQuery();
}
long Number(string folder)
{
    using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(folder, "ctf.db"), Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
    connection.Open(); using var command = connection.CreateCommand(); command.CommandText = "SELECT COUNT(*) FROM challenges";
    return Convert.ToInt64(command.ExecuteScalar());
}
Check(Path.IsPathFullyQualified(DataHome.Root) && DataHome.Root == Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".1zzzCTF"), "统一目录位于UserProfile下且不在AppData");
var source = Path.Combine(output, "legacy");
var target = Path.Combine(output, "unified");
Seed(source, "原有题目");
foreach (var file in new[] { "interface.json", "preview-position.json", "orb-position.json", "study-timer.json", "catalog-v1.initialized" })
    File.WriteAllText(Path.Combine(source, file), "保留-" + file);
Directory.CreateDirectory(Path.Combine(source, "branding", "tmp"));
File.WriteAllText(Path.Combine(source, "branding", "current.json"), "{\"Hash\":\"original\"}");
File.WriteAllText(Path.Combine(source, "branding", "badge-original.ico"), "icon-bytes");
File.WriteAllText(Path.Combine(source, "branding", "tmp", "incomplete.tmp"), "不迁移临时文件");
var originalDatabaseHash = Hash(Path.Combine(source, "ctf.db"));
DataHome.MigrateFrom(source, target);
Check(Number(target) == 1 && Hash(Path.Combine(source, "ctf.db")) == originalDatabaseHash, "SQLite备份迁移且原库保留不变");
Check(File.Exists(Path.Combine(target, "data-home.json")), "迁移库落盘后写统一目录标记");
foreach (var file in new[] { "interface.json", "preview-position.json", "orb-position.json", "study-timer.json", "catalog-v1.initialized" })
    Check(File.ReadAllText(Path.Combine(target, file)) == File.ReadAllText(Path.Combine(source, file)), "同源设置或计时标记复制");
Check(File.Exists(Path.Combine(target, "branding", "current.json")) && File.Exists(Path.Combine(target, "branding", "badge-original.ico")), "图标元数据及文件复制");
Check(!Directory.Exists(Path.Combine(target, "branding", "tmp")) && File.Exists(Path.Combine(source, "branding", "tmp", "incomplete.tmp")), "不迁移源临时杂物也不删除旧源");
Check(!Directory.EnumerateFileSystemEntries(Path.Combine(target, "tmp")).Any(), "迁移完成清理暂存目录");
var canonicalHash = Hash(Path.Combine(target, "ctf.db"));
var other = Path.Combine(output, "different"); Seed(other, "另一个分支的数据");
DataHome.MigrateFrom(other, target);
Check(Hash(Path.Combine(target, "ctf.db")) == canonicalHash && File.ReadAllText(Path.Combine(target, "interface.json")) == "保留-interface.json", "已有目标数据库和设置永不替换");
Check(DataHome.Prepare(target, [source, other]) == Path.GetFullPath(target) && Hash(Path.Combine(target, "ctf.db")) == canonicalHash, "重开统一库优先保留且不重新迁移");
File.Delete(Path.Combine(target, "data-home.json"));
DataHome.Prepare(target, [source]);
Check(File.Exists(Path.Combine(target, "data-home.json")), "已存在且验证通过目标补写标记");
var conflictTarget = Path.Combine(output, "conflict");
Reject(() => DataHome.Prepare(conflictTarget, [source, other]), "多份不同内容数据库明确拒绝自动选择");
Check(!File.Exists(Path.Combine(conflictTarget, "ctf.db")) && Hash(Path.Combine(source, "ctf.db")) == originalDatabaseHash, "冲突不创建目标空库也不改源");
var duplicate = Path.Combine(output, "same"); Directory.CreateDirectory(duplicate);
File.Copy(Path.Combine(source, "ctf.db"), Path.Combine(duplicate, "ctf.db"));
var sameTarget = Path.Combine(output, "same-target");
Check(DataHome.Prepare(sameTarget, [source, duplicate]) == Path.GetFullPath(sameTarget) && Number(sameTarget) == 1, "内容相同副本允许迁移");
var bad = Path.Combine(output, "bad"); Directory.CreateDirectory(bad); File.WriteAllText(Path.Combine(bad, "ctf.db"), "broken");
var badTarget = Path.Combine(output, "bad-target");
Reject(() => DataHome.MigrateFrom(bad, badTarget), "坏库拒绝迁移");
Reject(() => DataHome.Prepare(badTarget, [bad]), "坏候选停止而非忽略后创建空库");
Check(!File.Exists(Path.Combine(badTarget, "ctf.db")) && File.ReadAllText(Path.Combine(bad, "ctf.db")) == "broken", "坏源不修改不生成空库");
var missingTarget = Path.Combine(output, "missing-target");
Reject(() => DataHome.MigrateFrom(Path.Combine(output, "missing-source"), missingTarget), "缺少源数据库拒绝");
Check(!File.Exists(Path.Combine(missingTarget, "ctf.db")), "缺少源不创建空库");
var invalidTarget = Path.Combine(output, "invalid-target"); Directory.CreateDirectory(invalidTarget); File.WriteAllText(Path.Combine(invalidTarget, "ctf.db"), "bad-existing");
Reject(() => DataHome.Prepare(invalidTarget, [source]), "已存在坏目标报错不自动覆盖");
Check(File.ReadAllText(Path.Combine(invalidTarget, "ctf.db")) == "bad-existing", "坏目标原文件仍保留");
var newTarget = Path.Combine(output, "first-install");
Check(DataHome.Prepare(newTarget, []) == Path.GetFullPath(newTarget) && !File.Exists(Path.Combine(newTarget, "ctf.db")), "无任何候选首次准备只建目录不创建SQLite空库");
File.WriteAllText(Path.Combine(newTarget, "catalog-v1.initialized"), "1");
Reject(() => DataHome.Prepare(newTarget, []), "首次运行已初始化但未二次启动时，缺库仍应被拦截");
Check(!File.Exists(Path.Combine(newTarget, "ctf.db")), "首次缺库后不回退空库");
File.Delete(Path.Combine(target, "ctf.db"));
Reject(() => DataHome.Prepare(target, [source]), "已有统一目录标记却缺库时不回退旧数据");
Reject(() => DataHome.MigrateFrom(source, target), "显式迁移也拒绝覆盖已启用目录的缺库异常");
Check(!File.Exists(Path.Combine(target, "ctf.db")) && Hash(Path.Combine(source, "ctf.db")) == originalDatabaseHash
    && File.Exists(Path.Combine(target, "data-home.json")), "标记保护失败后旧源完整且未创建空库");
var versioned = Path.Combine(output, "history-schema"); Seed(versioned, "历史版本保留题目");
void SetVersion(int version)
{
    using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(versioned, "ctf.db"), Pooling = false }.ToString());
    connection.Open(); using var command = connection.CreateCommand(); command.CommandText = $"PRAGMA user_version={version}"; command.ExecuteNonQuery();
}
SetVersion(6);
Check(DataHome.Prepare(versioned, []) == Path.GetFullPath(versioned) && Number(versioned) == 1, "历史schema6数据库仍使用原数据目录");
SetVersion(7);
Reject(() => DataHome.Prepare(versioned, []), "未来版本仍拒绝打开且不回退空库");
Console.WriteLine($"持久化路径检查：{count} 项通过。目录：{output}");
