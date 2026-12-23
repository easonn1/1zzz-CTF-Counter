using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace OneZzz;

// 仅在保存时运行650ms，完成立即移除动画和光点；空闲无计时器。
public sealed class AchievementFlash : Grid
{
    readonly TextBlock label = new() { FontSize = 13, Foreground = MainWindow.Brush("#A9E6DC"), TextWrapping = TextWrapping.Wrap };
    readonly Canvas sparks = new() { IsHitTestVisible = false, ClipToBounds = false };
    public string Text { get => label.Text; set => label.Text = value; }
    public Brush Foreground { get => label.Foreground; set => label.Foreground = value; }
    public bool IsAnimating => sparks.Children.Count > 0 || label.HasAnimatedProperties;
    public AchievementFlash() { MinHeight = 22; label.SetResourceReference(TextBlock.ForegroundProperty, "ModeAccent"); Children.Add(label); Children.Add(sparks); }
    public void Show(string text, bool milestone = false)
    {
        Text = text; label.BeginAnimation(OpacityProperty, null); sparks.Children.Clear();
        label.SetResourceReference(TextBlock.ForegroundProperty, milestone ? "ModeReward" : "ModeProgress");
        if (!SystemParameters.ClientAreaAnimation || !IsVisible) return;
        var fade = new DoubleAnimation(0.3, 1, TimeSpan.FromMilliseconds(250)) { FillBehavior = FillBehavior.Stop };
        fade.Completed += (_, _) => label.BeginAnimation(OpacityProperty, null); label.BeginAnimation(OpacityProperty, fade);
        for (int i = 0; i < (milestone ? 8 : 4); i++)
        {
            var shift = new TranslateTransform();
            var dot = new Ellipse { Width = 3, Height = 3, Fill = MainWindow.Brush(i % 2 == 0 ? "#9ADDD6" : "#AA9DDC"), RenderTransform = shift };
            dot.SetResourceReference(Shape.FillProperty, milestone ? "ModeReward" : i % 2 == 0 ? "ModeProgress" : "ModeAccentSoft");
            Canvas.SetLeft(dot, Math.Min(ActualWidth - 12, 120) + i * 7); Canvas.SetTop(dot, 8); sparks.Children.Add(dot);
            shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -12 - i % 3 * 5, TimeSpan.FromMilliseconds(650)) { FillBehavior = FillBehavior.Stop });
            var vanish = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(650)) { FillBehavior = FillBehavior.Stop };
            vanish.Completed += (_, _) => { shift.BeginAnimation(TranslateTransform.YProperty, null); dot.BeginAnimation(OpacityProperty, null); sparks.Children.Remove(dot); };
            dot.BeginAnimation(OpacityProperty, vanish);
        }
    }

    public static void Pulse(FrameworkElement number, ProgressBar progress, double before)
    {
        if (!SystemParameters.ClientAreaAnimation || !number.IsVisible) return;
        var scale = new ScaleTransform(1, 1); number.RenderTransform = scale; number.RenderTransformOrigin = new(0, 0.5);
        var settle = new DoubleAnimation(1.035, 1, TimeSpan.FromMilliseconds(350)) { FillBehavior = FillBehavior.Stop };
        settle.Completed += (_, _) => { scale.BeginAnimation(ScaleTransform.ScaleXProperty, null); scale.BeginAnimation(ScaleTransform.ScaleYProperty, null); };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, settle); scale.BeginAnimation(ScaleTransform.ScaleYProperty, settle);
        double target = (double)progress.GetAnimationBaseValue(RangeBase.ValueProperty);
        var fill = new DoubleAnimation(Math.Clamp(before, progress.Minimum, progress.Maximum), target, TimeSpan.FromMilliseconds(450)) { FillBehavior = FillBehavior.Stop };
        fill.Completed += (_, _) => progress.BeginAnimation(RangeBase.ValueProperty, null);
        progress.BeginAnimation(RangeBase.ValueProperty, fill);
    }
}
