using iDeviceStudio.Services;
using Xunit;

public class UsbFilterTests
{
    [Theory]
    [InlineData("00008020-0000000000abcdef", "000080200000000000ABCDEF")]
    [InlineData("000080200000000000ABCDEF", "000080200000000000ABCDEF")]
    [InlineData("abcdef0123456789abcd0123456789abcdef0123", "ABCDEF0123456789ABCD0123456789ABCDEF0123")]
    public void MapsOnlyTheSpecifiedCompositeParent(string id, string serial) =>
        Assert.Equal(@"USB\VID_05AC&PID_12A8\" + serial, UsbFilter.Instance(id));

    [Theory]
    [InlineData("")]
    [InlineData("00008020")]
    [InlineData(@"USB\VID_05AC&PID_12A8\*")]
    [InlineData("00008020-0000000000ABCDE*")]
    [InlineData("0000802-00000000000ABCDEF")]
    [InlineData("00008020-0000000000ABCDE/")]
    [InlineData("000080200000000000ABCDEF -ac")]
    public void NeverAllowsHardwarePatternsOrArguments(string id) => Assert.Null(UsbFilter.Instance(id));

    [Fact]
    public void OnlyTheQuickTimeCompatibleIdAllowsRebinding()
    {
        Assert.True(UsbFilter.IsVideoInterface([@"USB\Class_FF", @"USB\Class_FF&SubClass_2A&Prot_FF"]));
        Assert.False(UsbFilter.IsVideoInterface([@"USB\Class_FF&SubClass_2A"]));
        Assert.False(UsbFilter.IsVideoInterface([@"USB\Class_FF&SubClass_FD&Prot_01"]));
        Assert.False(UsbFilter.IsVideoInterface([@"USB\Class_FF&SubClass_FE&Prot_02"]));
    }

    [Theory]
    [InlineData("oem1.inf", true)]
    [InlineData("OEM553.INF", true)]
    [InlineData("oem.inf", false)]
    [InlineData("winusb.inf", false)]
    [InlineData(@"..\oem1.inf", false)]
    [InlineData("oem2.inf.inf", false)]
    [InlineData("oem９.inf", false)]
    public void OnlyPublishedDriverNamesCanBeRestored(string file, bool expected) =>
        Assert.Equal(expected, UsbFilter.IsPublishedInf(file));

    [Fact]
    public void ConfiguredDeviceMayStillNeedAReplug()
    {
        string[] original = [@"\Driver\usbccgp", @"\Driver\AppleLowerFilter"];
        string[] filters = ["AnotherFilter", "LibUsb0"];
        Assert.Equal(UsbState.Unavailable, UsbFilter.Classify([], [@"\Driver\other"]));
        Assert.Equal(UsbState.Missing, UsbFilter.Classify(["AnotherFilter"], original));
        Assert.Equal(UsbState.Reconnect, UsbFilter.Classify(filters, original));
        Assert.Equal(UsbState.Ready, UsbFilter.Classify(filters, [@"\Driver\libusb0", .. original]));
        Assert.Equal(UsbState.Missing, UsbFilter.Classify([], original));
    }
}
