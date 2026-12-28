using System.Runtime.CompilerServices;
using iMobileDevice.Managed.Services;
using iMobileDevice.Managed.Afc;
using iMobileDevice.Managed.Apps;
using iMobileDevice.Managed.Backup;
using iMobileDevice.Managed.Lockdown;
using iMobileDevice.Managed.Plist;
using iMobileDevice.Managed.Usbmuxd;

namespace iDeviceStudio.Services;

internal static class Devices
{
    public static async Task<Target[]> FindAsync(CancellationToken token) =>
        (await new UsbmuxdClient().ListDevicesAsync(token))
        .Where(d => d.ConnectionType is UsbmuxdConnectionType.Usb or UsbmuxdConnectionType.Network)
        .Where(d => !string.IsNullOrWhiteSpace(d.SerialNumber))
        .Select(d => new Target(d.SerialNumber, d.ConnectionType)).Distinct()
        .OrderBy(t => t.Wifi).ThenBy(t => t.Id).ToArray();

    // Resolve this exact device and route on every operation, even after reconnects.
    internal static Task<LockdownClient> Open(Target target, CancellationToken token) =>
        LockdownClient.ConnectByUdidAsync(target.Id, connectionType: target.Route,
            label: "iDeviceStudio", autoPair: false, cancellationToken: token);

    private static async Task<PlistDictionary> ReadOptional(LockdownClient client, string domain, CancellationToken token)
    {
        try { return await client.GetAllValuesAsync(domain, token); }
        catch (LockdownException) when (!client.IsTransportFaulted) { return new(); }
    }

    public static async Task<Phone> DescribeAsync(Target target, CancellationToken token)
    {
        await using var client = await Open(target, token);
        var info = await client.GetAllValuesAsync(cancellationToken: token);
        var battery = await ReadOptional(client, "com.apple.mobile.battery", token);
        var disk = await ReadOptional(client, "com.apple.disk_usage", token);
        var level = battery.GetInt64("BatteryCurrentCapacity");
        return new(target, info.GetString("DeviceName") ?? "iPhone", info.GetString("ProductType") ?? "iPhone",
            info.GetString("ProductVersion") ?? "—", info.GetString("BuildVersion") ?? "—",
            info.GetString("SerialNumber") ?? "—", level is >= 0 and <= 100 ? level : null,
            battery.GetBoolean("BatteryIsCharging") ?? false, Space.Create(disk.GetInt64("TotalDiskCapacity"),
                disk.GetInt64("TotalDataCapacity"), disk.GetInt64("AmountDataAvailable")));
    }

    public static async Task<Installed[]> ApplicationsAsync(Target target, CancellationToken token)
    {
        await using var client = await Open(target, token);
        await using var proxy = await InstallationProxyClient.ConnectAsync(client, token);
        var apps = await proxy.ListAsync(calculateSizes: true, cancellationToken: token);
        return apps.Where(a => !a.IsPlaceholder).Select(a => new Installed(a.BundleIdentifier,
            a.DisplayName ?? a.Properties.GetString("CFBundleName") ?? a.BundleIdentifier,
            a.Version ?? "—", a.ApplicationType == "User", a.StaticDiskUsage is null && a.DynamicDiskUsage is null
                ? null : (a.StaticDiskUsage ?? 0) + (a.DynamicDiskUsage ?? 0))).ToArray();
    }

    public static async IAsyncEnumerable<(string Id, byte[] Bytes)> IconsAsync(Target target,
        IEnumerable<string> ids, [EnumeratorCancellation] CancellationToken token)
    {
        await using var client = await Open(target, token);
        await using var board = await SpringBoardServicesClient.ConnectAsync(client, token);
        foreach (var id in ids)
        {
            byte[] bytes;
            try { bytes = await board.GetIconPngDataAsync(id, token); }
            catch (InvalidDataException) { continue; }
            if (bytes.Length <= 4 * 1024 * 1024) yield return (id, bytes);
        }
    }

    public static async Task InstallAsync(Target target, string ipa, IProgress<AppOperationProgress> progress, CancellationToken token)
    {
        await using var client = await Open(target, token);
        await InstallationProxyClient.InstallAsync(client, ipa, progress: progress, cancellationToken: token);
    }

    public static async Task UninstallAsync(Target target, Installed app, CancellationToken token)
    {
        if (!app.User) throw new InvalidOperationException("System app");
        await using var client = await Open(target, token);
        await using var proxy = await InstallationProxyClient.ConnectAsync(client, token);
        await proxy.UninstallAsync(app.Id, cancellationToken: token);
    }

    public static async Task<Entry[]> BrowseAsync(Target target, string path, CancellationToken token)
    {
        await using var client = await Open(target, token);
        await using var afc = await AfcClient.ConnectAsync(client, token);
        var files = await afc.ListDirectoryAsync(path, cancellationToken: token);
        return files.Where(f => f.StatError == null && (f.IsDirectory || f.IsRegularFile))
            .Select(f => new Entry(f.Path, f.Name, f.IsDirectory, f.Size, f.Info.ModifyTime))
            .OrderByDescending(f => f.Folder).ThenBy(f => f.Name).ToArray();
    }

    public static async Task ExportAsync(Target target, Entry entry, string folder, CancellationToken token)
    {
        await using var client = await Open(target, token);
        await using var afc = await AfcClient.ConnectAsync(client, token);
        // A fresh, unique directory avoids replacing an existing export.
        string root = NewFolder(folder, "Export");
        await afc.PullAsync(entry.Path, root, cancellationToken: token);
    }

    public static string NewFolder(string parent, string operation)
    {
        string directory = Path.Combine(parent, $"iDeviceStudio-{operation}-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..8]}");
        Directory.CreateDirectory(directory);
        return directory;
    }

    public static async Task<(bool Encrypted, BackupSpaceInfo Space)> PreflightAsync(Target target, string path, CancellationToken token)
    {
        await using var client = await Open(target, token);
        var backup = new MobileBackupClient(client);
        return (await backup.GetWillEncryptAsync(token), await backup.GetBackupSpaceAsync(path, token));
    }

    public static async Task BackupAsync(Target target, string folder, bool encrypted, IProgress<double> progress, CancellationToken token)
    {
        await using var client = await Open(target, token);
        var backup = new MobileBackupClient(client);
        if (await backup.GetWillEncryptAsync(token) != encrypted)
            throw new InvalidOperationException("Encryption changed");
        await backup.BackupAsync(NewFolder(folder, "Backup"), full: true, progress: progress, cancellationToken: token);
    }
}
