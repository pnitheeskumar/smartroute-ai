# Builds the React frontend and generates/syncs the Capacitor Android project.
$ErrorActionPreference = "Stop"

$nodeUserDir = Join-Path $env:LOCALAPPDATA "Programs\nodejs"
if (Test-Path $nodeUserDir) { $env:Path = "$nodeUserDir;$env:Path" }

$frontendDir = Join-Path $PSScriptRoot "frontend"
if (-not (Get-Command npm -ErrorAction SilentlyContinue)) {
    Write-Error "Node.js / npm not found in PATH. Install Node.js LTS first: https://nodejs.org/"
}

Push-Location $frontendDir
try {
    Write-Host "Installing npm dependencies..." -ForegroundColor Cyan
    npm install

    if (-not (Test-Path (Join-Path $frontendDir "android"))) {
        Write-Host "Creating Capacitor Android project..." -ForegroundColor Cyan
        npx cap add android
    }

    Write-Host "Building Vite bundle and syncing Android..." -ForegroundColor Cyan
    npm run build
    npx cap sync android

    $manifestPath = Join-Path $frontendDir "android\app\src\main\AndroidManifest.xml"
    if (Test-Path $manifestPath) {
        $manifest = Get-Content $manifestPath -Raw
        if ($manifest -notmatch 'usesCleartextTraffic') {
            $manifest = $manifest -replace '<application\b', '<application android:usesCleartextTraffic="true"'
            Set-Content -Path $manifestPath -Value $manifest -Encoding UTF8
            Write-Host "Enabled android:usesCleartextTraffic=`"true`" in AndroidManifest.xml" -ForegroundColor Green
        }
    }

    Write-Host ""
    Write-Host "Android project is ready at: $frontendDir\android" -ForegroundColor Green
    Write-Host "Run 'npx cap open android' in $frontendDir (or open that folder in Android Studio) to build/run the APK." -ForegroundColor Yellow
} finally {
    Pop-Location
}
