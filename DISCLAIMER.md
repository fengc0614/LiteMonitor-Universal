# Disclaimer / 免责声明

> **重要提示 / IMPORTANT NOTICE**: 在使用、复制、编译或分发 LiteMonitor Universal（以下简称“本软件”）之前，请完整阅读本文件。下载、安装或运行本软件即表示您已理解并同意接受本免责声明的全部内容。
> Please read this document in full before using, copying, compiling, or distributing LiteMonitor Universal ("the Software"). By downloading, installing, or running the Software, you acknowledge that you understand and agree to all terms below.

---

## 1. 按现状提供 / 无担保（AS IS）
## 1. Provided "AS IS" — No Warranty

**中文：**
- 本软件仅供个人学习、研究与技术交流使用，按“现状”（AS IS）提供，附带所有瑕疵。
- 作者不对本软件作任何明示或默示的担保，包括但不限于：传感器读数（温度、功耗、电压相关推算值、GPU 利用率、显存占用）的**准确性、精度与实时性**，程序运行的**稳定性、连续性与兼容性**，以及对**特定用途的适用性**（MERCHANTABILITY / FITNESS FOR A PARTICULAR PURPOSE）或不侵权担保。
- 本软件基于公开硬件规范与第三方模块接口实现，硬件厂商固件/驱动差异、虚拟化环境、混合显卡架构、未覆盖的 CPU/GPU 型号均可能导致读数偏差、显示 `—`（降级）或其他非预期表现。
- **使用本软件的一切风险由用户自行承担。** 您应自行判断是否依据本软件显示的数据进行任何散热调整、超频降压、电源配置或硬件维护决策。

**English:**
- The Software is provided solely for personal study, research, and technical exchange, **"AS IS"**, with all faults and without warranty of any kind.
- The authors and copyright holders make **no express or implied warranties** whatsoever, including but not limited to the accuracy, precision, or timeliness of sensor readings (temperature, power, derived values, GPU utilization, memory usage), the stability, reliability, or compatibility of the Software, or its fitness for any particular purpose.
- Readings may deviate, display `—` (graceful fallback), or behave unexpectedly due to vendor firmware/driver differences, virtualization, hybrid graphics topologies, or unsupported CPU/GPU models.
- **Your use of the Software is entirely at your own risk.** Do not rely solely on its readings for cooling adjustments, overclocking/undervolting, power tuning, or hardware maintenance decisions.

---

## 2. 底层硬件读取与第三方驱动风险
## 2. Low-Level Hardware Access & Third-Party Driver Risks

**中文：**
- 本项目**不分发、不安装、也不包含任何内核驱动程序**（不包含 `PawnIO.sys`、WinRing0、任何 `.sys` 驱动文件或驱动安装器）。
- CPU 温度与功耗读取依赖**用户自行从官方渠道下载、安装并授权的第三方驱动 PawnIO** 及官方 PawnIO 模块（`IntelMSR.bin` / `AMDFamily17.bin`）。第三方驱动的签名状态、安全漏洞、内核兼容性与其自身行为由第三方作者负责，与本项目作者无关。
- 本软件涉及管理员权限运行、对 PawnIO 设备的用户态 IOCTL 调用，以及通过驱动间接读取硬件寄存器（**MSR** 模型专用寄存器，如 `0x1A2`/`0x1B1`/`0x606`/`0x611`/`0xC0010299`/`0xC001029B`，以及 **SMN** 系统管理网络地址 `0x59800` 等）。
- 对底层寄存器的读取、驱动加载或内核态交互，在特定主板 BIOS、芯片组、虚拟化环境、超频/降压配置或与其他硬件监控软件（如 HWiNFO、AIDA64、主板厂商套件）并发访问时，**理论上可能引发系统不稳定、卡顿、性能波动、蓝屏（BSOD）、数据丢失甚至硬件异常或损坏**。
- **作者不对因管理员权限运行、第三方驱动缺陷、硬件寄存器（MSR/SMN）读取、多监控软件并发冲突或软硬件环境差异所导致的任何直接或间接损失（包括但不限于系统崩溃、蓝屏、数据丢失、工作中断、硬件损坏、维修费用或利润损失）承担任何责任。** 对 PawnIO 驱动本身的安装与使用，请同时遵循 PawnIO 官方的许可证与风险说明。

**English:**
- This project **does not distribute, install, or bundle any kernel-mode drivers** (no `PawnIO.sys`, WinRing0, or `.sys` binaries/installers).
- CPU temperature and power telemetry depend entirely on the **third-party PawnIO driver** and official PawnIO modules that **you choose to download and install yourself from official sources**. The authors of this project are not responsible for third-party driver security, signing, or behavior.
- The Software runs with administrative privileges (when granted by you) and communicates via user-mode IOCTLs with PawnIO, indirectly reading hardware registers (**MSRs** such as `0x1A2`/`0x1B1`/`0x606`/`0x611`/`0xC0010299`/`0xC001029B` and **SMN** addresses such as `0x59800`).
- Under certain BIOS/chipset configurations, virtualization environments, overclocking/undervolting profiles, or concurrent polling by other hardware-monitoring tools (e.g., HWiNFO, AIDA64, OEM suites), low-level register and driver access **may cause system instability, stuttering, performance fluctuations, Blue Screen of Death (BSOD), data loss, or, in rare hardware-specific scenarios, hardware malfunction or damage**.
- **In no event shall the authors be liable for any direct or indirect damages** (including system crashes, BSODs, data loss, downtime, hardware damage, repair costs, or loss of profits) arising out of elevated execution, third-party driver defects, MSR/SMN register access, or software/hardware interactions. Your use of PawnIO is also subject to its own upstream license and terms.

---

## 3. 反作弊与在线游戏风控
## 3. Anti-Cheat & Online Gaming Risk Notice

**中文：**
- 部分在线游戏与电竞平台的反作弊系统——包括但不限于 **Riot Vanguard、Easy Anti-Cheat (EAC)、BattlEye、腾讯 ACE（Anti-Cheat Expert）** 以及其他内核级保护机制——可能对底层硬件监控工具、驱动加载行为、物理内存/MSR 读取或未知签名的第三方驱动保持高度敏感，并将其行为判定为可疑或违规。
- 虽然本软件本身不进行游戏内存读写、不注入游戏进程、也不绕过任何保护机制，但它通过第三方驱动进行硬件遥测读取的事实本身，在某些严格反作弊环境中**仍有可能触发驱动拦截、反作弊报错、强制关闭游戏、踢出服务器（Kick）甚至账号临时/永久处罚（Ban）**。
- 强烈建议您在启动《无畏契约》（Valorant）、《英雄联盟》（LoL，ACE/Vanguard 环境）、使用 EAC / BattlEye 保护的竞技网游或其他高敏感在线游戏前，**自行确认该环境对 PawnIO 驱动及本工具的兼容性**（必要时在运行此类游戏前手动退出托盘中的本程序）。
- **因反作弊系统拦截、踢出、账号限制或封禁所导致的任何后果与损失，均与作者无关，由用户自行承担。**

**English:**
- Anti-cheat systems in online games—including but not limited to **Riot Vanguard, Easy Anti-Cheat (EAC), BattlEye, Tencent ACE (Anti-Cheat Expert)** and other kernel-level protection mechanisms—may flag or restrict low-level hardware monitoring utilities, third-party drivers, or MSR/SMN register access.
- Although this Software does not read or write game process memory, inject code, or attempt to bypass any protection, its use of a third-party driver for hardware telemetry **may still result in driver blocking, anti-cheat warnings, forced game closure, server kicks, or account suspensions/bans** in strict anti-cheat environments.
- You are strongly advised to **verify compatibility with your target game's anti-cheat policy on your own** (and manually exit the tray widget before launching sensitive competitive titles if in doubt).
- **Any consequences, warnings, kicks, restrictions, or account penalties imposed by anti-cheat systems are solely your responsibility and have no relation to the authors.**

---

## 4. 高风险场景禁用
## 4. Prohibited High-Risk Use

**中文：**
- 严禁将本软件用于**工业控制（Industrial Control / SCADA）、医疗设备、航空航天、核设施、交通信号或任何安全关键型系统（Safety-Critical Systems）**，也不允许将其用于涉及人身安全、重大财产或业务连续性的生产环境监控。
- 本软件的读数**不得作为硬件保修、售后退换货、故障定责、司法鉴定或质量认证的技术依据**。如怀疑硬件存在故障，请使用硬件制造商官方诊断工具或送交专业检测机构。

**English:**
- Do **not** use the Software for **industrial control systems (ICS/SCADA), medical equipment, aerospace, nuclear facilities, traffic control, or any safety-critical systems**, nor in production environments where personal safety, substantial property, or service continuity is at stake.
- Readings from the Software **must not be used as evidence for hardware warranty claims, return/refund decisions, liability determination, forensic identification, or quality certification**. For suspected hardware faults, use manufacturer-approved diagnostic tools or professional testing services.

---

## 5. 商标与独立性声明
## 5. Trademarks & Independence

**中文：**
- **Intel**、**AMD**、**Ryzen**、**Radeon**、**NVIDIA**、**GeForce**、**Windows**、**PawnIO** 以及相关徽标、产品名称均为其各自权利人的注册商标或商标。
- 本项目为独立开发的第三方开源项目，**与 Intel Corporation、Advanced Micro Devices, Inc.、NVIDIA Corporation、Microsoft Corporation 或 namazso（PawnIO 作者）均无任何官方关联、隶属关系、合作或背书**。上述名称在文档中出现仅用于客观说明硬件兼容性与接口标准。

**English:**
- **Intel**, **AMD**, **Ryzen**, **Radeon**, **NVIDIA**, **GeForce**, **Windows**, **PawnIO**, and associated logos and product names are registered trademarks or trademarks of their respective owners.
- This is an independent third-party open-source project and is **not affiliated with, endorsed by, or sponsored by** Intel Corporation, Advanced Micro Devices, Inc., NVIDIA Corporation, Microsoft Corporation, or namazso (author of PawnIO). Names are used solely to describe hardware compatibility and interface standards.

---

## 6. AMD 实机验证说明与社区反馈
## 6. AMD Hardware Validation Status & Feedback

**中文：**
- 本项目的 Intel 分支沿用成熟稳定的 `IntelMSR.bin` 遥测路径；**AMD Ryzen 分支（`AMDFamily17.bin`）** 严格基于官方 `PawnIO.Modules` 0.2.12 源码规范、Linux `k10temp` 公开寄存器文档与 `amd_energy` 能量单位定义实现。
- 由于开发测试环境为 Intel 平台，AMD 分支在上游规范层面经过了 **115+ 条专项自动化断言**验证（涵盖 `Tctl/Tdie` SKU 偏移、`RANGE_SEL`/`TJ_SEL` 条件、`-49 °C` 偏移、异常值保护、RAPL 单位换算与 32 位计数器回绕、独立降级路由等，完整测试套件全机共 9 组 200+ 条断言），但**尚未在物理 AMD Ryzen 实机上完成全面机型矩阵实测**。
- 真诚欢迎 AMD Ryzen 用户协助验证：请在**管理员权限** PowerShell 中运行 `LiteMonitor.exe --diag`，并在本仓库的 [Issue 模板 `amd_feedback`](./.github/ISSUE_TEMPLATE/amd_feedback.md) 中提交反馈（附 `--diag` 脱敏输出及温度/功耗与任务管理器、HWiNFO 等参照值的对比）。反馈时请隐藏个人路径与用户名。

**English:**
- The Intel path uses the proven `IntelMSR.bin` telemetry backend. The **AMD Ryzen path (`AMDFamily17.bin`)** is implemented strictly from the official `PawnIO.Modules` 0.2.12 module source specification, public Linux `k10temp` register documentation, and `amd_energy` power-unit definitions.
- Development and testing were performed on an Intel machine. The AMD decoding and routing logic has passed **115+ targeted automated assertions** (covering `Tctl/Tdie` SKU offsets, `RANGE_SEL`/`TJ_SEL` conditions, the `-49 °C` offset, out-of-range guards, RAPL unit scaling and 32-bit wrap-around, and graceful fallback) as part of the full unit test suite (9 groups, 200+ assertions), **but it has not yet been exhaustively validated on physical AMD Ryzen hardware across all models**.
- AMD Ryzen users are warmly invited to help validate: run `LiteMonitor.exe --diag` in an **Administrator** PowerShell window and share feedback via our [Issue template `amd_feedback`](./.github/ISSUE_TEMPLATE/amd_feedback.md) (including sanitized `--diag` output and comparison against reference tools such as Task Manager or HWiNFO). Please redact personal paths and usernames.
