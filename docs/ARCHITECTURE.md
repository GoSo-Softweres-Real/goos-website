# GoOS Architecture

## Overview

GoOS is a gaming-focused Linux distribution with three user-facing delivery modes:

1. **GoOS (installed/ISO)** — a full Linux OS image.
2. **GoOS Portable (USB, non-bootable)** — a portable userspace launcher and environment that runs on a host OS without rebooting.
3. **GoTon on Android** — a GoTon runtime packaged as an Android app for Android 12–16.

## 1. GoOS Linux OS (`os/`)

GoOS is built from an Arch Linux base using a reproducible profile + Docker build.

### Layers
- **Base OS:** Arch Linux packages, linux-zen kernel, Mesa/Vulkan drivers (RADV/ANV), firmware.
- **Gaming stack:** gamescope (session compositor), MangoHUD, GameMode, Steam, Lutris, Heroic launcher, Wine/GoTon, ProtonUp-Qt.
- **Graphics:** Xorg + Wayland, gamescope-session, PipeWire audio.
- **UX:** GoOS Session (gamescope) as default, Plasma/KDE desktop mode as fallback.
- **System services:** NetworkManager, bluetooth, power-profiles/auto-cpufreq, gamemode daemon, sshd (optional).

### Build
- `os/build.sh` builds an ISO inside Docker (or natively on Arch with `archiso`).
- `os/profile/` contains the archiso profile (packages, airootfs overlays, profiledef).
- `os/docker/Dockerfile` provides the build environment.

## 2. GoTon (`goton/`)

GoTon is a Proton-like compatibility tool by GoSo Softwares.

### Components (Proton 11.0.3-aligned architecture)
- **Wine/Proton-wine base** — Windows API compatibility.
- **DXVK** — D3D9/10/11 over Vulkan.
- **VKD3D-Proton** — D3D12 over Vulkan.
- **DXVK-NVAPI** — NVIDIA API support (optional).
- **FAudio/GStreamer** — media support.
- **`goton` launcher** — the user-facing script (like Proton's `proton`) that sets up prefixes, selects components, and launches games.

### Layout
```
goton/
  dist/
    bin/goton
    lib/wine/
    lib64/wine/
    share/dxvk/
    share/vkd3d-proton/
    compatibilitytool.vdf
    version
  build/
  src/
```

### Steam integration
Install to `~/.steam/steam/compatibilitytools.d/GoTon-1.0.5/` with a valid `compatibilitytool.vdf`.

## 3. GoOS Portable USB (`usb-portable/`)

A **non-bootable** portable package. The USB holds a self-contained folder that runs on the host OS:

- **Windows host:** `GoOS-Portable.bat` launches a Python/PySide6 (or bundled) portable launcher that provides the GoOS library UI, launches games via locally installed Steam/GoTon, and manages settings on the USB.
- **Linux host:** `GoOS-Portable.sh` does the same.
- **No boot, no partitioning required.** Works from any FAT32/exFAT/NTFS USB.
- Stores saves/settings/library metadata in `data/` on the USB.

This is intentionally portable software, not a live USB.

## 4. GoTon Android (`android/`)

An Android Gradle project that builds an APK (`com.goso.goton`). The app:

- Provides a GoOS/GoTon-branded game launcher UI.
- Manages a GoTon runtime environment (Wine/box64/FEX-style userland) inside app storage.
- Downloads/installs the GoTon runtime bundle (built via Docker).
- Launches Windows executables via the runtime on Android 12–16 (arm64-v8a).
- Exposes settings for DXVK, VKD3D, GPU driver (Turnip/Zink wrapper), controls, and display.

The APK is built with Gradle; a Dockerized build is provided for reproducibility.

## Security & safety

- No secrets are baked into images.
- Scripts avoid destructive disk operations unless explicitly pointed at a target USB path.
- Android app uses scoped storage and user-granted permissions only.
