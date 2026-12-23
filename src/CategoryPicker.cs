using System.Windows;
using System.Windows.Controls;

namespace OneZzz;

public sealed class CategoryPicker : StackPanel
{
    readonly IReadOnlyList<Branch> branches;
    readonly WheelChoices tracks = new("entry-tracks"), groups = new("category-groups"), children = new("category-children");
    readonly StackPanel groupSection = new(), childSection = new();
    readonly Border childFrame = new() { CornerRadius = new(10), Padding = new(10, 0, 6, 6), Margin = new(8, 6, 0, 0) };
    readonly bool entry;
    readonly IReadOnlyList<Challenge> challenges;
    long? groupId;
    public string Direction { get; private set; }
    public long? BranchId { get; private set; }
    public event Action? SelectionChanged;
    public CategoryPicker(IChallengeStore store, string direction, long? id, bool entry = true)
    {
        branches = store.GetBranches(); challenges = entry ? [] : store.GetChallenges(); Direction = direction; BranchId = id; this.entry = entry;
        groupId = BranchTree.Ancestors(branches, id).FirstOrDefault()?.Id;
        childFrame.SetResourceReference(Border.BackgroundProperty, "ModeSubtle");
        if (entry) Section(this, "方向  /  滚轮切换", tracks);
        Section(groupSection, "大类  /  滚轮左右选择", groups); Children.Add(groupSection);
        Section(childSection, "↳ 小类  /  可选，默认综合", children);
        childFrame.Child = childSection; Children.Add(childFrame);
        Render();
    }
    static void Section(StackPanel host, string label, WheelChoices choices)
    {
        var caption = new TextBlock { Text = label, FontSize = 10, Margin = new(0, 7, 0, 6) }; caption.SetResourceReference(TextBlock.ForegroundProperty, "ModeMuted"); host.Children.Add(caption);
        host.Children.Add(choices);
    }
    string Id(Branch b) => entry ? (b.ParentId is null ? "entry-group-" : "entry-branch-") + b.Id : "branch-" + b.Id;
    string Label(Branch b)
    {
        if (entry) return b.Name;
        var ids = BranchTree.Ids(branches, b.Id); var members = challenges.Where(c => c.BranchId is long id && ids.Contains(id)).ToList();
        return $"{b.Name}  {members.Count(c => c.Solved)}/{members.Count}";
    }
    void Change(Action action) { action(); Render(); SelectionChanged?.Invoke(); }
    void Render()
    {
        if (entry) tracks.SetItems(Tracks.All.Select(t => (t, "entry-direction-" + t, (Action)(() => Change(() => { Direction = t; groupId = BranchId = null; })))), Array.IndexOf(Tracks.All, Direction));
        var roots = branches.Where(b => b.Direction == Direction && b.ParentId is null).ToList();
        var values = new List<(string, string, Action)> { (entry ? "不分类" : "全部题型", entry ? "entry-unclassified" : "category-all", () => Change(() => groupId = BranchId = null)) };
        values.AddRange(roots.Select(b => (Label(b), Id(b), (Action)(() => Change(() => groupId = BranchId = b.Id)))));
        groups.SetItems(values, groupId is null ? 0 : roots.FindIndex(b => b.Id == groupId) + 1);
        var sub = branches.Where(b => b.ParentId == groupId && b.ParentId is not null).ToList();
        childFrame.Visibility = sub.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (sub.Count > 0)
        {
            var list = new List<(string, string, Action)> { ("综合 / 全部小类", entry ? "entry-general" : "category-general", () => Change(() => BranchId = groupId)) };
            list.AddRange(sub.Select(b => (Label(b), Id(b), (Action)(() => Change(() => BranchId = b.Id)))));
            children.SetItems(list, BranchId == groupId ? 0 : sub.FindIndex(b => b.Id == BranchId) + 1);
        }
    }
}
