using iMobileDevice.Managed.Lockdown;
using iMobileDevice.Managed.RemoteXpc;
using iMobileDevice.Managed.Services;

namespace iDeviceStudio.Services;

internal static class MirrorStartup
{
    internal static bool SupportsCoreDevice(Phone phone) =>
        !phone.Target.Wifi && Version.TryParse(phone.Version, out var version) && version.Major >= 27;

    internal static bool SupportsQuickTime(Phone phone) =>
        !phone.Target.Wifi && Version.TryParse(phone.Version, out var version) && version.Major is > 0 and < 27;

#if STUDIO_VIDEO
    // Only opt into a USB re-enumeration on a phone already configured by
    // the user. The SDK independently verifies the serial on the USB handle.
    internal static bool HasUsbFilter(Phone phone)
    {
        if (!OperatingSystem.IsWindows() || !SupportsQuickTime(phone) ||
            !File.Exists(Path.Combine(AppContext.BaseDirectory, "libusb0.dll"))) return false;
        var id = phone.Target.Id.Replace("-", "");
        if (id.Length == 0 || !id.All(char.IsAsciiHexDigit)) return false;
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Enum\USB\VID_05AC&PID_12A8\" + id);
            return key?.GetValue("UpperFilters") is string[] filters &&
                filters.Contains("libusb0", StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        { return false; }
    }

    internal static string? FindDecoder()
    {
        var bundled = Path.Combine(AppContext.BaseDirectory, "video", "ffmpeg.exe");
        if (File.Exists(bundled)) return bundled;
        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            if (!Path.IsPathFullyQualified(directory)) continue;
            var path = Path.Combine(directory, "ffmpeg.exe");
            if (File.Exists(path)) return path;
        }
        return null;
    }
#endif

    // Only the classic Instruments backend starts a lockdown service on iOS < 17.
    // Newer phones use RSD and a different, personalized image workflow.
    internal static bool CanPrepare(Phone phone, LockdownException error) =>
        error.ErrorCode == "InvalidService" && (phone.Target.Wifi || !OperatingSystem.IsMacOS()) &&
        Version.TryParse(phone.Version, out var version) && version.Major is > 0 and < 17;

    public static async Task<ScreenMirror?> StartAsync(Phone phone, Func<Task<bool>> confirm,
        Action<string> status, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var options = new MirrorOptions { Transport = phone.Target.Wifi ? MirrorTransport.WiFi : MirrorTransport.Usb };
#if STUDIO_VIDEO
        bool quickTime = HasUsbFilter(phone);
        if (OperatingSystem.IsWindows() && (quickTime || SupportsCoreDevice(phone)) && FindDecoder() is { } decoder)
        {
            status(quickTime ? "正在连接 USB 视频流，手机会短暂重连，请保持解锁…" : "正在连接 USB 视频流…");
            using var startup = CancellationTokenSource.CreateLinkedTokenSource(token);
            startup.CancelAfter(TimeSpan.FromSeconds(quickTime ? 24 : 10));
            try
            {
                return await ScreenMirror.StartAsync(phone.Target.Id, options with
                {
                    Backend = quickTime ? MirrorBackend.QuickTime : MirrorBackend.CoreDevice, Ffmpeg = decoder,
                    MaxFramesPerSecond = 60, MaxVideoEdge = 1600
                }, startup.Token);
            }
            catch (Exception e) when (!token.IsCancellationRequested && e is NotSupportedException or IOException
                or System.ComponentModel.Win32Exception or System.Threading.Channels.ChannelClosedException
                or System.Net.Sockets.SocketException or TimeoutException or OperationCanceledException or KeyNotFoundException
                or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or InvalidDataException)
            {
                token.ThrowIfCancellationRequested();
                status("视频流不可用，正在切换到截图模式…");
            }
        }
#endif
        async Task<ScreenMirror> Connect()
        {
            using var first = CancellationTokenSource.CreateLinkedTokenSource(token);
            first.CancelAfter(TimeSpan.FromSeconds(50));
            return await ScreenMirror.StartAsync(phone.Target.Id, options, first.Token);
        }

        try { return await Connect(); }
        catch (LockdownException e) when (CanPrepare(phone, e))
        {
            token.ThrowIfCancellationRequested();
            status("正在检查开发者镜像…");
            await CheckImageAsync(phone, token);

            token.ThrowIfCancellationRequested();
            if (!await confirm().WaitAsync(token)) return null;
            token.ThrowIfCancellationRequested();
            status("正在准备并挂载开发者镜像，请保持手机解锁和连接…");
            await MountImageAsync(phone, token);
        }

        token.ThrowIfCancellationRequested();
        status("开发者镜像已挂载，正在重新连接…");
        return await Connect();
    }

    private static async Task CheckImageAsync(Phone phone, CancellationToken token)
    {
        using var check = CancellationTokenSource.CreateLinkedTokenSource(token);
        check.CancelAfter(TimeSpan.FromSeconds(15));
        await using var client = await Devices.Open(phone.Target, check.Token);
        await VerifyAsync(client, phone, check.Token);
        var images = new MobileImageMounterClient(client);
        if (Version.Parse(phone.Version).Major >= 16 && !await images.GetDeveloperModeStatusAsync(check.Token))
            throw new InvalidOperationException("请在 iPhone 的「设置」→「隐私与安全性」中开启开发者模式后重试。");
        if (await images.IsMountedAsync("Developer", check.Token))
            throw new InvalidOperationException("开发者镜像已挂载，但投屏服务不可用。请解锁手机并重新连接。");
    }

    private static async Task MountImageAsync(Phone phone, CancellationToken token)
    {
        using var mount = CancellationTokenSource.CreateLinkedTokenSource(token);
        mount.CancelAfter(TimeSpan.FromMinutes(3));
        await using var device = await Devices.Open(phone.Target, mount.Token);
        await VerifyAsync(device, phone, mount.Token);
        try
        {
            await new MobileImageMounterClient(device).AutoMountAsync(replace: false, token: mount.Token);
        }
        catch (OperationCanceledException e) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException("准备开发者镜像超时。请检查网络和手机连接后重试。", e);
        }
        catch (HttpRequestException e)
        {
            throw new IOException("开发者镜像下载失败。请检查 GitHub 网络连接，或手动挂载匹配的镜像后重试。", e);
        }
    }

    // Re-check the exact device after the confirmation dialog. Never mount on a
    // replacement phone, switch transports, or enter the personalized image path.
    private static async Task VerifyAsync(LockdownClient client, Phone phone, CancellationToken token)
    {
        if (!client.IsSslEnabled || client.Device.ConnectionType != phone.Target.Route ||
            !Matches(phone, await client.GetStringValueAsync("UniqueDeviceID", cancellationToken: token),
                await client.GetStringValueAsync("ProductVersion", cancellationToken: token)))
            throw new InvalidOperationException("设备或系统版本已变化，请刷新设备信息后重试。");
    }

    internal static bool Matches(Phone phone, string? udid, string? version) =>
        version == phone.Version && !string.IsNullOrWhiteSpace(udid) &&
        string.Equals(phone.Target.Id.Replace("-", ""), udid.Replace("-", ""), StringComparison.OrdinalIgnoreCase);
}
