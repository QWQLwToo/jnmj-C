@echo off
setlocal
cd /d "%~dp0"

rem Keep this launcher ASCII with CRLF line endings for cmd.exe.
rem Use the same encoding for cmd.exe, PowerShell, and native build tools.
for /f "tokens=2 delims=:" %%C in ('chcp') do set "BUILD_CODEPAGE=%%C"
chcp 65001 >nul
set "BUILD_PAUSE=1"
set "BUILD_NOPAUSE=-NoPause"
for %%A in (%*) do if /i "%%~A"=="-NoPause" (
    set "BUILD_PAUSE=0"
    set "BUILD_NOPAUSE="
)
echo [Jinnangdai] Starting C# build...
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0build-csharp.ps1" %BUILD_NOPAUSE% %*
set "BUILD_EXIT=%ERRORLEVEL%"

if not "%BUILD_EXIT%"=="0" (
    echo [Jinnangdai] Build failed, exit code: %BUILD_EXIT%
) else (
    echo [Jinnangdai] Build completed, exit code: 0
)

if "%BUILD_PAUSE%"=="1" pause
if defined BUILD_CODEPAGE chcp %BUILD_CODEPAGE% >nul
endlocal & exit /b %BUILD_EXIT%
