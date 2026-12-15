param(
  [ValidateSet('docker','native')]
  [string]$Mode = 'docker'
)
$ErrorActionPreference = 'Stop'
$Root = $PSScriptRoot

function Log($m) { Write-Host "[goos-build] $m" }

if ($Mode -eq 'native') {
  throw "Native GoOS ISO build requires Arch Linux with archiso. Use -Mode docker on a Linux Docker host, or run build.sh native on Arch."
}

if (-not (Get-Command docker -ErrorAction SilentlyContinue)) { throw "Docker is required." }
$Image = "goso/goos-builder:latest"
Log "Building Docker image $Image"
docker build -t $Image -f (Join-Path $Root 'docker/Dockerfile') $Root
if ($LASTEXITCODE -ne 0) { throw "docker build failed" }
New-Item -ItemType Directory -Force -Path (Join-Path $Root 'out'),(Join-Path $Root 'work') | Out-Null
Log "Running archiso build in container (privileged, Linux Docker host required)"
docker run --rm --privileged -v "${Root}:/work" -w /work $Image bash -lc "mkarchiso -v -w /work/work -o /work/out /work/profile"
if ($LASTEXITCODE -ne 0) { throw "archiso build failed" }
Log "ISO output: $Root\out"
