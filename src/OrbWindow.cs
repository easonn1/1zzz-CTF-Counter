using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace OneZzz;

public sealed class OrbWindow : Window
{
    const double IdleSize = 68, ActiveWidth = 210;
    readonly string settingsPath;
    Point pressed;
    bool moved, tucked, positioning;
    int dock, motion;
    Rect dockArea;
    Point dockAnchor;
    readonly Grid surface;
    readonly Border handle;
    readonly Rectangle photo;
    readonly TextBlock modeLabel, courseLabel, timeLabel;
    readonly StackPanel details;
    readonly Button pause;
    readonly ColumnDefinition controls;
    readonly MenuItem pauseItem, finishItem;
    StudyPage? studyPage;
    bool active, studyMode;
    readonly DispatcherTimer activityClock = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly DispatcherTimer hideDelay = new() { Interval = TimeSpan.FromMilliseconds(800) };
    public Action? ToggleRequested { get; set; }
    public Action? ChangeIconRequested { get; set; }
    public bool IsClockRefreshing => activityClock.IsEnabled;
    public bool IsTucked => tucked;
    public double ExpandedWidth => active ? ActiveWidth : IdleSize;

    public OrbWindow(string? positionPath = null)
    {
        settingsPath = positionPath ?? System.IO.Path.Combine(DataHome.Root, "preview-position.json");
        Title = "1zzz · 悬浮球"; Width = Height = IdleSize; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false;
        FontFamily = new("Microsoft YaHei UI"); SetResourceReference(ForegroundProperty, "ModeText");
        ModeColors.Apply(this, false);
        ToolTip = "单击展开或收起 · 靠近屏幕四边自动收起，悬停展开";
        var root = new Grid { Cursor = Cursors.Hand }; Content = root;
        surface = new Grid { Margin = new(5), SnapsToDevicePixels = true };
        surface.ColumnDefinitions.Add(new()); surface.ColumnDefinitions.Add(new() { Width = new(0) });
        controls = new() { Width = new(0) }; surface.ColumnDefinitions.Add(controls);
        var card = new Border { Child = surface, CornerRadius = new(17), BorderThickness = new(1), Margin = new(3) };
        card.SetResourceReference(Border.BackgroundProperty, "ModeCard"); card.SetResourceReference(Border.BorderBrushProperty, "ModeGlassLine");
        var button = new Button { Content = card, Style = (Style)FindResource("OrbButton") };
        System.Windows.Automation.AutomationProperties.SetAutomationId(button, "orb-toggle");
        System.Windows.Automation.AutomationProperties.SetName(button, "展开或收起控制面板");
        root.Children.Add(button);
        photo = new Rectangle { Width = 38, Height = 38 };
        photo.SetResourceReference(Shape.FillProperty, "BadgeImage");
        RenderOptions.SetBitmapScalingMode(photo, BitmapScalingMode.HighQuality);
        var identity = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        identity.Children.Add(photo);
        modeLabel = new TextBlock { Text = "CTF", FontSize = 9, HorizontalAlignment = HorizontalAlignment.Center };
        modeLabel.SetResourceReference(TextBlock.ForegroundProperty, "ModeAccent"); identity.Children.Add(modeLabel); surface.Children.Add(identity);
        details = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(3, 0, 3, 0), Visibility = Visibility.Collapsed }; Grid.SetColumn(details, 1); surface.Children.Add(details);
        courseLabel = new TextBlock { FontSize = 10, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new(0, 0, 0, 2) };
        System.Windows.Automation.AutomationProperties.SetAutomationId(courseLabel, "orb-course");
        courseLabel.SetResourceReference(TextBlock.ForegroundProperty, "ModeSoftText"); details.Children.Add(courseLabel);
        timeLabel = new TextBlock { FontSize = 20, FontFamily = new("Consolas") };
        System.Windows.Automation.AutomationProperties.SetAutomationId(timeLabel, "orb-time");
        timeLabel.SetResourceReference(TextBlock.ForegroundProperty, "ModeAccentSoft"); details.Children.Add(timeLabel);
        pause = new Button { Content = "Ⅱ", Width = 27, Height = 28, Padding = new(0), FontSize = 13, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 12, 0), Visibility = Visibility.Collapsed, Style = (Style)FindResource("Secondary") };
        System.Windows.Automation.AutomationProperties.SetAutomationId(pause, "orb-pause"); root.Children.Add(pause);
        pause.Click += (_, e) => { studyPage?.ToggleStudyTimer(); e.Handled = true; };
        handle = new Border { Width = 6, Height = 36, CornerRadius = new(3), Background = MainWindow.Brush("#8293A9"), Margin = new(4), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        root.Children.Add(handle);
        var menu = new ContextMenu();
        MenuItem Item(string title, Action action) { var item = new MenuItem { Header = title }; item.Click += (_, _) => action(); menu.Items.Add(item); return item; }
        Item("展开 / 收起", () => ToggleRequested?.Invoke());
        pauseItem = Item("暂停学习", () => studyPage?.ToggleStudyTimer()); finishItem = Item("结束本次学习", () => studyPage?.EndStudyTimer());
        pauseItem.Visibility = finishItem.Visibility = Visibility.Collapsed;
        Item("记录题目", () => ((App)Application.Current).ShowAdd());
        Item("导出与备份", () => ((App)Application.Current).ShowExport());
        Item("更换图标…", () => ChangeIconRequested?.Invoke());
        Item("隐藏悬浮球（从托盘恢复）", Hide);
        Item("退出", () => Application.Current.Shutdown());
        ContextMenu = menu;
        button.Click += (_, _) => { if (!moved) ToggleRequested?.Invoke(); };
        button.PreviewMouseLeftButtonDown += (_, e) =>
        {
            Reveal(false);
            motion++;
            var at = new Point(Left, Top);
            BeginAnimation(LeftProperty, null); BeginAnimation(TopProperty, null);
            Left = at.X; Top = at.Y;
            pressed = PointToScreen(e.GetPosition(this)); moved = false;
        };
        button.PreviewMouseMove += (_, e) =>
        {
            if (moved || !button.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
            var now = PointToScreen(e.GetPosition(this));
            var delta = now - pressed; var dpi = VisualTreeHelper.GetDpi(this);
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance * dpi.DpiScaleX &&
                Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance * dpi.DpiScaleY) return;
            moved = true; dock = 0; hideDelay.Stop(); button.ReleaseMouseCapture();
            try { DragMove(); } catch (InvalidOperationException) when (Mouse.LeftButton != MouseButtonState.Pressed) { }
            AlignDock();
            SavePosition();
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, new Action(() => moved = false));
            if (dock != 0 && !IsMouseOver) hideDelay.Start();
            e.Handled = true;
        };
        MouseEnter += (_, _) => Reveal();
        MouseLeave += (_, _) => { if (!tucked && !moved && !IsMouseCaptureWithin) hideDelay.Start(); };
        LocationChanged += (_, _) => { if (IsLoaded && !positioning && !moved && !tucked && !IsMouseCaptureWithin) { hideDelay.Stop(); hideDelay.Start(); } };
        hideDelay.Tick += (_, _) =>
        {
            hideDelay.Stop();
            if (tucked || moved || IsMouseOver || IsMouseCaptureWithin || ContextMenu?.IsOpen == true) return;
            AlignDock(); hideDelay.Stop(); if (dock == 0) return;
            tucked = true; surface.Opacity = 0; handle.Visibility = Visibility.Visible;
            card.Opacity = 0; pause.Visibility = Visibility.Collapsed; activityClock.Stop();
            bool vertical = Math.Abs(dock) == 2;
            handle.Width = vertical ? 36 : 6; handle.Height = vertical ? 6 : 36;
            handle.HorizontalAlignment = vertical ? HorizontalAlignment.Center : dock < 0 ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            handle.VerticalAlignment = vertical ? dock < 0 ? VerticalAlignment.Bottom : VerticalAlignment.Top : VerticalAlignment.Center;
            MoveTo(DockBounds(dockArea, dockAnchor, ExpandedWidth, dock, true));
        };
        Left = SystemParameters.WorkArea.Right - 110; Top = SystemParameters.WorkArea.Bottom - 140;
        try { if (System.IO.File.Exists(settingsPath)) { var p = JsonSerializer.Deserialize<double[]>(System.IO.File.ReadAllText(settingsPath)); if (p is { Length: 2 } && p.All(double.IsFinite)) { Left = p[0]; Top = p[1]; } } } catch (Exception ex) when (ex is System.IO.IOException or JsonException or UnauthorizedAccessException) { }
        Loaded += (_, _) => { AlignDock(); if (dock != 0) hideDelay.Start(); };
        activityClock.Tick += (_, _) => UpdateActivity();
        IsVisibleChanged += (_, _) => UpdateActivity();
        Closed += (_, _) => { hideDelay.Stop(); activityClock.Stop(); if (studyPage is not null) studyPage.TimerStateChanged -= UpdateActivity; };
        // 窄入口隐藏卡片背景，恢复时随同内容显示。
        handle.IsVisibleChanged += (_, _) => card.Opacity = tucked ? 0 : 1;
    }
    public void SetMode(bool study) { studyMode = study; ModeColors.Apply(this, study); UpdateActivity(); }
    public void BindStudy(StudyPage page)
    {
        if (studyPage is not null) studyPage.TimerStateChanged -= UpdateActivity;
        studyPage = page; page.TimerStateChanged += UpdateActivity; UpdateActivity();
    }
    void UpdateActivity()
    {
        var state = studyPage?.Activity;
        bool next = state?.Active == true;
        if (active != next)
        {
            active = next; photo.Width = photo.Height = active ? 30 : 38;
            surface.ColumnDefinitions[0].Width = active ? new(46) : new(1, GridUnitType.Star);
            surface.ColumnDefinitions[1].Width = active ? new(1, GridUnitType.Star) : new(0);
            details.Visibility = active ? Visibility.Visible : Visibility.Collapsed; controls.Width = new(active ? 31 : 0);
            if (!tucked) { Width = ExpandedWidth; if (IsLoaded) { if (dock != 0) MoveTo(DockBounds(dockArea, dockAnchor, ExpandedWidth, dock, false), false); else Clamp(); } }
        }
        pause.Visibility = active && !tucked ? Visibility.Visible : Visibility.Collapsed;
        modeLabel.Text = active ? state!.Running ? "计时" : "暂停" : studyMode ? "学习" : "CTF";
        pauseItem.Visibility = finishItem.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        if (state is not null && active)
        {
            courseLabel.Text = state.Course; courseLabel.ToolTip = state.Course;
            timeLabel.Text = $"{state.Seconds / 3600:00}:{state.Seconds % 3600 / 60:00}:{state.Seconds % 60:00}";
            pause.Content = state.Running ? "Ⅱ" : "▶"; pause.ToolTip = state.Running ? "暂停学习" : "继续学习";
            pauseItem.Header = pause.ToolTip; System.Windows.Automation.AutomationProperties.SetName(pause, pause.ToolTip.ToString());
            ToolTip = $"{state.Course} · {(state.Running ? "正在学习" : "已暂停")}\n单击展开或收起 · 右键可结束学习";
        }
        else ToolTip = "单击展开或收起 · 靠近屏幕四边自动收起，悬停展开";
        if (state?.Running == true && IsVisible && !tucked) activityClock.Start(); else activityClock.Stop();
    }
    internal static int DetectEdge(Rect area, Rect window) => window.Left <= area.Left + 24 ? -1 : window.Right >= area.Right - 24 ? 1 : window.Top <= area.Top + 24 ? -2 : window.Bottom >= area.Bottom - 24 ? 2 : 0;
    internal static Rect DockBounds(Rect area, Point anchor, double expandedWidth, int side, bool hidden)
    {
        double width = hidden && Math.Abs(side) == 1 ? 14 : expandedWidth, height = hidden && Math.Abs(side) == 2 ? 14 : IdleSize;
        double left = side == -1 ? area.Left : side == 1 ? area.Right - width : Math.Clamp(anchor.X, area.Left, Math.Max(area.Left, area.Right - width));
        double top = side == -2 ? area.Top : side == 2 ? area.Bottom - height : Math.Clamp(anchor.Y, area.Top, Math.Max(area.Top, area.Bottom - height));
        return new(left, top, width, height);
    }
    void AlignDock()
    {
        Clamp(); dockArea = WorkingArea(); dockAnchor = new(Left, Top);
        dock = DetectEdge(dockArea, new Rect(Left, Top, ExpandedWidth, IdleSize));
        if (dock != 0) MoveTo(DockBounds(dockArea, dockAnchor, ExpandedWidth, dock, false));
    }
    Rect WorkingArea()
    {
        var target = PresentationSource.FromVisual(this)?.CompositionTarget;
        if (target is null) return SystemParameters.WorkArea;
        var center = PointToScreen(new Point(Width / 2, Height / 2));
        var a = Forms.Screen.FromPoint(new System.Drawing.Point((int)center.X, (int)center.Y)).WorkingArea;
        var matrix = target.TransformFromDevice;
        return new Rect(matrix.Transform(new Point(a.Left, a.Top)), matrix.Transform(new Point(a.Right, a.Bottom)));
    }
    void Reveal(bool animated = true)
    {
        hideDelay.Stop();
        if (!tucked) return;
        tucked = false; Width = ExpandedWidth; Height = IdleSize; surface.Opacity = 1; handle.Visibility = Visibility.Collapsed; UpdateActivity();
        MoveTo(DockBounds(dockArea, dockAnchor, ExpandedWidth, dock, false), animated);
    }
    void MoveTo(Rect target, bool animated = true)
    {
        int current = ++motion;
        positioning = true;
        try
        {
            var from = new Point(Left, Top); BeginAnimation(LeftProperty, null); BeginAnimation(TopProperty, null);
            Width = target.Width; Height = target.Height; Left = target.Left; Top = target.Top;
            if (animated && SystemParameters.ClientAreaAnimation)
            {
                void Slide(DependencyProperty property, double start, double end)
                {
                    if (Math.Abs(start - end) <= 0.1) return;
                    var slide = new DoubleAnimation(start, end, TimeSpan.FromMilliseconds(170)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                    // 原生窗口可能在动画中写回取整后的坐标，结束时按目标重新落位。
                    slide.Completed += (_, _) =>
                    {
                        if (current != motion) return;
                        SetValue(property, end);
                        BeginAnimation(property, null);
                    };
                    BeginAnimation(property, slide);
                }
                Slide(LeftProperty, from.X, target.Left);
                Slide(TopProperty, from.Y, target.Top);
            }
        }
        finally { positioning = false; }
    }
    void Clamp()
    {
        var area = WorkingArea();
        Left = Math.Clamp(Left, area.Left, Math.Max(area.Left, area.Right - Width));
        Top = Math.Clamp(Top, area.Top, Math.Max(area.Top, area.Bottom - Height));
    }
    void SavePosition()
    {
        try { var bounds = dock == 0 ? new Rect(Left, Top, ExpandedWidth, IdleSize) : DockBounds(dockArea, dockAnchor, ExpandedWidth, dock, false); System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(settingsPath)!); System.IO.File.WriteAllText(settingsPath, JsonSerializer.Serialize(new[] { bounds.Left, bounds.Top })); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { ToolTip = "位置未保存，本次仍可正常使用。"; }
    }
}

public sealed record OrbActivity(string Course, long Seconds, bool Running, bool Active);
