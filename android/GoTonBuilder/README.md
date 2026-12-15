# GoTon Builder / GoTon Android (GoSo Softwares)

This folder contains an Android app project for **GoTon 1.0.5** (GoSo Softwares), a Proton-style compatibility runtime manager for Android 12–16.

## What this app is

- An Android launcher/manager app for GoTon runtime environments.
- Lets you configure GoTon settings (DXVK, VKD3D, ESYNC/FSYNC, GPU driver, box64/Wine runtime profile).
- Manages a game library and launch profiles.
- Designed to integrate with a GoTon Android runtime bundle (Wine + box64 + DXVK + VKD3D-Proton) placed in app storage.

> **Note:** Running Windows games on Android requires the GoTon runtime bundle (arm64) and compatible device drivers. This project provides the APK/app shell, build pipeline, and runtime integration points.

## Target

- Min SDK: 31 (Android 12)
- Target SDK: 35 (Android 15/16 compatible target)
- ABI: arm64-v8a (primary)

## Build (Docker, recommended)

```bash
./build-apk.sh docker
```

Windows PowerShell:
```powershell
.\build-apk.ps1 -Mode docker
```

Output:
`app/build/outputs/apk/debug/app-debug.apk`

## Build (local)

Requires JDK 17 and Android SDK (platform 35, build-tools 35.0.0).

```bash
./gradlew assembleDebug
```

## Install

```bash
adb install -r app/build/outputs/apk/debug/app-debug.apk
```

## Project structure

```
GoTonBuilder/
  app/src/main/java/com/goso/goton/   # App source
  app/src/main/res/                   # UI resources
  app/src/main/AndroidManifest.xml
  Dockerfile.build                    # Dockerized Android build
  build-apk.sh / build-apk.ps1        # Build scripts
```
