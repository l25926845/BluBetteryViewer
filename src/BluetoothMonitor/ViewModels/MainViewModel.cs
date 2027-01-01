using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using BluetoothMonitor.Infrastructure;
using BluetoothMonitor.Models;
using BluetoothMonitor.Services;
using BluetoothMonitor.Services.Battery;
using BluetoothMonitor.Services.Hid;

namespace BluetoothMonitor.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly BluetoothScanner _scanner;
    private readonly ICollectionView _devicesView;
    private readonly BatteryProviderRegistry _batteryRegistry = BatteryProviderRegistry.CreateDefault();
    private readonly HidDeviceScanner _hidScanner = new();
    private readonly System.Windows.Threading.DispatcherTimer _hidTimer;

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

        RefreshCommand = new RelayCommand(() => _ = RefreshAllAsync());
        _scanner.ScanCompleted += OnScanCompleted;

        // 2.4G 接收器没有事件通知，只能定时轮询；HID 读取放在后台线程，不阻塞 UI
        _hidTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(3)
        };
        _hidTimer.Tick += (_, _) => _ = RefreshHidAsync();
        _hidTimer.Start();
        _ = RefreshHidAsync();
    }

    private async Task RefreshAllAsync()
    {
        await _scanner.ScanAsync();
        await RefreshHidAsync();
    }

    private async Task RefreshHidAsync()
    {
        List<DeviceItem> items;
        try
        {
            items = await Task.Run(() => _hidScanner.Scan().ToList()).ConfigureAwait(false);
        }
        catch
        {
            return;
        }

        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null) return;

        await dispatcher.InvokeAsync(() => ApplyHidResult(items));
    }

    private void ApplyHidResult(IReadOnlyList<DeviceItem> items)
    {
        var byId = Devices
            .Where(d => IsHidId(d.Id))
            .ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);

        foreach (var item in items)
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

        // 本次没枚举到的 HID 设备（拔掉接收器）移除
        foreach (var stale in byId.Values) Devices.Remove(stale);

        UpdateDerivedState();
        RefreshStatusText();
        RefreshTray();
    }

    private static bool IsHidId(string id)
        => id.StartsWith("hid:", StringComparison.OrdinalIgnoreCase);

    public ObservableCollection<DeviceRow> Devices { get; }

    public ICollectionView DevicesView => _devicesView;

    public RelayCommand RefreshCommand { get; }

    /// <summary>供托盘图标使用：(每台已连接设备的文案, 蓝牙是否异常, 最低电量, 设备总数)。</summary>
    public event Action<IReadOnlyList<string>, bool, int?, int>? TraySnapshotChanged;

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

        // 只处理蓝牙设备；HID 设备由 ApplyHidResult 维护，不能被蓝牙扫描判成"已消失"
        var byId = Devices
            .Where(d => !IsHidId(d.Id))
            .ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);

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

        UpdateDerivedState();
        RefreshStatusText(result.RadioState, result.Timestamp);

        FooterText = "关闭窗口后仍在任务栏通知区域运行：图标数字为最低电量，鼠标悬停可循环查看各设备名称与电量，双击打开主窗口。";

        RefreshTray();
    }

    /// <summary>把当前全部设备（蓝牙 + 2.4G）同步给托盘：文案轮播 + 最低电量 + 设备数。</summary>
    private void RefreshTray()
    {
        var connected = Devices.Where(d => d.IsConnected).ToList();

        var labels = connected
            .Select(d => ShortLabel(d.Name) + (d.BatteryText is "—" or "不支持" ? string.Empty : " " + d.BatteryText))
            .ToList();

        var percents = connected.Where(d => d.BatteryPercent.HasValue).Select(d => d.BatteryPercent!.Value).ToList();
        int? lowest = percents.Count > 0 ? percents.Min() : null;

        TraySnapshotChanged?.Invoke(labels, BluetoothUnavailable, lowest, connected.Count);
    }

    private static string ShortLabel(string name)
    {
        var index = name.IndexOf('（');
        return index > 0 ? name.Substring(0, index) : name;
    }

    private void UpdateDerivedState()
    {
        _devicesView.Refresh();
        var visible = Devices.Count(d => d.IsConnected || ShowPaired);
        IsEmpty = visible == 0;
        ConnectedCount = Devices.Count(d => d.IsConnected);
        _pairedCount = Devices.Count(d => !d.IsConnected);
    }

    private void RefreshStatusText(BluetoothRadioState? radioState = null, DateTimeOffset? timestamp = null)
    {
        if (radioState is BluetoothRadioState.NoAdapter or BluetoothRadioState.Off)
        {
            StatusText = radioState == BluetoothRadioState.NoAdapter
                ? "未检测到蓝牙适配器"
                : "蓝牙已关闭，请在系统设置中开启";
            return;
        }

        var stamp = timestamp ?? DateTimeOffset.Now;
        StatusText = ConnectedCount == 0
            ? $"暂无已连接设备 · 更新于 {stamp:HH:mm:ss}"
            : $"已连接 {ConnectedCount} 台 · 更新于 {stamp:HH:mm:ss}";
    }
}
