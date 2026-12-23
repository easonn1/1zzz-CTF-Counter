using System.Globalization;
using Microsoft.Data.Sqlite;

namespace OneZzz;

public sealed partial class SqliteStore : IChallengeStore, IStudyStore, IHistoryStore
{
    private readonly SqliteConnection db;
    private readonly string databasePath;

    public SqliteStore(string databasePath)
    {
        this.databasePath = Path.GetFullPath(databasePath);
        Directory.CreateDirectory(Path.GetDirectoryName(this.databasePath)!);
        db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = this.databasePath, ForeignKeys = true }.ToString());
        db.Open();
        try
        {
            using var versionCommand = Command("PRAGMA user_version");
            var version = Convert.ToInt32(versionCommand.ExecuteScalar());
            if (version > 6) throw new ArgumentException("数据库版本高于当前应用支持的版本。");
            using var tableCommand = Command("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='challenges'");
            var existing = Convert.ToInt32(tableCommand.ExecuteScalar()) > 0;
            if (version < 6 && existing) SaveDatabaseBackup(version < 2 ? "before-difficulty-migration" : "before-schema-migration");
            using var migration = db.BeginTransaction();
            Execute("""
            CREATE TABLE IF NOT EXISTS branches (
                id INTEGER PRIMARY KEY, direction TEXT NOT NULL,
                name TEXT NOT NULL COLLATE NOCASE,
                parent_id INTEGER REFERENCES branches(id) ON DELETE SET NULL, UNIQUE(direction,name));
            CREATE TABLE IF NOT EXISTS challenges (
                id TEXT PRIMARY KEY, title TEXT NOT NULL, direction TEXT NOT NULL,
                branch_id INTEGER REFERENCES branches(id) ON DELETE SET NULL,
                difficulty INTEGER NOT NULL CHECK(difficulty BETWEEN 1 AND 3),
                solved INTEGER NOT NULL, completed_on TEXT,
                source TEXT NOT NULL, link TEXT NOT NULL, notes TEXT NOT NULL, created_at TEXT NOT NULL,
                group_name TEXT NOT NULL DEFAULT '');
            CREATE TABLE IF NOT EXISTS tools (
                id TEXT PRIMARY KEY, name TEXT NOT NULL COLLATE NOCASE UNIQUE,
                category TEXT NOT NULL, purpose TEXT NOT NULL, reference TEXT NOT NULL,
                progress INTEGER NOT NULL CHECK(progress BETWEEN 0 AND 100), notes TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS tool_uses (
                id TEXT PRIMARY KEY, tool_id TEXT NOT NULL REFERENCES tools(id) ON DELETE CASCADE,
                used_on TEXT NOT NULL, notes TEXT NOT NULL,
                challenge_id TEXT REFERENCES challenges(id) ON DELETE CASCADE,
                UNIQUE(tool_id,challenge_id));
            CREATE TABLE IF NOT EXISTS courses (
                id TEXT PRIMARY KEY, name TEXT NOT NULL COLLATE NOCASE, subject TEXT NOT NULL COLLATE NOCASE,
                chapter TEXT NOT NULL, notes TEXT NOT NULL, UNIQUE(subject,name));
            CREATE TABLE IF NOT EXISTS study_records (
                id TEXT PRIMARY KEY, course_id TEXT NOT NULL REFERENCES courses(id) ON DELETE CASCADE,
                study_date TEXT NOT NULL, seconds INTEGER NOT NULL CHECK(seconds BETWEEN 1 AND 86400),
                chapter TEXT NOT NULL, notes TEXT NOT NULL, method INTEGER NOT NULL CHECK(method IN (0,1)));
            CREATE INDEX IF NOT EXISTS study_records_course_date ON study_records(course_id,study_date);
            CREATE TABLE IF NOT EXISTS operation_history (
                id INTEGER PRIMARY KEY AUTOINCREMENT, occurred_at TEXT NOT NULL, summary TEXT NOT NULL,
                details TEXT NOT NULL, changes TEXT NOT NULL, undone_at TEXT, barrier INTEGER NOT NULL DEFAULT 0);
            """, migration);
            if (existing && version < 3)
                Execute("ALTER TABLE challenges ADD COLUMN group_name TEXT NOT NULL DEFAULT '';", migration);
            if (existing && version < 4)
                Execute("ALTER TABLE branches ADD COLUMN parent_id INTEGER REFERENCES branches(id) ON DELETE SET NULL;", migration);
            if (version < 2)
                Execute("UPDATE challenges SET difficulty=CASE WHEN difficulty<=2 THEN 1 WHEN difficulty=3 THEN 2 ELSE 3 END;", migration);
            Execute("PRAGMA user_version=6;", migration);
            migration.Commit();
        }
        catch { db.Dispose(); throw; }
    }

    private SqliteCommand Command(string sql, SqliteTransaction? transaction = null, params object?[] values)
    {
        var command = db.CreateCommand();
        command.CommandText = sql;
        command.Transaction = transaction;
        for (var i = 0; i < values.Length; i++) command.Parameters.AddWithValue("@p" + i, values[i] ?? DBNull.Value);
        return command;
    }

    private void Execute(string sql, SqliteTransaction? transaction = null, params object?[] values)
    {
        using var command = Command(sql, transaction, values);
        command.ExecuteNonQuery();
    }

    private static void CheckDirection(string direction)
    {
        if (!Tracks.All.Contains(direction)) throw new ArgumentException("方向必须为 Pwn、Reverse、Crypto、Misc 或 Web。");
    }

    public IReadOnlyList<Branch> GetBranches(string? direction = null)
    {
        if (direction is not null) CheckDirection(direction);
        using var command = Command("SELECT id,direction,name,parent_id FROM branches ORDER BY id");
        using var reader = command.ExecuteReader();
        var branches = new List<Branch>();
        while (reader.Read())
            if (direction is null || reader.GetString(1) == direction)
                branches.Add(new(reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetInt64(3)));
        return branches;
    }

    public Branch SaveBranch(Branch branch)
    {
        CheckDirection(branch.Direction);
        var name = branch.Name?.Trim();
        if (string.IsNullOrEmpty(name) || branch.Id < 0) throw new ArgumentException("分支名称不能为空，ID 必须为非负数。");
        var branches = GetBranches();
        if (branches.Any(b => b.Id != branch.Id && b.Direction == branch.Direction && string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("该方向已经存在同名分支。");
        OrderBranches(branches.Where(b => b.Id != branch.Id).Append(branch with { Name = name }).ToList());
        if (branch.Id == 0)
        {
            return Change("新增题型", transaction =>
            {
                using var command = Command("INSERT INTO branches(direction,name,parent_id) VALUES(@p0,@p1,@p2) RETURNING id", transaction, branch.Direction, name, branch.ParentId);
                return new Branch(Convert.ToInt64(command.ExecuteScalar()), branch.Direction, name, branch.ParentId);
            });
        }
        var current = branches.SingleOrDefault(b => b.Id == branch.Id) ?? throw new ArgumentException("分支不存在。");
        if (current.Direction != branch.Direction) throw new ArgumentException("不能修改已有分支的方向，请创建新分支。");
        Change("修改题型", transaction => { Execute("UPDATE branches SET name=@p0,parent_id=@p1 WHERE id=@p2", transaction, name, branch.ParentId, branch.Id); return 0; });
        return branch with { Name = name };
    }

    public void DeleteBranch(long id) => Change("删除题型", transaction => { Execute("DELETE FROM branches WHERE id=@p0", transaction, id); return 0; });

    private static List<Branch> OrderBranches(IReadOnlyList<Branch> branches)
    {
        var map = branches.ToDictionary(b => b.Id);
        foreach (var branch in branches)
            if (branch.ParentId is long parent && (parent <= 0 || parent == branch.Id
                || !map.TryGetValue(parent, out var ancestor) || ancestor.Direction != branch.Direction))
                throw new ArgumentException("父题型必须存在、属于同一方向且不能为自身。");
        var children = branches.Where(b => b.ParentId is not null).ToLookup(b => b.ParentId!.Value);
        var queue = new Queue<Branch>(branches.Where(b => b.ParentId is null));
        var ordered = new List<Branch>();
        while (queue.TryDequeue(out var branch))
        {
            ordered.Add(branch);
            foreach (var child in children[branch.Id]) queue.Enqueue(child);
        }
        if (ordered.Count != branches.Count) throw new ArgumentException("题型层级不能形成循环。");
        return ordered;
    }

    public IReadOnlyList<Challenge> GetChallenges(ChallengeFilter? filter = null)
    {
        var uses = GetToolUses().Where(u => u.ChallengeId is not null).ToLookup(u => u.ChallengeId!);
        using var command = Command("SELECT id,title,direction,branch_id,difficulty,solved,completed_on,source,link,notes,created_at,group_name FROM challenges ORDER BY created_at DESC,id");
        using var reader = command.ExecuteReader();
        var items = new List<Challenge>();
        while (reader.Read()) items.Add(new Challenge
        {
            Id = reader.GetString(0), Title = reader.GetString(1), Direction = reader.GetString(2),
            BranchId = reader.IsDBNull(3) ? null : reader.GetInt64(3), Difficulty = reader.GetInt32(4),
            Solved = reader.GetBoolean(5), CompletedOn = reader.IsDBNull(6) ? null : DateOnly.ParseExact(reader.GetString(6), "yyyy-MM-dd", CultureInfo.InvariantCulture),
            Source = reader.GetString(7), Link = reader.GetString(8), Notes = reader.GetString(9),
            CreatedAt = DateTime.Parse(reader.GetString(10), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            Group = reader.GetString(11), ToolIds = uses[reader.GetString(0)].Select(u => u.ToolId).ToList()
        });
        if (filter is null) return items;
        HashSet<long>? branchIds = null;
        if (filter.BranchId is long branchId)
        {
            branchIds = [branchId];
            var children = GetBranches().Where(b => b.ParentId is not null).ToLookup(b => b.ParentId!.Value);
            var pending = new Queue<long>(branchIds);
            while (pending.TryDequeue(out var parent))
                foreach (var child in children[parent])
                    if (branchIds.Add(child.Id)) pending.Enqueue(child.Id);
        }
        // ponytail: 本地个人题库在内存筛选；达到十万条后改为 SQL WHERE。
        return items.Where(c => (filter.Direction is null || c.Direction == filter.Direction)
            && (branchIds is null || c.BranchId is long id && branchIds.Contains(id))
            && (filter.Difficulty is null || c.Difficulty == filter.Difficulty)
            && (filter.Solved is null || c.Solved == filter.Solved)
            && (filter.From is null || c.Solved && c.CompletedOn >= filter.From)
            && (filter.To is null || c.Solved && c.CompletedOn <= filter.To)
            && (string.IsNullOrWhiteSpace(filter.Search) || new[] { c.Title, c.Source, c.Notes, c.Link, c.Group }.Any(s => s.Contains(filter.Search.Trim(), StringComparison.OrdinalIgnoreCase)))).ToList();
    }

    public bool HasDuplicate(Challenge challenge) => GetChallenges().Any(c => !string.Equals(c.Id, challenge.Id, StringComparison.OrdinalIgnoreCase)
        && c.Direction == challenge.Direction && string.Equals(c.Title, challenge.Title.Trim(), StringComparison.OrdinalIgnoreCase)
        && string.Equals(c.Group, challenge.Group.Trim(), StringComparison.OrdinalIgnoreCase)
        && string.Equals(c.Source, challenge.Source.Trim(), StringComparison.OrdinalIgnoreCase));

    private static Challenge ValidateChallenge(Challenge item, IReadOnlyList<Branch> branches, bool normalize)
    {
        if (item is null) throw new ArgumentException("题目不能为空。");
        CheckDirection(item.Direction);
        if (!Guid.TryParseExact(item.Id, "N", out _) || string.IsNullOrWhiteSpace(item.Title)
            || item.Difficulty is < 1 or > 3 || item.Source is null || item.Link is null || item.Notes is null
            || item.CreatedAt == default || item.Group is null || item.ToolIds is null
            || item.ToolIds.Any(id => !Guid.TryParseExact(id, "N", out _))
            || item.ToolIds.Distinct(StringComparer.OrdinalIgnoreCase).Count() != item.ToolIds.Count)
            throw new ArgumentException("题目 ID、题名、难度或字段格式无效。");
        if (item.BranchId is not null && !branches.Any(b => b.Id == item.BranchId && b.Direction == item.Direction))
            throw new ArgumentException("题型分支不存在或不属于该方向。");
        if (!normalize && (item.Solved != (item.CompletedOn is not null))) throw new ArgumentException("完成状态与完成日期不一致。");
        return item with { Id = Guid.Parse(item.Id).ToString("N"), Title = item.Title.Trim(), Source = item.Source.Trim(), Link = item.Link.Trim(),
            Group = item.Group.Trim(), ToolIds = item.ToolIds.Select(id => Guid.Parse(id).ToString("N")).ToList(),
            CompletedOn = item.Solved ? item.CompletedOn ?? DateOnly.FromDateTime(DateTime.Now) : null };
    }

    public Challenge SaveChallenge(Challenge challenge) => SaveChallenges([challenge])[0];

    public IReadOnlyList<Challenge> SaveChallenges(IReadOnlyList<Challenge> challenges)
    {
        if (challenges is null || challenges.Count is < 1 or > 500) throw new ArgumentException("批量保存数量必须为 1 至 500。");
        var branches = GetBranches();
        var tools = GetTools().Select(t => t.Id).ToHashSet();
        var items = challenges.Select(c => ValidateChallenge(c, branches, true)).ToList();
        if (items.Select(c => c.Id).Distinct().Count() != items.Count) throw new ArgumentException("批量题目 ID 不能重复。");
        if (items.Any(c => c.ToolIds.Any(id => !tools.Contains(id)))) throw new ArgumentException("关联工具不存在。");
        return Change(items.Count == 1 ? "保存题目" : $"批量保存 {items.Count} 道题目", transaction =>
        {
            foreach (var item in items) { WriteChallenge(item, transaction); SyncToolUses(item, transaction); }
            return (IReadOnlyList<Challenge>)items;
        });
    }

    private void WriteChallenge(Challenge c, SqliteTransaction? transaction = null) => Execute("""
        INSERT INTO challenges(id,title,direction,branch_id,difficulty,solved,completed_on,source,link,notes,created_at,group_name)
        VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,@p11)
        ON CONFLICT(id) DO UPDATE SET title=excluded.title,direction=excluded.direction,branch_id=excluded.branch_id,
            difficulty=excluded.difficulty,solved=excluded.solved,completed_on=excluded.completed_on,
            source=excluded.source,link=excluded.link,notes=excluded.notes,created_at=excluded.created_at,group_name=excluded.group_name
        """, transaction, c.Id, c.Title, c.Direction, c.BranchId, c.Difficulty, c.Solved,
        c.CompletedOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), c.Source, c.Link, c.Notes,
        c.CreatedAt.ToString("O", CultureInfo.InvariantCulture), c.Group);

    public void DeleteChallenge(string id) => Change("删除题目", transaction => { Execute("DELETE FROM challenges WHERE id=@p0", transaction, id); return 0; });

    public Stats GetStats(DateOnly? today = null)
    {
        var date = today ?? DateOnly.FromDateTime(DateTime.Now);
        var week = date.AddDays(-((int)date.DayOfWeek + 6) % 7);
        var month = new DateOnly(date.Year, date.Month, 1);
        var all = GetChallenges();
        var done = all.Where(c => c.Solved).ToList();
        return new(done.Count, done.Count(c => c.CompletedOn == date),
            done.Count(c => c.CompletedOn >= week && c.CompletedOn <= date),
            done.Count(c => c.CompletedOn >= month && c.CompletedOn <= date), all.Count(c => !c.Solved),
            Tracks.All.ToDictionary(d => d, d => done.Count(c => c.Direction == d)),
            GetBranches().ToDictionary(b => b.Id, b => done.Count(c => c.BranchId == b.Id)),
            Enumerable.Range(1, 3).ToDictionary(d => d, d => done.Count(c => c.Difficulty == d)));
    }

    public void Dispose() => db.Dispose();
}
