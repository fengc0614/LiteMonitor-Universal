# Official PawnIO Module Provenance (`assets/*.bin`)

The `.bin` files in this directory are **unmodified byte-for-byte copies** from the official `namazso/PawnIO.Modules` **0.2.12** release archive.

- Upstream repository: https://github.com/namazso/PawnIO.Modules
- Release page: https://github.com/namazso/PawnIO.Modules/releases/tag/0.2.12
- Release archive URL: https://github.com/namazso/PawnIO.Modules/releases/download/0.2.12/release_0_2_12.zip
- Commit SHA for tag `0.2.12`: `40a95f0c812b09f78e05b2d5aa4614cbcef67b0a`
- Full tag source archive: https://github.com/namazso/PawnIO.Modules/archive/refs/tags/0.2.12.zip
- Module license: `SPDX-License-Identifier: LGPL-2.1-or-later` (see `../licenses/LGPL-2.1.txt`)

| File | Size (bytes) | SHA256 |
| --- | ---: | --- |
| `IntelMSR.bin` | 5452 | `30A5A302283DE1E080DFEE99E686ECA91D7E53E911095CB91A320FB961F1CE12` |
| `AMDFamily17.bin` | 10652 | `DAE74615761B78BDF064DFB3E136252DDCC6FC727D88F14738D0E5800D427A91` |

## Usage Notes

- `build.bat` embeds both files as manifest resources (`LiteMonitor.IntelMSR.bin`, `LiteMonitor.AMDFamily17.bin`) into the compiled executable so users only need a single `LiteMonitor.exe`.
- Runtime module loading is done via official PawnIO IOCTL calls (`IOCTL_PIO_LOAD_BINARY` and `IOCTL_PIO_EXECUTE_FN`) to the official PawnIO device (`\\?\GLOBALROOT\Device\PawnIO`); no third-party driver or DLL is bundled.
- To upgrade or replace modules with your own compiled build: replace the file in `assets/` with the exact same filename and re-run `build.bat`. LGPL-2.1 obligations are documented in `../THIRD_PARTY_NOTICES.md`.
