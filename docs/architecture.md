# 架构与技术选型

## 模块结构

```
表现层
├─ MainWindow（WPF，关闭即隐藏）
├─ TrayIconHost（WinForms NotifyIcon，托盘菜单 + 悬停提示轮播）
└─ TrayIconFactory（GDI+ 动态绘制图标数字）

业务层
├─ MainViewModel（增量更新行模型、状态文案、过滤、HID 定时轮询）
└─ DeviceRow（列表行，属性变更通知）

数据层
├─ BluetoothScanner（DeviceWatcher + 2 秒轮询，产出 ScanResult 快照）
├─ HidDeviceScanner（SetupAPI 枚举 2.4G 接收器，产出设备行）
├─ DeviceItem / ScanResult（不可变快照模型）
├─ BluetoothRadioState（蓝牙无线电状态）
└─ Battery/（IBatteryProvider、BatteryReading、Registry、PMO / Rapoo 实现）

外部依赖
├─ WinRT：Windows.Devices.Enumeration / Bluetooth / Radios
└─ Win32：SetupAPI + hid.dll（HID 枚举与 raw HID 收发）
```

## 数据流

```
DeviceWatcher 事件 ─┐
                    ├─→ BluetoothScanner.ScanAsync()（后台线程，单飞）
2 秒定时器 ─────────┘        │
                             ↓
                     ScanResult（蓝牙设备快照 + 无线电状态）
                             │
3 秒定时器 ──→ HidDeviceScanner.Scan()（后台线程，含 HID 电量 IO）
                             │
                Dispatcher.InvokeAsync 切回 UI 线程
                             ↓
          MainViewModel.ApplyResult / ApplyHidResult（按 Id 增量更新）
                     │                    │
                     ↓                    ↓
              ListView（过滤后）    TrayIconHost.Update（数字 + 轮播文案）
```

## 关键决策

### 1. 数据源：WinRT `DeviceInformation`，不用 WMI / 注册表

| 方案 | 结论 |
|---|---|
| **WinRT `DeviceInformation`（选用）** | 官方唯一同时覆盖 BLE 与经典蓝牙、免管理员的路径 |
| WMI / `Get-PnpDevice` | 只读 PnP 状态、延迟高、无事件 |
| 注册表 `BTHPORT\Parameters\Devices` | 需要 SYSTEM 权限，违背 P0-6，排除 |
| `BluetoothLEAdvertisementWatcher` | 只能扫广播，看不到「已连接」状态 |

经典与 BLE 需要两套选择器，均以 `DeviceInformationKind.AssociationEndpoint` 查询，按 `Id` 去重。

### 2. 实时机制：事件 + 轮询双轨

- BLE 有 `ConnectionStatusChanged` 事件；**经典蓝牙没有**，这是 API 缺口。
- 统一策略：`DeviceWatcher` 事件只作为「触发重扫」信号（300ms 防抖），真实状态以完整快照为准，另有 2 秒定时器兜底。
- 2.4G 接收器没有任何事件通知，只能 3 秒轮询。

### 3. 不长期持有 `BluetoothLEDevice`

`FromIdAsync` / `FromBluetoothAddressAsync` 会持有引用并影响连接引用计数。列表只用 `DeviceInformation.Properties`，不创建也不缓存 `BluetoothLEDevice` 对象。

### 4. UI 技术栈：WPF + WinForms NotifyIcon

托盘 API 稳定、零第三方包；`UseWindowsForms=true` 即可混用，不需要 Windows App SDK 运行时。WinUI 3 要随包分发运行时，Electron/Tauri 需自己桥接 WinRT。

### 5. 托盘信息承载

Windows 没有公开 API 让第三方在任务栏常驻文字（Windows 11 也移除了 deskband）。因此：
- 图标用 GDI+ 动态绘制数字 = 已连接设备数（0 台灰色、1-9 蓝、`9+`、异常橙色）；
- `NotifyIcon.Text` 每 3 秒轮换，显示 `序号/总数 设备名（类型）电量`；
- 上限 63 字符，代码里做了截断。

### 6. 并发与线程

- 扫描在后台线程，`SemaphoreSlim(1,1)` + `WaitAsync(0)` 单飞，已有扫描在跑时直接跳过。
- 结果通过 `Dispatcher.InvokeAsync` 回 UI 线程，增量更新 `ObservableCollection`，避免每 2 秒重建列表造成闪烁。
- HID 电量 IO 同样在后台线程（每 3 秒），不阻塞 UI。

### 7. 零第三方 NuGet 依赖

MVVM 基类、命令手写约 40 行，换取不依赖 CommunityToolkit 版本、离线可构建、体积小。

### 8. 电量读取：provider 抽象，不写死在扫描器里

一种通道一个实现，`BatteryProviderRegistry` 按设备类型路由，UI 只认 `BatteryReading.DisplayText`。新增通道只加实现类。

接口为**同步** `Read`：HID 的中断读取实测只能用同步句柄（overlapped 读拿不到数据），做成 async 会给出错误的性能预期。

### 9. PMO P75 私有协议：抓包逆向记录

USB 抓包（USBPcap3，VID 0x36B0 / PID 0x3002）显示驱动在 `UsagePage 0xFF60 / Usage 0x61` 的 raw HID 集合上跑自定义协议，与标准 VIA 无关（VIA 的 `get protocol_version` 无响应）。

**请求**：33 字节帧 = report id `0x00` + 32 字节命令体

```
AA <reg> <off_lo> <off_hi> 00 <len> 00 00 ...（补 0 到 32）
```

**响应**：33 字节，前 9 字节为头，数据从第 9 字节开始

```
00 AA <reg> <off_lo> <off_hi> 00 <len> 00 00 55 <data...>
                                        ↑成功码
```

实测有效的三条命令：

| 命令 | 用途 | 响应数据 |
|---|---|---|
| `AA 10 00 00 18 00 00` | 设备信息 | `00 B0 36 2B 30 ...` → VID 0x36B0 / PID 0x302B |
| `AA 30 00 00 18 00 00` | **电量** | `64 ...` → 0x64 = 100% |
| `AA 11 00 00 18 00 00` | 充电状态 | `00 ...` → 未充电 |

代码里做了三重校验（`AA` 头、`30` 命令回显、`55` 成功码）才采信电量值。

### 10. 雷柏 VT9 私有协议：纯被动上报，无查询命令

抓包（USBPcap4，VID 0x24AE / PID 0x1849）显示驱动只做「往下写配置」，**没有任何读电量的请求**：

| 流量 | 特征 | 判断 |
|---|---|---|
| 心跳保活 | ep 0x01/03/05/07 OUT，`08 00 0f c0 …`，每 3.86 秒 | 无数据 |
| 灯效/宏分片 | SET_REPORT report 0xEC，65 字节，`ec 40 01 <offset> 14 <data>` | 大表下发 |
| 设置命令 | SET_REPORT report 0xBA，32 字节（如 `ba a5 a4 18 80 08`） | DPI / 回报率写入 |
| **周期状态包** | ep 0x82 IN，7 字节 `BB B0 02 36 10 01 XX` | **末字节 XX = 电量** |

电量字段的两次实测验证：

| 场景 | 状态包 | 末字节 |
|---|---|---|
| 未充电（23%） | `bb b0 02 36 10 01 17` | 0x17 = 23 |
| 充电后（40%） | `bb b0 02 36 10 01 28` | 0x28 = 40 |
| 电量下降（37%） | `bb b0 02 36 10 01 25` | 0x25 = 37 |

注意 `0x36` 这个字节两次抓包都是 54，**不是电量**，不要误取。

**实现约束**：
- 设备主动上报，间隔不固定（1~15 秒），单次读 1.5 秒超时是常态；
- 雷柏驱动也占着同一集合读，存在竞争，但实测仍能抢到部分上报；
- 因此采用「读失败就返回缓存值」策略，静态缓存最近一次有效百分比；
- 曾尝试 `HidD_SetOutputReport(0xBA 0xB0)` 主动查询，返回 False（该集合不支持 output report），此路不通，已放弃。

### 11. HID 电量读在扫描线程，不在 provider 里

HID 的「读 + 等响应」是阻塞 IO（最坏 1.5 秒超时）。若在 UI 线程每 3 秒做一次会直接卡界面，因此 `HidDeviceScanner` 在后台线程完成 IO 并填进 `DeviceItem.BatteryPercent`，`IBatteryProvider.Read` 只做路由与格式化，保持纯内存操作。

## 错误处理约定

| 场景 | 行为 |
|---|---|
| 无线电为 Off | 状态栏提示「蓝牙已关闭」，保留上次结果 |
| 无蓝牙适配器 | 状态栏提示「未检测到蓝牙适配器」，托盘图标转橙色 |
| 枚举抛异常 | 显示「扫描失败：{message}」，不清空列表 |
| 单个 watcher 启动失败 | 记录失败原因，轮询仍然工作 |
| 设备不上报电量 | 电量列显示 `—` |
| HID 读超时 | 返回缓存值；无缓存时显示 `—` |
| 电量 provider 抛异常 | 捕获后继续尝试下一个实现 |
