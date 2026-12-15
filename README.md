# GoOS

**GoOS** is a Linux-based gaming operating system inspired by SteamOS, built by **GoSo Softwares**. This repository contains the full GoOS project:

- **`os/`** — GoOS Linux distribution build system (Arch Linux-based, gaming-focused)
- **`goton/`** — **GoTon 1.0.5**, a Proton-compatible Windows game compatibility layer by GoSo Softwares (inspired by Valve's Proton 11.0.3 architecture)
- **`usb-portable/`** — **GoOS Portable**, a non-bootable portable USB software package (runs on an existing Windows or Linux host, no reboot required)
- **`android/`** — **GoTon Builder for Android**, an Android app project (APK) that packages/builds the GoTon runtime for playing supported Windows games on Android 12–16 (via Wine/box64-style runtime integration)

> **Status note:** This repo provides a complete, buildable project scaffold with working scripts, configs, Docker build pipelines, and source code. Building a full OS image or compatibility layer requires the listed host tools (Docker, Linux build host for ISO, Android SDK/Gradle for APK).

## Project goals

- **Gaming-first Linux OS** with a console-like session (gamescope), desktop mode, Steam/Heroic/Lutris support, MangoHUD, GameMode, and controller-friendly UX.
- **GoTon** compatibility layer (Wine + DXVK + VKD3D-Proton + media frameworks) with a Proton-like `goton` launcher and `compatibilitytool.vdf` layout.
- **Portable USB mode** that carries your GoOS environment, games library metadata, and launcher on any USB stick — no booting, no install, just plug and run.
- **Android target** for GoTon runtime delivery on Android 12–16 (arm64), built as an APK.

## Quick start

### GoTon (already assembled dist included)
A ready-to-use GoTon dist is included at `goton/dist/` (and packaged as `goton/GoTon-1.0.5-linux-dist.zip`).

To rebuild:
```bash
cd goton
./build/build.sh docker
```
Windows:
```powershell
cd goton
.\build\build.ps1 -Mode docker
```

### Build GoOS ISO (Linux host with Docker / Archiso)
```bash
cd os
./build.sh docker
```
Or trigger the GitHub Actions workflow: `.github/workflows/build-goos-iso.yml`.

### Prepare a portable GoOS USB (non-bootable)
A ready-to-copy package is included at `usb-portable/GoOS-Portable/` (also zipped as `usb-portable/GoOS-Portable-USB.zip`).

**Windows (PowerShell):**
```powershell
cd usb-portable
.\setup-usb.ps1 -DriveLetter E
```
**Linux:**
```bash
cd usb-portable
./setup-usb.sh /media/$USER/USB
```
Then run `GoOS-Portable/GoOS-Portable.bat` (Windows) or `GoOS-Portable/GoOS-Portable.sh` (Linux) directly from the USB.

### Build the GoTon Android APK
Local (Docker):
```bash
cd android/GoTonBuilder
./build-apk.sh docker
```
Windows:
```powershell
cd android\GoTonBuilder
.\build-apk.ps1 -Mode docker
```
CI (recommended if you don't have Android SDK/Docker locally): push this repo to GitHub and run the **Build GoTon Android APK** workflow (`.github/workflows/build-android-apk.yml`). The APK artifact will be downloadable from the workflow run.

Output (local): `android/GoTonBuilder/app/build/outputs/apk/debug/app-debug.apk`.

## Repository layout

```
GoOS/
├── os/                  # GoOS Linux distro (Arch-based) build system
├── goton/               # GoTon 1.0.5 compatibility layer (GoSo Softwares)
├── usb-portable/        # Portable non-bootable USB launcher/environment
├── android/             # GoTon Builder Android app (APK project)
└── docs/                # Architecture and build documentation
```

## GoTon vs Proton (at a glance)

| Feature | Proton 11.0.3 (Valve) | GoTon 1.0.5 (GoSo Softwares) |
|---|---|---|
| Base | Wine | Wine (custom builds) |
| Direct3D 9-11 | DXVK | DXVK |
| Direct3D 12 | VKD3D-Proton | VKD3D-Proton |
| Launcher | `proton` script | `goton` script |
| Steam integration | compatibilitytool.vdf | compatibilitytool.vdf (GoTon) |
| Branding | Valve | GoSo Softwares |
| Android runtime | - | GoTon Android runtime (arm64) |

## License

See component directories for license details. GoTon components inherit upstream licenses (Wine: LGPL, DXVK: Zlib, VKD3D-Proton: LGPL). GoOS scripts/configs are provided under the MIT license unless noted otherwise.
