using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace OneZzz;

public sealed partial class SqliteStore
{
    // 顺序按父表先于子表；只有变化行持久化，整库快照仅在事务内存中比较。
    static readonly (string Name, string Columns)[] HistoryTables = [
        ("branches", "id,direction,name,parent_id"),
        ("tools", "id,name,category,purpose,reference,progress,notes"),
        ("courses", "id,name,subject,chapter,notes"),
        ("challenges", "id,title,direction,branch_id,difficulty,solved,completed_on,source,link,notes,created_at,group_name"),
        ("tool_uses", "id,tool_id,used_on,notes,challenge_id"),
        ("study_records", "id,course_id,study_date,seconds,chapter,notes,method")];
    sealed record RowChange(string Table, string Id, JsonElement[]? Before, JsonElement[]? After);
    int historySuspensions;

    public IDisposable SuspendHistory() { historySuspensions++; return new HistoryPause(this); }
    sealed class HistoryPause(SqliteStore owner) : IDisposable
    {
        bool disposed;
        public void Dispose() { if (disposed) return; owner.historySuspensions--; disposed = true; }
    }

    Dictionary<string, Dictionary<string, JsonElement[]>> Snapshot(SqliteTransaction transaction)
    {
        var snapshot = new Dictionary<string, Dictionary<string, JsonElement[]>>();
        foreach (var table in HistoryTables)
        {
            using var command = Command($"SELECT {table.Columns} FROM {table.Name}", transaction);
            using var reader = command.ExecuteReader();
            var rows = new Dictionary<string, JsonElement[]>();
            while (reader.Read())
            {
                var values = Enumerable.Range(0, reader.FieldCount)
                    .Select(i => JsonSerializer.SerializeToElement(reader.IsDBNull(i) ? null : reader.GetValue(i))).ToArray();
                rows.Add(values[0].ToString(), values);
            }
            snapshot.Add(table.Name, rows);
        }
        return snapshot;
    }

    static bool Same(JsonElement[]? a, JsonElement[]? b) => a is null || b is null ? a is null && b is null
        : a.Length == b.Length && a.Zip(b).All(pair => pair.First.GetRawText() == pair.Second.GetRawText());

    static List<RowChange> Changes(Dictionary<string, Dictionary<string, JsonElement[]>> before,
        Dictionary<string, Dictionary<string, JsonElement[]>> after)
    {
        var changes = new List<RowChange>();
        foreach (var table in HistoryTables)
            foreach (var id in before[table.Name].Keys.Union(after[table.Name].Keys))
            {
                var a = before[table.Name].GetValueOrDefault(id); var b = after[table.Name].GetValueOrDefault(id);
                if (!Same(a, b)) changes.Add(new(table.Name, id, a, b));
            }
        return changes;
    }

    T Change<T>(string summary, Func<SqliteTransaction, T> action)
    {
        using var transaction = db.BeginTransaction();
        var before = historySuspensions == 0 ? Snapshot(transaction) : null;
        var result = action(transaction);
        if (before is not null)
        {
            var after = Snapshot(transaction);
            var changes = Changes(before, after);
            if (changes.Count > 0) AddHistory(transaction, Summarize(summary, changes, before, after), Describe(changes, before, after), changes);
        }
        transaction.Commit();
        return result;
    }

    void AddHistory(SqliteTransaction transaction, string summary, string details, List<RowChange>? changes = null, bool barrier = false)
        => Execute("INSERT INTO operation_history(occurred_at,summary,details,changes,barrier) VALUES(@p0,@p1,@p2,@p3,@p4)",
            transaction, DateTime.Now.ToString("O", CultureInfo.InvariantCulture), summary, details, JsonSerializer.Serialize(changes ?? []), barrier);

    static string Summarize(string requested, List<RowChange> changes, Dictionary<string, Dictionary<string, JsonElement[]>> before,
        Dictionary<string, Dictionary<string, JsonElement[]>> after)
    {
        var table = requested.Contains("学习记录") ? "study_records" : requested.Contains("工具使用") ? "tool_uses"
            : requested.Contains("题型") ? "branches" : requested.Contains("题目") ? "challenges" : requested.Contains("课程") ? "courses" : "tools";
        var rows = changes.Where(c => c.Table == table).ToList();
        if (rows.Count == 0) return requested;
        var label = table switch { "branches" => "题型", "challenges" => "题目", "courses" => "课程", "study_records" => "学习",
            "tool_uses" => "工具使用", _ => "工具" };
        int added = rows.Count(c => c.Before is null), deleted = rows.Count(c => c.After is null);
        string action = added == rows.Count ? (table is "challenges" or "study_records" ? "录入" : "新增")
            : deleted == rows.Count ? "删除" : added == 0 && deleted == 0 ? "修改" : "保存";
        var parts = new List<string> { action + label };
        var values = rows.Select(c => c.After ?? c.Before!).ToList();
        if (table == "study_records" || table == "tool_uses")
        {
            var related = table == "study_records" ? "courses" : "tools";
            var names = values.Select(r => (after[related].GetValueOrDefault(r[1].ToString()) ?? before[related].GetValueOrDefault(r[1].ToString()))?[1].ToString() ?? r[1].ToString()).Distinct().ToList();
            parts.Add(names.Count == 1 ? names[0] : table == "study_records" ? "多门课程" : "多个工具");
        }
        else if (rows.Count == 1) parts.Add(values[0][table == "branches" ? 2 : 1].ToString());
        else if (table == "challenges")
        {
            var groups = values.Select(r => r[11].ToString()).Where(g => g.Length > 0).Distinct().ToList();
            if (groups.Count > 0) parts.Add(groups.Count == 1 ? groups[0] : "多个题组");
        }
        parts.Add(rows.Count + (table == "challenges" ? "道" : table == "study_records" ? "段" : table == "courses" ? "门" : table == "tool_uses" ? "次" : "项"));
        if (table == "study_records")
        {
            var seconds = values.Sum(r => r[3].GetInt64());
            parts.Add(seconds < 60 ? $"{seconds}秒" : $"{seconds / 60}分" + (seconds % 60 == 0 ? "" : $"{seconds % 60}秒"));
        }
        if (action == "保存") parts.Add($"新增{added} / 修改{rows.Count - added - deleted} / 删除{deleted}");
        return string.Join(" · ", parts);
    }

    static string Describe(List<RowChange> changes, Dictionary<string, Dictionary<string, JsonElement[]>> before,
        Dictionary<string, Dictionary<string, JsonElement[]>> after)
    {
        string Name(string table, string id) => (after[table].GetValueOrDefault(id) ?? before[table].GetValueOrDefault(id))?[1].ToString() ?? id;
        var labels = new Dictionary<string, string> { ["branches"] = "题型", ["tools"] = "工具", ["courses"] = "课程",
            ["challenges"] = "题目", ["tool_uses"] = "工具使用", ["study_records"] = "学习记录" };
        var totals = string.Join("；", changes.GroupBy(c => c.Table).Select(g => $"{labels[g.Key]} {g.Count()} 条"));
        var lines = changes.Take(20).Select(c =>
        {
            var row = c.After ?? c.Before!;
            string text = c.Table switch
            {
                "branches" => row[2].ToString(),
                "tool_uses" => $"「{Name("tools", row[1].ToString())}」 · {row[2]}" + (row[4].ValueKind == JsonValueKind.Null ? " · 自主练习" : $" · 题目「{Name("challenges", row[4].ToString())}」"),
                "study_records" => $"「{Name("courses", row[1].ToString())}」 · {row[2]} · "
                    + (c.Before is not null && c.After is not null ? $"{c.Before[3]} → {c.After[3]} 秒" : $"{row[3]} 秒"),
                _ => row[1].ToString()
            };
            if (c.Before is { } old && c.After is { } current)
            {
                if (c.Table is "challenges" or "courses" or "tools" && old[1].ToString() != current[1].ToString())
                    text = $"「{old[1]}」 → 「{current[1]}」";
                if (c.Table == "challenges")
                {
                    if (old[4].GetRawText() != current[4].GetRawText()) text += $" · 难度 {old[4]} → {current[4]} 星";
                    string State(JsonElement value) => value.GetInt64() == 0 ? "进行中" : "已完成";
                    if (old[5].GetRawText() != current[5].GetRawText()) text += $" · {State(old[5])} → {State(current[5])}";
                    string Date(JsonElement value) => value.ValueKind == JsonValueKind.Null ? "无" : value.ToString();
                    if (old[6].GetRawText() != current[6].GetRawText()) text += $" · 完成日期 {Date(old[6])} → {Date(current[6])}";
                    if (old[11].ToString() != current[11].ToString()) text += $" · 题组「{old[11]}」 → 「{current[11]}」";
                    if (old[9].ToString() != current[9].ToString()) text += " · 备注已修改";
                }
                if (c.Table == "tools" && old[5].GetRawText() != current[5].GetRawText())
                    text += $" · 学习进度 {old[5]}% → {current[5]}%";
            }
            return $"{(c.Before is null ? "新增" : c.After is null ? "删除" : "修改")}{labels[c.Table]}：{text}";
        });
        return totals + "\n" + string.Join("\n", lines) + (changes.Count > 20 ? "\n其余变化已一并记录。" : "");
    }

    long LatestPending(SqliteTransaction? transaction = null)
    {
        using var command = Command("SELECT id FROM operation_history WHERE undone_at IS NULL ORDER BY id DESC LIMIT 1", transaction);
        return command.ExecuteScalar() is long id ? id : 0;
    }

    public IReadOnlyList<HistoryEntry> GetHistory(int limit = 200)
    {
        if (limit < 1) throw new ArgumentException("历史记录显示数量应为正整数。");
        var latest = LatestPending();
        using var command = Command("SELECT id,occurred_at,summary,details,undone_at,barrier FROM operation_history ORDER BY id DESC LIMIT @p0", null, limit);
        using var reader = command.ExecuteReader();
        var items = new List<HistoryEntry>();
        while (reader.Read())
        {
            DateTime Date(int index) => DateTime.Parse(reader.GetString(index), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            var undone = reader.IsDBNull(4) ? (DateTime?)null : Date(4);
            items.Add(new(reader.GetInt64(0), Date(1), reader.GetString(2), reader.GetString(3), undone,
                reader.GetInt64(0) == latest && undone is null && !reader.GetBoolean(5)));
        }
        return items;
    }

    public void Undo(long id)
    {
        try { UndoCore(id); }
        catch (SqliteException ex) { throw new InvalidOperationException("撤销遇到关联或唯一性冲突，已取消；现有数据保持不变。", ex); }
    }

    void UndoCore(long id)
    {
        using var transaction = db.BeginTransaction();
        if (id != LatestPending(transaction)) throw new InvalidOperationException("只能撤销最新一条未撤销的操作。");
        List<RowChange> changes;
        using (var command = Command("SELECT changes,barrier FROM operation_history WHERE id=@p0", transaction, id))
        using (var reader = command.ExecuteReader())
        {
            if (!reader.Read() || reader.GetBoolean(1)) throw new InvalidOperationException("完整备份恢复是不可撤销边界，不能撤销此前操作。");
            changes = JsonSerializer.Deserialize<List<RowChange>>(reader.GetString(0)) ?? throw new InvalidOperationException("历史内容无效。");
        }
        var expected = Snapshot(transaction);
        foreach (var change in changes)
            if (!expected.TryGetValue(change.Table, out var rows) || !Same(rows.GetValueOrDefault(change.Id), change.After))
                throw new InvalidOperationException("相关数据已发生变化，已停止撤销以保护现有记录。");
        Execute("PRAGMA defer_foreign_keys=ON", transaction);
        foreach (var table in HistoryTables.Reverse())
            foreach (var change in changes.Where(c => c.Table == table.Name && c.Before is null))
                Execute($"DELETE FROM {table.Name} WHERE id=@p0", transaction, change.Id);
        foreach (var table in HistoryTables)
        {
            var columns = table.Columns.Split(',');
            var sql = $"INSERT INTO {table.Name}({table.Columns}) VALUES({string.Join(",", columns.Select((_, i) => "@p" + i))}) "
                + "ON CONFLICT(id) DO UPDATE SET " + string.Join(",", columns.Skip(1).Select(c => c + "=excluded." + c));
            foreach (var change in changes.Where(c => c.Table == table.Name && c.Before is not null))
            {
                object? Value(JsonElement value) => value.ValueKind switch { JsonValueKind.Null => null, JsonValueKind.Number => value.GetInt64(), JsonValueKind.String => value.GetString(), _ => throw new InvalidOperationException("历史字段无效。") };
                Execute(sql, transaction, change.Before!.Select(Value).ToArray());
            }
        }
        foreach (var change in changes)
            if (change.Before is null) expected[change.Table].Remove(change.Id); else expected[change.Table][change.Id] = change.Before;
        if (Changes(expected, Snapshot(transaction)).Count > 0)
            throw new InvalidOperationException("撤销会影响其他记录，已取消本次操作。");
        using (var command = Command("PRAGMA foreign_key_check", transaction))
        using (var reader = command.ExecuteReader())
            if (reader.Read()) throw new InvalidOperationException("撤销存在关联冲突，已取消本次操作。");
        Execute("UPDATE operation_history SET undone_at=@p0 WHERE id=@p1", transaction, DateTime.Now.ToString("O", CultureInfo.InvariantCulture), id);
        transaction.Commit();
    }
}
