@echo off
setlocal
pushd "%~dp0.." || exit /b 1
dotnet build ZapGui.sln --configuration Release --no-incremental
if errorlevel 1 goto failed
dotnet run --project Checks\ZapGui.Checks.csproj --configuration Release
if errorlevel 1 goto failed
popd
exit /b 0
:failed
popd
exit /b 1
