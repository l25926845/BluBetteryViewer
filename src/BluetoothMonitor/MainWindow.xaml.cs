using System.ComponentModel;
using System.Windows;
using BluetoothMonitor.ViewModels;

namespace BluetoothMonitor;

public partial class MainWindow : Window
{
    private readonly Action _exitRequested;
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

    /// <summary>由托盘「退出」调用，真正关闭窗口。</summary>
    public void CloseForExit()
    {
        _allowClose = true;
        Close();
    }
}
