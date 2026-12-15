param(
  [ValidateSet('docker','native')]
  [string]$Mode = 'docker'
)
$ErrorActionPreference = 'Stop'
$Root = $PSScriptRoot

function Log($m) { Write-Host "[goton-apk] $m" }

if ($Mode -eq 'native') {
  if (-not (Get-Command gradle -ErrorAction SilentlyContinue)) {
    throw "Gradle not found. Install Gradle + Android SDK, or use -Mode docker."
  }
  Push-Location $Root
  try {
    Log "Building debug APK (native gradle)"
    gradle assembleDebug
    if ($LASTEXITCODE -ne 0) { throw "Gradle build failed" }
    Log "APK: $Root\app\build\outputs\apk\debug\app-debug.apk"
  } finally { Pop-Location }
  exit 0
}

if (-not (Get-Command docker -ErrorAction SilentlyContinue)) { throw "Docker is required." }
$Image = "goso/goton-android-builder:1.0.5"
Log "Building Docker image $Image (this may take a while the first time)"
docker build -t $Image -f (Join-Path $Root 'Dockerfile.build') $Root
if ($LASTEXITCODE -ne 0) { throw "Docker image build failed" }

Log "Building APK in container"
docker run --rm -v "${Root}:/app" -w /app $Image gradle assembleDebug
if ($LASTEXITCODE -ne 0) { throw "APK build failed" }
Log "APK: $Root\app\build\outputs\apk\debug\app-debug.apk"
