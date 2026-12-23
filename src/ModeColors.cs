using System.Windows;

namespace OneZzz;

// 两个静态色板按窗口/页面作用域切换，控件用DynamicResource跟随。
internal static class ModeColors
{
    public static void Apply(FrameworkElement owner, bool study)
    {
        var uri = new Uri($"/1zzzCTF;component/Themes/{(study ? "Study" : "Ctf")}Colors.xaml", UriKind.Relative);
        var dictionaries = owner.Resources.MergedDictionaries;
        var previous = dictionaries.FirstOrDefault(d => d.Source?.OriginalString.Contains("Colors.xaml") == true);
        if (previous?.Source == uri) return;
        if (previous is not null) dictionaries.Remove(previous);
        dictionaries.Add(new ResourceDictionary { Source = uri });
    }
}
