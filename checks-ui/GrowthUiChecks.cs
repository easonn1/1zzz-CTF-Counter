using OneZzz;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

static partial class Program
{
    static void GrowthFeedback()
    {
        var strip = new WeekActivity();
        var date = new DateOnly(2026, 11, 4); var monday = WeekActivity.Start(date);
        strip.Update(date, new Dictionary<DateOnly, string> { [monday] = "完成2题", [date] = "学习30分", [date.AddDays(1)] = "未来", [monday.AddDays(-1)] = "上周" }, "真实积累");
        Check(monday == new DateOnly(2026, 11, 2) && WeekActivity.Start(new(2026, 11, 1)) == new DateOnly(2026, 10, 26), "周一开周且跨月周日边界正确");
        Check(strip.ActiveDays == 2 && All<Border>(strip).Count() == 7, "七天格子只点亮本周已发生记录，排除未来与上周");
        Check(strip.Summary == "真实积累 · 2 天有收获" && All<Border>(strip).Any(b => b.ToolTip?.ToString()?.Contains("完成2题") == true), "成果摘要显示活跃天数，日期悬停可回看实际成果");
        strip.Update(date, new Dictionary<DateOnly, string>(), "0 题");
        Check(strip.ActiveDays == 0 && All<Border>(strip).Count() == 7 && strip.Summary.Contains("0 天"), "空周保留七天并清除旧成果");

        using var data = new DemoStore(); foreach (var c in data.GetChallenges()) data.DeleteChallenge(c.Id);
        var today = DateOnly.FromDateTime(DateTime.Today); var start = WeekActivity.Start(today);
        data.SaveChallenge(new() { Title = "成果A", Solved = true, CompletedOn = today });
        data.SaveChallenge(new() { Title = "成果B", Solved = true, CompletedOn = today });
        data.SaveChallenge(new() { Title = "上周题", Solved = true, CompletedOn = start.AddDays(-1) });
        data.SaveChallenge(new() { Title = "未来题", Solved = true, CompletedOn = today.AddDays(7) });
        data.SaveChallenge(new() { Title = "进行中" });
        var tool = data.SaveTool(new() { Name = "本周实践" });
        data.SaveToolUse(new() { ToolId = tool.Id, UsedOn = today }); data.SaveToolUse(new() { ToolId = tool.Id, UsedOn = today });
        using var study = new StudyDemoStore(false);
        var course = study.SaveCourse(new() { Name = "真实学习" }); var other = study.SaveCourse(new() { Name = "第二门课" });
        study.SaveStudyRecords([new() { CourseId = course.Id, Date = today, Seconds = 1800 }, new() { CourseId = other.Id, Date = today, Seconds = 900 }, new() { CourseId = course.Id, Date = start.AddDays(-1), Seconds = 600 }, new() { CourseId = course.Id, Date = today.AddDays(7), Seconds = 600 }]);
        var main = new MainWindow(data, new UiPreferences(Path.Combine(output, "growth-prefs.json")), study) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000 };
        main.Show(); main.UpdateLayout();
        var courseWeek = (WeekActivity)main.Study!.FindName("Weekly");
        Check(courseWeek.Summary == "45分 · 2 门课 · 1 天有收获", "课程周成果按日期汇总真实时长、不同课程及天数");
        Id<Button>(main, "study-course-" + course.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(courseWeek.Summary == "45分 · 2 门课 · 1 天有收获", "课程筛选不改变全局本周成果");
        main.SetStudyMode(false); main.UpdateLayout();
        var ctfWeek = (WeekActivity)main.FindName("Weekly");
        Check(ctfWeek.Summary == "2 题 · 1 种工具 · 1 天有收获", "刷题周成果排除未完成/跨周/未来，工具按种类去重");
        Id<Button>(main, "direction-Web").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(ctfWeek.Summary == "2 题 · 1 种工具 · 1 天有收获", "题目筛选不改变全局本周成果");
        Check(MainWindow.NextChallengeMilestone(19) == 20 && MainWindow.NextChallengeMilestone(20) == 30 && MainWindow.NextChallengeMilestone(500) == 1000, "临近目标与跨里程碑后下一目标正确");
        var number = (TextBlock)main.FindName("TotalCount"); var progress = (ProgressBar)main.FindName("MilestoneProgress");
        AchievementFlash.Pulse(number, progress, 0); AchievementFlash.Pulse(number, progress, 1); Pump(850);
        Check(progress.Value == data.GetStats().Total && !progress.HasAnimatedProperties && !number.RenderTransform.HasAnimatedProperties, "连续反馈结束释放数字与进度动画，保留真实最终进度");
        foreach (bool mode in new[] { false, true })
        {
            main.SetStudyMode(mode); main.Width = 940; main.Height = 680; main.UpdateLayout();
            var weekly = mode ? courseWeek : ctfWeek;
            var table = mode ? (DataGrid)main.Study.FindName("Courses") : (DataGrid)main.FindName("ChallengeTable");
            Check(table.ActualHeight >= 90 && weekly.ActualHeight <= 90 && weekly.TranslatePoint(new Point(weekly.ActualWidth, 0), main).X < main.ActualWidth, "最小窗口成果卡完整显示，列表保留阅读空间");
        }
        study.SaveStudyRecords([new() { CourseId = course.Id, Date = today, Seconds = 86400 }, new() { CourseId = other.Id, Date = today, Seconds = 86400 }]);
        main.Study.Refresh(); main.UpdateLayout();
        var todayNumber = (TextBlock)main.Study.FindName("TodayTime");
        var monthNumber = (TextBlock)main.Study.FindName("MonthTime");
        var right = todayNumber.TransformToAncestor(main).TransformBounds(new Rect(todayNumber.RenderSize)).Right;
        var left = monthNumber.TransformToAncestor(main).TransformBounds(new Rect(monthNumber.RenderSize)).Left;
        Check(right + 6 <= left + 0.01, "最小窗口长时长在今日和本月之间仍保留间距，本周合并进成果摘要");
        main.Study.Dispose(); main.Hide();
    }
}
