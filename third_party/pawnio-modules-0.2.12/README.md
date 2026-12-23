# Third-Party Source Mirror: `namazso/PawnIO.Modules` (`0.2.12`)

This directory contains **unmodified, verbatim source files** from the official
[`namazso/PawnIO.Modules`](https://github.com/namazso/PawnIO.Modules) repository,
archived in this repository to satisfy **LGPL-2.1-or-later** corresponding source
availability requirements and to provide reproducible offline provenance.

## Provenance / 来源

- **Upstream repository**: https://github.com/namazso/PawnIO.Modules
- **Release tag**: `0.2.12`
- **Immutable commit SHA**: `40a95f0c812b09f78e05b2d5aa4614cbcef67b0a`
- **License (SPDX)**: `LGPL-2.1-or-later` (full license text in `COPYING` in this directory, identical to `licenses/LGPL-2.1.txt`)
- **Copyright holder**: namazso and contributors (`admin@namazso.eu`)

## Included files and SHA256 checksums

All files below were fetched directly from the immutable Git commit raw URLs on
`raw.githubusercontent.com/namazso/PawnIO.Modules/40a95f0c812b09f78e05b2d5aa4614cbcef67b0a/...`
and were **not modified in any way**.

| Local path | Upstream path | Bytes | SHA256 |
| --- | --- | ---: | --- |
| `AMDFamily17.p` | `AMDFamily17.p` | 8,004 | `8A1808A2E51E184F96D17362991AE900C65A1A23135A68C256EC6759E8297BB9` |
| `IntelMSR.p` | `IntelMSR.p` | 5,628 | `F5722BB30D83219430FECCD92BCE92CBC6F0A0E3E04C47D536D7F9246A0A4C64` |
| `include/pawnio.inc` | `include/pawnio.inc` | 1,765 | `0809F5964D7707272398B212879078F62E08BC579A3DEF0283A1A059CF9E72A4` |
| `COPYING` | `COPYING` (from upstream release `0.2.12` zip) | 26,530 | `DC626520DCD53A22F727AF3EE42C770E56C97A64FE3ADB063799D8AB032FE551` |

> Note: `AMDFamily17.p` and `IntelMSR.p` both reference `#include <pawnio.inc>`;
> upstream resolves this from the repository's `include/` directory (placed here
> as `include/pawnio.inc`). `COPYING` is byte-identical to the `COPYING` file inside
> the official release archive `release_0_2_12.zip`.

## How these relate to the `.bin` files in `assets/`

- `assets/IntelMSR.bin` and `assets/AMDFamily17.bin` are the **unmodified prebuilt binaries**
  from the official GitHub Release `0.2.12` archive (`release_0_2_12.zip`):
  - `IntelMSR.bin`: `30A5A302283DE1E080DFEE99E686ECA91D7E53E911095CB91A320FB961F1CE12`
  - `AMDFamily17.bin`: `DAE74615761B78BDF064DFB3E136252DDCC6FC727D88F14738D0E5800D427A91`
- These are Pawn bytecode modules executed inside the PawnIO kernel driver — **not**
  native Windows DLLs and **not** compiled by this project's C# build (`build.bat` only embeds
  them as managed resources into `LiteMonitor.exe`).

## Building from source yourself (optional)

To compile `.p` sources to `.bin` yourself, install the official PawnIO AMX Pawn
compiler toolchain per the upstream `PawnIO.Modules` README instructions
(upstream `README.md` at commit `40a95f0c812b09f78e05b2d5aa4614cbcef67b0a`), passing
`-i include` so `<pawnio.inc>` is resolved, then copy your compiled `.bin` into
`assets/` and rebuild LiteMonitor with `build.bat`.
