@echo off
setlocal
cd /d "%~dp0"

rem Keep this launcher ASCII with CRLF line endings for cmd.exe.
echo [Jinnangdai] Starting C# build...
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0build-csharp.ps1" -NoPause %*
set "BUILD_EXIT=%ERRORLEVEL%"

if not "%BUILD_EXIT%"=="0" (
    echo [Jinnangdai] Build failed, exit code: %BUILD_EXIT%
) else (
    echo [Jinnangdai] Build completed, exit code: 0
)

pause
endlocal & exit /b %BUILD_EXIT%
