using OneZzz;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Input;
using Ellipse = System.Windows.Shapes.Ellipse;
using Rectangle = System.Windows.Shapes.Rectangle;

static partial class Program
{
    static int count;
    static readonly string output = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../ui-checks"));
    static void Check(bool pass, string label) { if (!pass) throw new Exception(label); count++; }
    static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T found) yield return found;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in All<T>(VisualTreeHelper.GetChild(root, i))) yield return child;
    }
    static T Id<T>(Window w, string id) where T : FrameworkElement => All<T>(w).Single(x => AutomationProperties.GetAutomationId(x) == id);
    static void Save(Window w, string name)
    {
        w.UpdateLayout(); var content = (FrameworkElement)w.Content; var margin = content.Margin;
        var bounds = new Rect(0, 0, content.ActualWidth + margin.Left + margin.Right, content.ActualHeight + margin.Top + margin.Bottom);
        var visual = new DrawingVisual(); using (var dc = visual.RenderOpen()) { dc.DrawRectangle(w.Background, null, bounds); dc.DrawRectangle(new VisualBrush(content) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(margin.Left, margin.Top, content.ActualWidth, content.ActualHeight) }, null, new Rect(margin.Left, margin.Top, content.ActualWidth, content.ActualHeight)); }
        var image = new RenderTargetBitmap((int)bounds.Width, (int)bounds.Height, 96, 96, PixelFormats.Pbgra32); image.Render(visual);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image)); using var stream = File.Create(Path.Combine(output, name)); encoder.Save(stream);
    }
    static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; }; timer.Start(); Dispatcher.PushFrame(frame);
    }
    static void Wheel(UIElement target, int delta) => target.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, delta) { RoutedEvent = Mouse.PreviewMouseWheelEvent });
    [STAThread]
    static void Main()
    {
        Directory.CreateDirectory(output);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/1zzzCTF;component/Theme.xaml", UriKind.Relative) });
        if (Environment.GetCommandLineArgs().Contains("--icons-only")) { IconCustomization(); Console.WriteLine($"图标交互检查通过：{count} 项。"); app.Shutdown(); return; }
        if (Environment.GetCommandLineArgs().Contains("--history-only")) { HistoryUiChecks(); Console.WriteLine($"历史界面检查通过：{count} 项。"); app.Shutdown(); return; }
        if (Environment.GetCommandLineArgs().Contains("--study-only")) { StudyPrototype(); File.WriteAllText(Path.Combine(output, "study-result.txt"), $"课程交互检查通过：{count} 项。\n"); Console.WriteLine($"课程交互检查通过：{count} 项。"); app.Shutdown(); return; }
        using var store = new DemoStore();
        Catalog.Initialize(store, true);
        var preferencesPath = Path.Combine(output, "interface.json"); File.Delete(preferencesPath);
        var preferences = new UiPreferences(preferencesPath);
        var main = new MainWindow(store, preferences) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000 };
        main.Show(); main.UpdateLayout();
        var snapshotTarget = Path.Combine(output, "snapshot-sentinel.db");
        File.WriteAllText(snapshotTarget, "保留原数据");
        try { App.SavePreview(main, snapshotTarget); } catch (ArgumentException) { }
        Check(File.ReadAllText(snapshotTarget) == "保留原数据", "截图不得覆盖数据库文件");
        var previewPath = Path.Combine(output, "snapshot.png");
        App.SavePreview(main, previewPath);
        Check(BitmapFrame.Create(new Uri(previewPath)).PixelWidth == (int)main.ActualWidth, "正常 PNG 截图保持原窗口宽度");
        Check(((TextBlock)main.FindName("MottoText")).Text == UiPreferences.DefaultMotto, "默认显示座右铭");
        Exception? mottoFailure = null;
        main.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
        {
            var editor = main.OwnedWindows.Cast<Window>().Single();
            try
            {
                Check(Id<TextBox>(editor, "motto-input").Text == UiPreferences.DefaultMotto, "编辑框载入现有座右铭");
                Save(editor, "motto.png");
                Id<TextBox>(editor, "motto-input").Text = "  ";
                Id<Button>(editor, "save-motto").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(editor.IsVisible && !File.Exists(preferencesPath), "空白座右铭不会关闭编辑框或写入设置");
                Id<TextBox>(editor, "motto-input").Text = "以攻为学，积跬至千里。";
                Id<Button>(editor, "save-motto").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            catch (Exception ex) { mottoFailure = ex; editor.Close(); }
        }));
        Id<Button>(main, "edit-motto").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (mottoFailure is not null) throw mottoFailure;
        Check(((TextBlock)main.FindName("MottoText")).Text == "以攻为学，积跬至千里。", "保存后即时更新艺术字座右铭");
        Check(new UiPreferences(preferencesPath).Motto == "以攻为学，积跬至千里。", "重载后保留中文座右铭");
        preferences.SaveMotto(UiPreferences.DefaultMotto); ((TextBlock)main.FindName("MottoText")).Text = preferences.Motto;
        var directionTop = Id<Button>(main, "direction-Web").TranslatePoint(new Point(), main).Y;
        Id<Button>(main, "direction-Pwn").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); main.UpdateLayout();
        Check(All<Button>(main).Any(b => AutomationProperties.GetAutomationId(b) == "branch-1"), "方向对应题型在右侧显示");
        Check(All<Button>((StackPanel)main.FindName("Navigation")).Count() == 6, "左侧始终仅显示全部及五大方向");
        Check(Id<Button>(main, "direction-Web").TranslatePoint(new Point(), main).Y == directionTop, "切方向显示题型不会挤动左侧其余方向");
        Id<Button>(main, "branch-1").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); main.UpdateLayout();
        Check(((DataGrid)main.FindName("ChallengeTable")).Items.Count == 1, "右侧题型筛选有效");
        Check(((TextBlock)main.FindName("TotalCount")).Text == "12", "题型筛选不改变全局累计");
        main.Width = 940; main.Height = 680; main.UpdateLayout();
        var motto = (TextBlock)main.FindName("MottoText"); motto.Text = new string('学', 40); main.UpdateLayout();
        Check(((ScrollViewer)main.FindName("NavigationScroll")).ActualHeight > 120, "长座右铭下左侧仍可滚动浏览"); motto.Text = preferences.Motto;
        var nav = (ScrollViewer)main.FindName("NavigationScroll");
        Wheel(nav, -60); Check(((TextBlock)main.FindName("BranchHint")).Text.StartsWith("Pwn"), "左侧半格滚轮不切换");
        Wheel(nav, -60); Check(((TextBlock)main.FindName("BranchHint")).Text == "Reverse", "左侧向下滚轮直接切换下一方向");
        Wheel(nav, 120); Check(((TextBlock)main.FindName("BranchHint")).Text == "Pwn", "左侧向上滚轮切回上一方向");
        Wheel(nav, 1200); Check(((TextBlock)main.FindName("BranchHint")).Text == "全部方向", "方向上边界不越界");
        Wheel(nav, -1200); Check(((TextBlock)main.FindName("BranchHint")).Text == "Web", "方向下边界不越界");
        main.Width = 1100; main.Height = 760;
        Id<Button>(main, "direction-Misc").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); main.UpdateLayout();
        var forensicRoot = store.GetBranches("Misc").Single(b => b.Name == "取证");
        var computer = store.GetBranches("Misc").Single(b => b.Name == "计算机取证");
        Check(!All<Button>(main).Any(b => AutomationProperties.GetAutomationId(b) == "branch-" + computer.Id), "未展开取证时不平铺所有取证小类");
        Id<Button>(main, "branch-" + forensicRoot.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); main.UpdateLayout();
        Check(All<Button>(main).Any(b => AutomationProperties.GetAutomationId(b) == "branch-" + computer.Id), "取证大类展开显示计算机等小类");
        Wheel(Id<WheelChoices>(main, "category-children"), -120); main.UpdateLayout();
        Check(((TextBlock)main.FindName("BranchHint")).Text.Contains("计算机取证"), "右侧小类滚轮直接选取计算机取证");
        Wheel(Id<WheelChoices>(main, "category-groups"), 120); main.UpdateLayout();
        Check(!((TextBlock)main.FindName("BranchHint")).Text.Contains("取证"), "滚轮换大类自动清除旧小类");
        Id<Button>(main, "branch-" + forensicRoot.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); main.UpdateLayout();
        Save(main, "branches.png");
        Id<Button>(main, "direction-all").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var filter = (ComboBox)main.FindName("DifficultyFilter");
        Check(filter.Items.Count == 4, "难度筛选只包含全部和三档");
        Check(store.GetChallenges().All(c => c.Difficulty is >= 1 and <= 3), "演示数据全部为三档难度");
        Check(((ProgressBar)main.FindName("MilestoneProgress")).Value == 12 && ((ProgressBar)main.FindName("MilestoneProgress")).Maximum == 20, "累计12题的下一里程碑为20题");
        Id<Button>(main, "direction-all").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); main.UpdateLayout(); Save(main, "main.png");
        var original = new Challenge { Title = "UI 回归", Solved = true, CompletedOn = DateOnly.FromDateTime(DateTime.Today) };
        void Dialog(Action<ChallengeDialog> action)
        {
            var d = new ChallengeDialog(store, original) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000 };
            Exception? failure = null;
            d.Loaded += (_, _) => d.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => { try { foreach (var expander in All<Expander>(d).ToList()) expander.IsExpanded = true; d.UpdateLayout(); action(d); } catch (Exception ex) { failure = ex; d.Close(); } }));
            d.ShowDialog(); if (failure is not null) throw failure;
        }
        Dialog(d =>
        {
            Check(Id<SnapSelector>(d, "status-selector").SelectedIndex == 1, "完成状态默认选中");
            Check(Id<SnapSelector>(d, "date-selector").SelectedIndex == 0, "日期默认今天");
            Check(All<Button>(d).Any(t => Equals(t.Content, "栈溢出")), "直接显示题型名");
            Check(!All<TextBlock>(d).Any(t => t.Text.Contains("Branch {")), "不能显示记录类型字符串");
            Check(Id<Slider>(d, "difficulty-slider").Maximum == 2 && All<TextBlock>(d).Any(t => t.Text == "★★★ 困难"), "难度滑轨为简单中等困难三档");
            Save(d, "dialog.png");
            var status = Id<SnapSelector>(d, "status-selector");
            Wheel(status, 120); Check(status.SelectedIndex == 0, "滚轮上移选择进行中");
            Wheel(status, -120); Check(status.SelectedIndex == 1, "滚轮下移选择已完成");
            var date = Id<SnapSelector>(d, "date-selector");
            Wheel(date, -120); Check(date.SelectedIndex == 1, "滚轮选择昨天");
            Wheel(date, -120); Check(date.SelectedIndex == 2, "滚轮选择补录");
            var picker = Id<DatePicker>(d, "completed-date"); picker.IsDropDownOpen = true; Pump(100);
            var popup = (Popup)picker.Template.FindName("PART_Popup", picker);
            var calendar = (Calendar)popup.Child; calendar.UpdateLayout();
            Check(All<CalendarDayButton>(calendar).Count() >= 28, "日历真实显示日期格");
            var display = calendar.DisplayDate;
            All<Button>(calendar).Single(b => b.Name == "PART_NextButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(calendar.DisplayDate.Month != display.Month, "日历下一月按钮可用"); calendar.DisplayDate = display;
            calendar.DisplayMode = CalendarMode.Year; calendar.UpdateLayout();
            Check(All<CalendarButton>(calendar).Count(b => b.IsVisible) == 12, "日历年份模式可选择十二个月"); calendar.DisplayMode = CalendarMode.Month; calendar.UpdateLayout();
            calendar.SelectedDate = DateTime.Today.AddDays(-3);
            Check(picker.SelectedDate == DateTime.Today.AddDays(-3), "日历点选日期同步至录入字段");
            var image = new RenderTargetBitmap((int)Math.Ceiling(calendar.ActualWidth), (int)Math.Ceiling(calendar.ActualHeight), 96, 96, PixelFormats.Pbgra32); image.Render(calendar);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image)); using (var file = File.Create(Path.Combine(output, "calendar.png"))) encoder.Save(file);
            picker.IsDropDownOpen = false;
            Wheel(date, -120); Check(date.SelectedIndex == 2, "滚轮不越过末项");
            Wheel(date, 600); Check(date.SelectedIndex == 0, "滚轮不越过首项");
            Wheel(status, 60); Check(status.SelectedIndex == 1, "半格滚轮不会过早切换");
            Wheel(status, 60); Check(status.SelectedIndex == 0, "累计一格滚轮才切换");
            status.SelectedIndex = 1;
            var difficulty = Id<Slider>(d, "difficulty-slider");
            var track = (Track)difficulty.Template.FindName("PART_Track", difficulty);
            Check(track.Thumb.Width == 32 && ((Canvas)difficulty.Template.FindName("PART_Stops", difficulty)).Children.Count == 3, "圆滑钮与三档刻度点已显示");
            var knob = (Border)difficulty.Template.FindName("PART_Knob", difficulty);
            var fill = (Border)difficulty.Template.FindName("PART_Fill", difficulty);
            Id<SnapSelector>(d, "difficulty-selector").SelectedIndex = 2;
            Pump(220);
            Check(Math.Abs(((TranslateTransform)knob.RenderTransform).X - (difficulty.ActualWidth - 32)) < 1 && Math.Abs(fill.Width - (difficulty.ActualWidth - 16)) < 1, "滑轨动画结束后滑钮与填充准确对齐末档");
            Id<SnapSelector>(d, "difficulty-selector").SelectedIndex = 0;
            Id<SnapSelector>(d, "difficulty-selector").SelectedIndex = 2;
            Id<SnapSelector>(d, "difficulty-selector").SelectedIndex = 0;
            Pump(220);
            Check(Math.Abs(((TranslateTransform)knob.RenderTransform).X) < 1 && Math.Abs(fill.Width - 16) < 1, "快速反向切换不残留旧动画位置");
            double step = (track.ActualWidth - track.Thumb.ActualWidth) / (difficulty.Maximum - difficulty.Minimum);
            track.Thumb.RaiseEvent(new DragDeltaEventArgs(step, 0) { RoutedEvent = Thumb.DragDeltaEvent });
            Check(Id<SnapSelector>(d, "difficulty-selector").SelectedIndex == 1, "拖动原生滑块选择二星难度");
            Id<Button>(d, "entry-group-1").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Id<Button>(d, "entry-direction-Reverse").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            d.UpdateLayout();
            Check(All<CategoryPicker>(d).Single().BranchId is null, "切方向清除原题型");
            Check(All<Button>(d).Any(b => Equals(b.Content, "静态分析")), "切方向重新显示题型");
            Id<Button>(d, "entry-direction-Pwn").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Id<Button>(d, "entry-group-1").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Id<Button>(d, "save-challenge").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        });
        Check(store.GetChallenges().Any(c => c.Title == original.Title && c.Solved && c.Difficulty == 2 && c.BranchId == 1 && c.CompletedOn == DateOnly.FromDateTime(DateTime.Today)), "滑块选择的难度、日期、状态和题型正确保存");
        original = original with { Id = Guid.NewGuid().ToString("N"), Title = "昨天回归" };
        Dialog(d => { Wheel(Id<SnapSelector>(d, "date-selector"), -120); Id<Button>(d, "save-challenge").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); });
        Check(store.GetChallenges().Single(c => c.Title == original.Title).CompletedOn == DateOnly.FromDateTime(DateTime.Today).AddDays(-1), "昨天快捷日期正确保存");
        original = original with { Id = Guid.NewGuid().ToString("N"), Title = "进行中回归" };
        Dialog(d => { Id<SnapSelector>(d, "status-selector").SelectedIndex = 0; Id<Button>(d, "save-challenge").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); });
        Check(store.GetChallenges().Single(c => c.Title == original.Title) is { Solved: false, CompletedOn: null }, "进行中清除完成日期");
        main.Refresh();
        Check(((TextBlock)main.FindName("TotalCount")).Text == "14", "新增两道已完成题目后累计即时加二");
        var milestoneIds = new List<string>();
        for (int i = 0; i < 11; i++) { var c = store.SaveChallenge(new() { Title = $"里程碑{i}", Solved = true, CompletedOn = DateOnly.FromDateTime(DateTime.Today) }); milestoneIds.Add(c.Id); }
        main.Refresh();
        Check(((ProgressBar)main.FindName("MilestoneProgress")).Value == 25 && ((ProgressBar)main.FindName("MilestoneProgress")).Maximum == 30, "达成25题后自动迈向30题");
        foreach (var id in milestoneIds) store.DeleteChallenge(id);
        foreach (var area in new[] { new Rect(0, 0, 1920, 1040), new Rect(-1920, 0, 1920, 1080), new Rect(1920, -200, 1280, 1000) })
        {
            Check(OrbWindow.DetectEdge(area, new Rect(area.Left + 200, area.Top + 150, 210, 68)) == 0, "屏幕中间不吸附");
            foreach (var (side, position) in new[] { (-1, new Point(area.Left + 8, area.Top + 150)), (1, new Point(area.Right - 218, area.Top + 150)), (-2, new Point(area.Left + 200, area.Top + 8)), (2, new Point(area.Left + 200, area.Bottom - 76)) })
            {
                Check(OrbWindow.DetectEdge(area, new Rect(position, new Size(210, 68))) == side, "四边吸附检测");
                var hidden = OrbWindow.DockBounds(area, position, 210, side, true); var expanded = OrbWindow.DockBounds(area, position, 210, side, false);
                Check(area.Contains(hidden) && (Math.Abs(side) == 1 ? hidden.Width == 14 : hidden.Height == 14), "窄入口完全位于当前显示器内");
                Check(area.Contains(expanded) && expanded.Width == 210 && expanded.Height == 68, "展开后计时卡保持完整且位于当前显示器内");
            }
        }
        var work = SystemParameters.WorkArea;
        var orb = new OrbWindow(Path.Combine(output, "orb-position.json")) { ShowActivated = false, Topmost = false, IsHitTestVisible = false, Left = work.Left, Top = work.Top + 100 };
        orb.Show(); Pump(1150);
        Check(orb.Width == 14 && orb.IsVisible, "实际窗口延迟收为窄入口");
        Check(Math.Abs(orb.Left - work.Left) < 1, "收起窗口没有侵入相邻显示器");
        orb.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent }); Pump(250);
        Check(orb.Width == 68, "悬停事件恢复紧凑徽章");
        Check(Math.Abs(orb.Left - work.Left) < 1, "展开后保持吸附工作区");
        Check(!All<Ellipse>(orb).Any() && All<Rectangle>(orb).All(e => e.Stroke is null), "悬浮球使用柔和圆角卡片，无外加霓虹圈");
        var photo = All<Rectangle>(orb).Single();
        Check(All<Rectangle>(main).Any(e => e.Width == 42 && ReferenceEquals(e.Fill, photo.Fill)), "左上头像与球共用透明主体");
        var badge = (BitmapSource)((ImageBrush)photo.Fill).ImageSource;
        var pixels = new byte[badge.PixelWidth * badge.PixelHeight * 4];
        new FormatConvertedBitmap(badge, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, badge.PixelWidth * 4, 0);
        Check(pixels[3] == 0 && pixels[(badge.PixelHeight / 4 * badge.PixelWidth + badge.PixelWidth * 2 / 3) * 4 + 3] == 0, "徽章外部与字间黑底均已透明");
        Save(orb, "orb.png");
        orb.ToggleRequested = main.ToggleAnimated;
        var toggle = Id<Button>(orb, "orb-toggle");
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(200); Check(!main.IsVisible, "球点击收起已打开的面板");
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(300); Check(main.IsVisible, "再次点击球展开面板");
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(200); Check(!main.IsVisible, "第三次点击球再次收起");
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(300); Check(main.IsVisible, "第四次点击球正常展开");
        orb.Close();
        var edgeProbe = new OrbWindow(Path.Combine(output, "four-edge-position.json")) { ShowActivated = false, ShowInTaskbar = false, Topmost = false, IsHitTestVisible = false, Left = work.Left + 200, Top = work.Top + 180 };
        edgeProbe.Show(); Pump(100);
        foreach (var (side, point) in new[] { (1, new Point(work.Right - 88, work.Top + 150)), (-2, new Point(work.Left + 200, work.Top + 8)), (2, new Point(work.Left + 200, work.Bottom - 76)), (-1, new Point(work.Left + 8, work.Top + 150)) })
        {
            edgeProbe.Left = point.X; edgeProbe.Top = point.Y; Pump(1250);
            Check(edgeProbe.IsTucked && (Math.Abs(side) == 1 ? edgeProbe.Width == 14 : edgeProbe.Height == 14), "实际位置变化靠边后自动收起，无需重新启动或再次拖动");
            edgeProbe.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent }); Pump(240);
            Check(!edgeProbe.IsTucked && edgeProbe.Width == 68 && edgeProbe.Height == 68, "四边窄入口悬停均可恢复完整悬浮球");
            var distance = side switch { 1 => work.Right - edgeProbe.Left - 68, -1 => edgeProbe.Left - work.Left,
                2 => work.Bottom - edgeProbe.Top - 68, _ => edgeProbe.Top - work.Top };
            Check(Math.Abs(distance) < 1, "四边展开后完整贴齐工作区");
            if (side == 2)
            {
                edgeProbe.Top = work.Bottom - 78; Pump(1200);
                edgeProbe.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent });
                Pump(35);
                Id<Button>(edgeProbe, "orb-toggle").RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
                    { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent });
                edgeProbe.Top = work.Top + 160;
                Pump(250);
                Check(Math.Abs(edgeProbe.Top - work.Top - 160) < 1, "底边展开时立刻按下并移动，旧动画不应把悬浮球拉回底边");
            }
        }
        edgeProbe.Close();
        main.HideAnimated(); Pump(200); Check(!main.IsVisible, "收起动画结束后隐藏面板");
        main.ShowAnimated(); Pump(300); Check(main.IsVisible && Math.Abs(main.Opacity - 1) < 0.001, "展开动画结束后面板不透明");
        main.HideAnimated(); main.ShowAnimated(); Pump(300); Check(main.IsVisible, "快速收起再展开不被旧动画隐藏");
        main.Hide();
        var featureDir = Path.Combine(output, "features-" + Guid.NewGuid().ToString("N"));
        using (var data = new SqliteStore(Path.Combine(featureDir, "ctf.db")))
        {
            Catalog.Initialize(data, true);
            Check(data.GetChallenges().Count == 0, "正式库初始化不写入演示题目");
            Check(Catalog.Forensics.All(n => data.GetBranches("Misc").Any(b => b.Name == n)), "取证细分全部可选");
            Check(data.GetTools().Count >= 200 && data.GetTools().All(t => t.Progress == 0), "手册工具均以未学习导入");
            int seedCount = data.GetTools().Count; Catalog.Initialize(data, true);
            Check(data.GetTools().Count == seedCount, "重复初始化工具目录不重复添加");
            var ftk = data.GetTools("FTK Imager").Single();
            var forensicBranch = data.GetBranches("Misc").Single(b => b.Name == "计算机取证");
            var template = new Challenge { Direction = "Misc", BranchId = forensicBranch.Id, Solved = true, CompletedOn = DateOnly.FromDateTime(DateTime.Today), Group = "美亚杯 / 计算机取证" };
            void Record(Action<ChallengeDialog> action)
            {
                var d = new ChallengeDialog(data, template) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000 };
                Exception? failure = null;
                d.Loaded += (_, _) => d.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => { try { foreach (var expander in All<Expander>(d).ToList()) expander.IsExpanded = true; d.UpdateLayout(); action(d); } catch (Exception ex) { failure = ex; d.Close(); } }));
                d.ShowDialog(); if (failure is not null) throw failure;
            }
            Record(d =>
            {
                Id<TextBox>(d, "challenge-title").Text = "计算机名\n登录账户\n计算机名\n";
                Check(All<CategoryPicker>(d).Single().BranchId == forensicBranch.Id, "直接选中父类下的取证小类");
                Save(d, "batch.png"); Id<Button>(d, "save-challenge").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            });
            Check(data.GetChallenges().Count == 2 && data.GetChallenges().All(c => c.Group == template.Group), "粘贴批量清单去重并保存题组");
            Record(d =>
            {
                Id<TextBox>(d, "challenge-title").Clear();
                Id<TextBox>(d, "batch-count").Text = "3";
                Id<Button>(d, "save-challenge").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            });
            Check(data.GetChallenges().Count == 5 && data.GetChallenges().Any(c => c.Title == "计算机取证 · 第3题"), "按数量批量生成编号题目");
            template = template with { Id = Guid.NewGuid().ToString("N"), Title = "日历补录", ToolIds = [ftk.Id] };
            Record(d =>
            {
                Id<SnapSelector>(d, "date-selector").SelectedIndex = 2;
                Id<DatePicker>(d, "completed-date").SelectedDate = DateTime.Today.AddDays(-8);
                Id<Button>(d, "save-challenge").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            });
            Check(data.GetChallenges().Single(c => c.Title == template.Title).CompletedOn == DateOnly.FromDateTime(DateTime.Today.AddDays(-8)), "日历选择的补录日期入库");
            Check(data.GetToolUses(ftk.Id).Count == 1, "题目工具勾选自动记录一次使用");
            var library = new ToolsWindow(data) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000 };
            library.Show(); library.UpdateLayout();
            Id<TextBox>(library, "tool-search").Text = "FTK Imager"; library.UpdateLayout();
            Check(Id<DataGrid>(library, "tools-table").Items.Count == 1, "工具名称搜索可用");
            void ToolForm(string button, Action<Window> action)
            {
                Exception? failure = null;
                library.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => { var d = library.OwnedWindows.Cast<Window>().Single(); try { foreach (var expander in All<Expander>(d).ToList()) expander.IsExpanded = true; d.UpdateLayout(); action(d); } catch (Exception ex) { failure = ex; d.Close(); } }));
                Id<Button>(library, button).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); if (failure is not null) throw failure;
            }
            ToolForm("edit-tool", d => { Id<TextBox>(d, "tool-progress").Text = "50"; Id<Button>(d, "save-tool").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); });
            Check(data.GetTools("FTK Imager").Single().Progress == 50, "工具学习进度可修改并保存");
            ToolForm("log-tool-use", d => { Id<Button>(d, "save-tool-use").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); });
            Check(data.GetToolUses(ftk.Id).Count == 2 && data.GetTools("FTK Imager").Single().Progress == 50, "手动使用次数增加且不擅自改变学习进度");
            Check(Id<TextBlock>(library, "tool-practice-total").Text == "2 次", "成就卡累计手动及题目关联实践次数");
            Check(Id<ProgressBar>(library, "tool-practice-progress").Value == 2 && Id<ProgressBar>(library, "tool-practice-progress").Maximum == 5, "选中工具显示距离五次常用阶段进度");
            Pump(850); Check(!Id<AchievementFlash>(library, "tool-achievement-feedback").IsAnimating, "普通工具反馈结束后无常驻动画");
            data.SaveToolUse(new() { ToolId = ftk.Id }); data.SaveToolUse(new() { ToolId = ftk.Id });
            ToolForm("log-tool-use", d => { Id<Button>(d, "save-tool-use").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); });
            Check(Id<TextBlock>(library, "tool-achievement-title").Text.Contains("常用"), "第五次实践点亮常用阶段");
            Check(Id<AchievementFlash>(library, "tool-achievement-feedback").Text.Contains("阶段点亮"), "跨阶段显示一次升级反馈");
            Check(Id<ProgressBar>(library, "tool-practice-progress").Value == 5 && Id<ProgressBar>(library, "tool-practice-progress").Maximum == 15, "升级后下一目标切至十五次");
            library.UpdateLayout(); Save(library, "tools.png"); Pump(850);
            Id<TextBox>(library, "tool-search").Clear(); library.UpdateLayout(); Save(library, "tools-overview.png");
            Check(!Id<AchievementFlash>(library, "tool-achievement-feedback").IsAnimating, "升级光点结束后释放全部动画");
            ToolForm("add-tool", d => { Id<TextBox>(d, "tool-name").Text = "我的未学工具"; Id<Button>(d, "save-tool").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); });
            Check(data.GetTools("我的未学工具").Single().Progress == 0, "可以添加手册以外的未学工具");
            library.Close();
            using var reopened = new SqliteStore(Path.Combine(featureDir, "ctf.db"));
            Check(reopened.GetChallenges().Count == 6 && reopened.GetToolUses(ftk.Id).Count == 5 && reopened.GetTools("FTK Imager").Single().Progress == 50, "重新打开数据库后题组/工具/使用进度保留");
            var rootForensic = data.GetBranches("Misc").Single(b => b.Name == "取证");
            template = template with { Id = Guid.NewGuid().ToString("N"), Title = "", Group = "美亚杯 · 连续录入", BranchId = rootForensic.Id, ToolIds = [] };
            Record(d =>
            {
                foreach (var expander in All<Expander>(d).ToList()) expander.IsExpanded = false;
                d.UpdateLayout();
                Check(!Id<Expander>(d, "entry-options").IsExpanded, "默认可收起所有高级选项快速录入");
                Check(Id<SnapSelector>(d, "date-selector").IsVisible, "日期选择默认可见，不在折叠设置里");
                Wheel(Id<SnapSelector>(d, "date-selector"), -120);
                Check(Id<DatePicker>(d, "completed-date").SelectedDate == DateTime.Today.AddDays(-1), "默认表单可直接滚轮选昨天");
                Wheel(Id<SnapSelector>(d, "date-selector"), -120); d.UpdateLayout();
                Check(Id<DatePicker>(d, "completed-date").IsVisible, "滚轮补录直接显示日历入口");
                Id<SnapSelector>(d, "date-selector").SelectedIndex = 0;
                Wheel(Id<WheelChoices>(d, "category-children"), -120); d.UpdateLayout();
                Check(All<CategoryPicker>(d).Single().BranchId == forensicBranch.Id, "录入小类支持滚轮选择");
                Wheel(Id<WheelChoices>(d, "category-children"), 120);
                Wheel(Id<WheelChoices>(d, "entry-tracks"), 120); d.UpdateLayout();
                Check(All<CategoryPicker>(d).Single().Direction == "Crypto" && All<CategoryPicker>(d).Single().BranchId is null, "录入方向滚轮切换并清空旧题型");
                Id<Button>(d, "entry-direction-Misc").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Id<Button>(d, "entry-group-" + rootForensic.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(!All<TextBox>(d).Any(t => AutomationProperties.GetAutomationId(t) == "batch-prefix"), "没有编号前缀输入项");
                Id<TextBox>(d, "batch-count").Text = "10"; Save(d, "quick.png");
                int notifications = 0; d.RecordsSaved += n => notifications += n;
                Id<Button>(d, "save-continue").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(d.IsVisible && d.SavedCount == 10 && notifications == 10, "一次保存十题后窗口保持可继续录入");
                Check(Id<TextBox>(d, "challenge-group").Text == template.Group && All<CategoryPicker>(d).Single().BranchId == rootForensic.Id, "继续录入保留比赛和取证大类");
                Id<TextBox>(d, "batch-count").Text = "2";
                Id<Button>(d, "save-continue").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(d.SavedCount == 12 && notifications == 12, "连续两批累计保存十二题并通知主页面");
                Check(data.GetChallenges().Where(c => c.Group == template.Group).Select(c => c.Title).Distinct().Count() == 12 && data.GetChallenges().Any(c => c.Group == template.Group && c.Title == "取证 · 第12题"), "自动接号至第十二题不重复");
                Check(All<TextBlock>(d).Any(t => t.Text.Contains("＋2 道已记下")), "保存显示即时成果反馈");
                d.UpdateLayout(); Save(d, "quick-saved.png"); Pump(850);
                Check(!All<AchievementFlash>(d).Single().IsAnimating, "保存特效结束后无残留动画"); d.Close();
            });
            var treeMain = new MainWindow(data, preferences) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000 };
            treeMain.Show(); treeMain.UpdateLayout();
            Id<Button>(treeMain, "direction-Misc").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); treeMain.UpdateLayout();
            Id<Button>(treeMain, "branch-" + rootForensic.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); treeMain.UpdateLayout();
            Check(((DataGrid)treeMain.FindName("ChallengeTable")).Items.Count == 18 && ((TextBlock)treeMain.FindName("ContextCount")).Text == "已攻克 18 道", "取证大类聚合父级与小类题数");
            Save(treeMain, "hierarchy.png"); treeMain.Hide();
            var edited = data.GetChallenges().Single(c => c.Group == template.Group && c.Title == "取证 · 第12题");
            template = edited;
            Record(d => { Id<TextBox>(d, "challenge-title").Text = "取证复核题"; Id<Button>(d, "save-challenge").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); });
            Check(data.GetChallenges().Count == 18 && data.GetChallenges().Single(c => c.Title == "取证复核题").Id == edited.Id, "编辑自动题名保留原ID且不会新增题目");
        }
        GrowthFeedback();
        CourseOrderChecks();
        HistoryUiChecks();
        StudyPrototype();
        StudyPersistence();
        IconCustomization();
        File.WriteAllText(Path.Combine(output, "result.txt"), $"UI 检查通过：{count} 项。\n");
        Console.WriteLine($"UI 检查通过：{count} 项。输出：{output}");
        app.Shutdown();
    }
}
