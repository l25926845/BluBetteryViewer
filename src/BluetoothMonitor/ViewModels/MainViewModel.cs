using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using BluetoothMonitor.Infrastructure;
using BluetoothMonitor.Models;
using BluetoothMonitor.Services;
using BluetoothMonitor.Services.Battery;

namespace BluetoothMonitor.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly BluetoothScanner _scanner;
    private readonly ICollectionView _devicesView;
    private readonly BatteryProviderRegistry _batteryRegistry = BatteryProviderRegistry.CreateDefault();

    private string _statusText = "正在扫描…";
    private string _footerText = string.Empty;
    private int _connectedCount;
    private int _pairedCount;
    private bool _showPaired;
    private bool _isEmpty = true;
    private bool _bluetoothUnavailable;

    public MainViewModel(BluetoothScanner scanner)
    {
        _scanner = scanner;

        Devices = new ObservableCollection<DeviceRow>();
        _devicesView = CollectionViewSource.GetDefaultView(Devices);
        _devicesView.Filter = FilterDevice;

        RefreshCommand = new RelayCommand(() => _ = _scanner.ScanAsync());
        _scanner.ScanCompleted += OnScanCompleted;
    }

    public ObservableCollection<DeviceRow> Devices { get; }

    public ICollectionView DevicesView => _devicesView;

    public RelayCommand RefreshCommand { get; }

    /// <summary>供托盘图标使用：(每台已连接设备的文案, 蓝牙是否异常)。</summary>
    public event Action<IReadOnlyList<string>, bool>? TraySnapshotChanged;

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public string FooterText
    {
        get => _footerText;
        private set => SetProperty(ref _footerText, value);
    }

    public int ConnectedCount
    {
        get => _connectedCount;
        private set => SetProperty(ref _connectedCount, value);
    }

    public bool IsEmpty
    {
        get => _isEmpty;
        private set => SetProperty(ref _isEmpty, value);
    }

    public bool ShowPaired
    {
        get => _showPaired;
        set
        {
            if (!SetProperty(ref _showPaired, value)) return;
            _devicesView.Refresh();
            UpdateDerivedState();
        }
    }

    public bool BluetoothUnavailable
    {
        get => _bluetoothUnavailable;
        private set => SetProperty(ref _bluetoothUnavailable, value);
    }

    private bool FilterDevice(object obj)
        => obj is DeviceRow row && (row.IsConnected || ShowPaired);

    private void OnScanCompleted(object? sender, ScanResult result)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null) return;

        // 扫描在后台线程完成，集合更新必须回到 UI 线程
        dispatcher.InvokeAsync(() => ApplyResult(result));
    }

    private void ApplyResult(ScanResult result)
    {
        BluetoothUnavailable = result.RadioState is BluetoothRadioState.Off or BluetoothRadioState.NoAdapter;

        if (result.Error is not null)
        {
            StatusText = result.RadioState switch
            {
                BluetoothRadioState.NoAdapter => "未检测到蓝牙适配器",
                BluetoothRadioState.Off => "蓝牙已关闭，请在系统设置中开启",
                _ => $"扫描失败：{result.Error}"
            };
            FooterText = "已保留上一次成功扫描的结果；可点击「立即刷新」重试。";
            return;
        }

        var byId = Devices.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);

        foreach (var item in result.Devices)
        {
            var battery = _batteryRegistry.Read(item);

            if (byId.TryGetValue(item.Id, out var existing))
            {
                existing.Apply(item, battery);
                byId.Remove(item.Id);
            }
            else
            {
                var row = new DeviceRow(item.Id);
                row.Apply(item, battery);
                Devices.Add(row);
            }
        }

        // 剩下的是本次扫描里已经消失的设备
        foreach (var stale in byId.Values) Devices.Remove(stale);

        ConnectedCount = result.Devices.Count(d => d.IsConnected);
        UpdateDerivedState();

        StatusText = result.RadioState switch
        {
            BluetoothRadioState.NoAdapter => "未检测到蓝牙适配器",
            BluetoothRadioState.Off => "蓝牙已关闭，请在系统设置中开启",
            _ => ConnectedCount == 0
                ? $"暂无已连接设备 · 更新于 {result.Timestamp:HH:mm:ss}"
                : $"已连接 {ConnectedCount} 台 · 更新于 {result.Timestamp:HH:mm:ss}"
        };

        FooterText = "关闭窗口后仍在任务栏通知区域运行：鼠标悬停图标可循环查看各设备名称，双击图标打开主窗口。";

        var labels = result.Devices
            .Where(d => d.IsConnected)
            .Select(d => $"{d.Name}（{d.TransportText}）{_batteryRegistry.Read(d).ShortText}")
            .ToList();

        TraySnapshotChanged?.Invoke(labels, result.RadioState is BluetoothRadioState.Off or BluetoothRadioState.NoAdapter);
    }

    private void UpdateDerivedState()
    {
        _devicesView.Refresh();
        var visible = Devices.Count(d => d.IsConnected || ShowPaired);
        IsEmpty = visible == 0;
        _pairedCount = Devices.Count(d => !d.IsConnected);
    }
}
