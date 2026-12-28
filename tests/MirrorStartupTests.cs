using iDeviceStudio.Services;
using iMobileDevice.Managed.Lockdown;
using iMobileDevice.Managed.Usbmuxd;
using Xunit;

public class MirrorStartupTests
{
    private static readonly Phone Device = Examples.Phone with
    {
        Target = new Target("00008020-0000000000ABCDEF", UsbmuxdConnectionType.Usb),
        Product = "iPhone11,2", Version = "14.3"
    };

    [Fact]
    public void SelectVideoTransportByRouteAndOsVersion()
    {
        var recent = Device with { Version = "27.0" };
        Assert.True(MirrorStartup.SupportsCoreDevice(recent));
        Assert.True(MirrorStartup.SupportsCoreDevice(recent with { Version = "28.1.2" }));
        Assert.False(MirrorStartup.SupportsCoreDevice(Device));
        Assert.False(MirrorStartup.SupportsCoreDevice(Device with { Version = "26.6" }));
        Assert.False(MirrorStartup.SupportsCoreDevice(Device with { Version = "—" }));
        Assert.False(MirrorStartup.SupportsCoreDevice(recent with
        {
            Target = recent.Target with { Route = UsbmuxdConnectionType.Network }
        }));
    }

    [Fact]
    public void OnlyOlderUsbPhonesCanUseQuickTime()
    {
        Assert.True(MirrorStartup.SupportsQuickTime(Device));
        Assert.True(MirrorStartup.SupportsQuickTime(Device with { Version = "15.7.8" }));
        Assert.True(MirrorStartup.SupportsQuickTime(Device with { Version = "26.6" }));
        Assert.False(MirrorStartup.SupportsQuickTime(Device with { Version = "27.0" }));
        Assert.False(MirrorStartup.SupportsQuickTime(Device with { Version = "—" }));
        Assert.False(MirrorStartup.SupportsQuickTime(Device with
        {
            Target = Device.Target with { Route = UsbmuxdConnectionType.Network }
        }));
    }

    [Fact]
    public void UsbRecoveryOnlyAppliesToInstruments()
    {
        var error = new LockdownException("DVT service unavailable", "InvalidService");
        Assert.Equal(!OperatingSystem.IsMacOS(), MirrorStartup.CanPrepare(Device, error));
    }

    [Theory]
    [InlineData("14.3", "InvalidService", true)]
    [InlineData("16.7.1", "InvalidService", true)]
    [InlineData("17.0", "InvalidService", false)]
    [InlineData("18.5", "InvalidService", false)]
    [InlineData("—", "InvalidService", false)]
    [InlineData("14.3", "PasswordProtected", false)]
    [InlineData("14.3", "DeviceNotFound", false)]
    [InlineData("14.3", null, false)]
    public void OnlyClassicServiceFailureAllowsImageCheck(string version, string? code, bool expected)
    {
        var wifi = Device with { Version = version, Target = Device.Target with { Route = UsbmuxdConnectionType.Network } };
        Assert.Equal(expected, MirrorStartup.CanPrepare(wifi, new LockdownException("InvalidService", code)));
    }

    [Theory]
    [InlineData("000080200000000000abcdef", "14.3", true)]
    [InlineData("00008020-0000000000ABCDEF", "14.3", true)]
    [InlineData("00008020-1000000000ABCDEF", "14.3", false)]
    [InlineData("00008020-0000000000ABCDEF", "17.0", false)]
    [InlineData(null, "14.3", false)]
    [InlineData("00008020-0000000000ABCDEF", null, false)]
    public void ConfirmationIsBoundToFullDeviceIdAndVersion(string? udid, string? version, bool expected) =>
        Assert.Equal(expected, MirrorStartup.Matches(Device, udid, version));

    [Fact]
    public async Task CancelledStartNeverPromptsOrMounts()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => MirrorStartup.StartAsync(Device,
            () => throw new InvalidOperationException("Unexpected prompt"),
            _ => throw new InvalidOperationException("Unexpected recovery"),
            new CancellationToken(canceled: true)));
    }
}
