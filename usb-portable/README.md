# GoOS Portable (Non-Bootable USB)

This is a **portable** GoOS software package for a USB drive. It does **not** boot and does **not** install anything.

## Contents

- `GoOS-Portable/` — copy this folder to your USB
  - `GoOS-Portable.bat` — Windows launcher
  - `GoOS-Portable.sh` — Linux launcher
  - `goos/launcher.py` — GoOS Portable launcher (Python/Tkinter)
  - `goos/config.json` — default config
  - `data/` — portable data (created/used at runtime)

## Setup

Windows:
```powershell
.\setup-usb.ps1 -DriveLetter E
```

Linux:
```bash
./setup-usb.sh /media/$USER/YOUR_USB
```

## Run

Open the USB and run `GoOS-Portable.bat` (Windows) or `GoOS-Portable.sh` (Linux).

## Requirements

- Windows 10/11 or Linux
- Python 3.10+ (Tkinter included) for the full GUI launcher
- If Python is missing, the launcher scripts show instructions and open the folder.

## What it does

- Portable GoOS-branded launcher UI
- Manages a game library (add .exe/.lnk/.desktop/steam shortcuts)
- Stores settings and library on the USB (`data/`)
- Launches games via configured commands (Steam, Wine, GoTon, or custom)
- Exposes GoTon settings (DXVK/VKD3D/esync/fsync/mangohud/gamescope)
- Shows system info and quick links
