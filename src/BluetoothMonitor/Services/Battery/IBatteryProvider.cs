using BluetoothMonitor.Models;

namespace BluetoothMonitor.Services.Battery;

/// <summary>
/// 电量读取的扩展点。一种数据通道一个实现：
/// 蓝牙设备走 WinRT AEP 属性，2.4G 私有协议设备将来走 HID 通道。
/// 读取是同步的：HID 的中断读取实测只能用同步句柄，异步读拿不到数据。
/// </summary>
public interface IBatteryProvider
{
    /// <summary>实现名称，用于日志与排错。</summary>
    string Name { get; }

    /// <summary>该实现是否负责这个设备。</summary>
    bool CanHandle(DeviceItem device);

    /// <summary>读取电量。实现内部不得抛异常，失败统一返回 NotSupported / NotReported。</summary>
    BatteryReading Read(DeviceItem device);
}
