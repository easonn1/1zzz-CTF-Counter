using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OneZzz;

static class Program
{
    static int count;
    static void Check(bool value, string message) { if (!value) throw new Exception(message); count++; }
    static void Reject(Action action, string message) { try { action(); } catch { count++; return; } throw new Exception(message); }
    [STAThread]
    public static void Main()
    {
        _ = new Application();
        var workspace = new DirectoryInfo(AppContext.BaseDirectory);
        while (workspace is not null && !Directory.Exists(Path.Combine(workspace.FullName, "src"))) workspace = workspace.Parent;
        var root = Path.Combine(workspace!.FullName, "tmp", "icon-checks", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        Run(root);
        Console.WriteLine($"图标持久化检查：{count} 项通过。目录：{root}");
    }

    static BitmapSource Pixels(int width, int height, Int32Rect visible, Color color)
    {
        var bytes = new byte[width * height * 4];
        for (int y = visible.Y; y < visible.Y + visible.Height; y++)
            for (int x = visible.X; x < visible.X + visible.Width; x++)
            { int i = (y * width + x) * 4; bytes[i] = color.B; bytes[i + 1] = color.G; bytes[i + 2] = color.R; bytes[i + 3] = color.A; }
        var source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, bytes, width * 4);
        source.Freeze(); return source;
    }
    static void WriteImage(string path, BitmapSource image, BitmapEncoder? encoder = null)
    {
        encoder ??= new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(path); encoder.Save(stream);
    }
    static Int32Rect Bounds(BitmapSource source)
    {
        var image = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        int width = image.PixelWidth, height = image.PixelHeight;
        var bytes = new byte[width * height * 4]; image.CopyPixels(bytes, width * 4, 0);
        int left = width, right = -1, top = height, bottom = -1;
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            if (bytes[(y * width + x) * 4 + 3] != 0) { left = Math.Min(left, x); right = Math.Max(right, x); top = Math.Min(top, y); bottom = Math.Max(bottom, y); }
        return new(left, top, right - left + 1, bottom - top + 1);
    }
    static void Centered(BitmapSource image, double ratio, string label)
    {
        var bounds = Bounds(image);
        Check(image.PixelWidth == 512 && image.PixelHeight == 512 && image.IsFrozen, label + "512冻结位图");
        Check(Math.Abs(bounds.X * 2 + bounds.Width - 512) <= 2 && Math.Abs(bounds.Y * 2 + bounds.Height - 512) <= 2, label + "对称居中");
        Check(Math.Abs((double)bounds.Width / bounds.Height - ratio) < 0.08, label + "等比缩放");
        Check(bounds.X >= 15 && bounds.Y >= 15, label + "透明留白");
    }

    static void Run(string root)
    {
        var directory = Path.Combine(root, "branding");
        var profile = new IconProfile(directory);
        Check(!profile.IsCustom && profile.IconPath is null && profile.Image.IsFrozen, "初次默认图标");
        Check(!Directory.Exists(directory), "构造不创建或覆盖用户文件");
        int changed = 0; profile.Changed += () => changed++;
        var source = Path.Combine(root, "rectangle.png");
        WriteImage(source, Pixels(400, 100, new(0, 0, 400, 100), Colors.Cyan));
        profile.Import(source);
        Centered(profile.Image, 4, "横向矩形");
        Check(profile.IsCustom && Path.IsPathFullyQualified(profile.IconPath!) && changed == 1, "导入后更新路径和事件");
        var oldIcon = profile.IconPath!;
        Check(File.Exists(Path.ChangeExtension(oldIcon, ".png")) && File.Exists(oldIcon), "正式PNG和ICO同时存在");
        Check(new[] { 0, 16, 32, 48, 64, 128 }.All(size =>
        {
            using var icon = size == 0 ? new System.Drawing.Icon(oldIcon) : new System.Drawing.Icon(oldIcon, new System.Drawing.Size(size, size));
            using var bitmap = icon.ToBitmap();
            return icon.Handle != IntPtr.Zero && bitmap.Width > 0 && (size == 0 || bitmap.Width == size && bitmap.Height == size);
        }), "System.Drawing.Icon默认及16至128尺寸均可加载为托盘图标");
        using (var input = File.OpenRead(oldIcon))
        {
            var decoder = BitmapDecoder.Create(input, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            Check(decoder.Frames.Select(f => f.PixelWidth).Order().SequenceEqual(new[] { 16, 32, 48, 64, 128, 256 })
                && decoder.Frames.All(f => f.PixelWidth == f.PixelHeight), "ICO全部六种尺寸WPF可解码");
        }
        using (var input = new BinaryReader(File.OpenRead(oldIcon)))
        {
            Check(input.ReadUInt16() == 0 && input.ReadUInt16() == 1 && input.ReadUInt16() == 6, "ICO标准文件头");
            var offsets = new List<int>();
            for (int i = 0; i < 6; i++) { input.ReadBytes(8); input.ReadInt32(); offsets.Add(input.ReadInt32()); }
            Check(offsets.All(offset => { input.BaseStream.Position = offset; return input.ReadBytes(8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }); }), "ICO每帧为PNG");
        }
        File.Delete(source);
        Check(!File.Exists(source), "导入不锁源文件");
        var reopened = new IconProfile(directory);
        Check(reopened.IsCustom && reopened.IconPath == oldIcon, "重新打开保留自定义图标");
        Centered(reopened.Image, 4, "重开矩形");
        WriteImage(source, Pixels(300, 200, new(7, 140, 80, 40), Colors.Magenta));
        profile.Import(source);
        Centered(profile.Image, 2, "透明偏置裁边");
        Check(profile.IconPath != oldIcon && File.Exists(oldIcon), "hash版本路径变化且保留旧缓存文件");
        var currentPath = profile.IconPath;
        var metadata = Path.Combine(directory, "current.json");
        var currentBytes = File.ReadAllBytes(metadata);
        int before = changed;
        var corrupt = Path.Combine(root, "corrupt.png"); File.WriteAllText(corrupt, "broken image");
        Reject(() => profile.Import(corrupt), "坏图片拒绝");
        var unsupported = Path.Combine(root, "image.svg"); File.WriteAllText(unsupported, "<svg/>");
        Reject(() => profile.Import(unsupported), "不支持的扩展名拒绝");
        WriteImage(corrupt, Pixels(1, 1, new(0, 0, 0, 0), Colors.Transparent));
        Reject(() => profile.Import(corrupt), "完全透明图片拒绝");
        WriteImage(corrupt, Pixels(8193, 1, new(0, 0, 8193, 1), Colors.Red));
        Reject(() => profile.Import(corrupt), "异常尺寸拒绝");
        var oversized = Path.Combine(root, "large.png");
        using (var stream = File.Create(oversized)) stream.SetLength(20 * 1024 * 1024 + 1);
        Reject(() => profile.Import(oversized), "20MB上限");
        Check(profile.IconPath == currentPath && changed == before && File.ReadAllBytes(metadata).SequenceEqual(currentBytes), "验证失败保留当前状态元数据和事件");
        WriteImage(source, Pixels(80, 80, new(0, 0, 80, 80), Colors.Blue));
        int fileCount = Directory.GetFiles(directory, "badge-*").Length;
        using (var locked = new FileStream(metadata, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Reject(() => profile.Import(source), "原子切换失败抛出");
            Reject(profile.Reset, "重置原子切换失败抛出");
        }
        Check(profile.IconPath == currentPath && changed == before && File.ReadAllBytes(metadata).SequenceEqual(currentBytes), "写入失败不改变当前图标");
        Check(Directory.GetFiles(directory, "badge-*").Length == fileCount && !Directory.EnumerateFiles(Path.Combine(directory, "tmp")).Any(), "失败移除新孤立文件及过程临时文件");
        var jpg = Path.Combine(root, "rectangle.jpg");
        WriteImage(jpg, Pixels(60, 180, new(0, 0, 60, 180), Colors.Green), new JpegBitmapEncoder()); profile.Import(jpg);
        Centered(profile.Image, 1d / 3, "JPG纵向矩形");
        var bmp = Path.Combine(root, "rectangle.bmp");
        WriteImage(bmp, Pixels(160, 80, new(0, 0, 160, 80), Colors.Yellow), new BmpBitmapEncoder()); profile.Import(bmp);
        Centered(profile.Image, 2, "BMP");
        var gif = Path.Combine(root, "animation.gif"); var gifEncoder = new GifBitmapEncoder();
        gifEncoder.Frames.Add(BitmapFrame.Create(Pixels(32, 32, new(0, 0, 32, 32), Colors.Red)));
        gifEncoder.Frames.Add(BitmapFrame.Create(Pixels(32, 32, new(0, 0, 32, 32), Colors.Blue)));
        using (var output = File.Create(gif)) gifEncoder.Save(output);
        profile.Import(gif);
        var center = new byte[4]; new FormatConvertedBitmap(profile.Image, PixelFormats.Bgra32, null, 0).CopyPixels(new(256, 256, 1, 1), center, 4, 0);
        Check(center[2] > 200 && center[0] < 20, "GIF只选首帧");
        profile.Import(oldIcon);
        Centered(profile.Image, 4, "ICO最大帧再导入");
        for (byte i = 0; i < 10; i++)
        { WriteImage(source, Pixels(16, 16, new(0, 0, 16, 16), Color.FromRgb(i, 64, 200))); profile.Import(source); }
        Check(Directory.GetFiles(directory, "badge-*").Length <= 16 && !Directory.EnumerateFiles(Path.Combine(directory, "tmp")).Any(), "旧版本有界保留且没有临时杂物");
        profile.Reset();
        Check(!profile.IsCustom && profile.IconPath is null && !new IconProfile(directory).IsCustom, "重置与重开恢复默认");
        File.WriteAllText(metadata, "{bad json"); var badBytes = File.ReadAllBytes(metadata);
        Check(!new IconProfile(directory).IsCustom && File.ReadAllBytes(metadata).SequenceEqual(badBytes), "损坏配置默认回退且不覆盖用户文件");
        File.WriteAllText(metadata, JsonSerializer.Serialize(new { Version = 1, Hash = "../../escape" }));
        Check(!new IconProfile(directory).IsCustom, "元数据路径注入拒绝");
    }
}
