using System.Windows;
using System.Windows.Controls;

namespace OneZzz;

public sealed class ToolPicker : StackPanel
{
    public HashSet<string> SelectedIds { get; }
    public ToolPicker(IChallengeStore store, IEnumerable<string> selected)
    {
        SelectedIds = selected.ToHashSet();
        var search = new TextBox { ToolTip = "搜索工具名称或分类" }; Children.Add(search);
        var choices = new WrapPanel { Margin = new(0, 8, 0, 0) };
        Children.Add(new ScrollViewer { Content = choices, MaxHeight = 160, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        void Reload()
        {
            choices.Children.Clear();
            foreach (var tool in store.GetTools(search.Text))
            {
                var box = new CheckBox { Content = tool.Name, IsChecked = SelectedIds.Contains(tool.Id), Foreground = MainWindow.Brush("#BECDE4"), Margin = new(0, 5, 16, 5), ToolTip = tool.Purpose };
                System.Windows.Automation.AutomationProperties.SetAutomationId(box, "tool-" + tool.Id);
                box.Checked += (_, _) => SelectedIds.Add(tool.Id); box.Unchecked += (_, _) => SelectedIds.Remove(tool.Id); choices.Children.Add(box);
            }
        }
        search.TextChanged += (_, _) => Reload(); Reload();
    }
}
