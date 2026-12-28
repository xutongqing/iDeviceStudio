#if STUDIO_VIDEO
using iMobileDevice.Managed.RemoteXpc;
using Microsoft.Win32;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace iDeviceStudio.Services;

// Original binding is journaled before any changes. A removal during capture
// leaves the journal in place for repair on the next attachment of this phone.
[SupportedOSPlatform("windows")]
internal static class VideoDriver
{
    private const string Journal = @"SOFTWARE\iDeviceStudio\QuickTime";
    private const string Interface = "{B8CFAEB4-9C37-44C2-B489-3E8309567BAD}";
    private const string Guids = "DeviceInterfaceGUIDs";
    private const string EnumRoot = @"SYSTEM\CurrentControlSet\Enum\";
    private static bool Equal(string? a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    private static string Key(string id) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(UsbFilter.Instance(id) ?? throw new InvalidDataException())));

    internal static bool Pending(string id)
    {
        using var journal = Registry.LocalMachine.OpenSubKey(Journal);
        return journal?.GetValue(Key(id)) != null;
    }

    private static RegistryKey Open(string key, bool write = false) =>
        Registry.LocalMachine.OpenSubKey(key, write) ?? throw new IOException("USB device unavailable.");

    internal static void VerifyChild(string id, string child)
    {
        if (!Equal(WindowsQuickTime.FindChild(id), child)) throw new IOException("Device changed.");
        using var dev = Open(EnumRoot + child);
        if (dev.GetValue("CompatibleIDs") is not string[] compatible || !UsbFilter.IsVideoInterface(compatible))
            throw new IOException("Not a QuickTime interface.");
    }

    private static string Child(string id)
    {
        for (int retry = 0; retry < 20; retry++)
        {
            if (WindowsQuickTime.FindChild(id) is string child)
            {
                VerifyChild(id, child);
                return child;
            }
            Thread.Sleep(250);
        }
        throw new IOException("QuickTime interface missing.");
    }

    private static (string Service, string Inf, string Version, string? NetId) Current(string child)
    {
        using var dev = Open(EnumRoot + child);
        using var driver = Open(@"SYSTEM\CurrentControlSet\Control\Class\" + (string?)dev.GetValue("Driver"));
        string service = (string?)dev.GetValue("Service") ?? "";
        string inf = (string?)driver.GetValue("InfPath") ?? "";
        if (Equal(service, "netaapl") && UsbFilter.IsPublishedInf(inf) &&
            Equal(driver.GetValue("MatchingDeviceId") as string, VideoDriverBinding.AppleId) &&
            Equal(driver.GetValue("InfSection") as string, "Netaapl.ndi"))
            return (service, inf, (string?)driver.GetValue("DriverVersion") ?? "", driver.GetValue("NetCfgInstanceId") as string);
        if (Equal(service, "WinUSB") && Equal(inf, "winusb.inf")) return (service, inf, "", null);
        throw new InvalidOperationException("Unexpected device driver.");
    }

    internal static bool HasAppleDriver(string child) => Equal(Current(child).Service, "netaapl");

    private static void CheckNetwork(string? network)
    {
        if (!Guid.TryParse(network, out var adapter)) throw new InvalidOperationException();
        foreach (var service in new[] { "Tcpip", "Tcpip6" })
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                $@"SYSTEM\CurrentControlSet\Services\{service}\Parameters\Interfaces\{adapter:B}");
            if (key == null) continue;
            if (key.GetValue("EnableDHCP") is 0 || !string.IsNullOrWhiteSpace(key.GetValue("NameServer") as string) ||
                key.GetValue("IPAddress") is string[] ips && ips.Any(ip => ip is not ("" or "0.0.0.0" or "::")) ||
                key.GetValue("DefaultGateway") is string[] gateways && gateways.Any(g => !string.IsNullOrEmpty(g)))
                throw new InvalidOperationException("Custom network settings.");
        }
    }

    internal static void Bind(string id)
    {
        var child = Child(id);
        var original = Current(child);
        using var parameters = Open(EnumRoot + child + @"\Device Parameters", true);
        using var journal = Registry.LocalMachine.CreateSubKey(Journal);
        var key = Key(id);
        if (journal.GetValue(key) != null) throw new InvalidOperationException();
        if (Equal(original.Service, "WinUSB")) return; // foreign binding, do not modify it
        CheckNetwork(original.NetId);
        if (parameters.GetValue(Guids) != null) throw new InvalidOperationException();
        VideoDriverBinding.Select(id, child, original.Inf, validateOnly: true);
        VideoDriverBinding.Select(id, child, null, validateOnly: true);
        VerifyChild(id, child);
        journal.SetValue(key, new[] { child, original.Inf, original.Version }, RegistryValueKind.MultiString);
        journal.Flush();
        parameters.SetValue(Guids, new[] { Interface }, RegistryValueKind.MultiString);
        VideoDriverBinding.Select(id, child, null);
        VerifyChild(id, child);
        if (!Equal(Current(child).Service, "WinUSB")) throw new IOException("WinUSB failed to start.");
    }

    internal static bool Restore(string id)
    {
        using var journal = Registry.LocalMachine.OpenSubKey(Journal, true);
        var key = Key(id);
        if (journal?.GetValue(key) == null) return false;
        if (journal.GetValue(key) is not string[] saved || saved.Length != 3 || !UsbFilter.IsPublishedInf(saved[1]) ||
            !Equal(Child(id), saved[0])) throw new IOException("Recovery device mismatch.");
        string child = saved[0];
        var current = Current(child);
        using (var parameters = Open(EnumRoot + child + @"\Device Parameters", true))
        {
            if (parameters.GetValue(Guids) is string[] guids && guids.Length == 1 && Equal(guids[0], Interface))
                parameters.DeleteValue(Guids);
            else if (parameters.GetValue(Guids) != null) throw new IOException("Unexpected USB interface settings.");
        }
        if (Equal(current.Service, "WinUSB")) VideoDriverBinding.Select(id, child, saved[1]);
        VerifyChild(id, child);
        var restored = Current(child);
        if (!Equal(restored.Service, "netaapl") || !Equal(restored.Inf, saved[1]) || restored.Version != saved[2])
            throw new IOException("Apple driver restoration could not be verified.");
        journal.DeleteValue(key);
        journal.Flush();
        return true;
    }
}
#endif
