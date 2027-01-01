using BluetoothMonitor.Models;

namespace BluetoothMonitor.Services.Battery;

/// <summary>
/// 蓝牙设备电量：来自 WinRT 设备属性 System.Devices.BatteryLife（0-100）。
/// 该属性由设备通过标准电池服务上报，不是所有设备都有。
/// </summary>
public sealed class BluetoothAepBatteryProvider : IBatteryProvider
{
    public string Name => "WinRT AEP (System.Devices.BatteryLife)";

    public bool CanHandle(DeviceItem device)
        => device.Transport is BluetoothTransport.Classic or BluetoothTransport.LowEnergy;

    public BatteryReading Read(DeviceItem device) => BatteryReading.FromPercent(device.BatteryPercent);
}
