@echo off
setlocal
cd /d "%~dp0"
set "EXE_PATH=%~dp0dist-win-x64\Jinnangdai.exe"
set "DID_BUILD=0"
if not exist "%EXE_PATH%" (
    echo [锦囊妙计] 未找到编译产物，正在自动编译打包...
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0build-csharp.ps1" -NoPause
    if errorlevel 1 goto build_failed
    set "DID_BUILD=1"
)
if not exist "%EXE_PATH%" (
    echo [锦囊妙计] 构建未生成主程序，已停止启动。
    goto build_failed
)
echo [锦囊妙计] 正在启动依赖检查器并检查运行环境: %EXE_PATH%
start "" "%EXE_PATH%" %*
if "%DID_BUILD%"=="1" pause
endlocal
exit /b 0

:build_failed
echo [锦囊妙计] 构建失败或发布文件缺失，未启动程序。
pause
endlocal
exit /b 1
