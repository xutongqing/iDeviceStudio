using iMobileDevice.Managed.Lockdown;
using iMobileDevice.Managed.RemoteXpc;
using System.Runtime.InteropServices;

namespace iDeviceStudio;

internal sealed partial class MainWindow
{
    private Task? mirrorTask;
    private CancellationTokenSource? mirrorStop;
    private ScreenMirror? mirror;
    private MirrorRecording? recording;
    private MirrorWindow? mirrorWindow;
    private Button? revealMirror;
    private Bitmap? frameBitmap;
    private TextBlock? frameInfo;
    private string mirrorStatus = "准备就绪";
    private bool saving;
    private bool switchingUsb;
#if STUDIO_VIDEO
    private UsbState displayedUsbState;
#endif

    private Control MirrorView()
    {
        bool streaming = mirrorStop != null;
        var stage = new Panel { ClipToBounds = true };
        var ripples = new Panel { Width = 520, Height = 520 };
        foreach (var diameter in new[] { 350, 450, 550, 650 })
        {
            ripples.Children.Add(new Avalonia.Controls.Shapes.Ellipse
            {
                Width = diameter, Height = diameter, StrokeThickness = 1,
                Stroke = Brush("#16CCDEFF")
            }.Place(Center));
        }
        stage.Children.Add(new Viewbox { Child = ripples, ClipToBounds = false, Stretch = Avalonia.Media.Stretch.UniformToFill });
        if (demo)
        {
            var screen = new Panel();
            screen.Children.Add(ArtImage("Spectrum", 526));
            screen.Children.Add(Box(null, "#2612204A", 0));
            var island = Box(null, "#05060E", 24).Place(Center, VerticalAlignment.Top).Pad(0, 10);
            island.Width = 76; island.Height = 19;
            screen.Children.Add(island);
            var clock = Text("9:41", 60, White, true);
            screen.Children.Add(Stack(0, Text("星期六   12 月 26 日", 14, White, true).Place(Center),
                clock.Place(Center)).Place(Center, VerticalAlignment.Top).Pad(0, 60));
            var handle = Box(null, White, 3).Place(Center, VerticalAlignment.Bottom).Pad(0, 0, 0, 9);
            handle.Width = 78; handle.Height = 3;
            screen.Children.Add(handle);
            Control Shortcut(string symbol) => Box(Glyph(symbol, White, 17), "#65040C25", 20, 10);
            screen.Children.Add(Columns("Auto,*,Auto", Shortcut("bolt"), new Border(), Shortcut("camera"))
                .Place(HorizontalAlignment.Stretch, VerticalAlignment.Bottom).Pad(20, 0, 20, 28));
            screen.Width = 242; screen.Height = 526;
            var display = Box(screen, "#080B16", 32);
            display.ClipToBounds = true;
            var shell = Box(display, "#090E1E", 39, 7);
            shell.BorderThickness = new(2.5);
            shell.BorderBrush = new LinearGradientBrush
            {
                StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(1, .85, RelativeUnit.Relative),
                GradientStops =
                {
                    new(Color.Parse("#D6E3FF"), 0), new(Color.Parse("#60709A"), .23),
                    new(Color.Parse("#E9EDFF"), .65), new(Color.Parse("#596C97"), 1)
                }
            };
            shell.BoxShadow = BoxShadows.Parse("0 12 28 0 #80121A40");
            stage.Children.Add(new Viewbox { Child = shell, ClipToBounds = false, Margin = new(32) });
        }
        else if (streaming && mirrorWindow != null)
        {
            var focus = Button("显示投屏窗口", "cast", () => mirrorWindow?.Reveal(), "primary");
            stage.Children.Add(Stack(18, Glyph("cast", "#ACC8FF", 52).Place(Center),
                Text("画面在独立窗口中显示", 18, White, true).Place(Center), focus.Place(Center)).Place(Center));
        }
        else
        {
            var hint = Stack(24, ArtImage("Mini", Compact ? 230 : 284).Place(Center),
                Text(streaming ? "正在等待第一帧…" : "开启后将在独立窗口显示画面", 14, "#F4F7FF"));
            stage.Children.Add(hint.Place(Center));
        }

        bool offerDriver = false;
        bool offerShared = false, repair = false;
        bool screenshotOnly = false;
        string hintText = mirrorStatus;
#if STUDIO_VIDEO
        if (!demo && !streaming && phone != null && OperatingSystem.IsWindows())
        {
            displayedUsbState = UsbFilter.Check(phone);
            repair = displayedUsbState == UsbState.Ready && VideoDriver.Pending(phone.Target.Id);
            if (repair || displayedUsbState != UsbState.Unavailable && MirrorStartup.FindDecoder() != null)
            {
                offerDriver = displayedUsbState == UsbState.Missing && UsbDriver.Available;
                offerShared = displayedUsbState == UsbState.Ready && !repair;
                screenshotOnly = offerDriver || repair || displayedUsbState == UsbState.Reconnect;
                if (mirrorStatus is "准备就绪" or "投屏已停止" or "投屏已结束")
                    hintText = displayedUsbState switch
                    {
                        UsbState.Reconnect => "驱动已配置。请重新插拔这台手机的数据线并解锁，启用高清投屏。",
                        UsbState.Missing when offerDriver => "首次使用 QuickTime H.264 需为这台 iPhone 配置 USB 驱动。",
                        UsbState.Ready when repair => "上次连接意外中断，请先恢复 Apple 驱动。",
                        UsbState.Ready => "QuickTime H.264 已就绪，可同时浏览文件。",
                        _ => mirrorStatus
                    };
            }
        }
#endif
        var start = Button(streaming ? "停止投屏" : screenshotOnly ? "使用截图模式" : "开始投屏",
            streaming ? "stop" : "cast", ToggleMirror, offerDriver || repair ? "soft" : "primary");
        var photo = Button("保存截图", "camera", Screenshot, "soft");
        var video = Button(recording == null ? "开始录像" : "结束录像", recording == null ? "record" : "stop",
            Record, recording == null ? "soft" : "danger");
        start.IsEnabled = !demo;
        photo.IsEnabled = video.IsEnabled = !saving && mirror != null;
        start.Height = Compact ? 40 : 44;
        photo.Height = video.Height = Compact ? 36 : 42;
        frameInfo = Text(demo ? "本地示例画面" : mirror?.LatestFrame is { } f ? $"{f.Width} × {f.Height}" : "未接收画面", 13, Muted);
        var label = recording != null ? "录像中" : demo ? "演示" : frameBitmap != null ? "投屏中" : streaming ? "连接中" : "待机";
        var badge = recording != null ? Badge(label, White, Red) : frameBitmap != null
            ? Badge(label, Good, Positive) : Badge(label, Accent, Tint);
        var title = Columns("*,Auto", PanelTitle("投屏控制", "cast"), badge);
        var device = Columns("Auto,*", ArtImage("Mini", 52), Stack(4,
            Text(phone?.Model ?? "iPhone", 16, bold: true), frameInfo).Place(HorizontalAlignment.Stretch).Pad(12, 0));
        var detail = Text(demo ? "演示模式只展示示例画面。连接 iPhone 后即可投屏。" : hintText, 13, Body, wrap: true);
        detail.LineHeight = 20;
        var actions = Stack(8);
#if STUDIO_VIDEO
        if (repair && OperatingSystem.IsWindows())
            actions.Children.Add(Button("恢复 Apple 驱动", "usb", RepairUsb, "primary").Place(HorizontalAlignment.Stretch));
        if (offerDriver && OperatingSystem.IsWindows())
        {
            var enable = Button("开启高清流畅投屏", "usb", ConfigureUsb, "primary");
            enable.Height = start.Height;
            actions.Children.Add(enable.Place(HorizontalAlignment.Stretch));
        }
#endif
        actions.Children.Add(start.Place(HorizontalAlignment.Stretch));
        if (offerShared)
            actions.Children.Add(Button("使用截图模式", "camera", () => BeginMirror(false), "soft").Place(HorizontalAlignment.Stretch));
        var primary = Card(Stack(Gap, title, device, detail, actions));
        var capture = Card(Stack(12, PanelTitle("画面采集", "camera", Violet, Lavender).Pad(0, 0, 0, 4),
            photo.Place(HorizontalAlignment.Stretch), video.Place(HorizontalAlignment.Stretch),
            Text("截图保留原始格式。录制无声 MP4 需要带 libx264 的 FFmpeg。", 13, Muted, wrap: true)));
        var privacy = Columns("Auto,*", Glyph("shield", Good, 17).Place(Center, VerticalAlignment.Top),
            Text("切换页面可继续投屏。关闭独立窗口将停止投屏。", 13, Muted, wrap: true).Pad(8, 0));
        var control = Stack(Gap, primary, capture, privacy.Pad(8, 2, 8));
        var backdrop = Box(stage, "#10152A", 20);
        backdrop.ClipToBounds = true;
        backdrop.Background = new RadialGradientBrush
        {
            Center = new(.52, .48, RelativeUnit.Relative),
            GradientOrigin = new(.52, .48, RelativeUnit.Relative),
            RadiusX = new(.71, RelativeUnit.Relative), RadiusY = new(.74, RelativeUnit.Relative),
            GradientStops =
            {
                new(Color.Parse(Dark ? "#445BAB" : "#839EFF"), 0),
                new(Color.Parse(Dark ? "#202E58" : "#3D5192"), .52),
                new(Color.Parse(Dark ? "#11172C" : "#1C294F"), 1)
            }
        };
        backdrop.BorderBrush = Brush("#227C93DD");
        backdrop.BorderThickness = new(1);
        return Columns(Compact ? "*,252" : "*,292", backdrop.Pad(0, 0, Gap), Scroll(control));
    }

#if STUDIO_VIDEO
    private const string UsbNotice = "启动和停止时 USB 会短暂断开，请先结束备份和同步。投屏期间会临时将视频接口切到 WinUSB，暂停 USB 网络共享。结束后恢复 Apple 驱动，Windows 可能重新生成网卡标识。";

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private async void RepairUsb()
    {
        if (Busy || closing || demo || phone is not { } current || mirrorStop != null) return;
        if (!await Confirm("恢复 Apple 驱动？", $"{current.Model}（{current.Target.Hint}）会短暂断开 USB。请先停止备份和同步。",
            "恢复驱动")) return;
        if (await Work("正在恢复 Apple 驱动", async token => await SharedQuickTime.Start(current, true, token), 60))
        {
            mirrorStatus = "Apple 驱动已恢复";
            Toast(mirrorStatus);
        }
        if (page == Page.Mirror) RenderPage();
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private async void ConfigureUsb()
    {
        if (demo || Busy || closing || phone is not { } current || mirrorStop != null ||
            !OperatingSystem.IsWindows() || UsbFilter.Check(current) != UsbState.Missing) return;
        if (!await Confirm("为这台 iPhone 开启高清投屏？",
            $"将在这台电脑上为 {current.Model}（{current.Target.Hint}，iOS {current.Version}）安装 libusb0 设备过滤驱动，需要管理员权限。{UsbNotice} 请保持解锁，重连后将自动开始投屏。", "安装并投屏")) return;
        if (closing || current.Target != phone?.Target || page != Page.Mirror) return;
        bool ready = await Work("启用 QuickTime 高清投屏", token =>
            UsbDriver.ConfigureAsync(current, text => jobText!.Text = text, token), 150);
        if (closing || current.Target != phone?.Target || page != Page.Mirror) return;
        RenderPage();
        if (ready && MirrorStartup.HasUsbFilter(current)) BeginMirror(true);
    }

    private async void ConfirmShared(Phone current)
    {
        if (await Confirm("开启高清投屏并保留数据连接？",
            $"{current.Model}（{current.Target.Hint}）可在投屏时使用文件浏览和应用管理。{UsbNotice}", "开始高清投屏")
            && phone?.Target == current.Target && page == Page.Mirror)
            BeginMirror(true);
    }
#endif

    private void ToggleMirror()
    {
        if (demo || phone is not { } current || closing) return;
        if (mirrorTask is { IsCompleted: false }) { RequestStop(); return; }
        if (Busy) return;
#if STUDIO_VIDEO
        if (OperatingSystem.IsWindows() && MirrorStartup.HasUsbFilter(current) &&
            !VideoDriver.Pending(current.Target.Id) && MirrorStartup.FindDecoder() != null)
        {
            ConfirmShared(current);
            return;
        }
#endif
        BeginMirror(false);
    }

    private void BeginMirror(bool shared)
    {
        if (demo || phone == null || Busy || closing || mirrorTask is { IsCompleted: false }) return;
        mirrorTask = RunMirror(phone, shared);
    }

    private async void RequestStop()
    {
        if (mirrorStop == null || mirrorStop.IsCancellationRequested) return;
        if (job != null || overlay.Content != null)
        {
            Toast("请等待当前操作完成，再停止投屏。");
            Activate();
            return;
        }
        await StopMirror();
    }

    private async Task RunMirror(Phone current, bool shared)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var stats = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        mirrorStop = stop;
        IAsyncDisposable? lease = null;
        string? child = null;
        void Status(string message)
        {
            mirrorStatus = message;
            mirrorWindow?.ShowStatus(message);
            if (page == Page.Mirror) RenderPage();
        }
        Task<bool> ConfirmImage() => Busy || closing || phone?.Target != current.Target
            ? Task.FromResult(false)
            : Confirm("挂载开发者镜像并投屏？",
                $"{current.Model}（{current.Target.Hint}，iOS {current.Version}）缺少投屏所需的开发者镜像。将优先使用本地镜像，缺少时从 GitHub 的 doronz88/DeveloperDiskImage 下载镜像和签名并缓存在电脑上。挂载会在这台手机上启用开发者服务，随后自动重试投屏。",
                "挂载并投屏");
        try
        {
#if STUDIO_VIDEO
            if (shared && OperatingSystem.IsWindows())
            {
                switchingUsb = true;
                generation++;
                Status("正在准备视频接口，请在 Windows 提示时确认…");
                var connection = await SharedQuickTime.Start(current, false, stop.Token);
                lease = connection ?? throw new IOException("视频接口不可用。");
                child = connection.Child;
            }
#endif
            Status("正在连接，请解锁 iPhone…");
            await using var session = await MirrorStartup.StartAsync(current, ConfirmImage, Status, stop.Token, child);
            if (session == null) { mirrorStatus = "未挂载开发者镜像。再次开始投屏可重新检查。"; return; }
            mirror = session;
            switchingUsb = false;
            mirrorWindow = new MirrorWindow(current.Model, this, RequestStop,
                Button("停止投屏", "stop", RequestStop, "danger"));
            mirrorWindow.Show();
            string mode = session.Backend switch
            {
#if STUDIO_VIDEO
                MirrorBackend.CoreDevice => "HEVC 视频流",
                MirrorBackend.QuickTime => "QuickTime H.264 · 数据连接已保留",
#endif
                MirrorBackend.Instruments => "Instruments 截图模式",
                _ => session.Backend.ToString()
            };
            mirrorStatus = $"{current.Target.Link}  ·  {mode}";
            var since = System.Diagnostics.Stopwatch.StartNew();
            int count = 0;
            stats.Tick += (_, _) =>
            {
                if (frameBitmap is { } bitmap)
                {
                    var size = bitmap.PixelSize;
                    string rate = count > 0 ? $"{count / since.Elapsed.TotalSeconds:F1} FPS" : "等待新帧";
                    var summary = $"{size.Width} × {size.Height}  ·  {rate}";
                    if (page == Page.Mirror && frameInfo != null) frameInfo.Text = summary;
                    mirrorWindow?.SetStats(summary);
                }
                since.Restart();
                count = 0;
            };
            stats.Start();
            await foreach (var frame in session.ReadFramesAsync(stop.Token))
            {
                var next = await Task.Run(() => DecodeFrame(frame.Data), stop.Token);
                if (stop.IsCancellationRequested) { next.Dispose(); break; }
                bool firstFrame = frameBitmap == null;
                var previous = frameBitmap;
                frameBitmap = next;
                mirrorWindow.SetFrame(next);
                if (firstFrame && page == Page.Mirror) RenderPage();
                previous?.Dispose();
                count++;
            }
            mirrorStatus = "投屏已结束";
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { mirrorStatus = "投屏已停止"; }
        catch (LockdownException e) when (e.ErrorCode == "InvalidService")
        {
            mirrorStatus = "投屏服务不可用。请确认开发者镜像与系统版本匹配，解锁手机并重新连接。";
        }
        catch (Exception e) { mirrorStatus = Failure(e) + " 请查看连接帮助。"; }
        finally
        {
            stats.Stop();
            if (lease != null)
            {
                switchingUsb = true;
                generation++;
                // Do not re-enumerate the device in the middle of an export or backup.
                while (job != null && !closing)
                {
                    mirrorWindow?.ShowStatus("等待当前操作完成后恢复 USB…");
                    await Task.Delay(250);
                }
                mirrorWindow?.ShowStatus("正在恢复 Apple 驱动…");
                try { await lease.DisposeAsync(); }
                catch (Exception e) { mirrorStatus = Failure(e); Toast(mirrorStatus); }
            }
            switchingUsb = false;
            mirror = null; mirrorStop = null;
            mirrorWindow?.Release(); mirrorWindow = null;
            if (revealMirror != null) revealMirror.IsVisible = false;
            frameBitmap?.Dispose(); frameBitmap = null;
            if (page == Page.Mirror) RenderPage();
            else if (!closing) Toast(mirrorStatus);
        }
    }

    private static Bitmap DecodeFrame(ReadOnlyMemory<byte> bytes)
    {
        using var stream = MemoryMarshal.TryGetArray(bytes, out var segment)
            ? new MemoryStream(segment.Array!, segment.Offset, segment.Count, writable: false)
            : new MemoryStream(bytes.ToArray(), writable: false);
        return new Bitmap(stream);
    }

    private async Task StopMirror()
    {
        if (mirrorTask is not { IsCompleted: false } running) return;
        if (mirrorStop is { IsCancellationRequested: false })
        {
            switchingUsb = true;
            mirrorStatus = "正在停止投屏，请稍候…";
            mirrorWindow?.ShowStatus(mirrorStatus);
            if (page == Page.Mirror) RenderPage();
        }
        mirrorStop?.Cancel();
        await running;
    }

    private async Task<string?> Output(string extension)
    {
        var result = await StorageProvider.SaveFilePickerAsync(new()
        {
            Title = "另存为新文件", SuggestedFileName = $"iDeviceStudio-{DateTime.Now:yyyyMMdd-HHmmss}.{extension}",
            DefaultExtension = extension, FileTypeChoices = [new(extension.ToUpperInvariant()) { Patterns = ["*." + extension] }]
        });
        var path = result?.TryGetLocalPath();
        if (path != null && File.Exists(path)) { Toast("文件已存在，请选择新文件名"); return null; }
        return path;
    }

    private async void Screenshot()
    {
        if (mirror is not { } session || saving) return;
        saving = true;
        try
        {
            string? path = await Output(session.LatestFrame?.ContentType == "image/jpeg" ? "jpg" : "png");
            if (path == null || mirror != session) return;
            await session.ScreenshotAsync(path, lifetime.Token);
            Toast("截图已保存");
        }
        catch (Exception e) { Toast(Failure(e)); }
        finally { saving = false; }
    }

    private async void Record()
    {
        if (mirror is not { } session || saving) return;
        saving = true;
        try
        {
            if (recording is { } active) { await active.StopAsync(); return; }
            string? path = await Output("mp4");
            if (path == null || mirror != session) return;
            recording = await session.StartRecordingAsync(path, token: lifetime.Token);
            saving = false;
            if (page == Page.Mirror) RenderPage();
            await recording.Completion;
            Toast("录像已保存");
        }
        catch (Exception e) { Toast(Failure(e)); }
        finally
        {
            if (recording?.Completion.IsCompleted == true) recording = null;
            saving = false;
            if (page == Page.Mirror) RenderPage();
        }
    }
}
