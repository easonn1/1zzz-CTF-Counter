using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace OneZzz;

// 从已有记录绘制七天积累，无独立存储、轮询或待机动画。
public sealed class WeekActivity : StackPanel
{
    readonly TextBlock summary = new() { FontSize = 10, Margin = new(0, 5, 0, 10), TextTrimming = TextTrimming.CharacterEllipsis };
    readonly UniformGrid days = new() { Columns = 7 };
    public int ActiveDays { get; private set; }
    public string Summary => summary.Text;
    public static DateOnly Start(DateOnly date) => date.AddDays(-((int)date.DayOfWeek + 6) % 7);

    public WeekActivity()
    {
        var title = new TextBlock { Text = "本周留下的成果", FontSize = 12, FontWeight = FontWeights.SemiBold };
        title.SetResourceReference(TextBlock.ForegroundProperty, "ModeText"); Children.Add(title);
        summary.SetResourceReference(TextBlock.ForegroundProperty, "ModeSoftText"); Children.Add(summary); Children.Add(days);
    }

    public void Update(DateOnly today, IReadOnlyDictionary<DateOnly, string> activity, string text)
    {
        days.Children.Clear(); ActiveDays = 0;
        var monday = Start(today);
        for (int i = 0; i < 7; i++)
        {
            var day = monday.AddDays(i);
            bool active = day <= today && activity.ContainsKey(day);
            if (active) ActiveDays++;
            string detail = day > today ? "尚未到来" : activity.GetValueOrDefault(day, "留白也没关系，积累一直都在");
            var label = new TextBlock { Text = "一二三四五六日"[i].ToString(), FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center };
            label.SetResourceReference(TextBlock.ForegroundProperty, active ? "ModeProgress" : "ModeMuted");
            var chip = new Border { Child = label, CornerRadius = new(7), Height = 26, Margin = new(0, 0, i == 6 ? 0 : 4, 0),
                BorderThickness = new(day == today ? 1 : 0), ToolTip = $"{day:MM-dd} 周{label.Text} · {detail}", Opacity = day > today ? 0.45 : 1 };
            chip.SetResourceReference(Border.BackgroundProperty, active ? "ModeSelected" : "ModeInput");
            chip.SetResourceReference(Border.BorderBrushProperty, "ModeProgress");
            AutomationProperties.SetName(chip, $"{day:yyyy-MM-dd} · {detail}");
            days.Children.Add(chip);
        }
        summary.Text = $"{text} · {ActiveDays} 天有收获"; summary.ToolTip = summary.Text;
    }
}
