namespace BluetoothMonitor.Services.Hid;

/// <summary>一个 HID 顶层集合（top-level collection）的静态信息。</summary>
public sealed class HidDeviceInfo
{
    public required string Path { get; init; }
    public required ushort VendorId { get; init; }
    public required ushort ProductId { get; init; }
    public string Product { get; init; } = string.Empty;
    public string Manufacturer { get; init; } = string.Empty;
    public ushort UsagePage { get; init; }
    public ushort Usage { get; init; }
    public int InputReportLength { get; init; }
    public int OutputReportLength { get; init; }
    public int FeatureReportLength { get; init; }

    /// <summary>是否是厂商自定义集合（0xFF00 及以上），私有协议都跑在这类集合上。</summary>
    public bool IsVendorDefined => UsagePage >= 0xFF00;

    public string HardwareId => $"VID_{VendorId:X4}&PID_{ProductId:X4}";

    public string DisplayName => string.IsNullOrWhiteSpace(Product) ? HardwareId : Product.Trim();
}
