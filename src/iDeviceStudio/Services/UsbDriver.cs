#if STUDIO_VIDEO
using Microsoft.Win32;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace iDeviceStudio.Services;

// The elevated process accepts only an iPhone serial. Paths, service name,
// driver version and device type are fixed, including when invoked directly.
[SupportedOSPlatform("windows")]
internal static class UsbDriver
{
    internal const string InstallSwitch = "--configure-quicktime";
    internal enum Result { Configured, DeviceChanged, InvalidPackage, ServiceConflict, Failed }
    private static readonly string Package = Path.Combine(AppContext.BaseDirectory, "video", "usb");
    private const string DriverHash = "CDA0070FE4F7C5DE5D3BB06FA6D7E29E6F6740C0F2FA319FB5C1AF235D78D616";
    private static readonly (string Path, string Sha256)[] Files =
    [
        ("libusb0.cat", "8556E3387CEDE278353D0F6BBD74197F0ED43186E4891B1114491855BB9C66AB"),
        ("libusb0.inf", "62ABAB852A7FE61CFC9490A57908ED2793F3681575FABFB52987FEB44FD51AA3"),
        (@"amd64\libusb0.sys", DriverHash),
        (@"amd64\libusb0.dll", "0CD18719D5701E9CC642FC93A83F13830931D6F29F664FEDBDF212BCB7C349BD"),
        (@"x86\libusb0_x86.dll", "F56C6F28BFB864761CEBC05494B56AF8BED97493F3B6E7B19AFCB8F1ABCD2CBE")
    ];

    internal static bool Available => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041) &&
        RuntimeInformation.OSArchitecture == Architecture.X64 &&
        Files.All(f => File.Exists(Path.Combine(Package, f.Path)));

    internal static async Task ConfigureAsync(Phone phone, Action<string> status, CancellationToken token)
    {
        if (!Available || UsbFilter.Check(phone) != UsbState.Missing)
            throw new IOException("手机或驱动状态已变化，请刷新后重试。");
        await using (var client = await Devices.Open(phone.Target, token))
            await MirrorStartup.VerifyAsync(client, phone, token);
        token.ThrowIfCancellationRequested();
        status("正在配置所选 iPhone 的 USB 驱动，请在 Windows 提示时确认。");
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "iDeviceStudio.exe"))
        {
            UseShellExecute = true, Verb = "runas", WorkingDirectory = Environment.SystemDirectory,
            ArgumentList = { InstallSwitch, phone.Target.Id }
        };
        try
        {
            // A cancellation must not terminate a driver update in progress.
            using var helper = await Task.Run(() => Process.Start(start), token)
                ?? throw new IOException("无法启动驱动配置程序。");
            await helper.WaitForExitAsync();
            token.ThrowIfCancellationRequested();
            if (helper.ExitCode != 0) throw new IOException((Result)helper.ExitCode switch
            {
                Result.DeviceChanged => "所选 iPhone 已断开或发生变化，请重新连接。",
                Result.InvalidPackage => "驱动包校验失败，请重新解压完整的 Windows 视频版。",
                Result.ServiceConflict => "系统已有其他版本的 libusb0 驱动，已保留原配置。",
                _ => "Windows 未能配置 USB 过滤驱动，请检查管理员权限和设备连接。"
            });
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223)
        {
            throw new OperationCanceledException("已取消管理员授权。", e, token);
        }

        status("驱动已配置，正在等待这台 iPhone 重新连接…");
        var elapsed = Stopwatch.StartNew();
        while (elapsed.Elapsed < TimeSpan.FromSeconds(90))
        {
            await Task.Delay(700, token);
            if (UsbFilter.Check(phone) == UsbState.Ready)
            {
                try
                {
                    if ((await Devices.FindAsync(token)).Contains(phone.Target)) return;
                }
                catch (Exception e) when (e is IOException or System.Net.Sockets.SocketException)
                {
                    // Apple's service may not yet be ready after re-enumeration.
                }
            }
            if (elapsed.Elapsed.TotalSeconds >= 7)
                status($"请拔插 {phone.Model}（{phone.Target.Hint}）的数据线并保持解锁，重连后将自动投屏。");
        }
        throw new TimeoutException("驱动已配置，尚未检测到重连。请拔插数据线并解锁手机，再开始投屏。");
    }

    internal static Result Install(string id)
    {
        if (UsbFilter.Instance(id) is not { } instance) return Result.DeviceChanged;
        try
        {
            if (!Available || !VerifyPackage(Package)) return Result.InvalidPackage;
            if (UsbFilter.Inspect(instance, out _, out _) != UsbState.Missing) return Result.DeviceChanged;
            if (!EnsureService()) return Result.ServiceConflict;
            if (UsbFilter.Inspect(instance, out var node, out var filters) != UsbState.Missing)
                return Result.DeviceChanged;
            UsbFilter.Attach(node, filters);
            // A busy device may need a physical replug. The caller checks the
            // active stack in either case. Do not restart a hub or the PC.
            RestartPhone(id);
            return Result.Configured;
        }
        catch (Exception) { return Result.Failed; }
    }

    internal static bool RestartPhone(string id) => UsbFilter.Instance(id) is { } instance &&
        Run("pnputil.exe", "/restart-device", instance);

    private static bool Matches(string path, string hash)
    {
        using var file = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(file)) == hash;
    }

    internal static bool VerifyPackage(string folder) =>
        Files.All(f => Matches(Path.Combine(folder, f.Path), f.Sha256));

    internal static bool VerifyLibrary() =>
        Matches(Path.Combine(AppContext.BaseDirectory, "libusb0.dll"), Files[3].Sha256);

    private static bool EnsureService()
    {
        using var service = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\libusb0");
        if (service != null)
        {
            // Never replace a driver another application may be using.
            if (service.GetValue("Type") is not 1 || service.GetValue("Start") is not 3 ||
                service.GetValue("ImagePath") is not string path) return false;
            const string prefix = @"\SystemRoot\";
            if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) path = path[prefix.Length..];
            if (!path.StartsWith(@"system32\", StringComparison.OrdinalIgnoreCase)) return false;
            return Matches(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), path), DriverHash);
        }

        string driver = StageDriver();
        if (!Run("sc.exe", "create", "libusb0", "type=", "kernel", "start=", "demand",
            "binPath=", @"\SystemRoot\System32\" + Path.GetRelativePath(Environment.SystemDirectory, driver),
            "DisplayName=", "libusb-win32 - Kernel Driver, Version 1.4.0.2"))
            throw new IOException("无法注册 libusb0 驱动服务。");
        return true;
    }

    private static string StageDriver()
    {
        // Stage through Windows' signed driver store, without installing the INF
        // as the function driver for any hardware ID. Use the protected copy.
        var published = new StringBuilder(1024);
        var stored = new StringBuilder(1024);
        if (!SetupCopyOEMInfW(Path.Combine(Package, "libusb0.inf"), null, 1, 0,
                published, published.Capacity, out _, 0) ||
            !SetupGetInfDriverStoreLocationW(published.ToString(), 0, null, stored, stored.Capacity, out _))
            throw new Win32Exception();
        string directory = Path.GetDirectoryName(stored.ToString())!;
        string root = Path.Combine(Environment.SystemDirectory, @"DriverStore\FileRepository\");
        if (!directory.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !VerifyPackage(directory))
            throw new IOException("无法验证 Windows 驱动存储中的文件。");
        return Path.Combine(directory, @"amd64\libusb0.sys");
    }

    private static bool Run(string tool, params string[] args)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, tool))
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory
        };
        foreach (var argument in args) info.ArgumentList.Add(argument);
        using var process = Process.Start(info);
        return process != null && process.WaitForExit(30000) && process.ExitCode == 0;
    }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool SetupCopyOEMInfW(string inf, string? media, uint mediaType, uint flags,
        StringBuilder destination, int size, out uint required, nint component);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool SetupGetInfDriverStoreLocationW(string inf, nint platform, string? locale,
        StringBuilder destination, int size, out uint required);
}
#endif
