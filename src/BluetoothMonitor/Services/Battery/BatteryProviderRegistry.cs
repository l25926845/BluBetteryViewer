using BluetoothMonitor.Models;

namespace BluetoothMonitor.Services.Battery;

/// <summary>
/// 按设备类型挑选电量实现。新增通道（例如其他厂商的 2.4G 接收器）时，
/// 只需实现 IBatteryProvider 并注册进来，UI 与 ViewModel 不用改。
/// </summary>
public sealed class BatteryProviderRegistry
{
    private readonly List<IBatteryProvider> _providers;

    public BatteryProviderRegistry(IEnumerable<IBatteryProvider> providers)
        => _providers = providers.ToList();

    /// <summary>注册全部已实现的通道：蓝牙 AEP、PMO P75、雷柏 VT9。</summary>
    public static BatteryProviderRegistry CreateDefault()
        => new(new IBatteryProvider[]
        {
            new BluetoothAepBatteryProvider(),
            new PmoHidBatteryProvider(),
            new RapooHidBatteryProvider()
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
