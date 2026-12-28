namespace iDeviceStudio;

internal sealed partial class MainWindow
{
    private string helpSearch = "";
    private int activeQuestion;

    private static readonly (string Symbol, string Title, string Detail)[] Questions =
    [
        ("usb", "用数据线连接后，电脑找不到 iPhone？",
            "用支持数据传输的 USB 线连接并解锁手机，在手机和电脑上确认信任。Mac 请打开访达，Windows 请安装「Apple 设备」并启动 Apple Mobile Device Service，Linux 请检查 usbmuxd 和配对状态。"),
        ("wifi", "如何通过 Wi-Fi 连接？",
            "先用数据线完成配对，在电脑上为这台 iPhone 打开 Wi-Fi 同步。将手机和电脑连到同一网络，然后点左上角的设备卡片，选择标有 Wi-Fi 的连接。"),
        ("cast", "投屏没有画面，或无法录像？",
            "请保持手机解锁。Windows 视频版通过 USB 连接 iOS 27 及以上设备时优先使用 HEVC。旧系统 iPhone 首次使用可点「开启高清流畅投屏」，确认后仅为所选手机配置 libusb0 过滤驱动。按提示重新插线，等待 QuickTime H.264 投屏启动。静止时手机可能暂停发帧。视频不可用时使用 Instruments 截图模式。Mac 通过 USB 投屏需要 Xcode 命令行工具。截图模式在 iOS 16 及以上需要开发者模式。iOS 17 之前如缺少开发者镜像，可点「挂载并投屏」重试。iOS 17 及以上请提前挂载匹配的个性化镜像。录像需要带 libx264 的 FFmpeg。"),
        ("folder", "为什么只看得到部分文件？",
            "这里显示 iOS 允许访问的 AFC 媒体目录。点文件夹进入下一级，点下载图标将内容导出到电脑上的新文件夹。应用的私有数据不会出现在这里。"),
        ("shield", "备份是否加密？设备信息如何保护？",
            "备份沿用 iPhone 现有的加密设置，选择保存位置后可在确认框中查看。请将备份存放到受保护的目录，并保管好密码。投屏画面只在本机显示。序列号和 UDID 默认隐藏，复制时会使用完整值。"),
        ("apps", "安装 IPA 前要准备什么？",
            "请准备来自可信来源、已签名且适用于这台 iPhone 的 IPA。安装可能替换设备中的现有版本。卸载用户应用会同时移除它在手机上的数据。"),
        ("cast", "投屏时如何浏览文件？中断后怎么恢复驱动？",
            "画面在独立窗口中显示，可以置顶。切换到文件浏览或应用管理后，点「显示投屏窗口」可找回画面。关闭窗口会停止投屏。Windows 的 QuickTime 模式保留 Apple 数据连接，需管理员授权临时切换视频接口。USB 网络共享会暂停，结束后恢复 Apple 驱动，Windows 可能重新生成网卡标识。启动和停止时 USB 会短暂断开，请先结束文件传输、同步和备份。意外拔线后请重连原手机，按投屏页提示点「恢复 Apple 驱动」。")
    ];

    private Control HelpView()
    {
        var answers = Stack(0);
        var states = new List<(Button Button, TextBlock Answer, ContentControl Arrow)>();
        void Expand(int index)
        {
            activeQuestion = index;
            for (int i = 0; i < states.Count; i++)
            {
                var (button, answer, arrow) = states[i];
                bool open = i == activeQuestion;
                answer.IsVisible = open;
                arrow.Content = Glyph(open ? "down" : "chevron", open ? Accent : Muted, 16);
                Avalonia.Automation.AutomationProperties.SetHelpText(button, open ? "收起解答" : "展开解答");
            }
        }
        for (int i = 0; i < Questions.Length; i++)
        {
            int index = i;
            var (symbol, title, detail) = Questions[i];
            var action = Button("", "", () => Expand(index == activeQuestion ? -1 : index), tip: title);
            var arrow = new ContentControl();
            var icon = (i % 3) switch
            {
                1 => Box(Glyph(symbol, Violet, 18), Lavender, 10, 7),
                2 => Box(Glyph(symbol, Good, 18), Positive, 10, 7),
                _ => Box(Glyph(symbol, Accent, 18), Tint, 10, 7)
            };
            action.Content = Columns("Auto,*,Auto", icon, Text(title, 15, bold: true).Pad(12, 0), arrow.Place(Center));
            action.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            action.Padding = new(8, 0);
            action.Height = Compact ? 44 : 56;
            var answer = Text(detail, 14, Body, wrap: true).Pad(52, 0, 36, 14);
            answer.LineHeight = 22;
            states.Add((action.Place(HorizontalAlignment.Stretch), answer, arrow));
        }
        void Filter(string value, bool initial = false)
        {
            helpSearch = value;
            var term = value.Trim();
            answers.Children.Clear();
            int first = -1;
            for (int i = 0; i < Questions.Length; i++)
            {
                var (_, title, detail) = Questions[i];
                if (!(title + detail).Contains(term, StringComparison.OrdinalIgnoreCase)) continue;
                if (first < 0) first = i;
                else answers.Children.Add(Divider().Pad(8, 0, 8));
                answers.Children.Add(states[i].Button);
                answers.Children.Add(states[i].Answer);
            }
            if (first < 0) answers.Children.Add(Empty("search", "没有找到相关问题", "试试 USB、投屏或备份。"));
            Expand(initial ? activeQuestion : first);
        }
        Filter(helpSearch, true);
        var search = Search("搜索连接、投屏、备份等问题", helpSearch, value =>
        {
            if (value != helpSearch) Filter(value);
        });
        search.Background = Brush(Surface);
        search.MaxWidth = 386;
        var intro = Stack(16, Text("需要什么帮助？", Compact ? 24 : 28, bold: true), search).Place(Left);
        intro.Width = Compact ? 320 : 386;
        var header = IllustratedBanner("Chat", intro, Compact ? 132 : 168);
        var card = Card(answers, 0);
        card.Padding = new(Inset - 8, 6);
        var about = Line(8, ArtImage("Studio", 24), Text("iDeviceStudio  0.1.0 Preview 3", 12, Muted),
            Text("·   Avalonia  /  iMobileDevice.Managed", 12, Muted)).Place(Center);
        return Scroll(Stack(Gap, header, card, about));
    }
}
