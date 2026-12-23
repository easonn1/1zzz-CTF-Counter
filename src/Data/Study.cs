using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;

namespace OneZzz;

public sealed partial class SqliteStore
{
    public IReadOnlyList<Course> GetCourses(string? search = null)
    {
        using var command = Command("SELECT id,name,subject,chapter,notes FROM courses ORDER BY subject,name,id");
        using var reader = command.ExecuteReader();
        var courses = new List<Course>();
        while (reader.Read()) courses.Add(new Course { Id = reader.GetString(0), Name = reader.GetString(1),
            Subject = reader.GetString(2), Chapter = reader.GetString(3), Notes = reader.GetString(4) });
        return courses.Where(c => string.IsNullOrWhiteSpace(search)
            || $"{c.Name} {c.Subject} {c.Chapter} {c.Notes}".Contains(search.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(c => c.Subject).ThenBy(c => c.Name).ToList();
    }

    private static Course ValidateCourse(Course course)
    {
        ArgumentNullException.ThrowIfNull(course);
        if (string.IsNullOrWhiteSpace(course.Id) || string.IsNullOrWhiteSpace(course.Name)) throw new ArgumentException("请输入课程名称。");
        return course with { Name = course.Name.Trim(), Subject = string.IsNullOrWhiteSpace(course.Subject) ? "计算机" : course.Subject.Trim(),
            Chapter = course.Chapter?.Trim() ?? "", Notes = course.Notes?.Trim() ?? "" };
    }

    public Course SaveCourse(Course course)
    {
        var item = ValidateCourse(course);
        if (GetCourses().Any(c => c.Id != item.Id && string.Equals(c.Subject, item.Subject, StringComparison.OrdinalIgnoreCase)
            && string.Equals(c.Name, item.Name, StringComparison.OrdinalIgnoreCase))) throw new ArgumentException("该分类下已有同名课程。");
        Change("保存课程", transaction => { WriteCourse(item, transaction); return 0; });
        return item;
    }

    private void WriteCourse(Course course, SqliteTransaction? transaction = null) => Execute("""
        INSERT INTO courses(id,name,subject,chapter,notes) VALUES(@p0,@p1,@p2,@p3,@p4)
        ON CONFLICT(id) DO UPDATE SET name=excluded.name,subject=excluded.subject,chapter=excluded.chapter,notes=excluded.notes
        """, transaction, course.Id, course.Name, course.Subject, course.Chapter, course.Notes);

    public void DeleteCourse(string id, bool deleteRecords = false)
    {
        Change("删除课程", transaction =>
        {
            using var command = Command("SELECT COUNT(*) FROM study_records WHERE course_id=@p0", transaction, id);
            if (!deleteRecords && Convert.ToInt64(command.ExecuteScalar()) > 0) throw new InvalidOperationException("请先删除这门课程的学习记录。");
            Execute("DELETE FROM courses WHERE id=@p0", transaction, id);
            return 0;
        });
    }

    public IReadOnlyList<StudyRecord> GetStudyRecords(StudyFilter? filter = null)
    {
        var f = filter ?? new();
        if (f.From > f.To) throw new ArgumentException("开始日期不能晚于结束日期。");
        using var command = Command("""
            SELECT id,course_id,study_date,seconds,chapter,notes,method FROM study_records
            WHERE (@p0 IS NULL OR course_id=@p0) AND (@p1 IS NULL OR study_date>=@p1) AND (@p2 IS NULL OR study_date<=@p2)
            ORDER BY study_date DESC,id DESC
            """, null, f.CourseId, f.From?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), f.To?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        using var reader = command.ExecuteReader();
        var records = new List<StudyRecord>();
        while (reader.Read()) records.Add(new StudyRecord { Id = reader.GetString(0), CourseId = reader.GetString(1),
            Date = DateOnly.ParseExact(reader.GetString(2), "yyyy-MM-dd", CultureInfo.InvariantCulture), Seconds = reader.GetInt64(3),
            Chapter = reader.GetString(4), Notes = reader.GetString(5), Method = (StudyMethod)reader.GetInt32(6) });
        return records;
    }

    private static StudyRecord ValidateStudyRecord(StudyRecord record, IReadOnlySet<string> courseIds)
    {
        if (record is null || string.IsNullOrWhiteSpace(record.Id)) throw new ArgumentException("学习记录编号不能为空。");
        if (record.CourseId is null || !courseIds.Contains(record.CourseId)) throw new ArgumentException("请选择已有课程。");
        if (record.Date == default || record.Seconds is < 1 or > 86400 || !Enum.IsDefined(record.Method))
            throw new ArgumentException("学习日期、时长或记录方式无效；每段时长需为 1 秒至 24 小时。");
        return record with { Chapter = record.Chapter?.Trim() ?? "", Notes = record.Notes?.Trim() ?? "" };
    }

    public IReadOnlyList<StudyRecord> SaveStudyRecords(IReadOnlyList<StudyRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        if (records.Count == 0) throw new ArgumentException("请至少录入一段学习时间。");
        var courseIds = GetCourses().Select(c => c.Id).ToHashSet();
        var saved = records.Select(r => ValidateStudyRecord(r, courseIds)).ToList();
        if (saved.Select(r => r.Id).Distinct().Count() != saved.Count) throw new ArgumentException("学习记录编号不能重复。");
        return Change($"保存 {saved.Count} 段学习记录", transaction =>
        {
            foreach (var record in saved) WriteStudyRecord(record, transaction);
            return (IReadOnlyList<StudyRecord>)saved;
        });
    }

    private void WriteStudyRecord(StudyRecord record, SqliteTransaction? transaction = null) => Execute("""
        INSERT INTO study_records(id,course_id,study_date,seconds,chapter,notes,method) VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6)
        ON CONFLICT(id) DO UPDATE SET course_id=excluded.course_id,study_date=excluded.study_date,seconds=excluded.seconds,
            chapter=excluded.chapter,notes=excluded.notes,method=excluded.method
        """, transaction, record.Id, record.CourseId, record.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        record.Seconds, record.Chapter, record.Notes, (int)record.Method);

    public void DeleteStudyRecord(string id) => Change("删除学习记录", transaction => { Execute("DELETE FROM study_records WHERE id=@p0", transaction, id); return 0; });

    public StudyStats GetStudyStats(DateOnly? today = null)
    {
        var day = today ?? DateOnly.FromDateTime(DateTime.Today);
        var monday = day.AddDays(-((int)day.DayOfWeek + 6) % 7);
        var month = new DateOnly(day.Year, day.Month, 1);
        var records = GetStudyRecords();
        var totals = records.GroupBy(r => r.CourseId).ToDictionary(g => g.Key, g => g.Sum(r => r.Seconds));
        return new(records.Sum(r => r.Seconds), records.Where(r => r.Date == day).Sum(r => r.Seconds),
            records.Where(r => r.Date >= monday && r.Date <= day).Sum(r => r.Seconds),
            records.Where(r => r.Date >= month && r.Date <= day).Sum(r => r.Seconds),
            GetCourses().ToDictionary(c => c.Id, c => totals.GetValueOrDefault(c.Id)));
    }

    public void ExportStudyCsv(string path, StudyFilter? filter = null)
    {
        var courses = GetCourses().ToDictionary(c => c.Id);
        using var writer = OpenCsv(path);
        writer.WriteLine("记录ID,课程ID,课程,分类,学习日期,秒数,记录方式,章节,备注");
        foreach (var record in GetStudyRecords(filter))
        {
            var course = courses[record.CourseId];
            writer.WriteLine(string.Join(",", new[] { record.Id, course.Id, course.Name, course.Subject,
                record.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), record.Seconds.ToString(CultureInfo.InvariantCulture),
                record.Method == StudyMethod.Timer ? "计时" : "手工", record.Chapter, record.Notes }.Select(CsvCell)));
        }
    }
}
