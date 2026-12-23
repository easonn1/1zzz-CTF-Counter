using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;

namespace OneZzz;

public sealed class ToolsWindow : Window
{
    readonly IChallengeStore store;
    readonly TextBox search = new();
    readonly ComboBox category = new(), state = new();
    readonly DataGrid table = new();
    readonly TextBlock summary = new(), detail = new(), error = new();
    readonly TextBlock practiceTotal = new() { FontSize = 32, FontWeight = FontWeights.Bold, Foreground = MainWindow.Brush("#B7EEE4") }, collection = new(), selectedTitle = new() { FontSize = 16, FontWeight = FontWeights.SemiBold }, practiceHint = new();
    readonly ProgressBar practiceBar = new();
    readonly AchievementFlash feedback = new();
    readonly ListBox history = new() { Height = 94, DisplayMemberPath = "Label" };
    bool refreshing;

    public ToolsWindow(IChallengeStore store)
    {
        this.store = store;
        practiceTotal.SetResourceReference(TextBlock.ForegroundProperty, "ModeAccentSoft");
        Title = "1zzz · 工具学习"; Width = 1040; Height = 850; MinWidth = 880; MinHeight = 740; MaxHeight = SystemParameters.WorkArea.Height;
        Height = Math.Min(Height, MaxHeight); WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Style = (Style)FindResource(typeof(Window)); Background = (System.Windows.Media.Brush)FindResource("NightBackground"); DialogCaption.Dark(this);
        var root = new Grid { Margin = new(24) }; Content = root;
        foreach (var h in new[] { GridLength.Auto, GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto }) root.RowDefinitions.Add(new() { Height = h });
        var heading = new DockPanel { Margin = new(0, 0, 0, 15) }; root.Children.Add(heading);
        var add = new Button { Content = "＋ 添加工具", Style = (Style)FindResource("Primary") }; DockPanel.SetDock(add, Dock.Right); heading.Children.Add(add);
        AutomationProperties.SetAutomationId(add, "add-tool"); add.Click += (_, _) => Edit(new());
        heading.Children.Add(new TextBlock { Text = "工具学习 / 让每一次实践留下痕迹", FontSize = 22 });
        var achievements = new StackPanel { Margin = new(0, 0, 0, 14) }; Grid.SetRow(achievements, 1); root.Children.Add(achievements);
        summary.Foreground = MainWindow.Brush("#8EB8CE"); summary.Margin = new(0, 0, 0, 10); achievements.Children.Add(summary);
        var cards = new Grid(); cards.ColumnDefinitions.Add(new() { Width = new(0.8, GridUnitType.Star) }); cards.ColumnDefinitions.Add(new() { Width = new(1.4, GridUnitType.Star) }); achievements.Children.Add(cards);
        StackPanel Card(int column)
        {
            var panel = new StackPanel(); var border = new Border { CornerRadius = new(13), Padding = new(16, 12, 16, 12), BorderThickness = new(1), Margin = new(column == 0 ? 0 : 10, 0, 0, 0), Child = panel };
            border.SetResourceReference(Border.BorderBrushProperty, "ModeLine"); border.SetResourceReference(Border.BackgroundProperty, column == 0 ? "ModeCard" : "ModeSurface");
            Grid.SetColumn(border, column); cards.Children.Add(border); return panel;
        }
        var totalCard = Card(0); totalCard.Children.Add(new TextBlock { Text = "累计工具实践", FontSize = 11, Foreground = MainWindow.Brush("#9EB8C8") }); totalCard.Children.Add(practiceTotal); collection.FontSize = 11; collection.Foreground = MainWindow.Brush("#9FB3CC"); totalCard.Children.Add(collection);
        AutomationProperties.SetAutomationId(practiceTotal, "tool-practice-total");
        var selectedCard = Card(1); selectedCard.Children.Add(selectedTitle); selectedTitle.TextTrimming = TextTrimming.CharacterEllipsis;
        collection.SetResourceReference(TextBlock.ForegroundProperty, "ModeSoftText");
        AutomationProperties.SetAutomationId(selectedTitle, "tool-achievement-title");
        practiceHint.FontSize = 11; practiceHint.Foreground = MainWindow.Brush("#96B8C7"); practiceHint.Margin = new(0, 6, 0, 9); selectedCard.Children.Add(practiceHint);
        practiceHint.SetResourceReference(TextBlock.ForegroundProperty, "ModeSoftText"); summary.SetResourceReference(TextBlock.ForegroundProperty, "ModeSoftText");
        practiceBar.Style = (Style)FindResource("QuietProgress"); selectedCard.Children.Add(practiceBar); AutomationProperties.SetAutomationId(practiceBar, "tool-practice-progress");
        feedback.Margin = new(0, 8, 0, 0); selectedCard.Children.Add(feedback); AutomationProperties.SetAutomationId(feedback, "tool-achievement-feedback");
        var filters = new Grid { Margin = new(0, 0, 0, 12) }; Grid.SetRow(filters, 2); root.Children.Add(filters);
        filters.ColumnDefinitions.Add(new()); filters.ColumnDefinitions.Add(new() { Width = new(150) }); filters.ColumnDefinitions.Add(new() { Width = new(140) });
        filters.Children.Add(search); search.Margin = new(0, 0, 10, 0); search.ToolTip = "搜索工具名称、分类或用途"; AutomationProperties.SetAutomationId(search, "tool-search");
        Grid.SetColumn(category, 1); category.Margin = new(0, 0, 10, 0); filters.Children.Add(category);
        Grid.SetColumn(state, 2); state.ItemsSource = new[] { "全部进度", "未学习", "学习中", "已掌握" }; state.SelectedIndex = 0; filters.Children.Add(state);
        search.TextChanged += (_, _) => Refresh(); category.SelectionChanged += (_, _) => Refresh(); state.SelectionChanged += (_, _) => Refresh();
        Grid.SetRow(table, 3); root.Children.Add(table); AutomationProperties.SetAutomationId(table, "tools-table");
        foreach (var c in new[] { ("工具", "Name", 170d), ("分类", "Category", 90d) })
            table.Columns.Add(new DataGridTextColumn { Header = c.Item1, Binding = new System.Windows.Data.Binding(c.Item2), Width = c.Item3 });
        table.Columns.Add(new DataGridTemplateColumn { Header = "学习进度", Width = 120, CellTemplate = (DataTemplate)System.Windows.Markup.XamlReader.Parse("<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><StackPanel VerticalAlignment='Center' Margin='0,0,12,0'><TextBlock Text='{Binding Progress}' FontSize='11' Margin='0,0,0,7'/><ProgressBar Value='{Binding Model.Progress}' Style='{DynamicResource QuietProgress}'/></StackPanel></DataTemplate>") });
        foreach (var c in new[] { ("使用次数", "Uses", 80d), ("实践阶段", "Familiarity", 100d), ("最近使用", "LastUsed", 105d) }) table.Columns.Add(new DataGridTextColumn { Header = c.Item1, Binding = new System.Windows.Data.Binding(c.Item2), Width = c.Item3 });
        table.Columns.Add(new DataGridTextColumn { Header = "用途", Binding = new System.Windows.Data.Binding("Purpose"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        table.RowHeight = 48; table.SelectionChanged += (_, _) => SelectTool(); table.MouseDoubleClick += (_, _) => { if (table.SelectedItem is ToolRow row) Edit(row.Model); };
        var info = new StackPanel { Margin = new(0, 12, 0, 0) }; Grid.SetRow(info, 4); root.Children.Add(info);
        detail.TextWrapping = TextWrapping.Wrap; detail.Foreground = MainWindow.Brush("#9EB1CC"); detail.FontSize = 11; detail.MaxHeight = 50; info.Children.Add(detail);
        history.Margin = new(0, 8, 0, 8); history.Background = MainWindow.Brush("#111A29"); history.Foreground = MainWindow.Brush("#ACBED8"); info.Children.Add(history);
        history.SetResourceReference(Control.BackgroundProperty, "ModeInput");
        var actions = new WrapPanel(); info.Children.Add(actions);
        void Action(string text, string id, Action action)
        {
            var b = new Button { Content = text, Margin = new(0, 0, 8, 0), Style = (Style)FindResource("Secondary") }; actions.Children.Add(b); AutomationProperties.SetAutomationId(b, id);
            b.Click += (_, _) => { try { error.Text = ""; action(); } catch (Exception ex) { error.Text = ex.Message; } };
        }
        Action("记录一次使用", "log-tool-use", () => { if (table.SelectedItem is ToolRow row) LogUse(row.Model); });
        Action("编辑 / 学习进度", "edit-tool", () => { if (table.SelectedItem is ToolRow row) Edit(row.Model); });
        Action("移除选中的使用记录", "delete-tool-use", () =>
        {
            if (history.SelectedItem is not UseRow row) throw new ArgumentException("请先选中下面的一条使用记录。");
            if (MessageBox.Show(this, "移除这次使用记录？关联题目的工具勾选也会同步取消。", "确认移除", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            store.DeleteToolUse(row.Model.Id); Refresh();
        });
        Action("导出工具 CSV", "export-tools", () => { var file = new Microsoft.Win32.SaveFileDialog { Filter = "工具学习表 (*.csv)|*.csv", FileName = "1zzz工具学习" }; if (file.ShowDialog(this) == true) { store.ExportToolsCsv(file.FileName); error.Text = "已导出至 " + file.FileName; } });
        Grid.SetRow(error, 5); error.TextWrapping = TextWrapping.Wrap; error.Foreground = MainWindow.Brush("#C5A2CE"); error.Margin = new(0, 10, 0, 0); error.FontSize = 10; root.Children.Add(error);
        Refresh();
    }

    void Refresh()
    {
        if (refreshing) return; refreshing = true;
        try
        {
            string? selected = (table.SelectedItem as ToolRow)?.Model.Id; string? selectedCategory = category.SelectedItem as string;
            var all = store.GetTools(); var categories = new[] { "全部分类" }.Concat(all.Select(t => t.Category).Distinct().Order()).ToList();
            category.ItemsSource = categories; category.SelectedItem = selectedCategory is not null && categories.Contains(selectedCategory) ? selectedCategory : "全部分类";
            var uses = store.GetToolUses().GroupBy(u => u.ToolId).ToDictionary(g => g.Key, g => g.ToList());
            practiceTotal.Text = $"{uses.Values.Sum(u => u.Count)} 次";
            collection.Text = $"已点亮 {uses.Count} 个工具 · 掌握 {all.Count(t => t.Progress == 100)} 个";
            summary.Text = $"收藏 {all.Count} 个工具    未学习 {all.Count(t => t.Progress == 0)}    学习中 {all.Count(t => t.Progress is > 0 and < 100)}    已掌握 {all.Count(t => t.Progress == 100)}    实践 {uses.Values.Sum(u => u.Count)} 次";
            var rows = store.GetTools(search.Text).Where(t => (category.SelectedIndex == 0 || t.Category == (string)category.SelectedItem) &&
                (state.SelectedIndex == 0 || state.SelectedIndex == 1 && t.Progress == 0 || state.SelectedIndex == 2 && t.Progress is > 0 and < 100 || state.SelectedIndex == 3 && t.Progress == 100))
                .Select(t => new ToolRow(t, uses.GetValueOrDefault(t.Id, []))).ToList();
            table.ItemsSource = rows; table.SelectedItem = rows.FirstOrDefault(r => r.Model.Id == selected) ?? rows.FirstOrDefault(); SelectTool();
        }
        finally { refreshing = false; }
    }

    void SelectTool()
    {
        if (table.SelectedItem is not ToolRow row) { detail.Text = "没有匹配的工具，可以调整筛选或添加一个学习目标。"; selectedTitle.Text = "选择一个工具，点亮下一次实践"; practiceHint.Text = ""; practiceBar.Value = 0; feedback.Text = ""; history.ItemsSource = null; return; }
        selectedTitle.Text = $"✦ {row.Name} · {row.Familiarity}";
        practiceHint.Text = $"累计 {row.Uses} 次 · 再实践 {row.NextMilestone - row.Uses} 次，{row.NextLabel}";
        practiceBar.Maximum = row.NextMilestone; practiceBar.Value = row.Uses;
        feedback.Text = $"学习进度 {row.Model.Progress}% · 实践越多，积累越深";
        detail.Text = string.Join("  ·  ", new[] { row.Model.Purpose, row.Model.Reference }.Where(s => !string.IsNullOrWhiteSpace(s)));
        var challenges = store.GetChallenges().ToDictionary(c => c.Id, c => c.Title);
        history.ItemsSource = store.GetToolUses(row.Model.Id).OrderByDescending(u => u.UsedOn).Select(u => new UseRow(u, $"{u.UsedOn:yyyy-MM-dd} · {(u.ChallengeId is string id ? challenges.GetValueOrDefault(id, "题目练习") : "自主练习")} · {u.Notes}")).ToList();
    }

    Window Form(string title, int height, out StackPanel root)
    {
        var dialog = new Window { Title = title, Width = 480, Height = height, MaxHeight = SystemParameters.WorkArea.Height, Owner = this, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, Style = (Style)FindResource(typeof(Window)), Background = (System.Windows.Media.Brush)FindResource("NightBackground") };
        DialogCaption.Dark(dialog); root = new() { Margin = new(24) }; dialog.Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; return dialog;
    }
    static void Field(StackPanel root, string text, UIElement control)
    {
        root.Children.Add(new TextBlock { Text = text, Foreground = MainWindow.Brush("#9CB0CB"), FontSize = 11, Margin = new(0, 9, 0, 7) }); root.Children.Add(control);
    }
    void Edit(ToolEntry tool)
    {
        var dialog = Form("工具与学习进度", 670, out var root);
        var name = new TextBox { Text = tool.Name }; AutomationProperties.SetAutomationId(name, "tool-name"); Field(root, "工具名称 *", name);
        var category = new TextBox { Text = tool.Category }; Field(root, "分类 · 如 Misc、取证、Web，可自行输入", category);
        var purpose = new TextBox { Text = tool.Purpose }; Field(root, "用途 / 想学会什么", purpose);
        var progress = new TextBox { Text = tool.Progress.ToString() }; AutomationProperties.SetAutomationId(progress, "tool-progress"); Field(root, "学习进度 · 0—100（0未学习，100已掌握）", progress);
        var presets = new WrapPanel { Margin = new(0, 7, 0, 0) }; root.Children.Add(presets);
        foreach (int n in new[] { 0, 25, 50, 75, 100 }) { var b = new Button { Content = $"{n}%", Margin = new(0, 0, 7, 0), Padding = new(9, 5, 9, 5) }; b.Click += (_, _) => progress.Text = n.ToString(); presets.Children.Add(b); }
        var reference = new TextBox { Text = tool.Reference }; Field(root, "资料章节 / 链接", reference);
        var notes = new TextBox { Text = tool.Notes, AcceptsReturn = true, Height = 72 }; Field(root, "学习笔记", notes);
        var message = new TextBlock { Foreground = MainWindow.Brush("#EEADC5"), TextWrapping = TextWrapping.Wrap, Margin = new(0, 10, 0, 0) }; root.Children.Add(message);
        var save = new Button { Content = "保存工具与进度", Style = (Style)FindResource("Primary"), Margin = new(0, 10, 0, 0), IsDefault = true }; root.Children.Add(save); AutomationProperties.SetAutomationId(save, "save-tool");
        save.Click += (_, _) => { try { if (!int.TryParse(progress.Text, out int p)) throw new ArgumentException("进度请输入0—100的整数。"); store.SaveTool(tool with { Name = name.Text, Category = category.Text, Purpose = purpose.Text, Progress = p, Notes = notes.Text, Reference = reference.Text }); dialog.DialogResult = true; } catch (Exception ex) { message.Text = ex.Message; } };
        if (dialog.ShowDialog() == true) { Refresh(); feedback.Show(tool.Progress < 100 && progress.Text.Trim() == "100" ? "✦ 已掌握一个工具！" : "学习进度已更新", progress.Text.Trim() == "100"); }
    }
    void LogUse(ToolEntry tool)
    {
        int previous = store.GetToolUses(tool.Id).Count;
        var dialog = Form("记录一次使用 · " + tool.Name, 360, out var root);
        var date = new DatePicker { SelectedDate = DateTime.Today, Language = System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN") }; Field(root, "练习日期", date); AutomationProperties.SetAutomationId(date, "tool-use-date");
        var notes = new TextBox { AcceptsReturn = true, Height = 76 }; Field(root, "本次练习内容 / 学到了什么", notes);
        var message = new TextBlock { Foreground = MainWindow.Brush("#EEADC5"), TextWrapping = TextWrapping.Wrap }; root.Children.Add(message);
        var save = new Button { Content = "记录这次实践 · 使用次数 +1", Style = (Style)FindResource("Primary"), Margin = new(0, 12, 0, 0), IsDefault = true }; root.Children.Add(save); AutomationProperties.SetAutomationId(save, "save-tool-use");
        save.Click += (_, _) => { try { if (date.SelectedDate is not DateTime d) throw new ArgumentException("请选择日期。"); store.SaveToolUse(new() { ToolId = tool.Id, UsedOn = DateOnly.FromDateTime(d), Notes = notes.Text }); dialog.DialogResult = true; } catch (Exception ex) { message.Text = ex.Message; } };
        if (dialog.ShowDialog() == true)
        {
            Refresh(); int current = store.GetToolUses(tool.Id).Count;
            bool upgraded = new[] { 1, 5, 15, 30 }.Any(n => previous < n && current >= n);
            feedback.Show(upgraded ? $"✦ 阶段点亮 · 累计实践 {current} 次！" : $"＋1 次实践 · 累计 {current} 次", upgraded);
        }
    }

    public sealed class ToolRow(ToolEntry model, List<ToolUse> uses)
    {
        public ToolEntry Model => model;
        public string Name => model.Name;
        public string Category => model.Category;
        public string Purpose => model.Purpose;
        public string Progress => $"{model.Progress}% · {(model.Progress == 0 ? "未学" : model.Progress == 100 ? "掌握" : "学习中")}";
        public int Uses => uses.Count;
        public int NextMilestone => Uses < 1 ? 1 : Uses < 5 ? 5 : Uses < 15 ? 15 : Uses < 30 ? 30 : (Uses / 10 + 1) * 10;
        public string NextLabel => Uses < 1 ? "点亮首次实践" : Uses < 5 ? "进入常用阶段" : Uses < 15 ? "进入熟练阶段" : Uses < 30 ? "点亮持续积累" : $"达到 {NextMilestone} 次里程碑";
        public string Familiarity => Uses == 0 ? "未实践" : Uses < 5 ? "起步" : Uses < 15 ? "常用" : Uses < 30 ? "熟练" : "持续积累";
        public string LastUsed => uses.Count == 0 ? "—" : uses.Max(u => u.UsedOn).ToString("yyyy-MM-dd");
    }
    sealed record UseRow(ToolUse Model, string Label);
}
