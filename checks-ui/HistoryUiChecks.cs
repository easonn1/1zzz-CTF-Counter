using OneZzz;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

static partial class Program
{
    static void HistoryUiChecks()
    {
        var folder = Path.Combine(output, "history-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
        using var data = new SqliteStore(Path.Combine(folder, "ctf.db"));
        Course course;
        using (data.SuspendHistory()) course = data.SaveCourse(new() { Name = "数字逻辑" });
        data.SaveChallenges([new() { Title = "美亚杯 · 第1题", Direction = "Misc", Solved = true }, new() { Title = "美亚杯 · 第2题", Direction = "Misc", Solved = true }]);
        var main = new MainWindow(data, new UiPreferences(Path.Combine(folder, "interface.json")), data)
            { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000, Width = 940 };
        main.Show(); main.UpdateLayout();
        Check(Id<Button>(main, "open-history").IsEnabled, "正式存储提供历史入口");
        var historyButton = Id<Button>(main, "open-history");
        var modes = (FrameworkElement)main.FindName("ModeSwitch");
        Check(modes.TranslatePoint(new(modes.ActualWidth, 0), main).X <= historyButton.TranslatePoint(new(), main).X, "最小宽度下历史入口与页面切换不重叠");
        Exception? failure = null;
        main.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            var dialog = Application.Current.Windows.OfType<HistoryWindow>().Single();
            try
            {
                var table = Id<DataGrid>(dialog, "history-table");
                Check(table.Items.Count == 1 && ((HistoryWindow.HistoryRow)table.SelectedItem).Model.CanUndo, "批量记录一条历史并默认选中可撤销项");
                Check(Id<TextBox>(dialog, "history-details").Text.Contains("第1题"), "历史详情可识别题目而非只有泛称");
                Save(dialog, "history-before.png");
                dialog.ConfirmUndo = _ => false;
                Id<Button>(dialog, "history-undo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(data.GetChallenges().Count == 2, "取消确认不会撤销");
                dialog.ConfirmUndo = _ => true;
                Id<Button>(dialog, "history-undo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(data.GetChallenges().Count == 0 && ((TextBlock)main.FindName("TotalCount")).Text == "0", "通过历史入口撤销后刷新主页面题数");
                Check(((HistoryWindow.HistoryRow)table.SelectedItem).State == "已撤销" && !Id<Button>(dialog, "history-undo").IsEnabled, "保留已撤销记录并禁止重复撤销");
                Save(dialog, "history-undone.png");
            }
            catch (Exception ex) { failure = ex; }
            finally { dialog.Close(); }
        }));
        historyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (failure is not null) throw failure;

        data.SaveStudyRecords([new() { CourseId = course.Id, Seconds = 3600 }]); main.Study!.Refresh();
        var history = new HistoryWindow(data, true, () => main.Study.HistoryUndoBlockReason, main.Study.Refresh)
            { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000, ConfirmUndo = _ => true };
        history.Show(); history.UpdateLayout();
        main.Study.Timer.Start(course.Id); main.Study.Timer.Pause();
        Id<Button>(history, "history-undo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(data.GetStudyStats().TotalSeconds == 3600 && !Id<Button>(history, "history-undo").IsEnabled, "暂停中的计时会话仍阻止撤销");
        history.Close(); main.Study.Dispose(); main.Hide();

        string recovery = Path.Combine(folder, "study-timer.json"); File.WriteAllText(recovery, "unreadable");
        var page = new StudyPage(data, recovery, new UiPreferences(Path.Combine(folder, "interface2.json")));
        Check(page.HistoryUndoBlockReason is not null, "无法读取的计时恢复点不被撤销绕过"); page.Dispose();
        int changes = 0;
        var studyHistory = new HistoryWindow(data, true, changed: () => changes++)
            { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000, ConfirmUndo = _ => true };
        studyHistory.Show(); studyHistory.UpdateLayout();
        Id<Button>(studyHistory, "history-undo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(data.GetStudyStats().TotalSeconds == 0 && changes == 1, "撤销学习录入同步减少累计时长并仅通知一次"); studyHistory.Close();

        using var emptyData = new SqliteStore(Path.Combine(folder, "empty.db"));
        var empty = new HistoryWindow(emptyData) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000 };
        empty.Show(); empty.UpdateLayout();
        Check(Id<DataGrid>(empty, "history-table").Items.Count == 0 && !Id<Button>(empty, "history-undo").IsEnabled, "空历史界面不允许撤销"); empty.Close();
    }
}
