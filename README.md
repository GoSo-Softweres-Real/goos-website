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


## Repository layout

```
GoOS/
├── windows/             # GoOS 1™ Windows console app
├── website/             # GoOS 1™ website
├── android/             # GoOS Phone Link Android app
├── api/                 # Update/store manifests
├── cloudflare/          # GoSo Pay / store worker
├── docs/                # Documentation
└── os-editions/         # GoOS 1™ OS editions
```

## License

© GoSo Softwere's Copyright. GoOS 1™ and GoSo Softwere's are trademarks/copyright of GoSo Softwere's. See component directories for license details. GoOS scripts/configs are provided under the MIT license unless noted otherwise.
