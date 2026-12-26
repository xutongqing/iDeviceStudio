global using Avalonia;
global using Avalonia.Controls;
global using Avalonia.Controls.Primitives;
global using Avalonia.Layout;
global using Avalonia.Media;
global using Avalonia.Media.Imaging;
global using Avalonia.Platform;
global using Avalonia.Platform.Storage;
global using Avalonia.Threading;
global using iDeviceStudio.Services;
global using static Avalonia.Layout.HorizontalAlignment;
global using static iDeviceStudio.UI;

namespace iDeviceStudio;

internal static class UI
{
    public const string White = "#FFFFFF", Blue = "#2F67E8", Green = "#1BC58B", Red = "#D33145";
    private static readonly Dictionary<string, Bitmap> Art = [];
    public static IBrush Brush(string color) => SolidColorBrush.Parse(color);

    public static T Place<T>(this T control, HorizontalAlignment horizontal, VerticalAlignment vertical = VerticalAlignment.Center) where T : Control
    {
        control.HorizontalAlignment = horizontal;
        control.VerticalAlignment = vertical;
        return control;
    }

    public static T Pad<T>(this T control, double x, double y, double right = 0, double bottom = 0) where T : Control
    {
        control.Margin = new(x, y, right, bottom);
        return control;
    }

    public static Image ArtImage(string name, double height = double.NaN, Avalonia.Media.Stretch stretch = Avalonia.Media.Stretch.Uniform)
    {
        if (!Art.TryGetValue(name, out var asset))
            Art[name] = asset = new Bitmap(AssetLoader.Open(new($"avares://iDeviceStudio/Assets/{name}.png")));
        var image = new Image { Source = asset, Height = height, Stretch = stretch };
        RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
        return image;
    }

    public static Grid Columns(string sizes, params Control[] children) => LayoutGrid(true, sizes, children);
    public static Grid Rows(string sizes, params Control[] children) => LayoutGrid(false, sizes, children);
    private static Grid LayoutGrid(bool across, string sizes, Control[] children)
    {
        Grid g = new();
        if (across) g.ColumnDefinitions = new(sizes); else g.RowDefinitions = new(sizes);
        for (int i = 0; i < children.Length; i++)
        {
            if (across) Grid.SetColumn(children[i], i); else Grid.SetRow(children[i], i);
            g.Children.Add(children[i]);
        }
        return g;
    }

    public static StackPanel Stack(double gap, params Control[] children)
    {
        StackPanel panel = new() { Spacing = gap };
        panel.Children.AddRange(children);
        return panel;
    }

    public static StackPanel Line(double gap, params Control[] children)
    {
        var panel = Stack(gap, children);
        panel.Orientation = Orientation.Horizontal;
        panel.VerticalAlignment = VerticalAlignment.Center;
        return panel;
    }

    public static Border Box(Control? content, string color, double radius = 12, double pad = 0) =>
        new() { Child = content, Background = Brush(color), CornerRadius = new(radius), Padding = new(pad) };

    public static ScrollViewer Scroll(Control content) => new()
    {
        Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto
    };

    public static Control Glyph(string key, string color, double size = 18)
    {
        var path = new Avalonia.Controls.Shapes.Path
        {
            Stroke = Brush(color), StrokeThickness = 1.8, StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round, Data = Geometry.Parse(Icons.Paths[key])
        };
        return new Viewbox { Width = size, Height = size, Child = new Canvas { Width = 24, Height = 24, Children = { path } } };
    }
}

internal sealed partial class MainWindow
{
    private bool Dark => ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
    private string Ink => Dark ? "#F1F5FF" : "#18233B";
    private string Body => Dark ? "#C5D1EA" : "#44536D";
    internal string Muted => Dark ? "#9CAECB" : "#5C6E88";
    internal string Soft => Dark ? "#242E41" : "#F1F5FB";
    internal string Surface => Dark ? "#1C2535" : White;
    internal string CanvasColor => Dark ? "#121A28" : "#F5F7FB";
    private string Rule => Dark ? "#2B374C" : "#E9EDF5";
    internal string Accent => Dark ? "#8AB4FF" : "#2661E2";
    internal string Tint => Dark ? "#223A64" : "#EAF1FF";
    internal string Good => Dark ? "#52E6B0" : "#067951";

    private TextBlock Text(string message, double size = 14, string? color = null, bool bold = false, bool wrap = false) => new()
    {
        Text = message, FontSize = size, Foreground = Brush(color ?? Ink), VerticalAlignment = VerticalAlignment.Center,
        FontWeight = bold ? FontWeight.SemiBold : FontWeight.Regular, TextTrimming = TextTrimming.CharacterEllipsis,
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap
    };

    private Button Button(string label, string icon, Action action, string kind = "", string? tip = null, double size = 17)
    {
        string color = kind switch { "primary" or "danger" => White, "active" or "link" => Accent, _ => Body };
        string bg = kind switch { "primary" => Blue, "danger" => Red, "active" => Tint, "surface" => Surface,
            "soft" => Soft, _ => "Transparent" };
        var parts = Line(8);
        if (icon.Length > 0) parts.Children.Add(Glyph(icon, color, size));
        if (label.Length > 0) parts.Children.Add(Text(label, 14, color, true));
        Button button = new() { Content = parts, Background = Brush(bg), Foreground = Brush(color), MinHeight = 34 };
        button.Classes.Add("studioAction");
        if (kind.Length != 0) button.Classes.Add(kind);
        if (label.Length == 0)
        {
            button.Padding = new(8);
            button.MinWidth = button.MinHeight = 36;
        }
        if (tip != null) ToolTip.SetTip(button, tip);
        Avalonia.Automation.AutomationProperties.SetName(button, tip ?? label);
        button.Click += (_, _) => action();
        return button;
    }

    private Border Card(Control content, int inset = 24)
    {
        var b = Box(content, Surface, 19, inset);
        b.BoxShadow = BoxShadows.Parse("0 3 14 0 #070F295B");
        b.BorderBrush = Brush(Rule);
        b.BorderThickness = new(1);
        return b;
    }

    private Border Divider() => new() { Height = 1, Background = Brush(Rule) };
    private Control Heading(string label, string icon) => Line(9, Glyph(icon, Accent, 20), Text(label, 17, Ink, true));

    private Control Notice(string title, string message, string icon = "info") =>
        Card(Columns("Auto,*", Box(Glyph(icon, Accent, 22), Tint, 13, 13).Place(Left),
            Stack(7, Text(title, 16, Ink, true), Text(message, 14, Muted, wrap: true)).Pad(16, 0)));

    private Border Badge(string name, string fg, string bg)
    {
        var b = Box(Line(7, new Border { CornerRadius = new(5), Height = 7, Width = 7, Background = Brush(fg) },
            Text(name, 12, fg, true)), bg, 20);
        b.Padding = new(11, 5);
        return b.Place(Left);
    }

    private const int PageLength = 40;

    private Control Pager(int count, int index, Action<int> change)
    {
        if (count <= PageLength) return new Border();
        int last = (count - 1) / PageLength;
        var prev = Button("", "back", () => change(index - 1), "soft", "上一页");
        var next = Button("", "chevron", () => change(index + 1), "soft", "下一页");
        prev.IsEnabled = index > 0;
        next.IsEnabled = index < last;
        return Line(12, prev, Text($"{index + 1} / {last + 1}", 13, Body), next);
    }
}
