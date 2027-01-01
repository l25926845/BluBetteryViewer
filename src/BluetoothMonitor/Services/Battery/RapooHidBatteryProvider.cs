using BluetoothMonitor.Models;
using BluetoothMonitor.Services.Hid;

namespace BluetoothMonitor.Services.Battery;

/// <summary>
/// 雷柏 VT9 鼠标（2.4G 接收器，VID 0x24AE / PID 0x1849）的电量读取。
/// 协议来自两次 USB 抓包对比：设备周期性上报 7 字节状态包
/// BB B0 02 36 10 01 XX，其中最后 1 字节 XX 即电量百分比
/// （电量 23% → 0x17，充电后 39~40% → 0x27~0x28，37% → 0x25，均已实测验证）。
/// 上报间隔不固定（约 1~15 秒），因此读取失败时返回上一次缓存值。
/// </summary>
public sealed class RapooHidBatteryProvider : IBatteryProvider
{
    public const ushort VendorId = 0x24AE;
    public const ushort ProductId = 0x1849;

    private const ushort VendorUsagePage = 0xFF00;
    private const int StatusReportLength = 7;
    private const byte ReportId = 0xBB;
    private const byte StatusSubType = 0xB0;
    private const int ReadTimeoutMs = 1500;

    /// <summary>设备不是每次读都有数据，缓存最近一次有效值。</summary>
    private static int? _cachedPercent;

    public string Name => "Rapoo HID (BB B0)";

    public bool CanHandle(DeviceItem device) => device.Transport == BluetoothTransport.UsbReceiver;

    public BatteryReading Read(DeviceItem device) => BatteryReading.FromPercent(device.BatteryPercent);

    public static bool IsTarget(HidDeviceInfo info)
        => info.VendorId == VendorId && info.ProductId == ProductId;

    /// <summary>7 字节状态包所在的集合：厂商页 0xFF00，输入报告长度 7。</summary>
    public static bool IsStatusCollection(HidDeviceInfo info)
        => info.UsagePage == VendorUsagePage && info.InputReportLength == StatusReportLength;

    /// <summary>读一次状态包。读不到（超时）时返回缓存值，不会抛异常。</summary>
    public static int? TryReadPercent(string statusPath)
    {
        var handle = HidNative.Open(statusPath);
        if (handle == IntPtr.Zero) return _cachedPercent;

        try
        {
            if (!HidNative.TryRead(handle, StatusReportLength, ReadTimeoutMs, out var response) || response is null)
            {
                return _cachedPercent;
            }

            if (response.Length < StatusReportLength) return _cachedPercent;
            if (response[0] != ReportId || response[1] != StatusSubType) return _cachedPercent;

            var percent = response[StatusReportLength - 1];
            if (percent <= 100) _cachedPercent = percent;

            return _cachedPercent;
        }
        catch
        {
            return _cachedPercent;
        }
        finally
        {
            HidNative.CloseHandle(handle);
        }
    }
}
