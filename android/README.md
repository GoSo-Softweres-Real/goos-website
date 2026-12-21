# GoOS Android (GoOS App + Smart Watch + Smart Clock)

This folder contains Android projects by GoSo Softwares:

- `goos/` — **GoOS Android app** (same GoOS dashboard experience as the Windows exe: store/games/apps/Stripe link)
- `watch/` — **GoOS Smart Watch** (Wear OS style watch clock app)
- `clock/` — **GoOS Smart Clock** (Android clock app)

## Build

Open this folder in Android Studio, or build with Gradle:

```bash
gradle :goos:assembleDebug
gradle :watch:assembleDebug
gradle :clock:assembleDebug
```

Requires Android SDK / JDK 17.
