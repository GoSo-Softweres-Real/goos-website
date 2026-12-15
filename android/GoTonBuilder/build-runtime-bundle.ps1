$ErrorActionPreference = 'Stop'
$Root = $PSScriptRoot
$Repo = Split-Path -Parent (Split-Path -Parent $Root)
$GotOnDist = Join-Path $Repo 'goton\dist'
$Out = Join-Path $Root 'runtime-bundle\goton-runtime-1.0.5'

Write-Host "[goton-runtime] Building GoTon Android runtime bundle"
New-Item -ItemType Directory -Force -Path "$Out\goton","$Out\wine","$Out\box64","$Out\dxvk","$Out\vkd3d","$Out\config" | Out-Null

if (Test-Path $GotOnDist) {
  Copy-Item -Recurse -Force (Join-Path $GotOnDist '*') (Join-Path $Out 'goton')
} else {
  Write-Host "[goton-runtime] WARNING: goton/dist not found. Run goton/build/build.ps1 first."
  Set-Content -Path (Join-Path $Out 'goton\version') -Value '1.0.5'
}

@'
{
  "name": "GoTon Android Runtime",
  "version": "1.0.5",
  "vendor": "GoSo Softwares",
  "arch": "arm64-v8a",
  "components": {
    "wine": "wine-android-arm64 (provide build)",
    "box64": "box64 (provide build)",
    "dxvk": "dxvk",
    "vkd3d": "vkd3d-proton"
  },
  "notes": "Copy this bundle to /sdcard/GoTon/runtime or the app's configured runtime path."
}
'@ | Set-Content -Path (Join-Path $Out 'config\runtime.json')

@'
GoTon Android Runtime Bundle 1.0.5 (GoSo Softwares)

Copy this folder to your Android device at:
  /sdcard/GoTon/runtime  (or the path configured in the GoTon app)

This bundle must include arm64 builds of:
- wine/    (Wine build for Android)
- box64/   (Box64 emulator)
- dxvk/    (DXVK DLLs/package)
- vkd3d/   (VKD3D-Proton DLLs/package)

The GoTon app (APK) manages settings and launches games using this runtime.
'@ | Set-Content -Path (Join-Path $Out 'README.txt')

Write-Host "[goton-runtime] Bundle created: $Out"
