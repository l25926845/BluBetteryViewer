namespace BluetoothMonitor.Services.Battery;

/// <summary>电量读取结果的状态。</summary>
public enum BatteryStatus
{
    /// <summary>设备上报了有效百分比。</summary>
    Reported,

    /// <summary>通道可用，但设备这次没给值（例如刚休眠或尚未上报）。</summary>
    NotReported,

    /// <summary>设备不提供电量（协议层面没有通道）。</summary>
    NotSupported
}

/// <summary>一次电量读取的结果，含 UI 直接可用的展示文案。</summary>
public readonly record struct BatteryReading(BatteryStatus Status, int? Percent)
{
    public static BatteryReading FromPercent(int? percent)
        => percent.HasValue
            ? new BatteryReading(BatteryStatus.Reported, percent)
            : new BatteryReading(BatteryStatus.NotReported, null);

    public static BatteryReading NotSupported => new(BatteryStatus.NotSupported, null);

    public string DisplayText => Status switch
    {
        BatteryStatus.Reported => $"{Percent}%",
        BatteryStatus.NotSupported => "不支持",
        _ => "—"
    };

    /// <summary>托盘提示用的紧凑文案，无电量时返回空串，避免污染设备名。</summary>
    public string ShortText => Status == BatteryStatus.Reported ? $" {Percent}%" : string.Empty;
}
