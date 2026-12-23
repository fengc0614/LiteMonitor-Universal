<!-- 感谢贡献！提交前请完整勾选并填写以下内容。 -->

## 改动摘要 / Summary of Changes
<!-- 简要说明这个 PR 做了什么、为什么需要 -->

关联 Issue（如有）：Fixes #

## 改动类型 / Type of Change
- [ ] Bug 修复（不破坏现有功能的修复）
- [ ] 新硬件适配（Intel/AMD/NV/原生兜底）
- [ ] 文档 / 合规 / 治理文件更新
- [ ] 测试或 CI 脚本增强

## 硬件与寄存器依据（若涉及寄存器/解码公式修改必填）
<!-- 请提供官方 PPR、PawnIO.Modules 源码 commit 固定链接、Linux k10temp / msr-index.h 链接或 Intel SDM 章节。无权威出处的寄存器常量不会被合并。 -->

## 本地验证结果 / Verification Checklist
- [ ] 已在本地运行 `build.bat /nopause /warnaserror` 编译通过（`0 error / 0 warning`，C# 5 语法）
- [ ] 已运行 `powershell -NoProfile -ExecutionPolicy Bypass -File tests\Run-Tests.ps1` 并全组通过（未启动任何 GUI 窗口）
- [ ] 已运行 `.\build\LiteMonitor.exe --diag` 验证诊断模式退出码为 `0`
- [ ] 新增/修改的测试断言在未安装 PawnIO 的云端 Runner 上也能通过（未硬编码本机硬件特征）

## 隐私与轻量红线确认 / Privacy & Lightweight Compliance
- [ ] 未引入 `LibreHardwareMonitor` / `OpenHardwareMonitor` 等第三方硬件库或 WinRing0 等第三方驱动
- [ ] 提交内容不包含 `config.ini`、`build/`、`build_logs/`、`dist/` 或任何本地绝对路径、用户名、私人邮箱
- [ ] 未使用 `git add -f` 强行加入被 `.gitignore` 忽略的文件
- [ ] 未修改 `LICENSE` / `DISCLAIMER.md` 的免责核心条款（或已在 PR 中单独向维护者说明）

## 备注 / Notes for Reviewer
<!-- 需要维护者重点审阅的地方，或实机测试证据（脱敏 --diag 输出） -->
