# GoOS 1 Trademark USB Builder (all editions)
param([string]$UsbDrive = "")
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($root)) { $root = Get-Location }
if ([string]::IsNullOrWhiteSpace($UsbDrive)) {
  $usb = Get-CimInstance Win32_LogicalDisk | Where-Object { $_.DriveType -eq 2 } | Select-Object -First 1
  if (-not $usb) { throw "No removable USB drive found. Pass -UsbDrive D:" }
  $UsbDrive = $usb.DeviceID
}
$drive = $UsbDrive.TrimEnd([char]92) + [char]92
if (!(Test-Path $drive)) { throw "USB drive not found: $drive" }
Write-Host "Building GoOS 1 Trademark USB on $drive"
$exe = Join-Path $root "dist\GoOS.exe"
if (!(Test-Path $exe)) { $exe = Join-Path $root "GoOS.exe" }
Copy-Item $exe (Join-Path $drive "GoOS.exe") -Force
foreach($d in @("os-editions","website","link-to-goos","api")){
  $src = Join-Path $root $d
  if (Test-Path $src) { $name = Split-Path $src -Leaf; Copy-Item $src (Join-Path $drive $name) -Recurse -Force }
}
$watcher = @'
$procName = "GoOS"
while ($true) {
  try {
    $usb = Get-CimInstance Win32_LogicalDisk | Where-Object { $_.DriveType -eq 2 } | ForEach-Object { $_.DeviceID + [string][char]92 } | Where-Object { Test-Path (Join-Path $_ "GoOS.exe") } | Select-Object -First 1
    $proc = Get-Process -Name $procName -ErrorAction SilentlyContinue
    if ($usb) {
      $exe = Join-Path $usb "GoOS.exe"
      $match = $proc | Where-Object { try { $_.Path -eq $exe } catch { $false } }
      if (-not $match) { Start-Process -FilePath $exe -WorkingDirectory $usb | Out-Null }
    } else {
      foreach($p in $proc){
        try { $pPath = $p.Path; if($pPath -and -not (Test-Path (Split-Path $pPath -Parent))) { $p.CloseMainWindow() | Out-Null; Start-Sleep -Milliseconds 1200; if(!$p.HasExited){ $p.Kill() } } } catch {}
      }
    }
  } catch {}
  Start-Sleep -Seconds 2
}
'@
$watcher | Set-Content -Path (Join-Path $drive "GoOS-AutoWatch.ps1") -Encoding UTF8
$nl = [Environment]::NewLine
$cmd1 = "@echo off" + $nl + "powershell -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"%~dp0GoOS-AutoWatch.ps1\"" + $nl
[System.IO.File]::WriteAllText((Join-Path $drive "Start-GoOS-AutoWatch.cmd"), $cmd1, [System.Text.Encoding]::ASCII)
$inf = "[AutoRun]" + $nl + "open=GoOS.exe" + $nl + "action=Start GoOS 1 Trademark" + $nl + "label=GoOS 1 Trademark" + $nl + "icon=GoOS.exe,0" + $nl
[System.IO.File]::WriteAllText((Join-Path $drive "autorun.inf"), $inf, [System.Text.Encoding]::ASCII)
$local = Join-Path $env:LOCALAPPDATA "GoOS"
New-Item -ItemType Directory -Force -Path $local | Out-Null
Copy-Item (Join-Path $drive "GoOS-AutoWatch.ps1") (Join-Path $local "GoOS-AutoWatch.ps1") -Force
$startup = [Environment]::GetFolderPath('Startup')
$cmd2 = "@echo off" + $nl + "powershell -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + $local + "\GoOS-AutoWatch.ps1\"" + $nl
[System.IO.File]::WriteAllText((Join-Path $startup 'GoOS-USB-AutoWatch.cmd'), $cmd2, [System.Text.Encoding]::ASCII)
$already = Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" | Where-Object { $_.CommandLine -like '*GoOS-AutoWatch.ps1*' }
if(-not $already){ Start-Process powershell.exe -ArgumentList '-NoProfile','-ExecutionPolicy','Bypass','-WindowStyle','Hidden','-File',(Join-Path $local 'GoOS-AutoWatch.ps1') | Out-Null }
Write-Host "Done. GoOS 1 Trademark USB ready on $drive"
Write-Host "Auto open/close installed on this PC."