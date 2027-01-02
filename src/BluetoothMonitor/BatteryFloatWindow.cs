using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using FontFamily = System.Windows.Media.FontFamily;

namespace BluetoothMonitor;

/// <summary>
/// 任务栏悬浮电量条：无边框、置顶的小胶囊窗口，直接显示各设备电量文字。
/// - 透明度：右键菜单可选 100% / 85% / 70% / 50%
/// - 靠边吸附：拖到屏幕左/右边缘松手会吸附隐藏，只留一小条，鼠标移入展开
/// - 设备超过 3 台时每 3 秒轮换显示一台
/// </summary>
public sealed class BatteryFloatWindow : Window
{
    private const int DockPeek = 14;

    private readonly TextBlock _text;
    private readonly Border _border;
    private readonly DispatcherTimer _cycleTimer;
    private IReadOnlyList<string> _labels = Array.Empty<string>();
    private int _cursor;
    private bool _allowClose;
    private bool _docked;
    private bool _dockedLeft;

    public BatteryFloatWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");

        _border = new Border
        {
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromArgb(0xEC, 0x1F, 0x29, 0x37)),
            Padding = new Thickness(14, 7, 14, 7),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 8, ShadowDepth = 2, Opacity = 0.35, Color = Colors.Black
            }
        };

        _text = new TextBlock
        {
            Foreground = Brushes.White,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Text = "电量加载中…"
        };

        _border.Child = _text;
        Content = _border;

        var menu = new ContextMenu();

        var opacityMenu = new MenuItem { Header = "不透明度" };
        foreach (var percent in new[] { 100, 85, 70, 50 })
        {
            var value = percent;
            var item = new MenuItem { Header = percent + "%" };
            item.Click += (_, _) => SetOpacity(value);
            opacityMenu.Items.Add(item);
        }

        var hideItem = new MenuItem { Header = "隐藏（可在主界面恢复）" };
        hideItem.Click += (_, _) => Hide();

        menu.Items.Add(opacityMenu);
        menu.Items.Add(hideItem);
        ContextMenu = menu;

        _cycleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _cycleTimer.Tick += (_, _) => Cycle();

        Loaded += (_, _) => PositionDefault();

        MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch { }
            }
        };
        MouseLeftButtonUp += (_, _) => CheckDock();
        MouseEnter += (_, _) => { if (_docked) ExpandDock(); };
        MouseLeave += (_, _) => { if (_docked) CollapseDock(); };
        MouseDoubleClick += (_, _) => Hide();
    }

    private void PositionDefault()
    {
        var work = SystemParameters.WorkArea;
        Left = work.Right - 520;
        Top = work.Bottom - 46;
    }

    private void SetOpacity(int percent)
    {
        var alpha = (byte)(percent * 255 / 100);
        _border.Background = new SolidColorBrush(Color.FromArgb(alpha, 0x1F, 0x29, 0x37));
    }

    private void CheckDock()
    {
        var work = SystemParameters.WorkArea;

        if (Left <= 6)
        {
            _docked = true;
            _dockedLeft = true;
            CollapseDock();
        }
        else if (Left + ActualWidth >= work.Right - 6)
        {
            _docked = true;
            _dockedLeft = false;
            CollapseDock();
        }
        else
        {
            _docked = false;
        }
    }

    private void CollapseDock()
    {
        var work = SystemParameters.WorkArea;
        Left = _dockedLeft ? -(ActualWidth - DockPeek) : work.Right - DockPeek;
    }

    private void ExpandDock()
    {
        var work = SystemParameters.WorkArea;
        Left = _dockedLeft ? 0 : work.Right - ActualWidth;
    }

    /// <summary>更新设备电量文案。设备 ≤3 台全部显示，>3 台每 3 秒轮换一台。</summary>
    public void SetLabels(IReadOnlyList<string> labels)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.InvokeAsync(() => SetLabels(labels));
            return;
        }

        _labels = labels;
        if (_cursor >= _labels.Count) _cursor = 0;

        UpdateText();

        if (_labels.Count > 3) _cycleTimer.Start();
        else _cycleTimer.Stop();
    }

    private void Cycle()
    {
        if (_labels.Count <= 3) return;
        _cursor = (_cursor + 1) % _labels.Count;
        UpdateText();
    }

    private void UpdateText()
    {
        if (_labels.Count == 0)
        {
            _text.Text = "当前没有已连接的设备";
        }
        else if (_labels.Count <= 3)
        {
            _text.Text = string.Join("  |  ", _labels);
        }
        else
        {
            _text.Text = $"{_cursor + 1}/{_labels.Count}  {_labels[_cursor]}";
        }
    }

    public void ShowWindow()
    {
        if (!IsVisible) Show();
        Activate();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    public void CloseForExit()
    {
        _allowClose = true;
        Close();
    }
}
