using OneZzz;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

static partial class Program
{
    static void StudyPrototype()
    {
        using var data = new StudyDemoStore(); using var challenges = new DemoStore();
        int challengeCount = challenges.GetChallenges().Count;
        var prefsPath = System.IO.Path.Combine(output, "study-interface.json"); System.IO.File.Delete(prefsPath);
        var prefs = new UiPreferences(prefsPath);
        var main = new MainWindow(challenges, prefs, data) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000 };
        main.Show(); main.UpdateLayout(); var page = main.Study!;
        void FormClick(Button opener, Action<Window> action)
        {
            Exception? failure = null;
            main.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
            {
                var d = main.OwnedWindows.Cast<Window>().Single();
                try { d.UpdateLayout(); action(d); } catch (Exception ex) { failure = ex; d.Close(); }
            }));
            opener.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); if (failure is not null) throw failure;
        }
        var work = SystemParameters.WorkArea;
        var orb = new OrbWindow(System.IO.Path.Combine(output, "study-orb-position.json")) { ShowActivated = false, Topmost = false, Left = work.Left + 180, Top = work.Top + 100 };
        orb.SetMode(main.IsStudyMode); orb.BindStudy(page); main.ModeChanged += () => orb.SetMode(main.IsStudyMode);
        int toggles = 0; orb.ToggleRequested = () => toggles++;
        orb.Show(); orb.UpdateLayout();
        Check(orb.Width == 68 && !orb.IsClockRefreshing, "悬浮球待机68像素且不秒刷新"); Save(orb, "study-orb-idle-blue.png");
        Check(!All<TextBlock>(main).Any(t => t.Text == "编辑↗") && main.FindName("EditButton") is null, "移除座右铭编辑字样及题目底部编辑按钮");
        FormClick(Id<Button>(main, "study-edit-motto"), d =>
        {
            Check(Id<TextBox>(d, "motto-input").Text == UiPreferences.DefaultStudyMotto, "点学习座右铭直接载入编辑");
            Id<TextBox>(d, "motto-input").Text = "把每一分，积成底气。";
            Id<Button>(d, "save-motto").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        });
        Check(page.Motto == "把每一分，积成底气。" && new UiPreferences(prefsPath).StudyMotto == page.Motto && prefs.Motto == UiPreferences.DefaultMotto, "学习座右铭立即更新并独立保存");
        prefs.SaveStudyMotto(UiPreferences.DefaultStudyMotto); page.Motto = prefs.StudyMotto;
        Check(page.IsVisible && !((Grid)main.FindName("CtfPage")).IsVisible, "同窗原型默认打开课程模式");
        Check(((TextBlock)page.FindName("TotalTime")).Text == "24小时30分", "课程首页以累计时长为核心");
        Check(!page.IsClockRefreshing, "待机时不启动课程秒刷新");
        var frame = (Border)main.FindName("WindowFrame");
        Color First(System.Windows.Media.Brush brush) => brush is GradientBrush gradient ? gradient.GradientStops[0].Color : ((SolidColorBrush)brush).Color;
        var studyColor = First(frame.Background);
        Check(studyColor == (Color)ColorConverter.ConvertFromString("#101117"), "课程模式主背景使用低亮度曜石色");
        var studyButton = First(Id<Button>(main, "study-add-duration").Background);
        Check(studyButton.G > studyButton.R && studyButton.B > studyButton.R, "课程主按钮使用低亮度露蓝色");
        Save(main, "study-main.png");
        Check(!Id<DataGrid>(main, "study-courses").Columns.Any(c => Equals(c.Header, "分类")), "课程列表不重复显示分类列");
        var firstCourse = data.GetCourses()[0];
        Id<Button>(main, "study-course-" + firstCourse.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); main.UpdateLayout();
        Check(Id<DataGrid>(main, "study-courses").Items.Count == 1 && ((StudyPage.CourseRow)Id<DataGrid>(main, "study-courses").Items[0]).Model.Id == firstCourse.Id, "左侧按课程ID直接筛选课程");
        var courseScroll = All<ScrollViewer>(page).Single(s => s.Content is StackPanel p && p.Name == "CourseNavigation");
        Wheel(courseScroll, -120); main.UpdateLayout();
        Check(((StudyPage.CourseRow)Id<DataGrid>(main, "study-courses").Items[0]).Model.Id == data.GetCourses()[1].Id, "左栏滚轮直接切换下一课程");
        Id<Button>(main, "study-course-all").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); main.UpdateLayout();
        Id<Button>(main, "study-start-pause").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(1250);
        Check(orb.Width == 210 && orb.IsClockRefreshing && Id<TextBlock>(orb, "orb-course").Text == page.Activity.Course && Id<TextBlock>(orb, "orb-time").Text != "00:00:00", "计时同步到紧凑悬浮卡的课程名和秒数"); Save(orb, "study-orb-running-blue.png");
        var activeDelete = All<Button>(page).Single(b => AutomationProperties.GetAutomationId(b) == "course-delete" && b.DataContext is StudyPage.CourseRow r && r.Model.Id == page.Timer.CourseId);
        activeDelete.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(!main.OwnedWindows.Cast<Window>().Any() && data.GetCourses().Any(c => c.Id == page.Timer.CourseId), "未结束的活动课程不能删除，保留计时");
        var activeEdit = All<Button>(page).Single(b => AutomationProperties.GetAutomationId(b) == "course-edit" && b.DataContext is StudyPage.CourseRow r && r.Model.Id == page.Timer.CourseId);
        FormClick(activeEdit, d => { Id<TextBox>(d, "course-name").Text += " · 复习"; Id<Button>(d, "course-save").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); });
        Check(Id<TextBlock>(orb, "orb-course").Text.EndsWith("复习") && page.Timer.IsRunning, "计时中改课程名即时同步悬浮卡，计时连续");
        var edge = new OrbWindow(System.IO.Path.Combine(output, "study-edge-position.json")) { ShowActivated = false, Topmost = false, IsHitTestVisible = false, Left = work.Right - 210, Top = work.Top + 220 };
        edge.BindStudy(page); edge.SetMode(true); edge.Show(); Pump(1100);
        Check(edge.IsTucked && edge.Width == 14 && !edge.IsClockRefreshing && page.Timer.IsRunning, "学习卡右侧贴边缩为14像素，停秒刷新且计时继续");
        edge.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = System.Windows.Input.Mouse.MouseEnterEvent }); Pump(350);
        Check(edge.Width == 210 && edge.IsClockRefreshing && Math.Abs(edge.Left - (work.Right - 210)) < 1, $"悬停恢复完整计时卡，右边缘准确对齐 W={edge.Width}, H={edge.Height}, X={edge.Left}, expected={work.Right - 210}, clock={edge.IsClockRefreshing}");
        edge.Left = work.Left + 200; edge.Top = work.Top + 8; Pump(1250);
        Check(edge.IsTucked && edge.Height == 14 && edge.Width == 210 && !edge.IsClockRefreshing && page.Timer.IsRunning, "活动计时卡上边缘收起为横向窄入口，计时不中断");
        edge.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = System.Windows.Input.Mouse.MouseEnterEvent }); Pump(350);
        Check(edge.Width == 210 && edge.Height == 68 && edge.IsClockRefreshing, "上边缘悬停恢复完整计时卡并继续刷新"); edge.Close();
        Check(page.Timer.IsRunning && page.Timer.ElapsedSeconds >= 1 && page.IsClockRefreshing, "开始计时，使用单调时钟并刷新可见页面");
        string? current = page.Timer.CourseId;
        Id<Button>(main, "mode-ctf").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); main.UpdateLayout();
        var ctfColor = First(frame.Background); var ctfButton = First(Id<Button>(main, "add-challenge").Background);
        Check(ctfColor == studyColor && ctfButton.R > ctfButton.G && ctfButton.G > ctfButton.B, "切换刷题后保持暗底，主操作转为菊金");
        Pump(120); main.UpdateLayout();
        Check(All<System.Windows.Controls.Primitives.DataGridColumnHeader>((DataGrid)main.FindName("ChallengeTable")).Count(h => h.Column is not null && h.IsVisible) == 5, "切回CTF后五列完整显示");
        var header = All<System.Windows.Controls.Primitives.DataGridColumnHeader>((DataGrid)main.FindName("ChallengeTable")).Single(h => Equals(h.Content, "方向 · 分支"));
        var at = header.TranslatePoint(new Point(), main);
        var raster = new System.Windows.Media.Imaging.RenderTargetBitmap((int)main.ActualWidth, (int)main.ActualHeight, 96, 96, PixelFormats.Pbgra32); raster.Render(main);
        var region = new Int32Rect((int)at.X + 6, (int)at.Y + 6, 120, 25); var pixels = new byte[region.Width * region.Height * 4]; raster.CopyPixels(region, pixels, region.Width * 4, 0);
        Check(Enumerable.Range(0, pixels.Length / 4).Count(i => pixels[i * 4] > 100 && pixels[i * 4 + 1] > 100 && pixels[i * 4 + 2] > 100) > 20, "首次切回CTF方向列表头真实绘出，非仅控件可见");
        Save(main, "study-ctf-gold.png");
        Save(orb, "study-orb-running-gold.png");
        Check(orb.IsClockRefreshing && First((System.Windows.Media.Brush)orb.FindResource("NightBackground")) == studyColor && First((System.Windows.Media.Brush)orb.FindResource("ModeAccent")).R > First((System.Windows.Media.Brush)orb.FindResource("ModeAccent")).G, "悬浮卡保持曜石底并同步菊金强调色，计时仍更新");
        Check(!page.IsVisible && !page.IsClockRefreshing, "切到刷题后停止课程界面刷新");
        Pump(1150); Check(page.Timer.ElapsedSeconds >= 2 && page.Timer.CourseId == current, "切回刷题期间继续计时且保持课程");
        Id<Button>(main, "mode-study").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); main.UpdateLayout();
        Check(First(frame.Background) == studyColor && First((System.Windows.Media.Brush)page.FindResource("ModeAccent")).G > First((System.Windows.Media.Brush)page.FindResource("ModeAccent")).R, "切回课程保持曜石底并恢复露蓝强调色");
        Check(((TextBlock)page.FindName("Clock")).Text != "00:00:00", "切回课程立刻显示真实已过时长"); Save(main, "study-running.png");
        Id<Button>(main, "study-start-pause").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); long paused = page.Timer.ElapsedSeconds; Pump(1150);
        Check(!page.Timer.IsRunning && !page.IsClockRefreshing && page.Timer.ElapsedSeconds == paused, "暂停期间不累计时间且无秒刷新");
        Check(!orb.IsClockRefreshing && Id<TextBlock>(orb, "orb-time").Text == $"{paused / 3600:00}:{paused % 3600 / 60:00}:{paused % 60:00}" && Equals(Id<Button>(orb, "orb-pause").Content, "▶"), "球同步暂停状态和固定时间"); Save(orb, "study-orb-paused.png");
        Id<Button>(orb, "orb-pause").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(1100);
        Check(page.Timer.IsRunning && toggles == 0, "悬浮卡可直接继续且不触发展开面板");
        orb.Hide(); Check(!orb.IsClockRefreshing, "隐藏悬浮球后停止球秒刷新"); orb.Show();
        Check(orb.IsClockRefreshing, "显示球时恢复真实时长刷新");
        Id<Button>(orb, "orb-pause").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Id<Button>(main, "study-start-pause").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(1100);
        Check(page.Timer.IsRunning && page.Timer.ElapsedSeconds > paused, "继续学习接着原时间累计");
        long before = data.GetStudyStats().TotalSeconds;
        Id<Button>(main, "study-finish").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(!page.Timer.HasSession && data.GetStudyStats().TotalSeconds >= before + 3, "结束计时生成学习记录并更新统计");
        Check(data.GetStudyRecords().Any(r => r.CourseId == current && r.Method == StudyMethod.Timer && r.Seconds >= 3), "计时方式与秒数正确保存");
        Check(orb.Width == 68 && !orb.IsClockRefreshing && Id<Button>(orb, "orb-pause").Visibility == Visibility.Collapsed, "结束后恢复小悬浮球且停止秒刷新");

        void Form(string opener, Action<Window> action)
        {
            Exception? failure = null;
            main.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
            {
                var d = main.OwnedWindows.Cast<Window>().Single();
                try { d.UpdateLayout(); action(d); } catch (Exception ex) { failure = ex; d.Close(); }
            }));
            Id<Button>(main, opener).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); if (failure is not null) throw failure;
        }
        int oldRecords = data.GetStudyRecords().Count;
        Form("study-add-duration", d =>
        {
            var modalColor = First(d.Background); var modalButton = First(Id<Button>(d, "study-record-save").Background);
            Check(modalColor == studyColor && modalButton.G > modalButton.R, "时长录入弹窗保持曜石底和课程露蓝色");
            Check(Id<TextBox>(d, "study-minutes").Text == "30", "直接录入默认30分钟，可立即保存");
            Id<TextBox>(d, "study-minutes").Text = "0";
            Id<Button>(d, "study-record-save").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(d.IsVisible && data.GetStudyRecords().Count == oldRecords, "零时长不保存并保持录入窗口");
            Id<TextBox>(d, "study-hours").Text = "1"; Id<TextBox>(d, "study-minutes").Text = "30";
            Id<SnapSelector>(d, "study-date-selector").SelectedIndex = 2;
            Id<DatePicker>(d, "study-record-date").SelectedDate = DateTime.Today.AddDays(-2);
            Id<TextBox>(d, "study-record-chapter").Text = "第3章 · 完成复习";
            Save(d, "study-manual.png"); Id<Button>(d, "study-record-save").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        });
        Check(data.GetStudyRecords().Count == oldRecords + 1 && data.GetStudyRecords().Any(r => r.Seconds == 5400 && r.Date == DateOnly.FromDateTime(DateTime.Today.AddDays(-2)) && r.Method == StudyMethod.Manual), "直接录入1小时30分钟与补录日期正确保存");
        Id<Button>(main, "study-records-tab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); main.UpdateLayout();
        Check(Id<DataGrid>(main, "study-records").IsVisible && Id<DataGrid>(main, "study-records").Items.Count == oldRecords + 1, "同页查看计时和手动录入记录");
        Save(main, "study-records.png");
        Form("study-add-course", d =>
        {
            Check(!All<TextBox>(d).Any(t => AutomationProperties.GetAutomationId(t) == "course-subject"), "新增课程只保留一个课程名称输入"); Save(d, "study-course-single-name.png");
            Id<TextBox>(d, "course-name").Text = "编译原理"; Id<TextBox>(d, "course-chapter").Text = "第1章";
            Id<Button>(d, "course-save").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        });
        Check(data.GetCourses().Any(c => c.Name == "编译原理" && c.Chapter == "第1章"), "可以新增课程和学习位置");
        Id<Button>(main, "study-courses-tab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Id<TextBox>(main, "study-search").Text = "编译"; main.UpdateLayout();
        Check(Id<DataGrid>(main, "study-courses").Items.Count == 1, "课程搜索可用");
        Id<TextBox>(main, "study-search").Clear(); main.Width = 940; main.Height = 680; main.UpdateLayout(); Pump(150);
        var controls = new[] { Id<Button>(main, "study-start-pause"), Id<Button>(main, "study-finish"), Id<Button>(main, "study-add-duration"), Id<Button>(main, "mode-study") };
        Check(controls.All(b => b.TranslatePoint(new Point(b.ActualWidth, b.ActualHeight), main).X <= main.ActualWidth && b.TranslatePoint(new Point(), main).X >= 0), "最小窗口的模式/计时/录入按钮均在可见范围");
        Save(main, "study-minimum.png");
        var deleteEdges = All<Button>(page).Where(b => AutomationProperties.GetAutomationId(b) == "course-delete").Select(b => b.TranslatePoint(new Point(b.ActualWidth, 0), main).X).ToArray();
        Check(deleteEdges.All(x => x <= main.ActualWidth), $"最小窗口逐行删除入口完整可见 {main.ActualWidth}: {string.Join(',', deleteEdges)}");
        main.Width = 1100; main.Height = 760; main.UpdateLayout(); Pump(150);
        var targetCourse = data.GetCourses().First(c => c.Id == current); long targetSeconds = data.GetStudyStats().Courses[targetCourse.Id];
        Button CourseButton(string id, string course)
        {
            var table = Id<DataGrid>(main, "study-courses"); table.ScrollIntoView(table.Items.Cast<StudyPage.CourseRow>().Single(r => r.Model.Id == course)); main.UpdateLayout(); Pump(60);
            return All<Button>(page).Single(b => AutomationProperties.GetAutomationId(b) == id && b.DataContext is StudyPage.CourseRow r && r.Model.Id == course);
        }
        FormClick(CourseButton("course-edit", targetCourse.Id), d =>
        {
            Check(d.Title == "修改课程" && Id<TextBox>(d, "course-name").Text == targetCourse.Name, "单击课程名打开现有课程编辑");
            Id<TextBox>(d, "course-name").Text = "课程修改回归"; Id<TextBox>(d, "course-chapter").Text = "第4章 · 继续前进";
            Id<Button>(d, "course-save").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        });
        Check(data.GetCourses().Single(c => c.Id == targetCourse.Id).Name == "课程修改回归" && data.GetCourses().Single(c => c.Id == targetCourse.Id).Subject == targetCourse.Subject && data.GetStudyStats().Courses[targetCourse.Id] == targetSeconds, "课程改名保持ID、旧分类元数据与累计学习时长");
        var retained = data.GetStudyRecords().Where(r => r.CourseId != targetCourse.Id).ToArray(); int courseTotal = data.GetCourses().Count;
        FormClick(CourseButton("course-delete", targetCourse.Id), d => { Save(d, "study-delete.png"); Id<Button>(d, "course-delete-cancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); });
        Check(data.GetCourses().Count == courseTotal && data.GetStudyStats().Courses[targetCourse.Id] == targetSeconds, "取消删除不修改课程或学习记录");
        FormClick(CourseButton("course-delete", targetCourse.Id), d => Id<Button>(d, "course-delete-confirm").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
        Check(!data.GetCourses().Any(c => c.Id == targetCourse.Id) && !data.GetStudyRecords().Any(r => r.CourseId == targetCourse.Id) && data.GetStudyRecords().SequenceEqual(retained), "确认删除课程和所属记录，保留其他课程记录");
        Id<Button>(main, "study-records-tab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); main.UpdateLayout();
        var recordButton = All<Button>(page).First(b => AutomationProperties.GetAutomationId(b) == "study-record-edit");
        var record = ((StudyPage.RecordRow)recordButton.DataContext).Model; int recordCount = data.GetStudyRecords().Count;
        FormClick(recordButton, d => { Id<TextBox>(d, "study-record-chapter").Text = "单击记录修改"; Id<Button>(d, "study-record-save").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); });
        Check(data.GetStudyRecords().Single(r => r.Id == record.Id).Chapter == "单击记录修改" && data.GetStudyRecords().Count == recordCount, "单击学习记录编辑保持原ID且不新增条目");
        Id<Button>(main, "study-courses-tab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        main.SetStudyMode(false); main.UpdateLayout();
        var title = All<Button>(main).First(b => AutomationProperties.GetAutomationId(b) == "challenge-edit-title"); var challenge = ((MainWindow.ChallengeRow)title.DataContext).Model;
        FormClick(title, d => { Id<TextBox>(d, "challenge-title").Text = challenge.Title + " · 单击修改"; Id<Button>(d, "save-challenge").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); });
        Check(challenges.GetChallenges().Single(c => c.Id == challenge.Id).Title.EndsWith("单击修改") && challenges.GetChallenges().Count == challengeCount, "题目名称单击编辑保持原ID和题数");
        main.SetStudyMode(true); main.UpdateLayout(); Save(main, "study-interactions.png");
        var portions = new Dictionary<DateOnly, TimeSpan>();
        StudyTimer.AddSegment(portions, DateTime.Today.AddDays(-1).AddHours(23).AddMinutes(59).AddSeconds(30), TimeSpan.FromSeconds(90));
        Check(portions[DateOnly.FromDateTime(DateTime.Today.AddDays(-1))].TotalSeconds == 30 && portions[DateOnly.FromDateTime(DateTime.Today)].TotalSeconds == 60, "跨午夜计时按本地自然日拆分");
        Check(challenges.GetChallenges().Count == challengeCount, "课程操作不改刷题记录");
        orb.Close(); page.Dispose(); main.Hide();
    }
}
