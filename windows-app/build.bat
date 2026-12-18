@echo off
rem Requires .NET 8 SDK (https://dotnet.microsoft.com/download/dotnet/8.0)
cd /d %~dp0

dotnet publish MahjongSeating.csproj -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true ^
  -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:EnableCompressionInSingleFile=true ^
  -o dist

if errorlevel 1 (
  echo.
  echo BUILD FAILED
  pause
  exit /b 1
)

echo.
echo BUILD OK: dist\MahjongSeating.exe
pause
