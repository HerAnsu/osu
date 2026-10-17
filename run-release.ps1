$ErrorActionPreference = "Stop"
$projectRoot = $PSScriptRoot

$exe = Join-Path $projectRoot "osu.Desktop\bin\Release\net10.0\osu!.exe"
if (-not (Test-Path $exe)) {
    Write-Host "Building osu.Desktop in Release mode..." -ForegroundColor Cyan
    dotnet build (Join-Path $projectRoot "osu.Desktop\osu.Desktop.csproj") -c Release
}

Write-Host "Launching osu! (Release)..." -ForegroundColor Green
Set-Location $projectRoot
dotnet run --project osu.Desktop -c Release --no-build
