using BluetoothMonitor.Models;

namespace BluetoothMonitor.Services.Battery;

/// <summary>
/// 按设备类型挑选电量实现。新增通道（例如 2.4G 接收器的 HID 私有协议）时，
/// 只需实现 IBatteryProvider 并注册进来，UI 与 ViewModel 不用改。
/// </summary>
public sealed class BatteryProviderRegistry
{
    private readonly List<IBatteryProvider> _providers;

    public BatteryProviderRegistry(IEnumerable<IBatteryProvider> providers)
        => _providers = providers.ToList();

    /// <summary>当前只注册蓝牙通道；HID 通道待协议逆向完成后再加入。</summary>
    public static BatteryProviderRegistry CreateDefault()
        => new(new IBatteryProvider[]
        {
            new BluetoothAepBatteryProvider()
        });

    public IReadOnlyList<string> ProviderNames => _providers.Select(p => p.Name).ToList();

    public BatteryReading Read(DeviceItem device)
    {
        foreach (var provider in _providers)
        {
            try
            {
                if (provider.CanHandle(device)) return provider.Read(device);
            }
            catch
            {
                // 单个实现失败不影响其他实现，继续尝试下一个
            }
        }

        return BatteryReading.NotSupported;
    }
}
