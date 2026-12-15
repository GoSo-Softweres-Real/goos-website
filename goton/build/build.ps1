param(
  [ValidateSet('docker','native')]
  [string]$Mode = 'docker'
)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$Version = (Get-Content (Join-Path $Root 'VERSION')).Trim()

function Write-Log($msg) { Write-Host "[goton-build] $msg" }

if ($Mode -eq 'native') {
  Write-Log "Native build: assembling GoTon $Version dist"
  & bash (Join-Path $Root 'tools/make-dist.sh') (Join-Path $Root 'dist')
  if ($LASTEXITCODE -ne 0) { throw "make-dist.sh failed" }
  Write-Log "Done. Dist: $Root\dist"
  exit 0
}

# docker
if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
  throw "Docker is required for docker build."
}
$Image = "goso/goton-builder:$Version"
Write-Log "Building Docker image $Image"
docker build -t $Image -f (Join-Path $Root 'build/Dockerfile') $Root
if ($LASTEXITCODE -ne 0) { throw "docker build failed" }
Write-Log "Assembling dist inside container"
New-Item -ItemType Directory -Force -Path (Join-Path $Root 'dist') | Out-Null
docker run --rm -v "${Root}:/work" -w /work $Image bash /work/tools/make-dist.sh /work/dist
if ($LASTEXITCODE -ne 0) { throw "docker run failed" }
Write-Log "Done. Dist: $Root\dist"
