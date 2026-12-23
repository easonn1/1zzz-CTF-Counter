namespace OneZzz;

public sealed record Course
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Name { get; init; } = "";
    public string Subject { get; init; } = "计算机";
    public string Chapter { get; init; } = "";
    public string Notes { get; init; } = "";
}

public enum StudyMethod { Timer, Manual }

// 每条记录属于一个本地自然日，计时跨日由计时器拆段；暂停时间不计入。
public sealed record StudyRecord
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string CourseId { get; init; } = "";
    public DateOnly Date { get; init; } = DateOnly.FromDateTime(DateTime.Today);
    public long Seconds { get; init; }
    public string Chapter { get; init; } = "";
    public string Notes { get; init; } = "";
    public StudyMethod Method { get; init; }
}

public sealed record StudyFilter(string? CourseId = null, DateOnly? From = null, DateOnly? To = null);
public sealed record StudyStats(long TotalSeconds, long TodaySeconds, long WeekSeconds, long MonthSeconds,
    IReadOnlyDictionary<string, long> Courses);

public interface IStudyStore : IDisposable
{
    IReadOnlyList<Course> GetCourses(string? search = null);
    Course SaveCourse(Course course);
    void DeleteCourse(string id, bool deleteRecords = false);
    IReadOnlyList<StudyRecord> GetStudyRecords(StudyFilter? filter = null);
    IReadOnlyList<StudyRecord> SaveStudyRecords(IReadOnlyList<StudyRecord> records);
    void DeleteStudyRecord(string id);
    StudyStats GetStudyStats(DateOnly? today = null);
}
