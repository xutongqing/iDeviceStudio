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
    public const string White = "#FFFFFF", Blue = "#285FE6", Green = "#1BC58B", Red = "#C93146";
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
    private string Ink => Dark ? "#F4F6FC" : "#182139";
    private string Body => Dark ? "#C8D0E0" : "#43506B";
    internal string Muted => Dark ? "#A7B2C8" : "#56667F";
    internal string Soft => Dark ? "#2A3040" : "#F0F3F9";
    internal string Surface => Dark ? "#1D222F" : White;
    internal string CanvasColor => Dark ? "#10141E" : "#F4F6FB";
    private string Rule => Dark ? "#30384A" : "#E5EAF3";
    internal string Accent => Dark ? "#96BCFF" : "#2055CE";
    internal string Tint => Dark ? "#243B67" : "#E6EEFF";
    internal string Good => Dark ? "#64EBBC" : "#046B51";
    internal string Positive => Dark ? "#183F3C" : "#DFF8F0";
    internal string Violet => Dark ? "#C2ADFF" : "#6742C7";
    internal string Lavender => Dark ? "#383154" : "#F0EBFF";
    private string Selected => Dark ? "#414C62" : White;
    private string Veil => Dark ? "#99010714" : "#55202B48";
    private bool Compact => ClientSize.Width < 1030 || ClientSize.Height < 720;
    private int Inset => Compact ? 16 : 24;
    private int Gap => Compact ? 12 : 16;

    private TextBlock Text(string message, double size = 14, string? color = null, bool bold = false, bool wrap = false) => new()
    {
        Text = message, FontSize = size, Foreground = Brush(color ?? Ink), VerticalAlignment = VerticalAlignment.Center,
        FontWeight = bold ? FontWeight.SemiBold : FontWeight.Regular, TextTrimming = TextTrimming.CharacterEllipsis,
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap
    };

    private Button Button(string label, string icon, Action action, string kind = "", string? tip = null, double size = 17)
    {
        string color = kind switch { "primary" or "danger" => White, "active" or "link" => Accent,
            "selected" => Ink, "remove" => Dark ? "#FF9EA9" : "#B01F35", _ => Body };
        string bg = kind switch { "primary" => Blue, "danger" => Red, "active" => Tint, "surface" => Surface,
            "soft" => Soft, "selected" => Selected, "remove" => Dark ? "#442734" : "#FFEEF1", _ => "Transparent" };
        var parts = Line(8);
        if (icon.Length > 0) parts.Children.Add(Glyph(icon, color, size));
        if (label.Length > 0) parts.Children.Add(Text(label, kind == "remove" ? 13 : 14, color, kind != "nav"));
        Button button = new() { Content = parts, Background = Brush(bg), Foreground = Brush(color), MinHeight = 36 };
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

    private Border Card(Control content, int? inset = null)
    {
        var b = Box(content, Surface, 18, inset ?? Inset);
        b.BoxShadow = BoxShadows.Parse(Dark ? "0 4 12 0 #16000000" : "0 4 14 0 #070F295B");
        b.BorderBrush = Brush(Rule);
        b.BorderThickness = new(1);
        return b;
    }

    private Border Divider() => new() { Height = 1, Background = Brush(Rule) };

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

    private Border IllustratedBanner(string artwork, Control intro, double height)
    {
        var scene = new Panel { Height = height };
        scene.Children.Add(ArtImage(Dark ? "Night" : "Day", stretch: Avalonia.Media.Stretch.Fill));
        scene.Children.Add(ArtImage(artwork, height).Place(Right).Pad(0, 0, Compact ? 16 : 36));
        scene.Children.Add(intro.Place(Left).Pad(Compact ? 24 : 36, 0, Compact ? 304 : 380));
        var banner = Box(scene, Tint, 20);
        banner.ClipToBounds = true;
        return banner;
    }

    private TextBox Search(string hint, string value, Action<string> changed)
    {
        var box = new TextBox
        {
            Watermark = hint, Text = value, FontSize = 14, Height = 40,
            InnerLeftContent = Glyph("search", Muted, 18).Pad(12, 0),
            Foreground = Brush(Ink), Background = Brush(Soft), BorderBrush = Brushes.Transparent,
            BorderThickness = new(1), Padding = new(8, 0)
        };
        // The Fluent template halves the opacity of the input foreground for hints.
        box.TemplateApplied += (_, e) =>
        {
            if (e.NameScope.Find("PART_Watermark") is not TextBlock watermark) return;
            watermark.Foreground = Brush(Muted);
            watermark.Opacity = 1;
        };
        Avalonia.Automation.AutomationProperties.SetName(box, hint);
        box.TextChanged += (_, _) =>
        {
            if (Avalonia.VisualTree.VisualExtensions.IsAttachedToVisualTree(box))
                changed(box.Text ?? "");
        };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Escape) { box.Clear(); e.Handled = true; }
        };
        return box;
    }

    private Border Segments(params Button[] buttons)
    {
        var strip = new UniformGrid { Columns = buttons.Length };
        foreach (var button in buttons)
        {
            button.CornerRadius = new(8);
            button.MinHeight = 34;
            button.Padding = new(12, 4);
            strip.Children.Add(button.Place(HorizontalAlignment.Stretch));
        }
        return Box(strip, Soft, 11, 3).Place(HorizontalAlignment.Stretch);
    }

    private Control Empty(string icon, string title, string description) =>
        Stack(8, Box(Glyph(icon, Accent, 26), Tint, 16, 15).Place(Center).Pad(0, 0, 0, 6),
            Text(title, 16, bold: true).Place(Center), Text(description, 13, Muted).Place(Center))
            .Place(Center).Pad(0, Compact ? 36 : 68);

    private Control PanelTitle(string title, string icon, string? fg = null, string? bg = null) =>
        Line(10, Box(Glyph(icon, fg ?? Accent, 18), bg ?? Tint, 10, 7), Text(title, 16, bold: true));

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
