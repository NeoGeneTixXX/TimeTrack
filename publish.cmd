@echo off
rem Lokaler Testbuild: kompiliert TimeTrack.exe nach  publish\  neben diesem Skript (braucht die .NET 8 Desktop Runtime).
rem Die echte, installierte Version kommt per Setup/Auto-Update von GitHub (siehe README) und wird hier NICHT angefasst.
rem Danach werden die Compiler-Zwischenordner bin\ und obj\ wieder entfernt. Nutzt das portable SDK unter C:\_ComPiLER.
setlocal
set "SDK=C:\_ComPiLER"
set "DOTNET_ROOT=%SDK%\dotnet"
set "PATH=%DOTNET_ROOT%;%PATH%"
set "NUGET_PACKAGES=%SDK%\nuget-packages"
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
set "DOTNET_NOLOGO=1"
set "DOTNET_MULTILEVEL_LOOKUP=0"

cd /d "%~dp0"
set "TARGET=%~dp0publish"

rem Nur eine aus publish\ laufende TimeTrack beenden (sonst ist die EXE gesperrt) - die installierte Version bleibt
powershell -NoProfile -Command "Get-Process TimeTrack -ErrorAction SilentlyContinue | Where-Object { $_.Path -like '%TARGET%\*' } | Stop-Process -Force"

"%DOTNET_ROOT%\dotnet.exe" publish TimeTrack.csproj -c Release -r win-x64 --self-contained false ^
    -p:PublishSingleFile=true -p:DebugType=None -p:RestoreIgnoreFailedSources=true -o "%TARGET%"
if errorlevel 1 (
    echo *** BUILD FEHLGESCHLAGEN ***
    pause
    exit /b 1
)

rem Compiler-Zwischenordner aufräumen - übrig bleibt nur publish\
if exist "%~dp0bin" rmdir /s /q "%~dp0bin"
if exist "%~dp0obj" rmdir /s /q "%~dp0obj"

echo.
echo TimeTrack kompiliert nach: "%TARGET%\TimeTrack.exe"
echo Testen mit eigenem Datenordner:  set TIMETRACK_DATA=%%TEMP%%\tt-test  und dann die EXE starten.
endlocal
