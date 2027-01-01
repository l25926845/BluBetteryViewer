using BluetoothMonitor.Models;
using BluetoothMonitor.Services.Battery;

namespace BluetoothMonitor.Services.Hid;

/// <summary>
/// 枚举 2.4G 私有协议接收器（键鼠 dongle），把它们也作为设备行输出。
/// 识别条件：同一 VID/PID 下同时存在标准桌面集合（UsagePage 0x01）和厂商自定义集合（0xFF00+）。
/// 只挂着一个厂商集合、没有标准输入集合的设备（例如主板 LED 控制器）会被排除。
/// </summary>
public sealed class HidDeviceScanner
{
    private static readonly Dictionary<string, string> KnownNames = new()
    {
        [$"VID_{PmoHidBatteryProvider.VendorId:X4}&PID_{PmoHidBatteryProvider.ProductId:X4}"] = "PMO P75 键盘（2.4G）",
        [$"VID_{RapooHidBatteryProvider.VendorId:X4}&PID_{RapooHidBatteryProvider.ProductId:X4}"] = "雷柏 VT9 鼠标（2.4G）"
    };

    public IReadOnlyList<DeviceItem> Scan()
    {
        var results = new List<DeviceItem>();

        List<HidDeviceInfo> all;
        try
        {
            all = HidNative.Enumerate();
        }
        catch
        {
            return results;
        }

        foreach (var group in all.GroupBy(i => i.HardwareId))
        {
            var collections = group.ToList();
            var hasStandardInput = collections.Any(c => c.UsagePage == 0x01);
            var vendorCollections = collections.Where(c => c.IsVendorDefined).ToList();

            // 没有厂商集合 → 普通 HID 设备，不归本工具管
            if (!hasStandardInput || vendorCollections.Count == 0) continue;

            var sample = collections[0];
            var name = KnownNames.TryGetValue(sample.HardwareId, out var known) ? known : sample.DisplayName;

            int? percent = null;
            if (PmoHidBatteryProvider.IsTarget(sample))
            {
                var rawHid = collections.FirstOrDefault(PmoHidBatteryProvider.IsRawHidCollection);
                if (rawHid is not null) percent = PmoHidBatteryProvider.TryReadPercent(rawHid.Path);
            }
            else if (RapooHidBatteryProvider.IsTarget(sample))
            {
                var status = collections.FirstOrDefault(RapooHidBatteryProvider.IsStatusCollection);
                if (status is not null) percent = RapooHidBatteryProvider.TryReadPercent(status.Path);
            }

            results.Add(DeviceItem.FromHid(sample, name, percent));
        }

        return results;
    }
}
