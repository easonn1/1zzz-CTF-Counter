using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace OneZzz;

// 标签和滑轨使用同一组选项；原生 Slider 提供拖动、吸附和键盘操作。
public sealed class SnapSelector : Grid
{
    readonly UniformGrid labels = new();
    readonly Slider slider = new() { Minimum = 0, TickFrequency = 1, IsSnapToTickEnabled = true,
        IsMoveToPointEnabled = true, SmallChange = 1, LargeChange = 1, Height = 38 };
    string[] options = [];
    int index, wheel;
    bool updating;
    public event Action<int>? SelectionChanged;
    public int SelectedIndex { get => index; set => slider.Value = Math.Clamp(value, 0, options.Length - 1); }

    public SnapSelector(IEnumerable<string> items, int selected = 0, string id = "selection")
    {
        Background = System.Windows.Media.Brushes.Transparent;
        RowDefinitions.Add(new() { Height = GridLength.Auto }); RowDefinitions.Add(new() { Height = GridLength.Auto });
        Children.Add(labels); SetRow(slider, 1); Children.Add(slider);
        AutomationProperties.SetAutomationId(this, id + "-selector");
        AutomationProperties.SetAutomationId(slider, id + "-slider");
        AutomationProperties.SetName(slider, id);
        slider.ValueChanged += (_, _) =>
        {
            if (updating) return;
            int next = (int)Math.Round(slider.Value);
            if (Math.Abs(slider.Value - next) > 0.001) { slider.Value = next; return; }
            if (next == index) return;
            index = next; UpdateLabels(); UpdateTrack(true); SelectionChanged?.Invoke(index);
        };
        PreviewMouseWheel += (_, e) =>
        {
            wheel += e.Delta; int steps = wheel / 120; wheel %= 120;
            if (steps != 0) SelectedIndex -= steps;
            e.Handled = true;
        };
        SizeChanged += (_, _) => AlignTrack();
        slider.SizeChanged += (_, _) => UpdateTrack(false);
        Loaded += (_, _) => UpdateTrack(false);
        slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => UpdateTrack(false)));
        SetOptions(items, selected);
    }

    public void SetOptions(IEnumerable<string> items, int selected = 0)
    {
        var values = items.ToArray();
        if (values.Length == 0) throw new ArgumentException("选择器至少需要一个选项。");
        updating = true; options = values; labels.Columns = values.Length; labels.Children.Clear();
        slider.Maximum = values.Length - 1; slider.IsEnabled = values.Length > 1;
        index = Math.Clamp(selected, 0, values.Length - 1); slider.Value = index;
        for (int i = 0; i < values.Length; i++)
        {
            int at = i;
            var button = new Button { Content = new TextBlock { Text = values[i], TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center }, Background = System.Windows.Media.Brushes.Transparent,
                BorderThickness = new(0), Padding = new(3, 5, 3, 5), FontSize = 11, ToolTip = values[i] };
            button.Click += (_, _) => SelectedIndex = at; labels.Children.Add(button);
        }
        updating = false; UpdateLabels(); AlignTrack(); UpdateTrack(false);
    }
    void UpdateLabels()
    {
        for (int i = 0; i < labels.Children.Count; i++) ((Button)labels.Children[i]).SetResourceReference(Control.ForegroundProperty, i == index ? "ModeSelectedText" : "ModeMuted");
        slider.ToolTip = options[index];
    }
    void AlignTrack()
    {
        double inset = Math.Max(0, ActualWidth / options.Length / 2 - 16);
        slider.Margin = new(inset, 0, inset, 0);
    }
    void UpdateTrack(bool animate)
    {
        if (slider.Template?.FindName("PART_Track", slider) is not Track track ||
            slider.Template.FindName("PART_Knob", slider) is not Border knob ||
            slider.Template.FindName("PART_Fill", slider) is not Border fill ||
            slider.Template.FindName("PART_Stops", slider) is not Canvas stops) return;
        double travel = Math.Max(0, slider.ActualWidth - 32);
        double at = options.Length < 2 ? 0 : travel * index / (options.Length - 1);
        var shift = (TranslateTransform)knob.RenderTransform;
        if (shift.IsFrozen) { shift = shift.Clone(); knob.RenderTransform = shift; }
        bool smooth = animate && IsLoaded && SystemParameters.ClientAreaAnimation && !track.Thumb.IsDragging;
        double fromX = shift.X, fromWidth = fill.Width;
        shift.BeginAnimation(TranslateTransform.XProperty, null); shift.X = at;
        fill.BeginAnimation(WidthProperty, null); fill.Width = at + 16;
        if (smooth)
        {
            var duration = TimeSpan.FromMilliseconds(150);
            shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(fromX, at, duration) { FillBehavior = FillBehavior.Stop, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            fill.BeginAnimation(WidthProperty, new DoubleAnimation(fromWidth, at + 16, duration) { FillBehavior = FillBehavior.Stop, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
        stops.Children.Clear();
        for (int i = 0; i < options.Length; i++)
        {
            var dot = new Ellipse { Width = 4, Height = 4, Fill = MainWindow.Brush(i <= index ? "#93C8ED" : "#657389") };
            dot.SetResourceReference(Shape.FillProperty, i <= index ? "ModeAccent" : "ModeMuted");
            Canvas.SetLeft(dot, 14 + (options.Length < 2 ? 0 : travel * i / (options.Length - 1)));
            Canvas.SetTop(dot, (slider.ActualHeight - 4) / 2); stops.Children.Add(dot);
        }
    }
}
