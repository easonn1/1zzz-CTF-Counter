using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OneZzz;

public sealed class IconProfile
{
    const int MaximumBytes = 20 * 1024 * 1024;
    static readonly int[] Sizes = [16, 32, 48, 64, 128, 256];
    readonly string directory;
    readonly BitmapSource defaultImage;
    public BitmapSource Image { get; private set; }
    public string? IconPath { get; private set; }
    public bool IsCustom => IconPath is not null;
    public event Action? Changed;

    public IconProfile(string directory)
    {
        this.directory = Path.GetFullPath(directory);
        defaultImage = BuiltIn("badge-transparent");
        Image = defaultImage;
        try
        {
            var metadata = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(File.ReadAllText(Path.Combine(this.directory, "current.json")));
            if (metadata is null || metadata.GetValueOrDefault("Version").GetInt32() != 1) return;
            var hash = metadata.GetValueOrDefault("Hash").GetString();
            if (!ValidHash(hash)) return;
            var png = AssetPath(hash!, ".png");
            var ico = AssetPath(hash!, ".ico");
            using var pngStream = File.OpenRead(png);
            var image = BitmapFrame.Create(pngStream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            using var icoStream = File.OpenRead(ico);
            var icon = BitmapDecoder.Create(icoStream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            if (image.PixelWidth != 512 || image.PixelHeight != 512 || icon.Frames.Count != Sizes.Length) return;
            image.Freeze(); Image = image; IconPath = ico;
        }
        catch { }
    }

    public void Import(string sourcePath)
    {
        var extension = Path.GetExtension(sourcePath).ToLowerInvariant();
        if (extension is not (".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".ico"))
            throw new ArgumentException("请选择 PNG、JPG、BMP、GIF 或 ICO 图片。");
        var info = new FileInfo(sourcePath);
        if (info.Length is < 1 or > MaximumBytes) throw new ArgumentException("图标文件必须介于 1 字节与 20 MB 之间。");
        var bytes = File.ReadAllBytes(sourcePath);
        if (bytes.Length > MaximumBytes) throw new ArgumentException("图标文件不能超过 20 MB。");
        using var stream = new MemoryStream(bytes, false);
        var probe = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.None);
        var source = extension == ".ico" ? probe.Frames.MaxBy(f => (long)f.PixelWidth * f.PixelHeight)! : probe.Frames[0];
        if (source.PixelWidth is < 1 or > 8192 || source.PixelHeight is < 1 or > 8192 || (long)source.PixelWidth * source.PixelHeight > 16_777_216)
            throw new ArgumentException("图标尺寸不能超过 8192 像素或 1600 万像素。");
        stream.Position = 0;
        var decoded = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        source = extension == ".ico" ? decoded.Frames.MaxBy(f => (long)f.PixelWidth * f.PixelHeight)! : decoded.Frames[0];
        Save(Center(source));
    }

    internal static BitmapSource BuiltIn(string name)
    {
        var image = BitmapFrame.Create(new Uri($"pack://application:,,,/1zzzCTF;component/Assets/{name}.png"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        image.Freeze();
        return image;
    }

    static readonly Lazy<string> HanluLightHash = new(() => ImageHash(EncodePng(BuiltIn("hanlu-light"))));
    internal void UseHanluLight() => Save(BuiltIn("hanlu-light"));
    internal bool IsHanluLight => IconPath is not null && IconPath == AssetPath(HanluLightHash.Value, ".ico");
    static string ImageHash(byte[] png) => Convert.ToHexString(SHA256.HashData(png)).ToLowerInvariant();

    void Save(BitmapSource image)
    {
        var png = EncodePng(image);
        var ico = EncodeIcon(image);
        var hash = ImageHash(png);
        var paths = new[] { AssetPath(hash, ".png"), AssetPath(hash, ".ico") };
        var existed = paths.Select(File.Exists).ToArray();
        try
        {
            WriteAtomic(paths[0], png);
            WriteAtomic(paths[1], ico);
            WriteMetadata(hash);
        }
        catch
        {
            for (int i = 0; i < paths.Length; i++) if (!existed[i]) DeleteQuietly(paths[i]);
            throw;
        }
        Image = image; IconPath = AssetPath(hash, ".ico");
        PruneAssets();
        Changed?.Invoke();
    }

    public void Reset()
    {
        WriteMetadata(null);
        Image = defaultImage; IconPath = null;
        PruneAssets();
        Changed?.Invoke();
    }

    static BitmapSource Center(BitmapSource source)
    {
        var pixels = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        int stride = checked(pixels.PixelWidth * 4), width = pixels.PixelWidth, height = pixels.PixelHeight;
        var bytes = new byte[checked(stride * height)]; pixels.CopyPixels(bytes, stride, 0);
        int left = width, right = -1, top = height, bottom = -1;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                if (bytes[y * stride + x * 4 + 3] > 0)
                { left = Math.Min(left, x); right = Math.Max(right, x); top = Math.Min(top, y); bottom = Math.Max(bottom, y); }
        if (right < left) throw new ArgumentException("这张图片完全透明，请选择可见的图标。");
        var crop = new CroppedBitmap(pixels, new Int32Rect(left, top, right - left + 1, bottom - top + 1));
        double scale = 480d / Math.Max(crop.PixelWidth, crop.PixelHeight);
        double w = crop.PixelWidth * scale, h = crop.PixelHeight * scale;
        return Render(crop, 512, new Rect((512 - w) / 2, (512 - h) / 2, w, h));
    }

    static BitmapSource Render(BitmapSource image, int size, Rect? rectangle = null)
    {
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var drawing = visual.RenderOpen()) drawing.DrawImage(image, rectangle ?? new Rect(0, 0, size, size));
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual); bitmap.Freeze(); return bitmap;
    }

    static byte[] EncodePng(BitmapSource image)
    {
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = new MemoryStream(); encoder.Save(stream); return stream.ToArray();
    }

    static byte[] EncodeIcon(BitmapSource image)
    {
        var frames = Sizes.Select(size => EncodePng(Render(image, size))).ToArray();
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)0); writer.Write((ushort)1); writer.Write((ushort)Sizes.Length);
        int offset = 6 + 16 * Sizes.Length;
        for (int i = 0; i < Sizes.Length; i++)
        {
            writer.Write((byte)(Sizes[i] == 256 ? 0 : Sizes[i])); writer.Write((byte)(Sizes[i] == 256 ? 0 : Sizes[i]));
            writer.Write((byte)0); writer.Write((byte)0); writer.Write((ushort)1); writer.Write((ushort)32);
            writer.Write(frames[i].Length); writer.Write(offset); offset += frames[i].Length;
        }
        foreach (var frame in frames) writer.Write(frame);
        return stream.ToArray();
    }

    string AssetPath(string hash, string extension) => Path.Combine(directory, "badge-" + hash + extension);
    static bool ValidHash(string? hash) => hash is { Length: 64 } && hash.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    void WriteMetadata(string? hash) => WriteAtomic(Path.Combine(directory, "current.json"), Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { Version = 1, Hash = hash })));

    void WriteAtomic(string target, byte[] bytes)
    {
        var temporaryDirectory = Path.Combine(directory, "tmp"); Directory.CreateDirectory(temporaryDirectory);
        var staging = Path.Combine(temporaryDirectory, $"icon-{Guid.NewGuid():N}.tmp");
        try { File.WriteAllBytes(staging, bytes); File.Move(staging, target, true); }
        finally { DeleteQuietly(staging); }
    }

    static void DeleteQuietly(string path) { try { File.Delete(path); } catch { } }

    void PruneAssets()
    {
        try
        {
            var files = Directory.GetFiles(directory, "badge-*.png").Where(p => ValidHash(Path.GetFileNameWithoutExtension(p)[6..]))
                .OrderByDescending(File.GetLastWriteTimeUtc).ToList();
            var keep = files.Take(8).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (IconPath is not null) keep.Add(Path.ChangeExtension(IconPath, ".png"));
            foreach (var file in files.Where(p => !keep.Contains(p)))
            { File.Delete(file); File.Delete(Path.ChangeExtension(file, ".ico")); }
        }
        catch { }
    }
}
