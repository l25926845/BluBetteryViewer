using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using BluetoothMonitor.Services;
using BluetoothMonitor.ViewModels;

namespace BluetoothMonitor;

public partial class App : System.Windows.Application
{
    private const string SingleInstanceMutexName = "BluetoothMonitor.SingleInstance.v1";

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool DeleteFile(string lpFileName);

    /// <summary>
    /// 清除目录内文件上的 Zone.Identifier（"来自网络"标记）。
    /// 没有代码签名证书时，带该标记的 exe 每次启动都会被 SmartScreen 拦截；
    /// 首次手动运行后清理一次，后续双击即可直接启动。
    /// </summary>
    private static void ClearZoneIdentifiers(string directory)
    {
        try
        {
            if (!Directory.Exists(directory)) return;

            foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                try { DeleteFile(file + ":Zone.Identifier"); } catch { }
            }
        }
        catch
        {
            // 清理失败不影响启动
        }
    }

    private Mutex? _mutex;
    private BluetoothScanner? _scanner;
    private TrayIconHost? _tray;
    private MainViewModel? _viewModel;
    private MainWindow? _window;
    private BatteryFloatWindow? _float;
    private bool _exiting;

    protected override void OnStartup(StartupEventArgs e)
    {
        _mutex = new Mutex(true, SingleInstanceMutexName, out var createdNew);
        if (!createdNew)
        {
            Shutdown();
            return;
        }

        base.OnStartup(e);

        ClearZoneIdentifiers(AppContext.BaseDirectory);

        _scanner = new BluetoothScanner();
        _viewModel = new MainViewModel(_scanner);

        _tray = new TrayIconHost();
        _tray.ShowRequested += (_, _) => ShowMainWindow();
        _tray.RefreshRequested += (_, _) => _ = _scanner.ScanAsync();
        _tray.ExitRequested += (_, _) => ExitApplication();

        _float = new BatteryFloatWindow();
        _float.Show();

        _viewModel.TraySnapshotChanged += (labels, warning, battery, count) =>
        {
            _tray.Update(labels, warning, battery, count);
            _float.SetLabels(labels);
        };

        _window = new MainWindow(_viewModel, ExitApplication)
        {
            ToggleFloatRequested = () =>
            {
                if (_float.IsVisible) _float.Hide();
                else _float.ShowWindow();
            },
            IsFloatVisible = () => _float.IsVisible
        };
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
        _float?.CloseForExit();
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
