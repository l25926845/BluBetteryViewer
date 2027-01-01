namespace BluetoothMonitor.Models;

public enum BluetoothRadioState
{
    Unknown,
    On,
    Off,
    NoAdapter
}

/// <summary>一次扫描的完整结果：设备 + 蓝牙无线电状态 + 错误信息。</summary>
public sealed class ScanResult
{
    public IReadOnlyList<DeviceItem> Devices { get; init; } = Array.Empty<DeviceItem>();
    public BluetoothRadioState RadioState { get; init; } = BluetoothRadioState.Unknown;
    public string? Error { get; init; }
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;

    public int ConnectedCount => Devices.Count(d => d.IsConnected);

    public static ScanResult Failure(string message, BluetoothRadioState state = BluetoothRadioState.Unknown) => new()
    {
        Error = message,
        RadioState = state
    };
}
