using BluetoothMonitor.Infrastructure;
using BluetoothMonitor.Models;
using BluetoothMonitor.Services.Battery;

namespace BluetoothMonitor.ViewModels;

/// <summary>列表行模型。增量更新，避免每 2 秒重建集合造成闪烁。</summary>
public sealed class DeviceRow : ObservableObject
{
    private string _name = string.Empty;
    private string _transportText = string.Empty;
    private string _address = string.Empty;
    private string _statusText = string.Empty;
    private string _signalText = string.Empty;
    private string _batteryText = "—";
    private int? _batteryPercent;
    private bool _isConnected;

    public DeviceRow(string id) => Id = id;

    public string Id { get; }

    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    public string TransportText
    {
        get => _transportText;
        set => SetProperty(ref _transportText, value);
    }

    public string Address
    {
        get => _address;
        set => SetProperty(ref _address, value);
    }

    public string StatusText
    {
        get => _statusText;
        set => SetProperty(ref _statusText, value);
    }

    public string SignalText
    {
        get => _signalText;
        set => SetProperty(ref _signalText, value);
    }

    public string BatteryText
    {
        get => _batteryText;
        set => SetProperty(ref _batteryText, value);
    }

    public int? BatteryPercent
    {
        get => _batteryPercent;
        set => SetProperty(ref _batteryPercent, value);
    }

    public bool IsConnected
    {
        get => _isConnected;
        set => SetProperty(ref _isConnected, value);
    }

    public void Apply(DeviceItem item, BatteryReading battery)
    {
        Name = item.Name;
        TransportText = item.TransportText;
        Address = item.Address;
        StatusText = item.StatusText;
        SignalText = item.SignalText;
        BatteryText = battery.DisplayText;
        BatteryPercent = battery.Percent;
        IsConnected = item.IsConnected;
    }
}
