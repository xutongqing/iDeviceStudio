using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using iDeviceStudio;
using Xunit;

public class DesignTests
{
    // Compare opaque sRGB text/background pairs without rounding the WCAG ratio.
    private static double Luminance(string value)
    {
        var c = Color.Parse(value);
        static double Linear(byte v)
        {
            double n = v / 255d;
            return n <= 0.04045 ? n / 12.92 : Math.Pow((n + 0.055) / 1.055, 2.4);
        }
        return .2126 * Linear(c.R) + .7152 * Linear(c.G) + .0722 * Linear(c.B);
    }

    private static void Readable(string text, string background)
    {
        double a = Luminance(text), b = Luminance(background);
        double contrast = (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
        Assert.True(contrast >= 4.5, $"{text} on {background}: {contrast:F3}");
    }

    [AvaloniaFact]
    public void SmallLabelsAndActionColorsHaveContrast()
    {
        Readable(UI.White, UI.Blue);
        Readable(UI.White, UI.Red);
        var window = new MainWindow(true, false);
        window.Show();
        try
        {
            foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                window.RequestedThemeVariant = theme;
                Assert.Equal(theme, window.ActualThemeVariant);
                Readable(window.Muted, window.Surface);
                Readable(window.Muted, window.CanvasColor);
                Readable(window.Muted, window.Soft);
                Readable(window.Good, window.Surface);
                Readable(window.Accent, window.Tint);
                Readable(window.Accent, window.Surface);
                Readable(window.Good, window.Positive);
                Readable(window.Violet, window.Lavender);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task SearchHintsUseTheSameContrastAsSecondaryText()
    {
        var window = new MainWindow(true, false);
        window.Show();
        try
        {
            foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            foreach (var page in new[] { MainWindow.Page.Files, MainWindow.Page.Help, MainWindow.Page.Apps })
            {
                window.RequestedThemeVariant = theme;
                await window.Navigate(page);
                window.UpdateLayout();
                var input = window.GetVisualDescendants().OfType<TextBox>().Single();
                var hint = input.GetVisualDescendants().OfType<TextBlock>()
                    .Single(t => t.IsEffectivelyVisible && t.Text == input.Watermark);
                Assert.Equal(1, hint.Opacity);
                var text = Assert.IsAssignableFrom<ISolidColorBrush>(hint.Foreground);
                var background = Assert.IsAssignableFrom<ISolidColorBrush>(input.Background);
                Readable(text.Color.ToString(), background.Color.ToString());
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task StudioButtonsHaveDesktopPointerTargets()
    {
        var window = new MainWindow(true, false) { Width = 948, Height = 640 };
        window.Show();
        try
        {
            foreach (var page in Enum.GetValues<MainWindow.Page>())
            {
                await window.Navigate(page);
                window.UpdateLayout();
                var buttons = window.GetVisualDescendants().OfType<Button>()
                    .Where(b => b.IsEffectivelyVisible && b.Classes.Contains("studioAction")).ToList();
                Assert.NotEmpty(buttons);
                foreach (var button in buttons)
                {
                    double min = AutomationProperties.GetName(button) is "复制完整UDID" or "复制完整序列号" or "刷新" ? 36 : 28;
                    Assert.True(button.Bounds.Width >= min && button.Bounds.Height >= min,
                        $"{page}: {AutomationProperties.GetName(button)} {button.Bounds.Size}");
                }
            }
        }
        finally { window.Close(); }
    }
}
