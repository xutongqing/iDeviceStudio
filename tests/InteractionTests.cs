using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using iDeviceStudio;
using Xunit;

public class InteractionTests
{
    private static void Click(Window window, string name)
    {
        var button = window.GetVisualDescendants().OfType<Button>()
            .Single(b => AutomationProperties.GetName(b) == name);
        Assert.True(button.IsEffectivelyEnabled);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.UpdateLayout();
    }

    private static bool Shows(Window window, string value) => window.GetVisualDescendants()
        .OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == value);

    private static async Task Query(Window window, string term)
    {
        var input = window.GetVisualDescendants().OfType<TextBox>().Single();
        input.Text = term;
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        window.UpdateLayout();
    }

    private static void Render(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("STUDIO_RENDER_DIR") is not { } destination) return;
        Directory.CreateDirectory(destination);
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        frame.Save(Path.Combine(destination, name + ".png"));
    }

    [AvaloniaFact]
    public async Task IndependentViewerStaysOpenUntilTheHostFinishesStopping()
    {
        var host = new MainWindow(true, false, autoDetect: false);
        host.Show();
        int stops = 0;
        var viewer = new MirrorWindow("iPhone XS", host, () => stops++, new Button { Content = "停止投屏" });
        try
        {
            viewer.Show();
            viewer.SetStats("738 × 1600  ·  45.0 FPS");
            viewer.UpdateLayout();
            var pin = viewer.GetVisualDescendants().OfType<CheckBox>().Single();
            pin.IsChecked = true;
            Assert.True(viewer.Topmost);
            await host.Navigate(MainWindow.Page.Files);
            Assert.True(Shows(viewer, "738 × 1600  ·  45.0 FPS"));
            Assert.Equal(0, stops);
            viewer.Close();
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.Equal(1, stops);
            Assert.True(viewer.IsVisible);
            viewer.ShowStatus("正在恢复 Apple 驱动…");
            Assert.True(Shows(viewer, "正在恢复 Apple 驱动…"));
            viewer.Release();
            Assert.False(viewer.IsVisible);
            Assert.Equal(1, stops);
        }
        finally
        {
            if (viewer.IsVisible) viewer.Release();
            host.Close();
        }
    }

    [AvaloniaFact]
    public async Task DirectorySearchSurvivesViewAndThemeButResetsOnOpen()
    {
        var window = new MainWindow(true, false) { Width = 948, Height = 640 };
        window.Show();
        try
        {
            await window.Navigate(MainWindow.Page.Files);
            window.UpdateLayout();
            Click(window, "列表视图");
            Assert.True(Shows(window, "修改时间"));
            Render(window, "List");
            await Query(window, " dcIM ");
            Assert.True(Shows(window, "1 项"));
            Assert.False(Shows(window, "PhotoData"));
            Click(window, "深色");
            Assert.Equal(ThemeVariant.Dark, window.ActualThemeVariant);
            Assert.True(Shows(window, "1 项"));
            Click(window, "网格视图");
            Assert.False(Shows(window, "修改时间"));
            Click(window, "打开 DCIM");
            Assert.True(Shows(window, "example.txt"));
            Render(window, "Subfolder");
            Click(window, "媒体目录");
            Assert.True(Shows(window, "PhotoData"));
            await Query(window, "empty search");
            Assert.True(Shows(window, "没有匹配的文件"));
            Render(window, "EmptySearch");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task HelpSearchMatchesAnswersAndSupportsCollapse()
    {
        var window = new MainWindow(true, false);
        window.Show();
        try
        {
            await window.Navigate(MainWindow.Page.Help);
            window.UpdateLayout();
            await Query(window, "ffmpeg");
            const string question = "投屏没有画面，或无法录像？";
            Assert.True(Shows(window, question));
            Assert.False(Shows(window, "如何通过 Wi-Fi 连接？"));
            bool HasAnswer() => window.GetVisualDescendants().OfType<TextBlock>()
                .Any(t => t.IsEffectivelyVisible && t.Text?.Contains("libx264") == true);
            Assert.True(HasAnswer());
            Click(window, question);
            Assert.False(HasAnswer());
            Click(window, "深色");
            Assert.False(HasAnswer());
            Click(window, question);
            Assert.True(HasAnswer());
            await Query(window, "none here");
            Assert.True(Shows(window, "没有找到相关问题"));
            await Query(window, "");
            Assert.True(Shows(window, "如何通过 Wi-Fi 连接？"));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void DisconnectedOffersDemoAndEscapeDismissesChooser()
    {
        var window = new MainWindow(savePreferences: false, autoDetect: false) { Width = 948, Height = 640 };
        window.Show();
        try
        {
            foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                window.RequestedThemeVariant = theme;
                window.UpdateLayout();
                Assert.True(Shows(window, "等待连接"));
                Render(window, $"Welcome-{theme}");
                Click(window, "切换设备");
                Assert.True(Shows(window, "取消"));
                Render(window, $"Chooser-{theme}");
                window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
                window.UpdateLayout();
                Assert.False(Shows(window, "取消"));
            }
            Click(window, "体验演示");
            Assert.True(Shows(window, "演示模式"));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void DashboardFitsBothWindowSizesWithoutScrolling()
    {
        var window = new MainWindow(true, false);
        window.Show();
        try
        {
            foreach (var size in new[] { new Size(1160, 780), new Size(948, 640) })
            {
                window.Width = size.Width;
                window.Height = size.Height;
                window.UpdateLayout();
                var dashboard = window.GetVisualDescendants().OfType<ScrollViewer>()
                    .Single(v => v.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "电池电量"));
                Assert.True(dashboard.Extent.Height <= dashboard.Viewport.Height + 1,
                    $"{size} needs {dashboard.Extent.Height} but has {dashboard.Viewport.Height}");
            }
        }
        finally { window.Close(); }
    }
}
