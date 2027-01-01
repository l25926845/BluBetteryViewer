using System.Threading;
using BluetoothMonitor.Models;
using BluetoothMonitor.Services.Hid;

namespace BluetoothMonitor.Services.Battery;

/// <summary>
/// PMO P75 键盘（2.4G 接收器，VID 0x36B0 / PID 0x3002）的电量读取。
/// 协议来自 USB 抓包：向 UsagePage 0xFF60 / Usage 0x61 的 raw HID 集合写 33 字节帧
/// （report id 0x00 + 32 字节命令），命令体为 AA 30 00 00 18 00 00 + 补齐 0。
/// 响应第 9 字节即电量百分比（0x64 = 100），第 8 字节 0x55 为成功状态码。
///
/// 注意：键盘处于无线省电状态时，AA 30 会返回状态码 0x0F（未就绪）而不是 0x55，
/// 实测同一句柄重发即可拿到 0x55，因此实现为多次重试，不能一次失败就放弃。
/// </summary>
public sealed class PmoHidBatteryProvider : IBatteryProvider
{
    public const ushort VendorId = 0x36B0;
    public const ushort ProductId = 0x3002;

    private const ushort RawHidUsagePage = 0xFF60;
    private const ushort RawHidUsage = 0x0061;
    private const byte CommandHeader = 0xAA;
    private const byte CommandBattery = 0x30;
    private const byte StatusOk = 0x55;
    private const int MaxAttempts = 3;
    private const int RetryDelayMs = 120;
    private const int ReadTimeoutMs = 700;

    public string Name => "PMO HID (AA 30)";

    public bool CanHandle(DeviceItem device) => device.Transport == BluetoothTransport.UsbReceiver;

    /// <summary>只做格式化：真实 IO 在 HidDeviceScanner 的扫描线程里完成，避免阻塞 UI。</summary>
    public BatteryReading Read(DeviceItem device) => BatteryReading.FromPercent(device.BatteryPercent);

    public static bool IsTarget(HidDeviceInfo info)
        => info.VendorId == VendorId && info.ProductId == ProductId;

    public static bool IsRawHidCollection(HidDeviceInfo info)
        => info.UsagePage == RawHidUsagePage && info.Usage == RawHidUsage;

    /// <summary>真正发命令读电量。失败返回 null，不抛异常。</summary>
    public static int? TryReadPercent(string rawHidPath)
    {
        var handle = HidNative.Open(rawHidPath);
        if (handle == IntPtr.Zero) return null;

        try
        {
            var frame = new byte[33];
            frame[0] = 0x00;          // report id
            frame[1] = CommandHeader; // AA
            frame[2] = CommandBattery;// 30
            frame[3] = 0x00;          // offset low
            frame[4] = 0x00;          // offset high
            frame[5] = 0x18;          // 读取长度 24

            // 键盘在无线省电状态下会对 AA 30 返回 0x0F（未就绪），实测重发即可拿到 0x55，
            // 因此最多重试 3 次，避免偶发状态码导致电量显示为空。
            for (var attempt = 0; attempt < MaxAttempts; attempt++)
            {
                if (attempt > 0) Thread.Sleep(RetryDelayMs);

                if (!HidNative.TryWrite(handle, frame)) continue;
                if (!HidNative.TryRead(handle, 33, ReadTimeoutMs, out var response) || response is null) continue;

                // 校验响应头，避免把别的报文当成电量
                if (response.Length < 10) continue;
                if (response[1] != CommandHeader || response[2] != CommandBattery) continue;
                if (response[8] != StatusOk) continue;

                var percent = response[9];
                if (percent <= 100) return percent;
            }

            return null;
        }
        catch
        {
            return null;
        }
        finally
        {
            HidNative.CloseHandle(handle);
        }
    }
}
