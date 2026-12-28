#if STUDIO_VIDEO
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace iDeviceStudio.Services;

// SetupAPI's device-specific install, never UpdateDriverForPlugAndPlayDevices
// (which would affect every phone with the same hardware ID).
[SupportedOSPlatform("windows")]
internal static class VideoDriverBinding
{
    internal const string AppleId = @"USB\VID_05AC&PID_12A8&MI_02";
    private const uint ClassDrivers = 1, Compatible = 2, InheritClassDrivers = 2, SingleInf = 0x10000;

    public static void Select(string id, string child, string? appleInf, bool validateOnly = false)
    {
        bool apple = appleInf != null;
        string inf = appleInf ?? "winusb.inf";
        if (apple && !UsbFilter.IsPublishedInf(inf)) throw new InvalidDataException();
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF", inf);
        nint set = SetupDiCreateDeviceInfoList(0, 0);
        if (set == -1 || set == 0) throw new Win32Exception();
        try
        {
            var dev = new Device { Size = Marshal.SizeOf<Device>() };
            var options = new InstallParams { Size = Marshal.SizeOf<InstallParams>() };
            // For the inbox driver we need the generic WinUSB model in its own
            // class. To restore, require an exact compatible Apple hardware ID.
            if (apple) Check(SetupDiOpenDeviceInfoW(set, child, 0, 0, ref dev));
            nint instance = apple ? Marshal.AllocHGlobal(dev.Size) : 0;
            try
            {
                if (apple) Marshal.StructureToPtr(dev, instance, false);
                Check(SetupDiGetDeviceInstallParamsW(set, instance, ref options));
                options.Flags |= SingleInf;
                if (!apple) options.FlagsEx |= 0x800; // include system-supplied models
                options.Path = path;
                Check(SetupDiSetDeviceInstallParamsW(set, instance, ref options));
                Check(SetupDiBuildDriverInfoList(set, instance, apple ? Compatible : ClassDrivers));
                if (apple) dev = Marshal.PtrToStructure<Device>(instance);
            }
            finally { if (instance != 0) Marshal.FreeHGlobal(instance); }
            if (!apple) Check(SetupDiOpenDeviceInfoW(set, child, 0, InheritClassDrivers, ref dev));
            var driver = new Driver { Size = Marshal.SizeOf<Driver>() };
            for (uint index = 0; SetupDiEnumDriverInfoW(set, ref dev, apple ? Compatible : ClassDrivers,
                     index, ref driver); index++)
            {
                var detail = new byte[8192];
                BitConverter.TryWriteBytes(detail, Marshal.SizeOf<Detail>());
                Check(SetupDiGetDriverInfoDetailW(set, ref dev, ref driver, detail, detail.Length, 0));
                if (!Match(detail, path, apple)) continue;
                if (validateOnly) return;
                VideoDriver.VerifyChild(id, child);
                Check(DiInstallDevice(0, set, ref dev, ref driver, 0, out bool reboot));
                if (reboot) throw new IOException("USB driver change pending restart.");
                return;
            }
            throw new IOException("Original Apple or Microsoft driver not found.");
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }

    private static bool Match(byte[] result, string path, bool apple)
    {
        var pin = GCHandle.Alloc(result, GCHandleType.Pinned);
        try
        {
            nint start = pin.AddrOfPinnedObject();
            var detail = Marshal.PtrToStructure<Detail>(start);
            string? hw = Marshal.PtrToStringUni(start + Marshal.OffsetOf<Detail>(nameof(Detail.FirstChar)));
            return string.Equals(detail.File, path, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(detail.Section, apple ? "Netaapl.ndi" : "WINUSB", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(hw, apple ? AppleId : @"USB\MS_COMP_WINUSB", StringComparison.OrdinalIgnoreCase);
        }
        finally { pin.Free(); }
    }

    private static void Check(bool ok)
    {
        if (!ok) throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Device { public int Size; public Guid Class; public uint Node; public nint Reserved; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct InstallParams
    {
        public int Size;
        public uint Flags, FlagsEx;
        public nint Parent, Handler, Context, Queue, Reserved;
        public uint Spare;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Path;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Driver
    {
        public int Size, Type;
        public nint Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Description, Manufacturer, Provider;
        public long Date, Version;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Detail
    {
        public int Size, DateLow, DateHigh, Offset, Length;
        public nint Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Section;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string File;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Description;
        public ushort FirstChar;
    }

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern nint SetupDiCreateDeviceInfoList(nint cls, nint parent);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool SetupDiOpenDeviceInfoW(nint set, string name, nint parent, uint flags, ref Device device);
    [DllImport("setupapi.dll", SetLastError = true, ExactSpelling = true)]
    private static extern bool SetupDiGetDeviceInstallParamsW(nint set, nint dev, ref InstallParams options);
    [DllImport("setupapi.dll", SetLastError = true, ExactSpelling = true)]
    private static extern bool SetupDiSetDeviceInstallParamsW(nint set, nint dev, ref InstallParams options);
    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiBuildDriverInfoList(nint set, nint dev, uint type);
    [DllImport("setupapi.dll", SetLastError = true, ExactSpelling = true)]
    private static extern bool SetupDiEnumDriverInfoW(nint set, ref Device dev, uint type, uint index, ref Driver driver);
    [DllImport("setupapi.dll", SetLastError = true, ExactSpelling = true)]
    private static extern bool SetupDiGetDriverInfoDetailW(nint set, ref Device dev, ref Driver driver,
        [In, Out] byte[] buffer, int size, nint needed);
    [DllImport("setupapi.dll")]
    private static extern bool SetupDiDestroyDeviceInfoList(nint set);
    [DllImport("newdev.dll", SetLastError = true)]
    private static extern bool DiInstallDevice(nint parent, nint set, ref Device dev, ref Driver driver,
        uint flags, out bool reboot);
}
#endif
