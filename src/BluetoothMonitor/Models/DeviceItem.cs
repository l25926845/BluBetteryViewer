using BluetoothMonitor.Services.Hid;
using Windows.Devices.Enumeration;

namespace BluetoothMonitor.Models;

/// <summary>设备连接类型。</summary>
public enum BluetoothTransport
{
    Classic,
    LowEnergy,

    /// <summary>2.4G 私有协议 USB 接收器，不走蓝牙协议栈。</summary>
    UsbReceiver
}

/// <summary>一次扫描得到的单个设备快照（不可变，UI 层再映射成行模型）。</summary>
public sealed class DeviceItem
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Address { get; init; }
    public required BluetoothTransport Transport { get; init; }
    public bool IsConnected { get; init; }
    public bool IsPaired { get; init; }
    public short? SignalStrength { get; init; }

    /// <summary>设备通过标准电池服务上报的电量（0-100），null 表示设备没有上报。</summary>
    public int? BatteryPercent { get; init; }

    public string TransportText => Transport switch
    {
        BluetoothTransport.Classic => "经典蓝牙",
        BluetoothTransport.LowEnergy => "低功耗 BLE",
        _ => "2.4G 接收器"
    };

    public string StatusText => IsConnected ? "已连接" : "已配对未连接";

    public string SignalText => SignalStrength.HasValue ? $"{SignalStrength.Value} dBm" : "—";

    /// <summary>把 WinRT 的 DeviceInformation 转成业务模型。</summary>
    public static DeviceItem From(DeviceInformation info, BluetoothTransport transport)
    {
        var connected = TryGet<bool>(info, "System.Devices.Aep.IsConnected");
        var address = TryGet<string>(info, "System.Devices.Aep.DeviceAddress");
        var rssi = TryGet<short>(info, "System.Devices.Aep.SignalStrength");
        var battery = TryGetPercent(info, "System.Devices.BatteryLife");

        return new DeviceItem
        {
            Id = info.Id,
            Name = string.IsNullOrWhiteSpace(info.Name) ? "未知设备" : info.Name.Trim(),
            Address = string.IsNullOrWhiteSpace(address) ? ParseAddressFromId(info.Id) : address!,
            Transport = transport,
            IsConnected = connected,
            // 能通过 AssociationEndpoint 枚举到，说明系统已保存配对关系
            IsPaired = true,
            SignalStrength = rssi == 0 ? null : rssi,
            BatteryPercent = battery
        };
    }

    /// <summary>由 HID 枚举结果构造（2.4G 接收器设备）。</summary>
    public static DeviceItem FromHid(HidDeviceInfo info, string displayName, int? batteryPercent) => new()
    {
        Id = "hid:" + info.HardwareId,
        Name = displayName,
        Address = info.HardwareId,
        Transport = BluetoothTransport.UsbReceiver,
        IsConnected = true,
        IsPaired = true,
        BatteryPercent = batteryPercent
    };

    /// <summary>电池属性在不同设备上可能是 byte / ushort / int，统一按整数解析并做范围校验。</summary>
    private static int? TryGetPercent(DeviceInformation info, string key)
    {
        if (!info.Properties.TryGetValue(key, out var raw) || raw is null) return null;

        try
        {
            var value = Convert.ToInt32(raw);
            return value is >= 0 and <= 100 ? value : null;
        }
        catch
        {
            return null;
        }
    }

    private static T? TryGet<T>(DeviceInformation info, string key)
    {
        if (info.Properties.TryGetValue(key, out var raw) && raw is T value) return value;
        return default;
    }

    /// <summary>DeviceAddress 属性缺失时，从设备 Id 里解析出 MAC，形如 BluetoothLE#BluetoothLEaa:bb:cc:dd:ee:ff-...</summary>
    private static string ParseAddressFromId(string id)
    {
        var marker = id.LastIndexOf("dev_", StringComparison.OrdinalIgnoreCase);
        if (marker >= 0 && marker + 17 <= id.Length)
        {
            return id.Substring(marker + 4, 17).ToUpperInvariant();
        }

        marker = id.IndexOf("BluetoothLE", StringComparison.OrdinalIgnoreCase);
        if (marker >= 0 && marker + 22 <= id.Length)
        {
            var candidate = id.Substring(marker + 11, 17);
            if (candidate.Contains(':')) return candidate.ToUpperInvariant();
        }

        return "—";
    }
}
