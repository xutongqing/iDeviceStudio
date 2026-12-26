using iMobileDevice.Managed.RemoteXpc;

namespace iDeviceStudio;

internal sealed partial class MainWindow
{
    private Task? mirrorTask;
    private CancellationTokenSource? mirrorStop;
    private ScreenMirror? mirror;
    private MirrorRecording? recording;
    private Image? liveImage;
    private Bitmap? frameBitmap;
    private TextBlock? frameInfo;
    private string mirrorStatus = "准备就绪";
    private bool saving;

    private Control MirrorView()
    {
        bool streaming = mirrorStop != null;
        var stage = new Panel { ClipToBounds = true };
        liveImage = new Image { Stretch = Avalonia.Media.Stretch.Uniform, Source = frameBitmap };
        if (demo)
        {
            var screen = new Panel();
            screen.Children.Add(ArtImage("Spectrum", 526));
            screen.Children.Add(Box(null, "#3412204A", 0));
            var island = Box(null, "#05060E", 24).Place(Center, VerticalAlignment.Top).Pad(0, 10);
            island.Width = 76; island.Height = 19;
            screen.Children.Add(island);
            var clock = Text("9:41", 60, White, true);
            screen.Children.Add(Stack(0, Text("星期六   12 月 26 日", 14, White, true).Place(Center),
                clock.Place(Center)).Place(Center, VerticalAlignment.Top).Pad(0, 60));
            var handle = Box(null, White, 3).Place(Center, VerticalAlignment.Bottom).Pad(0, 0, 0, 9);
            handle.Width = 78; handle.Height = 3;
            screen.Children.Add(handle);
            screen.Width = 242; screen.Height = 526;
            var display = Box(screen, "#080B16", 32);
            display.ClipToBounds = true;
            var shell = Box(display, "#090E1E", 39, 7);
            shell.BorderThickness = new(2); shell.BorderBrush = Brush("#667698");
            stage.Children.Add(new Viewbox { Child = shell, Margin = new(25) });
        }
        else if (streaming && frameBitmap != null) stage.Children.Add(liveImage.Pad(12, 12, 12, 12));
        else
        {
            var hint = Stack(18, ArtImage("Mini", 190).Place(Center),
                Text(streaming ? "正在等待第一帧…" : "开启投屏后，画面将在这里显示", 14, "#BDCAE4"));
            stage.Children.Add(hint.Place(Center));
        }

        var start = Button(streaming ? "停止投屏" : "开始投屏", streaming ? "stop" : "cast", ToggleMirror, "primary");
        var photo = Button("保存截图", "camera", Screenshot, "soft");
        var video = Button(recording == null ? "开始录像" : "结束录像", recording == null ? "record" : "stop",
            Record, recording == null ? "soft" : "danger");
        start.IsEnabled = !demo;
        photo.IsEnabled = video.IsEnabled = !saving && mirror != null;
        frameInfo = Text(demo ? "本地示例画面" : mirror?.LatestFrame is { } f ? $"{f.Width} × {f.Height}" : "未接收画面", 13, Muted);
        var connection = Stack(7, Text(phone?.Model ?? "iPhone", 18, bold: true), frameInfo,
            Text(demo ? "演示模式不采集设备画面。" : mirrorStatus, 13, Body, wrap: true));
        var captures = Stack(9, photo.Place(HorizontalAlignment.Stretch), video.Place(HorizontalAlignment.Stretch));
        var panel = Stack(24, Heading("投屏控制", "cast"), connection,
            start.Place(HorizontalAlignment.Stretch), captures,
            Text("画面仅在本机显示。录制无声 MP4 需安装 FFmpeg，截图可直接保存。", 13, Muted, wrap: true));
        return Columns("*,278", Box(stage, "#101931", 20).Pad(0, 0, 18), Card(Scroll(panel)));
    }

    private async void ToggleMirror()
    {
        if (demo || phone == null || closing) return;
        if (mirrorTask is { IsCompleted: false }) { await StopMirror(); return; }
        mirrorTask = RunMirror(phone.Target);
        await mirrorTask;
    }

    private async Task RunMirror(Target target)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        mirrorStop = stop;
        mirrorStatus = "正在连接，请解锁 iPhone…";
        RenderPage();
        try
        {
            using var first = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            first.CancelAfter(TimeSpan.FromSeconds(50));
            var options = new MirrorOptions { Transport = target.Wifi ? MirrorTransport.WiFi : MirrorTransport.Usb };
            await using var session = await ScreenMirror.StartAsync(target.Id, options, first.Token);
            mirror = session;
            mirrorStatus = $"{target.Link}  ·  {session.Backend}";
            var since = System.Diagnostics.Stopwatch.StartNew();
            int count = 0;
            await foreach (var frame in session.ReadFramesAsync(stop.Token))
            {
                var next = await Task.Run(() => new Bitmap(new MemoryStream(frame.Data.ToArray())), stop.Token);
                if (stop.IsCancellationRequested) { next.Dispose(); break; }
                bool firstFrame = frameBitmap == null;
                var previous = frameBitmap;
                frameBitmap = next;
                if (firstFrame) RenderPage();
                else if (liveImage != null) liveImage.Source = next;
                previous?.Dispose();
                count++;
                if (since.Elapsed.TotalSeconds >= 1 && frameInfo != null)
                {
                    frameInfo.Text = $"{frame.Width} × {frame.Height}  ·  {count / since.Elapsed.TotalSeconds:F1} FPS";
                    since.Restart(); count = 0;
                }
            }
            mirrorStatus = "投屏已结束";
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { mirrorStatus = "投屏已停止"; }
        catch (Exception e) { mirrorStatus = Failure(e) + " 请查看连接帮助。"; }
        finally
        {
            mirror = null; mirrorStop = null;
            if (liveImage != null) liveImage.Source = null;
            frameBitmap?.Dispose(); frameBitmap = null;
            if (page == Page.Mirror) RenderPage();
        }
    }

    private async Task StopMirror()
    {
        if (mirrorTask is not { IsCompleted: false } running) return;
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
