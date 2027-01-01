# 开发与验证

## 环境准备

1. 安装 **.NET 8 SDK**（或更高版本 SDK 构建 net8.0 目标）
   - 官方下载：https://dotnet.microsoft.com/download
   - 或 `winget install Microsoft.DotNet.SDK.8`
2. 验证：
   ```cmd
   dotnet --list-sdks
   ```
3. 运行需要 **.NET 8 Desktop Runtime**（`Microsoft.WindowsDesktop.App 8.0.x`），
   `dotnet --list-runtimes` 中应能看到该条目。

## 构建与运行

```cmd
cd src\BluetoothMonitor
dotnet restore
dotnet build -c Release
dotnet run -c Release
```

## 发布

框架依赖（体积小，需要目标机装运行时）：
```cmd
dotnet publish -c Release -r win-x64 --self-contained false -o ..\..\publish
```

自包含单文件（体积大，免运行时）：
```cmd
dotnet publish -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o ..\..\publish
```

## 自测清单

### 正常流
- [ ] 连接蓝牙耳机 → 2 秒内出现在列表，状态为「已连接」（绿色）
- [ ] 托盘图标数字 +1，悬停提示显示设备名

### 边界
- [ ] 同时连接 3 台以上设备 → 悬停提示每 3 秒循环切换，序号显示 `2/3`
- [ ] 设备名称为空或含超长字符 → 列表显示「未知设备」/ 文本不撑破布局，提示文本被截断到 63 字符
- [ ] 连接超过 9 台 → 图标显示 `9+`

### 异常
- [ ] 关闭系统蓝牙开关 → 状态栏提示「蓝牙已关闭」，图标转橙色，程序不崩溃
- [ ] 断开设备电源 → 2 秒内从列表消失，托盘数字回落
- [ ] 重复双击 exe → 只保留一个托盘图标（单实例互斥）
- [ ] 关闭窗口 → 进程仍在托盘，双击图标能重新打开窗口

## 启动失败先看这三处

1. **报缺少运行时**：`dotnet --list-runtimes` 是否有 `Microsoft.WindowsDesktop.App 8.0.x`。
2. **列表一直为空但系统里确实连着设备**：在「同时显示已配对未连接」勾选状态下看能否枚举到设备；若一个都枚举不到，是 AQS 选择器或权限问题，先确认系统蓝牙开关与适配器状态。
3. **托盘没有图标**：`NotifyIcon` 依赖 WinForms 消息循环，检查是否误把 `ShutdownMode` 改成了 `OnMainWindowClose`，导致窗口一关进程就退出。

## 代码约定

- 命名空间 `BluetoothMonitor.*`，一个文件一个类型。
- 蓝牙相关调用只允许出现在 `Services/BluetoothScanner.cs`，UI 层不直接碰 WinRT。
- 所有跨线程的集合更新必须经过 `Dispatcher`。
- 新增 UI 状态先在 `MainViewModel` 加属性，再在 XAML 绑定，不在 code-behind 里写业务逻辑。
