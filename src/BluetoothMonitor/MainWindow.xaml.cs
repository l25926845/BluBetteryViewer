using System.ComponentModel;
using System.Windows;
using BluetoothMonitor.ViewModels;

namespace BluetoothMonitor;

public partial class MainWindow : Window
{
    private readonly Action _exitRequested;

    /// <summary>由 App 注入：点击「显示/隐藏悬浮电量条」按钮时调用。</summary>
    public Action? ToggleFloatRequested { get; set; }

    /// <summary>由 App 注入：查询悬浮窗当前是否可见。</summary>
    public Func<bool>? IsFloatVisible { get; set; }

    private bool _allowClose;

    public MainWindow(MainViewModel viewModel, Action exitRequested)
    {
        InitializeComponent();
        DataContext = viewModel;
        _exitRequested = exitRequested;
    }

    /// <summary>关闭按钮只隐藏窗口，应用继续在托盘运行（P0-4）。</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnClosing(e);
    }

    private void ShowFloat_Click(object sender, RoutedEventArgs e)
    {
        ToggleFloatRequested?.Invoke();
        FloatButton.Content = IsFloatVisible?.Invoke() == true ? "隐藏悬浮电量条" : "显示悬浮电量条";
    }

    /// <summary>由托盘「退出」调用，真正关闭窗口。</summary>
    public void CloseForExit()
    {
        _allowClose = true;
        Close();
    }
}
