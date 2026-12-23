using OneZzz;
using System.IO;
using System.Windows;
using System.Windows.Controls;

static partial class Program
{
    static void CourseOrderChecks()
    {
        using var courses = new StudyDemoStore(false); using var questions = new DemoStore();
        var a = courses.SaveCourse(new() { Id = "order-a", Name = "A课程" });
        var b = courses.SaveCourse(new() { Id = "order-b", Name = "B课程" });
        var c = courses.SaveCourse(new() { Id = "order-c", Name = "C课程" });
        courses.SaveStudyRecords([new() { CourseId = a.Id, Seconds = 3600 }, new() { CourseId = b.Id, Seconds = 7200 }]);
        var path = Path.Combine(output, "order-" + Guid.NewGuid().ToString("N"), "interface.json");
        var prefs = new UiPreferences(path);
        var main = new MainWindow(questions, prefs, courses) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000 };
        main.Show(); main.UpdateLayout(); var page = main.Study!;
        string[] Order(StudyPage p) => ((StackPanel)p.FindName("CourseNavigation")).Children.OfType<Button>().Select(x => x.Tag as string).OfType<string>().ToArray();
        Check(Order(page).SequenceEqual(new[] { a.Id, b.Id, c.Id }), "未排序时保留默认课程顺序");
        Id<Button>(main, "study-course-" + b.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Id<Button>(main, "study-start-pause").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var selected = page.Timer.CourseId;
        Check(page.MoveCourse(c.Id, a.Id, false) && Order(page).SequenceEqual(new[] { c.Id, a.Id, b.Id }), "课程可移到目标上方并立即更新左侧");
        Check(((StackPanel)page.FindName("CourseNavigation")).Children.OfType<Button>().First().Tag is null, "全部课程固定顶部，不参与拖动");
        Check(new UiPreferences(path).CourseOrder.SequenceEqual(new[] { c.Id, a.Id, b.Id }), "排序保存至独立设置，重读保持顺序");
        Check(page.Timer.IsRunning && page.Timer.CourseId == selected && Id<DataGrid>(main, "study-courses").Items.Count == 1 && ((StudyPage.CourseRow)Id<DataGrid>(main, "study-courses").Items[0]).Model.Id == b.Id, "排序不切换筛选或正在计时的课程");
        page.ToggleStudyTimer();
        Check(page.MoveCourse(c.Id, b.Id, true) && Order(page).SequenceEqual(new[] { a.Id, b.Id, c.Id }), "课程可移至目标下方");
        page.MoveCourse(c.Id, a.Id, false);
        var scroll = (ScrollViewer)page.FindName("CourseScroll");
        Id<Button>(main, "study-course-all").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Wheel(scroll, -120);
        Check(((StudyPage.CourseRow)Id<DataGrid>(main, "study-courses").Items[0]).Model.Id == c.Id, "滚轮沿自定义顺序切换课程");
        Check(!page.MoveCourse(a.Id, a.Id, false) && !page.MoveCourse("all", c.Id, false), "同位置及无效来源不修改顺序");
        courses.SaveCourse(c with { Name = "Z改名后仍置顶" }); page.Refresh();
        Check(Order(page)[0] == c.Id, "按稳定ID排序，改名保持位置");
        var d = courses.SaveCourse(new() { Id = "order-d", Name = "0新课程" }); page.Refresh();
        Check(Order(page).SequenceEqual(new[] { c.Id, a.Id, b.Id, d.Id }), "新增课程追加到已排序课程之后");
        Id<Button>(main, "study-course-all").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); main.UpdateLayout();
        Check(Id<DataGrid>(main, "study-courses").Items.Cast<StudyPage.CourseRow>().Select(r => r.Model.Id).SequenceEqual(Order(page)), "右侧课程与左侧保持相同顺序");
        main.Width = 940; main.Height = 680; main.UpdateLayout(); Save(main, "course-order.png");
        page.Dispose(); main.Hide();
        var reopened = new StudyPage(courses, preferences: new UiPreferences(path));
        Check(Order(reopened).SequenceEqual(new[] { c.Id, a.Id, b.Id, d.Id }), "重开页面保留用户顺序与新增课程"); reopened.Dispose();
        courses.DeleteCourse(c.Id, true);
        var pruned = new StudyPage(courses, preferences: new UiPreferences(path));
        Check(Order(pruned).SequenceEqual(new[] { a.Id, b.Id, d.Id }), "已删除课程的旧排序ID不影响余下课程"); pruned.Dispose();
        Check(courses.GetStudyStats().TotalSeconds == 10800 && questions.GetStats().Total == 12, "排序不改变学习统计或题目数量");
    }
}
