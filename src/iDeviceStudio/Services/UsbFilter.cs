using System.Runtime.InteropServices;
using System.Text;

namespace iDeviceStudio.Services;

internal enum UsbState { Unavailable, Missing, Reconnect, Ready }

// Match the exact composite parent. Hardware IDs also match other iPhones.
internal static class UsbFilter
{
    internal static bool IsPublishedInf(string file) =>
        file.StartsWith("oem", StringComparison.OrdinalIgnoreCase) &&
        file.EndsWith(".inf", StringComparison.OrdinalIgnoreCase) &&
        file.Length is > 7 and <= 16 && file[3..^4].All(char.IsAsciiDigit);

    internal static bool IsVideoInterface(string[] ids) =>
        ids.Contains(@"USB\Class_ff&SubClass_2a&Prot_ff", StringComparer.OrdinalIgnoreCase);

    internal static string? Instance(string udid)
    {
        if (udid.Length == 25 && udid[8] == '-') udid = udid.Remove(8, 1);
        if (udid.Length is not (24 or 40) || !udid.All(char.IsAsciiHexDigit)) return null;
        return @"USB\VID_05AC&PID_12A8\" + udid.ToUpperInvariant();
    }

    internal static UsbState Check(Phone phone)
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64 ||
            !MirrorStartup.SupportsQuickTime(phone) || !phone.Product.StartsWith("iPhone", StringComparison.Ordinal) ||
            !File.Exists(Path.Combine(AppContext.BaseDirectory, "libusb0.dll")) ||
            Instance(phone.Target.Id) is not { } instance) return UsbState.Unavailable;
        try { return Inspect(instance, out _, out _); }
        catch (IOException) { return UsbState.Unavailable; }
    }

    internal static UsbState Classify(string[] filters, string[] stack)
    {
        if (!stack.Contains(@"\Driver\usbccgp", StringComparer.OrdinalIgnoreCase)) return UsbState.Unavailable;
        if (!filters.Contains("libusb0", StringComparer.OrdinalIgnoreCase)) return UsbState.Missing;
        return stack.Contains(@"\Driver\libusb0", StringComparer.OrdinalIgnoreCase)
            ? UsbState.Ready : UsbState.Reconnect;
    }

    internal static UsbState Inspect(string instance, out uint node, out string[] filters)
    {
        filters = [];
        if (CM_Locate_DevNodeW(out node, instance, 0) != 0) return UsbState.Unavailable;
        filters = Read(node, UpperFilters, optional: true);
        return Classify(filters, Read(node, Stack));
    }

    // Only append to the existing per-instance MULTI_SZ. Never change the class,
    // Apple lower filter or function driver.
    internal static void Attach(uint node, string[] filters)
    {
        var value = Encoding.Unicode.GetBytes(string.Join('\0', filters.Append("libusb0")) + "\0\0");
        if (CM_Set_DevNode_PropertyW(node, in UpperFilters, StringList, value, value.Length, 0) != 0)
            throw new IOException("无法更新所选设备的 USB 过滤驱动。");
    }

    private static string[] Read(uint node, PropertyKey key, bool optional = false)
    {
        var buffer = new byte[8192];
        int length = buffer.Length;
        uint error = CM_Get_DevNode_PropertyW(node, in key, out uint type, buffer, ref length, 0);
        if (optional && error == 0x25) return []; // CR_NO_SUCH_VALUE
        if (error != 0 || type != StringList || length < 2 || length % 2 != 0)
            throw new IOException("无法读取 USB 设备属性。");
        return Encoding.Unicode.GetString(buffer, 0, length).Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct PropertyKey(Guid Format, uint Id);
    private const uint StringList = 0x2012; // DEVPROP_TYPE_STRING_LIST
    private static readonly PropertyKey UpperFilters = new(new("a45c254e-df1c-4efd-8020-67d146a850e0"), 19);
    private static readonly PropertyKey Stack = new(new("540b947e-8b40-45bc-a8a2-6a0b894cbda2"), 14);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Locate_DevNodeW(out uint node, string instance, uint flags);
    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    private static extern uint CM_Get_DevNode_PropertyW(uint node, in PropertyKey key, out uint type,
        [Out] byte[] buffer, ref int length, uint flags);
    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    private static extern uint CM_Set_DevNode_PropertyW(uint node, in PropertyKey key, uint type,
        byte[] buffer, int length, uint flags);
}
