using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace OneZzz;

public sealed class HistoryWindow : Window
{
    readonly IHistoryStore store;
    readonly Func<string?> undoBlock;
    readonly Action changed;
    readonly DataGrid table = new() { SelectionMode = DataGridSelectionMode.Single, RowHeight = 48 };
    readonly TextBlock empty = new() { Text = "还没有操作历史\n升级后的录入、修改和删除会自动记录在这里。", TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
    readonly TextBox detail = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, BorderThickness = new(0) };
    readonly TextBlock feedback = new() { TextWrapping = TextWrapping.Wrap, Margin = new(0, 9, 0, 9) };
    readonly TextBlock count = new() { FontSize = 11 };
    readonly Button undo = new() { Content = "撤销这次操作", IsEnabled = false };
    readonly Button more = new() { Content = "查看更早", Margin = new(12, 0, 0, 0) };
    int limit = 200;
    internal Func<HistoryEntry, bool> ConfirmUndo { get; set; }

    public HistoryWindow(IHistoryStore store, bool study = false, Func<string?>? undoBlock = null, Action? changed = null)
    {
        this.store = store; this.undoBlock = undoBlock ?? (() => null); this.changed = changed ?? (() => { });
        Title = "1zzz · 操作历史"; Width = 840; Height = 660; MinWidth = 660; MinHeight = 550;
        MaxHeight = SystemParameters.WorkArea.Height; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ModeColors.Apply(this, study); Style = (Style)FindResource(typeof(Window)); DialogCaption.Dark(this);
        ConfirmUndo = entry => MessageBox.Show(this, $"撤销「{entry.Summary}」？\n\n录入会移除本次记录，修改会恢复原值，删除会还原关联记录。\n撤销后不能一键重做，请核对下方详情。", "确认撤销", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
        var root = new Grid { Margin = new(24) }; Content = new Border { Child = root };
        foreach (var height in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, new GridLength(132), GridLength.Auto, GridLength.Auto }) root.RowDefinitions.Add(new() { Height = height });
        void Add(UIElement element, int row) { Grid.SetRow(element, row); root.Children.Add(element); }
        Add(new TextBlock { Text = "误录了，也能退回一步", FontSize = 23, FontWeight = FontWeights.SemiBold }, 0);
        var hint = new TextBlock { Text = "从最新操作依次撤销 · 批量录入整批撤销 · 重开后历史仍保留", FontSize = 11, Margin = new(0, 8, 0, 18), TextWrapping = TextWrapping.Wrap };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "ModeMuted"); Add(hint, 1);
        var list = new Grid();
        var card = new Border { CornerRadius = new(12), BorderThickness = new(1), Child = list, ClipToBounds = true };
        card.SetResourceReference(Border.BorderBrushProperty, "ModeGlassLine"); card.SetResourceReference(Border.BackgroundProperty, "ModeTable");
        Add(card, 2); list.Children.Add(table); list.Children.Add(empty); empty.SetResourceReference(TextBlock.ForegroundProperty, "ModeMuted");
        AutomationProperties.SetAutomationId(table, "history-table"); AutomationProperties.SetName(table, "操作历史列表");
        table.Columns.Add(new DataGridTextColumn { Header = "操作时间", Binding = new Binding(nameof(HistoryRow.Time)), Width = 155 });
        table.Columns.Add(new DataGridTextColumn { Header = "操作内容 · 选中查看详情", Binding = new Binding(nameof(HistoryRow.Summary)), Width = new DataGridLength(1, DataGridLengthUnitType.Star), MinWidth = 180 });
        table.Columns.Add(new DataGridTextColumn { Header = "状态", Binding = new Binding(nameof(HistoryRow.State)), Width = 90 });
        table.SelectionChanged += (_, _) => Select();
        Add(new TextBlock { Text = "操作详情", FontSize = 11, Margin = new(0, 14, 0, 7) }, 3);
        var detailsCard = new Border { CornerRadius = new(12), BorderThickness = new(1), Padding = new(12), Child = detail };
        detailsCard.SetResourceReference(Border.BackgroundProperty, "ModeInput"); detailsCard.SetResourceReference(Border.BorderBrushProperty, "ModeGlassLine");
        detail.SetResourceReference(Control.BackgroundProperty, "ModeInput"); detail.SetResourceReference(Control.ForegroundProperty, "ModeSoftText");
        AutomationProperties.SetAutomationId(detail, "history-details"); Add(detailsCard, 4);
        feedback.SetResourceReference(TextBlock.ForegroundProperty, "ModeAccentSoft"); AutomationProperties.SetAutomationId(feedback, "history-feedback"); Add(feedback, 5);
        var actions = new DockPanel { LastChildFill = false }; Add(actions, 6);
        var close = new Button { Content = "关闭", IsCancel = true, Margin = new(8, 0, 0, 0) }; close.Click += (_, _) => Close(); DockPanel.SetDock(close, Dock.Right); actions.Children.Add(close);
        undo.Style = (Style)FindResource("Primary"); AutomationProperties.SetAutomationId(undo, "history-undo"); undo.Click += (_, _) => Undo(); DockPanel.SetDock(undo, Dock.Right); actions.Children.Add(undo);
        count.SetResourceReference(TextBlock.ForegroundProperty, "ModeMuted"); actions.Children.Add(count); actions.Children.Add(more);
        AutomationProperties.SetAutomationId(more, "history-more"); more.Click += (_, _) => { limit = checked(limit + 200); Reload(); };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { Close(); e.Handled = true; } };
        Reload();
    }

    void Reload(long? selectedId = null)
    {
        var rows = store.GetHistory(limit).Select(e => new HistoryRow(e)).ToList();
        table.ItemsSource = rows;
        table.SelectedItem = rows.FirstOrDefault(r => r.Model.Id == selectedId) ?? rows.FirstOrDefault(r => r.Model.CanUndo) ?? rows.FirstOrDefault();
        empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        more.Visibility = rows.Count >= limit ? Visibility.Visible : Visibility.Collapsed;
        count.Text = $"显示 {rows.Count} 条"; Select();
    }

    void Select()
    {
        var entry = (table.SelectedItem as HistoryRow)?.Model;
        detail.Text = entry is null ? "选择一次操作，查看它影响的记录。" : $"{entry.Summary}\n{entry.OccurredAt:yyyy-MM-dd HH:mm:ss}\n\n{entry.Details}" + (entry.UndoneAt is DateTime at ? $"\n\n已于 {at:yyyy-MM-dd HH:mm:ss} 撤销。" : "");
        string? block = undoBlock();
        undo.IsEnabled = entry?.CanUndo == true && block is null;
        feedback.Text = block ?? (entry is null ? "历史从本次升级后开始记录。" : entry.UndoneAt is not null ? "这次操作已撤销，记录保留供查看。" : entry.CanUndo ? "确认详情后，可撤销这次操作。" : "请从最新操作依次撤销；恢复备份前的操作仅供查看。");
    }

    void Undo()
    {
        if (table.SelectedItem is not HistoryRow { Model.CanUndo: true } row) return;
        bool saved = false;
        try
        {
            if (undoBlock() is string block) { feedback.Text = block; undo.IsEnabled = false; return; }
            if (!ConfirmUndo(row.Model)) return;
            store.Undo(row.Model.Id); saved = true; changed(); Reload(row.Model.Id);
            feedback.Text = "已撤销：" + row.Summary + "。需要继续退回时，请选择上一条操作。";
        }
        catch (Exception ex)
        {
            Reload(row.Model.Id); feedback.Text = (saved ? "已撤销，但界面未能完整刷新：" : "未撤销：") + ex.Message;
        }
    }

    public sealed record HistoryRow(HistoryEntry Model)
    {
        public string Time => Model.OccurredAt.ToString("MM-dd HH:mm:ss");
        public string Summary => Model.Summary;
        public string State => Model.UndoneAt is not null ? "已撤销" : Model.CanUndo ? "可撤销" : "仅查看";
    }
}
