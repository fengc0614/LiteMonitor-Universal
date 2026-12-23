# Changelog

All notable changes to LiteMonitor Universal are documented in this file.

## [1.0.0-universal] - 2026-12-23

### Added
- **Multi-vendor CPU routing** (`CpuRouter` / `CpuSensorRouter`): automatic vendor & family detection from registry `CentralProcessor` (with `PROCESSOR_IDENTIFIER` fallback).
  - Intel CPUs route to `IntelMSR.bin` with unchanged register offsets, TjMax and RAPL formulas.
  - AMD Ryzen Family `17h` / `19h` / `1Ah` (`0x17`–`0x1A`) route to official PawnIO module `AMDFamily17.bin` (`ioctl_read_smn` + `ioctl_read_msr`).
- **AMD thermal decoding** per Linux `k10temp.c` and AMD PPR conventions:
  - SMN temperature register `0x00059800`, `CUR_TEMP = raw >> 21` in 0.125 °C steps.
  - `-49 °C` offset handling for `RANGE_SEL` (bit 19) or `TJ_SEL` bits `[17:16] == 3` (applied once).
  - `Tctl` -> `Tdie` SKU offset table for early Family 17h SKUs (e.g., 1600X/1700X/1800X 20 °C, 2700X 10 °C, Threadripper 19xx/29xx 27 °C); Zen 2/3/4/5 have zero offset.
  - Fault guards for `0x0` / `0xFFFFFFFF` and plausible physical bounds `[-50, 125] °C`.
- **AMD RAPL package power** via `MSR 0xC0010299` (energy unit `1 / 2^ESU` Joules from bits `[12:8]`) and `MSR 0xC001029B` (32-bit package energy counter):
  - Exact modulo-2^32 wrap delta (`unchecked(currRaw - prevRaw)`).
  - Guards on minimum time delta (`>= 0.05 s`) and plausible power range (`0..600 W`).
- **Multi-vendor GPU support** (`GpuSensorHub`):
  - NVIDIA discrete GPUs: `nvml.dll` full metrics (utilization, VRAM, temperature, power) when available.
  - Native fallback for AMD / Intel / NVIDIA when NVML is unavailable: built-in Windows `dxgi.dll` (`CreateDXGIFactory1` + `EnumAdapters1` + `GetDesc1`) + `pdh.dll` (`PdhAddEnglishCounterW` using locale-independent English counter names on `\GPU Engine(*)\Utilization Percentage` and `\GPU Adapter Memory(*)\Dedicated Usage`).
  - Discrete-first policy: non-software discrete GPUs (NVIDIA -> AMD -> Intel) always outrank integrated GPUs; iGPU never masks a dGPU. If NVML fails for NVIDIA, it falls back to PDH on that discrete GPU rather than falling back to the iGPU.
  - WDDM shadow LUID disambiguation: prefers DXGI LUIDs observed active in PDH engine/memory counters.
- **Headless `--diag` command-line diagnostic**:
  - Intercepted before `AppConfig`, DPI calls, mutexes, WinForms forms or `NotifyIcon` creation.
  - Reports OS/build/DPI, CPU vendor/family/route/backend, PawnIO install & version, NVML/DXGI/PDH status, and measured values or `--` with degradation reason.
  - Exits with code `0`.
- **Zero-framework automated test suite** (`tests/UnitTests.cs` + `tests/Run-Tests.ps1`):
  - 9 test groups, 223 assertions covering CPU routing, AMD decode edge cases, RAPL wrap, mock sensor degradation, GPU priority matrix, PDH parsing, x64 struct ABI layout, embedded module SHA256, and real `--diag` subprocess execution while both self-use and universal mutexes are held.
- **Safe, isolated autostart scripts** (`scripts/Install-Autostart.ps1`, `scripts/Uninstall-Autostart.ps1`):
  - Dedicated task name `LiteMonitor_Universal_Autostart` and dedicated mutex `Local\LiteMonitor_Universal_SingleInstance_Mutex` so multiple LiteMonitor distributions do not collide.

### Preserved
- Original glass UI and interaction behavior: orthogonal fullscreen hiding with asymmetric debounce, tray single-click wake (`IsWidgetFrontmost` + 250 ms debounce), PerMonitorV2 DPI, `262×258` Card / `248×38` Pill layout, Dark/Light acrylic-like static desktop snapshot backdrop, keyboard shortcuts, and full timer/GDI/handle disposal on exit.
