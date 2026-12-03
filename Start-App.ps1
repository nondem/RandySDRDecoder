# Start-App.ps1
# PowerShell script to build and run the Signal Classifier Workbench application
# Run this from PowerShell: .\Start-App.ps1

$ErrorActionPreference = "Stop"

Write-Host "========================================" -ForegroundColor Cyan
Write-Host "  RandySDRDecoder Launcher" -ForegroundColor Cyan
Write-Host "========================================" -ForegroundColor Cyan
Write-Host ""

# Get the script's directory (application root)
$AppRoot = Split-Path -Parent $MyInvocation.MyCommand.Path

Set-Location $AppRoot
Write-Host "Working directory: $AppRoot" -ForegroundColor Gray
Write-Host ""

# Check if .NET SDK is installed
Write-Host "Checking .NET SDK..." -ForegroundColor Yellow
$dotnetVersion = dotnet --version 2>&1
if ($LASTEXITCODE -ne 0) {
    Write-Error "Failed to detect .NET SDK. Please ensure .NET 10 SDK is installed."
    exit 1
}
Write-Host "  Found: $dotnetVersion" -ForegroundColor Green

$DecoderPath = Join-Path $AppRoot "tools\dsd-fme\dsd-fme-portable\dsd-fme\dsd-fme.exe"
if (-not (Test-Path -LiteralPath $DecoderPath)) {
    Write-Warning "Digital voice decoding requires DSD-FME. Run .\Install-Decoder.ps1 or configure its executable in Settings. Morse works without it."
}

# Restore NuGet packages
Write-Host ""
Write-Host "Restoring NuGet packages..." -ForegroundColor Yellow
dotnet restore "DigitalSignalClassifier.sln"
if ($LASTEXITCODE -ne 0) {
    Write-Error "Failed to restore NuGet packages."
    exit 1
}
Write-Host "  Packages restored successfully!" -ForegroundColor Green

# Build the solution
Write-Host ""
Write-Host "Building SignalClassifier.Workbench..." -ForegroundColor Yellow
dotnet build SignalClassifier.Workbench\SignalClassifier.Workbench.csproj --configuration Release
if ($LASTEXITCODE -ne 0) {
    Write-Error "Build failed. Please check the errors above."
    exit 1
}
Write-Host "  Build completed successfully!" -ForegroundColor Green

# Run the application
Write-Host ""
Write-Host "Starting RandySDRDecoder..." -ForegroundColor Yellow
Write-Host "Press Ctrl+C to close the application" -ForegroundColor Gray
Write-Host ""

dotnet run --project SignalClassifier.Workbench\SignalClassifier.Workbench.csproj --configuration Release
