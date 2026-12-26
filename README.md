<div align="center">

# ⚡ VoltTray · 外设电量监控助手

**纯本地离线 · 零外部依赖 · 单文件仅 ~155 KB 的 Windows 10/11 外设电量托盘监控工具**

[![Build and Self-Test](https://github.com/Escaper-miles/VoltTray/actions/workflows/build.yml/badge.svg)](https://github.com/Escaper-miles/VoltTray/actions/workflows/build.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-10B981.svg)](LICENSE)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0EA5E9.svg)](#快速开始)
[![Offline](https://img.shields.io/badge/Network-100%25%20Offline-22C55E.svg)](#核心特性)

同时支持 **USB 2.0 / 2.4G 无线接收器** 与 **蓝牙（经典蓝牙 + BLE GATT）** 外设电量监控，提供**系统托盘实时数字徽章**与**可选桌面悬浮小组件**。

</div>

---

## 界面预览

<table>
  <tr>
    <td align="center"><b>深色模式（主面板）</b></td>
    <td align="center"><b>浅色模式（主面板）</b></td>
    <td align="center"><b>桌面悬浮小组件</b></td>
  </tr>
  <tr>
    <td align="center"><img src="docs/screenshots/preview_popup_dark.png" width="290" alt="VoltTray Dark Mode"/></td>
    <td align="center"><img src="docs/screenshots/preview_popup_light.png" width="290" alt="VoltTray Light Mode"/></td>
    <td align="center"><img src="docs/screenshots/preview_widget_dark.png" width="210" alt="VoltTray Floating Widget"/></td>
  </tr>
</table>

---

## 核心特性

- **100% 纯本地离线 & 零依赖**：不联网、不收集任何数据、无需安装额外运行时。仅调用 Windows 原生 Win32 / WinRT API（`cfgmgr32.dll`、`hid.dll`、`setupapi.dll`、`xinput1_4.dll`、`Windows.Devices.Bluetooth`），单文件体积约 **155 KB**。
- **系统托盘即时查看（支持「显示隐藏的图标」一栏）**：
  - 托盘图标实时渲染**数字电量徽章**（红 / 黄 / 绿 / 充电蓝），即使收纳在任务栏 `^` 隐藏图标栏中也能一眼读出电量。
  - 鼠标悬停显示多台外设电量摘要；左键呼出 Windows 11 风格毛玻璃卡片（按住标题栏可自由拖动并记忆位置，双击标题栏一键复位到托盘角落，点图钉可固定不收起）。
- **可选桌面悬浮小组件**：在托盘右键或主面板一键开启/关闭，支持任意拖拽、自动记忆坐标、可选始终置顶，不占用任务栏与 `Alt+Tab`。
- **可调节开机自启动**：在「偏好设置」或托盘右键菜单随时切换，自动写入/清理 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`（以 `--minimized` 静默驻留托盘启动，无需管理员权限）。
- **热插拔自动检测 & 低电量防打扰提醒**：监听 `WM_DEVICECHANGE` 与睡眠唤醒事件；外设低于设定阈值（默认 `20%`，支持 `10%~30%` 调节）时提醒一次，充电或电量回升后自动重置。
- **单设备个性化 & 诊断面板**：右键外设卡片可**重命名**、**固定到托盘追踪**或**隐藏**；内置「设备诊断」折叠面板可查看未上报电量的 USB/蓝牙设备 `VID/PID` 并一键复制诊断报告。

---

## 支持的外设与协议

| 通道 | 协议 / 驱动来源 | 覆盖外设示例 |
| :--- | :--- | :--- |
| **蓝牙（PnP）** | `DEVPKEY_Bluetooth_Battery` (`cfgmgr32.dll`) | 大多数蓝牙耳机、音箱、蓝牙鼠标/键盘（Sony WH/WF、AirPods、Bose、MX 等） |
| **低功耗蓝牙（BLE）** | 标准 GATT Battery Service (`0x180F` / `0x2A19`) | BLE 键盘、鼠标、分体/多电池 BLE 外设（Keychron、NuPhy、罗技 BLE 等） |
| **USB 2.0 标准 HID** | HID Battery Strength (`0x06:0x20`) / Power (`0x84`/`0x85`) | 支持标准 HID 电量描述符的有线/无线外设、UPS、数位板等 |
| **Logitech 2.4G / USB** | 原生 **HID++ 2.0** (`UnifiedBattery` / `BatteryStatus` / 电压换算) | Lightspeed / Unifying / Bolt 接收器及直连 USB（G PRO X、G304/305、MX Master 等） |
| **Razer 2.4G / USB** | Razer 90 字节标准只读 Feature 查询 | 毒蝰 / 炼狱蝰蛇 / 巴塞利斯蛇无线版等 Hyperspeed 接收器及有线充电模式 |
| **游戏手柄** | **XInput** + **PlayStation USB** (`0x054C`) | Xbox 手柄（有线 / 2.4G 适配器 / 蓝牙）、PS5 DualSense、PS4 DualShock 4 |
| **其他 2.4G 厂商 & 自定义** | 内置 SteelSeries 规则 + **离线 JSON 协议扩展** | Arctis 无线耳机；可通过 `custom_usb_protocols.json` 零编译扩展小众 2.4G 外设 |
| **本机电源（可选）** | `GetSystemPowerStatus` | 笔记本电脑自身电池（默认关闭，可在设置中一键开启） |

---

## 快速开始

### 方式一：直接下载发布版（推荐）

前往 [GitHub Releases](https://github.com/Escaper-miles/VoltTray/releases) 下载最新版 `VoltTray-v1.0.0-win-x64.zip` 或单个 `VoltTray.exe`，解压后直接双击运行即可，无需安装。

### 方式二：本地离线从源码编译（仅需 Windows 内置 .NET 4.8）

无需安装 Visual Studio 或 .NET SDK，直接使用 Windows 10/11 自带的 `csc.exe` 约 1 秒完成编译：

```powershell
git clone https://github.com/Escaper-miles/VoltTray.git
cd VoltTray
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

编译产物位于 `dist\VoltTray.exe`。打包便携发布包（含 ZIP 与 SHA-256 校验）：

```powershell
powershell -ExecutionPolicy Bypass -File .\package.ps1 -Version "1.0.0"
```

### 命令行参数

| 参数 | 说明 |
| :--- | :--- |
| `VoltTray.exe` | 正常启动并弹出托盘面板（单实例防多开） |
| `VoltTray.exe --minimized` | 静默启动至系统托盘（开机自启动默认使用此参数） |
| `VoltTray.exe --diag` | 执行一次全通道扫描并导出外设诊断报告到 `%LOCALAPPDATA%\VoltTray\diag_report.txt` |
| `VoltTray.exe --self-test` | 运行内置离线自检（配置、托盘图标、布局与扫描管线） |

---

## 扩展自定义 USB 2.4G 私有协议

部分 2.4G 无线外设使用厂商私有 HID 通道上报电量，你可以无需重新编译，直接通过离线 JSON 规则扩展：

1. 在主面板「设置」中点击 **「打开配置与自定义协议目录」**（即 `%LOCALAPPDATA%\VoltTray\`）。
2. 参考 [docs/custom_usb_protocols.example.json](docs/custom_usb_protocols.example.json) 创建 `custom_usb_protocols.json`，填入对应设备的 `VendorIdHex`、`ProductIdHex`、`UsagePageHex` 与查询指令字节即可生效。
3. 也欢迎在主面板底部展开「设备诊断」点击 **「复制诊断报告」**，提交 [Issue](https://github.com/Escaper-miles/VoltTray/issues) 附带设备型号与诊断信息，以便在后续版本中原生集成。

---

## 项目结构

```text
VoltTray/
├── src/
│   ├── Models/               # 外设电量数据模型与 JSON 配置持久化
│   ├── Services/
│   │   ├── Native/           # Win32 CfgMgr32 / SetupAPI / HID / XInput P/Invoke 封装
│   │   ├── Providers/        # 蓝牙 PnP、BLE GATT、USB HID、Logitech、Razer、手柄等采集器
│   │   ├── AutoStartService.cs
│   │   ├── BatteryMonitorService.cs
│   │   └── TrayIconRenderer.cs
│   ├── UI/                   # WPF 托盘弹窗、悬浮小组件、矢量图标与深浅主题管理
│   ├── AppController.cs      # 托盘生命周期、热插拔监听与单实例唤醒
│   └── Program.cs            # 入口与 --minimized / --diag / --self-test 支持
├── docs/                     # 界面预览截图与自定义 USB 协议模板
├── .github/workflows/        # Windows CI 自动编译与离线自检工作流
├── app.manifest              # Per-Monitor V2 高 DPI 适配清单
├── build.ps1                 # 一键零依赖编译脚本
└── package.ps1               # 一键打包发布脚本（生成 ZIP + SHA256SUMS）
```

## 开源协议

本项目基于 [MIT License](LICENSE) 开源。
