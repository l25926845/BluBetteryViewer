using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using FontFamily = System.Windows.Media.FontFamily;

namespace BluetoothMonitor;

/// <summary>
/// 任务栏悬浮电量条：无边框、置顶的小胶囊窗口，直接显示各设备电量文字。
/// 用途：Windows 托盘图标不能显示常驻文字，这个小窗提供类似"任务栏文字"的效果。
/// 默认贴在任务栏上方靠右（托盘图标左侧），可用鼠标左键拖动，右键或双击隐藏。
/// </summary>
public sealed class BatteryFloatWindow : Window
{
    private readonly TextBlock _text;
    private bool _allowClose;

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

        var border = new Border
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

        border.Child = _text;
        Content = border;

        Loaded += (_, _) => PositionDefault();

        MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch { }
            }
        };
        MouseRightButtonUp += (_, _) => Hide();
        MouseDoubleClick += (_, _) => Hide();
    }

    private void PositionDefault()
    {
        var work = SystemParameters.WorkArea;
        Left = work.Right - 520;
        Top = work.Bottom - 46;
    }

    public void SetText(string text)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.InvokeAsync(() => SetText(text));
            return;
        }

        _text.Text = text;

        if (!IsVisible) Show();
        if (Left == 0 && Top == 0) PositionDefault();
    }

    public void ShowWindow()
    {
        if (!IsVisible) Show();
        PositionDefault();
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
