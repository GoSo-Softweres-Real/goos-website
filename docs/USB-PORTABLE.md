# GoOS Portable USB (Non-Bootable)

GoOS Portable is a **portable software package** you place on a regular USB drive. It does **not** boot your computer and does **not** modify partitions.

## What it is

- A folder (`GoOS-Portable/`) you can copy to any USB (FAT32/exFAT/NTFS).
- A launcher you run from the host OS:
  - Windows: `GoOS-Portable.bat`
  - Linux: `GoOS-Portable.sh`
- A portable GoOS UI for managing your game library, GoTon settings, and launching games using the host's installed tools (Steam, Wine, GoTon).
- Portable data storage on the USB (`data/`) for configs, profiles, and metadata.

## What it is NOT

- Not a bootable live USB.
- Not an OS installer.
- Not a replacement for Windows/Linux.

## How to install to a USB

### Windows
1. Insert a USB drive (note its drive letter, e.g. `E:`).
2. Run:
   ```powershell
   cd usb-portable
   .\setup-usb.ps1 -DriveLetter E
   ```
3. Eject the USB safely.

### Linux
1. Insert and mount a USB drive.
2. Run:
   ```bash
   cd usb-portable
   ./setup-usb.sh /media/$USER/YOUR_USB
   ```
3. Unmount the USB.

## How to use

1. Plug the USB into any PC.
2. Open the `GoOS-Portable` folder.
3. Run `GoOS-Portable.bat` (Windows) or `GoOS-Portable.sh` (Linux).
4. Use the launcher to configure GoTon paths, scan games, and launch.

## Requirements on host PC

- Windows 10/11 or a modern Linux distro.
- Python 3.10+ recommended (the launcher falls back to a basic mode if unavailable).
- For Windows game launching: Steam + GoTon/Proton (Linux) or a compatible Wine/Proton setup.

## Portable data

All GoOS Portable state is stored under `GoOS-Portable/data/` on the USB:
- `config.json` — launcher settings
- `library.json` — game library metadata
- `profiles/` — per-game profiles
- `logs/` — launcher logs

You can move the folder between USB drives by copying it.
