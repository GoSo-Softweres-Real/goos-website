# Build Guide

## Prerequisites

| Target | Host | Tools |
|---|---|---|
| GoTon (Linux) | Linux or WSL2 | Docker (recommended) or gcc/make/meson/wine build deps |
| GoOS ISO | Arch Linux (or Docker on Linux) | Docker, or `archiso` |
| GoOS Portable USB | Windows or Linux | Python 3.10+ (for launcher dev), PowerShell/Bash |
| GoTon Android APK | Windows/Linux/macOS | Docker (recommended) OR JDK 17 + Android SDK/NDK + Gradle |

## GoTon

```bash
cd goton
# Docker build (recommended)
./build/build.sh docker

# Native build (Linux host with dependencies)
./build/build.sh native
```

Output: `goton/dist/` (a Steam-compatible compatibility tool directory).

Install into Steam:
```bash
mkdir -p ~/.steam/steam/compatibilitytools.d/GoTon-1.0.5
cp -r goton/dist/* ~/.steam/steam/compatibilitytools.d/GoTon-1.0.5/
```

## GoOS ISO

```bash
cd os
./build.sh docker
```

Output: `os/out/GoOS-*.iso`

Native (Arch Linux):
```bash
sudo pacman -S archiso
cd os
sudo ./build.sh native
```

## GoOS Portable USB (non-bootable)

This does **not** create a bootable USB. It copies the portable launcher onto an existing USB.

Windows:
```powershell
cd usb-portable
.\setup-usb.ps1 -DriveLetter E
```

Linux:
```bash
cd usb-portable
./setup-usb.sh /media/$USER/YOUR_USB
```

## GoTon Android APK

Docker (recommended):
```bash
cd android/GoTonBuilder
./build-apk.sh docker
```

Native (JDK 17 + Android SDK installed):
```bash
cd android/GoTonBuilder
./gradlew assembleDebug
```

Output: `app/build/outputs/apk/debug/app-debug.apk`

Install on device (Android 12-16, arm64):
```bash
adb install -r app/build/outputs/apk/debug/app-debug.apk
```
