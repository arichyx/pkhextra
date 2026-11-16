using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using PKHeXMac.Views;

namespace PKHeXMac;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .With(new MacOSPlatformOptions { DisableDefaultApplicationMenuItems = false })
        // 全局默认用苹方，弹窗、下拉、提示等新窗口里的中文才不会变成方块
        .With(new FontManagerOptions
        {
            DefaultFamilyName = "PingFang SC",
            FontFallbacks =
            [
                new FontFallback { FontFamily = new Avalonia.Media.FontFamily("Hiragino Sans GB") },
                new FontFallback { FontFamily = new Avalonia.Media.FontFamily("Apple Symbols") },
            ],
        })
        .LogToTrace();
}

public sealed class App : Application
{
    public override void Initialize()
    {
        Name = "PKHeX Mac";
        RequestedThemeVariant = ThemeVariant.Default; // 跟随系统深色/浅色
        Styles.Add(new FluentTheme());
        Core.Names.Init();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            desktop.MainWindow = window;
            var path = desktop.Args?.FirstOrDefault(a => File.Exists(a));
            if (path is not null)
                window.Opened += (_, _) => _ = window.OpenSave(path);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
