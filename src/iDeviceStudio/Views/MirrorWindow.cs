namespace iDeviceStudio;

// The phone view lives independently of the main window's navigation and
// theme rebuilds. A single owner (MainWindow) disposes each decoded bitmap.
internal sealed class MirrorWindow : Window
{
    private readonly Image display = new() { Stretch = Avalonia.Media.Stretch.Uniform };
    private readonly TextBlock message;
    private readonly TextBlock stats;
    private bool released;

    public MirrorWindow(string model, Window host, Action stop, Button stopButton)
    {
        Title = $"{model} · 实时投屏";
        Icon = host.Icon;
        FontFamily = host.FontFamily;
        Background = Brush("#080D18");
        MinWidth = 300;
        MinHeight = 360;
        var screen = host.Screens.ScreenFromWindow(host);
        Height = Math.Clamp(screen == null ? 760 : screen.WorkingArea.Height / screen.Scaling - 100, 390, 840);
        Width = Math.Max(330, (Height - 68) * .49);
        if (screen != null)
        {
            var area = screen.WorkingArea;
            var scale = screen.Scaling;
            Position = new PixelPoint(area.Right - (int)((Width + 16) * scale),
                area.Y + Math.Max(0, (area.Height - (int)(Height * scale)) / 2 - 16));
        }
        message = new TextBlock
        {
            Foreground = Brush("#D4DFF7"), FontSize = 14, TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap, Margin = new(22),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        stats = new TextBlock
        {
            Foreground = Brush("#D4DFF7"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis, Text = "正在连接…"
        };
        var pin = new CheckBox { Content = "置顶", FontSize = 13, Foreground = Brush(White) };
        pin.IsCheckedChanged += (_, _) => Topmost = pin.IsChecked == true;
        var footer = Columns("*,Auto,Auto", stats, pin.Pad(6, 0, 10), stopButton);
        Content = Rows("*,Auto", new Panel { Children = { display, message } },
            Box(footer, "#151D30", 0, 10));
        Closing += (_, e) =>
        {
            if (released) return;
            e.Cancel = true;
            Dispatcher.UIThread.Post(stop);
        };
    }

    internal void SetFrame(Bitmap bitmap)
    {
        message.IsVisible = false;
        display.Source = bitmap;
    }

    internal void SetStats(string value) => stats.Text = value;

    internal void ShowStatus(string text)
    {
        message.Text = text;
        message.IsVisible = true;
        display.Source = null;
    }

    internal void Reveal()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    internal void Release()
    {
        released = true;
        display.Source = null;
        Close();
    }
}
