# GoOS (Linux Gaming OS)

GoOS is an Arch Linux-based gaming operating system by **GoSo Softwares**, inspired by SteamOS.

## Features

- **Gamescope session** (console-like gaming mode) as default
- **KDE Plasma desktop mode** for general use
- **Steam, Lutris, Heroic** launchers
- **GoTon** compatibility layer (GoSo Softwares) preconfigured
- **MangoHUD, GameMode, Gamescope** performance stack
- **PipeWire** audio, **NetworkManager** networking, Bluetooth
- **Vulkan drivers**: Mesa (RADV), Intel ANV, Vulkan ICDs
- **Flatpak** support with Flathub
- **Controller-first UX** (Steam Input / gamepad support)

## Build

### Docker (recommended, Linux host)
```bash
./build.sh docker
```

### Native (Arch Linux host)
```bash
sudo pacman -S archiso
sudo ./build.sh native
```

Output ISO: `os/out/`

## Profile

The `profile/` directory is an archiso-compatible profile. You can customize packages in `profile/packages.x86_64` and overlay files in `profile/airootfs/`.

## Default accounts (live ISO)

- User: `goos` (password: `goos`) — autologin to gamescope session
- User: `root` (password: `goos`)

Change passwords after install.
