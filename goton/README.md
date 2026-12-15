# GoTon 1.0.5 (GoSo Softwares)

**GoTon** is a Proton-compatible Windows game compatibility layer by **GoSo Softwares**, designed for GoOS and generic Linux systems. It follows the same architectural model as Valve's Proton (Wine + DXVK + VKD3D-Proton + media/runtime components) and integrates with Steam as a custom compatibility tool.

## Version

- GoTon: **1.0.5**
- Target parity architecture: Proton 11.0.3-style component stack

## Components

- **Wine** (Proton-compatible build) — Windows API/runtime
- **DXVK** — Direct3D 9/10/11 over Vulkan
- **VKD3D-Proton** — Direct3D 12 over Vulkan
- **DXVK-NVAPI** (optional) — NVIDIA extensions
- **GStreamer/FAudio** — media playback
- **GoTon launcher** — prefix management, env setup, game launching

## Directory layout

```
goton/
├── VERSION
├── README.md
├── build/
│   ├── build.sh          # Build orchestrator (docker/native)
│   ├── Dockerfile        # Reproducible build environment
│   └── docker-compose.yml
├── src/
│   ├── goton             # Main launcher (Proton-style)
│   ├── goton-env.sh      # Environment defaults
│   ├── compatibilitytool.vdf
│   └── config/
│       └── goton.conf    # Default config
├── patches/              # Wine/DXVK patches (placeholders)
└── tools/
    └── make-dist.sh      # Assemble dist/ layout
```

## Build

```bash
./build/build.sh docker
```

Outputs `dist/` with a Steam-compatible tool layout:

```
dist/
  goton
  compatibilitytool.vdf
  toolmanifest.vdf
  version
  bin/
  lib64/wine/
  share/dxvk/
  share/vkd3d-proton/
```

## Install (Steam)

```bash
mkdir -p ~/.steam/steam/compatibilitytools.d/GoTon-1.0.5
cp -r dist/* ~/.steam/steam/compatibilitytools.d/GoTon-1.0.5/
```
Restart Steam and select **GoTon 1.0.5** in a game's Compatibility settings.

## Usage (direct)

```bash
# Run a Windows exe
./dist/goton run /path/to/game.exe

# Create/use a prefix
GOTON_PREFIX="$HOME/.local/share/goton/pfx" ./dist/goton run game.exe

# Wait for prefix initialization
./dist/goton run wineboot -u
```

## Environment variables

| Variable | Default | Description |
|---|---|---|
| `GOTON_PREFIX` | `$HOME/.local/share/goton/pfx-default` | Wine prefix path |
| `GOTON_LOG` | `0` | Enable debug logging (`1`) |
| `GOTON_LOG_DIR` | `$HOME/.local/share/goton/logs` | Log directory |
| `GOTON_USE_DXVK` | `1` | Enable DXVK |
| `GOTON_USE_VKD3D` | `1` | Enable VKD3D-Proton |
| `GOTON_ESYNC` | `1` | Enable esync |
| `GOTON_FSYNC` | `1` | Enable fsync |
| `GOTON_GAMESCOPE` | `0` | Wrap with gamescope |
| `GOTON_MANGOHUD` | `0` | Wrap with MangoHUD |

## License

GoTon launcher scripts are MIT-licensed by GoSo Softwares. Bundled third-party components retain their upstream licenses (Wine LGPL-2.1+, DXVK Zlib, VKD3D-Proton LGPL-2.1+).
