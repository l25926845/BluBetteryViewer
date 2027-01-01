using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace BluetoothMonitor.Services;

/// <summary>
/// 任务栏通知区域（托盘）常驻图标。
/// 图标数字为所有设备中的最低电量（无电量时退回设备数）；
/// 悬停提示每 3 秒循环切换一台设备，显示名称与电量。
/// </summary>
public sealed class TrayIconHost : IDisposable
{
    private const int MaxTooltipLength = 63;

    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly Forms.ContextMenuStrip _menu;
    private readonly DispatcherTimer _cycleTimer;

    private IReadOnlyList<string> _labels = Array.Empty<string>();
    private int _cursor;
    private Icon? _currentIcon;
    private bool _warning;
    private bool _disposed;

    public event EventHandler? ShowRequested;
    public event EventHandler? RefreshRequested;
    public event EventHandler? ExitRequested;

    public TrayIconHost()
    {
        var showItem = new Forms.ToolStripMenuItem("显示主窗口");
        var refreshItem = new Forms.ToolStripMenuItem("立即刷新");
        var exitItem = new Forms.ToolStripMenuItem("退出");

        showItem.Click += (_, _) => ShowRequested?.Invoke(this, EventArgs.Empty);
        refreshItem.Click += (_, _) => RefreshRequested?.Invoke(this, EventArgs.Empty);
        exitItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

        _menu = new Forms.ContextMenuStrip();
        _menu.Items.AddRange(new Forms.ToolStripItem[]
        {
            showItem,
            refreshItem,
            new Forms.ToolStripSeparator(),
            exitItem
        });

        _notifyIcon = new Forms.NotifyIcon
        {
            Visible = true,
            ContextMenuStrip = _menu,
            Text = "蓝牙设备监视器"
        };
        _notifyIcon.DoubleClick += (_, _) => ShowRequested?.Invoke(this, EventArgs.Empty);

        _currentIcon = TrayIconFactory.Create(0, null, false);
        _notifyIcon.Icon = _currentIcon;

        _cycleTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(3)
        };
        _cycleTimer.Tick += (_, _) => CycleTooltip();
        _cycleTimer.Start();
    }

    /// <summary>
    /// 更新托盘状态。
    /// labels：每台已连接设备的展示文案；batteryPercent：所有设备中的最低电量（无则 null）；
    /// deviceCount：已连接设备总数。
    /// </summary>
    public void Update(IReadOnlyList<string> labels, bool warning, int? batteryPercent, int deviceCount)
    {
        if (_disposed) return;

        _labels = labels;
        _warning = warning;
        if (_cursor >= _labels.Count) _cursor = 0;

        var icon = TrayIconFactory.Create(deviceCount, batteryPercent, warning);
        var previous = _currentIcon;
        _notifyIcon.Icon = icon;
        _currentIcon = icon;
        previous?.Dispose();

        _notifyIcon.Text = BuildTooltip();
    }

    private void CycleTooltip()
    {
        if (_disposed) return;
        if (_labels.Count > 1)
        {
            _cursor = (_cursor + 1) % _labels.Count;
            _notifyIcon.Text = BuildTooltip();
        }
    }

    private string BuildTooltip()
    {
        if (_labels.Count == 0)
        {
            return _warning ? "蓝牙未开启 / 无适配器" : "当前没有已连接的设备";
        }

        var prefix = _labels.Count > 1 ? $"{_cursor + 1}/{_labels.Count} " : string.Empty;
        var text = prefix + _labels[_cursor];
        return text.Length <= MaxTooltipLength ? text : text.Substring(0, MaxTooltipLength);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _cycleTimer.Stop();
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _currentIcon?.Dispose();
    }
}
