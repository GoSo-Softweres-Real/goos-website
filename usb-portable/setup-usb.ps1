param(
  [Parameter(Mandatory=$true)]
  [string]$DriveLetter
)

$ErrorActionPreference = 'Stop'
$Root = $PSScriptRoot
$src = Join-Path $Root 'GoOS-Portable'

$dl = $DriveLetter.TrimEnd(':')
$targetRoot = "${dl}:\"
if (-not (Test-Path $targetRoot)) {
  throw "Drive $targetRoot not found. Insert a USB and provide the correct drive letter."
}

$dest = Join-Path $targetRoot 'GoOS-Portable'
Write-Host "[GoOS Portable] Copying to $dest ..."

if (Test-Path $dest) {
  Write-Host "[GoOS Portable] Existing GoOS-Portable found on USB. Updating files (data/ will be preserved)..."
  # Copy everything except data
  Get-ChildItem -Force $src | Where-Object { $_.Name -ne 'data' } | ForEach-Object {
    Copy-Item -Recurse -Force $_.FullName (Join-Path $dest $_.Name)
  }
  if (-not (Test-Path (Join-Path $dest 'data'))) {
    New-Item -ItemType Directory -Force -Path (Join-Path $dest 'data') | Out-Null
  }
} else {
  Copy-Item -Recurse -Force $src $dest
}

# Ensure data dir exists
New-Item -ItemType Directory -Force -Path (Join-Path $dest 'data'),(Join-Path $dest 'data\logs'),(Join-Path $dest 'data\profiles') | Out-Null

Write-Host ""
Write-Host "[GoOS Portable] Done."
Write-Host "USB: $dest"
Write-Host "Run: $dest\GoOS-Portable.bat (Windows) or GoOS-Portable.sh (Linux)"
Write-Host "NOTE: This is a portable (non-bootable) package. It does not modify boot sectors."
