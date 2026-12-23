using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Automation;

namespace OneZzz;

public partial class MainWindow : Window
{
    readonly IChallengeStore store;
    readonly UiPreferences preferences;
    string? direction;
    int navigationWheel;
    long? branchId;
    bool ready, hiding;
    public StudyPage? Study { get; }
    public bool IsStudyMode => StudyHost.Visibility == Visibility.Visible;
    public event Action? ModeChanged;
    public Action? CollapseRequested { get; set; }
    public Action? ChangeIconRequested { get; set; }
    void ChangeIcon(object sender, RoutedEventArgs e) => ChangeIconRequested?.Invoke();

    public MainWindow(IChallengeStore store, UiPreferences? preferences = null, IStudyStore? studyStore = null, string? recoveryPath = null)
    {
        this.store = store;
        this.preferences = preferences ?? new UiPreferences();
        InitializeComponent();
        BuildLabel.Text = $"1zzz / BUILD {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}";
        HistoryButton.IsEnabled = store is IHistoryStore;
        if (!HistoryButton.IsEnabled) HistoryButton.ToolTip = "演示模式不记录操作历史";
        MottoText.Text = this.preferences.Motto;
        if (store is DemoStore) { ModeLabel.Text = "演示数据 · 关闭不保存"; StatusText.Text = "●  演示题目关闭后不保存 · 座右铭自动保存"; }
        DialogCaption.Dark(this);
        DifficultyFilter.ItemsSource = new[] { "全部难度", "★ 简单", "★★ 中等", "★★★ 困难" };
        StatusFilter.ItemsSource = new[] { "全部状态", "已完成", "进行中" };
        DifficultyFilter.SelectedIndex = StatusFilter.SelectedIndex = 0;
        ready = true;
        MaxHeight = SystemParameters.WorkArea.Height;
        Height = Math.Min(Height, MaxHeight);
        Refresh();
        if (studyStore is not null)
        {
            Study = new StudyPage(studyStore, recoveryPath, this.preferences) { Motto = this.preferences.StudyMotto }; StudyHost.Content = Study; ModeSwitch.Visibility = Visibility.Visible;
            Study.EditMottoRequested += () => EditMotto(true);
            Study.ExportRequested += () => ExportPreview();
            Title = store is DemoStore ? "1zzz · 学习记录仪 · 演示" : "1zzz · 学习记录仪"; BrandCaption.Text = "学习记录仪"; ModeLabel.Text = store is DemoStore ? "演示 · 关闭不保存" : "本地档案 · 自动保存";
            Study.TimerStateChanged += () => { StudyModeButton.Content = Study.Timer.IsRunning ? "课程学习 · 计时中" : "课程学习"; };
            PreviewKeyDown += (_, e) => { if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is Key.D1 or Key.D2) { SetStudyMode(e.Key == Key.D2); e.Handled = true; } };
            SetStudyMode(true);
        }
        Closing += (_, e) => { e.Cancel = true; CollapseRequested?.Invoke(); };
        Activated += (_, _) => { Refresh(); Study?.Refresh(); };
    }

    public void SetStudyMode(bool study)
    {
        if (Study is null) return;
        ModeColors.Apply(this, study);
        // 保留两页的首次测量，避免原生DataGrid从未布局就折叠时部分列未绘出。
        CtfPage.Visibility = study ? Visibility.Hidden : Visibility.Visible; StudyHost.Visibility = study ? Visibility.Visible : Visibility.Hidden;
        StudyModeButton.SetResourceReference(Control.BackgroundProperty, study ? "ModeSelected" : "ModeInput"); CtfModeButton.SetResourceReference(Control.BackgroundProperty, study ? "ModeInput" : "ModeSelected");
        StatusText.Text = store is DemoStore ? "● 演示数据关闭清空 · 正式题库未连接" : "";
        JourneyText.Visibility = study ? Visibility.Collapsed : Visibility.Visible;
        ModeChanged?.Invoke();
    }
    void ShowCtfMode(object sender, RoutedEventArgs e) => SetStudyMode(false);
    void ShowStudyMode(object sender, RoutedEventArgs e) => SetStudyMode(true);

    void ShowHistory(object sender, RoutedEventArgs e)
    {
        if (store is not IHistoryStore history) return;
        new HistoryWindow(history, IsStudyMode, () => Study?.HistoryUndoBlockReason,
            () => { Refresh(); Study?.Refresh(); StatusText.Text = "已撤销，记录与统计已同步更新。"; }) { Owner = this }.ShowDialog();
    }

    ChallengeFilter CurrentFilter => new(direction, branchId, SearchBox.Text,
        DifficultyFilter.SelectedIndex <= 0 ? null : DifficultyFilter.SelectedIndex,
        StatusFilter.SelectedIndex == 0 ? null : StatusFilter.SelectedIndex == 1);

    public void Refresh()
    {
        var s = store.GetStats();
        TotalCount.Text = s.Total.ToString(); TodayCount.Text = s.Today.ToString();
        MonthCount.Text = s.Month.ToString(); PendingCount.Text = s.InProgress.ToString();
        var all = store.GetChallenges();
        var today = DateOnly.FromDateTime(DateTime.Today); var monday = WeekActivity.Start(today);
        var uses = store.GetToolUses().Where(u => u.UsedOn >= monday && u.UsedOn <= today).ToList();
        var solved = all.Where(c => c.Solved && c.CompletedOn >= monday && c.CompletedOn <= today).ToList();
        var days = solved.Select(c => c.CompletedOn!.Value).Concat(uses.Select(u => u.UsedOn)).Distinct()
            .ToDictionary(d => d, d => $"完成 {solved.Count(c => c.CompletedOn == d)} 题 · 实践 {uses.Where(u => u.UsedOn == d).Select(u => u.ToolId).Distinct().Count()} 种工具");
        Weekly.Update(today, days, $"{s.Week} 题 · {uses.Select(u => u.ToolId).Distinct().Count()} 种工具");
        var target = NextChallengeMilestone(s.Total);
        string rank = s.Total == 0 ? "蓄势待发" : s.Total < 10 ? "初露锋芒" : s.Total < 25 ? "渐入佳境" : s.Total < 50 ? "稳步突破" : s.Total < 100 ? "独当一面" : s.Total < 200 ? "百题淬炼" : s.Total < 500 ? "持续精进" : "千锤百炼";
        MilestoneText.Text = $"{rank} · {target} 道";
        MilestoneHint.Text = $"再攻克 {target - s.Total} 道\n点亮下一站";
        MilestoneProgress.Maximum = target; MilestoneProgress.Value = s.Total;
        ProgressLabel.Text = $"{s.Total} / {target}";
        JourneyText.Text = $"已探索 {s.Directions.Count(d => d.Value > 0)} / 5 个方向   ·   ★ {s.Difficulties.GetValueOrDefault(1)}   ★★ {s.Difficulties.GetValueOrDefault(2)}   ★★★ {s.Difficulties.GetValueOrDefault(3)}";
        Navigation.Children.Clear();
        var branchList = store.GetBranches();
        AddNavigation("全部题目", s.Total, all.Count, null, null, direction is null);
        for (int i = 0; i < Tracks.All.Length; i++)
        {
            var track = Tracks.All[i];
            AddNavigation($"{i + 1:00}   {track}", s.Directions.GetValueOrDefault(track), all.Count(c => c.Direction == track), track, null, direction == track);
        }
        CategoryNavigation.Children.Clear();
        if (direction is not null)
        {
            var picker = new CategoryPicker(store, direction, branchId, false);
            picker.SelectionChanged += () => { branchId = picker.BranchId; Refresh(); };
            CategoryNavigation.Children.Add(picker);
        }
        var branches = branchList.ToDictionary(b => b.Id, b => BranchTree.Path(branchList, b.Id));
        var rows = store.GetChallenges(CurrentFilter).Select(c => new ChallengeRow(c, branches)).ToList();
        ChallengeTable.ItemsSource = rows;
        EmptyHint.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SearchHint.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        BranchHint.Text = direction is null ? "全部方向" : direction + (branchId is null ? "" : " › " + BranchTree.Path(branchList, branchId));
        ContextCount.Text = $"已攻克 {rows.Count(r => r.Model.Solved)} 道";
        ListSummary.Text = $"{direction ?? "全部方向"}  /  {rows.Count} 道题目 · 已完成 {rows.Count(r => r.Model.Solved)} 道";
    }

    void AddNavigation(string label, int solved, int count, string? track, long? branch, bool selected, int depth = 0)
    {
        var panel = new DockPanel();
        var number = new TextBlock { Text = $"{solved}/{count}", FontSize = depth == 0 ? 13 : 11, FontWeight = FontWeights.SemiBold, Margin = new(6, 0, 0, 0) };
        number.SetResourceReference(TextBlock.ForegroundProperty, selected ? "ModeAccent" : "ModeMuted");
        DockPanel.SetDock(number, Dock.Right); panel.Children.Add(number);
        var caption = new TextBlock { Text = label, FontSize = depth == 0 ? 12 : 11, TextTrimming = TextTrimming.CharacterEllipsis };
        caption.SetResourceReference(TextBlock.ForegroundProperty, selected ? "ModeSelectedText" : "ModeSoftText"); panel.Children.Add(caption);
        var button = new Button { Content = panel, ToolTip = label, HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new(Math.Min(depth, 3) * 9, 0, 0, 6), Padding = new(9, 9, 9, 9), Height = depth == 0 ? 43 : 36 };
        button.SetResourceReference(Control.BackgroundProperty, selected ? "ModeSelected" : "ModeSurface"); button.SetResourceReference(Control.BorderBrushProperty, selected ? "ModeSelectedLine" : "ModeLine");
        AutomationProperties.SetAutomationId(button, branch is long id ? $"branch-{id}" : $"direction-{track ?? "all"}");
        button.Click += (_, _) =>
        {
            direction = track; branchId = branch; Refresh();
        };
        Navigation.Children.Add(button);
    }
    void DirectionWheel(object sender, MouseWheelEventArgs e)
    {
        navigationWheel += e.Delta; int steps = navigationWheel / 120; navigationWheel %= 120;
        if (steps != 0)
        {
            int at = direction is null ? 0 : Array.IndexOf(Tracks.All, direction) + 1;
            int next = Math.Clamp(at - steps, 0, Tracks.All.Length);
            if (at != next) { direction = next == 0 ? null : Tracks.All[next - 1]; branchId = null; Refresh(); }
        }
        e.Handled = true;
    }
    public void AddChallenge(object? sender = null, RoutedEventArgs? e = null) => OpenEntry();
    void OpenEntry()
    {
        var dialog = new ChallengeDialog(store, new() { Direction = direction ?? "Misc", BranchId = branchId, Solved = true, CompletedOn = DateOnly.FromDateTime(DateTime.Today) }) { Owner = this };
        int previousTotal = store.GetStats().Total;
        dialog.RecordsSaved += n =>
        {
            Refresh(); StatusText.Text = $"＋{n} 道记好了！累计攻克 {TotalCount.Text} 道。";
            int total = store.GetStats().Total;
            bool reached = total >= NextChallengeMilestone(previousTotal);
            SolveFeedback.Show(total > previousTotal ? reached ? $"✦ {total} 道 · 新里程碑" : $"＋{total - previousTotal} 道 · 新的积累" : "题目已记下，继续加油", reached);
            if (total > previousTotal) AchievementFlash.Pulse(TotalCount, MilestoneProgress, previousTotal);
            previousTotal = total;
        };
        dialog.ShowDialog();
    }
    void ShowTools(object sender, RoutedEventArgs e) { new ToolsWindow(store) { Owner = this }.ShowDialog(); Refresh(); }
    void EditChallenge(object sender, RoutedEventArgs e)
    {
        if (ChallengeTable.SelectedItem is not ChallengeRow row) return;
        if (e is MouseButtonEventArgs mouse && mouse.OriginalSource is DependencyObject source && FindHeader(source)) return;
        if (new ChallengeDialog(store, row.Model) { Owner = this }.ShowDialog() == true) Refresh();
    }
    void EditTitle(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ChallengeRow row }) { ChallengeTable.SelectedItem = row; EditChallenge(sender, e); }
    }
    static bool FindHeader(DependencyObject child)
    {
        while (child != null) { if (child is System.Windows.Controls.Primitives.DataGridColumnHeader) return true; child = VisualTreeHelper.GetParent(child); }
        return false;
    }
    void FilterChanged(object sender, RoutedEventArgs e) { if (ready) Refresh(); }
    void SelectionChanged(object sender, SelectionChangedEventArgs e) => DeleteButton.IsEnabled = ChallengeTable.SelectedItem is ChallengeRow;
    void DeleteChallenge(object sender, RoutedEventArgs e)
    {
        if (ChallengeTable.SelectedItem is not ChallengeRow row) return;
        if (MessageBox.Show(this, $"删除题目「{row.Title}」及其关联工具使用记录？", "确认删除", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        store.DeleteChallenge(row.Model.Id); Refresh();
    }
    void DragHeader(object sender, MouseButtonEventArgs e) { if (e.ChangedButton == MouseButton.Left) DragMove(); }
    void TogglePin(object sender, RoutedEventArgs e) { Topmost = !Topmost; PinButton.Content = Topmost ? "置顶：开" : "置顶：关"; PinButton.SetResourceReference(Control.BorderBrushProperty, Topmost ? "ModeAccent" : "ModeGlassLine"); }
    void EditMotto(object sender, RoutedEventArgs e) => EditMotto(false);
    void EditMotto(bool study)
    {
        var dialog = new Window { Title = "写下自己的座右铭", Width = 420, Height = 290, ResizeMode = ResizeMode.NoResize,
            Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner, Style = (Style)FindResource(typeof(Window)), Background = (Brush)FindResource("NightBackground") };
        ModeColors.Apply(dialog, study); dialog.SetResourceReference(BackgroundProperty, "NightBackground"); DialogCaption.Dark(dialog);
        var root = new StackPanel { Margin = new(24) }; dialog.Content = root;
        root.Children.Add(new TextBlock { Text = "让这句话，陪你突破", FontSize = 20, Margin = new(0, 0, 0, 7) });
        root.Children.Add(new TextBlock { Text = "1—40 字 · 保存在本机，重新打开依然保留", FontSize = 11, Foreground = Brush("#8DA2BC"), Margin = new(0, 0, 0, 16) });
        var input = new TextBox { Text = study ? preferences.StudyMotto : preferences.Motto, MaxLength = 40, Height = 44 };
        AutomationProperties.SetAutomationId(input, "motto-input"); root.Children.Add(input);
        var error = new TextBlock { Foreground = Brush("#F49DBA"), TextWrapping = TextWrapping.Wrap, Margin = new(0, 8, 0, 8) }; root.Children.Add(error);
        var save = new Button { Content = "保存座右铭", Style = (Style)FindResource("Primary"), IsDefault = true };
        AutomationProperties.SetAutomationId(save, "save-motto"); root.Children.Add(save);
        save.Click += (_, _) => { try { if (study) { preferences.SaveStudyMotto(input.Text); Study!.Motto = preferences.StudyMotto; } else { preferences.SaveMotto(input.Text); MottoText.Text = preferences.Motto; } dialog.DialogResult = true; } catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException) { error.Text = ex.Message; } };
        dialog.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
        dialog.ShowDialog();
    }
    void CollapseToOrb(object sender, RoutedEventArgs e) => CollapseRequested?.Invoke();
    void RoundSurface(object sender, SizeChangedEventArgs e)
    {
        var element = (FrameworkElement)sender;
        var radius = ReferenceEquals(element, RootSurface) ? 15 : 11;
        element.Clip = new RectangleGeometry(new Rect(new Point(), e.NewSize), radius, radius);
    }
    public void ShowAnimated()
    {
        hiding = false;
        BeginAnimation(OpacityProperty, null); Opacity = 1;
        Show(); WindowState = WindowState.Normal; if (ShowActivated) Activate();
        if (!SystemParameters.ClientAreaAnimation) return;
        BeginAnimation(OpacityProperty, new DoubleAnimation(0.3, 1, TimeSpan.FromMilliseconds(190)));
        var slide = new TranslateTransform(); RootSurface.RenderTransform = slide;
        slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(13, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }
    public void HideAnimated()
    {
        if (!IsVisible || hiding) return;
        if (!SystemParameters.ClientAreaAnimation) { Hide(); return; }
        hiding = true;
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(110));
        fade.Completed += (_, _) => { if (hiding) { Hide(); BeginAnimation(OpacityProperty, null); Opacity = 1; hiding = false; } };
        BeginAnimation(OpacityProperty, fade);
    }
    public void ToggleAnimated() { if (IsVisible && !hiding) HideAnimated(); else ShowAnimated(); }
    public void ExportPreview(object? sender = null, RoutedEventArgs? e = null)
    {
        var dialog = new Window { Title = "导出与恢复", Width = 450, Height = 330, Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner, Style = (Style)FindResource(typeof(Window)), ResizeMode = ResizeMode.NoResize };
        DialogCaption.Dark(dialog); var root = new StackPanel { Margin = new(24) }; dialog.Content = root;
        root.Children.Add(new TextBlock { Text = "把积累带走", FontSize = 22, Margin = new(0, 0, 0, 14) });
        void Action(string label, Action action)
        {
            var b = new Button { Content = label, Margin = new(0, 0, 0, 10) }; root.Children.Add(b);
            b.Click += (_, _) => { try { action(); } catch (Exception ex) { MessageBox.Show(dialog, ex.Message, "操作未完成"); } };
        }
        void Export(bool json)
        {
            if (json && Study?.Timer.HasSession == true) throw new ArgumentException("请先结束本次学习，再备份全部记录。");
            var file = new Microsoft.Win32.SaveFileDialog { Filter = json ? "完整备份 (*.json)|*.json" : "记录表格 (*.csv)|*.csv", FileName = $"1zzz-{(IsStudyMode ? "学习" : "刷题")}-{DateTime.Today:yyyyMMdd}" };
            if (file.ShowDialog(dialog) != true) return;
            if (json) store.ExportJson(file.FileName);
            else if (IsStudyMode && store is SqliteStore local) local.ExportStudyCsv(file.FileName);
            else store.ExportCsv(file.FileName, CurrentFilter);
            StatusText.Text = "●  已导出至 " + file.FileName; dialog.Close();
        }
        Action(IsStudyMode ? "导出全部课程学习记录 CSV" : "导出当前筛选的题目 CSV", () => Export(false));
        Action("备份全部刷题、课程与工具记录 JSON", () => Export(true));
        Action("从 JSON 恢复（覆盖当前库）", () =>
        {
            if (Study?.Timer.HasSession == true) throw new ArgumentException("请先结束本次学习，再恢复备份。");
            var file = new Microsoft.Win32.OpenFileDialog { Filter = "完整备份 (*.json)|*.json" }; if (file.ShowDialog(dialog) != true) return;
            var backup = store.ReadBackup(file.FileName);
            if (MessageBox.Show(dialog, $"将用备份中的 {backup.Challenges.Count} 道题、{backup.Tools.Count} 个工具、{backup.Courses.Count} 门课程和 {backup.StudyRecords.Count} 条学习记录替换当前库。\n旧备份不含课程时，当前课程及学习记录也会被清空。\n恢复前自动备份当前数据库，是否继续？", "确认恢复", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            var previous = store.RestoreBackup(backup); Refresh(); Study?.Refresh(); StatusText.Text = "●  恢复完成；原数据库备份于 " + previous; dialog.Close();
        });
        dialog.ShowDialog();
    }

    void ManageBranches(object sender, RoutedEventArgs e)
    {
        var dialog = new BranchDialog(store, direction ?? "Pwn") { Owner = this };
        dialog.ShowDialog(); Refresh();
    }
    internal static SolidColorBrush Brush(string color) => new((Color)ColorConverter.ConvertFromString(color));
    internal static int NextChallengeMilestone(int total) => total < 500 ? new[] { 1, 5, 10, 20, 30, 50, 100, 200, 500 }.First(n => n > total) : (total / 500 + 1) * 500;

    public sealed class ChallengeRow(Challenge c, Dictionary<long, string> branches)
    {
        public Challenge Model => c;
        public string Title => c.Title;
        public string Source => string.Join(" · ", new[] { c.Group, c.Source }.Where(s => !string.IsNullOrWhiteSpace(s))) is string text && text.Length > 0 ? text : "个人练习";
        public string Category => $"{c.Direction} · {(c.BranchId is long id ? branches.GetValueOrDefault(id, "未分类") : "未分类")}";
        public string Stars => new('★', c.Difficulty);
        public string Status => c.Solved ? "● 已完成" : "◌ 进行中";
        public string StatusColor => c.Solved ? "#6BD4BB" : "#E3BA81";
        public string StatusBackground => c.Solved ? "#142D2B" : "#30291F";
        public string Date => c.CompletedOn?.ToString("yyyy-MM-dd") ?? "—";
    }
}
