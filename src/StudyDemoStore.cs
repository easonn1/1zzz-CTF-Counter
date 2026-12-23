namespace OneZzz;

// 课程原型仅在内存中保存，正式刷题数据库不受影响。
public sealed class StudyDemoStore : IStudyStore
{
    readonly List<Course> courses = [];
    readonly List<StudyRecord> records = [];

    public StudyDemoStore(bool seed = true)
    {
        if (!seed) return;
        (string name, string subject, string chapter)[] samples = [
            ("计算机系统基础", "计算机", "第 3 章 · 程序的机器级表示"),
            ("Python 自动化", "计算机", "文件处理与脚本实践"),
            ("高等数学", "数学", "第 2 章 · 导数与微分"),
            ("英语精读", "英语", "Unit 4 · 阅读与词汇"),
            ("数字取证入门", "计算机", "文件系统与证据分析")];
        for (int i = 0; i < samples.Length; i++)
        {
            var sample = samples[i];
            SaveCourse(new() { Id = $"study-demo-{i + 1}", Name = sample.name, Subject = sample.subject, Chapter = sample.chapter });
        }
        (int course, int daysAgo, int minutes)[] sessions = [
            (1, 0, 45), (1, 1, 90), (1, 3, 105),
            (2, 2, 120), (2, 5, 120), (2, 9, 90),
            (3, 1, 60), (3, 6, 120), (3, 12, 120),
            (4, 2, 75), (4, 8, 90), (4, 15, 75),
            (5, 4, 120), (5, 10, 90), (5, 22, 150)];
        var today = DateOnly.FromDateTime(DateTime.Today);
        SaveStudyRecords(sessions.Select((s, i) => new StudyRecord
        {
            Id = $"study-session-{i + 1}", CourseId = $"study-demo-{s.course}",
            Date = today.AddDays(-s.daysAgo), Seconds = s.minutes * 60L,
            Chapter = courses[s.course - 1].Chapter, Method = i % 3 == 0 ? StudyMethod.Timer : StudyMethod.Manual
        }).ToArray());
    }

    public IReadOnlyList<Course> GetCourses(string? search = null) => courses
        .Where(c => string.IsNullOrWhiteSpace(search) || $"{c.Name} {c.Subject} {c.Chapter} {c.Notes}".Contains(search.Trim(), StringComparison.OrdinalIgnoreCase))
        .OrderBy(c => c.Subject).ThenBy(c => c.Name).ToList();

    public Course SaveCourse(Course course)
    {
        ArgumentNullException.ThrowIfNull(course);
        if (string.IsNullOrWhiteSpace(course.Id) || string.IsNullOrWhiteSpace(course.Name)) throw new ArgumentException("请输入课程名称。");
        var saved = course with { Name = course.Name.Trim(), Subject = string.IsNullOrWhiteSpace(course.Subject) ? "计算机" : course.Subject.Trim(), Chapter = course.Chapter?.Trim() ?? "", Notes = course.Notes?.Trim() ?? "" };
        if (courses.Any(c => c.Id != saved.Id && c.Subject.Equals(saved.Subject, StringComparison.OrdinalIgnoreCase) && c.Name.Equals(saved.Name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("该分类下已有同名课程。");
        courses.RemoveAll(c => c.Id == saved.Id); courses.Add(saved);
        return saved;
    }

    public void DeleteCourse(string id, bool deleteRecords = false)
    {
        if (!deleteRecords && records.Any(r => r.CourseId == id)) throw new InvalidOperationException("请先删除这门课程的学习记录。");
        if (deleteRecords) records.RemoveAll(r => r.CourseId == id);
        courses.RemoveAll(c => c.Id == id);
    }

    public IReadOnlyList<StudyRecord> GetStudyRecords(StudyFilter? filter = null)
    {
        var f = filter ?? new();
        if (f.From > f.To) throw new ArgumentException("开始日期不能晚于结束日期。");
        return records.Where(r => (f.CourseId is null || r.CourseId == f.CourseId) && (f.From is null || r.Date >= f.From) && (f.To is null || r.Date <= f.To))
            .OrderByDescending(r => r.Date).ThenByDescending(r => r.Id).ToList();
    }

    public IReadOnlyList<StudyRecord> SaveStudyRecords(IReadOnlyList<StudyRecord> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count == 0) throw new ArgumentException("请至少录入一段学习时间。");
        var ids = new HashSet<string>();
        var saved = new List<StudyRecord>(items.Count);
        foreach (var item in items)
        {
            if (item is null || string.IsNullOrWhiteSpace(item.Id) || !ids.Add(item.Id)) throw new ArgumentException("学习记录编号为空或重复。");
            if (!courses.Any(c => c.Id == item.CourseId)) throw new ArgumentException("请选择已有课程。");
            if (item.Date == default || item.Seconds is < 1 or > 86400 || !Enum.IsDefined(item.Method)) throw new ArgumentException("学习日期、时长或记录方式无效；每段时长需为 1 秒至 24 小时。");
            saved.Add(item with { Chapter = item.Chapter?.Trim() ?? "", Notes = item.Notes?.Trim() ?? "" });
        }
        records.RemoveAll(r => ids.Contains(r.Id)); records.AddRange(saved);
        return saved;
    }

    public void DeleteStudyRecord(string id) => records.RemoveAll(r => r.Id == id);

    public StudyStats GetStudyStats(DateOnly? today = null)
    {
        var day = today ?? DateOnly.FromDateTime(DateTime.Today);
        var monday = day.AddDays(-((int)day.DayOfWeek + 6) % 7);
        var month = new DateOnly(day.Year, day.Month, 1);
        return new(records.Sum(r => r.Seconds), records.Where(r => r.Date == day).Sum(r => r.Seconds),
            records.Where(r => r.Date >= monday && r.Date <= day).Sum(r => r.Seconds),
            records.Where(r => r.Date >= month && r.Date <= day).Sum(r => r.Seconds),
            courses.ToDictionary(c => c.Id, c => records.Where(r => r.CourseId == c.Id).Sum(r => r.Seconds)));
    }

    public void Dispose() { }
}
