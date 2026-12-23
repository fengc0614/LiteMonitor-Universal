# Third-Party Notices

LiteMonitor Universal 的原创源代码（`src/*.cs`、`tests/`、`scripts/`、`build.bat`）以 MIT License 发布（见根目录 `LICENSE`）。

本项目在编译、运行或打包过程中涉及以下第三方组件与许可证。请务必在分发时完整保留本文件与 `licenses/` 目录。

---

## 1. PawnIO（内核驱动本体 — 用户自行安装，本仓库不随附二进制驱动）

- **上游项目**：PawnIO — Input-output driver
- **作者 / 版权方**：namazso (`admin@namazso.eu`)
- **官方仓库**：https://github.com/namazso/PawnIO
- **官方网站**：https://pawnio.eu/
- **安装器官方发布**：https://github.com/namazso/PawnIO.Setup/releases/latest/download/PawnIO_setup.exe
- **许可证（SPDX）**：`GPL-2.0-or-later`（含下方逐字列出的特殊例外条款）
- **许可证全文**：见本仓库 `licenses/GPL-2.0.txt`
- **特殊例外原文文件**：见本仓库 `licenses/PawnIO_LICENSE_Exception.txt`（逐字摘自上游 `README.md` 的 `## License` 段）

### 关于 LiteMonitor 与 PawnIO 的组合分发关系

1. LiteMonitor.exe 仅在用户态通过标准 Windows 设备 I/O 控制接口与已安装的 PawnIO 驱动通信：
   - `CreateFileW("\\?\GLOBALROOT\Device\PawnIO", ...)`
   - `DeviceIoControl` 调用公开 IOCTL（`IOCTL_PIO_LOAD_BINARY`、`IOCTL_PIO_EXECUTE_FN`），其宏值定义引自官方公开头文件 `PawnIO/PawnIO/include/pawnio_um.h` 及用户态示例。
2. LiteMonitor.exe **不静态链接、不动态链接、也不包含任何 PawnIO 二进制代码**（未包含 `PawnIO.sys`、`PawnIOLib.dll` 或 `PawnIO_setup.exe`）。因此 LiteMonitor.exe 属于官方特殊例外中明确描述的“仅通过设备 I/O 控制接口与 PawnIO 通信的独立模块（independent modules that communicate with PawnIO solely through the device IO control interface）”。

### PawnIO 特殊例外原文（verbatim）

```text
Linking PawnIO statically or dynamically with other modules is making a
combined work based on PawnIO. Thus, the terms and conditions of the GNU
General Public License cover the whole combination.

In addition, as a special exception, the copyright holders of PawnIO give
you permission to combine PawnIO program with free software programs or
libraries that are released under the GNU LGPL and with independent modules
that communicate with PawnIO solely through the device IO control
interface. You may copy and distribute such a system following the terms of
the GNU GPL for PawnIO and the licenses of the other code concerned,
provided that you include the source code of that other code when and as
the GNU GPL requires distribution of source code.

Note that this exception does not include programs that communicate with
PawnIO over the Pawn interface. This means that all modules loaded into
PawnIO must be compatible with this licence, including the earlier
exception clause. We recommend using the GNU Lesser General Public License
version 2.1 to fulfill this requirement.
```

完整版权与 GPL 声明段落见 `licenses/PawnIO_LICENSE_Exception.txt`。

---

## 2. 官方 PawnIO 模块：`IntelMSR.bin` 与 `AMDFamily17.bin`

这两个文件是官方预编译的 Pawn 字节码模块（运行时由 PawnIO 驱动解释执行，非本机机器码 DLL）。

| 模块文件 | 字节数 | 许可证（SPDX） | SHA256 |
| --- | ---: | --- | --- |
| `IntelMSR.bin` | 5,452 | `LGPL-2.1-or-later` | `30A5A302283DE1E080DFEE99E686ECA91D7E53E911095CB91A320FB961F1CE12` |
| `AMDFamily17.bin` | 10,652 | `LGPL-2.1-or-later` | `DAE74615761B78BDF064DFB3E136252DDCC6FC727D88F14738D0E5800D427A91` |

- **来源仓库**：https://github.com/namazso/PawnIO.Modules
- **对应版本（Release）**：`0.2.12`（2026-11-17 发布）
- **对应标签源码提交（Commit SHA）**：`40a95f0c812b09f78e05b2d5aa4614cbcef67b0a`
- **官方 Release 页面**：https://github.com/namazso/PawnIO.Modules/releases/tag/0.2.12
- **官方 Release 二进制压缩包直链**：https://github.com/namazso/PawnIO.Modules/releases/download/0.2.12/release_0_2_12.zip
  （该压缩包内含未修改的官方 `IntelMSR.bin`、`AMDFamily17.bin` 及 LGPL-2.1 许可证全文 `COPYING`）
- **对应源代码完整下载（对应源文件获取途径，满足 LGPL-2.1 §3 源码提供要求）**：
  - Git 提交固定源码压缩包：https://github.com/namazso/PawnIO.Modules/archive/40a95f0c812b09f78e05b2d5aa4614cbcef67b0a.zip
  - Tag 源码压缩包：https://github.com/namazso/PawnIO.Modules/archive/refs/tags/0.2.12.zip
  - `IntelMSR.p` 源文件固定 URL：https://github.com/namazso/PawnIO.Modules/blob/40a95f0c812b09f78e05b2d5aa4614cbcef67b0a/IntelMSR.p
  - `AMDFamily17.p` 源文件固定 URL：https://github.com/namazso/PawnIO.Modules/blob/40a95f0c812b09f78e05b2d5aa4614cbcef67b0a/AMDFamily17.p
  - 公共头文件 `pawnio.inc` 固定 URL：https://github.com/namazso/PawnIO.Modules/blob/40a95f0c812b09f78e05b2d5aa4614cbcef67b0a/include/pawnio.inc
- **许可证全文**：见本仓库 `licenses/LGPL-2.1.txt`（取自官方 Release 压缩包内 `COPYING` 原件）
- **本仓库自托管的对应源代码（Corresponding Source，逐字未修改）**：为满足 LGPL-2.1 §3 源码随同提供与可离线核验要求，本仓库已在 [`third_party/pawnio-modules-0.2.12/`](./third_party/pawnio-modules-0.2.12/) 目录自托管以下上游精确 commit `40a95f0c812b09f78e05b2d5aa4614cbcef67b0a` 的源文件（同时标注上游不可变 commit 固定链接）：

  | 本地自托管路径 | 字节数 | SHA256（已从 commit raw 原始文件逐字节核对） | 上游不可变 commit 固定链接 |
  | --- | ---: | --- | --- |
  | `third_party/pawnio-modules-0.2.12/AMDFamily17.p` | 8,004 | `8A1808A2E51E184F96D17362991AE900C65A1A23135A68C256EC6759E8297BB9` | https://github.com/namazso/PawnIO.Modules/blob/40a95f0c812b09f78e05b2d5aa4614cbcef67b0a/AMDFamily17.p |
  | `third_party/pawnio-modules-0.2.12/IntelMSR.p` | 5,628 | `F5722BB30D83219430FECCD92BCE92CBC6F0A0E3E04C47D536D7F9246A0A4C64` | https://github.com/namazso/PawnIO.Modules/blob/40a95f0c812b09f78e05b2d5aa4614cbcef67b0a/IntelMSR.p |
  | `third_party/pawnio-modules-0.2.12/include/pawnio.inc` | 1,765 | `0809F5964D7707272398B212879078F62E08BC579A3DEF0283A1A059CF9E72A4` | https://github.com/namazso/PawnIO.Modules/blob/40a95f0c812b09f78e05b2d5aa4614cbcef67b0a/include/pawnio.inc |
  | `third_party/pawnio-modules-0.2.12/COPYING` | 26,530 | `DC626520DCD53A22F727AF3EE42C770E56C97A64FE3ADB063799D8AB032FE551` | 官方 Release `0.2.12` 压缩包 `COPYING` 原件（同 `licenses/LGPL-2.1.txt`） |

  上述 `.p` 文件仅 `#include <pawnio.inc>`，无其他缺失头文件依赖。详见 `third_party/pawnio-modules-0.2.12/README.md`。
- **模块二进制完整性声明**：本项目分发的两个 `.bin` 文件均为官方 Release 原文件**未经任何修改**的逐字节拷贝（SHA256 与 Release 内文件完全一致），并已作为嵌入资源打包进 `LiteMonitor.exe`，在运行时直接从进程内存字节流加载到 PawnIO 设备（不在用户磁盘落盘）。用户也可以用自己编译的模块替换 `assets/` 下对应文件后重新运行 `build.bat` 编译。

---

## 2.1 项目图标与界面视觉资产声明（无第三方版权争议）

- `assets/app.ico`、`assets/tray_dark.ico`、`assets/tray_light.ico` 均为**本项目自绘的原创几何风格图标资源**（由程序内图标生成逻辑以 GDI+ 几何绘制生成并编码为标准 `.ico` 文件，非提取自 Windows 系统图标库、非提取自任何第三方商业监控软件、未使用任何第三方商业图标包如 Flaticon/Iconfont 等受限制素材）。
- 界面全部视觉元素（圆角卡片、毛玻璃背景、胶囊条、进度条、文字排版、托盘图标动态像素着色）均由本仓库 `src/` 中的 C# GDI+ 代码实时绘制，不依赖任何第三方图片素材、字体文件或闭源 UI 库。

---

## 3. 公式与寄存器地址的交叉核验参考（未包含其代码或库依赖）

以下开源资料仅作为寄存器偏移与物理公式的公开文档/事实参考进行交叉核验，**未将其源代码文件复制进本项目，也未将其编译为库引入或分发**：

1. **Linux Kernel `drivers/hwmon/k10temp.c`**（GPL-2.0）
   - URL：https://github.com/torvalds/linux/blob/master/drivers/hwmon/k10temp.c
   - 参考事实：`CUR_TEMP` 位移 21（0.125 °C/LSB）、`RANGE_SEL` bit 19、`TJ_SEL` 判断与 `-49 °C` 偏移、`tctl_offset_table`（仅 Family 17h 指定 SKU 的 Tctl->Tdie 偏移表）。
2. **Linux Kernel 官方文档 `amd_energy`（引用 AMD PPR）**
   - URL：https://www.kernel.org/doc/html/v5.8/hwmon/amd_energy.html
   - 参考事实：AMD Family 17h+ RAPL `MSRC001_0299`（`RAPL_PWR_UNIT` bits 7:0 控制功率单位、bits 12:8 `ESU` 能量单位 `0.5^ESU J`）与 `MSRC001_029B`（`PKG_ENERGY_STAT` 32 位能量累加器）语义。
3. **Linux Kernel `arch/x86/include/asm/msr-index.h`**
   - URL：https://github.com/torvalds/linux/blob/master/arch/x86/include/asm/msr-index.h
   - 参考事实：`MSR_AMD_RAPL_POWER_UNIT = 0xC0010299`、`MSR_CORE_ENERGY_STAT = 0xC001029A`、`MSR_PKG_ENERGY_STAT = 0xC001029B` 地址常量定义。
4. **LibreHardwareMonitor（仅只读阅读参考其 PawnIO 互斥锁命名 `Access_PCI` 与 `ioctl_read_smn` 调用方式，未复制代码）**
   - URL：https://github.com/LibreHardwareMonitor/LibreHardwareMonitor

---

## 4. Windows 系统自带组件

本项目通过 P/Invoke 调用 Windows 操作系统自带的 `kernel32.dll`、`user32.dll`、`gdi32.dll`、`dwmapi.dll`、`powrprof.dll`、`iphlpapi.dll`、`dxgi.dll`、`pdh.dll` 以及 NVIDIA 官方驱动自带的 `nvml.dll`（若已安装 N 卡驱动）。这些均为操作系统/显卡厂商运行环境原生接口，不包含在本项目的源码许可证授权范围内。
