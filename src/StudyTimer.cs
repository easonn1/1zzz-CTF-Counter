using System.Diagnostics;

namespace OneZzz;

// 显示刷新不参与计时；每段使用单调时钟，暂停时按本地自然日拆分。
public sealed class StudyTimer
{
    readonly Stopwatch watch = new();
    readonly Dictionary<DateOnly, TimeSpan> days = [];
    readonly Dictionary<DateOnly, string> recordIds = [];
    DateTime started;
    public string? CourseId { get; private set; }
    public bool IsRunning => watch.IsRunning;
    public bool HasSession => CourseId is not null;
    public long ElapsedSeconds => (long)Snapshot().Values.Sum(d => d.TotalSeconds);
    public event Action? StateChanged;

    public void Start(string courseId)
    {
        if (HasSession && CourseId != courseId) throw new ArgumentException("请先结束当前课程，再开始另一门课程。");
        if (IsRunning) return;
        CourseId = courseId; started = DateTime.Now; watch.Restart(); StateChanged?.Invoke();
    }
    public void Pause()
    {
        if (!IsRunning) return;
        watch.Stop(); AddSegment(days, started, watch.Elapsed); watch.Reset(); StateChanged?.Invoke();
    }
    Dictionary<DateOnly, TimeSpan> Snapshot()
    {
        var result = new Dictionary<DateOnly, TimeSpan>(days);
        if (IsRunning) AddSegment(result, started, watch.Elapsed);
        return result;
    }
    internal StudyTimerState? Capture()
    {
        if (CourseId is null) return null;
        var snapshot = Snapshot();
        foreach (var day in snapshot.Keys) if (!recordIds.ContainsKey(day)) recordIds[day] = Guid.NewGuid().ToString("N");
        return new(CourseId, snapshot.ToDictionary(d => d.Key, d => d.Value.Ticks), new(recordIds));
    }
    internal void Restore(StudyTimerState state)
    {
        if (string.IsNullOrWhiteSpace(state.CourseId) || state.Days is null || state.RecordIds is null || state.Days.Any(d => d.Key == default || d.Value < 0 || d.Value > TimeSpan.TicksPerDay || !state.RecordIds.TryGetValue(d.Key, out var id) || string.IsNullOrWhiteSpace(id)) || state.RecordIds.Values.Distinct().Count() != state.RecordIds.Count)
            throw new ArgumentException("上次计时恢复点无效，已保留原文件。");
        watch.Reset(); days.Clear(); recordIds.Clear();
        foreach (var day in state.Days) days[day.Key] = TimeSpan.FromTicks(day.Value);
        foreach (var id in state.RecordIds) recordIds[id.Key] = id.Value;
        CourseId = state.CourseId; StateChanged?.Invoke();
    }
    internal static void AddSegment(Dictionary<DateOnly, TimeSpan> target, DateTime start, TimeSpan elapsed)
    {
        while (elapsed > TimeSpan.Zero)
        {
            var slice = elapsed < start.Date.AddDays(1) - start ? elapsed : start.Date.AddDays(1) - start;
            var day = DateOnly.FromDateTime(start); target[day] = target.GetValueOrDefault(day) + slice;
            start += slice; elapsed -= slice;
        }
    }
    public IReadOnlyList<StudyRecord> Finish(IStudyStore store, string chapter = "")
    {
        if (!HasSession) throw new ArgumentException("请先开始学习。");
        Pause();
        var records = new List<StudyRecord>(); double carry = 0;
        foreach (var (date, span) in days.OrderBy(d => d.Key))
        {
            double seconds = span.TotalSeconds + carry; long whole = (long)seconds; carry = seconds - whole;
            if (!recordIds.ContainsKey(date)) recordIds[date] = Guid.NewGuid().ToString("N");
            if (whole > 0) records.Add(new() { Id = recordIds[date], CourseId = CourseId!, Date = date, Seconds = whole, Chapter = chapter.Trim(), Method = StudyMethod.Timer });
        }
        if (records.Count == 0) throw new ArgumentException("计时不足1秒，稍等一下再结束即可。");
        var saved = store.SaveStudyRecords(records);
        days.Clear(); recordIds.Clear(); CourseId = null; StateChanged?.Invoke(); return saved;
    }
}

internal sealed record StudyTimerState(string CourseId, Dictionary<DateOnly, long> Days, Dictionary<DateOnly, string> RecordIds);
