using System.Runtime.InteropServices;

namespace OneZzz;

public static class DesktopIcons
{
    // 只修改目标为本应用的快捷方式，保留名称、启动参数和工作目录。
    public static int Update(string executable, string iconPath, string? desktop = null)
    {
        desktop ??= Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("Windows快捷方式服务不可用。");
        dynamic shell = Activator.CreateInstance(shellType)!;
        int updated = 0;
        try
        {
            foreach (var path in Directory.EnumerateFiles(desktop, "*.lnk"))
            {
                dynamic link = shell.CreateShortcut(path);
                try
                {
                    if (!string.Equals((string)link.TargetPath, executable, StringComparison.OrdinalIgnoreCase)) continue;
                    link.IconLocation = iconPath + ",0"; link.Save(); updated++;
                    SHChangeNotify(0x2000, 0x5, path, IntPtr.Zero);
                }
                finally { Marshal.FinalReleaseComObject(link); }
            }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
        return updated;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern void SHChangeNotify(uint eventId, uint flags, string item, IntPtr other);
}
