using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace OneZzz;

public class StudyForm : Window
{
    protected readonly StackPanel Root = new() { Margin = new(24) };
    protected readonly TextBlock Error = new() { Foreground = MainWindow.Brush("#F2AAC1"), TextWrapping = TextWrapping.Wrap, Margin = new(0, 12, 0, 0) };
    protected StudyForm(string title, int height)
    {
        Title = title; Width = 490; Height = height; MaxHeight = SystemParameters.WorkArea.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize;
        ModeColors.Apply(this, true); Style = (Style)FindResource(typeof(Window)); SetResourceReference(BackgroundProperty, "NightBackground"); DialogCaption.Dark(this);
        Content = new ScrollViewer { Content = Root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Root.AddHandler(TextBox.TextChangedEvent, new TextChangedEventHandler((_, _) => Error.Text = ""));
        Root.Children.Add(new TextBlock { Text = title, FontSize = 23, Margin = new(0, 0, 0, 8) });
    }
    protected static void Field(StackPanel root, string caption, UIElement value)
    {
        root.Children.Add(new TextBlock { Text = caption, FontSize = 11, Foreground = MainWindow.Brush("#A4B8CF"), Margin = new(0, 10, 0, 7) }); root.Children.Add(value);
    }
    protected void SaveButton(string label, string id, Action action)
    {
        Root.Children.Add(Error);
        var b = new Button { Content = label, Style = (Style)FindResource("Primary"), Margin = new(0, 14, 0, 0), IsDefault = true };
        AutomationProperties.SetAutomationId(b, id); Root.Children.Add(b);
        b.Click += (_, _) => { try { action(); DialogResult = true; } catch (ArgumentException ex) { Error.Text = ex.Message; } };
    }
}

public sealed class CourseDialog : StudyForm
{
    public string? SavedId { get; private set; }
    public CourseDialog(IStudyStore store, Course course) : base(store.GetCourses().Any(c => c.Id == course.Id) ? "修改课程" : "准备一门想学的课程", 420)
    {
        Root.Children.Add(new TextBlock { Text = "只填一个名字，左侧就能直接选择这门课程。", FontSize = 11, Foreground = MainWindow.Brush("#87A3BC") });
        var name = new TextBox { Text = course.Name }; AutomationProperties.SetAutomationId(name, "course-name"); Field(Root, "课程名称 *", name);
        var chapter = new TextBox { Text = course.Chapter }; AutomationProperties.SetAutomationId(chapter, "course-chapter"); Field(Root, "学到哪里 · 可选", chapter);
        var notes = new TextBox { Text = course.Notes, Height = 60, AcceptsReturn = true }; Root.Children.Add(new Expander { Header = "课程备注（可选）", Content = notes, Foreground = MainWindow.Brush("#91A9C2"), Margin = new(0, 10, 0, 0) });
        SaveButton("保存课程", "course-save", () =>
        {
            if (!name.Text.Trim().Equals(course.Name.Trim(), StringComparison.OrdinalIgnoreCase) && store.GetCourses().Any(c => c.Id != course.Id && c.Name.Equals(name.Text.Trim(), StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("已有同名课程，可以直接从左侧选择。 ");
            SavedId = store.SaveCourse(course with { Name = name.Text, Chapter = chapter.Text, Notes = notes.Text }).Id;
        });
        Loaded += (_, _) => name.Focus();
    }
}

public sealed class CourseDeleteDialog : StudyForm
{
    public CourseDeleteDialog(string name, int records, long seconds) : base("删除这门课程？", 310)
    {
        Root.Children.Add(new TextBlock { Text = name, FontSize = 17, TextWrapping = TextWrapping.Wrap, Margin = new(0, 10, 0, 12) });
        Root.Children.Add(new TextBlock { Text = records == 0 ? "这门课程还没有学习记录。" : $"将同时删除 {records} 条学习记录，共 {StudyPage.Duration(seconds)}。", TextWrapping = TextWrapping.Wrap, Foreground = MainWindow.Brush("#A4B8CF") });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 24, 0, 0) }; Root.Children.Add(actions);
        var cancel = new Button { Content = "保留课程", IsCancel = true, Style = (Style)FindResource("Secondary"), Margin = new(0, 0, 10, 0) };
        AutomationProperties.SetAutomationId(cancel, "course-delete-cancel"); cancel.Click += (_, _) => DialogResult = false; actions.Children.Add(cancel);
        var confirm = new Button { Content = records == 0 ? "删除课程" : "删除课程与记录", Foreground = MainWindow.Brush("#E0ABBE") };
        AutomationProperties.SetAutomationId(confirm, "course-delete-confirm"); confirm.Click += (_, _) => DialogResult = true; actions.Children.Add(confirm);
    }
}

public sealed class StudyRecordDialog : StudyForm
{
    public StudyRecordDialog(IStudyStore store, StudyRecord original) : base(store.GetStudyRecords().Any(r => r.Id == original.Id) ? "修改学习记录" : "记下一段学习", 710)
    {
        Root.Children.Add(new TextBlock { Text = "选课程、填时长，即可保存。", FontSize = 11, Foreground = MainWindow.Brush("#87A3BC") });
        var courses = store.GetCourses();
        var picker = new ComboBox { ItemsSource = courses.Select(c => courses.Count(other => other.Name.Equals(c.Name, StringComparison.OrdinalIgnoreCase)) > 1 ? $"{c.Name}（{c.Subject}）" : c.Name).ToList(), SelectedIndex = Math.Max(0, courses.ToList().FindIndex(c => c.Id == original.CourseId)) };
        AutomationProperties.SetAutomationId(picker, "study-record-course"); Field(Root, "课程", picker);
        var dateChoice = new SnapSelector(["今天", "昨天", "补录"], id: "study-date"); Field(Root, "学习日期 · 滚轮选择", dateChoice);
        var date = new DatePicker { SelectedDate = original.Date.ToDateTime(TimeOnly.MinValue), Language = System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN") };
        AutomationProperties.SetAutomationId(date, "study-record-date"); Root.Children.Add(date);
        var today = DateOnly.FromDateTime(DateTime.Today); dateChoice.SelectedIndex = original.Date == today ? 0 : original.Date == today.AddDays(-1) ? 1 : 2;
        date.Visibility = dateChoice.SelectedIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
        dateChoice.SelectionChanged += i => { if (i < 2) date.SelectedDate = today.AddDays(-i).ToDateTime(TimeOnly.MinValue); date.Visibility = i == 2 ? Visibility.Visible : Visibility.Collapsed; };
        var hours = new TextBox { Text = (original.Seconds / 3600).ToString(), Width = 76, TextAlignment = TextAlignment.Center, FontSize = 22 };
        var minutes = new TextBox { Text = (original.Seconds == 0 ? 30 : original.Seconds % 3600 / 60).ToString(), Width = 90, TextAlignment = TextAlignment.Center, FontSize = 22 };
        AutomationProperties.SetAutomationId(hours, "study-hours"); AutomationProperties.SetAutomationId(minutes, "study-minutes");
        var duration = new StackPanel { Orientation = Orientation.Horizontal }; duration.Children.Add(hours); duration.Children.Add(new TextBlock { Text = "小时", Margin = new(9, 0, 18, 0), Foreground = MainWindow.Brush("#91ABC3") }); duration.Children.Add(minutes); duration.Children.Add(new TextBlock { Text = "分钟", Margin = new(9, 0, 0, 0), Foreground = MainWindow.Brush("#91ABC3") }); Field(Root, "这次学了多久？", duration);
        int wheel = 0; duration.PreviewMouseWheel += (_, e) => { wheel += e.Delta; int steps = wheel / 120; wheel %= 120; if (int.TryParse(hours.Text, out int h) && int.TryParse(minutes.Text, out int m)) { int total = (int)Math.Clamp(h * 60L + m + steps * 5L, 0, 1440); hours.Text = (total / 60).ToString(); minutes.Text = (total % 60).ToString(); } e.Handled = true; };
        long secondsRemainder = original.Seconds % 60;
        var presets = new WrapPanel { Margin = new(0, 9, 0, 0) }; Root.Children.Add(presets);
        foreach (int n in new[] { 15, 30, 60, 90, 120 })
        {
            var b = new Button { Content = n < 60 ? $"{n}分钟" : n % 60 == 0 ? $"{n / 60}小时" : "1.5小时", Margin = new(0, 0, 7, 0), Padding = new(10, 6, 10, 6), FontSize = 11 };
            b.Click += (_, _) => { hours.Text = (n / 60).ToString(); minutes.Text = (n % 60).ToString(); secondsRemainder = 0; }; presets.Children.Add(b);
        }
        Root.Children.Add(new TextBlock { Text = secondsRemainder > 0 ? $"原记录剩余的 {secondsRemainder} 秒会保留；快捷时长可重新设定。" : "滚轮每格调整5分钟，也可以直接输入。", FontSize = 10, Foreground = MainWindow.Brush("#718EA6"), Margin = new(0, 8, 0, 0) });
        var chapter = new TextBox { Text = original.Chapter }; AutomationProperties.SetAutomationId(chapter, "study-record-chapter"); Field(Root, "学到哪里 · 可选", chapter);
        var notes = new TextBox { Text = original.Notes, AcceptsReturn = true, Height = 60 }; Root.Children.Add(new Expander { Header = "随手记（可选）", Content = notes, Foreground = MainWindow.Brush("#91A9C2"), Margin = new(0, 10, 0, 0) });
        SaveButton("记下这段学习", "study-record-save", () =>
        {
            if (picker.SelectedIndex < 0 || date.SelectedDate is null) throw new ArgumentException("请选择课程和日期。");
            if (!int.TryParse(hours.Text, out int h) || !int.TryParse(minutes.Text, out int m) || h is < 0 or > 24 || m is < 0 or > 59) throw new ArgumentException("小时请输入0—24，分钟请输入0—59。");
            long seconds = h * 3600L + m * 60L + secondsRemainder; if (seconds is < 1 or > 86400) throw new ArgumentException("请填写大于0、不超过24小时的时长。");
            store.SaveStudyRecords([original with { CourseId = courses[picker.SelectedIndex].Id, Date = DateOnly.FromDateTime(date.SelectedDate.Value), Seconds = seconds, Chapter = chapter.Text, Notes = notes.Text }]);
        });
        Loaded += (_, _) => { minutes.Focus(); minutes.SelectAll(); };
    }
}
