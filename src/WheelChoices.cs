using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace OneZzz;

// 一格滚轮切一项；高精度滚轮累计足一格再切，边界不循环。
public sealed class WheelChoices : ScrollViewer
{
    readonly StackPanel items = new() { Orientation = Orientation.Horizontal };
    readonly List<(string Name, string Id, Action Select)> choices = [];
    int selected, wheel;
    public WheelChoices(string id)
    {
        Content = items; HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled; Focusable = true;
        Background = System.Windows.Media.Brushes.Transparent;
        AutomationProperties.SetAutomationId(this, id);
        PreviewMouseWheel += (_, e) => { wheel += e.Delta; int steps = wheel / 120; wheel %= 120; if (steps != 0) Move(-steps); e.Handled = true; };
        PreviewKeyDown += (_, e) => { if (e.Key is Key.Left or Key.Right) { Move(e.Key == Key.Left ? -1 : 1); e.Handled = true; } };
    }
    public void SetItems(IEnumerable<(string Name, string Id, Action Select)> values, int index)
    {
        choices.Clear(); choices.AddRange(values); selected = index; items.Children.Clear();
        for (int i = 0; i < choices.Count; i++)
        {
            int at = i; var value = choices[i];
            var button = new Button { Content = value.Name, FontSize = 11, Padding = new(12, 8, 12, 8), Margin = new(0, 0, 7, 0), ToolTip = value.Name + " · 滚轮左右切换" };
            button.SetResourceReference(Control.BackgroundProperty, i == index ? "ModeSelected" : "ModeSurface"); button.SetResourceReference(Control.BorderBrushProperty, i == index ? "ModeSelectedLine" : "ModeLine");
            AutomationProperties.SetAutomationId(button, value.Id); button.Click += (_, _) => Choose(at); items.Children.Add(button);
        }
        Loaded -= Reveal; Loaded += Reveal;
        if (IsLoaded) Reveal(this, new RoutedEventArgs());
    }
    void Reveal(object sender, RoutedEventArgs e)
    {
        Loaded -= Reveal;
        if (selected >= 0 && selected < items.Children.Count) ((FrameworkElement)items.Children[selected]).BringIntoView();
    }
    void Move(int delta) { if (choices.Count > 0) Choose(Math.Clamp(selected + delta, 0, choices.Count - 1)); }
    void Choose(int index)
    {
        if (index == selected) return;
        selected = index; choices[index].Select();
    }
}
