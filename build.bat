@echo off
setlocal
pushd "%~dp0"

rem Build output stays inside this repository's build\ folder.
rem Never kills or modifies any running LiteMonitor process.
set "OUTDIR=%~dp0build"
set "NOPAUSE=0"
for %%A in (%*) do (
    if /i "%%~A"=="/nopause" set "NOPAUSE=1"
    if /i "%%~A"=="/warnaserror" set "WARNASERROR=/warnaserror+"
)

set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo [ERROR] csc.exe not found: %CSC% ^(requires .NET Framework 4.x^)
    if "%NOPAUSE%"=="0" pause
    popd
    exit /b 1
)

if not exist "assets\IntelMSR.bin" (
    echo [ERROR] Missing assets\IntelMSR.bin
    popd
    exit /b 1
)
if not exist "assets\AMDFamily17.bin" (
    echo [ERROR] Missing assets\AMDFamily17.bin
    popd
    exit /b 1
)

if not exist "%OUTDIR%" mkdir "%OUTDIR%"

echo Building LiteMonitor Universal -^> "%OUTDIR%\LiteMonitor.exe" ...
"%CSC%" /nologo /target:winexe /optimize+ /platform:x64 /langversion:5 /codepage:65001 /warn:4 %WARNASERROR% ^
    /out:"%OUTDIR%\LiteMonitor.exe" ^
    /win32icon:assets\app.ico ^
    /resource:assets\IntelMSR.bin,LiteMonitor.IntelMSR.bin ^
    /resource:assets\AMDFamily17.bin,LiteMonitor.AMDFamily17.bin ^
    /resource:assets\tray_dark.ico,LiteMonitor.tray_dark.ico ^
    /resource:assets\tray_light.ico,LiteMonitor.tray_light.ico ^
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
    src\*.cs

if errorlevel 1 (
    echo [FAILED] Build failed. See errors above.
    popd
    if "%NOPAUSE%"=="0" pause
    exit /b 1
)

echo [OK] Build succeeded: %OUTDIR%\LiteMonitor.exe
popd
if "%NOPAUSE%"=="0" pause
exit /b 0
