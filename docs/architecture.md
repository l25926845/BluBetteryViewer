# 架构与技术选型

## 模块结构

```
表现层
├─ MainWindow（WPF，关闭即隐藏）
├─ TrayIconHost（WinForms NotifyIcon，托盘菜单 + 悬停提示轮播）
└─ TrayIconFactory（GDI+ 动态绘制图标数字）

业务层
├─ MainViewModel（增量更新行模型、状态文案、过滤）
└─ DeviceRow（列表行，属性变更通知）

数据层
├─ BluetoothScanner（DeviceWatcher + 2 秒轮询，产出 ScanResult 快照）
├─ DeviceItem / ScanResult（不可变快照模型）
├─ BluetoothRadioState（蓝牙无线电状态）
└─ Battery/（IBatteryProvider、BatteryReading、BatteryProviderRegistry）

外部依赖
└─ WinRT：Windows.Devices.Enumeration / Bluetooth / Radios
```

## 数据流

```
DeviceWatcher 事件 ─┐
                    ├─→ BluetoothScanner.ScanAsync()（后台线程，单飞）
2 秒定时器 ─────────┘        │
                             ↓
                     ScanResult（设备快照 + 无线电状态）
                             │
                Dispatcher.InvokeAsync 切回 UI 线程
                             ↓
          MainViewModel.ApplyResult（按 Id 增量更新 DeviceRow）
                     │                    │
                     ↓                    ↓
              ListView（过滤后）    TrayIconHost.Update（数字 + 轮播文案）
                     ↑
        BatteryProviderRegistry.Read(DeviceItem) → BatteryReading
```

## 关键决策

### 1. 数据源：WinRT `DeviceInformation`，不用 WMI / 注册表

| 方案 | 结论 |
|---|---|
| **WinRT `DeviceInformation`（选用）** | 官方唯一同时覆盖 BLE 与经典蓝牙、免管理员的路径；`System.Devices.Aep.IsConnected` 直接给连接状态 |
| WMI / `Get-PnpDevice` | 只读 PnP 状态、延迟高、无事件，仅适合交叉校验 |
| 注册表 `BTHPORT\Parameters\Devices` | 需要 SYSTEM 权限，违背 P0-6，排除 |
| `BluetoothLEAdvertisementWatcher` | 只能扫广播，看不到「已连接」状态，排除 |

经典与 BLE 需要两套选择器：
- `BluetoothDevice.GetDeviceSelector()` — 经典蓝牙（BR/EDR）
- `BluetoothLEDevice.GetDeviceSelector()` — 低功耗蓝牙（BLE）

两者都以 `DeviceInformationKind.AssociationEndpoint` 查询，合并后按 `DeviceInformation.Id` 去重。

### 2. 实时机制：事件 + 轮询双轨

- BLE 有 `BluetoothLEDevice.ConnectionStatusChanged` 事件，可做到事件级实时。
- **经典蓝牙没有对应的连接状态变更事件**，这是 Windows API 的缺口，不是实现问题。
- 因此统一策略：`DeviceWatcher` 的 Added / Updated / Removed 只作为「触发重新扫描」的信号（300ms 防抖），真实状态一律以一次完整快照查询为准，另有 2 秒定时器兜底。

这样做的代价是实时性上限 = 轮询间隔（2 秒）；收益是状态来源单一，不会出现事件与快照互相矛盾。

### 3. 不长期持有 `BluetoothLEDevice`

`BluetoothLEDevice.FromIdAsync` / `FromBluetoothAddressAsync` 会持有设备引用并影响连接引用计数，长期持有可能干扰设备功耗与连接行为。因此列表只使用 `DeviceInformation.Properties` 里的属性值，不创建也不缓存 `BluetoothLEDevice` 对象。

### 4. UI 技术栈：WPF + WinForms NotifyIcon

| 方案 | 结论 |
|---|---|
| **WPF + WinForms `NotifyIcon`（选用）** | 托盘 API 稳定、零第三方包；`UseWindowsForms=true` 即可混用，不需要 Windows App SDK 运行时 |
| WinUI 3 | 观感现代，但未打包模式要随包分发 Windows App SDK 运行时，部署更重 |
| 纯 WinForms | 最轻，但列表样式与数据绑定能力弱 |
| Electron / Tauri | 需要自己桥接 WinRT 蓝牙 API，成本高于收益 |

### 5. 托盘信息承载

Windows 没有公开 API 让第三方在任务栏常驻一段文字，Windows 11 也移除了 deskband。因此：
- 图标本身用 GDI+ 动态绘制数字 = 已连接设备数（0 台灰色、1-9 台蓝色、9 台以上显示 `9+`、蓝牙异常橙色）；
- `NotifyIcon.Text` 每 3 秒轮换，显示 `当前序号/总数 设备名（类型）电量`；
- 注意 `NotifyIcon.Text` 上限 63 字符，代码里做了截断。

### 6. 并发与线程

- 扫描在后台线程执行，`SemaphoreSlim(1,1)` + `WaitAsync(0)` 实现单飞：已有扫描在跑时直接跳过，不排队。
- 结果通过 `Application.Current.Dispatcher.InvokeAsync` 回 UI 线程，再增量更新 `ObservableCollection`，避免每 2 秒重建列表造成闪烁与选中丢失。

### 7. 零第三方 NuGet 依赖

MVVM 基类（`ObservableObject`）、命令（`RelayCommand`）手写约 40 行，换取：
- 不依赖 `CommunityToolkit.Mvvm` 版本兼容；
- 离线环境也能构建；
- 体积更小（发布产物仅 25MB，主要是 CsWinRT 运行时）。

代价是失去源生成器带来的样板代码省略，项目规模小可接受。

### 8. 电量读取：provider 抽象，不写死在扫描器里

蓝牙设备的电量来自扫描时顺带拿到的 `System.Devices.BatteryLife` 属性，代价为零；
但 2.4G 接收器设备没有标准通道（实测 PMO P75 / 雷柏 VT9 均无 HID 电池页），
将来需要 HID 私有协议实现，读取方式（同步中断读）与蓝牙完全不同。

因此抽出 `IBatteryProvider`：一种通道一个实现，`BatteryProviderRegistry` 按设备类型路由，
UI 只认 `BatteryReading.DisplayText`。新增通道时只加实现类，ViewModel 与 XAML 不动。

接口设计为**同步** `Read`：HID 的中断读取实测只能用同步句柄（overlapped 读拿不到数据），
做成 async 会给出错误的性能预期。

## 错误处理约定

| 场景 | 行为 |
|---|---|
| 无线电为 Off | 状态栏提示「蓝牙已关闭」，保留上次结果 |
| 无蓝牙适配器 | 状态栏提示「未检测到蓝牙适配器」，托盘图标转橙色 |
| 枚举抛异常 | 显示「扫描失败：{message}」，不清空列表 |
| 单个 watcher 启动失败 | 记录失败原因，轮询仍然工作 |
| 拿不到无线电信息 | 视为 `Unknown`，不视为致命错误 |
| 设备不上报电量 | 电量列显示 `—`，不影响其他列 |
| 电量 provider 抛异常 | 捕获后继续尝试下一个实现，最终返回 NotSupported |
