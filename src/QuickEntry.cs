using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;

namespace OneZzz;

public sealed class ChallengeDialog : Window
{
    public int SavedCount { get; private set; }
    public event Action<int>? RecordsSaved;
    public ChallengeDialog(IChallengeStore store, Challenge original)
    {
        bool editing = store.GetChallenges().Any(c => c.Id == original.Id);
        Style = (Style)FindResource(typeof(Window)); Background = (System.Windows.Media.Brush)FindResource("NightBackground");
        Title = editing ? "编辑题目" : "记录题目"; Width = 650; Height = 790; MaxHeight = SystemParameters.WorkArea.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; DialogCaption.Dark(this);
        var frame = new DockPanel { Margin = new(24) }; Content = frame;
        var footer = new StackPanel { Margin = new(0, 12, 0, 0) }; DockPanel.SetDock(footer, Dock.Bottom); frame.Children.Add(footer);
        var result = new AchievementFlash { Margin = new(0, 0, 0, 10) }; footer.Children.Add(result);
        var buttons = new Grid(); buttons.ColumnDefinitions.Add(new()); buttons.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); footer.Children.Add(buttons);
        var keep = new Button { Content = "保存并继续", Style = (Style)FindResource("Primary"), IsDefault = !editing, Visibility = editing ? Visibility.Collapsed : Visibility.Visible };
        AutomationProperties.SetAutomationId(keep, "save-continue"); buttons.Children.Add(keep);
        var save = new Button { Content = editing ? "保存修改" : "保存并关闭", Style = (Style)FindResource("Secondary"), Margin = new(9, 0, 0, 0), IsDefault = editing };
        AutomationProperties.SetAutomationId(save, "save-challenge"); Grid.SetColumn(save, 1); buttons.Children.Add(save);
        var root = new StackPanel(); frame.Children.Add(new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        root.Children.Add(new TextBlock { Text = editing ? "修改这一次突破" : "选题型，填数量，就记好了", FontSize = 23, Margin = new(0, 0, 0, 6) });
        root.Children.Add(new TextBlock { Text = editing ? "修改后更新原记录，日期、状态与工具会保留。" : "默认今天 · 已完成 · 简单；题名自动生成，保存后可编辑。", FontSize = 11, Foreground = MainWindow.Brush("#8FA6C2"), Margin = new(0, 0, 0, 16) });
        void Field(string caption, UIElement control, StackPanel? parent = null)
        { parent ??= root; parent.Children.Add(new TextBlock { Text = caption, Foreground = MainWindow.Brush("#ABBED5"), FontSize = 11, Margin = new(0, 8, 0, 7) }); parent.Children.Add(control); }
        var group = new TextBox { Text = original.Group, ToolTip = "例如美亚杯；个人练习可留空" }; Field("比赛 / 题组 · 例如 美亚杯", group); AutomationProperties.SetAutomationId(group, "challenge-group");
        var recent = new WrapPanel { Margin = new(0, 6, 0, 0) }; root.Children.Add(recent);
        foreach (var name in store.GetChallenges().Select(c => c.Group).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(3))
        { var b = new Button { Content = name.Length > 18 ? name[..18] + "…" : name, ToolTip = name, Padding = new(9, 4, 9, 4), Margin = new(0, 0, 6, 0), FontSize = 10 }; b.Click += (_, _) => group.Text = name; recent.Children.Add(b); }
        var picker = new CategoryPicker(store, original.Direction, original.BranchId); root.Children.Add(picker);
        var count = new TextBox { Text = "1", IsEnabled = !editing, TextAlignment = TextAlignment.Center, FontSize = 20, Width = 100 };
        AutomationProperties.SetAutomationId(count, "batch-count");
        var counter = new StackPanel { Orientation = Orientation.Horizontal };
        void Step(string label, int delta) { var b = new Button { Content = label, Width = 40, Margin = new(0, 0, 8, 0), IsEnabled = !editing }; b.Click += (_, _) => { if (int.TryParse(count.Text, out int n)) count.Text = Math.Clamp(n + delta, 1, 500).ToString(); }; counter.Children.Add(b); }
        Step("−", -1); counter.Children.Add(count); Step("＋", 1); counter.Children.Add(new TextBlock { Text = "道题", Foreground = MainWindow.Brush("#9EB4CB"), Margin = new(8, 0, 0, 0) }); if (!editing) Field("这次完成几道？", counter);
        count.PreviewMouseWheel += (_, e) => { if (!editing && int.TryParse(count.Text, out int n)) count.Text = Math.Clamp(n + Math.Sign(e.Delta), 1, 500).ToString(); e.Handled = true; };
        var preview = new TextBlock { Foreground = MainWindow.Brush("#9CCFCF"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new(0, 12, 0, 8) }; root.Children.Add(preview);
        var titles = new TextBox { Text = original.Title, AcceptsReturn = true, Height = 80, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; AutomationProperties.SetAutomationId(titles, "challenge-title");
        var names = new StackPanel(); Field("每行一个题名 · 不填则自动编号", titles, names);
        root.Children.Add(new Expander { Header = "题名 / 粘贴清单（可选）", Content = names, IsExpanded = editing, Margin = new(0, 5, 0, 0), Foreground = MainWindow.Brush("#A1B6D0") });
        var advanced = new StackPanel(); var options = new Expander { Header = "难度、状态、工具等设置（可选）", Content = advanced, Foreground = MainWindow.Brush("#A1B6D0"), Margin = new(0, 5, 0, 0) };
        AutomationProperties.SetAutomationId(options, "entry-options"); root.Children.Add(options);
        var dateChoice = new SnapSelector(["今天", "昨天", "补录"], id: "date");
        var date = new DatePicker { Language = System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN"), SelectedDate = (original.CompletedOn ?? DateOnly.FromDateTime(DateTime.Today)).ToDateTime(TimeOnly.MinValue) };
        AutomationProperties.SetAutomationId(date, "completed-date");
        var dateArea = new StackPanel(); Field("完成日期  /  滚轮选择，补录打开日历", dateChoice, dateArea); dateArea.Children.Add(date);
        root.Children.Insert(root.Children.IndexOf(preview) + 1, dateArea);
        var today = DateOnly.FromDateTime(DateTime.Today); var originalDate = original.CompletedOn ?? today;
        dateChoice.SelectedIndex = originalDate == today ? 0 : originalDate == today.AddDays(-1) ? 1 : 2; date.Visibility = dateChoice.SelectedIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
        dateChoice.SelectionChanged += i => { if (i < 2) date.SelectedDate = today.AddDays(-i).ToDateTime(TimeOnly.MinValue); date.Visibility = i == 2 ? Visibility.Visible : Visibility.Collapsed; };
        date.SelectedDateChanged += (_, _) => { if (date.SelectedDate is DateTime d) dateChoice.SelectedIndex = d.Date == DateTime.Today ? 0 : d.Date == DateTime.Today.AddDays(-1) ? 1 : 2; };
        int dayWheel = 0;
        date.PreviewMouseWheel += (_, e) => { dayWheel += e.Delta; int steps = dayWheel / 120; dayWheel %= 120; if (date.SelectedDate is DateTime d && steps != 0) date.SelectedDate = d.AddDays(steps); e.Handled = true; };
        var levels = new SnapSelector(["★ 简单", "★★ 中等", "★★★ 困难"], original.Difficulty - 1, "difficulty"); Field("难度", levels, advanced);
        var status = new SnapSelector(["进行中", "已完成"], original.Solved ? 1 : 0, "status"); Field("状态", status, advanced);
        var tools = new ToolPicker(store, original.ToolIds); Field("使用工具 · 多题勾选按每题计1次", tools, advanced);
        var source = new TextBox { Text = original.Source }; Field("来源 · 可选", source, advanced);
        var link = new TextBox { Text = original.Link }; Field("题目链接 · 可选", link, advanced);
        var notes = new TextBox { Text = original.Notes, Height = 60, AcceptsReturn = true }; Field("笔记 · 可选", notes, advanced);
        void Preview()
        {
            int n = string.IsNullOrWhiteSpace(titles.Text) ? int.TryParse(count.Text, out int number) ? number : 0 : titles.Text.Split('\n').Count(t => !string.IsNullOrWhiteSpace(t));
            string path = BranchTree.Path(store.GetBranches(), picker.BranchId);
            preview.Text = $"{(string.IsNullOrWhiteSpace(group.Text) ? "个人练习" : group.Text.Trim())}  ›  {(path.Length == 0 ? picker.Direction : path)}  ·  {n} 道"; keep.Content = $"记下 {n} 道，继续录入";
        }
        picker.SelectionChanged += Preview; group.TextChanged += (_, _) => Preview(); count.TextChanged += (_, _) => Preview(); titles.TextChanged += (_, _) => Preview(); Preview();
        void Save(bool close)
        {
            try
            {
                bool solved = status.SelectedIndex == 1; if (solved && date.SelectedDate is null) throw new ArgumentException("请选择完成日期。");
                var template = original with { Direction = picker.Direction, BranchId = picker.BranchId, Group = group.Text.Trim(), Difficulty = levels.SelectedIndex + 1, Solved = solved, CompletedOn = solved ? DateOnly.FromDateTime(date.SelectedDate!.Value) : null, Source = source.Text.Trim(), Link = link.Text.Trim(), Notes = notes.Text.Trim(), ToolIds = tools.SelectedIds.ToList() };
                List<Challenge> items;
                if (editing) { if (string.IsNullOrWhiteSpace(titles.Text)) throw new ArgumentException("请填写题名。"); items = [template with { Title = titles.Text.Trim() }]; }
                else if (!string.IsNullOrWhiteSpace(titles.Text)) items = PrepareBatch(store, template, titles.Text.Split('\n'));
                else { if (!int.TryParse(count.Text, out int n) || n is < 1 or > 500) throw new ArgumentException("数量请输入1—500。"); items = PrepareNumbered(store, template, n); }
                int previousTotal = store.GetStats().Total;
                var saved = store.SaveChallenges(items); SavedCount += saved.Count; RecordsSaved?.Invoke(saved.Count);
                result.Foreground = (System.Windows.Media.Brush)FindResource("ModeAccent");
                int total = store.GetStats().Total;
                if (editing) result.Text = "题目修改已保存。";
                else result.Show($"＋{saved.Count} 道已记下 · {(template.Group.Length == 0 ? "个人练习" : template.Group)} · 累计攻克 {total} 道", total >= MainWindow.NextChallengeMilestone(previousTotal));
                if (close) { DialogResult = true; return; }
                titles.Clear(); count.Focus(); count.SelectAll(); Preview();
            }
            catch (Exception ex) { result.Foreground = MainWindow.Brush("#F49DBA"); result.Text = ex.Message; }
        }
        keep.Click += (_, _) => Save(false); save.Click += (_, _) => Save(true);
        Loaded += (_, _) => { if (editing) titles.Focus(); else if (group.Text.Length == 0) group.Focus(); else { count.Focus(); count.SelectAll(); } };
    }
    internal static List<Challenge> PrepareBatch(IChallengeStore store, Challenge template, IEnumerable<string> titles)
    {
        var names = titles.Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(501).ToList();
        if (names.Count is < 1 or > 500) throw new ArgumentException("每批请输入1—500道题。");
        var created = DateTime.Now;
        var items = names.Select((t, i) => template with { Id = Guid.NewGuid().ToString("N"), Title = t, CreatedAt = created.AddTicks(i) }).Where(c => !store.HasDuplicate(c)).ToList();
        if (items.Count == 0) throw new ArgumentException("这些题已记录，无需重复添加。"); return items;
    }
    internal static List<Challenge> PrepareNumbered(IChallengeStore store, Challenge template, int count)
    {
        if (count is < 1 or > 500) throw new ArgumentException("每批请输入1—500道题。");
        string type = store.GetBranches().FirstOrDefault(b => b.Id == template.BranchId)?.Name ?? template.Direction; string prefix = type + " · 第";
        int next = store.GetChallenges().Where(c => c.Direction == template.Direction && c.Group.Equals(template.Group, StringComparison.OrdinalIgnoreCase) && c.Source.Equals(template.Source, StringComparison.OrdinalIgnoreCase))
            .Select(c => c.Title.StartsWith(prefix, StringComparison.Ordinal) && c.Title.EndsWith('题') && int.TryParse(c.Title[prefix.Length..^1], out int n) ? n : 0).DefaultIfEmpty().Max();
        if (next > int.MaxValue - count) throw new ArgumentException("题号已达上限，请新建题组。");
        var created = DateTime.Now;
        return Enumerable.Range(next + 1, count).Select((n, i) => template with { Id = Guid.NewGuid().ToString("N"), Title = $"{prefix}{n}题", CreatedAt = created.AddTicks(i) }).ToList();
    }
}
