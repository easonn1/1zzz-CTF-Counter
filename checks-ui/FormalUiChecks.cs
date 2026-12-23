using OneZzz;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

static partial class Program
{
    static void StudyPersistence()
    {
        string folder = Path.Combine(output, "formal-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
        string database = Path.Combine(folder, "ctf.db"), recovery = Path.Combine(folder, "study-timer.json");
        using var data = new SqliteStore(database);
        var main = new MainWindow(data, new UiPreferences(Path.Combine(folder, "interface.json")), data, recovery)
            { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000 };
        main.Show(); main.UpdateLayout(); var page = main.Study!;
        Check(page.IsVisible && ((FrameworkElement)main.FindName("ModeSwitch")).IsVisible, "正式版默认课程页且可切换刷题");
        Check(!main.Title.Contains("原型") && ((TextBlock)page.FindName("DataNotice")).Text.Contains("关闭后保留"), "正式页面明确持久保存，不显示原型清空提示");
        void Form(string opener, Action<Window> action)
        {
            Exception? failure = null;
            main.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
            {
                var dialog = main.OwnedWindows.Cast<Window>().Single();
                try { dialog.UpdateLayout(); action(dialog); } catch (Exception ex) { failure = ex; dialog.Close(); }
            }));
            Id<Button>(main, opener).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); if (failure is not null) throw failure;
        }
        Form("study-add-course", dialog => { Id<TextBox>(dialog, "course-name").Text = "正式课程保存回归"; Id<Button>(dialog, "course-save").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); });
        var course = data.GetCourses().Single(); Check(course.Name == "正式课程保存回归", "正式课程通过界面录入SQLite");
        Form("study-add-duration", dialog => { Id<TextBox>(dialog, "study-hours").Text = "0"; Id<TextBox>(dialog, "study-minutes").Text = "15"; Id<Button>(dialog, "study-record-save").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); });
        Check(data.GetStudyStats().TotalSeconds == 900, "正式录入时长直接更新数据库及统计");
        page.Timer.Start(course.Id); Pump(1150); page.Timer.Pause();
        long elapsed = page.Timer.ElapsedSeconds; string savedPoint = File.ReadAllText(recovery);
        Check(elapsed >= 1 && !page.Timer.IsRunning, "暂停计时已写恢复点");
        page.Dispose(); main.Hide();
        using var reopened = new SqliteStore(database);
        var restored = new MainWindow(reopened, new UiPreferences(Path.Combine(folder, "interface.json")), reopened, recovery)
            { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000 };
        restored.Show(); restored.UpdateLayout(); var resumed = restored.Study!;
        Check(reopened.GetCourses().Single().Id == course.Id && reopened.GetStudyStats().TotalSeconds == 900, "重开SQLite后课程和已完成时长保留");
        Check(resumed.Timer.HasSession && !resumed.Timer.IsRunning && resumed.Timer.ElapsedSeconds == elapsed, "重开恢复暂停计时，关闭时段不计入");
        resumed.EndStudyTimer();
        Check(reopened.GetStudyStats().TotalSeconds == 900 + elapsed && reopened.GetStudyRecords().Count == 2 && !File.Exists(recovery), "结束恢复计时保存记录并清除恢复点");
        File.WriteAllText(recovery, savedPoint);
        using (var retry = new StudyPage(reopened, recovery)) { retry.EndStudyTimer(); }
        Check(reopened.GetStudyRecords().Count == 2 && reopened.GetStudyStats().TotalSeconds == 900 + elapsed, "模拟写库后崩溃再恢复不会重复累计");
        Save(restored, "study-formal.png"); resumed.Dispose(); restored.Hide();
        const string broken = "{broken recovery"; File.WriteAllText(recovery, broken);
        using (var invalid = new StudyPage(reopened, recovery)) { Check(!invalid.Timer.HasSession, "损坏恢复点不会自动开始计时"); }
        Check(File.ReadAllText(recovery) == broken, "损坏恢复点关闭后保留原文件");
    }
}
