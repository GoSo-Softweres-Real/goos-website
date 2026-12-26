# GoOS 1™ — Laptop OS & OS Editions

**GoOS 1™** is the portable Windows laptop OS and gaming dashboard by **GoSo Softwere's Inc.** (Project Go1). Run `GoOS.exe` from a USB drive or folder — no bootable USB required. Your data stays on your drive.

Build **26G03** · © 2026 GoSo Softwere's Inc. GoOS 1™, GoOS, GoSo, GoSo Softwere's, GoSo Store, GoGaming, GoSo Pay, PlayForge and related names/logos are trademarks/copyright of GoSo Softwere's Inc.

## Downloads

| Product | Release | Asset |
|---|---|---|
| **GoOS 1™ Laptop OS** (main GoOS.exe) | `26G03` | [GoOS.exe](https://github.com/GoSo-Softweres-Real/goos-website/releases/download/26G03/GoOS.exe) |
| **PlayForge 1.0.0** — first game preinstalled on GoOS | [PlayForge v1.0.0](https://github.com/GoSo-Softweres-Real/PlayForge/releases/tag/v1.0.0) | [PlayForge-1.0.0.exe](https://github.com/GoSo-Softweres-Real/PlayForge/releases/download/v1.0.0/PlayForge-1.0.0.exe) · [Play in browser](https://goso-softweres-real.github.io/PlayForge/) |
| **GoWatchOS 1** | `GoWatchOS-1.0.0` | [GoWatchOS.exe](https://github.com/GoSo-Softweres-Real/goos-website/releases/download/GoWatchOS-1.0.0/GoWatchOS.exe) |
| **GoOS OS Editions** (Smart Clock, TV, Phone, PC, Console, Tablet) | `GoOS-Editions-1.0.0` | [Release](https://github.com/GoSo-Softweres-Real/goos-website/releases/tag/GoOS-Editions-1.0.0) |
| **GoOS 1 Android APK** (26G03, release-signed) | `26G03` | [GoOS-1-Trademark.apk](https://github.com/GoSo-Softweres-Real/goos-website/releases/download/26G03/GoOS-1-Trademark.apk) |
| **GoTvOS APK** (26G03, release-signed) | `26G03` / `GoTvOS-1.0.0` | [GoTvOS.apk](https://github.com/GoSo-Softweres-Real/goos-website/releases/download/26G03/GoTvOS.apk) |
| **GoOS ISO** | `26G03` | [GoOS-26G03.iso](https://github.com/GoSo-Softweres-Real/goos-website/releases/download/26G03/GoOS-26G03.iso) · [SHA-256 / build info](https://github.com/GoSo-Softweres-Real/goos-website/releases/download/26G03/SHA256SUMS-26G03.txt) |

## GoOS 1™ System Center 26G03
Unified across every `.exe`, `.iso` and `.apk`: Family Settings, Parental Controls, Remote Desktop, Virtual Machines, Updates & Recovery, Safe Mode, Task Manager, Startup App Management, Driver & Device Management, Developer Mode, System Restore, Diagnostics and OEM Customization. Themes: Light Blue, Dark Blue, Light Purple, Dark Purple, Mixed Starfield. Real GoSo Pay (Stripe), A$5.60 AUD OS redeem, 3000 apps + 3000 games, PlayForge preinstalled first game.

## Websites & Hub

- **Website:** https://goso-softweres-real.github.io/goos-website/
- **GoOS Hub** (all OS editions, APKs, support & end of support, screenshots, AI icons, GoSo Store push, buy or redeem every OS for **A$5.60 AUD** via Stripe): https://goso-softweres-real.github.io/goos-website/hub/
- **Release & Support Center:** https://goso-softweres-real.github.io/goos-website/release-support-center.html
- **Releases:** https://github.com/GoSo-Softweres-Real/goos-website/releases
- **GoSo-Android:** https://github.com/GoSo-Softweres-Real/GoSo-Android
- **PlayForge:** https://github.com/GoSo-Softweres-Real/PlayForge

## PlayForge — preinstalled first game

PlayForge is the first preinstalled game on GoOS devices. `GoOS.exe` automatically installs `games/PlayForge.exe` from the official PlayForge release on first run, and the PlayForge tile opens inside the iframe app frame in GoOS and every GoOS OS edition.

## Features

- **Iframe app frames** — apps, games and web links open inside a GoOS iframe on every edition.
- **Space themes** — Light Blue, Dark Blue, Light Purple and Dark Purple, mixed into a starry space background by default.
- **GoSo Store & GoSo Pay** — submit/browse apps and games; Stripe Checkout for store items, donations and OS licenses.
- **GoSo Rewards, Link To GoOS, real Wi‑Fi/Bluetooth/battery APIs** — no fake demo data or hardcoded defaults.
- **OS editions** — GoOS 1™ Laptop OS, GoWatchOS, Smart Clock OS, TV OS, Phone OS, PC OS, Gaming Console OS and Tablet OS.

## Repository layout

```
windows/GoOSConsoleApp/   # GoOS 1™ Laptop OS (GoOS.exe)
windows/GoWatchOSApp/     # GoWatchOS 1 (GoWatchOS.exe)
windows/editions/         # Six GoOS OS edition shells
website/                  # Main site + GoOS Hub assets
hub/                      # GoOS Hub pages
cloudflare/payments-worker/ # GoSo Pay / Stripe / GoOS license worker (goso-pay)
dist/                     # Built executables
support-status.json       # Live support status
```

## Support

Open an issue: https://github.com/GoSo-Softweres-Real/goos-website/issues · Contact: rhyscotton@outlook.com

## License

MIT License applies to GoOS open-source scripts/configs where noted. Third-party components remain under their respective licenses. © 2026 GoSo Softwere's Inc.
