# LiteMonitor Universal｜Windows 极致轻量桌面硬件监控小组件

<div align="center">

<p><strong>Ultra-lightweight native C# Windows desktop hardware monitor — Dynamic Island / Card widget, dual themes, Intel &amp; AMD ready, zero telemetry.</strong></p>

[![Release](https://img.shields.io/badge/release-v1.0.0-0078D4.svg)](https://github.com/fengc0614/LiteMonitor-Universal/releases/tag/v1.0.0)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D4.svg)](https://github.com/fengc0614/LiteMonitor-Universal)
[![Framework](https://img.shields.io/badge/.NET%20Framework-4.x-512BD4.svg)](https://github.com/fengc0614/LiteMonitor-Universal)
[![License](https://img.shields.io/badge/license-MIT-green.svg)](./LICENSE)

</div>

> [!WARNING]
> **免责声明 / DISCLAIMER — 使用前请必读**
>
> **【中文】**
> 1. **按现状提供、无担保（AS IS）**：本软件仅供个人学习与交流，按“现状”提供，不对传感器读数精度、运行稳定性或特定用途适用性作任何明示或默示担保，**一切使用风险由用户自行承担**。
> 2. **第三方驱动与底层读取风险**：本项目**不分发、不安装、不包含任何内核驱动**；CPU 温度/功耗读取依赖您自行安装的第三方 **PawnIO** 驱动及官方模块。作者不对以**管理员权限**运行、硬件寄存器（**MSR/SMN**）读取可能引发的系统不稳定、**蓝屏（BSOD）、性能波动、数据丢失或硬件损坏**承担任何直接或间接责任。
> 3. **反作弊与在线游戏风控**：部分反作弊系统（包括但不限于 **Vanguard、EAC、BattlEye、ACE** 等）可能对底层硬件监控工具或驱动敏感，运行高敏感在线竞技游戏前请自行确认兼容性；因反作弊拦截、踢出或账号处罚导致的任何后果与作者无关。
> 4. **高风险场景禁用**：严禁用于工业控制、医疗、安全关键系统，亦**不作为硬件保修、退换货或故障鉴定的依据**。
> 5. **商标与独立性**：Intel、AMD、Ryzen、NVIDIA、GeForce、Windows、PawnIO 等均为各自权利人的注册商标。本项目为独立第三方开源项目，与上述任何厂商均无官方关联、隶属或背书关系。
> 6. **AMD 实机验证说明**：AMD 分支基于官方 PawnIO 模块规范与 115+ 条专项自动化断言构建（全机测试共 9 组 200+ 断言），但尚未在物理 AMD 实机上做全型号矩阵实测。欢迎 AMD 用户以**管理员权限**运行 `LiteMonitor.exe --diag` 并在 GitHub Issues 反馈实机读数。
>
> 完整法律免责条款见 [`DISCLAIMER.md`](./DISCLAIMER.md)；安全政策与漏洞上报见 [`SECURITY.md`](./SECURITY.md)。
>
> ---
>
> **【English】**
> 1. **AS IS / No Warranty**: Provided **"AS IS"** for personal study and exchange only, without any express or implied warranty regarding reading accuracy, stability, or fitness for a particular purpose. **You use the Software entirely at your own risk.**
> 2. **Third-Party Drivers & Register Access**: This project **does not distribute, install, or bundle any kernel drivers**. CPU temperature/power readings require the third-party **PawnIO** driver and official modules that you install yourself. The authors accept **no liability** (direct or indirect) for system instability, **Blue Screen of Death (BSOD)**, performance fluctuations, data loss, or hardware damage arising from **administrator-level execution** or hardware register (**MSR/SMN**) access.
> 3. **Anti-Cheat & Online Games**: Anti-cheat systems including **Vanguard, EAC, BattlEye, and ACE** may be sensitive to low-level hardware monitoring tools or drivers. Verify compatibility before launching sensitive competitive games; **any anti-cheat interception, kick, or account penalty is entirely your own responsibility** and unrelated to the authors.
> 4. **Prohibited Use**: **Never use** for industrial control, medical, or safety-critical systems, nor as a basis for hardware warranty claims or fault diagnosis.
> 5. **Trademarks & Independence**: Intel, AMD, Ryzen, NVIDIA, GeForce, Windows, and PawnIO are registered trademarks of their respective owners. This is an independent project with **no official affiliation or endorsement** from those companies.
> 6. **AMD Real-Hardware Status**: The AMD path is built strictly from official PawnIO module specifications and validated by **115+ targeted unit assertions** (full suite: 9 groups, 200+ assertions), but has not been exhaustively tested across all physical AMD models. AMD users are welcome to run `LiteMonitor.exe --diag` **as Administrator** and report real-hardware readings via GitHub Issues.
>
> Full legal text: [`DISCLAIMER.md`](./DISCLAIMER.md) · Security policy: [`SECURITY.md`](./SECURITY.md)

---

纯原生 C# / .NET Framework 4.x 编写的极简桌面性能监控悬浮组件，零 Electron / Chromium / WebView2 / React / Node 依赖，无臃肿第三方硬件监控库、无高危旧式内核驱动。

本通用版保留了原自用版的全部视觉与交互细节（毛玻璃双主题、`262×258` 竖版卡 / `248×38` 灵动岛胶囊、正交全屏隐藏与非对称防抖、托盘单击唤醒、PerMonitorV2 高分屏适配、退出时完整释放 Timer / GDI / 句柄），并新增 **Intel + AMD Ryzen CPU 自动分流**、**NVIDIA / AMD / Intel 显卡全平台兜底** 与 **无界面 `--diag` 诊断模式**。

## 界面预览 / Screenshots

<div align="center">
  <p><strong>双主题竖版卡 · 实时状态点与悬停切换工具条</strong></p>
  <img src="docs/images/hero-cards.png" alt="LiteMonitor 珍珠白与黑曜石双主题竖版卡片预览" width="860" />
  <br />
  <sub><em>Pearl White &amp; Obsidian Cards with status dot and hover toolbar</em></sub>
  <br /><br />

  <p><strong>灵动岛胶囊 · 纯净态与悬停工具条态（2×2）</strong></p>
  <img src="docs/images/pill-modes.png" alt="LiteMonitor 灵动岛纯净态与悬停工具条态展示" width="760" />
  <br />
  <sub><em>Dynamic Island (248×38) in clean and hover-toolbar states</em></sub>
  <br /><br />

  <p><strong>右键菜单 · 形态/主题切换与功能菜单展示</strong></p>
  <img src="docs/images/menu-showcase.png" alt="LiteMonitor 完整右键菜单功能展示" width="780" />
  <br />
  <sub><em>Context menu: card/pill switch, theme switch and quick controls</em></sub>
</div>

### 隐私与安全承诺
- **100% 离线运行 · 零联网 · 零遥测（Zero Telemetry）**：不收集、不上传任何硬件信息或使用数据（详见 [`SECURITY.md`](./SECURITY.md)）。
- 官方模块 `IntelMSR.bin` 与 `AMDFamily17.bin` 内嵌于 EXE，内存字节流加载，不在磁盘释放驱动文件。

---

## 目录导航
1. [硬件支持矩阵](#1-硬件支持矩阵)
2. [前置依赖与 PawnIO 安装](#2-前置依赖与-pawnio-安装)
3. [便携版使用、SmartScreen 提示与 SHA256 校验](#3-便携版使用smartscreen-提示与-sha256-校验)
4. [无界面 `--diag` 诊断模式](#4-无界面---diag-诊断模式)
5. [从源码一键自编译与自动化测试](#5-从源码一键自编译与自动化测试)
6. [开机自启脚本（完全隔离设计）](#6-开机自启脚本完全隔离设计)
7. [完整卸载方式（零注册表残留）](#7-完整卸载方式零注册表残留)
8. [已知限制与 AMD 实机反馈](#8-已知限制与-amd-实机反馈)
9. [开源许可证、第三方源码与社区治理](#9-开源许可证第三方源码与社区治理)

---

## 1. 硬件支持矩阵

### CPU

CPU 占用率始终通过 Win32 `GetSystemTimes` 计算，与内核传感器完全解耦：**任何驱动/权限/平台缺失下 CPU 占用率都能正常显示**。仅温度与功耗按后端支持情况显示或降级为 `—`。

| 平台 / 家族 | 温度与功耗后端 | 封装温度指标 | 封装功耗指标 | 前置条件 |
| --- | --- | --- | --- | --- |
| **Intel** 全家族 | `IntelMSR.bin`（PawnIO IOCTL） | Package Temp（`MSR 0x1B1`，由 `MSR 0x1A2` 的 TjMax 推算） | Package RAPL（`MSR 0x606` / `0x611`） | 安装 PawnIO + **管理员权限**运行本程序 |
| **AMD Ryzen** Family `17h`（Zen / Zen+） | 官方 `AMDFamily17.bin`（`ioctl_read_smn` + `ioctl_read_msr`） | `Tdie`（读取 `Tctl` SMN `0x59800`，扣 SKU `Tctl` 偏移） | Package RAPL（`MSR 0xC0010299` 能量单位 + `MSR 0xC001029B` 32 位能量计数） | 安装 PawnIO + **管理员权限**运行本程序 |
| **AMD Ryzen** Family `19h`（Zen 3 / Zen 4） | 官方 `AMDFamily17.bin` | `Tdie`（Zen3/4 偏移为 0，`Tctl = Tdie`） | 同上 | 同上 |
| **AMD Ryzen** Family `1Ah`（Zen 5） | 官方 `AMDFamily17.bin`（`AMDFamily17.p` 入口允许 `0x17..0x1A`） | `Tdie`（偏移为 0） | 同上 | 同上 |
| AMD Family `15h`/`16h`/`0x1B+`、其他/未知 CPU | 不支持（安全降级） | `—`（无报错、无弹窗） | `—` | 无需任何条件，占用率照常显示 |

> **AMD 温度显示说明（`Tctl` vs `Tdie`）**：
> - 寄存器原始值代表 `Tctl`（控制温度）。当 `RANGE_SEL`（bit 19）置位**或** `TJ_SEL`（bits 17:16）等于 `3` 时，按 AMD 规范对 `Tctl` 附加 **`-49 °C`** 偏移（只加一次）。
> - 物理封装温度 `Tdie = Tctl - SKU偏移`。SKU 偏移严格按 Linux `drivers/hwmon/k10temp.c` 表，仅在 `family == 0x17` 且型号串匹配时生效：`Ryzen 5 1600X` / `Ryzen 7 1700X` / `Ryzen 7 1800X` 为 `20 °C`；`Ryzen 7 2700X` 为 `10 °C`；`Ryzen Threadripper 19xx` / `29xx` 为 `27 °C`；其余型号偏移为 0。
> - 全 0、全 `F` 寄存器值及超出 `[-50, 125] °C` 的物理异常值会被保护性判为无效，该次采样温度显示 `—`。
> - **AMD 实机验证现状**：Intel 分支已在物理真机回归验证；AMD 分支基于官方 `PawnIO.Modules` 0.2.12 源码与公开内核规范实现，通过 115+ 条专项断言测试，但尚未在 AMD 实机上全面验证。欢迎按第 8 节反馈实机数据。

### GPU

GPU 选择策略：**过滤软件/基本显示适配器（如 Microsoft Basic Render Driver）→ 物理独显优先（NVIDIA > AMD > Intel）→ 无独显时才回落核显**。
当检测到多个同型号镜像/影子 LUID 时，PDH 路径会优先选择真正出现在 PDH 计数器实例中的活跃 LUID，避免读数恒为 0。

| 场景 | 生效后端 | GPU 占用 | 显存占用（用量/总量） | GPU 温度 | GPU 功耗 |
| --- | --- | --- | --- | --- | --- |
| **NVIDIA 独显 + NVML 可用** | **NVML**（`nvml.dll`） | ✅ 核心利用率 | ✅（NVML VRAM） | ✅ | ✅（型号不支持时静默 `—`） |
| **NVIDIA 独显 + NVML 缺失/失败** | **PDH + DXGI**（Windows 原生，仅针对该独显 LUID） | ✅（目标独显引擎占用，Task Manager 口径） | ✅（该卡 Dedicated Usage / DXGI 专用显存） | `—`（安全原生接口无跨厂商轻量 GPU 温度） | `—` |
| **AMD 独显 / 核显（无独显时）** | **PDH + DXGI** | ✅（目标卡引擎占用） | ✅（专用显存部分；纯 UMA 共享核显专用显存可能为 `0`/`—`） | `—` | `—` |
| **Intel 核显 / Arc 独显（无 N 卡时）** | **PDH + DXGI** | ✅（目标卡引擎占用） | ✅（专用显存部分） | `—` | `—` |
| **无驱动 / 无物理适配器 / 缺 DLL** | **None**（优雅降级） | `—`（不报错、不弹窗、不影响 CPU/内存显示） | `—` | `—` | `—` |

实现说明：
- 原生兜底使用 Windows 自带 `dxgi.dll` 与 `pdh.dll`（`PdhAddEnglishCounterW` 显式使用英文计数器路径，绕过中文系统本地化计数器名问题）。**零第三方库依赖**。
- 所有 GPU 指标匹配统一按 **DXGI 适配器 LUID** 聚合，不会因 NVML 失败而错误把核显数据填到独显卡片上。

---

## 2. 前置依赖与 PawnIO 安装

1. **运行时**：Windows 10 / 11（x64），系统自带 **.NET Framework 4.x** 即可运行。
2. **CPU 温度与功耗（可选但推荐）**：官方已签名内核驱动 **PawnIO**（由您自行安装，本项目不捆绑驱动）。
   - 官方主页：<https://pawnio.eu/>
   - 官方 GitHub 安装器下载：<https://github.com/namazso/PawnIO.Setup/releases/latest/download/PawnIO_setup.exe>
   - 推荐安装默认的 **Official（官方数字签名）** 版本：本项目只使用官方签名的 `IntelMSR.bin` 与 `AMDFamily17.bin` 模块，Official 版可直接验签加载。
   - **为什么需要管理员权限运行 LiteMonitor？** PawnIO 设备对象 `\\?\GLOBALROOT\Device\PawnIO` 默认仅允许 Administrators 组句柄打开。非管理员启动时，LiteMonitor 不会弹窗报错，而是把 CPU 温度与功耗静默降级为 `—`（CPU 占用率与 GPU 指标照常工作）。
   - **安装 PawnIO 后如何免 UAC 开机自启（提权运行）**：以管理员身份运行一次 PowerShell，执行本仓库自带的 `scripts\Install-Autostart.ps1`（详见第 6 节）。该脚本只注册通用版专属任务 `LiteMonitor_Universal_Autostart`。

---

## 3. 便携版使用、SmartScreen 提示与 SHA256 校验

### 3.1 便携版快速开始
从 GitHub Releases 页面下载：
- `LiteMonitor-Universal_1.0.0-universal_win-x64.zip`
- `SHA256SUMS.txt`

将 ZIP 解压到任意您有读写权限的目录（例如 `D:\Tools\LiteMonitor-Universal\`），双击 `LiteMonitor.exe` 即可运行。配置仅保存在同目录下的本地 `config.ini`，不写注册表启动项。

### 3.2 SmartScreen / 杀软误报说明（诚实透明）
- **为什么会触发蓝色提示？** 本项目是个人开源作品，**未购置商业 EV/OV 代码签名证书**（年费昂贵且需企业资质）。未签名 `.exe` 首次从浏览器下载时，Windows SmartScreen 可能显示蓝色的“**Windows 已保护你的电脑**”（或 Windows Defender SmartScreen）提示，部分第三方杀毒引擎也可能基于启发式规则对“监控硬件 IOCTL”的程序产生误报。
- **程序做了什么导致敏感？** 程序通过标准 `CreateFile` + `DeviceIoControl` 访问您已安装的 PawnIO 设备接口，读取硬件寄存器（MSR/SMN）数据——这一行为在杀毒软件的启发式模型里属于“底层硬件访问”，但程序**只读不写、不修改任何硬件配置、不联网上传任何数据**。
- **您可以怎么做？**
  - 如果您信任 Release 来源：先用下方的 `SHA256SUMS.txt` 核对哈希一致，确认哈希与官方 Release 完全相同后，可在理解风险的前提下点击“更多信息 → 仍要运行”（如果您对企业/单位电脑有安全策略限制，请**不要**绕过企业安全管控）。
  - **最推荐的零盲信方式**：不信任任何预编译二进制？直接从本仓库源码使用 [`build.bat` 本地一键自编译](#5-从源码一键自编译与自动化测试)（仅需 Windows 自带的 `csc.exe`，零外部下载），本地生成的 EXE 完全由您自己的编译器产出。

### 3.3 SHA256 哈希校验方法
在下载的 ZIP 与 `SHA256SUMS.txt` 所在目录打开 PowerShell：

```powershell
# 查看 ZIP 实际 SHA256 值
(Get-FileHash -Algorithm SHA256 -LiteralPath ".\LiteMonitor-Universal_1.0.0-universal_win-x64.zip").Hash

# 查看官方公布的 SHA256SUMS.txt 清单内容（对比上面哈希是否一致，不区分大小写）
Get-Content -LiteralPath ".\SHA256SUMS.txt"

# 解压后也可单独核验便携目录内的 EXE 是否与清单第一行一致
(Get-FileHash -Algorithm SHA256 -LiteralPath ".\LiteMonitor-Universal\LiteMonitor.exe").Hash
```

`SHA256SUMS.txt` 格式为标准的两空格分隔格式（`SHA256  相对路径`），列出便携 ZIP 与包内 `LiteMonitor.exe` 两个哈希。

---

## 4. 无界面 `--diag` 诊断模式

在终端（PowerShell / CMD）执行（如需要 CPU 温度/功耗读数，请右键以**管理员身份**运行终端）：

```powershell
.\LiteMonitor.exe --diag
```

特性保证：
- **最先拦截**：`--diag` 是 `Main` 入口的第一个分支，在 `AppConfig.Load`、DPI 设置、互斥锁、WinForms 窗体和托盘图标创建**之前**执行并返回。
- **绝不干扰正在运行的任何 LiteMonitor 实例**：不创建也不获取单实例互斥锁（仅通过 `Mutex.OpenExisting` 只读探测内核对象是否存在并在输出中报告）；不弹出任何窗口、不生成 `config.ini`。
- 输出内容包括：OS/Build/DPI 与 DPI 感知模式、CPU 型号/Family/厂商/路由后端、PawnIO 安装版本与设备打开状态、NVML/DXGI/PDH 状态、所有 DXGI 适配器明细（VendorId/Flags/LUID/专用显存）、本机实测指标或 `—`。
- 正常完成后以 **退出码 `0`** 退出（即使温度/功耗因权限降级为 `—` 也返回 `0`，方便自动化脚本解析）。

---

## 5. 从源码一键自编译与自动化测试

> 本节适用于克隆/下载的**完整源码仓库**。如果你拿到的是 `dist/` 便携压缩包，直接运行包内 `LiteMonitor.exe` 即可。

只需要系统自带的 .NET Framework 4.x 编译器 `csc.exe`（路径为 `%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`），**无需安装 Visual Studio、无需联网下载 NuGet 包，完全离线可编译**。

```powershell
# 1) 一键自编译（从仓库根目录运行；不会结束任何正在运行的进程，不弹 GUI）
.\build.bat /nopause /warnaserror
# 编译成功后生成：.\build\LiteMonitor.exe
# 将 build\LiteMonitor.exe 与 assets 同级目录即可直接便携使用（模块已内嵌进 EXE）

# 2) 编译并运行零外部框架的自动化单元测试（前台超时执行，绝不启动 GUI）
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\Run-Tests.ps1

# 3) 无界面自检运行效果
.\build\LiteMonitor.exe --diag
```

> **关于本地编译哈希与官方 Release 哈希的小知识**：.NET `csc.exe` 默认未开启确定性构建（`/deterministic`），每次编译都会为程序集生成新的 MVID（模块 GUID），因此即使源码 100% 相同，您本地重新编译的 EXE 的 SHA256 与官方发布哈希也会略有差异——这是 C# 编译器的正常默认行为，代码逻辑完全一致。下载预编译包完整性校验请以官方 `SHA256SUMS.txt` 为准；信任自编译则直接运行您自己产出的 `build\LiteMonitor.exe` 即可。

测试覆盖（全机共 9 组 200+ 断言）：CPU 分流路由与工厂注入、AMD 温度解码（常规段、`RANGE_SEL` -49°C、`TJ_SEL` 三态差异、双标志只偏移一次、`Tctl/Tdie` SKU 偏移、全 0/全 F 故障与上下限边界）、RAPL 32 位回绕与量纲公式、AMD 传感器 Mock 独立降级、GPU 选择与降级矩阵、PDH 引擎聚合与 ABI 结构体布局、内嵌模块 SHA256 一致性，以及在父进程同时持有互斥锁时实测 `LiteMonitor.exe --diag` 退出码 `0`。GitHub Actions 会在每次 Push / PR 时自动在 `windows-latest` 上执行上述编译与测试。

---

## 6. 开机自启脚本（完全隔离设计）

本仓库脚本只操作通用版专属计划任务 **`LiteMonitor_Universal_Autostart`**：
- 绝不创建、修改或删除计划任务 `LiteMonitor_开机自启`；
- 绝不调用 `Stop-Process` 或 `taskkill` 结束任何 `LiteMonitor` 进程；
- 脚本内对任务名做了强校验保护，使用任务计划程序最高权限（`RunLevel HighestAvailable`）实现免 UAC 开机自启读取 MSR/SMN。

使用方法（右键“以管理员身份运行” PowerShell）：

```powershell
# 安装：默认指向解压目录中的 .\LiteMonitor.exe，也可通过 -TargetExe 指定完整路径
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Install-Autostart.ps1 -TargetExe "完整路径\LiteMonitor.exe"

# 卸载自启（仅删除 LiteMonitor_Universal_Autostart 这一个任务）：
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Uninstall-Autostart.ps1
```

---

## 7. 完整卸载方式（零注册表残留）

本项目是绿色便携软件，**不写注册表启动项、不在系统目录安装文件、不分发驱动**。如需彻底卸载：

1. **（可选，若曾安装过通用版开机自启）移除计划任务**：右键“以管理员身份运行” PowerShell，进入程序目录执行：
   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Uninstall-Autostart.ps1
   ```
   或者手动按 `Win + R` 输入 `taskschd.msc`，在任务计划程序库中找到并删除 **`LiteMonitor_Universal_Autostart`**（注意不要删错其他同名前缀任务）。
2. **退出正在运行的程序**：在屏幕右下角系统托盘找到本程序图标，右键或按程序提示退出托盘程序。
3. **删除文件夹**：直接删除整个 `LiteMonitor-Universal` 解压文件夹（包含 `LiteMonitor.exe` 与本地配置 `config.ini`）。
4. 完成。没有任何注册表垃圾残留，也不会影响电脑上可能存在的其他原版/自用版监控程序及其计划任务（如 `LiteMonitor_开机自启`）。

> 注：如果您是为了本软件而自行安装过第三方 **PawnIO** 驱动且希望一并卸载 PawnIO，请通过 Windows“设置 → 应用”或 PawnIO 官方提供的卸载方式处理——PawnIO 是独立的第三方系统驱动，不由本程序管理卸载。

---

## 8. 已知限制与 AMD 实机反馈

1. **AMD 支持家族上限**：`AMDFamily17.p` 官方入口只接受 `0x17`–`0x1A`。未来更新的 CPU 家族（如 `0x1B` 及以上）出于“寄存器零猜测”原则不会被强行路由，会安全显示为 `—`，待上游官方更新模块后再跟进。
2. **AMD 实机验证诚邀社区参与**：由于开发机为 Intel 平台，AMD 分支虽严格遵循上游官方模块规范与自动化测试向量实现，但真实 Ryzen 芯片（特别是 1600X/1700X/1800X/2700X/Threadripper 等存在特定 SKU 偏移的型号）仍期待实机数据验证。**如果您使用 AMD Ryzen 处理器，欢迎在管理员权限下运行 `LiteMonitor.exe --diag`，并通过仓库 Issues 中的 [AMD Ryzen 实机验证反馈模板](https://github.com/fengc0614/LiteMonitor-Universal/issues/new/choose) 提交读数对比**（请脱敏个人路径中的用户名）。
3. **AMD 功耗分辨率**：`MSR 0xC001029B` 约每 1 ms 更新一次，时间窗极短时量化步长较大；本组件默认刷新间隔为 `1000 ms`（可在 `config.ini` 中设 `RefreshMs`，有效范围 `500`–`5000` ms）。超出 `600 W` 的异常跳变会被保护性丢弃。
4. **PDH 原生 GPU 读数**：
   - PDH 速率计数器依赖两次采样时间差，刚启动第一个周期的数值可能偏低，下一秒恢复正常。
   - 原生 PDH 路径不读取 GPU 温度与功耗（Windows 没有跨厂商安全免驱动的轻量 GPU 温度/功耗标准接口），因此 AMD/Intel/无 NVML 时这两项固定显示 `—`，宁缺毋造。
   - AMD/Intel 纯共享显存（UMA）核显的显存占用主要来自共享内存，`Dedicated Usage` 可能为 `0`，显存总量显示专用显存（可能显示 `—`），而 **GPU 占用率正常显示**。
5. **笔记本 N 卡休眠**：轮询 NVML 获取温度/功耗可能使 NVIDIA 独显无法进入最深度的 D3cold 休眠（与 `nvidia-smi`、任务管理器相同，属于 GPU 遥测固有代价）。
6. **管理员权限边界**：PawnIO 设备 ACL 限制非管理员无法打开。直接双击运行（非提权）时 CPU 占用、内存、GPU（NVML 或 PDH 均可非管理员访问）正常显示，CPU 温度/功耗显示 `—`。

---

## 9. 开源许可证、第三方源码与社区治理

### 法律与安全文件
- **许可证**：[`LICENSE`](./LICENSE)（MIT License，版权主体 `fengc0614`）
- **免责声明**：[`DISCLAIMER.md`](./DISCLAIMER.md)（中英双语完整版）
- **安全策略**：[`SECURITY.md`](./SECURITY.md)（私密漏洞上报渠道、驱动政策、零遥测承诺）
- **第三方声明与源码**：[`THIRD_PARTY_NOTICES.md`](./THIRD_PARTY_NOTICES.md)（含完整图标原创声明与源码固定链接）
  - `IntelMSR.bin` 与 `AMDFamily17.bin` 来自 `namazso/PawnIO.Modules` Release `0.2.12`，许可证为 **LGPL-2.1-or-later**。
  - 为完全满足 LGPL-2.1 源码随同分发要求，对应源码已**自托管**于本仓库 [`third_party/pawnio-modules-0.2.12/`](./third_party/pawnio-modules-0.2.12/)（逐字未修改，含 `AMDFamily17.p`、`IntelMSR.p`、`include/pawnio.inc` 及 `COPYING`，并提供精确 commit `40a95f0c812b09f78e05b2d5aa4614cbcef67b0a` 的上游固定链接）。
  - PawnIO 驱动本体许可证为 **GPL-2.0-or-later**（含特殊例外条款），全文与例外说明见 `licenses/` 目录。

### 社区治理与自动化
- 行为准则：[`CODE_OF_CONDUCT.md`](./CODE_OF_CONDUCT.md)（Contributor Covenant v2.1）
- 贡献指南：[`CONTRIBUTING.md`](./CONTRIBUTING.md)（轻量原则、禁用重型库与 WinRing0、0 warning 与测试规范）
- 持续集成：`.github/workflows/ci.yml`（GitHub Actions `windows-latest` 自动 `csc` 编译 0 警告、运行全部单测、输出 SHA256）
- Issue / PR 模板：位于 `.github/ISSUE_TEMPLATE/`（Bug 报告、AMD 实机反馈、功能建议）与 `.github/PULL_REQUEST_TEMPLATE.md`

欢迎提交 Issue 与 Pull Request（提交前请务必检查不夹带个人配置文件 `config.ini`、私有绝对路径或个人信息，详见 `CONTRIBUTING.md`）。
