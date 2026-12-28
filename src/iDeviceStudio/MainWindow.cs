using Avalonia.Styling;
using iMobileDevice.Managed.Lockdown;

namespace iDeviceStudio;

internal sealed partial class MainWindow : Window
{
    internal enum Page { Overview, Mirror, Apps, Files, Backup, Help }
    private static readonly string[] Labels = ["设备概览", "实时投屏", "应用管理", "文件浏览", "本地备份", "连接帮助"];
    private static readonly string[] Symbols = ["home", "cast", "apps", "folder", "backup", "help"];
    private readonly DispatcherTimer poll = new() { Interval = TimeSpan.FromSeconds(4) };
    private readonly Grid root = new();
    private readonly ContentControl main = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly ContentControl overlay = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly ContentControl toast = new();
    private readonly DispatcherTimer dismiss = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly CancellationTokenSource lifetime = new();
    private Target[] targets = [];
    private Target? selected;
    private Phone? phone;
    private bool demo, reveal, scanning, closing, renderedCompact;
    private Action? dismissDialog;

    private string? connectionProblem;
    private Page page;
    private int generation;
    private CancellationTokenSource? job;
    private TextBlock? jobText;
    private bool Busy => job != null || overlay.Content != null || switchingUsb;
    private DateTime updated;
    private readonly bool savePreferences;
    private static readonly string PrefFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "iDeviceStudio", "theme.txt");

    public MainWindow(bool demo = false, bool savePreferences = true, bool autoDetect = true)
    {
        this.savePreferences = savePreferences;
        Title = "iDeviceStudio";
        Width = 1160; Height = 780; MinWidth = 948; MinHeight = 640;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new FontFamily("avares://Avalonia.Fonts.Inter/Assets#Inter, PingFang SC, Microsoft YaHei UI, Noto Sans CJK SC");
        Icon = new WindowIcon(AssetLoader.Open(new("avares://iDeviceStudio/Assets/Studio.png")));
        this.demo = demo;
        if (demo) phone = Examples.Phone;
        if (savePreferences)
        {
            try
            {
                if (File.Exists(PrefFile)) RequestedThemeVariant = File.ReadAllText(PrefFile) switch
                {
                    "Dark" => ThemeVariant.Dark, "Light" => ThemeVariant.Light, _ => ThemeVariant.Default
                };
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        toast.Place(Center, VerticalAlignment.Bottom).Pad(0, 0, 0, 26);
        toast.IsHitTestVisible = false;
        root.Children.AddRange([main, toast, overlay]);
        Content = root;
        overlay.PropertyChanged += (_, e) =>
        {
            if (e.Property != ContentControl.ContentProperty) return;
            main.IsEnabled = overlay.Content == null;
            if (main.IsEnabled) dismissDialog = null;
        };
        SizeChanged += (_, _) =>
        {
            if (IsVisible && Compact != renderedCompact) RenderPage();
            else FitHero();
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Escape && dismissDialog is { } dismissAction)
            {
                e.Handled = true;
                dismissAction();
            }
        };
        dismiss.Tick += (_, _) => { toast.Content = null; dismiss.Stop(); };
        poll.Tick += async (_, _) => await Scan(false);
        ActualThemeVariantChanged += (_, _) => { if (IsVisible) RenderPage(); };
        Opened += async (_, _) =>
        {
            RenderPage();
            if (!autoDetect) return;
            poll.Start();
            if (!this.demo) await Scan(true);
        };
        Closing += async (_, e) =>
        {
            if (closing) return;
            if (job != null) { e.Cancel = true; job.Cancel(); return; }
            if (mirrorTask is { IsCompleted: false })
            {
                e.Cancel = true;
                await StopMirror();
                if (!closing) { closing = true; Close(); }
            }
        };
        Closed += (_, _) =>
        {
            closing = true;
            poll.Stop(); dismiss.Stop(); lifetime.Cancel(); mirrorStop?.Cancel(); ClearIcons();
        };
    }

    private void SetTheme(ThemeVariant theme)
    {
        var previous = ActualThemeVariant;
        RequestedThemeVariant = theme;
        if (previous == ActualThemeVariant) RenderPage();
        if (!savePreferences) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PrefFile)!);
            File.WriteAllText(PrefFile, theme.ToString());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Toast("本次外观偏好未能保存"); }
    }

    private void Toast(string message)
    {
        toast.Content = Box(Text(message, 14, White, wrap: true), "#EC22304A", 12, 14);
        toast.MaxWidth = 580;
        dismiss.Stop(); dismiss.Start();
    }

    private void ShowDialogBox(string title, string details, Control actions)
    {
        var description = Text(details, 14, Body, wrap: true);
        description.LineHeight = 22;
        var dialog = Card(Stack(16, Text(title, 21, bold: true, wrap: true),
            new ScrollViewer { Content = description, MaxHeight = 200 }, actions), 28);
        dialog.Width = 440;
        overlay.Content = Box(dialog.Place(Center), Veil, 0);
    }

    private Task<bool> Confirm(string title, string details, string yes, bool destructive = false)
    {
        var promise = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Finish(bool result) { overlay.Content = null; promise.TrySetResult(result); }
        dismissDialog = () => Finish(false);
        ShowDialogBox(title, details, Line(10, Button("取消", "", () => Finish(false), "soft"),
            Button(yes, "", () => Finish(true), destructive ? "danger" : "primary")).Place(Right));
        return promise.Task;
    }

    private async Task<bool> Work(string title, Func<CancellationToken, Task> operation, int seconds = 40)
    {
        if (Busy || closing) return false;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        if (seconds > 0) cts.CancelAfter(TimeSpan.FromSeconds(seconds));
        job = cts;
        jobText = Text("请保持设备连接", 14, Muted, wrap: true);
        var cancel = Button("取消", "", () => cts.Cancel(), "soft");
        var dialog = Card(Stack(16, Text(title, 17, bold: true), jobText,
            new ProgressBar { IsIndeterminate = true, Height = 4, Foreground = Brush(Blue) }, cancel.Place(Right)));
        dialog.Width = 380;
        overlay.Content = Box(dialog.Place(Center), Veil, 0);
        try { await operation(cts.Token); return true; }
        catch (OperationCanceledException) { Toast("已取消或等待超时，请刷新确认设备状态"); }
        catch (Exception ex) { Toast(Failure(ex)); }
        finally { job = null; jobText = null; overlay.Content = null; }
        return false;
    }

    private static string Failure(Exception ex) => ex switch
    {
        LockdownException { ErrorCode: "InvalidHostID" or "PairingDialogResponsePending" }
            => "请解锁 iPhone，在访达或 Apple 设备中完成信任配对，然后刷新。",
        LockdownException { ErrorCode: "PasswordProtected" } => "设备已锁定，请解锁后刷新。",
        LockdownException { ErrorCode: "DeviceNotFound" } => "连接已断开，请重新连接所选设备。",
        OperationCanceledException => "连接超时，请检查手机是否已解锁。",
        UnauthorizedAccessException => "无法访问所选目录，请检查读写权限。",
        _ => ex.Message.Length > 180 ? ex.Message[..180] + "…" : ex.Message
    };

    private async Task Scan(bool force, Target? requested = null)
    {
        // Ignore the brief re-enumerations at startup and shutdown only.
        if (demo || Busy || scanning || closing || switchingUsb) return;
        scanning = true;
        int version = generation;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(9));
        try
        {
            var found = await Devices.FindAsync(timeout.Token);
            if (demo || Busy || closing || switchingUsb || generation != version) return;
            var target = requested ?? selected ?? (found.Length == 1 ? found[0] : null);
            if (target != null && !found.Contains(target)) target = null;
            var changed = !targets.SequenceEqual(found);
            targets = found;
            if (target == null)
            {
                var msg = found.Length > 0 ? "检测到多条连接，请选择要使用的设备。" : null;
                if (force || changed || phone != null || connectionProblem != msg) await Disconnect(msg);
                return;
            }
            bool due = page == Page.Overview && DateTime.Now - updated > TimeSpan.FromSeconds(45);
            if (!force && !due && phone != null && target == selected && !changed)
            {
#if STUDIO_VIDEO
                // A quick replug can complete between two usbmux scans.
                if (page == Page.Mirror && mirrorStop == null && displayedUsbState != UsbFilter.Check(phone))
                    RenderPage();
#endif
                return;
            }
            if (phone != null && !force && !due && target == selected) { RenderPage(); return; }
            selected = target;
            var result = await Devices.DescribeAsync(target, timeout.Token);
            if (Busy || demo || closing || switchingUsb || generation != version) return;
            if (phone?.Target != result.Target) ResetViews();
            phone = result;
            updated = DateTime.Now;
            connectionProblem = null;
            RenderPage();
            if (force && !changed) Toast("设备信息已更新");
        }
        catch (Exception ex) when (!closing)
        {
            if (!demo && !Busy && !switchingUsb && generation == version)
            {
                string message = ex is System.Net.Sockets.SocketException ? "无法连接设备服务，请查看连接帮助。" : Failure(ex);
                if (connectionProblem != message || phone != null || force) await Disconnect(message, true);
            }
        }
        catch (Exception) when (closing) { }
        finally { scanning = false; }
    }

    private async Task Disconnect(string? issue, bool keep = false)
    {
        await StopMirror();
        if (!keep) selected = null;
        phone = null; connectionProblem = issue;
        ResetViews();
        if (page != Page.Help) page = Page.Overview;
        RenderPage();
    }

    private void ResetViews()
    {
        mirrorStatus = "准备就绪";
        reveal = false; applications = null; entries = null; directory = "/";
        searchTerm = fileSearch = ""; appScope = 0; appIndex = fileIndex = 0; backupStatus = null; ClearIcons();
    }

    private async void SelectDevice(Target? target, bool example)
    {
        if (Busy || closing) return;
        generation++;
        await StopMirror();
        demo = example;
        selected = target;
        phone = example ? Examples.Phone : null;
        page = Page.Overview;
        connectionProblem = null;
        ResetViews();
        RenderPage();
        if (!demo) await Scan(true, target);
    }

    private void Choose()
    {
        if (Busy || closing) return;
        dismissDialog = () => overlay.Content = null;
        var options = Stack(8);
        void Pick(Target? target, bool example) { overlay.Content = null; SelectDevice(target, example); }
        if (!demo)
            foreach (var t in targets)
                options.Children.Add(Button($"{t.Link}    {t.Hint}", t.Wifi ? "wifi" : "usb", () => Pick(t, false),
                    t == selected ? "active" : "soft").Place(HorizontalAlignment.Stretch));
        options.Children.Add(Button(demo ? "退出演示并检测设备" : "体验演示模式", "phone", () => Pick(null, !demo), "link"));
        options.Children.Add(Button("取消", "", () => overlay.Content = null, "soft").Place(Right));
        var hint = demo ? "演示模式使用本地示例数据。" : targets.Length == 0
            ? "暂未发现设备。请连接并解锁 iPhone，或先体验演示模式。"
            : "请按连接方式和设备标识末六位选择。";
        ShowDialogBox("切换设备", hint, new ScrollViewer { Content = options, MaxHeight = 340 });
    }

    internal async Task Navigate(Page destination, bool refresh = false)
    {
        if (Busy || closing) return;
        if (phone == null && destination is not (Page.Help or Page.Overview))
        {
            Toast("请先连接 iPhone，或在概览中体验演示模式");
            destination = Page.Overview;
        }
        page = destination;
        RenderPage();
        if (phone == null) return;
        if (page == Page.Apps && (refresh || applications == null)) await LoadApps();
        if (page == Page.Files && (refresh || entries == null)) await LoadFiles(directory);
    }

    private async void Refresh()
    {
        if (page is Page.Apps or Page.Files) await Navigate(page, true);
        else if (demo) Toast("当前显示的是演示数据");
        else if (scanning) Toast("正在检测连接…");
        else { await Scan(true); if (phone == null) Toast(connectionProblem ?? "尚未检测到设备"); }
    }

    private void RenderPage()
    {
        if (closing) return;
        iconLoad?.Cancel();
        renderedCompact = Compact;
        hero = null; illustration = null;
        Background = Brush(CanvasColor);
        Control view = page switch
        {
            Page.Mirror => MirrorView(), Page.Apps => ApplicationsView(), Page.Files => FilesView(),
            Page.Backup => BackupView(), Page.Help => HelpView(), _ => Overview()
        };
        var tools = Line(8);
        revealMirror = null;
        if (page != Page.Mirror && mirrorWindow != null)
        {
            revealMirror = Button("显示投屏窗口", "cast", () => mirrorWindow?.Reveal(), "surface");
            tools.Children.Add(revealMirror);
        }
        if (demo) tools.Children.Add(Button("退出演示", "close", () => SelectDevice(null, false), "surface"));
        if (page is not (Page.Mirror or Page.Help))
            tools.Children.Add(Button("", "refresh", Refresh, "surface", "刷新", 18));
        if (page == Page.Apps)
            tools.Children.Add(Button("安装 IPA", "plus", Install, "primary"));
        var header = Columns("*,Auto", Text(Labels[(int)page], Compact ? 23 : 26, bold: true), tools);
        header.MinHeight = 36;
        var margin = Compact ? 20 : 28;
        var body = Rows("Auto,*", header.Pad(0, 0, 0, Compact ? 14 : 20), view)
            .Pad(margin, Compact ? 16 : 24, margin, Compact ? 16 : 24);
        body.MaxWidth = 1320;
        main.Content = Columns(Compact ? "204,*" : "224,*", Sidebar(), body);
    }

    private Control Sidebar()
    {
        var brand = Line(10, ArtImage("Studio", 36), Text("iDeviceStudio", 18, bold: true));
        var device = Button("", "", Choose, "soft", "切换设备");
        device.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        device.Padding = new(12);
        device.CornerRadius = new(14);
        string status = demo ? "演示模式" : phone == null ? "等待连接" : phone.Target.Link + " 已连接";
        var dot = new Border { Width = 7, Height = 7, CornerRadius = new(4),
            Background = Brush(demo ? Accent : phone == null ? Muted : Green) };
        var model = Text(phone?.Model ?? "选择设备", 13, bold: true);
        ToolTip.SetTip(model, phone?.Model ?? "选择设备");
        device.Content = Columns("Auto,*,Auto", ArtImage("Mini", 46),
            Stack(5, model, Line(6, dot, Text(status, 12, Muted))).Pad(10, 0, 4), Glyph("switch", Muted, 16));
        var nav = Stack(4, brand.Pad(6, 0, 0, Compact ? 18 : 24),
            device.Place(HorizontalAlignment.Stretch).Pad(0, 0, 0, Compact ? 14 : 22));
        Button Item(Page p)
        {
            bool active = p == page;
            var b = Button(Labels[(int)p], Symbols[(int)p], async () => await Navigate(p), active ? "active" : "nav", size: 20);
            var content = (StackPanel)b.Content!;
            content.Spacing = 12;
            var mark = Box(null, active ? Accent : "Transparent", 2);
            mark.Width = 3;
            mark.Height = 19;
            b.Content = null;
            b.Content = Line(12, mark, content);
            b.HorizontalContentAlignment = Left;
            b.Height = Compact ? 40 : 44;
            b.Padding = new(4, 0);
            return b.Place(HorizontalAlignment.Stretch);
        }
        void Group(string title, params Page[] pages)
        {
            nav.Children.Add(Text(title, 12, Muted, true).Pad(18, pages[0] == Page.Overview ? 0 : Gap, 0, 4));
            foreach (var p in pages) nav.Children.Add(Item(p));
        }
        Group("我的设备", Page.Overview, Page.Mirror);
        Group("内容与数据", Page.Apps, Page.Files, Page.Backup);
        Button Theme(ThemeVariant mode, string icon, string tip) =>
            Button("", icon, () => SetTheme(mode), mode == RequestedThemeVariant ? "selected" : "", tip, 18);
        var themes = Segments(Theme(ThemeVariant.Light, "sun", "浅色"), Theme(ThemeVariant.Dark, "moon", "深色"),
            Theme(ThemeVariant.Default, "screen", "跟随系统"));
        var footer = Stack(Compact ? 8 : 12, Item(Page.Help), Divider(), themes);
        var side = Box(Rows("*,Auto", Scroll(nav), footer), Dark ? "#171C28" : Surface, 0);
        side.Padding = new(Compact ? 12 : 16, Compact ? 16 : 24, Compact ? 12 : 16, Compact ? 16 : 20);
        side.BorderBrush = Brush(Rule);
        side.BorderThickness = new(0, 0, 1, 0);
        return side;
    }
}
