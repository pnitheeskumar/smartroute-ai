# Starts the SmartRoute AI .NET 10 backend bound to all interfaces (0.0.0.0:5000)
# so both the Android Emulator (http://10.0.2.2:5000) and a phone on the same Wi-Fi can connect.
$ErrorActionPreference = "Stop"

$dotnetUserDir = Join-Path $env:LOCALAPPDATA "Microsoft\dotnet"
if (Test-Path $dotnetUserDir) { $env:Path = "$dotnetUserDir;$env:Path" }

$apiDir = Join-Path $PSScriptRoot "backend\SmartRouteAI.Api"
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Error "dotnet SDK not found in PATH. Install .NET 10 SDK first: https://dotnet.microsoft.com/download/dotnet/10.0"
}

Write-Host "Starting SmartRouteAI.Api on http://0.0.0.0:5000 ..." -ForegroundColor Cyan
Write-Host "  - Android Emulator URL: http://10.0.2.2:5000" -ForegroundColor Yellow
$lanIp = (Get-NetIPAddress -AddressFamily IPv4 | Where-Object {
    $_.IPAddress -notlike "127.*" -and $_.IPAddress -notlike "169.254.*" -and $_.PrefixOrigin -ne "WellKnown"
} | Select-Object -First 1 -ExpandProperty IPAddress)
if ($lanIp) {
    Write-Host "  - Phone over Wi-Fi URL: http://$($lanIp):5000" -ForegroundColor Yellow
}

Push-Location $apiDir
try {
    dotnet run --urls "http://0.0.0.0:5000"
} finally {
    Pop-Location
}
