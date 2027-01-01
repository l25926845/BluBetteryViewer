# BluBetteryViewer

一个在 Windows 上**实时显示已连接设备**（蓝牙 + 2.4G 接收器）的桌面小工具。

常驻任务栏通知区域（托盘），图标上的数字就是当前已连接设备数；多台设备时，鼠标悬停提示会每 3 秒循环切换到下一台设备名称。

> 当前版本 **v0.3.0**：蓝牙设备 + 2.4G 接收器设备统一展示，PMO P75 键盘电量已通过 USB 抓包逆向打通。代码已通过 .NET 8 Release 编译（0 错误 0 警告）；GUI 交互仍需人工验证。

---

## 功能状态

### 已完成（P0）

| 编号 | 功能 | 说明 |
|---|---|---|
| P0-1 | 已连接设备列表 | 名称、类型、蓝牙地址/VID&PID、连接状态、电量、信号强度 |
| P0-2 | 实时刷新 | 蓝牙：`DeviceWatcher` 事件（300ms 防抖）+ 2 秒快照兜底；2.4G：3 秒轮询 |
| P0-3 | 状态准确 | 蓝牙以 `System.Devices.Aep.IsConnected` 判定；可勾选「同时显示已配对未连接」核对不误报 |
| P0-4 | 托盘常驻 | 关闭窗口只隐藏，托盘菜单可显示窗口 / 立即刷新 / 退出 |
| P0-5 | 降级提示 | 蓝牙关闭、无适配器、枚举失败时给出明确文案，不清空成假数据 |
| P0-6 | 免管理员运行 | 标准用户权限即可，无 UAC 提权 |

### 电量支持范围（v0.3.0）

| 设备类型 | 电量来源 | 状态 |
|---|---|---|
| 蓝牙（经典 / BLE） | `System.Devices.BatteryLife` | 已接入，设备上报就有值 |
| PMO P75 键盘（2.4G，VID 36B0 / PID 3002） | HID raw 通道 `AA 30` 命令 | **已接入**，实测返回 100% |
| 雷柏 VT9 鼠标（2.4G，VID 24AE / PID 1849） | 私有协议未逆向 | 显示「不支持」 |

### 计划中（P1）
- 雷柏 VT9 鼠标电量（需另行抓包逆向）
- 连接 / 断开系统通知
- 开机自启
- 设备类型分组与搜索
- 上次连接时间、CSV 导出

### 以后再说（P2）
- 连接历史持久化、RSSI 曲线
- 多蓝牙适配器支持
- 深色主题、多语言

---

## 运行

### 方式一：直接用编译好的产物
下载 Release 包，解压后双击 `app/BluetoothMonitor.exe`。

运行前需要机器上有 **.NET 8 Desktop Runtime**（`Microsoft.WindowsDesktop.App 8.0.x`）。

### 方式二：从源码构建
```cmd
cd src\BluetoothMonitor
dotnet run -c Release
```

### 方式三：自己出单文件包
```cmd
cd src\BluetoothMonitor
dotnet publish -c Release -r win-x64 --self-contained false -o ..\..\publish
```

---

## 环境要求

| 项 | 要求 |
|---|---|
| 系统 | Windows 10 1809+ / Windows 11，x64 |
| 构建 | .NET 8 SDK（或更高版本 SDK 构建 net8.0 目标） |
| 运行 | .NET 8 Desktop Runtime |
| 权限 | 普通用户，无需管理员 |

---

## 目录结构

```
BluBetteryViewer/
├─ README.md
├─ CHANGELOG.md
├─ docs/
│  ├─ requirements.md      # 需求与 P0/P1/P2 拆分
│  ├─ architecture.md      # 技术选型、模块结构、关键决策、协议逆向记录
│  └─ development.md       # 开发、构建、发布、自测清单
└─ src/
   └─ BluetoothMonitor/    # WPF 应用
      ├─ App.xaml(.cs)          # 启动、单实例、生命周期装配
      ├─ MainWindow.xaml(.cs)   # 主窗口（关闭即隐藏）
      ├─ Infrastructure/        # ObservableObject、RelayCommand
      ├─ Models/                # DeviceItem、ScanResult
      ├─ Services/              # 蓝牙扫描器、托盘图标
      │  ├─ Battery/            # IBatteryProvider 电量读取扩展点
      │  └─ Hid/                # 2.4G 接收器枚举与 HID 原生封装
      └─ ViewModels/            # MainViewModel、DeviceRow
```

---

## 已知限制

1. **任务栏不支持第三方常驻文字**。Windows 没有公开 API 让应用在任务栏上常驻一段文本，因此信息承载在托盘图标上：图标数字 = 已连接设备数，悬停提示循环显示设备名。deskband 方案在 Windows 11 已被移除，不采用。
2. **经典蓝牙设备没有连接状态变更事件**。BLE 有 `ConnectionStatusChanged`，经典蓝牙（耳机、键鼠）没有，所以必须用 2 秒轮询兜底。
3. **配对 ≠ 连接**。部分已配对但空闲的音频设备，系统上报的连接状态可能滞后，因此界面显示「更新于 HH:mm:ss」。
4. **命名**：仓库名沿用 `BluBetteryViewer`，应用程序集当前名为 `BluetoothMonitor`（早期命名）。
5. **2.4G 接收器没有标准电量通道**。实测 PMO P75 与雷柏 VT9 都没有 HID 标准电池页（`UsagePage 0x06 / Usage 0x20`）。PMO P75 已通过抓包逆向打通（`AA 30` 命令），雷柏 VT9 仍显示「不支持」。
6. **HID 读取必须同步**。overlapped 模式在 HID 中断读取上拿不到数据，且同步读会阻塞，因此读取放在独立后台线程并带超时。

---

## 技术栈

- C# / .NET 8（`net8.0-windows10.0.19041.0`）
- WPF + 手写 MVVM（无额外 MVVM 框架依赖）
- WinRT：`Windows.Devices.Enumeration` / `Bluetooth` / `Radios`
- Win32：SetupAPI + hid.dll（2.4G 接收器枚举与 raw HID 收发）
- 托盘：WinForms `NotifyIcon`（`UseWindowsForms=true`，不引入第三方包）
- 零第三方 NuGet 依赖

详细选型理由与协议逆向记录见 [docs/architecture.md](docs/architecture.md)。
