using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace iDeviceStudio;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
#if STUDIO_VIDEO
        if (OperatingSystem.IsWindows() && args is [SharedQuickTime.Switch or SharedQuickTime.Repair, var device, var nonce])
            return SharedQuickTime.Run(device, nonce, args[0] == SharedQuickTime.Repair);
        if (OperatingSystem.IsWindows() && args is [UsbDriver.InstallSwitch, var id])
            return (int)UsbDriver.Install(id);
#endif
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect().WithInterFont();
}

public sealed class App : Application
{
    public override void Initialize()
    {
        Name = "iDeviceStudio";
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow(desktop.Args?.Contains("--demo") == true);
        base.OnFrameworkInitializationCompleted();
    }
}
