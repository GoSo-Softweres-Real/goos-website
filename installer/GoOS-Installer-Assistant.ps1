<# 
GoOS Installer Assistant (Windows)
Supports: Windows 10 / Windows 11 (64-bit) on newer supported PCs.
Unsupported: Windows 7, Windows 8, Windows 8.1 and older/unsupported Windows PCs.
#>
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$ErrorActionPreference = 'Stop'

function Write-Title($t){ Write-Host ""; Write-Host "=== $t ===" -ForegroundColor Cyan }
function Info($t){ Write-Host $t -ForegroundColor Gray }
function Good($t){ Write-Host $t -ForegroundColor Green }
function Warn($t){ Write-Host $t -ForegroundColor Yellow }
function Bad($t){ Write-Host $t -ForegroundColor Red }

Write-Host ""
Write-Host "  ____       ___  ____  " -ForegroundColor Magenta
Write-Host " / ___| ___ / _ \/ ___| " -ForegroundColor Magenta
Write-Host "| |  _ / _ \ | | \___ \ " -ForegroundColor Magenta
Write-Host "| |_| | (_) | |_| |___) |" -ForegroundColor Magenta
Write-Host " \____|\___/ \___/|____/ " -ForegroundColor Magenta
Write-Host " GoOS Installer Assistant - GoSo Softwares" -ForegroundColor Cyan
Write-Host " Just Play. Play Anywhere." -ForegroundColor DarkCyan

Write-Title "System check"
$os = Get-CimInstance Win32_OperatingSystem
$ver = [Version]$os.Version
$caption = $os.Caption
$arch = $env:PROCESSOR_ARCHITECTURE
$build = [int]$os.BuildNumber
Info "Detected: $caption ($($os.Version))  Arch: $arch  Build: $build"

# Unsupported old Windows
if ($ver.Major -lt 10) {
  Bad "UNSUPPORTED: $caption"
  Bad "GoOS Installer Assistant supports newer Windows 10/11 PCs only."
  Bad "Windows 7, Windows 8, and Windows 8.1 are not supported."
  Write-Host ""
  Write-Host "Please use a supported Windows 10/11 PC (or a supported Linux PC with the Linux installer)." -ForegroundColor Yellow
  exit 2
}

# Basic newer PC checks (best-effort)
$ramGb = [math]::Round((Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory / 1GB, 1)
$cpu = (Get-CimInstance Win32_Processor | Select-Object -First 1).Name
$disk = Get-PSDrive -Name C -ErrorAction SilentlyContinue
$freeGb = if($disk){ [math]::Round($disk.Free/1GB,1) } else { 0 }
Info "CPU: $cpu"
Info "RAM: $ramGb GB"
Info "Free on C:: $freeGb GB"

$warnings = @()
if ($ramGb -lt 4) { $warnings += "Low RAM ($ramGb GB). 4 GB+ recommended." }
if ($freeGb -lt 2) { $warnings += "Low disk space ($freeGb GB free). 2 GB+ recommended." }
if ($arch -notmatch '64') { $warnings += "64-bit Windows is recommended for the packaged GoOS build." }

if ($warnings.Count -gt 0) {
  Warn "Compatibility warnings:"
  foreach($w in $warnings){ Warn " - $w" }
} else {
  Good "This Windows 10/11 PC looks compatible."
}

Write-Title "Install options"
Write-Host "1) Install GoOS (Desktop Mode) to this PC"
Write-Host "2) Install GoOS to a USB/removable drive (portable, no boot)"
Write-Host "3) Create Desktop/Start Menu shortcuts for an existing GoOS.exe"
Write-Host "4) Exit"
$choice = Read-Host "Choose an option (1-4)"

$sourceRoot = Split-Path -Parent $PSScriptRoot
if (-not (Test-Path (Join-Path $sourceRoot 'GoOS.exe'))) { $sourceRoot = Split-Path -Parent $sourceRoot }
$exe = Join-Path $sourceRoot 'GoOS.exe'
if (-not (Test-Path $exe)) { $exe = Join-Path (Get-Location) 'GoOS.exe' }
if (-not (Test-Path $exe)) { Bad "GoOS.exe not found near this installer. Place the installer next to GoOS.exe."; exit 1 }

function Copy-GoOS($target) {
  New-Item -ItemType Directory -Force -Path $target | Out-Null
  foreach($f in @('GoOS.exe','GoOS-Watch.exe','README-GoOS.txt','START-GOOS.bat','autorun.inf','Install-AutoStart.ps1','Remove-AutoStart.ps1','LICENSE')){
    $src = Join-Path $sourceRoot $f
    if(Test-Path $src){ Copy-Item $src (Join-Path $target $f) -Force }
  }
  foreach($d in @('devkits','drivers')){
    $src = Join-Path $sourceRoot $d
    if(Test-Path $src){ Copy-Item $src (Join-Path $target $d) -Recurse -Force }
  }
  foreach($d in @('data','games','tracker')){ New-Item -ItemType Directory -Force -Path (Join-Path $target $d) | Out-Null }
  Good "Copied GoOS files to $target"
}

function Make-Shortcut($lnk,$target,$desc){
  $shell = New-Object -ComObject WScript.Shell
  $s = $shell.CreateShortcut($lnk)
  $s.TargetPath = $target
  $s.WorkingDirectory = Split-Path -Parent $target
  $s.Description = $desc
  $s.IconLocation = "$target,0"
  $s.Save()
}

switch($choice){
  '1' {
    $target = Join-Path $env:LOCALAPPDATA 'GoOS'
    Copy-GoOS $target
    $targetExe = Join-Path $target 'GoOS.exe'
    Make-Shortcut (Join-Path ([Environment]::GetFolderPath('Desktop')) 'GoOS.lnk') $targetExe 'GoOS Gaming Console'
    Make-Shortcut (Join-Path ([Environment]::GetFolderPath('Programs')) 'GoOS.lnk') $targetExe 'GoOS Gaming Console'
    New-Item -ItemType Directory -Force -Path (Split-Path (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs')) | Out-Null
    Set-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'GoOSConsole' -Value ('"' + $targetExe + '"')
    Good "Desktop Mode installed."
    Info "Launch: $targetExe"
  }
  '2' {
    $drives = Get-CimInstance Win32_LogicalDisk | Where-Object { $_.DriveType -eq 2 }
    if(-not $drives){ Bad "No removable USB drive detected."; exit 1 }
    $i=1; foreach($d in $drives){ Write-Host "$i) $($d.DeviceID)  $([math]::Round($d.FreeSpace/1GB,1)) GB free" ; $i++ }
    $pick = Read-Host "Select drive number"
    $idx = [int]$pick - 1
    if($idx -lt 0 -or $idx -ge @($drives).Count){ Bad "Invalid selection."; exit 1 }
    $drive = @($drives)[$idx].DeviceID + '\'
    Copy-GoOS $drive
    Good "Portable GoOS installed to $drive"
    Info "Run GoOS.exe from the USB drive."
  }
  '3' {
    $targetExe = $exe
    Make-Shortcut (Join-Path ([Environment]::GetFolderPath('Desktop')) 'GoOS.lnk') $targetExe 'GoOS Gaming Console'
    Make-Shortcut (Join-Path ([Environment]::GetFolderPath('Programs')) 'GoOS.lnk') $targetExe 'GoOS Gaming Console'
    Good "Shortcuts created."
  }
  default { Info "Exit." }
}
