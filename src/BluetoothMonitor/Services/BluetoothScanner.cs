using BluetoothMonitor.Models;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;

namespace BluetoothMonitor.Services;

/// <summary>
/// 蓝牙已连接设备扫描器。
/// 数据来源：WinRT DeviceInformation（AssociationEndpoint）+ System.Devices.Aep.IsConnected 属性。
/// 实时性：DeviceWatcher 事件触发（防抖 300ms）+ 2 秒定时快照兜底。
/// 不长期持有 BluetoothLEDevice 对象，避免影响设备连接引用计数。
/// </summary>
public sealed class BluetoothScanner : IDisposable
{
    private static readonly string[] RequestedProperties =
    {
        "System.Devices.Aep.IsConnected",
        "System.Devices.Aep.IsPaired",
        "System.Devices.Aep.DeviceAddress",
        "System.Devices.Aep.SignalStrength",
        "System.Devices.BatteryLife"
    };

    private readonly List<DeviceWatcher> _watchers = new();
    private readonly SemaphoreSlim _scanGate = new(1, 1);
    private readonly object _debounceLock = new();
    private CancellationTokenSource? _debounceCts;
    private System.Threading.Timer? _pollTimer;
    private bool _disposed;

    /// <summary>扫描完成（在后台线程触发，UI 层负责切回主线程）。</summary>
    public event EventHandler<ScanResult>? ScanCompleted;

    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>单次扫描的超时时间，防止 WinRT 调用挂起把扫描闸门卡死。</summary>
    public TimeSpan ScanTimeout { get; set; } = TimeSpan.FromSeconds(6);

    public void Start()
    {
        foreach (var (selector, _) in BuildSelectors())
        {
            try
            {
                var watcher = DeviceInformation.CreateWatcher(selector, RequestedProperties, DeviceInformationKind.AssociationEndpoint);
                watcher.Added += (_, _) => ScheduleScan();
                watcher.Updated += (_, _) => ScheduleScan();
                watcher.Removed += (_, _) => ScheduleScan();
                watcher.EnumerationCompleted += (_, _) => ScheduleScan();
                watcher.Start();
                _watchers.Add(watcher);
            }
            catch (Exception ex)
            {
                // 单个 watcher 失败不阻塞整体：轮询仍然工作
                RaiseFailure($"监听器启动失败：{ex.Message}");
            }
        }

        _pollTimer = new System.Threading.Timer(_ => _ = ScanAsync(), null, TimeSpan.Zero, PollInterval);
    }

    /// <summary>立即扫描一次。已有扫描在跑时直接跳过，避免堆积。</summary>
    public async Task ScanAsync()
    {
        if (_disposed) return;
        if (!await _scanGate.WaitAsync(0).ConfigureAwait(false)) return;

        try
        {
            // 开机后蓝牙栈未就绪时 FindAllAsync 可能长时间不返回，
            // 若不设超时，_scanGate 永不释放，后续所有扫描都会被跳过（表现为一直刷不出设备）。
            var collectTask = CollectAsync();
            var completed = await Task.WhenAny(collectTask, Task.Delay(ScanTimeout)).ConfigureAwait(false);
            if (completed != collectTask)
            {
                RaiseFailure("扫描超时，稍后重试");
                return;
            }

            var result = await collectTask.ConfigureAwait(false);
            ScanCompleted?.Invoke(this, result);
        }
        catch (Exception ex)
        {
            RaiseFailure(ex.Message);
        }
        finally
        {
            _scanGate.Release();
        }
    }

    private async Task<ScanResult> CollectAsync()
    {
        var radioState = await GetRadioStateAsync().ConfigureAwait(false);
        var devices = new List<DeviceItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (selector, transport) in BuildSelectors())
        {
            DeviceInformationCollection infos;
            try
            {
                infos = await DeviceInformation.FindAllAsync(selector, RequestedProperties, DeviceInformationKind.AssociationEndpoint);
            }
            catch (Exception ex)
            {
                return ScanResult.Failure($"枚举蓝牙设备失败：{ex.Message}", radioState);
            }

            foreach (var info in infos)
            {
                if (!seen.Add(info.Id)) continue;
                devices.Add(DeviceItem.From(info, transport));
            }
        }

        return new ScanResult
        {
            Devices = devices
                .OrderByDescending(d => d.IsConnected)
                .ThenBy(d => d.Name, StringComparer.CurrentCulture)
                .ToList(),
            RadioState = radioState,
            Timestamp = DateTimeOffset.Now
        };
    }

    private static async Task<BluetoothRadioState> GetRadioStateAsync()
    {
        try
        {
            var radios = await Radio.GetRadiosAsync();
            var bluetooth = radios.FirstOrDefault(r => r.Kind == RadioKind.Bluetooth);
            if (bluetooth is null) return BluetoothRadioState.NoAdapter;
            return bluetooth.State == Windows.Devices.Radios.RadioState.On ? BluetoothRadioState.On : BluetoothRadioState.Off;
        }
        catch
        {
            // 某些精简系统 / 策略限制下拿不到无线电信息，不视为致命错误
            return BluetoothRadioState.Unknown;
        }
    }

    private static IEnumerable<(string Selector, BluetoothTransport Transport)> BuildSelectors()
    {
        // 经典蓝牙（BR/EDR）与低功耗蓝牙（BLE）需要各自的选择器
        yield return (BluetoothDevice.GetDeviceSelector(), BluetoothTransport.Classic);
        yield return (BluetoothLEDevice.GetDeviceSelector(), BluetoothTransport.LowEnergy);
    }

    private void ScheduleScan()
    {
        lock (_debounceLock)
        {
            if (_disposed) return;
            _debounceCts?.Cancel();
            _debounceCts?.Dispose();
            var cts = new CancellationTokenSource();
            _debounceCts = cts;

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(300, cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                if (!cts.IsCancellationRequested) await ScanAsync().ConfigureAwait(false);
            });
        }
    }

    private void RaiseFailure(string message)
        => ScanCompleted?.Invoke(this, ScanResult.Failure(message));

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _pollTimer?.Dispose();
        _pollTimer = null;

        lock (_debounceLock)
        {
            _debounceCts?.Cancel();
            _debounceCts?.Dispose();
            _debounceCts = null;
        }

        foreach (var watcher in _watchers)
        {
            try
            {
                if (watcher.Status == DeviceWatcherStatus.Started) watcher.Stop();
            }
            catch
            {
                // 停止失败不影响进程退出
            }
        }

        _watchers.Clear();
        _scanGate.Dispose();
    }
}
