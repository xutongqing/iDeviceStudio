#if STUDIO_VIDEO
using iMobileDevice.Managed.RemoteXpc;
using iMobileDevice.Managed.Usbmuxd;
using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace iDeviceStudio.Services;

// The unprivileged UI reads video directly. The elevated child handles only
// fixed, device-specific PnP operations and owns the USB mode for its lifetime.
[SupportedOSPlatform("windows")]
internal sealed class SharedQuickTime(NamedPipeServerStream pipe, Process helper, string id) : IAsyncDisposable
{
    internal const string Switch = "--share-quicktime";
    internal const string Repair = "--restore-quicktime";
    private const string Prefix = "iDeviceStudio-Video-";
    private enum Result { Ok, Failed, Conflict, Incompatible, RestoreFailed, Reconnect }
    internal string Child { get; private set; } = "";

    internal static async Task<SharedQuickTime?> Start(Phone phone, bool repair, CancellationToken token)
    {
        string id = phone.Target.Id;
        if (UsbFilter.Check(phone) != UsbState.Ready) throw new IOException("USB 设备已变化，请重新连接。");
        await using (var client = await Devices.Open(phone.Target, token))
            await MirrorStartup.VerifyAsync(client, phone, token);
        var name = Guid.NewGuid().ToString("N");
        var pipe = new NamedPipeServerStream(Prefix + name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var info = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "iDeviceStudio.exe"))
        {
            Verb = "runas", UseShellExecute = true, WorkingDirectory = Environment.SystemDirectory,
            ArgumentList = { repair ? Repair : Switch, id, name }
        };
        SharedQuickTime? lease = null;
        try
        {
            var process = await Task.Run(() => Process.Start(info), token)
                ?? throw new IOException("无法启动 USB 驱动管理程序。");
            lease = new SharedQuickTime(pipe, process, id);
            using var startup = CancellationTokenSource.CreateLinkedTokenSource(token);
            startup.CancelAfter(TimeSpan.FromSeconds(45));
            var connected = pipe.WaitForConnectionAsync(startup.Token);
            var exited = process.WaitForExitAsync(startup.Token);
            if (await Task.WhenAny(connected, exited) == connected)
            {
                await connected;
                byte[] ready = new byte[1];
                if (await pipe.ReadAsync(ready, startup.Token) == 1 && ready[0] == 1 && !repair)
                {
                    lease.Child = WindowsQuickTime.FindChild(id) ?? throw new IOException("视频接口已断开。");
                    return lease;
                }
            }
            await exited;
            await lease.DisposeAsync();
            if (repair) return null;
            throw new IOException("无法建立共享视频连接。");
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223)
        {
            pipe.Dispose();
            throw new IOException("已取消管理员授权，未启动高清投屏。", e);
        }
        catch
        {
            if (lease != null) await lease.DisposeAsync();
            else pipe.Dispose();
            throw;
        }
    }

    private bool released;
    public async ValueTask DisposeAsync()
    {
        if (released) return;
        released = true;
        // EOF is also generated on UI crash. Wait for the driver's final status.
        pipe.Dispose();
        using (helper)
        {
            await helper.WaitForExitAsync();
            if (helper.ExitCode != 0) throw new IOException((Result)helper.ExitCode switch
            {
                Result.Conflict => "这台 iPhone 的 USB 接口正在使用，请先关闭其他投屏窗口或 USB 网络共享。",
                Result.Incompatible => "该视频接口有自定义配置或不兼容，已保留原设置。可使用截图模式。",
                Result.RestoreFailed => "视频驱动尚未恢复，请重连同一台 iPhone 并点击「恢复 Apple 驱动」。",
                Result.Reconnect => "请重新插拔这台 iPhone 的数据线，以恢复普通 USB 连接。",
                _ => "共享视频接口启动失败，请保持解锁，或使用截图模式。"
            });
        }
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        try
        {
            await Task.Delay(800, timeout.Token);
            while (true)
            {
                try
                {
                    if (WindowsQuickTime.FindChild(id) == null &&
                        await new UsbmuxdClient().SelectDeviceAsync(id, UsbmuxdConnectionType.Usb, timeout.Token) != null)
                        return;
                }
                catch (Exception e) when (e is IOException or System.Net.Sockets.SocketException)
                {
                    // Apple Mobile Device may close the socket while re-enumerating.
                }
                await Task.Delay(350, timeout.Token);
            }
        }
        catch (OperationCanceledException) { throw new IOException("请重新插拔手机数据线以恢复 USB 连接。"); }
    }

    internal static int Run(string id, string name, bool repair)
    {
        if (UsbFilter.Instance(id) is not { } instance || !Guid.TryParseExact(name, "N", out _))
            return (int)Result.Failed;
        try
        {
            using var pipe = new NamedPipeClientStream(".", Prefix + name, PipeDirection.InOut,
                PipeOptions.None, TokenImpersonationLevel.Anonymous);
            pipe.Connect(8000);
            using var guard = new EventWaitHandle(false, EventResetMode.ManualReset,
                @"Global\" + Prefix + instance.Split('\\')[^1], out bool acquired);
            if (!acquired) return (int)Result.Conflict;
            if (UsbFilter.Inspect(instance, out _, out _) != UsbState.Ready || !UsbDriver.VerifyLibrary())
                return (int)Result.Failed;
            bool pending = VideoDriver.Pending(id);
            if (repair && !pending) return (int)Result.Ok;
            if (!repair && pending) return (int)Result.RestoreFailed;
            // Never interrupt an existing USB Ethernet connection.
            if (WindowsQuickTime.FindChild(id) is { } existing)
            {
                if (!repair) return (int)Result.Conflict;
                VideoDriver.VerifyChild(id, existing);
            }
            Result result = Result.Ok;
            bool restored = false;
            using (WindowsQuickTime.Activate(id, recoverInterruptedSession: pending))
            {
                try
                {
                    if (!repair)
                    {
                        VideoDriver.Bind(id);
                        pipe.WriteByte(1);
                        pipe.ReadByte();
                    }
                }
                catch (InvalidOperationException) { result = Result.Incompatible; }
                catch (Exception) { result = Result.Failed; }
                finally
                {
                    try { restored = VideoDriver.Restore(id); }
                    catch (Exception) { result = Result.RestoreFailed; }
                }
            }
            // A startup cancellation can close the pipe before the ready byte.
            // Still verify recovery, but only if we actually owned the binding.
            if (restored && !ReturnToNormalMode(id)) return (int)Result.Reconnect;
            return (int)result;
        }
        catch (Exception) { return (int)Result.Failed; }
    }

    private static bool ReturnToNormalMode(string id)
    {
        // If the UI exits immediately after binding, Windows may invalidate the
        // parent handle before the mode-off control transfer reaches the phone.
        for (int i = 0; i < 16; i++)
        {
            Thread.Sleep(250);
            if (WindowsQuickTime.FindChild(id) == null) return true;
        }
        if (WindowsQuickTime.FindChild(id) is not { } child) return true;
        VideoDriver.VerifyChild(id, child);
        if (!VideoDriver.HasAppleDriver(child) || VideoDriver.Pending(id)) return false;
        return UsbDriver.RestartPhone(id) && WindowsQuickTime.FindChild(id) == null;
    }
}
#endif
