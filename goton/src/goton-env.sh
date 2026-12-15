#!/usr/bin/env bash
# GoTon default environment (sourced by the goton launcher)
# GoSo Softwares - GoTon 1.0.5

export GOTON_VERSION="${GOTON_VERSION:-1.0.5}"
export GOTON_NAME="${GOTON_NAME:-GoTon}"

# Defaults (can be overridden by user environment or config)
export GOTON_USE_DXVK="${GOTON_USE_DXVK:-1}"
export GOTON_USE_VKD3D="${GOTON_USE_VKD3D:-1}"
export GOTON_ESYNC="${GOTON_ESYNC:-1}"
export GOTON_FSYNC="${GOTON_FSYNC:-1}"
export GOTON_GAMESCOPE="${GOTON_GAMESCOPE:-0}"
export GOTON_MANGOHUD="${GOTON_MANGOHUD:-0}"
export GOTON_LOG="${GOTON_LOG:-0}"

# Media/runtime tweaks
export GST_PLUGIN_SYSTEM_PATH_1_0="${GST_PLUGIN_SYSTEM_PATH_1_0:-}"
export WINEDLLOVERRIDES="${WINEDLLOVERRIDES:-}"
