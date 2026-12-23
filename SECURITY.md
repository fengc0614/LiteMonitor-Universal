# Security Policy / 安全策略

## Supported Versions（支持版本）

| 版本 | 支持状态 |
| --- | --- |
| `1.0.x` | ✅ 当前受支持版本，接受安全漏洞报告与修复 |

仅最新发布的版本会收到安全修复。旧版本用户请先升级至最新 Release。

---

## Reporting a Vulnerability（安全漏洞私密上报）

**请勿在公开 GitHub Issues 中披露未修复的安全漏洞细节（如内核交互内存安全问题、本地提权风险、计划任务脚本安全缺陷等）。**

请通过 **GitHub Private Security Advisory（私密安全公告）** 进行私密上报：

1. 打开仓库安全页面：<https://github.com/fengc0614/LiteMonitor-Universal/security>
2. 点击左侧 **Advisories**（或直接进入 <https://github.com/fengc0614/LiteMonitor-Universal/security/advisories/new>）。
3. 点击 **Report a vulnerability（报告漏洞）**，填写漏洞描述、复现步骤、受影响版本与建议修复方案。

**响应承诺（业余开源维护）**：
- 我们会在 **7 天内**确认收到报告并给出初步评估。
- 确认属实后，我们会优先修复并发布新版本，并在 Release Notes 中致谢报告者（除非您希望保持匿名）。

---

## Security Architecture & Driver Policy（安全架构与驱动政策）

1. **绝不捆绑、不下载、不安装内核驱动**
   - 本仓库和 Release 附件中**不含任何 `.sys` 驱动文件**，也没有任何驱动安装脚本。
   - CPU 温度与功耗读取由用户**自愿、主动**从官方渠道自行安装 [PawnIO](https://pawnio.eu/)（官方仓库 <https://github.com/namazso/PawnIO>）实现。PawnIO 内核层的安全性由上游 PawnIO 项目及其数字签名保障。
   - 本项目**拒绝**使用 WinRing0 等已知存在高危本地提权漏洞（CVE-2020-14979 等历史风险）或已被吊销/滥用签名的旧式硬件监控驱动。
2. **内核通信最小面**
   - 本程序仅在用户态通过公开文档化的 IOCTL（`IOCTL_PIO_LOAD_BINARY` 与 `IOCTL_PIO_EXECUTE_FN`）向 PawnIO 传递官方未修改的模块字节流与只读参数（寄存器读取偏移），不向内核传递任意可执行 shellcode。
   - 官方模块二进制已内嵌在 EXE 中，运行时直接从内存字节流加载，不在磁盘释放驱动或模块文件。
3. **计划任务最小权限隔离**
   - 自启脚本 `scripts/Install-Autostart.ps1` 只创建通用版专属任务 `LiteMonitor_Universal_Autostart`，且对任务名做硬编码强校验，绝不修改或删除任何其他任务。
   - 不使用注册表 `Run` 启动项，不写入系统目录（只写当前目录下的本地 `config.ini`）。

---

## 100% Offline, Zero Network, Zero Telemetry（100% 离线运行 / 零联网 / 零遥测承诺）

本项目郑重承诺：

- **100% 离线运行**：在完全没有网络连接（拔掉网线 / 关闭 Wi-Fi）的情况下，所有监控功能、`--diag` 诊断、自启任务管理与界面交互均可完整正常工作。
- **零网络请求**：主程序源码 `src/` 中**不包含**任何网络客户端调用（无 `HttpClient`、`WebClient`、`HttpWebRequest`、`TcpClient`、`Socket` 或任何 `http://` / `https://` 联网请求代码）。
- **零遥测（Zero Telemetry）**：**绝不收集、上传或回传任何硬件信息、设备指纹、IP 地址、崩溃日志或使用统计数据**。没有分析（Analytics）SDK、没有云端服务、没有自动更新联网检查。
- 传感器数据读取全部通过本地接口完成：`GetSystemTimes`、`nvml.dll`、DXGI（`dxgi.dll`）、PDH（`pdh.dll`）、本地 `\\?\GLOBALROOT\Device\PawnIO` IOCTL；唯一的外部进程调用是本地 Windows 任务管理器（`taskmgr.exe`，仅在你点击“进程详情”时）和本地 Windows 计划任务工具 `schtasks.exe`（仅在安装/卸载自启任务时由脚本调用）。
- 任何人都可以通过审查公开的 `src/` 源码，并使用仓库自带的 `build.bat` 在本地离线环境重新编译，验证产物行为。

---

## Verifying Authenticity（来源真实性核验）

从 GitHub Releases 下载便携包后，可使用以下 PowerShell 命令核对 SHA256 与官方 Release 中的 `SHA256SUMS.txt` 一致：

```powershell
(Get-FileHash -Algorithm SHA256 -LiteralPath ".\LiteMonitor-Universal_1.0.0-universal_win-x64.zip").Hash
Get-Content -LiteralPath .\SHA256SUMS.txt
```

由于开源个人项目未购置商业代码签名证书，无法通过 Windows Authenticode 对 `.exe` 做发行者签名（可能触发 SmartScreen 提示）。**更彻底的信任方式是直接从本仓库源码本地执行 `build.bat` 自行编译**，编译环境仅使用 Windows 自带 .NET Framework 4.x 的 `csc.exe`，不拉取任何第三方依赖包。

安全与免责补充请一并阅读 [`DISCLAIMER.md`](./DISCLAIMER.md)。
