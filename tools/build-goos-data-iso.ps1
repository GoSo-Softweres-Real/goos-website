param(
  [Parameter(Mandatory=$true)][string]$SourceDir,
  [Parameter(Mandatory=$true)][string]$OutputIso,
  [string]$VolumeName = 'GOOS_26G03'
)
$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition @"
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
public static class GoOsIsoStream {
  public static void Save(object streamObj, string path) {
    IStream stream = (IStream)streamObj;
    byte[] buf = new byte[1048576];
    IntPtr readPtr = Marshal.AllocHGlobal(4);
    try {
      using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None)) {
        while (true) {
          stream.Read(buf, buf.Length, readPtr);
          int n = Marshal.ReadInt32(readPtr);
          if (n <= 0) break;
          fs.Write(buf, 0, n);
        }
      }
    } finally { Marshal.FreeHGlobal(readPtr); }
  }
}
"@
$SourceDir = (Resolve-Path $SourceDir).Path
$outDir = Split-Path -Parent $OutputIso
if(-not (Test-Path $outDir)) { New-Item -ItemType Directory -Force -Path $outDir | Out-Null }
if(Test-Path $OutputIso) { Remove-Item $OutputIso -Force }
$fs = New-Object -ComObject IMAPI2FS.MsftFileSystemImage
$fs.FileSystemsToCreate = 3
$fs.VolumeName = $VolumeName
$fs.Root.AddTree($SourceDir, $false)
$result = $fs.CreateResultImage()
[GoOsIsoStream]::Save($result.ImageStream, $OutputIso)
"ISO_CREATED: $OutputIso size=$((Get-Item $OutputIso).Length)"
