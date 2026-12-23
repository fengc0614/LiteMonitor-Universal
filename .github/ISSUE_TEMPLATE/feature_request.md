---
name: Feature Request / 功能建议
about: 提出轻量化的新硬件支持或交互改进建议 / Suggest a lightweight feature or hardware support
title: "[Feature] "
labels: enhancement
---

## 想解决的问题 / Use Case
<!-- 清楚说明当前遇到的不便或缺失的硬件支持，而不仅仅是你想要什么功能 -->

## 建议的方案 / Proposed Solution
<!-- 描述你希望的轻量实现方式 -->

## 技术可行性依据（硬件适配类建议必填）
- 若建议支持新 CPU/GPU 指标或寄存器：请提供**官方文档、PawnIO.Modules 源码行链接、Linux 内核 `hwmon` 源码链接**或已知稳定的 Windows 原生 API 名称。
- 如果涉及驱动层读取，说明该接口是否已包含在 PawnIO 官方模块中（本项目**不引入**重型第三方监控库或 WinRing0）。

## 兼容性影响评估
- 是否会改变现有卡片 `262×258` / 胶囊 `248×38` 尺寸或默认交互？
- 是否会增加内存/CPU 常驻开销或引入外部依赖？（项目目标是保持轻量与零第三方库）

## 备选方案 / Alternatives Considered
<!-- 你考虑过的其他方式 -->
