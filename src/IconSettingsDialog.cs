using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace OneZzz;

public sealed class IconSettingsDialog : Window
{
    public IconSettingsDialog(IconProfile profile, Func<string> sync, bool study)
    {
        ModeColors.Apply(this, study); Style = (Style)FindResource(typeof(Window)); SetResourceReference(BackgroundProperty, "NightBackground");
        Title = "更换图标"; Width = 440; Height = 490; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; DialogCaption.Dark(this);
        var root = new StackPanel { Margin = new(24) }; Content = new Border { Child = root };
        root.Children.Add(new TextBlock { Text = "寒露 · 1zzz", FontSize = 23, Margin = new(0, 0, 0, 8) });
        root.Children.Add(new TextBlock { Text = "同步悬浮球、界面头像、窗口与桌面快捷方式。", FontSize = 11 });
        var photo = new Rectangle { Width = 120, Height = 120 };
        RenderOptions.SetBitmapScalingMode(photo, BitmapScalingMode.HighQuality);
        photo.SetResourceReference(Shape.FillProperty, "BadgeImage");
        var preview = new Border { Child = photo, CornerRadius = new(16), Padding = new(16), Margin = new(0, 20, 0, 16), HorizontalAlignment = HorizontalAlignment.Center };
        preview.SetResourceReference(Border.BackgroundProperty, "ModeSurfaceRaised"); root.Children.Add(preview);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center }; root.Children.Add(actions);
        Button Preset(string name, string asset, string id)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var thumbnail = new Image { Source = IconProfile.BuiltIn(asset), Width = 38, Height = 38, Margin = new(0,0,10,0) };
            RenderOptions.SetBitmapScalingMode(thumbnail, BitmapScalingMode.HighQuality);
            row.Children.Add(thumbnail);
            row.Children.Add(new TextBlock { Text = name });
            var button = new Button { Content = row, Margin = new(4,0,4,0), Style = (Style)FindResource("Secondary") };
            AutomationProperties.SetName(button, name); AutomationProperties.SetAutomationId(button, id);
            actions.Children.Add(button); return button;
        }
        var reset = Preset("金菊 · 默认", "badge-transparent", "icon-reset");
        var light = Preset("晨露 · 浅色", "hanlu-light", "hanlu-light");
        void UpdateSelection()
        {
            reset.IsEnabled = profile.IsCustom;
            light.IsEnabled = !profile.IsHanluLight;
            foreach (var option in new[] { reset, light })
            {
                option.SetResourceReference(Control.BorderBrushProperty, option.IsEnabled ? "ModeLine" : "ModeAccent");
                option.SetResourceReference(Control.BackgroundProperty, option.IsEnabled ? "ModeSurface" : "ModeSelected");
            }
        }
        UpdateSelection();
        var upload = new Button { Content = "选择本地图片…", Style = (Style)FindResource("Primary"), Margin = new(0, 12, 0, 0) }; root.Children.Add(upload);
        AutomationProperties.SetAutomationId(upload, "icon-upload");
        root.Children.Add(new TextBlock { Text = "保持图片比例、自动居中；保存后更新应用也会保留。", FontSize = 10, Margin = new(0, 15, 0, 8), TextWrapping = TextWrapping.Wrap });
        var message = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap }; message.SetResourceReference(TextBlock.ForegroundProperty, "ModeAccent"); root.Children.Add(message);
        void Apply(Action change)
        {
            try { change(); UpdateSelection(); message.Text = sync(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException)
            { message.Text = "未完成更换：" + ex.Message; }
        }
        upload.Click += (_, _) =>
        {
            var file = new Microsoft.Win32.OpenFileDialog { Title = "选择应用图标", Filter = "图片 (*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.ico)|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.ico", CheckFileExists = true };
            if (file.ShowDialog(this) == true) Apply(() => profile.Import(file.FileName));
        };
        reset.Click += (_, _) => Apply(profile.Reset);
        light.Click += (_, _) => Apply(profile.UseHanluLight);
    }
}
