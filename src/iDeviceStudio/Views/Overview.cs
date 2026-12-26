using iDeviceStudio.Services;

namespace iDeviceStudio;

internal sealed partial class MainWindow
{
    private Border? hero;
    private Image? illustration;

    private void FitHero()
    {
        if (hero == null || illustration == null) return;
        double height = Compact ? Math.Clamp(ClientSize.Height - 412, 208, 256) : Math.Clamp(ClientSize.Height - 496, 220, 332);
        hero.Height = height;
        illustration.Height = Math.Min(height, (ClientSize.Width - 563) * .635);
    }

    private Control Hero()
    {
        var scene = new Panel { ClipToBounds = true };
        scene.Children.Add(ArtImage(Dark ? "Night" : "Day", stretch: Avalonia.Media.Stretch.Fill));
        var devices = ArtImage("Devices", 266).Place(Right, VerticalAlignment.Bottom);
        scene.Children.Add(devices);
        var intro = Stack(0);
        if (phone is { } p)
        {
            intro.Children.Add(Badge(demo ? "演示设备" : "已连接", demo ? Accent : Good,
                demo ? (Dark ? "#1F3153" : "#EDFFFFFF") : Positive));
            intro.Children.Add(Text(p.Model, Compact ? 30 : 37, bold: true).Pad(0, 12, 0, 6));
            intro.Children.Add(Line(11, Text("iOS " + p.Version, 15, Body), Text("·", 16, Muted),
                Line(6, Glyph(p.Target.Wifi ? "wifi" : "usb", Body, 16), Text(p.Target.Link + " 连接", 14, Body))));
            intro.Children.Add(Line(12, Button("实时投屏", "cast", async () => await Navigate(Page.Mirror), "primary"),
                Button("应用管理", "apps", async () => await Navigate(Page.Apps), "surface")).Pad(0, Compact ? 18 : 28));
        }
        else
        {
            intro.Children.Add(Badge("等待连接", Accent, Dark ? Tint : White));
            intro.Children.Add(Text("连接你的 iPhone", 32, bold: true).Pad(0, 13, 0, 7));
            intro.Children.Add(Text("用数据线连接电脑，解锁后轻点「信任」。", 14, Body, wrap: true));
            intro.Children.Add(Line(12,
                targets.Length > 0 ? Button("选择设备", "phone", Choose, "primary") : Button("重新检测", "refresh", Refresh, "primary"),
                Button("体验演示", "screen", () => SelectDevice(null, true), "surface")).Pad(0, 25));
        }
        scene.Children.Add(intro.Place(Left).Pad(Compact ? 24 : 36, 0, 312));
        var banner = Box(scene, Tint, 20);
        banner.ClipToBounds = true;
        hero = banner;
        illustration = devices;
        FitHero();
        return banner;
    }

    private Control Overview()
    {
        var banner = Hero();
        if (phone is not { } p)
        {
            var guide = Stack(Gap, banner);
            if (connectionProblem != null) guide.Children.Add(Notice("连接提示", connectionProblem));
            var steps = Stack(0, Columns("*,Auto", PanelTitle("首次连接", "usb"),
                Button("连接帮助", "chevron", async () => await Navigate(Page.Help), "link")));
            int step = 0;
            foreach (var (title, description) in new[]
            {
                ("连接设备", "用支持数据传输的线缆将 iPhone 接到这台电脑。"),
                ("确认信任", "在访达或 Apple 设备中选择手机，在两端确认信任并输入手机密码。"),
                ("开始使用", "配对后这里会自动显示设备。连接多台时，可在左侧选择。")
            })
            {
                var number = Box(Text((++step).ToString(), 14, Accent, true).Place(Center), Tint, 18);
                number.Width = number.Height = 34;
                steps.Children.Add(Columns("Auto,*", number, Stack(4, Text(title, 15, bold: true),
                    Text(description, 13, Muted, wrap: true)).Pad(16, 0)).Pad(0, 20));
            }
            guide.Children.Add(Card(steps));
            return Scroll(guide);
        }

        var details = Stack(0, Columns("*,Auto", PanelTitle("设备信息", "phone"),
            Button("", reveal ? "eye" : "hide", () => { reveal = !reveal; RenderPage(); }, "", reveal ? "隐藏设备标识" : "显示设备标识")).Pad(0, 0, 0, Compact ? 4 : 8));
        void Field(string icon, string name, string value, bool secret = false)
        {
            string shown = secret && !reveal && value.Length > 4 ? "•••• •••• " + value[^4..] : value;
            var label = Text(shown, 14, Ink, true);
            if (!secret || reveal) ToolTip.SetTip(label, value);
            Control copy = secret ? Button("", "copy", async () =>
            {
                try { if (Clipboard != null) { await Clipboard.SetTextAsync(value); Toast("已复制" + name); } }
                catch (Exception) { Toast("无法访问剪贴板"); }
            }, tip: "复制完整" + name, size: 15) : new Border();
            var row = Columns("96,*,Auto", Line(8, Glyph(icon, Muted, 16), Text(name, 14, Muted)), label.Place(Right), copy);
            row.Height = Compact ? 40 : 46;
            details.Children.Add(row);
        }
        Field("phone", "设备名称", p.Name);
        Field("apps", "系统版本", $"iOS {p.Version} ({p.Build})");
        Field("chip", "产品型号", p.Product);
        details.Children.Add(Divider().Pad(0, 4, 0, 4));
        Field("code", "序列号", p.Serial, true);
        Field("lock", "UDID", p.Target.Id, true);
        var updatedAt = demo ? "示例数据" : $"更新于 {updated:HH:mm:ss}";
        details.Children.Add(Columns("*,Auto", Line(6, Glyph("shield", Muted, 15),
            Text(reveal ? "标识已显示" : "标识已隐藏", 12, Muted)), Text(updatedAt, 12, Muted)).Pad(0, Compact ? 10 : 16));
        var cards = Columns("1.07*,*", Card(details).Pad(0, 0, Gap / 2),
            Rows("*,Auto", Storage(p.Space).Pad(0, 0, 0, Gap), Battery(p)).Pad(Gap / 2, 0));
        return Scroll(Stack(Gap, banner, cards));
    }

    private Control Storage(Space? space)
    {
        var title = Columns("*,Auto", PanelTitle("存储空间", "disk", Violet, Lavender),
            Text(space == null ? "" : $"共 {Space.Size(space.Total)}", 13, Muted));
        if (space == null) return Card(Stack(32, title, Text("设备未报告可用容量", 14, Muted)));
        var ring = new Panel { Width = 132, Height = 132 };
        var stats = Stack(Compact ? 12 : 16);
        double angle = -90;
        void Segment(string label, long count, string color)
        {
            double arc = 360d * count / space.Total;
            if (arc > 1.8)
            {
                Point At(double degrees) => new(66 + Math.Cos(degrees * Math.PI / 180) * 58,
                    66 + Math.Sin(degrees * Math.PI / 180) * 58);
                var path = new StreamGeometry();
                using (var ctx = path.Open())
                {
                    ctx.BeginFigure(At(angle + .9), false);
                    ctx.ArcTo(At(angle + arc - .9), new Size(58, 58), 0, arc - 1.8 > 180,
                        SweepDirection.Clockwise);
                    ctx.EndFigure(false);
                }
                ring.Children.Add(new Avalonia.Controls.Shapes.Path { Data = path, Stroke = Brush(color), StrokeThickness = 13 });
            }
            angle += arc;
            var mark = new Border { Width = 9, Height = 9, CornerRadius = new(3), Background = Brush(color) };
            stats.Children.Add(Columns("Auto,*", Line(8, mark, Text(label, 13, Body)), Text(Space.Size(count), 13, Ink, true).Place(Right)));
        }
        Segment("数据", space.Data - space.Free, Dark ? "#619BFF" : "#3974F6");
        if (space.System > 0) Segment("系统", space.System, Dark ? "#B69AFF" : "#9A79F9");
        Segment("可用", space.Free, Dark ? "#445570" : "#DBE5F6");
        ring.Children.Add(Stack(2, Text(space.Percent + "%", 26, bold: true).Place(Center),
            Text("已使用", 12, Muted).Place(Center)).Place(Center));
        var chart = new Viewbox { Child = ring, Height = Compact ? 110 : 132 };
        return Card(Rows("Auto,*", title, Columns("Auto,*", chart, stats.Place(HorizontalAlignment.Stretch)
            .Pad(Compact ? 16 : 24, 0)).Pad(0, Gap)));
    }

    private Control Battery(Phone p)
    {
        var pct = p.Battery;
        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions() };
        for (int i = 0; i < 32; i++)
        {
            bar.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            var part = Box(null, i < Math.Round((pct ?? 0) * .32) ? (pct <= 20 ? "#FF9F43" : Green) : Rule, 2);
            part.Height = Compact ? 16 : 18; part.Margin = new(1.2, 0); Grid.SetColumn(part, i); bar.Children.Add(part);
        }
        var label = Line(10, PanelTitle("电池电量", "battery", Good, Positive));
        if (p.Charging) label.Children.Add(Line(3, Glyph("bolt", Good, 15), Text("充电中", 12, Good, true)));
        return Card(Stack(Gap, Columns("*,Auto", label, Text(pct == null ? "—" : $"{pct}%", 21, bold: true)), bar));
    }

}
