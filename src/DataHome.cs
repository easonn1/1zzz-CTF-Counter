using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace OneZzz;

public static class DataHome
{
    public static string Root { get; } = UserRoot();

    static string UserRoot()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrWhiteSpace(profile) || !Path.IsPathFullyQualified(profile))
            throw new InvalidOperationException("无法确定用户目录，已停止创建数据文件。");
        return Path.Combine(Path.GetFullPath(profile), ".1zzzCTF");
    }

    public static string Prepare() => Prepare(Root, LegacySources());

    // 此重载允许迁移检查使用隔离目录，不接触真实用户数据。
    public static string Prepare(string target, IEnumerable<string> sources)
    {
        target = Path.GetFullPath(target);
        RejectMissingDatabase(target);
        if (File.Exists(Path.Combine(target, "ctf.db")))
        {
            Inspect(Path.Combine(target, "ctf.db"));
            WriteMarker(target);
            return target;
        }
        var candidates = sources.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(p => File.Exists(Path.Combine(p, "ctf.db")))
            .Select(p => (Path: p, Hash: Inspect(Path.Combine(p, "ctf.db")))).ToList();
        if (candidates.Select(c => c.Hash).Distinct().Skip(1).Any())
            throw new InvalidOperationException("发现多个内容不同的旧数据库，已停止自动迁移。请先备份并核对，不能自动覆盖：\n"
                + string.Join("\n", candidates.Select(c => c.Path + " · " + c.Hash)));
        if (candidates.Count > 0) MigrateFrom(candidates[0].Path, target);
        else Directory.CreateDirectory(target);
        return target;
    }

    static IEnumerable<string> LegacySources()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(local) || !Path.IsPathFullyQualified(local))
            throw new InvalidOperationException("无法确定旧数据目录，已停止自动迁移。");
        yield return Path.Combine(local, "1zzzCTF");
        var packages = Path.Combine(local, "Packages");
        if (!Directory.Exists(packages)) yield break;
        foreach (var package in Directory.EnumerateDirectories(packages, "OpenAI.Codex_*").Order(StringComparer.OrdinalIgnoreCase))
            yield return Path.Combine(package, "LocalCache", "Local", "1zzzCTF");
    }

    public static void MigrateFrom(string source, string target)
    {
        source = Path.GetFullPath(source); target = Path.GetFullPath(target);
        RejectMissingDatabase(target);
        var destination = Path.Combine(target, "ctf.db");
        if (File.Exists(destination)) { Inspect(destination); WriteMarker(target); return; }
        var sourceDatabase = Path.Combine(source, "ctf.db");
        var fingerprint = Inspect(sourceDatabase);
        var staging = Path.Combine(target, "tmp", "migration-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            var stagedDatabase = Path.Combine(staging, "ctf.db");
            using (var input = OpenRead(sourceDatabase))
            using (var output = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = stagedDatabase, Pooling = false }.ToString()))
            {
                output.Open(); input.BackupDatabase(output);
            }
            if (Inspect(stagedDatabase) != fingerprint)
                throw new IOException("迁移期间源数据库发生变化，请正常退出旧程序后重试。");
            foreach (var name in new[] { "interface.json", "preview-position.json", "orb-position.json", "study-timer.json", "catalog-v1.initialized" })
                if (File.Exists(Path.Combine(source, name))) File.Copy(Path.Combine(source, name), Path.Combine(staging, name));
            var branding = Path.Combine(source, "branding");
            if (Directory.Exists(branding))
            {
                var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
                foreach (var file in Directory.EnumerateFiles(branding, "*", options))
                {
                    var relative = Path.GetRelativePath(branding, file);
                    if (relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Contains("tmp", StringComparer.OrdinalIgnoreCase)) continue;
                    var copy = Path.Combine(staging, "branding", relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(copy)!); File.Copy(file, copy);
                }
            }
            foreach (var file in Directory.EnumerateFiles(staging, "*", SearchOption.AllDirectories).Where(p => p != stagedDatabase))
            {
                var copy = Path.Combine(target, Path.GetRelativePath(staging, file));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                if (!File.Exists(copy)) File.Move(file, copy);
            }
            // 数据库最后落盘作为提交点；不使用覆盖模式，已有目标库永不替换。
            File.Move(stagedDatabase, destination);
            WriteMarker(target);
        }
        finally
        {
            try { Directory.Delete(staging, true); } catch { }
        }
    }

    static void RejectMissingDatabase(string target)
    {
        if (!File.Exists(Path.Combine(target, "ctf.db")) &&
            (File.Exists(Path.Combine(target, "data-home.json")) || File.Exists(Path.Combine(target, "catalog-v1.initialized"))))
            throw new InvalidOperationException("统一数据目录已启用，但数据库缺失。已停止回退旧库或创建空库，请从备份恢复：" + target);
    }

    internal static void WriteMarker(string target)
    {
        var marker = Path.Combine(target, "data-home.json");
        if (File.Exists(marker)) return;
        var temporary = Path.Combine(target, "tmp");
        Directory.CreateDirectory(temporary);
        var staging = Path.Combine(temporary, "data-home-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(staging, JsonSerializer.Serialize(new { Version = 1, Database = "ctf.db" }));
            File.Move(staging, marker);
        }
        finally { try { File.Delete(staging); } catch { } }
    }

    static SqliteConnection OpenRead(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        try { connection.Open(); return connection; }
        catch { connection.Dispose(); throw; }
    }

    static string Inspect(string path)
    {
        using var connection = OpenRead(path);
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA integrity_check";
        if (!string.Equals(command.ExecuteScalar() as string, "ok", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("数据库完整性检查失败：" + path);
        command.CommandText = "PRAGMA foreign_key_check";
        using (var violations = command.ExecuteReader())
            if (violations.Read()) throw new InvalidDataException("数据库存在无效关联：" + path);
        command.CommandText = "PRAGMA user_version";
        var version = Convert.ToInt32(command.ExecuteScalar());
        if (version is < 0 or > 6) throw new InvalidDataException("数据库版本不受支持：" + path);
        command.CommandText = "SELECT id,title,direction FROM challenges LIMIT 1";
        using (command.ExecuteReader()) { }
        command.CommandText = "SELECT id,direction,name FROM branches LIMIT 1";
        using (command.ExecuteReader()) { }
        command.CommandText = "SELECT name,sql FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name";
        var tables = new List<(string Name, string Sql)>();
        using (var reader = command.ExecuteReader())
            while (reader.Read()) tables.Add((reader.GetString(0), reader.GetString(1)));
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Add(object? value) { hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(value)); hash.AppendData(new byte[] { 0 }); }
        Add(version);
        foreach (var table in tables)
        {
            Add(table.Name); Add(table.Sql);
            command.CommandText = "SELECT * FROM " + Quote(table.Name) + " LIMIT 0";
            string[] columns;
            using (var reader = command.ExecuteReader()) columns = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToArray();
            command.CommandText = "SELECT * FROM " + Quote(table.Name) + " ORDER BY " + string.Join(",", columns.Select(c => Quote(c) + " COLLATE BINARY"));
            using var rows = command.ExecuteReader();
            while (rows.Read()) Add(Enumerable.Range(0, rows.FieldCount).Select(i => rows.IsDBNull(i) ? null : rows.GetValue(i)).ToArray());
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    static string Quote(string name) => "\"" + name.Replace("\"", "\"\"") + "\"";
}
