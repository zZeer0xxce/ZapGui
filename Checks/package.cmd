@echo off
setlocal
pushd "%~dp0.." || exit /b 1
call Checks\check.cmd
if errorlevel 1 goto failed
set "OUT=%TEMP%\ZapGui-win-x64-%RANDOM%-%RANDOM%"
if exist "%OUT%" goto failed
mkdir "%OUT%" || goto failed
dotnet publish ZapGui.Desktop\ZapGui.Desktop.csproj -c Release -r win-x64 --self-contained true -p:PublishTrimmed=false -p:Version=0.10.0 -o "%OUT%"
if errorlevel 1 goto failed
if not exist "%OUT%\ZapGui.Desktop.exe" goto failed
powershell.exe -NoProfile -Command "$ErrorActionPreference='Stop'; $zip=$env:OUT+'.zip'; Compress-Archive -Path ($env:OUT+'\*') -DestinationPath $zip; Get-FileHash -Algorithm SHA256 $zip | Format-List"
if errorlevel 1 goto failed
echo %OUT%.zip
popd
exit /b 0
:failed
popd
exit /b 1
