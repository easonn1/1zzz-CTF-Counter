using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;

namespace OneZzz;

public sealed class BranchDialog : Window
{
    public BranchDialog(IChallengeStore store, string initialTrack)
    {
        Style = (Style)FindResource(typeof(Window));
        DialogCaption.Dark(this);
        Title = "管理题型分支"; Width = 440; Height = 500; WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize;
        var root = new StackPanel { Margin = new(25) }; Content = root;
        root.Children.Add(new TextBlock { Text = "管理题型分支", FontSize = 22, Margin = new(0, 0, 0, 15) });
        var track = new ComboBox { ItemsSource = Tracks.All, SelectedItem = initialTrack }; root.Children.Add(track);
        var list = new ListBox { Height = 165, Margin = new(0, 14, 0, 10), Background = MainWindow.Brush("#111624"), Foreground = MainWindow.Brush("#DCE3F4"), BorderBrush = MainWindow.Brush("#313B52"), DisplayMemberPath = "Name" }; root.Children.Add(list);
        var name = new TextBox();
        var parent = new ComboBox(); root.Children.Add(parent);
        var branchOptions = new List<Branch>(); var roots = new List<Branch>();
        root.Children.Add(name);
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = MainWindow.Brush("#F49DBA"), Margin = new(0, 10, 0, 0) }; root.Children.Add(error);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 14, 0, 0) }; root.Children.Add(buttons);
        void Reload() { branchOptions = store.GetBranches((string)track.SelectedItem).ToList(); roots = branchOptions.Where(b => b.ParentId is null).ToList(); list.DisplayMemberPath = ""; list.ItemsSource = branchOptions.Select(b => BranchTree.Path(branchOptions, b.Id)).ToList(); parent.ItemsSource = new[] { "作为大类" }.Concat(roots.Select(b => "放入 " + b.Name)).ToList(); parent.SelectedIndex = 0; name.Text = ""; }
        void Action(string text, Action action)
        {
            var b = new Button { Content = text, Margin = new(0, 0, 8, 0), Padding = new(12, 8, 12, 8) };
            b.Click += (_, _) => { try { action(); Reload(); error.Text = ""; } catch (Exception ex) { error.Text = ex.Message; } }; buttons.Children.Add(b);
        }
        Action("新增", () => store.SaveBranch(new(0, (string)track.SelectedItem, name.Text, parent.SelectedIndex <= 0 ? null : roots[parent.SelectedIndex - 1].Id)));
        Action("重命名", () => { if (list.SelectedIndex >= 0) store.SaveBranch(branchOptions[list.SelectedIndex] with { Name = name.Text, ParentId = parent.SelectedIndex <= 0 ? null : roots[parent.SelectedIndex - 1].Id }); });
        Action("移除分支", () => { if (list.SelectedIndex >= 0) { store.DeleteBranch(branchOptions[list.SelectedIndex].Id); error.Text = "关联题目已移至未分类。"; } });
        track.SelectionChanged += (_, _) => Reload(); list.SelectionChanged += (_, _) => { if (list.SelectedIndex < 0) return; var b = branchOptions[list.SelectedIndex]; name.Text = b.Name; parent.SelectedIndex = b.ParentId is long id ? roots.FindIndex(r => r.Id == id) + 1 : 0; };
        Reload();
        root.Children.Add(new TextBlock { Text = "移除分支后，题目会保留在该方向的未分类中。", Foreground = MainWindow.Brush("#7787A3"), FontSize = 10, Margin = new(0, 15, 0, 0) });
    }
}

static class DialogCaption
{
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int value, int size);
    public static void Dark(Window window) => window.SourceInitialized += (_, _) =>
    {
        var handle = new WindowInteropHelper(window).Handle;
        int enabled = 1, rounded = 2;
        DwmSetWindowAttribute(handle, 20, ref enabled, sizeof(int));
        DwmSetWindowAttribute(handle, 33, ref rounded, sizeof(int));
    };
}
