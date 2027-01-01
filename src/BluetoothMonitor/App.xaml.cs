using System.Threading;
using System.Windows;
using BluetoothMonitor.Services;
using BluetoothMonitor.ViewModels;

namespace BluetoothMonitor;

public partial class App : System.Windows.Application
{
    private const string SingleInstanceMutexName = "BluetoothMonitor.SingleInstance.v1";

    private Mutex? _mutex;
    private BluetoothScanner? _scanner;
    private TrayIconHost? _tray;
    private MainViewModel? _viewModel;
    private MainWindow? _window;
    private bool _exiting;

    protected override void OnStartup(StartupEventArgs e)
    {
        _mutex = new Mutex(true, SingleInstanceMutexName, out var createdNew);
        if (!createdNew)
        {
            // 已有实例在跑（托盘只应有一个图标），直接退出
            Shutdown();
            return;
        }

        base.OnStartup(e);

        _scanner = new BluetoothScanner();
        _viewModel = new MainViewModel(_scanner);

        _tray = new TrayIconHost();
        _tray.ShowRequested += (_, _) => ShowMainWindow();
        _tray.RefreshRequested += (_, _) => _ = _scanner.ScanAsync();
        _tray.ExitRequested += (_, _) => ExitApplication();
        _viewModel.TraySnapshotChanged += (labels, warning, battery, count) => _tray.Update(labels, warning, battery, count);

        _window = new MainWindow(_viewModel, ExitApplication);
        MainWindow = _window;
        _window.Show();

        _scanner.Start();
    }

    private void ShowMainWindow()
    {
        if (_window is null) return;

        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    private void ExitApplication()
    {
        if (_exiting) return;
        _exiting = true;

        _scanner?.Dispose();
        _tray?.Dispose();
        _window?.CloseForExit();

        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _scanner?.Dispose();
        _tray?.Dispose();

        if (_mutex is not null)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch
            {
                // 未持有互斥体时忽略
            }

            _mutex.Dispose();
        }

        base.OnExit(e);
    }
}
