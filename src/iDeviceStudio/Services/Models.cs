using iMobileDevice.Managed.Usbmuxd;

namespace iDeviceStudio.Services;

internal sealed record Target(string Id, UsbmuxdConnectionType Route)
{
    public bool Wifi => Route == UsbmuxdConnectionType.Network;
    public string Link => Wifi ? "Wi-Fi" : "USB";
    public string Hint => Id.Length > 6 ? "•••• " + Id[^6..] : Id;
}

internal sealed record Space(long Total, long Data, long Free)
{
    public long Used => Total - Free;
    public long System => Total - Data;
    public int Percent => (int)Math.Round(Used * 100.0 / Total);
    public static Space? Create(long? disk, long? data, long? free)
    {
        long? volume = data ?? disk;
        if (volume is not > 0 || free is not >= 0 || free > volume) return null;
        return new(Math.Max(disk ?? 0, volume.Value), volume.Value, free.Value);
    }

    public static string Size(long? n) => n switch
    {
        null or < 0 => "—",
        < 1000 => $"{n} B",
        < 1000000 => $"{n / 1e3:0.#} KB",
        < 1000000000 => $"{n / 1e6:0.#} MB",
        _ => $"{n / 1e9:0.#} GB"
    };
}

internal sealed record Phone(Target Target, string Name, string Product, string Version,
    string Build, string Serial, long? Battery, bool Charging, Space? Space)
{
    public string Model => Product switch
    {
        "iPhone11,2" => "iPhone XS", "iPhone11,4" or "iPhone11,6" => "iPhone XS Max", "iPhone11,8" => "iPhone XR",
        "iPhone12,1" => "iPhone 11", "iPhone12,3" => "iPhone 11 Pro", "iPhone12,5" => "iPhone 11 Pro Max",
        "iPhone13,1" => "iPhone 12 mini", "iPhone13,2" => "iPhone 12", "iPhone13,3" => "iPhone 12 Pro",
        "iPhone13,4" => "iPhone 12 Pro Max", "iPhone14,2" => "iPhone 13 Pro", "iPhone14,3" => "iPhone 13 Pro Max",
        "iPhone14,4" => "iPhone 13 mini", "iPhone14,5" => "iPhone 13", "iPhone14,7" => "iPhone 14",
        "iPhone14,8" => "iPhone 14 Plus", "iPhone15,2" => "iPhone 14 Pro", "iPhone15,3" => "iPhone 14 Pro Max",
        "iPhone15,4" => "iPhone 15", "iPhone15,5" => "iPhone 15 Plus", "iPhone16,1" => "iPhone 15 Pro",
        "iPhone16,2" => "iPhone 15 Pro Max", "iPhone17,1" => "iPhone 16 Pro", "iPhone17,2" => "iPhone 16 Pro Max",
        "iPhone17,3" => "iPhone 16", "iPhone17,4" => "iPhone 16 Plus", "iPhone17,5" => "iPhone 16e",
        _ => Product
    };
}

internal sealed record Installed(string Id, string Name, string Version, bool User, long? Size)
{
    public bool Matches(string term, int scope) => (scope == 0 || (scope == 1) == User)
        && (Name.Contains(term.Trim(), StringComparison.OrdinalIgnoreCase)
         || Id.Contains(term.Trim(), StringComparison.OrdinalIgnoreCase));
}

internal sealed record Entry(string Path, string Name, bool Folder, long Size, DateTimeOffset? Date);

internal static class Examples
{
    public static readonly Phone Phone = new(new("00000000-0000000000000000", UsbmuxdConnectionType.Usb),
        "星辰的 iPhone", "iPhone17,1", "18.5", "22F76", "DEMO012345", 86, true,
        new(256000000000, 238700000000, 99200000000));

    public static readonly Installed[] Apps =
    [
        new("com.example.orbit", "Orbit", "4.3.0", true, 231000000),
        new("com.example.ink", "墨迹笔记", "2.1.6", true, 95800000),
        new("com.example.wave", "Wave Music", "6.3.8", true, 1460000000),
        new("com.example.focus", "专注时钟", "1.5.3", true, 27400000),
        new("com.example.luma", "Luma", "3.4.2", true, 463000000),
        new("com.example.travel", "漫游地图", "3.2.0", true, 286000000),
        new("com.apple.mobilesafari", "Safari", "18.5", false, 188000000),
        new("com.apple.Maps", "地图", "1.0", false, 198000000),
        new("com.apple.camera", "相机", "1.0", false, 43100000)
    ];

    public static Entry[] Files(string path) => path == "/"
        ? SelectFolderEntries(["DCIM", "Downloads", "PhotoData", "Recordings", "Books", "Music", "Podcasts", "Documents", "Photos", "Ringtones", "Purchases", "Radio"])
        : [new(path + "/example.txt", "example.txt", false, 24, null)];

    private static Entry[] SelectFolderEntries(string[] names) =>
        names.Select((n, i) => new Entry("/" + n, n, true, 0, new DateTimeOffset(2026, 12, 24 - i * 2, 14, 8, 0, TimeSpan.Zero))).ToArray();
}
