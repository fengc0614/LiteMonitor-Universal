---
name: Bug Report / 缺陷报告
about: 报告显示异常、闪退、读数错误或降级异常 / Report a bug or unexpected behavior
title: "[Bug] "
labels: bug
---

<!--
提交前请注意：
1. 请勿在 Issue 中泄露个人 Windows 用户名、机器名或包含敏感信息的私有文件路径。
2. 严禁用于保修定责，详见 DISCLAIMER.md。
-->

## 问题描述 / Description
<!-- 清晰描述你遇到了什么问题、期望的正常行为是什么 -->

## 复现步骤 / Steps to Reproduce
1.
2.
3.

## `--diag` 诊断输出（必填）
请在终端（PowerShell / CMD）中进入程序所在目录运行以下命令，并将**完整输出文本**粘贴到下方代码块（**不要截图纯文本**，粘贴前请检查并脱敏个人路径中的用户名）：

```powershell
.\LiteMonitor.exe --diag
```

```text
（在此粘贴 --diag 完整输出 / Paste full --diag output here）

```

## 环境信息 / Environment
- **Windows 版本与 Build**（运行 `winver` 查看，如 Windows 11 23H2 Build 22631.xxxx）：
- **CPU 型号**（如 Intel Core i5-12500H / AMD Ryzen 7 7840HS）：
- **GPU 型号**（显卡管理器或任务管理器中的准确名称，如 NVIDIA RTX 4060 Laptop + Intel Iris Xe）：
- **运行权限**：非管理员双击 / 管理员运行 / 通过 `LiteMonitor_Universal_Autostart` 计划任务自启：
- **PawnIO 状态**：未安装 / 已安装（版本号与来源 URL：官方 PawnIO_setup 或其他）：

## 补充信息 / Additional Context
- 是否同时运行其他硬件监控工具（如 HWiNFO、AIDA64、微星 Afterburner、主板厂软件）：
- 若涉及反作弊游戏环境，请说明游戏与反作弊类型（仅反馈事实，账号处罚责任见 `DISCLAIMER.md`）：
