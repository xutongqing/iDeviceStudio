using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.VisualTree;
using iDeviceStudio;
using iDeviceStudio.Services;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(StudioTests))]

public class StudioTests
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia().WithInterFont().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    [Fact]
    public void ValidatesReportedStorage()
    {
        Assert.Null(Space.Create(100, 80, 81));
        Assert.Null(Space.Create(100, 80, null));
        Assert.Null(Space.Create(100, 80, -1));
        var disk = Space.Create(100, 80, 40)!;
        Assert.Equal(60, disk.Percent);
        Assert.Equal(20, disk.System);
        Assert.Equal(0, Space.Create(null, 85, 85)!.Percent);
        Assert.Equal(100, Space.Create(null, 85, 0)!.Percent);
    }

    [Theory]
    [InlineData("  ORBIT ", 1, true)]
    [InlineData("example.", 2, false)]
    [InlineData("EXAMPLE.orbit", 0, true)]
    public void SearchesNameOrIdWithinCategory(string term, int category, bool found) =>
        Assert.Equal(found, Examples.Apps[0].Matches(term, category));

    [Fact]
    public void DistinguishesRoutesAndMasksId()
    {
        var target = Examples.Phone.Target;
        Assert.NotEqual(target, target with { Route = iMobileDevice.Managed.Usbmuxd.UsbmuxdConnectionType.Network });
        Assert.DoesNotContain(target.Id, target.Hint);
    }

    [AvaloniaFact]
    public async Task SearchAndCategoryFilterWorkTogether()
    {
        var window = new MainWindow(true, false);
        window.Show();
        try
        {
            await window.Navigate(MainWindow.Page.Apps);
            window.UpdateLayout();
            var box = window.GetVisualDescendants().OfType<TextBox>().Single();
            box.Text = "ORBIT";
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.Background);
            window.UpdateLayout();
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "共 1 个应用");
            var system = window.GetVisualDescendants().OfType<Button>()
                .Single(b => Avalonia.Automation.AutomationProperties.GetName(b) == "系统");
            system.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "没有匹配的应用");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void DeviceDialogDisablesBackgroundAndCanBeDismissed()
    {
        var window = new MainWindow(true, false);
        window.Show();
        try
        {
            window.UpdateLayout();
            Button Named(string name) => window.GetVisualDescendants().OfType<Button>()
                .Single(b => Avalonia.Automation.AutomationProperties.GetName(b) == name);
            var trigger = Named("切换设备");
            trigger.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            Assert.False(trigger.IsEffectivelyEnabled);
            Named("取消").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            Assert.True(trigger.IsEffectivelyEnabled);
        }
        finally { window.Close(); }
    }

    [Fact]
    public async Task NeverUninstallSystemApplications()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Devices.UninstallAsync(Examples.Phone.Target, Examples.Apps.First(a => !a.User), CancellationToken.None));
    }

    [AvaloniaFact]
    public async Task DemoRendersEveryPage()
    {
        var window = new MainWindow(true, false);
        window.Show();
        try
        {
            var destination = Environment.GetEnvironmentVariable("STUDIO_RENDER_DIR");
            foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                window.RequestedThemeVariant = theme;
                foreach (var page in Enum.GetValues<MainWindow.Page>())
                {
                    await window.Navigate(page);
                    window.UpdateLayout();
                    var text = window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
                    Assert.Contains("演示模式", text);
                    Assert.DoesNotContain(Examples.Phone.Serial, text);
                    Assert.DoesNotContain(Examples.Phone.Target.Id, text);
                    if (page == MainWindow.Page.Apps) Assert.Contains("com.example.orbit", text);
                    if (page == MainWindow.Page.Files) Assert.Contains("DCIM", text);
                    if (destination == null) continue;
                    Directory.CreateDirectory(destination);
                    using var frame = window.CaptureRenderedFrame();
                    Assert.NotNull(frame);
                    frame.Save(Path.Combine(destination, $"{page}-{theme}.png"));
                }
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task CompactWindowKeepsNavigationVisible()
    {
        var window = new MainWindow(true, false) { Width = 948, Height = 640 };
        window.Show();
        try
        {
            foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            foreach (var page in Enum.GetValues<MainWindow.Page>())
            {
                window.RequestedThemeVariant = theme;
                await window.Navigate(page);
                window.UpdateLayout();
                var buttons = window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible)
                    .Where(b => b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "连接帮助")).ToArray();
                Assert.NotEmpty(buttons);
                foreach (var button in buttons)
                {
                    var point = button.TranslatePoint(new Point(0, button.Bounds.Height), window);
                    Assert.True(button.Bounds.Width >= 44 && point?.Y <= window.ClientSize.Height);
                }
                if (Environment.GetEnvironmentVariable("STUDIO_RENDER_DIR") is { } destination)
                {
                    Directory.CreateDirectory(destination);
                    using var frame = window.CaptureRenderedFrame();
                    frame!.Save(Path.Combine(destination, $"{page}-Small-{theme}.png"));
                }
            }
        }
        finally { window.Close(); }
    }
}

public class HardwareTests
{
    private sealed class UsbFactAttribute : FactAttribute
    {
        public UsbFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("STUDIO_USB_TEST") != "1")
                Skip = "Set STUDIO_USB_TEST=1 with one paired USB device to run.";
        }
    }

    [UsbFact]
    public async Task ReadOnlyUsbCheckIfRequested()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var usb = (await Devices.FindAsync(timeout.Token)).Where(t => !t.Wifi).ToArray();
        Assert.True(usb.Length == 1, $"需要一台 USB 设备，当前有 {usb.Length} 台");
        var phone = await Devices.DescribeAsync(usb[0], timeout.Token);
        Assert.False(string.IsNullOrEmpty(phone.Model));
        Assert.NotNull(phone.Space);
        Assert.NotNull(phone.Battery);
        Assert.True((await Devices.ApplicationsAsync(usb[0], timeout.Token)).Length > 0);
        Assert.True((await Devices.BrowseAsync(usb[0], "/", timeout.Token)).Length > 0);
    }
}
