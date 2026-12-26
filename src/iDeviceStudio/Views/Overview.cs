using iDeviceStudio.Services;

namespace iDeviceStudio;

internal sealed partial class MainWindow
{
    private Border? hero;
    private Image? illustration;

    private void FitHero()
    {
        if (hero == null || illustration == null) return;
        double height = Math.Clamp(ClientSize.Height - 506, 224, 332);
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
                Dark ? "#99243853" : "#CFFFFFFF"));
            intro.Children.Add(Text(p.Model, 35, bold: true).Pad(0, 12, 0, 6));
            intro.Children.Add(Line(11, Text("iOS " + p.Version, 15, Body), Text("·", 16, Muted),
                Line(6, Glyph(p.Target.Wifi ? "wifi" : "usb", Body, 16), Text(p.Target.Link + " 连接", 14, Body))));
            intro.Children.Add(Line(12, Button("实时投屏", "cast", async () => await Navigate(Page.Mirror), "primary"),
                Button("应用管理", "apps", async () => await Navigate(Page.Apps), "surface")).Pad(0, 26));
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
        scene.Children.Add(intro.Place(Left).Pad(34, 0, 310));
        var banner = Box(scene, Tint, 21);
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
            var guide = Stack(18, banner);
            if (connectionProblem != null) guide.Children.Add(Notice("连接提示", connectionProblem));
            var steps = Stack(0, Columns("*,Auto", Heading("首次连接", "usb"),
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

        var details = Stack(0, Columns("*,Auto", Heading("设备信息", "info"),
            Button("", reveal ? "eye" : "hide", () => { reveal = !reveal; RenderPage(); }, "", reveal ? "隐藏设备标识" : "显示设备标识")));
        void Field(string name, string value, bool secret = false)
        {
            string shown = secret && !reveal && value.Length > 4 ? "•••• •••• " + value[^4..] : value;
            var label = Text(shown, 14, Ink, true);
            if (!secret || reveal) ToolTip.SetTip(label, value);
            Control copy = secret ? Button("", "copy", async () =>
            {
                try { if (Clipboard != null) { await Clipboard.SetTextAsync(value); Toast("已复制" + name); } }
                catch (Exception) { Toast("无法访问剪贴板"); }
            }, tip: "复制完整" + name, size: 15) : new Border();
            var row = Columns("86,*,Auto", Text(name, 14, Muted), label.Place(Right), copy);
            row.Height = 49;
            details.Children.Add(row);
            details.Children.Add(Divider());
        }
        Field("设备名称", p.Name);
        Field("系统版本", $"iOS {p.Version} ({p.Build})");
        Field("产品型号", p.Product);
        Field("序列号", p.Serial, true);
        Field("UDID", p.Target.Id, true);
        details.Children.RemoveAt(details.Children.Count - 1);
        var updatedAt = demo ? "当前为演示数据" : $"更新于 {updated:HH:mm:ss}";
        details.Children.Add(Line(6, Glyph("shield", Muted, 15), Text(updatedAt, 12, Muted)).Pad(0, 15));
        var cards = Columns("1.07*,*", Card(details).Pad(0, 0, 9),
            Rows("*,Auto", Storage(p.Space).Pad(0, 0, 0, 18), Battery(p)).Pad(9, 0));
        return Scroll(Stack(19, banner, cards));
    }

    private Control Storage(Space? space)
    {
        var title = Columns("*,Auto", Heading("存储空间", "disk"),
            Text(space == null ? "" : $"共 {Space.Size(space.Total)}", 13, Muted));
        if (space == null) return Card(Stack(32, title, Text("设备未报告可用容量", 14, Muted)));
        var ring = new Panel { Width = 132, Height = 132 };
        var stats = Stack(16);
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
        Segment("数据", space.Data - space.Free, "#427BFA");
        if (space.System > 0) Segment("系统", space.System, "#9C85FB");
        Segment("可用", space.Free, Dark ? "#445570" : "#DBE5F6");
        ring.Children.Add(Stack(2, Text(space.Percent + "%", 26, bold: true).Place(Center),
            Text("已使用", 12, Muted).Place(Center)).Place(Center));
        return Card(Rows("Auto,*", title, Columns("Auto,*", ring, stats.Place(HorizontalAlignment.Stretch).Pad(16, 0)).Pad(0, 20)));
    }

    private Control Battery(Phone p)
    {
        var pct = p.Battery;
        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions() };
        for (int i = 0; i < 32; i++)
        {
            bar.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            var part = Box(null, i < Math.Round((pct ?? 0) * .32) ? (pct <= 20 ? "#FF9F43" : Green) : Rule, 2);
            part.Height = 20; part.Margin = new(1.3, 0); Grid.SetColumn(part, i); bar.Children.Add(part);
        }
        var label = Line(8, Text("电池电量", 16, bold: true));
        if (p.Charging) label.Children.Add(Line(3, Glyph("bolt", Good, 15), Text("充电中", 12, Good, true)));
        return Card(Stack(16, Columns("*,Auto", label, Text(pct == null ? "—" : $"{pct}%", 21, bold: true)), bar));
    }

    private Control HelpView() => Scroll(Stack(15,
        Notice("连接与配对", "先用数据线连接并解锁手机。macOS 在访达中信任设备，Windows 请安装 Apple 设备并启动 Apple Mobile Device Service，Linux 需运行 usbmuxd 并完成配对。", "usb"),
        Notice("使用 Wi-Fi", "先在电脑上为已配对的设备打开 Wi-Fi 同步。保持两端位于同一网络，在左侧选择系统发现的 Wi-Fi 连接。", "wifi"),
        Notice("投屏准备", "Mac 通过 USB 投屏需要 Xcode 命令行工具，建议只连接一部 iPhone。其他方式依赖开发者服务，可能需要开启开发者模式并挂载匹配的开发者镜像。录像需安装含 libx264 的 FFmpeg。", "cast"),
        Notice("数据与隐私", "投屏画面只显示在本机。序列号和 UDID 默认遮盖，复制时会使用完整值。备份沿用手机现有加密设置，请将文件保存在受保护的本地目录。", "shield"),
        Line(14, ArtImage("Studio", 42), Stack(3, Text("iDeviceStudio", 16, bold: true),
            Text("0.1.0 Preview 1    ·    Avalonia  /  iMobileDevice.Managed", 13, Muted))).Pad(8, 9)));
}
