using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;

namespace OneZzz;

public sealed partial class SqliteStore
{
    public IReadOnlyList<ToolEntry> GetTools(string? search = null)
    {
        using var command = Command("SELECT id,name,category,purpose,reference,progress,notes FROM tools ORDER BY name COLLATE NOCASE,id");
        using var reader = command.ExecuteReader();
        var tools = new List<ToolEntry>();
        while (reader.Read()) tools.Add(new ToolEntry { Id = reader.GetString(0), Name = reader.GetString(1),
            Category = reader.GetString(2), Purpose = reader.GetString(3), Reference = reader.GetString(4),
            Progress = reader.GetInt32(5), Notes = reader.GetString(6) });
        return string.IsNullOrWhiteSpace(search) ? tools : tools.Where(t => new[] { t.Name, t.Category, t.Purpose }
            .Any(s => s.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase))).ToList();
    }

    private static ToolEntry ValidateTool(ToolEntry tool)
    {
        if (tool is null || !Guid.TryParseExact(tool.Id, "N", out _) || string.IsNullOrWhiteSpace(tool.Name)
            || tool.Category is null || tool.Purpose is null || tool.Reference is null || tool.Notes is null
            || tool.Progress is < 0 or > 100) throw new ArgumentException("工具名称、ID、学习进度或字段无效。");
        return tool with { Id = Guid.Parse(tool.Id).ToString("N"), Name = tool.Name.Trim(), Category = tool.Category.Trim(),
            Purpose = tool.Purpose.Trim(), Reference = tool.Reference.Trim() };
    }

    public ToolEntry SaveTool(ToolEntry tool)
    {
        var item = ValidateTool(tool);
        if (GetTools().Any(t => t.Id != item.Id && string.Equals(t.Name, item.Name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("已经存在同名工具。");
        Change("保存工具", transaction => { WriteTool(item, transaction); return 0; });
        return item;
    }

    private void WriteTool(ToolEntry t, SqliteTransaction? transaction = null) => Execute("""
        INSERT INTO tools(id,name,category,purpose,reference,progress,notes) VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6)
        ON CONFLICT(id) DO UPDATE SET name=excluded.name,category=excluded.category,purpose=excluded.purpose,
            reference=excluded.reference,progress=excluded.progress,notes=excluded.notes
        """, transaction, t.Id, t.Name, t.Category, t.Purpose, t.Reference, t.Progress, t.Notes);

    public void DeleteTool(string id) => Change("删除工具", transaction => { Execute("DELETE FROM tools WHERE id=@p0", transaction, id); return 0; });

    public IReadOnlyList<ToolUse> GetToolUses(string? toolId = null)
    {
        using var command = Command("SELECT id,tool_id,used_on,notes,challenge_id FROM tool_uses WHERE @p0 IS NULL OR tool_id=@p0 ORDER BY used_on DESC,id", null, toolId);
        using var reader = command.ExecuteReader();
        var uses = new List<ToolUse>();
        while (reader.Read()) uses.Add(new ToolUse { Id = reader.GetString(0), ToolId = reader.GetString(1),
            UsedOn = DateOnly.ParseExact(reader.GetString(2), "yyyy-MM-dd", CultureInfo.InvariantCulture),
            Notes = reader.GetString(3), ChallengeId = reader.IsDBNull(4) ? null : reader.GetString(4) });
        return uses;
    }

    private static ToolUse ValidateToolUse(ToolUse use)
    {
        if (use is null || !Guid.TryParseExact(use.Id, "N", out _) || !Guid.TryParseExact(use.ToolId, "N", out _)
            || use.ChallengeId is not null && !Guid.TryParseExact(use.ChallengeId, "N", out _)
            || use.UsedOn == default || use.Notes is null) throw new ArgumentException("工具使用记录的 ID、日期或字段无效。");
        return use with { Id = Guid.Parse(use.Id).ToString("N"), ToolId = Guid.Parse(use.ToolId).ToString("N"),
            ChallengeId = use.ChallengeId is null ? null : Guid.Parse(use.ChallengeId).ToString("N") };
    }

    private static DateOnly ChallengeUseDate(Challenge c) => c.CompletedOn ?? DateOnly.FromDateTime(c.CreatedAt);

    public ToolUse SaveToolUse(ToolUse use)
    {
        var item = ValidateToolUse(use);
        if (!GetTools().Any(t => t.Id == item.ToolId)) throw new ArgumentException("工具不存在。");
        if (item.ChallengeId is not null)
        {
            var challenge = GetChallenges().SingleOrDefault(c => c.Id == item.ChallengeId) ?? throw new ArgumentException("关联题目不存在。");
            item = item with { UsedOn = ChallengeUseDate(challenge) };
        }
        Change("保存工具使用记录", transaction => { WriteToolUse(item, transaction); return 0; });
        return item;
    }

    private void WriteToolUse(ToolUse u, SqliteTransaction? transaction = null) => Execute("""
        INSERT INTO tool_uses(id,tool_id,used_on,notes,challenge_id) VALUES(@p0,@p1,@p2,@p3,@p4)
        ON CONFLICT(id) DO UPDATE SET tool_id=excluded.tool_id,used_on=excluded.used_on,notes=excluded.notes,challenge_id=excluded.challenge_id
        """, transaction, u.Id, u.ToolId, u.UsedOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), u.Notes, u.ChallengeId);

    public void DeleteToolUse(string id) => Change("删除工具使用记录", transaction => { Execute("DELETE FROM tool_uses WHERE id=@p0", transaction, id); return 0; });

    private void SyncToolUses(Challenge challenge, SqliteTransaction transaction)
    {
        var existing = new Dictionary<string, string>();
        using (var command = Command("SELECT tool_id,id FROM tool_uses WHERE challenge_id=@p0", transaction, challenge.Id))
        using (var reader = command.ExecuteReader())
            while (reader.Read()) existing.Add(reader.GetString(0), reader.GetString(1));
        foreach (var pair in existing)
            if (!challenge.ToolIds.Contains(pair.Key)) Execute("DELETE FROM tool_uses WHERE id=@p0", transaction, pair.Value);
        foreach (var id in challenge.ToolIds)
        {
            if (existing.TryGetValue(id, out var useId))
                Execute("UPDATE tool_uses SET used_on=@p0 WHERE id=@p1", transaction, ChallengeUseDate(challenge).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), useId);
            else WriteToolUse(new ToolUse { ToolId = id, ChallengeId = challenge.Id, UsedOn = ChallengeUseDate(challenge) }, transaction);
        }
    }

    public void ExportToolsCsv(string path)
    {
        var uses = GetToolUses().ToLookup(u => u.ToolId);
        using var writer = OpenCsv(path);
        writer.WriteLine("工具ID,工具名称,分类,用途,参考资料,学习进度,使用次数,最近使用,备注");
        foreach (var t in GetTools())
            writer.WriteLine(string.Join(",", new[] { t.Id, t.Name, t.Category, t.Purpose, t.Reference,
                t.Progress.ToString(CultureInfo.InvariantCulture), uses[t.Id].Count().ToString(CultureInfo.InvariantCulture),
                uses[t.Id].Select(u => (DateOnly?)u.UsedOn).Max()?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "", t.Notes }.Select(CsvCell)));
    }
}
