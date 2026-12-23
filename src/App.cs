using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

namespace OneZzz;

public sealed class App : Application
{
    MainWindow panel = null!;
    OrbWindow orb = null!;
    IChallengeStore store = null!;
    IStudyStore? studyStore;
    IconProfile icons = null!;
    Forms.NotifyIcon tray = null!;
    Mutex? instance;
    EventWaitHandle? wake;
    RegisteredWaitHandle? wakeRegistration;
    EventWaitHandle? exitForUpdate;
    RegisteredWaitHandle? exitRegistration;

    [STAThread]
    public static void Main()
    {
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("Theme.xaml", UriKind.Relative) });
        app.DispatcherUnhandledException += (_, e) =>
        {
            var logDir = Path.Combine(AppContext.BaseDirectory, "..", "tmp");
            Directory.CreateDirectory(logDir); File.AppendAllText(Path.Combine(logDir, "ui-errors.log"), $"{DateTime.Now:O}\n{e.Exception}\n");
            MessageBox.Show("界面遇到错误，详情已保存至 tmp/ui-errors.log。\n" + e.Exception.Message, "1zzz CTF");
            e.Handled = true;
        };
        app.Run();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        bool studyPreview = e.Args.Contains("--study-preview");
        bool demo = studyPreview || e.Args.Contains("--demo");
        string instanceName = studyPreview ? "Local\\1zzzCTF.StudyPreview" : demo ? "Local\\1zzzCTF.Demo" : "Local\\1zzzCTF";
        string wakeName = instanceName + ".Wake";
        instance = new Mutex(true, instanceName, out bool fresh);
        if (!fresh)
        {
            try { using var signal = EventWaitHandle.OpenExisting(wakeName); signal.Set(); }
            catch (WaitHandleCannotBeOpenedException) { MessageBox.Show("1zzz CTF 正在启动，请稍后从托盘展开。", "1zzz CTF"); }
            Shutdown(); return;
        }
        wake = new EventWaitHandle(false, EventResetMode.AutoReset, wakeName);
        wakeRegistration = ThreadPool.RegisterWaitForSingleObject(wake, (_, _) => Dispatcher.BeginInvoke(ShowPanel), null, Timeout.Infinite, false);
        exitForUpdate = new EventWaitHandle(false, EventResetMode.AutoReset, instanceName + ".ExitForUpdate");
        exitRegistration = ThreadPool.RegisterWaitForSingleObject(exitForUpdate, (_, _) => Dispatcher.BeginInvoke(() => Shutdown()), null, Timeout.Infinite, true);
        string dataRoot;
        try { dataRoot = demo ? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "tmp", "demo-data")) : DataHome.Prepare(); }
        catch (Exception ex)
        {
            MessageBox.Show("数据目录加载失败，已停止启动，未创建空数据库。\n" + ex.Message, "1zzz · 数据保护");
            Shutdown(1); return;
        }
        var databasePath = Path.Combine(dataRoot, "ctf.db");
        var iconDirectory = Path.Combine(dataRoot, "branding");
        icons = new IconProfile(iconDirectory); icons.Changed += RefreshIcons; ApplyIconResources(icons);
        bool newDatabase = !File.Exists(databasePath);
        try
        {
            store = demo ? new DemoStore() : new SqliteStore(databasePath);
            if (!demo && newDatabase) DataHome.WriteMarker(dataRoot);
            var catalogMarker = Path.Combine(dataRoot, "catalog-v1.initialized");
            if (demo || newDatabase || !File.Exists(catalogMarker))
            {
                Catalog.Initialize(store, store.GetTools().Count == 0);
                if (!demo) File.WriteAllText(catalogMarker, "1");
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("无法打开学习档案，请检查数据目录和备份。\n" + ex.Message, "1zzz · 数据保护");
            Shutdown(1); return;
        }
        var previewDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "tmp", "study-preview-data"));
        if (demo) { if (studyPreview) Directory.CreateDirectory(previewDir); studyStore = new StudyDemoStore(); }
        else studyStore = (IStudyStore)store;
        panel = new MainWindow(store, demo ? new UiPreferences(Path.Combine(previewDir, "interface.json")) : null, studyStore,
            demo ? null : Path.Combine(Path.GetDirectoryName(databasePath)!, "study-timer.json")); MainWindow = panel;
        panel.ModeLabel.ToolTip = demo ? "隔离演示数据" : "数据位置：" + databasePath;
        if (!demo) SaveStartupInfo(dataRoot, databasePath);
        int snapshot = Array.IndexOf(e.Args, "--snapshot");
        if (snapshot >= 0 && snapshot + 1 < e.Args.Length)
            panel.ContentRendered += (_, _) =>
            {
                var delay = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
                delay.Tick += (_, _) => { delay.Stop(); SavePreview(panel, e.Args[snapshot + 1]); SavePreview(orb, Path.Combine(Path.GetDirectoryName(Path.GetFullPath(e.Args[snapshot + 1]))!, "ui-orb.png")); };
                delay.Start();
            };
        orb = new OrbWindow(demo ? Path.Combine(previewDir, "orb-position.json") : Path.Combine(dataRoot, "preview-position.json")) { ToggleRequested = panel.ToggleAnimated };
        panel.ChangeIconRequested = orb.ChangeIconRequested = ShowIconSettings;
        orb.SetMode(panel.IsStudyMode); panel.ModeChanged += () => orb.SetMode(panel.IsStudyMode);
        if (panel.Study is not null) orb.BindStudy(panel.Study);
        panel.CollapseRequested = panel.HideAnimated;
        tray = new Forms.NotifyIcon { Text = studyPreview ? "1zzz 学习记录仪 · UI 原型" : "1zzz CTF · 本地档案" };
        RefreshIcons(); tray.Visible = true;
        if (!demo && icons.IsCustom) panel.StatusText.Text = SyncDesktopIcon();
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("显示面板", null, (_, _) => Dispatcher.Invoke(ShowPanel));
        menu.Items.Add("显示悬浮球", null, (_, _) => Dispatcher.Invoke(orb.Show));
        menu.Items.Add("记录题目", null, (_, _) => Dispatcher.Invoke(ShowAdd));
        menu.Items.Add("更换图标", null, (_, _) => Dispatcher.Invoke(ShowIconSettings));
        menu.Items.Add("退出", null, (_, _) => Dispatcher.Invoke(Shutdown));
        tray.ContextMenuStrip = menu; tray.DoubleClick += (_, _) => Dispatcher.Invoke(ShowPanel);
        orb.Show(); panel.ShowAnimated();
    }

    void ShowPanel() => panel.ShowAnimated();
    void SaveStartupInfo(string root, string database)
    {
        try
        {
            string folder = Path.Combine(root, "tmp"); Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "last-startup.json"), JsonSerializer.Serialize(new
            {
                Time = DateTime.Now, Process = Environment.ProcessId, Database = database,
                Challenges = store.GetChallenges().Count, Courses = studyStore!.GetCourses().Count,
                StudyRecords = studyStore.GetStudyRecords().Count, StudySeconds = studyStore.GetStudyStats().TotalSeconds
            }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { panel.StatusText.Text = "启动诊断未保存：" + ex.Message; }
    }
    public void ShowAdd() { ShowPanel(); panel.SetStudyMode(false); panel.AddChallenge(); }
    public void ShowExport() { ShowPanel(); panel.ExportPreview(); }
    void ShowIconSettings()
    {
        ShowPanel(); new IconSettingsDialog(icons, SyncDesktopIcon, panel.IsStudyMode) { Owner = panel }.ShowDialog();
    }
    internal static void ApplyIconResources(IconProfile profile)
    {
        var brush = new ImageBrush(profile.Image) { Stretch = Stretch.Uniform }; brush.Freeze();
        Current.Resources["BadgeImage"] = brush; Current.Resources["AppIcon"] = profile.Image;
    }
    void RefreshIcons()
    {
        ApplyIconResources(icons);
        if (tray is null) return;
        using var stream = icons.IconPath is null ? GetResourceStream(new Uri("pack://application:,,,/Assets/badge.ico")).Stream : null;
        using var source = icons.IconPath is string path ? new System.Drawing.Icon(path) : new System.Drawing.Icon(stream!);
        var previous = tray.Icon; tray.Icon = (System.Drawing.Icon)source.Clone(); previous?.Dispose();
    }
    string SyncDesktopIcon()
    {
        if (store is DemoStore) return "演示图标已更新，正式版图标与快捷方式保持不变。";
        try
        {
            string executable = Path.Combine(AppContext.BaseDirectory, "1zzzCTF.exe");
            int count = DesktopIcons.Update(executable, icons.IconPath ?? executable);
            return count > 0 ? "已保存，并同步悬浮球、界面、托盘和桌面快捷方式。" : "已保存并更新应用图标；桌面上没有本应用的快捷方式。";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or InvalidOperationException)
        { return "应用图标已更新，桌面快捷方式暂未同步：" + ex.Message; }
    }
    internal static void SavePreview(Window window, string path)
    {
        path = Path.GetFullPath(path);
        if (!Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(DataHome.Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("请把截图保存为数据目录外的 PNG 文件。");
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        var temp = Path.Combine(Path.GetDirectoryName(path)!, "tmp");
        Directory.CreateDirectory(temp);
        var stage = Path.Combine(temp, Guid.NewGuid().ToString("N") + ".png");
        try
        {
            using (var file = File.Create(stage)) encoder.Save(file);
            File.Move(stage, path, true);
        }
        finally { File.Delete(stage); }
    }
    protected override void OnExit(ExitEventArgs e) { if (tray is not null) { tray.Visible = false; tray.Dispose(); } panel?.Study?.Dispose(); if (!ReferenceEquals(studyStore, store)) studyStore?.Dispose(); store?.Dispose(); wakeRegistration?.Unregister(null); wake?.Dispose(); exitRegistration?.Unregister(null); exitForUpdate?.Dispose(); instance?.Dispose(); base.OnExit(e); }
}
