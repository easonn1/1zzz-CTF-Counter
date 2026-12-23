using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using System.Text.Json;

namespace OneZzz;

public partial class StudyPage : UserControl, IDisposable
{
    readonly IStudyStore store;
    readonly DispatcherTimer refreshClock = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly StudyTimer timer = new();
    readonly string? recoveryPath;
    readonly DispatcherTimer checkpointClock = new() { Interval = TimeSpan.FromSeconds(30) };
    string? filteredCourse, selectedCourse;
    string activeName = "";
    int wheel;
    bool refreshing, recordsView, preserveRecovery;
    public StudyTimer Timer => timer;
    public string? HistoryUndoBlockReason => timer.HasSession ? "请先结束当前学习，再撤销操作；暂停中的计时也需要先结束。"
        : preserveRecovery || recoveryPath is not null && File.Exists(recoveryPath) ? "计时恢复点尚未处理，请先恢复并结束学习，再撤销操作。" : null;
    public bool IsClockRefreshing => refreshClock.IsEnabled;
    public event Action? TimerStateChanged;
    public event Action? EditMottoRequested;
    public event Action? ExportRequested;
    public string Motto { get => StudyMotto.Text; set => StudyMotto.Text = value; }
    public OrbActivity Activity => new(activeName, timer.ElapsedSeconds, timer.IsRunning, timer.HasSession);

    public StudyPage(IStudyStore store, string? recoveryPath = null, UiPreferences? preferences = null)
    {
        this.store = store; this.recoveryPath = recoveryPath; this.preferences = preferences ?? new UiPreferences(); ModeColors.Apply(this, true); InitializeComponent();
        hold.Tick += CourseHoldTick;
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && draggingCourse) { CancelCourseDrag(); e.Handled = true; } };
        Unloaded += (_, _) => CancelCourseDrag();
        timer.StateChanged += TimerChanged;
        checkpointClock.Tick += (_, _) => SaveRecovery();
        refreshClock.Tick += (_, _) => Clock.Text = ClockText(timer.ElapsedSeconds);
        IsVisibleChanged += (_, _) => { if (!IsVisible) CancelCourseDrag(); UpdateTimer(); };
        SystemEvents.SessionSwitch += SessionChanged; SystemEvents.PowerModeChanged += PowerChanged;
        Refresh();
        DataNotice.Text = store is StudyDemoStore ? "原型体验 · 本页数据关闭后清空" : "本地自动保存 · 关闭后保留";
        if (recoveryPath is not null && File.Exists(recoveryPath))
        {
            try
            {
                var state = JsonSerializer.Deserialize<StudyTimerState>(File.ReadAllText(recoveryPath)) ?? throw new ArgumentException("计时恢复点为空。");
                if (!store.GetCourses().Any(c => c.Id == state.CourseId)) throw new ArgumentException("上次计时对应的课程不存在，恢复点已保留。");
                timer.Restore(state); Feedback.Text = "已恢复上次学习，当前暂停；点继续或结束记下，关机时间不计入。";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { preserveRecovery = true; Feedback.Text = ex.Message; }
        }
    }
    public static string Duration(long seconds) => seconds < 60 ? $"{seconds}秒" : seconds < 3600 ? $"{seconds / 60}分" : seconds % 3600 < 60 ? $"{seconds / 3600}小时" : $"{seconds / 3600}小时{seconds % 3600 / 60:00}分";
    static string ClockText(long seconds) => $"{seconds / 3600:00}:{seconds % 3600 / 60:00}:{seconds % 60:00}";
    void TimerChanged() { UpdateTimer(); SaveRecovery(); TimerStateChanged?.Invoke(); }
    void SaveRecovery()
    {
        if (recoveryPath is null) return;
        try
        {
            var state = timer.Capture();
            if (state is null) { if (!preserveRecovery) File.Delete(recoveryPath); checkpointClock.Stop(); return; }
            var staging = Path.Combine(Path.GetDirectoryName(recoveryPath)!, "tmp", "study-timer.json");
            Directory.CreateDirectory(Path.GetDirectoryName(staging)!);
            if (preserveRecovery && File.Exists(recoveryPath)) { File.Copy(recoveryPath, Path.Combine(Path.GetDirectoryName(staging)!, $"unreadable-timer-{Guid.NewGuid():N}.json")); preserveRecovery = false; }
            File.WriteAllText(staging, JsonSerializer.Serialize(state)); File.Move(staging, recoveryPath, true);
            if (timer.IsRunning) checkpointClock.Start(); else checkpointClock.Stop();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Feedback.Text = "计时恢复点未保存：" + ex.Message; }
    }
    void SessionChanged(object sender, SessionSwitchEventArgs e) { if (e.Reason == SessionSwitchReason.SessionLock) Dispatcher.BeginInvoke(AutoPause); }
    void PowerChanged(object sender, PowerModeChangedEventArgs e) { if (e.Mode == PowerModes.Suspend) Dispatcher.Invoke(AutoPause); }
    void AutoPause() { if (timer.IsRunning) { timer.Pause(); Feedback.Text = "已自动暂停，回来后点继续即可。"; } }
    public void Refresh()
    {
        CancelCourseDrag();
        refreshing = true;
        try
        {
            var stats = store.GetStudyStats(); var courses = OrderedCourses(); var records = store.GetStudyRecords();
            var today = DateOnly.FromDateTime(DateTime.Today); var monday = WeekActivity.Start(today);
            var week = records.Where(r => r.Date >= monday && r.Date <= today).ToList();
            Weekly.Update(today, week.GroupBy(r => r.Date).ToDictionary(g => g.Key, g => $"学习 {Duration(g.Sum(r => r.Seconds))} · {g.Select(r => r.CourseId).Distinct().Count()} 门课程"),
                $"{Duration(stats.WeekSeconds)} · {week.Select(r => r.CourseId).Distinct().Count()} 门课");
            TotalTime.Text = Duration(stats.TotalSeconds); TodayTime.Text = Duration(stats.TodaySeconds);
            MonthTime.Text = Duration(stats.MonthSeconds);
            GoalTime.Text = $"{stats.TodaySeconds / 60} / 60 分钟"; DayProgress.Value = Math.Min(3600, stats.TodaySeconds);
            long target = NextMilestone(stats.TotalSeconds);
            Milestone.Text = $"✦ 下一站 · {target / 3600}小时"; MilestoneHint.Text = $"再积累 {Duration(target - stats.TotalSeconds)}"; HourProgress.Maximum = target; HourProgress.Value = stats.TotalSeconds;
            CourseNavigation.Children.Clear();
            if (filteredCourse is not null && !courses.Any(c => c.Id == filteredCourse)) filteredCourse = null;
            void CourseChoice(Course? course)
            {
                string? value = course?.Id;
                long seconds = value is null ? stats.TotalSeconds : stats.Courses.GetValueOrDefault(value);
                var panel = new DockPanel(); var number = new TextBlock { Text = Duration(seconds), FontSize = 10, Margin = new(5, 0, 0, 0) }; DockPanel.SetDock(number, Dock.Right); panel.Children.Add(number);
                number.SetResourceReference(TextBlock.ForegroundProperty, "ModeAccent");
                panel.Children.Add(new TextBlock { Text = course?.Name ?? "全部课程", FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis });
                var b = new Button { Content = panel, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new(9), Height = 43, Margin = new(0, 0, 0, 6) };
                b.SetResourceReference(Control.BackgroundProperty, value == filteredCourse ? "ModeSelected" : "ModeSurface"); b.SetResourceReference(Control.BorderBrushProperty, value == filteredCourse ? "ModeSelectedLine" : "ModeLine");
                b.ToolTip = course?.Name ?? "全部课程";
                if (course is not null) { b.Tag = course.Id; b.ToolTip += " · 长按拖动排序"; EnableReorder(b); }
                System.Windows.Automation.AutomationProperties.SetAutomationId(b, "study-course-" + (value ?? "all"));
                b.Click += (_, _) => { filteredCourse = value; Refresh(); }; CourseNavigation.Children.Add(b);
            }
            CourseChoice(null); foreach (var course in courses) CourseChoice(course);
            var rows = OrderedCourses(store.GetCourses(Search.Text)).Where(c => filteredCourse is null || c.Id == filteredCourse).Select(c => new CourseRow(c, stats.Courses.GetValueOrDefault(c.Id), records.Where(r => r.CourseId == c.Id).Select(r => (DateOnly?)r.Date).Max())).ToList();
            Courses.ItemsSource = rows; Courses.SelectedItem = rows.FirstOrDefault(c => c.Model.Id == selectedCourse) ?? rows.FirstOrDefault();
            selectedCourse = (Courses.SelectedItem as CourseRow)?.Model.Id;
            var names = courses.ToDictionary(c => c.Id, c => c.Name);
            Records.ItemsSource = records.Where(r => names.ContainsKey(r.CourseId) && rows.Any(c => c.Model.Id == r.CourseId)).Select(r => new RecordRow(r, names[r.CourseId])).ToList();
            SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Empty.Visibility = (recordsView ? Records.Items.Count : rows.Count) == 0 ? Visibility.Visible : Visibility.Collapsed;
            CourseTab.SetResourceReference(Control.BorderBrushProperty, recordsView ? "ModeLine" : "ModeSelectedLine"); RecordTab.SetResourceReference(Control.BorderBrushProperty, recordsView ? "ModeSelectedLine" : "ModeLine");
            UpdateTimer();
        }
        finally { refreshing = false; }
        TimerStateChanged?.Invoke();
    }
    void UpdateTimer()
    {
        if (!IsInitialized) return;
        var active = store.GetCourses().FirstOrDefault(c => c.Id == (timer.CourseId ?? selectedCourse));
        activeName = active?.Name ?? "";
        TimerCourse.Text = active?.Name ?? "先添加或选择一门课程";
        TimerCaption.Text = timer.IsRunning ? "● 正在学习" : timer.HasSession ? "Ⅱ 已暂停" : "准备学习";
        TimerHint.Text = timer.HasSession ? "切换页面或收起后保留计时；结束时计入统计。" : "选好课程点开始，或直接录入时长。";
        Clock.Text = ClockText(timer.ElapsedSeconds);
        StartPause.Content = timer.IsRunning ? "暂停" : timer.HasSession ? "继续学习" : "开始学习";
        StartPause.IsEnabled = active is not null; Finish.IsEnabled = timer.HasSession;
        if (timer.IsRunning && IsVisible) refreshClock.Start(); else refreshClock.Stop();
    }
    void ToggleTimer(object sender, RoutedEventArgs e)
    {
        try { if (timer.IsRunning) timer.Pause(); else timer.Start(timer.CourseId ?? selectedCourse ?? throw new ArgumentException("先选择一门课程。")); }
        catch (ArgumentException ex) { Feedback.Text = ex.Message; }
    }
    public void ToggleStudyTimer() => ToggleTimer(this, new());
    public void EndStudyTimer() => FinishTimer(this, new());
    void FinishTimer(object sender, RoutedEventArgs e)
    {
        try
        {
            string chapter = store.GetCourses().First(c => c.Id == timer.CourseId).Chapter;
            long before = store.GetStudyStats().TotalSeconds;
            timer.Finish(store, chapter); Refresh(); Celebrate(before);
        }
        catch (ArgumentException ex) { Feedback.Text = ex.Message; }
    }
    void SelectCourse(object sender, SelectionChangedEventArgs e) { if (!refreshing) { selectedCourse = (Courses.SelectedItem as CourseRow)?.Model.Id; UpdateTimer(); } }
    void SearchChanged(object sender, TextChangedEventArgs e) { if (IsInitialized && !refreshing) Refresh(); }
    void CourseWheel(object sender, MouseWheelEventArgs e)
    {
        wheel += e.Delta; int steps = wheel / 120; wheel %= 120;
        if (draggingCourse) { e.Handled = true; return; }
        var list = new string?[] { null }.Concat(OrderedCourses().Select(c => c.Id)).ToList();
        int at = list.IndexOf(filteredCourse); int next = Math.Clamp(at - steps, 0, list.Count - 1);
        if (steps != 0 && at != next) { filteredCourse = list[next]; Refresh(); } e.Handled = true;
    }
    void AddCourse(object sender, RoutedEventArgs e) => OpenCourse(new());
    void Export(object sender, RoutedEventArgs e) => ExportRequested?.Invoke();
    void EditMotto(object sender, RoutedEventArgs e) => EditMottoRequested?.Invoke();
    void EditCourseTitle(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: CourseRow row }) { selectedCourse = row.Model.Id; OpenCourse(row.Model); }
    }
    void EditActiveCourse(object sender, MouseButtonEventArgs e)
    {
        var course = store.GetCourses().FirstOrDefault(c => c.Id == (timer.CourseId ?? selectedCourse));
        if (course is not null) OpenCourse(course);
    }
    void DeleteCourse(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: CourseRow row }) return;
        if (timer.HasSession && timer.CourseId == row.Model.Id) { Feedback.Text = "请先结束本次学习，再删除这门课程。"; return; }
        var records = store.GetStudyRecords(new(row.Model.Id));
        var dialog = new CourseDeleteDialog(row.Model.Name, records.Count, records.Sum(r => r.Seconds)) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() != true) return;
        store.DeleteCourse(row.Model.Id, true); Refresh(); Feedback.Text = "课程已删除。";
    }
    void OpenCourse(Course course)
    {
        var d = new CourseDialog(store, course) { Owner = Window.GetWindow(this) };
        if (d.ShowDialog() == true) { selectedCourse = d.SavedId; if (filteredCourse is not null) filteredCourse = d.SavedId; Refresh(); Feedback.Show("课程已准备好，开始下一次积累。"); }
    }
    void AddDuration(object sender, RoutedEventArgs e)
    {
        if (store.GetCourses().Count == 0) { OpenCourse(new()); if (store.GetCourses().Count == 0) return; }
        OpenRecord(new() { CourseId = selectedCourse ?? store.GetCourses()[0].Id, Method = StudyMethod.Manual });
    }
    void EditRecordTitle(object sender, RoutedEventArgs e) { if (sender is Button { DataContext: RecordRow row }) OpenRecord(row.Model); }
    void OpenRecord(StudyRecord record)
    {
        bool editing = store.GetStudyRecords().Any(r => r.Id == record.Id);
        long before = store.GetStudyStats().TotalSeconds;
        var d = new StudyRecordDialog(store, record) { Owner = Window.GetWindow(this) };
        if (d.ShowDialog() == true) { Refresh(); if (editing) Feedback.Text = "学习记录已更新。"; else Celebrate(before); }
    }
    static long NextMilestone(long seconds) => seconds < 360000 ? new long[] { 3600, 18000, 36000, 90000, 180000, 360000 }.First(n => n > seconds) : (seconds / 360000 + 1) * 360000;
    void Celebrate(long before)
    {
        long total = store.GetStudyStats().TotalSeconds;
        if (total <= before) { Feedback.Text = "学习记录已保存。"; return; }
        bool reached = total >= NextMilestone(before);
        Feedback.Show(reached ? $"✦ 累计 {Duration(total)} · 新里程碑" : $"＋{Duration(total - before)} · 这段投入已记下", reached);
        AchievementFlash.Pulse(TotalTime, HourProgress, before);
    }
    void ShowCourses(object sender, RoutedEventArgs e) { recordsView = false; Courses.Visibility = Visibility.Visible; Records.Visibility = Visibility.Collapsed; Refresh(); }
    void ShowRecords(object sender, RoutedEventArgs e) { recordsView = true; Courses.Visibility = Visibility.Collapsed; Records.Visibility = Visibility.Visible; Refresh(); }
    public void Dispose() { CancelCourseDrag(); if (recoveryPath is not null) { timer.Pause(); SaveRecovery(); } refreshClock.Stop(); checkpointClock.Stop(); timer.StateChanged -= TimerChanged; SystemEvents.SessionSwitch -= SessionChanged; SystemEvents.PowerModeChanged -= PowerChanged; }
    public sealed record CourseRow(Course Model, long Seconds, DateOnly? Recent)
    {
        public string Name => Model.Name;
        public string Chapter => Model.Chapter.Length == 0 ? "点击课程名补充进度" : Model.Chapter;
        public string Duration => StudyPage.Duration(Seconds);
        public string Last => Recent?.ToString("yyyy-MM-dd") ?? "待开始";
    }
    public sealed record RecordRow(StudyRecord Model, string Course)
    {
        public string Date => Model.Date.ToString("yyyy-MM-dd");
        public string Duration => StudyPage.Duration(Model.Seconds);
        public string Method => Model.Method == StudyMethod.Timer ? "计时" : "录入";
        public string Chapter => Model.Chapter;
    }
}
