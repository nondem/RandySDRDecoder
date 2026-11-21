@echo off
REM Quick start script for LLM agents
REM This builds and runs the Signal Classifier Workbench application

echo ========================================
echo   RandySDRDecoder - Agent Quick Start
echo ========================================
echo.

REM Check if .NET SDK is installed
dotnet --version >nul 2>&1
if %ERRORLEVEL% neq 0 (
    echo ERROR: .NET SDK not found. Please install .NET 10 SDK.
    exit /b 1
)

echo Working directory: %CD%
echo.

REM Restore packages
echo Restoring NuGet packages...
dotnet restore "DigitalSignalClassifier.sln" >nul 2>&1
if %ERRORLEVEL% neq 0 (
    echo ERROR: Failed to restore packages.
    exit /b 1
)
echo OK: Packages restored
echo.

REM Build the project
echo Building SignalClassifier.Workbench...
dotnet build SignalClassifier.Workbench\SignalClassifier.Workbench.csproj -c Release >nul 2>&1
if %ERRORLEVEL% neq 0 (
    echo ERROR: Build failed. Check errors above.
    exit /b 1
)
echo OK: Build successful
echo.

REM Run the application
echo Starting Signal Classifier Workbench...
echo Press Ctrl+C to stop the application
echo.

dotnet run --project SignalClassifier.Workbench\SignalClassifier.Workbench.csproj -c Release
