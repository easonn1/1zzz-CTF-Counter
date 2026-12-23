namespace OneZzz;

public static class Tracks
{
    public static readonly string[] All = ["Pwn", "Reverse", "Crypto", "Misc", "Web"];
}

public sealed record Branch(long Id, string Direction, string Name, long? ParentId = null);

public sealed record Challenge
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Title { get; init; } = "";
    public string Direction { get; init; } = "Pwn";
    public long? BranchId { get; init; }
    // 1 = 简单，2 = 中等，3 = 困难；旧五档由存储层按版本迁移。
    public int Difficulty { get; init; } = 1;
    public bool Solved { get; init; }
    public DateOnly? CompletedOn { get; init; }
    public string Source { get; init; } = "";
    public string Link { get; init; } = "";
    public string Notes { get; init; } = "";
    public string Group { get; init; } = "";
    public List<string> ToolIds { get; init; } = [];
    public DateTime CreatedAt { get; init; } = DateTime.Now;
}

public sealed record ChallengeFilter(string? Direction = null, long? BranchId = null,
    string? Search = null, int? Difficulty = null, bool? Solved = null,
    DateOnly? From = null, DateOnly? To = null);

public sealed record Stats(int Total, int Today, int Week, int Month, int InProgress,
    IReadOnlyDictionary<string, int> Directions, IReadOnlyDictionary<long, int> Branches,
    IReadOnlyDictionary<int, int> Difficulties);

public sealed record ToolEntry
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Name { get; init; } = "";
    public string Category { get; init; } = "基础";
    public string Purpose { get; init; } = "";
    public string Reference { get; init; } = "";
    public int Progress { get; init; }
    public string Notes { get; init; } = "";
}

public sealed record ToolUse
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string ToolId { get; init; } = "";
    public DateOnly UsedOn { get; init; } = DateOnly.FromDateTime(DateTime.Today);
    public string Notes { get; init; } = "";
    public string? ChallengeId { get; init; }
}

public sealed record BackupData(int Version, DateTime ExportedAt,
    List<Branch> Branches, List<Challenge> Challenges)
{
    public List<ToolEntry> Tools { get; init; } = [];
    public List<ToolUse> ToolUses { get; init; } = [];
    public List<Course> Courses { get; init; } = [];
    public List<StudyRecord> StudyRecords { get; init; } = [];
}

public interface IChallengeStore : IDisposable
{
    IReadOnlyList<Branch> GetBranches(string? direction = null);
    Branch SaveBranch(Branch branch);
    void DeleteBranch(long id);
    IReadOnlyList<Challenge> GetChallenges(ChallengeFilter? filter = null);
    bool HasDuplicate(Challenge challenge);
    Challenge SaveChallenge(Challenge challenge);
    IReadOnlyList<Challenge> SaveChallenges(IReadOnlyList<Challenge> challenges);
    void DeleteChallenge(string id);
    Stats GetStats(DateOnly? today = null);
    IReadOnlyList<ToolEntry> GetTools(string? search = null);
    ToolEntry SaveTool(ToolEntry tool);
    void DeleteTool(string id);
    IReadOnlyList<ToolUse> GetToolUses(string? toolId = null);
    ToolUse SaveToolUse(ToolUse use);
    void DeleteToolUse(string id);
    void ExportToolsCsv(string path);
    void ExportCsv(string path, ChallengeFilter? filter = null);
    void ExportJson(string path);
    BackupData ReadBackup(string path);
    string RestoreBackup(BackupData backup);
}
