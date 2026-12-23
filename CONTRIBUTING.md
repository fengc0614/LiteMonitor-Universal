# Contributing to LiteMonitor Universal / 贡献指南

感谢你愿意为 LiteMonitor Universal 贡献代码、测试数据或文档！本项目奉行“轻量、克制、原生、零猜测”的工程哲学，请仔细阅读以下准则。

Thanks for contributing! This project values **lightweight footprint, native simplicity, and zero register guessing**.

---

## 1. 核心工程红线（不可妥协）

### 1.1 轻量与零臃肿原则
- 保持纯原生 **C# / WinForms + GDI+ / .NET Framework 4.x**，不引入 Electron、Chromium、WebView2、WPF 重构或任何重型 UI 框架。
- 保持 **262×258** 竖版卡片与 **248×38** 胶囊尺寸、现有双主题风格、正交全屏隐藏与非对称防抖、托盘单击唤醒等核心交互体验。破坏这些既有体验的 PR 原则上不予合并（除非先开 Issue 充分讨论并给出可配置开关）。

### 1.2 严禁引入重型第三方库或高危旧驱动
- **严禁**引入或包装 `LibreHardwareMonitor`、`OpenHardwareMonitor`、`HardwareMonitor` 等第三方硬件监控库及其 DLL/NuGet 依赖（体积膨胀与许可证传染不符合定位）。
- **严禁**引入或捆绑 WinRing0（任何版本）、RWEverything 驱动、未经微软/供应商有效签名或被滥用的旧版内核驱动。
- **CPU 底层寄存器读取只允许通过 PawnIO 官方驱动与官方 `PawnIO.Modules` 模块实现**（`IntelMSR.bin`、`AMDFamily17.bin` 等官方未修改模块），不私造内核代码，不修改上游模块逻辑后混入官方命名分发。
- **GPU 非 NVML 路径只允许使用 Windows 原生接口**（DXGI、PDH、D3DKMT 标准公开接口）；Windows 原生无安全轻量 GPU 温度/功耗接口时，**必须优雅降级显示 `—`，严禁凭空估算或编造数字**。

### 1.3 寄存器与硬件常量“零猜测”
- 任何新增 CPU Family / SMN 地址 / MSR 地址 / 能量单位 / 温度偏移，**必须**在 PR 描述中给出**权威一手出处**：AMD 官方 PPR、官方 `PawnIO.Modules` 源码行链接、Linux 内核 `k10temp.c` / `amd_energy` 源码链接或 Intel SDM 手册章节号。
- 凭记忆或“大概是这个值”写下的常量会直接拒绝合并。所有解码逻辑必须先在纯静态方法中实现并配套**自动化单元测试向量**（含边界值、全 0、全 F 异常值与溢出回绕测试）。

---

## 2. 代码风格与编译标准

- 语言版本：**C# 5**（为兼容 Windows 自带 `csc.exe`，不使用 C# 6+ 语法如字符串插值 `$""`、`nameof`、自动属性初始化、元组等）。
- 编译器：系统自带 `%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`（不依赖 Visual Studio 专有 MSBuild SDK 组件或 NuGet 包）。
- 必须通过严格警告检查：**`/langversion:5 /warn:4 /warnaserror+` 下 0 error / 0 warning**。不允许用 `#pragma warning disable` 粗暴掩盖警告（确属 P/Invoke 固定布局必要情况需在注释中说明理由）。
- 编码与格式化：源码文件 UTF-8，缩进 4 空格，命名遵循现有文件风格（PascalCase 类型与方法，camelCase 局部变量）。

---

## 3. 测试与无界面验证

在提交 PR 前，请在本地执行：

```powershell
# 1) 编译主程序（不会结束或影响任何正在运行的进程）
.\build.bat /nopause /warnaserror

# 2) 运行自动化单元测试（包含 --diag 子进程隔离测试，全程绝不启动 GUI 窗口）
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\Run-Tests.ps1

# 3) 独立运行无界面诊断自检（即使在运行其他监控工具，--diag 也不会抢占互斥锁）
.\build\LiteMonitor.exe --diag
```

要求：
- 测试必须 **全组通过（`TESTS_RESULT = ALL_PASS`）**，退出码为 `0`。
- 新增测试**绝不启动 GUI 窗口**（不可调用无参 `LiteMonitor.exe`），进程调用必须使用前台 `WaitForExit(timeoutMs)` 并带超时保护，禁止 `&` 后台挂起或无限等待。
- 新增或修改测试断言时，必须**同时兼容真实物理硬件与 GitHub Actions 云端无物理 GPU/未安装 PawnIO 的环境**（环境依赖项做状态一致性断言，而非写死 `HasTemp == true`）。

---

## 4. 安全、隐私与提交卫生

- 提交前检查**绝不包含**任何个人配置或敏感路径：
  - 不提交 `config.ini`、`*.log`、`build/`、`build_logs/`、`dist/` 或 `upstream_reference/`；
  - 代码、脚本与注释中不得写入个人电脑绝对路径（如 `C:\Users\<你的名字>\...`、`E:\...` 私有目录）、Windows 用户名、电脑机器名或私人邮箱。
- 严禁使用 `git add -f` 绕过 `.gitignore` 强行加入被忽略文件。
- Git 提交身份请使用 GitHub 公开用户名与 GitHub noreply 邮箱（`<id>+<username>@users.noreply.github.com`），保护个人隐私。
- **绝不运行脚本里的 `taskkill` / `Stop-Process` 杀用户正在运行的 `LiteMonitor` 进程**；`build.bat` 与测试脚本必须保持这一安全红线。

---

## 5. PR 提交流程

1. Fork 本仓库并基于 `main` 创建特性分支（如 `feat/my-feature` 或 `fix/gpu-pdh`）。
2. 清晰描述你的改动动机、技术依据（AMD/硬件寄存器相关 PR 必须附权威链接）、测试结果与 `--diag` 实测摘要。
3. 确保 GitHub Actions CI（`windows-latest` 编译 + 全量单测 + SHA256 输出）全绿通过。
4. 文档/法律免责相关修改（`LICENSE`、`DISCLAIMER.md`、`THIRD_PARTY_NOTICES.md`、`SECURITY.md`）请单独说明，不要与功能代码混在同一未经说明的改动中。

有任何新硬件适配构想，欢迎先提交 `feature_request` 或 `amd_feedback` Issue 讨论。
