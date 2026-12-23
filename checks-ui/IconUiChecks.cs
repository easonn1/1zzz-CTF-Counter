using OneZzz;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Rectangle = System.Windows.Shapes.Rectangle;

static partial class Program
{
    static void IconCustomization()
    {
        string folder = Path.Combine(output, "icons-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
        var profile = new IconProfile(Path.Combine(folder, "branding"));
        var resources = Application.Current.Resources; object oldBrush = Application.Current.FindResource("BadgeImage"), oldIcon = Application.Current.FindResource("AppIcon");
        using var data = new DemoStore();
        var main = new MainWindow(data, new UiPreferences(Path.Combine(folder, "interface.json"))) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000 };
        var work = SystemParameters.WorkArea;
        var orb = new OrbWindow(Path.Combine(folder, "orb.json")) { ShowActivated = false, Topmost = false, IsHitTestVisible = false, Left = work.Left + 200, Top = work.Top + 150 };
        main.Show(); orb.Show(); main.UpdateLayout(); orb.UpdateLayout();
        try
        {
            var photo = All<Rectangle>(orb).Single();
            double center = photo.TranslatePoint(new Point(photo.ActualWidth / 2, photo.ActualHeight / 2), orb).X;
            Check(Math.Abs(center - orb.ActualWidth / 2) < 0.6, "待机图标水平居中，两侧留白对称");
            int opened = 0; main.ChangeIconRequested = orb.ChangeIconRequested = () => opened++;
            Id<Button>(main, "change-app-icon").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            orb.ContextMenu!.Items.Cast<MenuItem>().Single(m => Equals(m.Header, "更换图标…")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(opened == 2, "界面头像与悬浮球右键均可打开更换图标入口");
            var visual = new DrawingVisual(); using (var dc = visual.RenderOpen()) dc.DrawRoundedRectangle(Brushes.Cyan, null, new Rect(4, 6, 60, 25), 5, 5);
            var image = new RenderTargetBitmap(90, 50, 96, 96, PixelFormats.Pbgra32); image.Render(visual);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
            string source = Path.Combine(folder, "my-icon.png"); using (var stream = File.Create(source)) encoder.Save(stream);
            profile.Changed += () => App.ApplyIconResources(profile);
            profile.Import(source); main.UpdateLayout(); orb.UpdateLayout();
            var badge = (ImageBrush)photo.Fill;
            Check(ReferenceEquals(badge.ImageSource, profile.Image) && All<Rectangle>(main).Any(r => r.Width == 42 && ReferenceEquals(r.Fill, photo.Fill)), "导入后悬浮球与UI头像同时切换同一图标资源");
            Check(ReferenceEquals(main.Icon, profile.Image) && main.Icon.Width == 512, "窗口图标同步切换自定义图片");
            Save(orb, "icon-custom-orb.png"); Save(main, "icon-custom-main.png");
            string desktop = Path.Combine(folder, "desktop"); Directory.CreateDirectory(desktop);
            string executable = Path.Combine(folder, "1zzzCTF.exe"), other = Path.Combine(folder, "other.exe"); File.WriteAllBytes(executable, []); File.WriteAllBytes(other, []);
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            string first = Path.Combine(desktop, "main.lnk"), second = Path.Combine(desktop, "alias.lnk"), unrelated = Path.Combine(desktop, "other.lnk");
            void Link(string path, string target, string arguments)
            {
                dynamic link = shell.CreateShortcut(path); try { link.TargetPath = target; link.Arguments = arguments; link.WorkingDirectory = folder; link.IconLocation = other + ",0"; link.Save(); } finally { Marshal.FinalReleaseComObject(link); }
            }
            try
            {
                Link(first, executable, ""); Link(second, executable, "--custom-argument"); Link(unrelated, other, "");
                Check(DesktopIcons.Update(executable, profile.IconPath!, desktop) == 2, "只同步指向本应用的桌面快捷方式，含重命名别名");
                dynamic link = shell.CreateShortcut(second);
                try { Check(((string)link.IconLocation).StartsWith(profile.IconPath!, StringComparison.OrdinalIgnoreCase) && (string)link.Arguments == "--custom-argument" && (string)link.WorkingDirectory == folder, "快捷方式使用新ICO并保留参数与工作目录"); }
                finally { Marshal.FinalReleaseComObject(link); }
                dynamic untouched = shell.CreateShortcut(unrelated);
                try { Check((string)untouched.IconLocation == other + ",0", "其他应用快捷方式完全不改"); }
                finally { Marshal.FinalReleaseComObject(untouched); }
                Check(new IconProfile(Path.Combine(folder, "branding")).IsCustom, "重新打开仍保留自定义图标");
                var dialog = new IconSettingsDialog(profile, () => { DesktopIcons.Update(executable, profile.IconPath ?? executable, desktop); return "图标已同步"; }, false) { Owner = main, ShowActivated = false, ShowInTaskbar = false, Left = -5000, Top = -5000, WindowStartupLocation = WindowStartupLocation.Manual };
                dialog.Show(); dialog.UpdateLayout(); Save(dialog, "icon-settings.png");
                Id<Button>(dialog, "icon-reset").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); main.UpdateLayout(); orb.UpdateLayout();
                Check(!profile.IsCustom && !Id<Button>(dialog, "icon-reset").IsEnabled && !ReferenceEquals(((ImageBrush)photo.Fill).ImageSource, badge.ImageSource), "一键恢复默认并同步球与界面");
                dynamic reset = shell.CreateShortcut(first);
                try { Check((string)reset.IconLocation == executable + ",0", "恢复默认同时还原快捷方式图标"); }
                finally { Marshal.FinalReleaseComObject(reset); }
                var dark = profile.Image;
                var tone = new byte[512 * 512 * 4];
                new FormatConvertedBitmap(dark, PixelFormats.Bgra32, null, 0).CopyPixels(tone, 2048, 0);
                Check(Enumerable.Range(0, 512 * 512).Count(i => tone[4*i+3] > 200 && tone[4*i+2] > 185 && tone[4*i+1] > 125 && tone[4*i] < 95) > 8000, "寒露默认徽章应保留金菊主体");
                Save(dialog, "hanlu-settings.png");
                Check(All<Button>(dialog).Any(b => System.Windows.Automation.AutomationProperties.GetAutomationId(b) == "hanlu-light"), "图标设置提供寒露浅色款");
                Id<Button>(dialog, "hanlu-light").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                main.UpdateLayout(); orb.UpdateLayout();
                var light = new IconProfile(Path.Combine(folder, "branding"));
                Check(light.IsHanluLight && light.IconPath == profile.IconPath && File.Exists(light.IconPath), "浅色寒露图标可重开且生成桌面ICO");
                dynamic hanluLink = shell.CreateShortcut(first);
                try { Check(((string)hanluLink.IconLocation).StartsWith(light.IconPath!, StringComparison.OrdinalIgnoreCase), "浅色款同步至对应快捷方式"); }
                finally { Marshal.FinalReleaseComObject(hanluLink); }
                Check(!Id<Button>(dialog, "hanlu-light").IsEnabled && Id<Button>(dialog, "icon-reset").IsEnabled, "浅色款选中后避免重复保存");
                Check(ReferenceEquals(((ImageBrush)photo.Fill).ImageSource, main.Icon) && !ReferenceEquals(dark, main.Icon), "浅色徽章同步窗口与悬浮球");
                static Color Pixel(BitmapSource source, int x, int y)
                {
                    var p = new byte[4];
                    new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0).CopyPixels(new Int32Rect(x, y, 1, 1), p, 4, 0);
                    return Color.FromArgb(p[3], p[2], p[1], p[0]);
                }
                Check(Pixel(dark, 0, 0).A == 0 && Pixel(light.Image, 0, 0).A == 0, "深浅徽章均无方形底");
                var lightPixels = new byte[tone.Length];
                new FormatConvertedBitmap(light.Image, PixelFormats.Bgra32, null, 0).CopyPixels(lightPixels, 2048, 0);
                Check(Enumerable.Range(0, 512 * 512).Count(i => tone[4*i+3] < 30 && lightPixels[4*i+3] > 230 &&
                    lightPixels[4*i] > 210 && lightPixels[4*i+1] > 210 && lightPixels[4*i+2] > 210) > 30000, "深色图透明区域在浅色图中显示白色底");
                Save(orb, "hanlu-light-orb.png");
                Id<Button>(dialog, "icon-reset").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(ReferenceEquals(dark, main.Icon) && !new IconProfile(Path.Combine(folder, "branding")).IsCustom, "浅色切回深色并持久化");
                dialog.Close(); Save(orb, "icon-centered-orb.png");
            }
            finally { Marshal.FinalReleaseComObject(shell); }
        }
        finally { resources["BadgeImage"] = oldBrush; resources["AppIcon"] = oldIcon; orb.Close(); main.Hide(); }
    }
}
